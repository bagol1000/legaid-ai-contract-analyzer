using LegAid.KnowledgeBuilder.Parsing;
using LegAid.KnowledgeBuilder.Sejm;

namespace LegAid.KnowledgeBuilder;

/// <summary>Jeden wiersz knowledge/przepisy.jsonl.</summary>
/// <param name="Label">Etykieta jak w przepisy.txt, np. "KP art. 101²" albo "Rozporządzenie o minimalnym wynagrodzeniu 2026 § 1".</param>
/// <param name="Path">Tytuły jednostek nadrzędnych: księga, tytuł, dział, rozdział, oddział.</param>
/// <param name="Text">Treść z dopiskami o brzmieniu i zmianach, np. "[Brzmienie obowiązujące od 5 listopada 2026 r.]".</param>
/// <param name="Source">Tekst, z którego pochodzi brzmienie, np. "Dz.U. 2026 poz. 1245".</param>
/// <param name="ChangesNotInText">Nowelizacje aktu ogłoszone po tym tekście, więc w nim nieuwzględnione; pusta, gdy tekst jest aktualny.</param>
/// <param name="Part">Numer części długiego artykułu; wszystkie części mają tę samą etykietę, żeby powołanie było takie samo.</param>
/// <param name="Parts">Liczba części; 1, gdy artykuł nie był dzielony.</param>
/// <param name="Category">Obszar prawa z acts.json (albo z „Kategoria:” w rekordach ręcznych), np. "zatrudnienie".</param>
public sealed record KnowledgeRecord(
    string Label, string Act, IReadOnlyList<string> Path, string Text, string Source, IReadOnlyList<string> ChangesNotInText,
    int Part = 1, int Parts = 1, string? Category = null)
{
    // Ok. 1500 tokenów: dłuższy fragment rozmywa embedding i zajmuje za dużo miejsca w zapytaniu do modelu.
    public const int DefaultMaxChars = 6000;

    public static IReadOnlyList<KnowledgeRecord> From(
        ActInfo act, IReadOnlyList<Article> articles, IReadOnlyList<Amendment>? changesNotInText = null, int maxChars = DefaultMaxChars)
    {
        var source = Citation(act.Text);
        List<string> changes = [.. (changesNotInText ?? []).Select(c =>
            c.EntryIntoForce is { } date ? $"{Citation(c.Eli)}, w życie od {date:yyyy-MM-dd}" : Citation(c.Eli))];

        return [.. articles
            .Where(a => !a.Repealed)
            .SelectMany(a =>
            {
                var parts = ArticleSplitter.Split(a.Text, a.Unit == "art." ? $"Art. {a.Number}." : $"§ {a.Number}.", maxChars);
                return parts.Select((text, i) => new KnowledgeRecord(
                    $"{act.Label} {a.Unit} {a.Number}", act.Name, a.Path, text, source, changes, i + 1, parts.Count, act.Category));
            })];
    }

    // DU/2026/1245 → „Dz.U. 2026 poz. 1245”, MP/2026/368 → „M.P. 2026 poz. 368”.
    private static string Citation(string eli)
    {
        var parts = eli.Split('/');
        return $"{(parts[0] == "MP" ? "M.P." : "Dz.U.")} {parts[1]} poz. {parts[2]}";
    }
}
