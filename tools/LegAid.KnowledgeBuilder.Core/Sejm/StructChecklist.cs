using System.Text.Json;
using LegAid.KnowledgeBuilder.Parsing;

namespace LegAid.KnowledgeBuilder.Sejm;

// Lista jednostek z /struct API Sejmu (tylko akty z HTML). Służy do sprawdzenia parsera PDF:
// różnice ze starszym tekstem jednolitym powinny wynikać tylko z nowelizacji.
public static class StructChecklist
{
    /// <param name="unit">"art." dla ustaw, "§" dla rozporządzeń (paragrafy poza artykułami).</param>
    public static IReadOnlyList<string> Parse(string json, string unit = "art.")
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement.EnumerateArray().ToList();
        // W tekście jednolitym part_1 to treść obwieszczenia, a akt jest w part_2. Bez części bierzemy całość.
        var act = root.Where(p => p.GetProperty("id").GetString() == "part_2").ToList() is { Count: > 0 } part2 ? part2 : root;
        var type = unit == "§" ? "para" : "arti";
        List<string> numbers = [];

        foreach (var element in act)
        {
            Walk(element, insideArticle: false);
        }

        return numbers;

        void Walk(JsonElement element, bool insideArticle)
        {
            var symbol = element.GetProperty("symbol").GetString()!;
            var elementType = element.GetProperty("type").GetString();
            // arti_18_3_c_a → 18³ᶜᵃ, arti_21a → 21a; zakresy uchylone razem (arti_266-280) pomijamy, parser też je pomija.
            if (elementType == type && !insideArticle && !symbol.Contains('-'))
            {
                var parts = symbol[(symbol.IndexOf('_') + 1)..].Split('_');
                numbers.Add(parts[0] + Superscript.ToUnicode(string.Concat(parts[1..])));
            }

            if (element.TryGetProperty("children", out var children))
            {
                foreach (var child in children.EnumerateArray())
                {
                    Walk(child, insideArticle || elementType == "arti");
                }
            }
        }
    }
}
