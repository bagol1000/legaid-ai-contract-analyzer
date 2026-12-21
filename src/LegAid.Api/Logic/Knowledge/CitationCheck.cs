using System.Text.Json;
using System.Text.RegularExpressions;
using LegAid.Api.Logic.Tools;
using LegAid.Api.Model;
using Microsoft.Extensions.AI;

namespace LegAid.Api.Logic.Knowledge;

// Sprawdzanie powołań w kodzie (ADR-0012, ADR-0004): etykiety, których agent nie dostał, znaczą, że podał przepis z pamięci.
// Na razie je oznaczamy, nie usuwamy (alternatywa w docs/PLAN-BAZA.md).
public static partial class CitationCheck
{
    // Etykiety z nawiasów kwadratowych w tekście modelu („[KP art. 151¹ § 1]” → „KP art. 151¹”), bez powtórzeń.
    public static IReadOnlyList<string> LabelsInText(string text) =>
        Labels(Brackets().Matches(text).Select(m => m.Groups[1].Value));

    // Etykiety w zapisie z bazy z etykiet albo powołań w dowolnym zapisie („art. 30 § 1 KP”, „KP art. 18³a”, „KP art. 151^1”),
    // bez powtórzeń. Najpierw CitationDetector (zna akty z bazy i zapisy numerów), a gdy nic nie znajdzie, sama etykieta:
    // nieznany akt też jest sprawdzany, bo model mógł go wymyślić.
    public static IReadOnlyList<string> Labels(IEnumerable<string> texts) =>
    [
        .. texts.SelectMany(text => CitationDetector.Find(text) is { Count: > 0 } found
                ? found
                : KnowledgeLabel.Normalize(text) is { } label ? [label] : [])
            .Distinct(),
    ];

    // Etykiety (w dowolnym zapisie), których nie ma wśród otrzymanych; bez powtórzeń, w kolejności wystąpienia.
    public static IReadOnlyList<string> Unverified(IEnumerable<string> labels, IReadOnlySet<string> given) =>
        [.. Labels(labels).Where(label => !given.Contains(label))];

    // Przepisy wskazane przez narzędzia do obliczeń (CalculationResult.Basis) w wynikach wywołań: liczą się jak otrzymane,
    // bo wynik policzył kod według tych przepisów. Wynik bywa obiektem albo JSON-em, zależnie od tego, kto go przekazuje.
    public static IReadOnlyList<string> ToolBasis(IEnumerable<AIContent> contents) =>
    [
        .. contents.OfType<FunctionResultContent>()
            .SelectMany(r => r.Result switch
            {
                CalculationResult result => result.Basis,
                JsonElement { ValueKind: JsonValueKind.Object } json when Basis(json) is { ValueKind: JsonValueKind.Array } basis =>
                    basis.EnumerateArray().Select(b => b.GetString() ?? ""),
                _ => [],
            })
            .Select(KnowledgeLabel.Normalize).OfType<string>()
            .Distinct(),
    ];

    // Etykiety ryzyka, których weryfikator mógł potrzebować i które sprawdzamy: podstawa prawna, opis i proponowane brzmienie.
    public static IReadOnlyList<string> Labels(ContractRisk risk) =>
        Labels([.. risk.LegalBasis, .. LabelsInText(risk.Problem), .. LabelsInText(risk.Suggestion)]);

    private static JsonElement? Basis(JsonElement json)
    {
        foreach (var property in json.EnumerateObject())
        {
            if (property.Name.Equals(nameof(CalculationResult.Basis), StringComparison.OrdinalIgnoreCase))
                return property.Value;
        }

        return null;
    }

    [GeneratedRegex(@"\[([^\[\]]+)\]")]
    private static partial Regex Brackets();
}
