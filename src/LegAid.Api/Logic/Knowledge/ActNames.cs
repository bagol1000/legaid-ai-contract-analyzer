using System.Text.RegularExpressions;

namespace LegAid.Api.Logic.Knowledge;

public enum CitationUnit
{
    Article,   // „art. 25”: ustawy i kodeksy
    Paragraph  // „§ 3”: rozporządzenia
}

/// <summary>Akt z bazy i wyrażenia, którymi tekst go nazywa.</summary>
/// <param name="Label">Początek etykiety w bazie, jak w tools/LegAid.KnowledgeBuilder/acts.json, np. „KP”.</param>
/// <param name="Patterns">Fragmenty wyrażeń regularnych (bez rozróżniania wielkości liter) na nazwę aktu w tekście.</param>
public sealed record ActName(string Label, CitationUnit Unit, IReadOnlyList<string> Patterns);

// Nazwy aktów z acts.json w zapisach spotykanych w umowach i pytaniach (ADR-0012: powołania wykrywa kod).
// Test pilnuje, żeby każdy akt z acts.json był tutaj; nowy akt w bazie = nowy wpis.
public static class ActNames
{
    // „ustawy”, „ustawą”, „ustawie”, także z datą uchwalenia: „ustawy z dnia 30 maja 2014 r. o prawach konsumenta”.
    private const string Statute = @"ustaw\p{L}*\s+(?:z\s+dnia\s+\d{1,2}\s+\p{L}+\s+\d{4}\s*r\.\s*)?";

    // „rozporządzenia”, dalej organ i data, np. „rozporządzenia Ministra … z dnia 10 grudnia 2018 r. w sprawie …”,
    // ale nie przez koniec zdania (kropka i wielka litera; „r. w sprawie” to nie koniec zdania). (?-i:…), bo przy
    // IgnoreCase \p{Lu} pasuje też do małych liter.
    private const string Regulation = @"rozporządze\p{L}*\s+(?:(?:(?!\.\s+(?-i:\p{Lu}))[^;]){0,200}?\s)?";

    public static IReadOnlyList<ActName> All { get; } =
    [
        // „k.p.” i „k.c.”, ale nie „k.p.c.”, „k.p.k.”, „k.p.a.” (inne kodeksy).
        new("KP", CitationUnit.Article, [@"(?-i:KP)(?!\p{L})", @"k\.\s?p\.(?!\s?\p{L}\.)", @"kodeks\p{L}*\s+pracy"]),
        new("KC", CitationUnit.Article, [@"(?-i:KC)(?!\p{L})", @"k\.\s?c\.(?!\s?\p{L}\.)", @"kodeks\p{L}*\s+cywiln\p{L}*"]),

        StatuteNamed("Ustawa o minimalnym wynagrodzeniu za pracę"),
        StatuteNamed("Ustawa o zatrudnianiu pracowników tymczasowych"),
        StatuteNamed("Ustawa o systemie ubezpieczeń społecznych", abbreviations: ["u.s.u.s."]),
        StatuteNamed("Ustawa o prawach konsumenta", abbreviations: ["u.p.k."]),
        StatuteNamed("Ustawa o ochronie praw lokatorów", abbreviations: ["u.o.p.l."]),
        StatuteNamed("Ustawa o prawie autorskim", abbreviations: ["pr. aut.", "u.p.a.p.p."]),
        StatuteNamed("Ustawa o pracowniczych planach kapitałowych", abbreviations: ["u.p.p.k."]),
        StatuteNamed("Ustawa o zwolnieniach grupowych",
            ["o szczególnych zasadach rozwiązywania z pracownikami stosunków pracy z przyczyn niedotyczących pracowników"]),
        StatuteNamed("Ustawa o układach zbiorowych pracy"),
        StatuteNamed("Ustawa o przeciwdziałaniu opóźnieniom w transakcjach handlowych",
            ["o przeciwdziałaniu nadmiernym opóźnieniom w transakcjach handlowych"]),
        StatuteNamed("Ustawa o zwalczaniu nieuczciwej konkurencji", abbreviations: ["u.z.n.k."]),
        StatuteNamed("Ustawa o ochronie sygnalistów"),
        StatuteNamed("Ustawa o kredycie konsumenckim", abbreviations: ["u.k.k."]),
        StatuteNamed("Ustawa o ochronie konkurencji i konsumentów", abbreviations: ["u.o.k.k."]),
        StatuteNamed("Ustawa o podatku dochodowym od osób fizycznych", ["o PIT"], ["u.p.d.o.f."]),
        StatuteNamed("Ustawa o ochronie praw nabywcy lokalu", extraPatterns: [@"ustaw\p{L}*\s+deweloper\p{L}*"]),
        StatuteNamed("Ustawa o własności lokali", abbreviations: ["u.w.l."]),
        StatuteNamed("Ustawa o zakładowym funduszu świadczeń socjalnych", abbreviations: ["u.z.f.ś.s."]),
        StatuteNamed("Ustawa o związkach zawodowych"),

        RegulationNamed("Rozporządzenie o minimalnym wynagrodzeniu 2026",
            "w sprawie wysokości minimalnego wynagrodzenia za pracę oraz wysokości minimalnej stawki godzinowej w 2026 r."),
        RegulationNamed("Rozporządzenie o minimalnym wynagrodzeniu 2027",
            "w sprawie wysokości minimalnego wynagrodzenia za pracę oraz wysokości minimalnej stawki godzinowej w 2027 r."),
        RegulationNamed("Rozporządzenie o świadectwie pracy", "w sprawie świadectwa pracy"),
        RegulationNamed("Rozporządzenie o dokumentacji pracowniczej", "w sprawie dokumentacji pracowniczej"),
        RegulationNamed("Rozporządzenie o wynagrodzeniu za czas niewykonywania pracy",
            "w sprawie sposobu ustalania wynagrodzenia w okresie niewykonywania pracy"),
        RegulationNamed("Rozporządzenie o podróżach służbowych",
            "w sprawie należności przysługujących pracownikowi zatrudnionemu w państwowej lub samorządowej jednostce sfery budżetowej z tytułu podróży służbowej",
            "w sprawie podróży służbowych"),
        RegulationNamed("Rozporządzenie o zwolnieniach od pracy", "w sprawie sposobu usprawiedliwiania nieobecności w pracy"),
    ];

    // Etykieta „Ustawa o X” → „ustawy o X” w dowolnym przypadku; pełna nazwa zaczynająca się od X też pasuje.
    private static ActName StatuteNamed(
        string label, string[]? otherNames = null, string[]? abbreviations = null, string[]? extraPatterns = null) =>
        new(label, CitationUnit.Article,
        [
            .. new[] { label["Ustawa ".Length..] }.Concat(otherNames ?? []).Select(name => Statute + Phrase(name)),
            .. (abbreviations ?? []).Select(a => @"(?<!\p{L})" + Regex.Escape(a)),
            .. extraPatterns ?? [],
        ]);

    private static ActName RegulationNamed(string label, params string[] names) =>
        new(label, CitationUnit.Paragraph,
            [.. new[] { label["Rozporządzenie ".Length..] }.Concat(names).Select(name => Regulation + Phrase(name))]);

    // Słowa nazwy, między nimi dowolne odstępy (nazwy w umowach bywają łamane między wiersze).
    private static string Phrase(string words) => Regex.Escape(words).Replace(@"\ ", @"\s+");
}
