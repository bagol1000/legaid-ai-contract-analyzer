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
    // Najpierw zapis etykiety z bazy (także nieznanego aktu, który model mógł wymyślić), potem inne zapisy („[art. 30 KP]”).
    public static IReadOnlyList<string> LabelsInText(string text) =>
    [
        .. Brackets().Matches(text)
            .SelectMany(m => KnowledgeLabel.Normalize(m.Groups[1].Value) is { } label ? [label] : CitationDetector.Find(m.Groups[1].Value))
            .Distinct(),
    ];

    // Etykiety (w dowolnym zapisie), których nie ma wśród otrzymanych; bez powtórzeń, w kolejności wystąpienia.
    public static IReadOnlyList<string> Unverified(IEnumerable<string> labels, IReadOnlySet<string> given) =>
        [.. labels.Select(KnowledgeLabel.Normalize).OfType<string>().Where(label => !given.Contains(label)).Distinct()];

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
