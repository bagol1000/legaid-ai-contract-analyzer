using System.Text.RegularExpressions;

namespace LegAid.KnowledgeBuilder.Parsing;

public enum FootnoteNoteKind
{
    /// <summary>Przypis o zmianie przepisu zamieniony na dopisek z datą.</summary>
    Dated,
    /// <summary>Przypis bez znanej formuły albo bez ustalonej daty: trafia do tekstu dosłownie.</summary>
    Verbatim,
    /// <summary>Przypis bez znaczenia dla treści, np. lista ogłoszonych zmian tekstu jednolitego.</summary>
    Dropped
}

/// <param name="Text">Dopisek bez nawiasów, np. "Brzmienie obowiązujące od 5 listopada 2026 r.".</param>
public sealed record FootnoteNote(string Text, FootnoteNoteKind Kind);

// Zamienia przypisy tekstu jednolitego na dopiski z datami, które parser wstawia przy przepisie.
// Datę bierzemy z przypisu („która weszła/wejdzie w życie z dniem …”) albo z przypisu, do którego odsyła
// („ustawy, o której mowa w odnośniku 6”). Które brzmienie obowiązuje dziś, ocenia model na podstawie dopisku i dzisiejszej daty.
public static class FootnoteNotes
{
    // Ustawa „weszła”, rozporządzenie „weszło”, przepis „wszedł”; przypis bywa samą formułą: „Wejdzie w życie z dniem …”.
    private static readonly Regex EntryIntoForce = new(@"[Ww](?:eszła|eszło|szedł|ejdzie|chodzi|eszły|ejdą) w życie z dniem (\d{1,2} \p{L}+ \d{4}) r\.");
    // Ustawa: „o której mowa”, rozporządzenie: „o którym mowa”.
    private static readonly Regex Reference = new(@"o (?:której|którym) mowa w odnośniku (\w+)");

    // Początek przypisu → dopisek; {0} to data. Część przed formułą („Zdanie drugie”) zostaje.
    private static readonly (Regex Pattern, string Note)[] Formulas =
    [
        (new(@"^(?:W tym brzmieniu obowiązuje|Obowiązuje) do wejścia w życie zmiany"), "Brzmienie obowiązujące do {0}"),
        (new(@"^(.+) w tym brzmieniu obowiązuje do wejścia w życie zmiany"), "{1} w tym brzmieniu obowiązuje do {0}"),
        (new(@"^Wejdzie w życie z dniem"), "Wchodzi w życie z dniem {0}"),
        (new(@"^W brzmieniu ustalonym przez"), "Brzmienie obowiązujące od {0}"),
        (new(@"^(.+) w brzmieniu ustalonym przez"), "{1} w brzmieniu obowiązującym od {0}"),
        (new(@"^Dodany przez"), "Dodany z dniem {0}"),
        (new(@"^(.+) (dodan[aey]) przez"), "{1} {2} z dniem {0}"),
        (new(@"^Ze zmian(?:ą|ami) wprowadzon(?:ą|ymi) przez"), "Zmieniony z dniem {0}"),
        (new(@"^(.+) ze zmian(?:ą|ami) wprowadzon(?:ą|ymi) przez"), "{1} zmienion{3} z dniem {0}"),
        (new(@"^(.+) (uchylon[aeyi]) przez"), "{1} {2} z dniem {0}"),
        (new(@"^Uchylony przez"), "Uchylony z dniem {0}"),
        (new(@"^Przez (?:art\.|§)"), "Zmiana z dniem {0}"),
    ];

    // Przypisy bez znaczenia dla treści i brzmienia: publikacje zmian, nowe nazwy organów, numeracja, historia aktu.
    private static readonly Regex Dropped = new(
        @"^(?:Zmian[ay] (?:tekstu jednolitego|wymienione[jg])|Niniejsz(?:a|ą) ustaw(?:a|ą) dokonuje|Niniejsze rozporządzenie (?:dokonuje|było poprzedzone)"
        + @"|Obecnie |Oznaczenie |Ustawa została ogłoszona|Rzeczpospolita Polska uzyskała członkostwo|Artykuł \S+ zawiera zmiany"
        + @"|(?:Ustawa|Rozporządzenie) z dnia \d{1,2} \p{L}+ \d{4} r\. [^.]*\(Dz\. U\.)");

    public static IReadOnlyDictionary<string, FootnoteNote> Resolve(IReadOnlyDictionary<string, string> footnotes) =>
        footnotes.ToDictionary(f => f.Key, f => Note(f.Value, footnotes));

    private static FootnoteNote Note(string text, IReadOnlyDictionary<string, string> footnotes)
    {
        if (Dropped.IsMatch(text))
        {
            return new(text, FootnoteNoteKind.Dropped);
        }

        foreach (var (pattern, note) in Formulas)
        {
            var match = pattern.Match(text);
            if (!match.Success)
            {
                continue;
            }

            var date = DateOf(text, footnotes, []);
            if (date is null)
            {
                break;
            }

            var until = note.Contains(" do {0}");
            var shown = PolishDate.Format(until ? date.Value.AddDays(-1) : date.Value);
            var prefix = match.Groups.Count > 1 ? match.Groups[1].Value : "";
            var verb = match.Groups.Count > 2 ? match.Groups[2].Value : "";
            return new(string.Format(note, shown, prefix, verb, Ending(prefix)), FootnoteNoteKind.Dated);
        }

        return new(text, FootnoteNoteKind.Verbatim);
    }

    // „Zdanie pierwsze” → „zmienione”, „Część wspólna” → „zmieniona”, „Ustęp” → „zmieniony”.
    private static string Ending(string prefix) =>
        prefix.Split(' ')[0] switch
        {
            "Zdanie" => "e",
            "Część" or "Litera" => "a",
            _ => "y"
        };

    private static DateOnly? DateOf(string text, IReadOnlyDictionary<string, string> footnotes, HashSet<string> visited)
    {
        var own = EntryIntoForce.Match(text);
        if (own.Success)
        {
            return PolishDate.Parse(own.Groups[1].Value);
        }

        var reference = Reference.Match(text);
        return reference.Success && visited.Add(reference.Groups[1].Value) && footnotes.TryGetValue(reference.Groups[1].Value, out var referenced)
            ? DateOf(referenced, footnotes, visited)
            : null;
    }
}
