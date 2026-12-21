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

    // Analityk: szuka po początku umowy, a powołania wykrywa w całej umowie.
    [Fact]
    public async Task CitationsComeFromCitationText()
    {
        var source = new StubKnowledgeSource(Base, []);

        var selection = await Selector(source).SelectAsync(
            new KnowledgeRequest("UMOWA O PRACĘ") { CitationText = "UMOWA O PRACĘ … § 9. Okres wypowiedzenia zgodnie z art. 36 KP." });

        Assert.Equal(["KP art. 36"], selection.Cited.Select(f => f.Source));
        Assert.Equal([("UMOWA O PRACĘ", 15)], source.Searches);
    }

    // Czat: przepisy powołane we wcześniejszych odpowiedziach wracają po etykiecie, po powołaniach z pytania.
    [Fact]
    public async Task RememberedLabelsFollowCitations()
    {
        var selection = await Selector(new StubKnowledgeSource(Base, [])).SelectAsync(
            new KnowledgeRequest("a co z art. 101¹ KP?") { Remembered = ["KP art. 25 § 1", "KP art. 18", "KP art. 36"] });

        Assert.Equal(["KP art. 101¹", "KP art. 101¹", "KP art. 25", "KP art. 36"], selection.Cited.Select(f => f.Source));
    }

    [Fact]
    public async Task RememberedLabelsAreLimited()
    {
        var selection = await Selector(new StubKnowledgeSource(Base, []), maxRemembered: 1).SelectAsync(
            new KnowledgeRequest("pytanie") { Remembered = ["KP art. 25", "KP art. 36"] });

        Assert.Equal(["KP art. 25"], selection.Cited.Select(f => f.Source));
    }

    // Czat: poprzednie pytanie dokłada kilka przepisów (dopytania typu „a co z § 7?”), w tym samym wywołaniu wyszukiwania.
    [Fact]
    public async Task PreviousQueryAddsFewFound()
    {
        var source = new StubKnowledgeSource(Base, query => query == "a co z wypowiedzeniem?" ? ["KP art. 25"] : ["KP art. 25", "KP art. 36"]);

        var selection = await Selector(source, previousTopK: 3).SelectAsync(
            new KnowledgeRequest("a co z wypowiedzeniem?") { PreviousQuery = "Mam okres próbny na pół roku." });

        Assert.Equal(["KP art. 25", "KP art. 36"], selection.Found.Select(f => f.Source));
        Assert.Equal([("a co z wypowiedzeniem?", 15), ("Mam okres próbny na pół roku.", 3)], source.Searches);
        Assert.Equal(1, source.SearchCalls);
    }

    // Recenzenci: wiele paragrafów naraz, jedno wyszukiwanie i jedno pobranie po etykietach dla wszystkich.
    [Fact]
    public async Task SelectManyReturnsSelectionPerQuery()
    {
        var source = new StubKnowledgeSource(Base, query => query.Contains("próbny") ? ["KP art. 25"] : ["KP art. 36", "KP art. 25"]);

        var selections = await Selector(source).SelectManyAsync(["§ 1. Okres próbny trwa 6 miesięcy.", "§ 2. Wypowiedzenie według art. 36 KP."]);

        Assert.Equal(2, selections.Count);
        Assert.Empty(selections[0].Cited);
        Assert.Equal(["KP art. 25"], selections[0].Found.Select(f => f.Source));
        Assert.Equal(["KP art. 36"], selections[1].Cited.Select(f => f.Source));
        Assert.Equal(["KP art. 25"], selections[1].Found.Select(f => f.Source));
        Assert.All(selections, s => Assert.Equal(4, s.Core.Count));
        Assert.Equal((1, 1), (source.SearchCalls, source.FindCalls));
    }

    // Weryfikator: bez wyszukiwania, rdzeń i przepisy powołane w zgłoszonych problemach.
    [Fact]
    public async Task SelectByLabelsSkipsSearch()
    {
        var source = new StubKnowledgeSource(Base, ["KP art. 25"]);

        var selection = await Selector(source).SelectByLabelsAsync(["KP art. 36 § 1", "KP art. 9999", "KC art. 385¹"]);

        Assert.Equal(4, selection.Core.Count);
        Assert.Equal(["KP art. 36"], selection.Cited.Select(f => f.Source));
        Assert.Empty(selection.Found);
        Assert.Equal(0, source.SearchCalls);
    }

    [Fact]
    public async Task DisabledKnowledgeSelectsNothing()
    {
        var source = new StubKnowledgeSource(Base, ["KP art. 25"]);
        var selector = new KnowledgeSelector(source, Options.Create(new KnowledgeOptions { Enabled = false }));

        var selection = await selector.SelectAsync("art. 36 KP");
        var many = await selector.SelectManyAsync(["art. 36 KP"]);
        var byLabels = await selector.SelectByLabelsAsync(["KP art. 36"]);

        Assert.Empty(selection.All);
        Assert.Empty(Assert.Single(many).All);
        Assert.Empty(byLabels.All);
        Assert.Equal((0, 0), (source.SearchCalls, source.FindCalls));
    }

    private static KnowledgeSelector Selector(
        IKnowledgeSource source, int topK = 15, int maxCitations = 10, int maxRemembered = 10, int previousTopK = 5) =>
        new(source, Options.Create(new KnowledgeOptions
        {
            TopK = topK, MaxCitations = maxCitations, MaxRemembered = maxRemembered, PreviousQueryTopK = previousTopK,
        }));

    // Find po etykiecie z listy; Search zwraca etykiety wybrane funkcją dla zapytania, w podanej kolejności.
    private sealed class StubKnowledgeSource(KnowledgeFragment[] fragments, Func<string, string[]> search) : IKnowledgeSource
    {
        public StubKnowledgeSource(KnowledgeFragment[] fragments, string[] searchResult) : this(fragments, _ => searchResult) { }

        public List<(string Query, int TopK)> Searches { get; } = [];

        public int SearchCalls { get; private set; }

        public int FindCalls { get; private set; }

        public IReadOnlyList<KnowledgeFragment> GetAll() => fragments;

        public Task<IReadOnlyList<KnowledgeFragment>> FindAsync(string label, CancellationToken cancellationToken = default) =>
            FindManyAsync([label], cancellationToken);

        public Task<IReadOnlyList<KnowledgeFragment>> FindManyAsync(IReadOnlyList<string> labels, CancellationToken cancellationToken = default)
        {
            FindCalls++;
            return Task.FromResult<IReadOnlyList<KnowledgeFragment>>(
                [.. labels.Select(KnowledgeLabel.Normalize).Distinct().SelectMany(label => fragments.Where(f => f.Source == label))]);
        }

        public async Task<IReadOnlyList<KnowledgeFragment>> SearchAsync(string query, int topK, CancellationToken cancellationToken = default) =>
            (await SearchManyAsync([new SearchQuery(query, topK)], cancellationToken))[0];

        public Task<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>> SearchManyAsync(
            IReadOnlyList<SearchQuery> queries, CancellationToken cancellationToken = default)
        {
            SearchCalls++;
            Searches.AddRange(queries.Select(q => (q.Text, q.TopK)));
            return Task.FromResult<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>>(
            [
                .. queries.Select(q => (IReadOnlyList<KnowledgeFragment>)[.. search(q.Text).SelectMany(label => fragments.Where(f => f.Source == label))]),
            ]);
        }
    }
}
