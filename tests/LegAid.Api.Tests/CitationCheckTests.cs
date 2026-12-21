using System.Text.Json;
using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Logic.Tools;
using Microsoft.Extensions.AI;

public class CitationCheckTests
{
    // Etykiety w nawiasach kwadratowych, tak jak model oznacza przepisy w tekście; dopiski i nawiasy bez przepisu pomijamy.
    [Fact]
    public void FindsLabelsInBrackets()
    {
        var labels = CitationCheck.LabelsInText(
            "Zgodnie z [KP art. 151¹ § 1] i [art. 30 KP] [Brzmienie obowiązujące od 5 listopada 2026 r.] oraz [OSOBA_1]; ponownie [KP art. 151¹].");

        Assert.Equal(["KP art. 151¹", "KP art. 30"], labels);
    }

    // Inne zapisy tego samego przepisu dają etykietę z bazy, a nie inny artykuł.
    [Theory]
    [InlineData("[art. 30 § 1 KP]", "KP art. 30")]
    [InlineData("[KP art. 18³a]", "KP art. 18³ᵃ")]
    [InlineData("[KP art. 151^1]", "KP art. 151¹")]
    public void OtherNotationsGiveBaseLabel(string text, string expected)
    {
        Assert.Equal([expected], CitationCheck.LabelsInText(text));
    }

    [Fact]
    public void LabelsNormalizesOtherNotations()
    {
        Assert.Equal(["KP art. 18³ᵃ", "KP art. 30", "Ustawa o czymś art. 5"], CitationCheck.Labels(["KP art. 18³a", "art. 30 § 1 KP", "Ustawa o czymś art. 5"]));
    }

    // Etykieta nieznanego aktu też jest sprawdzana (model mógł ją wymyślić).
    [Fact]
    public void UnknownActInBracketsIsLabel()
    {
        Assert.Equal(["Ustawa o czymś art. 5"], CitationCheck.LabelsInText("[Ustawa o czymś art. 5 ust. 2]"));
    }

    [Fact]
    public void UnverifiedAreLabelsAgentDidNotGet()
    {
        var unverified = CitationCheck.Unverified(["KP art. 151^1 § 2", "KC art. 999", "KC art. 999", "nie przepis"], new HashSet<string> { "KP art. 151¹" });

        Assert.Equal(["KC art. 999"], unverified);
    }

    // Przepisy wskazane przez narzędzie do obliczeń liczą się jak otrzymane: wynik policzył kod według tych przepisów.
    [Fact]
    public void ToolBasisComesFromFunctionResults()
    {
        var asObject = new FunctionResultContent("1", new CalculationResult("Okres wypowiedzenia: 3 miesiące.", ["KP art. 36 § 1", "KP art. 30 § 2¹"]));
        var asJson = new FunctionResultContent("2",
            JsonSerializer.SerializeToElement(new CalculationResult("Wynagrodzenie nie jest niższe od minimalnego.", ["Rozporządzenie o minimalnym wynagrodzeniu 2026 § 1"]),
                JsonSerializerOptions.Web));

        var basis = CitationCheck.ToolBasis([asObject, asJson, new TextContent("tekst")]);

        Assert.Equal(["KP art. 36", "KP art. 30", "Rozporządzenie o minimalnym wynagrodzeniu 2026 § 1"], basis);
    }
}
