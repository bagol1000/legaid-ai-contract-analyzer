using LegAid.Api.Infrastructure.Knowledge;
using LegAid.Api.Model;

public class SearchRankingTests
{
    [Fact]
    public void ShortQueryIsOneChunk()
    {
        Assert.Equal(["okres próbny na 6 miesięcy"], QueryChunks.Split("okres próbny na 6 miesięcy", maxChars: 100));
    }

    [Fact]
    public void LongQueryIsSplitAtLines()
    {
        var lines = Enumerable.Range(1, 30).Select(i => $"{i}. Pracownik zobowiązuje się do czegoś numer {i}.").ToList();

        var chunks = QueryChunks.Split(string.Join("\n", lines), maxChars: 200);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk => Assert.True(chunk.Length <= 200));
        Assert.Equal(lines, chunks.SelectMany(chunk => chunk.Split('\n')));
    }

    [Fact]
    public void LineLongerThanLimitIsSplitAtSpaces()
    {
        var words = Enumerable.Range(1, 100).Select(i => $"słowo{i}").ToList();

        var chunks = QueryChunks.Split(string.Join(" ", words), maxChars: 50);

        Assert.All(chunks, chunk => Assert.True(chunk.Length <= 50));
        Assert.Equal(words, chunks.SelectMany(chunk => chunk.Split(' ')));
    }

    [Fact]
    public void WordLongerThanLimitIsCut()
    {
        var chunks = QueryChunks.Split(new string('x', 120), maxChars: 50);

        Assert.Equal([50, 50, 20], chunks.Select(c => c.Length));
    }

    // Wektory wielu zapytań w kilku żądaniach do Ollamy, żeby jedno nie przekroczyło limitu czasu.
    [Fact]
    public void BatchesRespectCharsAndItems()
    {
        string[] texts = ["aaaa", "bbbb", "cc", "dddddddddd", "e", "f", "g"];

        var batches = QueryChunks.Batches(texts, maxChars: 8, maxItems: 2);

        Assert.Equal([(0, 2), (2, 1), (3, 1), (4, 2), (6, 1)], batches);
    }

    // Części długiego artykułu i trafienia z kilku kawałków zapytania liczą się raz, według najlepszego dopasowania.
    [Fact]
    public void BestLabelsKeepsClosestHitPerLabel()
    {
        SearchHit[] hits =
        [
            new(10, "KP art. 25", 0.30),
            new(20, "Ustawa o PIT art. 21", 0.20), // część 3
            new(21, "Ustawa o PIT art. 21", 0.10), // część 4, bliżej
            new(30, "KP art. 36", 0.25),
            new(10, "KP art. 25", 0.05),           // ten sam rekord z drugiego kawałka zapytania
        ];

        var best = SearchRanking.BestLabels(hits, topK: 2);

        Assert.Equal([new SearchHit(10, "KP art. 25", 0.05), new SearchHit(21, "Ustawa o PIT art. 21", 0.10)], best);
    }

    [Fact]
    public void RowsAreOrderedByRankThenByPositionInAct()
    {
        SearchHit[] ranking = [new(21, "Ustawa o PIT art. 21", 0.1), new(10, "KP art. 25", 0.2)];
        KnowledgeRow[] rows =
        [
            new(10, new("KP art. 25", "okres próbny")),
            new(21, new("Ustawa o PIT art. 21", "część 4", 4, 22)),
            new(18, new("Ustawa o PIT art. 21", "część 1", 1, 22)),
        ];

        var ordered = SearchRanking.InRankOrder(rows, ranking);

        Assert.Equal(["część 1", "część 4", "okres próbny"], ordered.Select(f => f.Text));
    }
}
