using System.Text;
using System.Text.RegularExpressions;

namespace LegAid.KnowledgeBuilder.Parsing;

// Dzieli długi artykuł na części na granicach jednostek (paragraf, ustęp, punkt są w tekście od nowej linii).
// Jednostkę dłuższą od limitu tnie za średnikiem albo za zdaniem. Każda część zaczyna się od nagłówka artykułu
// z numerem części, np. „Art. 50. [część 2 z 4]”, żeby model wiedział, skąd fragment pochodzi.
public static class ArticleSplitter
{
    private static readonly Regex SentenceEnd = new(@"\. (?=\p{Lu})");

    public static IReadOnlyList<string> Split(string text, string header, int maxChars)
    {
        if (text.Length <= maxChars)
        {
            return [text];
        }

        List<string> chunks = [];
        var current = new StringBuilder();
        foreach (var (piece, newLine) in Pieces(text, maxChars))
        {
            if (current.Length > 0 && current.Length + 1 + piece.Length > maxChars)
            {
                chunks.Add(current.ToString());
                current.Clear();
            }

            if (current.Length > 0)
            {
                current.Append(newLine ? '\n' : ' ');
            }

            current.Append(piece);
        }

        chunks.Add(current.ToString());
        return [.. chunks.Select((chunk, i) => i == 0 && chunk.StartsWith(header)
            ? $"{header} [część 1 z {chunks.Count}]{chunk[header.Length..]}"
            : $"{header} [część {i + 1} z {chunks.Count}]\n{chunk}")];
    }

    // Linie tekstu; linia dłuższa od limitu pocięta na kawałki (newLine = false dla ciągu dalszego tej samej linii).
    private static IEnumerable<(string Piece, bool NewLine)> Pieces(string text, int maxChars)
    {
        foreach (var line in text.Split('\n'))
        {
            var rest = line;
            var newLine = true;
            while (rest.Length > maxChars)
            {
                var cut = CutPoint(rest[..maxChars]);
                yield return (rest[..cut].TrimEnd(), newLine);
                rest = rest[cut..].TrimStart();
                newLine = false;
            }

            yield return (rest, newLine);
        }
    }

    // Za ostatnim średnikiem, inaczej za ostatnim zdaniem, inaczej przy ostatniej spacji.
    private static int CutPoint(string window)
    {
        var semicolon = window.LastIndexOf("; ", StringComparison.Ordinal);
        if (semicolon > 0)
        {
            return semicolon + 1;
        }

        var sentence = SentenceEnd.Matches(window).LastOrDefault();
        if (sentence is not null)
        {
            return sentence.Index + 1;
        }

        var space = window.LastIndexOf(' ');
        return space > 0 ? space : window.Length;
    }
}
