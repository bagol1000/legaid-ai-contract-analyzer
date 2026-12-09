using System.Text;
using System.Text.RegularExpressions;
using LegAid.KnowledgeBuilder.Pdf;

namespace LegAid.KnowledgeBuilder.Parsing;

/// <summary>Jednostka aktu: artykuł ustawy albo paragraf rozporządzenia.</summary>
/// <param name="Unit">"art." albo "§".</param>
/// <param name="Number">Numer z indeksem górnym, np. "18³ᵇ".</param>
/// <param name="Path">Tytuły jednostek nadrzędnych od najwyższej: księga, tytuł, dział, rozdział, oddział.</param>
/// <param name="Text">Cała jednostka z nagłówkiem; paragrafy, ustępy i punkty od nowej linii, przypisy jako dopiski w nawiasach.</param>
/// <param name="Page">Strona PDF-a, na której zaczyna się jednostka.</param>
public sealed record Article(string Unit, string Number, IReadOnlyList<string> Path, string Text, int Page, bool Repealed);

/// <param name="VerbatimFootnotes">Numery przypisów wstawionych do tekstu dosłownie (bez rozpoznanej formuły), do przejrzenia.</param>
public sealed record ParsedAct(IReadOnlyList<Article> Articles, IReadOnlyList<string> VerbatimFootnotes);

// Tnie linie tekstu aktu z Dziennika Ustaw na artykuły (w rozporządzeniach na paragrafy). Pomija wstęp obwieszczenia,
// nagłówki stron, zakresy uchylone razem („Art. 266–280.”) i załączniki. Przypisy (mniejsza czcionka) zamienia
// na dopiski przy przepisie, np. „[Brzmienie obowiązujące od 5 listopada 2026 r.]”.
public static class ActParser
{
    // Przypisy mają 9 pt przy tekście 10 pt.
    private const double FootnoteRatio = 0.95;
    private const string Sup = "[⁰¹²³⁴⁵⁶⁷⁸⁹ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖʳˢᵗᵘᵛʷˣʸᶻ]";
    private const string Refs = "(?:⟦[^⟧]+⟧)*";
    // Numer jednostki: cyfry, czasem litery (art. 21a, ustawy spoza kodeksów; po „l” jest „ł”: PIT art. 22ł)
    // i indeks górny (art. 18³ᶜᵃ, kodeksy).
    private const string Letters = "[a-zł]";
    private const string Num = @"\d+" + Letters + "{0,3}" + Sup + "*";

    private static readonly Regex PageHeader = new(@"^Dziennik Ustaw – \d+ – Poz\. \d+$");
    // Odnośnik przypisu bywa przed kropką albo za nią: „Art. 94³⟦28⟧.”, „Art. 18³ᶜᵃ.⟦10⟧”.
    private static readonly Regex ArticleHeading = new($@"^Art\. ({Num}){Refs}\.{Refs}(?:\s|$)");
    private static readonly Regex ParagraphHeading = new($@"^{Refs}§ ({Num}){Refs}\.{Refs}(?:\s|$)");
    private static readonly Regex RangeHeading = new($@"^Art\. {Num}\s?[–-]\s?{Num}{Refs}\.");
    private static readonly Regex Signature = new(@"^[^:]{3,150}: (?:\p{Lu}\. ?)+\p{Lu}[\p{L}-]+$");
    private static readonly Regex Annex = new(@"^Załącznik(?: nr \d+)? do ");
    private static readonly Regex NewUnit = new($@"^{Refs}(?:§ \d|{Num}\) |[a-z]{Sup}*\) |{Num}\. \p{{Lu}})");
    private static readonly Regex HyphenatedEnd = new(@"(\p{L}+)-$");
    private static readonly Regex FirstWord = new(@"^\p{Ll}\p{L}*");
    private static readonly Regex CompoundWord = new(@"\p{L}+(?:-\p{L}+)+");
    private static readonly Regex FootnoteStart = new(@"^⟦([^⟧]+)⟧\s*(.*)$");
    // Po indeksie górnym skład Dz.U. gubi spację przed numerem paragrafu: „art. 101¹ §1”.
    private static readonly Regex ParagraphWithoutSpace = new(@"§(?=\d)");
    private static readonly Regex RefsBeforeUnitLabel = new($@"(^|\n)((?:⟦[^⟧]+⟧)+)(§ {Num}\.|{Num}\)|[a-z]{Sup}*\))");
    private static readonly Regex RefsBeforeDot = new($@"(\d{Letters}{{0,3}}{Sup}*)((?:⟦[^⟧]+⟧)+)\.");
    private static readonly Regex Note = new(@" \[[^\]]*\]");

    // Poziomy podziału aktu, od najwyższego. Nagłówek poziomu zeruje poziomy niższe.
    private static readonly Regex[] Levels =
    [
        new(@"^(?:KSIĘGA|CZĘŚĆ) [\p{Lu}]+$"),
        new(@"^TYTUŁ [IVXLC]+[a-z]*$"),
        new(@"^(?:DZIAŁ|Dział) (?:[\p{Lu}]+|[IVXLC]+[a-z]*)$"),
        new(@"^(?:Rozdział|ROZDZIAŁ) [0-9IVXLC]+[a-z]*$"),
        new(@"^Oddział [0-9IVXLC]+[a-z]*$"),
    ];

    public static ParsedAct Parse(IReadOnlyList<TextLine> lines)
    {
        var (body, footnoteLines) = Split(lines);
        var compounds = body.SelectMany(l => CompoundWord.Matches(l.Text).Select(m => m.Value)).ToHashSet();
        var notes = FootnoteNotes.Resolve(Footnotes(footnoteLines, compounds));
        var articleMode = body.Any(l => ArticleHeading.IsMatch(l.Text));
        var unitHeading = articleMode ? ArticleHeading : ParagraphHeading;
        var unit = articleMode ? "art." : "§";

        List<Article> articles = [];
        HashSet<string> verbatim = [];
        var titles = new string[Levels.Length];
        Array.Fill(titles, "");
        var collecting = -1;
        var skipping = false;
        (string Number, int Page, List<string> Lines)? current = null;

        foreach (var line in body)
        {
            var text = line.Text;
            var plain = FootnoteMarker.Pattern().Replace(text, "");
            var level = Array.FindIndex(Levels, l => l.IsMatch(plain));
            // Tytuł bywa podobny do nagłówka tego samego poziomu: „KSIĘGA PIERWSZA” / „CZĘŚĆ OGÓLNA”.
            if (level >= 0 && level == collecting && titles[level] == "")
            {
                level = -1;
            }

            if (current is not null && (Signature.IsMatch(plain) || Annex.IsMatch(plain)))
            {
                break;
            }

            if (level >= 0)
            {
                Close();
                Array.Fill(titles, "", level, titles.Length - level);
                collecting = level;
            }
            else if (RangeHeading.IsMatch(text))
            {
                Close();
                (skipping, collecting) = (true, -1);
            }
            else if (unitHeading.Match(text) is { Success: true } heading)
            {
                Close();
                (skipping, collecting) = (false, -1);
                current = (heading.Groups[1].Value, line.Page, [text]);
            }
            else if (collecting >= 0)
            {
                titles[collecting] = $"{titles[collecting]} {plain}".Trim();
            }
            else if (!skipping)
            {
                current?.Lines.Add(text);
            }
        }

        Close();
        return new ParsedAct(articles, [.. verbatim.Order()]);

        void Close()
        {
            if (current is not var (number, page, articleLines))
            {
                return;
            }

            var text = ApplyNotes(Join(articleLines, compounds), notes, verbatim);
            var header = articleMode ? $"Art. {number}." : $"§ {number}.";
            var repealed = Note.Replace(text, "") == $"{header} (uchylony)";
            articles.Add(new Article(unit, number, [.. titles.Where(t => t != "")], text, page, repealed));
            current = null;
        }
    }

    // Linie aktu (od „USTAWA”/„ROZPORZĄDZENIE”, bez nagłówków stron) i linie przypisów (mniejsza czcionka, z całego dokumentu).
    private static (List<TextLine> Body, List<TextLine> Footnotes) Split(IReadOnlyList<TextLine> lines)
    {
        if (lines.Count == 0)
        {
            return ([], []);
        }

        // Rozmiar tekstu aktu bierzemy z nagłówków artykułów i paragrafów, bo wzór w załączniku bywa dłuższy od aktu.
        var headings = lines.Where(l => ArticleHeading.IsMatch(l.Text) || ParagraphHeading.IsMatch(l.Text)).ToList();
        var bodySize = (headings.Count > 0 ? headings : lines).GroupBy(l => Math.Round(l.FontSize, 1)).MaxBy(g => g.Count())!.Key;
        // Twarda spacja (U+00A0) w części PDF-ów psuje dopasowania przypisów („Niniejsze rozporządzenie było poprzedzone…”).
        var content = lines.Where(l => l.Text.Length > 0 && !PageHeader.IsMatch(l.Text))
            .Select(l => l with { Text = l.Text.Replace(' ', ' ') }).ToList();
        var body = content.Where(l => l.FontSize >= bodySize * FootnoteRatio).ToList();
        var footnotes = content.Where(l => l.FontSize < bodySize * FootnoteRatio).ToList();

        var start = body.FindIndex(l => l.Text == "USTAWA" || l.Text.StartsWith("ROZPORZĄDZENIE"));
        return (start > 0 ? body[start..] : body, footnotes);
    }

    // Przypis zaczyna się od odnośnika (⟦7⟧ Dodany przez…); linie bez odnośnika to jego ciąg dalszy, także na następnej stronie.
    private static Dictionary<string, string> Footnotes(List<TextLine> lines, HashSet<string> compounds)
    {
        Dictionary<string, List<string>> footnotes = [];
        List<string>? current = null;
        foreach (var line in lines)
        {
            var start = FootnoteStart.Match(line.Text);
            if (start.Success)
            {
                current = footnotes[start.Groups[1].Value] = [start.Groups[2].Value];
            }
            else
            {
                current?.Add(line.Text);
            }
        }

        return footnotes.ToDictionary(f => f.Key, f => Join(f.Value, compounds, newUnits: false));
    }

    // Odnośnik przed numerem jednostki („⟦5⟧§ 3.”) albo przed kropką po numerze („Art. 94³⟦28⟧.”) przenosimy za kropkę,
    // a potem zamieniamy na dopisek. Przypisy bez znaczenia (np. lista zmian tekstu jednolitego) znikają.
    private static string ApplyNotes(string text, IReadOnlyDictionary<string, FootnoteNote> notes, HashSet<string> verbatim)
    {
        text = RefsBeforeUnitLabel.Replace(text, "$1$3$2");
        text = RefsBeforeDot.Replace(text, "$1.$2");
        text = FootnoteMarker.Pattern().Replace(text, m =>
        {
            var id = m.Groups[1].Value;
            if (!notes.TryGetValue(id, out var note))
            {
                return "";
            }

            if (note.Kind == FootnoteNoteKind.Verbatim)
            {
                verbatim.Add(id);
                return $" [Przypis: {note.Text}]";
            }

            return note.Kind == FootnoteNoteKind.Dated ? $" [{note.Text}]" : "";
        });

        return Regex.Replace(text, " {2,}", " ").Replace(" \n", "\n");
    }

    // Skleja linie. Wyraz przeniesiony z dywizem sklejamy bez niego, chyba że w akcie występuje z dywizem
    // w środku linii (wtedy to wyraz złożony, np. „higieniczno-sanitarne”).
    private static string Join(List<string> lines, HashSet<string> compounds, bool newUnits = true)
    {
        var text = new StringBuilder(lines[0]);
        foreach (var line in lines.Skip(1))
        {
            var hyphenated = HyphenatedEnd.Match(text.ToString());
            var nextWord = FirstWord.Match(line);
            if (hyphenated.Success && nextWord.Success)
            {
                if (!compounds.Contains($"{hyphenated.Groups[1].Value}-{nextWord.Value}"))
                {
                    text.Length--;
                }

                text.Append(line);
            }
            else
            {
                text.Append(newUnits && NewUnit.IsMatch(line) ? '\n' : ' ').Append(line);
            }
        }

        return ParagraphWithoutSpace.Replace(text.ToString(), "§ ");
    }
}
