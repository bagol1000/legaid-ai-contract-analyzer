using System.Globalization;

namespace LegAid.KnowledgeBuilder.Parsing;

// Daty w tekstach ustaw: „5 listopada 2026 r.” (miesiąc w dopełniaczu).
public static class PolishDate
{
    private static readonly string[] Months =
        ["stycznia", "lutego", "marca", "kwietnia", "maja", "czerwca", "lipca", "sierpnia", "września", "października", "listopada", "grudnia"];

    /// <param name="text">Np. "5 listopada 2026", bez „r.”.</param>
    public static DateOnly Parse(string text)
    {
        var parts = text.Split(' ');
        var month = Array.IndexOf(Months, parts[1]);
        if (parts.Length != 3 || month < 0)
        {
            throw new FormatException($"Nieznana data: „{text}”.");
        }

        return new DateOnly(int.Parse(parts[2], CultureInfo.InvariantCulture), month + 1, int.Parse(parts[0], CultureInfo.InvariantCulture));
    }

    public static string Format(DateOnly date) => $"{date.Day} {Months[date.Month - 1]} {date.Year} r.";
}
