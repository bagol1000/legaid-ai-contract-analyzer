using System.Text;
using System.Text.RegularExpressions;
using LegAid.KnowledgeBuilder.Parsing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace LegAid.KnowledgeBuilder.Pdf;

/// <param name="FontSize">Najczęstszy rozmiar liter w linii; przypisy na dole strony są mniejsze od tekstu.</param>
public sealed record TextLine(int Page, double FontSize, string Text);

// Składa linie z liter PDF-a z Dziennika Ustaw. Mała, podniesiona litera należy do linii pod nią:
// w nawiasach kwadratowych to indeks górny (18[3b] → 18³ᵇ), z „)” na końcu to odnośnik przypisu (7) → ⟦7⟧).
// We wstępie obwieszczenia indeksy są bez nawiasów, więc małe cyfry doklejone do wyrazu też są indeksem (302¹, m²).
public static partial class PdfTextReader
{
    // Mała litera: poniżej tej części najczęstszego rozmiaru na stronie (6,5 pt przy 10 pt; przypisy 9 pt to nie są małe litery).
    private const double SmallRatio = 0.8;
    // Litery tej samej linii mają linię bazową co najwyżej tyle punktów od siebie.
    private const double LineTolerance = 1.5;
    // Mała litera jest podniesiona nad swoją linię o tyle punktów (w Dz.U. ok. 3,5).
    private const double MinRise = 0.5, MaxRise = 6;
    // Przerwa między literami większa niż ta część rozmiaru czcionki to spacja, nawet bez znaku spacji.
    private const double MissingSpaceRatio = 0.15;

    public static IReadOnlyList<TextLine> Read(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return [.. document.GetPages().SelectMany(ReadPage)];
    }

    private static IEnumerable<TextLine> ReadPage(Page page)
    {
        if (page.Letters.Count == 0)
        {
            yield break;
        }

        var pageSize = MostCommon(page.Letters);
        var lines = GroupIntoLines(page.Letters.Where(l => l.PointSize >= pageSize * SmallRatio));

        foreach (var small in page.Letters.Where(l => l.PointSize < pageSize * SmallRatio))
        {
            // Spacja bywa mała (6,5 pt za pogrubionym „Art. 24a.”), także podniesiona jak odnośnik. To zwykły odstęp, nie indeks.
            if (string.IsNullOrWhiteSpace(small.Value))
            {
                lines.Where(line => small.StartBaseLine.Y - line.Y is > -LineTolerance and < MaxRise)
                    .MinBy(line => Math.Abs(small.StartBaseLine.Y - line.Y))
                    ?.Letters.Add(small);
                continue;
            }

            // Małe litery bez linii pod spodem (np. odnośniki przy przypisach poza tekstem) pomijamy.
            lines.Where(line => small.StartBaseLine.Y - line.Y is > MinRise and < MaxRise)
                .MinBy(line => small.StartBaseLine.Y - line.Y)
                ?.Small.Add(small);
        }

        foreach (var line in lines)
        {
            yield return new TextLine(page.Number, MostCommon(line.Letters), Render(line));
        }
    }

    private static List<Line> GroupIntoLines(IEnumerable<Letter> letters)
    {
        List<Line> lines = [];
        foreach (var letter in letters.OrderByDescending(l => l.StartBaseLine.Y))
        {
            if (lines.Count > 0 && lines[^1].Y - letter.StartBaseLine.Y < LineTolerance)
            {
                lines[^1].Letters.Add(letter);
            }
            else
            {
                lines.Add(new Line(letter.StartBaseLine.Y, [letter], []));
            }
        }

        return lines;
    }

    private static string Render(Line line)
    {
        var letters = line.Letters.Select(l => (Letter: l, IsSmall: false))
            .Concat(line.Small.Select(l => (Letter: l, IsSmall: true)))
            .OrderBy(x => x.Letter.StartBaseLine.X);

        var text = new StringBuilder();
        var small = new StringBuilder();
        Letter? previous = null;
        foreach (var (letter, isSmall) in letters)
        {
            if (isSmall)
            {
                small.Append(letter.Value);
                continue;
            }

            FlushSmall();
            // Niektóre PDF-y robią odstęp przesunięciem liter, bez znaku spacji: „Art. 47.§ 1.”.
            if (previous is not null && !string.IsNullOrWhiteSpace(previous.Value) && !string.IsNullOrWhiteSpace(letter.Value)
                && letter.StartBaseLine.X - previous.EndBaseLine.X > letter.PointSize * MissingSpaceRatio)
            {
                text.Append(' ');
            }

            text.Append(letter.Value);
            previous = letter;
        }

        FlushSmall();
        return text.ToString().Trim();

        void FlushSmall()
        {
            if (small.Length > 0)
            {
                text.Append(ClassifySmall(small.ToString(), text));
                small.Clear();
                // Miejsce zajęte przez indeks albo odnośnik to nie brakująca spacja: „18³ᵇ.”, a nie „18³ᵇ .”.
                previous = null;
            }
        }
    }

    private static string ClassifySmall(string small, StringBuilder before)
    {
        var bracketed = BracketedIndex().Match(small);
        if (bracketed.Success)
        {
            return Superscript.ToUnicode(bracketed.Groups[1].Value) + ClassifySmall(small[bracketed.Length..], before);
        }

        var references = FootnoteReferences().Match(small.Trim());
        if (references.Success)
        {
            return string.Concat(references.Groups[1].Captures.Select(c => FootnoteMarker.Of(c.Value)));
        }

        var gluedToWord = before.Length > 0 && char.IsLetterOrDigit(before[^1]);
        return gluedToWord && PlainIndex().IsMatch(small) ? Superscript.ToUnicode(small) : "";
    }

    private static double MostCommon(IEnumerable<Letter> letters) =>
        letters.GroupBy(l => Math.Round(l.PointSize, 1)).MaxBy(g => g.Count())!.Key;

    private sealed record Line(double Y, List<Letter> Letters, List<Letter> Small);

    [GeneratedRegex(@"^\[([0-9a-z]+)\]")]
    private static partial Regex BracketedIndex();

    [GeneratedRegex(@"^[0-9]+[a-z]*$")]
    private static partial Regex PlainIndex();

    // Jeden lub kilka odnośników: „7)”, „a)”, „*)”, „5)6)”.
    [GeneratedRegex(@"^(?:([0-9]+|[a-z]|\*+)\))+$")]
    private static partial Regex FootnoteReferences();
}
