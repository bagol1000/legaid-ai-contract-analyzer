using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using LegAid.Api.Abstractions;
using LegAid.Api.Logic;
using LegAid.Api.Logic.Tools;
using LegAid.Api.Model;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

// Udawany model: zapamiętuje, co dostał, i odpowiada tekstem z funkcji (JSON przy odpowiedziach strukturalnych).
// Odpowiedź strumieniowa przychodzi w kawałkach po słowie.
internal sealed class FakeChatClient(Func<IReadOnlyList<ChatMessage>, string> respond) : IChatClient
{
    public ConcurrentQueue<IReadOnlyList<ChatMessage>> Calls { get; } = new();

    // Opcje każdego wywołania, np. żeby sprawdzić, jakie narzędzia dostał model.
    public ConcurrentQueue<ChatOptions?> Options { get; } = new();

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        Calls.Enqueue(list);
        Options.Enqueue(options);
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, respond(list))));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        Calls.Enqueue(list);
        Options.Enqueue(options);
        foreach (var word in respond(list).Split(' '))
        {
            await Task.Yield();
            yield return new ChatResponseUpdate(ChatRole.Assistant, word + " ");
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;

    public void Dispose() { }
}

// Udawany anonimizator: zamienia tylko "Jan Kowalski", żeby testy logiki nie zależały od reguł anonimizacji.
internal sealed class FakeAnonymizer : IAnonymizer
{
    public AnonymizationResult Anonymize(IReadOnlyList<string> texts)
    {
        var found = texts.Any(t => t.Contains("Jan Kowalski"));
        return new([.. texts.Select(t => t.Replace("Jan Kowalski", "[OSOBA_1]"))],
            found ? new Dictionary<PersonalDataKind, int> { [PersonalDataKind.Person] = 1 } : []);
    }
}

internal sealed class FakeKnowledgeSource : IKnowledgeSource
{
    public IReadOnlyList<KnowledgeFragment> GetAll() =>
        [new("KC art. 483", "Art. 483. § 1. Można zastrzec w umowie, że naprawienie szkody ... nastąpi przez zapłatę kary umownej.")];

    public Task<IReadOnlyList<KnowledgeFragment>> FindAsync(string label, CancellationToken cancellationToken = default) =>
        FindManyAsync([label], cancellationToken);

    public Task<IReadOnlyList<KnowledgeFragment>> FindManyAsync(IReadOnlyList<string> labels, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<KnowledgeFragment>>(
            [.. labels.SelectMany(label => GetAll().Where(f => f.Source == KnowledgeLabel.Normalize(label)))]);

    public Task<IReadOnlyList<KnowledgeFragment>> SearchAsync(string query, int topK, CancellationToken cancellationToken = default) =>
        Task.FromResult(GetAll());

    public Task<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>> SearchManyAsync(
        IReadOnlyList<SearchQuery> queries, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>>([.. queries.Select(_ => GetAll())]);
}

// Stała chwila, żeby testy nie zależały od dnia uruchomienia.
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now.ToUniversalTime();
}

internal static class TestAgents
{
    public static readonly DateTimeOffset Now = new(2026, 11, 22, 12, 0, 0, TimeSpan.Zero);

    public static readonly LegalTools Tools = new(Options.Create(new MinimumWageOptions { Rates = new() { ["2026"] = new(4806m, 31.40m) } }));

    public static AgentMessages Messages(bool knowledgeEnabled = true, DateTimeOffset? now = null, DateOnly? clockToday = null) =>
        new(new FakeKnowledgeSource(),
            Options.Create(new KnowledgeOptions { Enabled = knowledgeEnabled }),
            Options.Create(new ClockOptions { Today = clockToday }),
            new FixedTimeProvider(now ?? Now));
}
