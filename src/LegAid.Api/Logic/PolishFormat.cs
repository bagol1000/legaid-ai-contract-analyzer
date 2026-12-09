using System.Globalization;

namespace LegAid.Api.Logic;

// Daty, lata i kwoty zapisane tak, jak w polskich przepisach i odpowiedziach agentów.
public static class PolishFormat
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    // Format „d MMMM yyyy” daje w pl-PL miesiąc w dopełniaczu: „22 listopada 2026 r.”.
    public static string Date(DateOnly date) => date.ToDateTime(TimeOnly.MinValue).ToString("d MMMM yyyy", Polish) + " r.";

    // 1 rok, 2–4 lata (ale 12–14 lat), pozostałe lat.
    public static string Years(int years) =>
        years == 1 ? "rok" : years % 10 is >= 2 and <= 4 && years % 100 is < 12 or > 14 ? "lata" : "lat";

    // „4806,00 zł” bez separatora tysięcy, żeby model nie pomylił spacji z końcem liczby.
    public static string Money(decimal amount) => amount.ToString("0.00", Polish) + " zł";
}
