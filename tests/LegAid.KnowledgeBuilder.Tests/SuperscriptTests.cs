using LegAid.KnowledgeBuilder.Parsing;

public class SuperscriptTests
{
    [Theory]
    [InlineData("1", "¹")]
    [InlineData("30", "³⁰")]
    [InlineData("3a", "³ᵃ")]
    [InlineData("3ca", "³ᶜᵃ")]
    public void ConvertsDigitsAndLettersToUnicode(string index, string expected)
    {
        Assert.Equal(expected, Superscript.ToUnicode(index));
    }

    [Fact]
    public void RejectsCharactersWithoutSuperscriptForm()
    {
        // Unicode nie ma indeksu górnego „q”; lepiej przerwać niż zapisać zły numer.
        Assert.Throws<FormatException>(() => Superscript.ToUnicode("3q"));
    }

    [Fact]
    public void ConvertsBackForComparisons()
    {
        Assert.Equal("3ca", Superscript.FromUnicode("³ᶜᵃ"));
    }
}
