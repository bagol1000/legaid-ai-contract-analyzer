using LegAid.Api.Model;

public class KnowledgeLabelTests
{
    [Theory]
    [InlineData("KC art. 483", "KC art. 483")]
    [InlineData("KC art. 484 § 2", "KC art. 484")]
    [InlineData("KC art. 385³ pkt 23", "KC art. 385³")]
    [InlineData("KP art. 94³", "KP art. 94³")]
    [InlineData("Ustawa o ochronie praw lokatorów, art. 6 ust. 4", "Ustawa o ochronie praw lokatorów art. 6")]
    [InlineData("Rozporządzenie o minimalnym wynagrodzeniu 2027 § 1", "Rozporządzenie o minimalnym wynagrodzeniu 2027 § 1")]
    [InlineData("Ustawa o podatku dochodowym od osób fizycznych art. 22ł", "Ustawa o podatku dochodowym od osób fizycznych art. 22ł")]
    public void CutsEverythingAfterArticleNumber(string label, string expected)
    {
        Assert.Equal(expected, KnowledgeLabel.Normalize(label));
    }

    [Theory]
    [InlineData("KC art. 484 § 2", "KC")]
    [InlineData("Ustawa o ochronie praw lokatorów, art. 6", "Ustawa o ochronie praw lokatorów")]
    [InlineData("Rozporządzenie o minimalnym wynagrodzeniu 2027 § 1", "Rozporządzenie o minimalnym wynagrodzeniu 2027")]
    public void ActIsPartBeforeArticle(string label, string expected)
    {
        Assert.Equal(expected, KnowledgeLabel.Act(label));
    }

    // „art. 30 § 1 KP” to nie akt „art. 30” z paragrafem 1.
    [Theory]
    [InlineData("art. 30 § 1 KP")]
    [InlineData("§ 5 umowy § 2")]
    public void ArticleOrParagraphIsNotActName(string label)
    {
        Assert.Null(KnowledgeLabel.Normalize(label));
    }

    [Fact]
    public void TextWithoutArticleIsNotLabel()
    {
        Assert.Null(KnowledgeLabel.Normalize("Kodeks cywilny"));
    }
}
