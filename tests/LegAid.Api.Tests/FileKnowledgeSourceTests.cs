using LegAid.Api.Infrastructure.Knowledge;

public sealed class FileKnowledgeSourceTests : IDisposable
{
    private readonly string _path = Path.GetTempFileName();

    public FileKnowledgeSourceTests()
    {
        File.WriteAllLines(_path,
        [
            "Ustawa z dnia 23 kwietnia 1964 r. Kodeks cywilny",
            "Art. 483. § 1. Można zastrzec w umowie karę umowną.",
            "§ 2. Dłużnik nie może bez zgody wierzyciela zwolnić się z zobowiązania przez zapłatę kary umownej.",
            "Art. 484. § 1. W razie niewykonania zobowiązania kara umowna należy się wierzycielowi.",
        ]);
    }

    // Mała baza idzie do modelu cała (ADR-0003), więc wyszukiwanie zwraca wszystko, niezależnie od pytania.
    [Fact]
    public async Task SearchReturnsWholeSmallBase()
    {
        var found = await new FileKnowledgeSource(_path).SearchAsync("urlop wypoczynkowy", topK: 1);

        Assert.Equal(["KC art. 483", "KC art. 484"], found.Select(f => f.Source));
    }

    [Fact]
    public async Task FindIgnoresParagraphOfArticle()
    {
        var found = await new FileKnowledgeSource(_path).FindAsync("KC art. 483 § 2");

        var fragment = Assert.Single(found);
        Assert.Equal("KC art. 483", fragment.Source);
        Assert.Equal((1, 1), (fragment.Part, fragment.Parts));
    }

    [Fact]
    public async Task FindManyReturnsArticlesInOrderOfLabels()
    {
        var found = await new FileKnowledgeSource(_path).FindManyAsync(["KC art. 484", "KP art. 36", "KC art. 483 § 1"]);

        Assert.Equal(["KC art. 484", "KC art. 483"], found.Select(f => f.Source));
    }

    [Fact]
    public async Task FindReturnsEmptyForUnknownLabel()
    {
        Assert.Empty(await new FileKnowledgeSource(_path).FindAsync("KP art. 36"));
    }

    public void Dispose() => File.Delete(_path);
}
