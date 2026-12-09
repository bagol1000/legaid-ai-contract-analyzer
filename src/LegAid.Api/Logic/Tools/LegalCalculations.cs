namespace LegAid.Api.Logic.Tools;

/// <param name="Result">Wynik w zdaniu, np. „Roszczenie przedawni się z końcem dnia 31 grudnia 2027 r.”.</param>
/// <param name="Basis">Przepisy, na których opiera się obliczenie, z etykietami jak w bazie.</param>
public sealed record CalculationResult(string Result, IReadOnlyList<string> Basis);

/// <param name="Monthly">Minimalne wynagrodzenie za pracę w pełnym wymiarze, zł brutto.</param>
/// <param name="Hourly">Minimalna stawka godzinowa (umowy zlecenia i o świadczenie usług), zł brutto.</param>
public sealed record MinimumWageRate(decimal Monthly, decimal Hourly);

// Obliczenia, w których model się myli (daty, progi, kwoty). Czyste funkcje: dane wejściowe podaje model,
// przepis do zastosowania (np. liczbę lat przedawnienia) też wybiera model, a kod tylko liczy.
public static class LegalCalculations
{
    // KC art. 118: koniec terminu przedawnienia przypada na ostatni dzień roku kalendarzowego,
    // chyba że termin jest krótszy niż dwa lata. KC art. 112: termin w latach kończy się w dniu odpowiadającym datą początkowi.
    public static CalculationResult LimitationEnd(DateOnly dueDate, int years)
    {
        if (years is < 1 or > 20)
        {
            throw new ArgumentOutOfRangeException(nameof(years), "Termin przedawnienia podaj w latach, od 1 do 20.");
        }

        var end = dueDate.AddYears(years);
        if (years >= 2)
        {
            end = new DateOnly(end.Year, 12, 31);
        }

        return new($"Roszczenie wymagalne {PolishFormat.Date(dueDate)} przy terminie {years} {PolishFormat.Years(years)} przedawnia się z końcem dnia {PolishFormat.Date(end)}.",
            ["KC art. 118", "KC art. 120"]);
    }

    // KP art. 36 § 1: okres wypowiedzenia umowy na czas nieokreślony i określony zależy od stażu u tego pracodawcy.
    // KP art. 30 § 2¹: okres w tygodniach kończy się w sobotę, w miesiącach w ostatnim dniu miesiąca.
    // Tygodnie liczymy od niedzieli po dniu złożenia wypowiedzenia, miesiące od pierwszego dnia następnego miesiąca.
    public static CalculationResult NoticePeriod(int seniorityMonths, DateOnly noticeDate)
    {
        if (seniorityMonths < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seniorityMonths), "Staż nie może być ujemny.");
        }

        string length;
        DateOnly end;
        if (seniorityMonths < 6)
        {
            length = "2 tygodnie";
            var daysToSunday = noticeDate.DayOfWeek == DayOfWeek.Sunday ? 7 : 7 - (int)noticeDate.DayOfWeek;
            end = noticeDate.AddDays(daysToSunday + 13);
        }
        else
        {
            var months = seniorityMonths < 36 ? 1 : 3;
            length = months == 1 ? "1 miesiąc" : "3 miesiące";
            var lastMonth = new DateOnly(noticeDate.Year, noticeDate.Month, 1).AddMonths(months);
            end = lastMonth.AddMonths(1).AddDays(-1);
        }

        return new($"Przy stażu {seniorityMonths} mies. okres wypowiedzenia wynosi {length}; wypowiedzenie złożone {PolishFormat.Date(noticeDate)} kończy się {PolishFormat.Date(end)}.",
            ["KP art. 36", "KP art. 30"]);
    }

    // Ustawa o minimalnym wynagrodzeniu: przy niepełnym wymiarze minimum liczymy proporcjonalnie do etatu.
    public static CalculationResult CheckMonthlyWage(decimal grossAmount, int year, decimal fullTimeFraction, IReadOnlyDictionary<int, MinimumWageRate> rates)
    {
        if (fullTimeFraction is <= 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(fullTimeFraction), "Wymiar etatu podaj jako ułamek od 0 do 1, np. 0,5.");
        }

        if (!rates.TryGetValue(year, out var rate))
        {
            return NoRate(year, rates);
        }

        var minimum = decimal.Round(rate.Monthly * fullTimeFraction, 2);
        var verdict = grossAmount >= minimum ? "nie jest niższa od minimum" : $"jest niższa od minimum o {PolishFormat.Money(minimum - grossAmount)}";
        return new($"Minimalne wynagrodzenie w {year} r. przy wymiarze {fullTimeFraction:0.##} etatu to {PolishFormat.Money(minimum)} brutto; kwota {PolishFormat.Money(grossAmount)} {verdict}.",
            [$"Rozporządzenie o minimalnym wynagrodzeniu {year} § 1", "Ustawa o minimalnym wynagrodzeniu za pracę art. 6"]);
    }

    public static CalculationResult CheckHourlyRate(decimal grossRate, int year, IReadOnlyDictionary<int, MinimumWageRate> rates)
    {
        if (!rates.TryGetValue(year, out var rate))
        {
            return NoRate(year, rates);
        }

        var verdict = grossRate >= rate.Hourly ? "nie jest niższa od minimum" : $"jest niższa od minimum o {PolishFormat.Money(rate.Hourly - grossRate)}";
        return new($"Minimalna stawka godzinowa w {year} r. to {PolishFormat.Money(rate.Hourly)} brutto; stawka {PolishFormat.Money(grossRate)} {verdict}.",
            [$"Rozporządzenie o minimalnym wynagrodzeniu {year} § 2", "Ustawa o minimalnym wynagrodzeniu za pracę art. 8a"]);
    }

    private static CalculationResult NoRate(int year, IReadOnlyDictionary<int, MinimumWageRate> rates) =>
        new($"Brak danych o minimalnym wynagrodzeniu na {year} r.; znane lata: {string.Join(", ", rates.Keys.Order())}.", []);
}
