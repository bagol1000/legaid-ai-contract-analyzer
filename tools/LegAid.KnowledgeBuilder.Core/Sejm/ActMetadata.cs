using System.Globalization;
using System.Text.Json;

namespace LegAid.KnowledgeBuilder.Sejm;

/// <param name="Eli">Akt zmieniający, np. "DU/2026/1353".</param>
/// <param name="EntryIntoForce">Kiedy zmiana wchodzi w życie, według API.</param>
public sealed record Amendment(string Eli, DateOnly? EntryIntoForce);

// Odwołania aktu z API Sejmu: z metadanych (/eli/acts/DU/{rok}/{poz}, pole „references”, akt w „id”)
// albo z /eli/acts/DU/{rok}/{poz}/references (bez opakowania, akt w „act.ELI”).
public static class ActMetadata
{
    // Nowelizacje ogłoszone po tekście jednolitym (późniejszy rok albo dalsza pozycja w tym samym roku) nie są w nim uwzględnione.
    // Trzeba wtedy poczekać na nowy tekst jednolity albo dołożyć zmianę ręcznie.
    public static IReadOnlyList<Amendment> AmendmentsAfter(string json, string textEli)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var references = root.TryGetProperty("references", out var wrapped) ? wrapped : root;
        if (!references.TryGetProperty("Akty zmieniające", out var amendments))
        {
            return [];
        }

        var text = Position(textEli);
        return [.. amendments.EnumerateArray()
            .Select(a => new Amendment(
                (a.TryGetProperty("id", out var id) ? id : a.GetProperty("act").GetProperty("ELI")).GetString()!,
                a.TryGetProperty("date", out var date) && date.GetString() is { } d ? DateOnly.Parse(d, CultureInfo.InvariantCulture) : null))
            .Where(a => Position(a.Eli).CompareTo(text) > 0)];
    }

    private static (int Year, int Position) Position(string eli)
    {
        var parts = eli.Split('/'); // DU/2026/1244
        return (int.Parse(parts[1], CultureInfo.InvariantCulture), int.Parse(parts[2], CultureInfo.InvariantCulture));
    }
}
