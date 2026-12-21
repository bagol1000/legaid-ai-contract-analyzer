using LegAid.Api.Abstractions;
using LegAid.Api.Logic;
using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Model;
using Microsoft.Extensions.Options;

public class KnowledgeSelectorTests
{
    private static readonly KnowledgeFragment[] Base =
    [
        new("KC art. 385¹", "klauzule niedozwolone"),
        new("KC art. 385²", "ocena zgodności z dobrymi obyczajami"),
        new("KC art. 385³", "lista klauzul"),
        new("KP art. 18", "postanowienia mniej korzystne są nieważne"),
        new("KP art. 25", "okres próbny"),
        new("KP art. 101¹", "zakaz konkurencji, część 1", 1, 2),
        new("KP art. 101¹", "zakaz konkurencji, część 2", 2, 2),
        new("KP art. 36", "okresy wypowiedzenia"),
    ];

    [Fact]
    public async Task ReturnsCoreThenCitedThenFound()
    {
        var source = new StubKnowledgeSource(Base, searchResult: ["KP art. 36"]);

        var selection = await Selector(source).SelectAsync("Czy zakaz konkurencji z art. 101¹ KP obowiązuje po wypowiedzeniu?");

        Assert.Equal(["KC art. 385¹", "KC art. 385²", "KC art. 385³", "KP art. 18"], selection.Core.Select(f => f.Source));
        Assert.Equal(["zakaz konkurencji, część 1", "zakaz konkurencji, część 2"], selection.Cited.Select(f => f.Text));
        Assert.Equal(["KP art. 36"], selection.Found.Select(f => f.Source));
        Assert.Equal(selection.Core.Concat(selection.Cited).Concat(selection.Found), selection.All);
    }

    // Wyszukane przepisy, które już są w rdzeniu albo wśród powołanych, nie powtarzają się.
    [Fact]
    public async Task FoundSkipsCoreAndCitedArticles()
    {
        var source = new StubKnowledgeSource(Base, searchResult: ["KP art. 18", "KP art. 101¹", "KP art. 25"]);

        var selection = await Selector(source).SelectAsync("art. 101¹ KP");

        Assert.Equal(["KP art. 25"], selection.Found.Select(f => f.Source));
    }

    [Fact]
    public async Task CitedSkipsCoreArticles()
    {
        var selection = await Selector(new StubKnowledgeSource(Base, [])).SelectAsync("art. 385¹ KC i art. 25 KP");

        Assert.Equal(["KP art. 25"], selection.Cited.Select(f => f.Source));
        Assert.Single(selection.All, f => f.Source == "KC art. 385¹");
    }

    [Fact]
    public async Task CitationMissingFromBaseIsIgnored()
    {
        var selection = await Selector(new StubKnowledgeSource(Base, [])).SelectAsync("art. 9999 KP");

        Assert.Empty(selection.Cited);
    }

    [Fact]
    public async Task CitationsAreLimited()
    {
        var source = new StubKnowledgeSource(Base, []);

        var selection = await Selector(source, maxCitations: 2).SelectAsync("art. 25, art. 36 i art. 101¹ KP");

        Assert.Equal(["KP art. 25", "KP art. 36"], selection.Cited.Select(f => f.Source).Distinct());
    }

    // Rdzeń i powołane jednym zapytaniem do źródła, a nie po jednym na etykietę (pula połączeń z bazą).
    [Fact]
    public async Task FindsCoreAndCitedInOneCall()
    {
        var source = new StubKnowledgeSource(Base, []);

        await Selector(source).SelectAsync("art. 25 i art. 36 KP");

        Assert.Equal(1, source.FindCalls);
    }

    [Fact]
    public async Task SearchGetsQueryAndTopK()
    {
        var source = new StubKnowledgeSource(Base, []);

        await Selector(source, topK: 7).SelectAsync("okres próbny");

        Assert.Equal([("okres próbny", 7)], source.Searches);
    }

    private static KnowledgeSelector Selector(IKnowledgeSource source, int topK = 15, int maxCitations = 10) =>
        new(source, Options.Create(new KnowledgeOptions { TopK = topK, MaxCitations = maxCitations }));

    // Find po etykiecie z listy; Search zwraca podane etykiety w podanej kolejności.
    private sealed class StubKnowledgeSource(KnowledgeFragment[] fragments, string[] searchResult) : IKnowledgeSource
    {
        public List<(string Query, int TopK)> Searches { get; } = [];

        public IReadOnlyList<KnowledgeFragment> GetAll() => fragments;

        public int FindCalls { get; private set; }

        public Task<IReadOnlyList<KnowledgeFragment>> FindAsync(string label, CancellationToken cancellationToken = default) =>
            FindManyAsync([label], cancellationToken);

        public Task<IReadOnlyList<KnowledgeFragment>> FindManyAsync(IReadOnlyList<string> labels, CancellationToken cancellationToken = default)
        {
            FindCalls++;
            return Task.FromResult<IReadOnlyList<KnowledgeFragment>>([.. labels.SelectMany(label => fragments.Where(f => f.Source == label))]);
        }

        public Task<IReadOnlyList<KnowledgeFragment>> SearchAsync(string query, int topK, CancellationToken cancellationToken = default)
        {
            Searches.Add((query, topK));
            return Task.FromResult<IReadOnlyList<KnowledgeFragment>>(
                [.. searchResult.SelectMany(label => fragments.Where(f => f.Source == label))]);
        }
    }
}
