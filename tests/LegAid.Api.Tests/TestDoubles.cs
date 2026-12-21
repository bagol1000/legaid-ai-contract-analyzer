using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using LegAid.Api.Abstractions;
using LegAid.Api.Logic;
using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Logic.Tools;
using LegAid.Api.Model;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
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
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, respond(list)))
        {
            Usage = new UsageDetails { InputTokenCount = 100, OutputTokenCount = 10 },
        });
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

// Udawane źródło przepisów: kilka przepisów w pamięci, wyszukiwanie zwraca wszystkie poza rdzeniem (jak mała baza z pliku).
// Zapamiętuje zapytania, żeby testy mogły sprawdzić, czego szukał agent.
internal sealed class FakeKnowledgeSource : IKnowledgeSource
{
    public static readonly KnowledgeFragment[] Fragments =
    [
        new("KC art. 385¹", "Art. 385¹. § 1. Postanowienia umowy zawieranej z konsumentem nie uzgodnione indywidualnie nie wiążą go …"),
        new("KP art. 18", "Art. 18. § 2. Postanowienia umów mniej korzystne dla pracownika niż przepisy prawa pracy są nieważne …"),
        new("KC art. 483", "Art. 483. § 1. Można zastrzec w umowie, że naprawienie szkody ... nastąpi przez zapłatę kary umownej."),
        new("KP art. 36", "Art. 36. § 1. Okres wypowiedzenia umowy o pracę … wynosi: …"),
        new("Ustawa o prawie autorskim art. 1", "Art. 1. [część 1 z 2] 1. Przedmiotem prawa autorskiego jest …", 1, 2)
        {
            ChangesNotInText = ["Dz.U. 2026 poz. 1296, w życie od 2026-11-06"],
        },
    ];

    public ConcurrentQueue<SearchQuery> Searches { get; } = new();

    public ConcurrentQueue<IReadOnlyList<string>> Finds { get; } = new();

    public IReadOnlyList<KnowledgeFragment> GetAll() => Fragments;

    public Task<IReadOnlyList<KnowledgeFragment>> FindAsync(string label, CancellationToken cancellationToken = default) =>
        FindManyAsync([label], cancellationToken);

    public Task<IReadOnlyList<KnowledgeFragment>> FindManyAsync(IReadOnlyList<string> labels, CancellationToken cancellationToken = default)
    {
        Finds.Enqueue(labels);
        return Task.FromResult<IReadOnlyList<KnowledgeFragment>>(
            [.. labels.Select(KnowledgeLabel.Normalize).Distinct().SelectMany(label => Fragments.Where(f => f.Source == label))]);
    }

    public async Task<IReadOnlyList<KnowledgeFragment>> SearchAsync(string query, int topK, CancellationToken cancellationToken = default) =>
        (await SearchManyAsync([new SearchQuery(query, topK)], cancellationToken))[0];

    public Task<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>> SearchManyAsync(
        IReadOnlyList<SearchQuery> queries, CancellationToken cancellationToken = default)
    {
        foreach (var query in queries)
            Searches.Enqueue(query);
        return Task.FromResult<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>>(
            [.. queries.Select(_ => (IReadOnlyList<KnowledgeFragment>)[.. Fragments.Where(f => !KnowledgeSelector.CoreLabels.Contains(f.Source))])]);
    }
}

// Logger, który zapamiętuje sformatowane komunikaty (np. zużycie tokenów).
internal sealed class ListLogger<T> : ILogger<T>
{
    public ConcurrentQueue<string> Messages { get; } = new();

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Messages.Enqueue(formatter(state, exception));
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
        new(Options.Create(new KnowledgeOptions { Enabled = knowledgeEnabled }),
            Options.Create(new ClockOptions { Today = clockToday }),
            new FixedTimeProvider(now ?? Now));

    public static KnowledgeSelector Selector(IKnowledgeSource source, bool knowledgeEnabled = true) =>
        new(source, Options.Create(new KnowledgeOptions { Enabled = knowledgeEnabled }));
}
