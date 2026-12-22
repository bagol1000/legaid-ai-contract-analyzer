using LegAid.KnowledgeBuilder;
using LegAid.KnowledgeBuilder.Embeddings;

public class EmbeddingTextTests
{
    private static KnowledgeRecord Record(string text = "Art. 25. § 1. Tekst.", params string[] path) =>
        new("KP art. 25", "Kodeks pracy", path, text, "Dz.U. 2026 poz. 1245", []);

    [Fact]
    public void PutsActAndPlaceInActBeforeText()
    {
        // Tak jak doc_text w tools/embedding-test/test_embeddings.py, którym mierzyliśmy wyszukiwanie.
        var text = EmbeddingText.For(Record("Art. 25. § 1. Tekst.", "Nawiązanie stosunku pracy", "Umowa o pracę"));

        Assert.Equal("Kodeks pracy, Nawiązanie stosunku pracy > Umowa o pracę\nArt. 25. § 1. Tekst.", text);
    }

    [Fact]
    public void UsesActAloneWhenRecordHasNoPath()
    {
        Assert.Equal("Kodeks pracy\nArt. 25. § 1. Tekst.", EmbeddingText.For(Record()));
    }

    [Fact]
    public void HashDependsOnModelAndText()
    {
        var hash = EmbeddingText.Hash("qwen3-embedding:4b", "tekst");

        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, EmbeddingText.Hash("qwen3-embedding:4b", "tekst"));
        Assert.NotEqual(hash, EmbeddingText.Hash("qwen3-embedding:4b-q8_0", "tekst"));
        Assert.NotEqual(hash, EmbeddingText.Hash("qwen3-embedding:4b", "tekst2"));
    }

    [Fact]
    public void BatchesRespectItemAndCharacterLimits()
    {
        string[] texts = ["aaaa", "bbbb", "cccc", "dddd", "eeeeeeeeee", "ff"];

        var batches = EmbeddingText.Batches(texts, maxChars: 9, maxItems: 2);

        Assert.Equal([["aaaa", "bbbb"], ["cccc", "dddd"], ["eeeeeeeeee"], ["ff"]], batches);
    }
}
