using System.Text;
using System.Text.RegularExpressions;

namespace LegAid.Api.Logic.Knowledge;

// Powołania przepisów w tekście („art. 101¹ KP”, „art. 750 Kodeksu cywilnego”, „§ 2 rozporządzenia w sprawie świadectwa pracy”)
// zamienione na etykiety z bazy („KP art. 101¹”). Wyszukiwanie po znaczeniu nie rozumie numerów, więc powołane przepisy
// dokładamy po etykiecie (ADR-0012). Paragraf, ustęp i punkt ucinamy, bo baza trzyma cały artykuł.
public static partial class CitationDetector
{
    private const string SuperscriptDigits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
    private const string SuperscriptLetters = "ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖʳˢᵗᵘᵛʷˣʸᶻ";
    private const string LettersWithSuperscript = "abcdefghijklmnoprstuvwxyz"; // kolejno jak SuperscriptLetters (bez „q”)

    // Numer jednostki: „25”, „8a”, „22ł”, „101¹”, „18³ᵃ”, „101^1”, a przed kodeksem także „101 1” (indeks zgubiony przy kopiowaniu z PDF).
    private const string Number = NumberStart + @"(?=\s+(?:(?-i:KP|KC)(?!\p{L})|k\.\s?[pc]\.|kodeks))" + NumberEnd;

    // Ten sam numer w wyciętej już liście numerów: „101 1” jest wtedy na końcu listy, bo kodeks stał zaraz za nią.
    private const string NumberInList = NumberStart + @"\z" + NumberEnd;

    private const string NumberStart =
        @"\d+(?:[" + SuperscriptDigits + "]+[" + SuperscriptLetters + @"]*" +
        @"|\^\d+[a-z]{0,2}(?!\p{L})" +
        @"|\s[1-9][a-z]{0,2}";

    private const string NumberEnd = @"|[a-zł]{1,3}(?!\p{L}))?";

    // Najdłuższy odstęp między numerem a nazwą aktu („art. 8 ust. 1 pkt 3 lit. a i art. 9 KP”).
    private const int MaxGap = 150;

    // Akt przed numerem („KC art. 484”, „Ustawa o ochronie praw lokatorów, art. 6”) szukamy w tylu znakach wstecz.
    private const int MaxLookBehind = 300;

    private static readonly IReadOnlyList<(ActName Act, Regex At, Regex EndsWith)> Acts =
    [
        .. ActNames.All.Select(act =>
        {
            var names = string.Join("|", act.Patterns);
            return (act,
                new Regex(@"\G(?:" + names + ")", RegexOptions.IgnoreCase),
                new Regex(@"(?<!\p{L})(?:" + names + @")\s*,?\s*\z", RegexOptions.IgnoreCase));
        }),
    ];

    public static IReadOnlyList<string> Find(string text)
    {
        List<string> labels = [];

        foreach (Match mention in Mention().Matches(text))
        {
            var unit = mention.Groups["unit"].Value == "§" ? CitationUnit.Paragraph : CitationUnit.Article;
            var act = ActBefore(text, mention.Index) ?? ActAfter(text, mention.Index + mention.Length);
            if (act is null || act.Unit != unit)
                continue;

            var unitText = unit == CitationUnit.Article ? "art." : "§";
            foreach (var number in Numbers(mention.Groups["list"].Value))
            {
                var label = $"{act.Label} {unitText} {number}";
                if (!labels.Contains(label))
                    labels.Add(label);
            }
        }

        return labels;
    }

    private static ActName? ActBefore(string text, int index)
    {
        var before = text[Math.Max(0, index - MaxLookBehind)..index];
        return Acts.FirstOrDefault(a => a.EndsWith.IsMatch(before)).Act;
    }

    // Od końca numeru przechodzimy przez paragrafy, ustępy, punkty i kolejne artykuły, aż trafimy na nazwę aktu.
    private static ActName? ActAfter(string text, int start)
    {
        var position = start;
        while (position < text.Length && position - start <= MaxGap)
        {
            foreach (var (act, at, _) in Acts)
            {
                if (at.IsMatch(text, position))
                    return act;
            }

            var gap = GapToken().Match(text, position);
            if (!gap.Success || gap.Length == 0)
                return null;
            position += gap.Length;
        }

        return null;
    }

    // „25 i 25¹” → 25, 25¹; „385¹–385³” → 385¹, 385², 385³; „22-24” → 22, 23, 24.
    private static IEnumerable<string> Numbers(string list)
    {
        var parts = ListPart().Matches(list).Select(m => m.Value.Trim()).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            if (IsDash(parts[i]))
                continue;

            if (i + 2 < parts.Count && IsDash(parts[i + 1]))
            {
                foreach (var number in Range(Normalize(parts[i]), Normalize(parts[i + 2])))
                    yield return number;
                i += 2;
            }
            else if (!IsConnector(parts[i]))
            {
                yield return Normalize(parts[i]);
            }
        }
    }

    private static bool IsDash(string part) => part is "-" or "–" or "—";

    private static bool IsConnector(string part) => !char.IsDigit(part[0]);

    // Zakres rozwijamy tylko, gdy jest krótki i jednoznaczny; inaczej zostają same końce.
    private static IEnumerable<string> Range(string from, string to)
    {
        var a = NumberParts().Match(from);
        var b = NumberParts().Match(to);
        if (a.Groups["base"].Value == b.Groups["base"].Value && a.Groups["sup"].Length > 0 && b.Groups["sup"].Length > 0
            && a.Groups["rest"].Length == 0 && b.Groups["rest"].Length == 0)
        {
            var (first, last) = (FromSuperscript(a.Groups["sup"].Value), FromSuperscript(b.Groups["sup"].Value));
            if (last > first && last - first <= 10)
                return Enumerable.Range(first, last - first + 1).Select(n => a.Groups["base"].Value + ToSuperscript(n.ToString()));
        }
        else if (from.All(char.IsAsciiDigit) && to.All(char.IsAsciiDigit) && int.Parse(to) - int.Parse(from) is > 0 and <= 10)
        {
            return Enumerable.Range(int.Parse(from), int.Parse(to) - int.Parse(from) + 1).Select(n => n.ToString());
        }

        return [from, to];
    }

    // Zapis numeru jak w bazie: indeks górny jako znaki indeksu, litery po indeksie też w indeksie („18^3a” → „18³ᵃ”).
    private static string Normalize(string number)
    {
        var digits = number.TakeWhile(char.IsAsciiDigit).Count();
        var (head, tail) = (number[..digits], number[digits..]);
        if (tail.StartsWith('^') || tail.StartsWith(' '))
            return head + ToSuperscript(tail[1..].ToLowerInvariant());
        return head + tail.ToLowerInvariant();
    }

    private static string ToSuperscript(string value)
    {
        var result = new StringBuilder();
        foreach (var c in value)
        {
            var letter = LettersWithSuperscript.IndexOf(c);
            result.Append(char.IsAsciiDigit(c) ? SuperscriptDigits[c - '0'] : letter >= 0 ? SuperscriptLetters[letter] : c);
        }

        return result.ToString();
    }

    private static int FromSuperscript(string value) =>
        int.Parse(string.Concat(value.Select(c => (char)('0' + SuperscriptDigits.IndexOf(c)))));

    // „art.” albo „§”, potem numer lub lista numerów połączonych „i”, „oraz”, przecinkiem albo myślnikiem zakresu.
    [GeneratedRegex(@"(?<unit>(?<!\p{L})art\.|§)\s*(?<list>" + Number +
        @"(?:\s*(?:,|(?<!\p{L})(?:i|oraz|lub|albo)(?!\p{L})|[-–—])\s*" + Number + ")*)", RegexOptions.IgnoreCase)]
    private static partial Regex Mention();

    [GeneratedRegex(NumberInList + @"|[-–—]|,|\p{L}+", RegexOptions.IgnoreCase)]
    private static partial Regex ListPart();

    [GeneratedRegex(@"^(?<base>\d+)(?<sup>[" + SuperscriptDigits + "]*)(?<rest>.*)$")]
    private static partial Regex NumberParts();

    // Co może stać między numerem a nazwą aktu: odstępy, spójniki, „§ 1”, „ust. 2”, „pkt 3”, „lit. a”, „zd. 2”, kolejne „art. 9”.
    [GeneratedRegex(@"\G(?:\s+|[,;()]|(?:i|oraz|lub|albo|zd\.|zdanie|pierwsze|drugie|trzecie|ust\.|pkt|lit\.|art\.|§|w\s+zw\.\s+z)(?!\p{L})|"
        + Number + @"|[a-z](?![\p{L}.])|[-–—])", RegexOptions.IgnoreCase)]
    private static partial Regex GapToken();
}
