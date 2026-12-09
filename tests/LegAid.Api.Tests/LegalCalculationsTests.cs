using LegAid.Api.Logic;
using LegAid.Api.Logic.Tools;

public class LegalCalculationsTests
{
    private static readonly Dictionary<int, MinimumWageRate> Rates = new()
    {
        [2026] = new(4806m, 31.40m),
        [2027] = new(4950m, 32.30m),
    };

    [Theory]
    [InlineData(3, "31 grudnia 2024 r.")]
    [InlineData(6, "31 grudnia 2027 r.")]
    public void LimitationOfTwoYearsOrMoreEndsOnLastDayOfYear(int years, string expectedEnd)
    {
        var result = LegalCalculations.LimitationEnd(new DateOnly(2021, 3, 15), years);

        Assert.Contains($"przedawnia się z końcem dnia {expectedEnd}", result.Result);
        Assert.Equal(["KC art. 118", "KC art. 120"], result.Basis);
    }

    [Fact]
    public void LimitationShorterThanTwoYearsEndsOnMatchingDate()
    {
        var result = LegalCalculations.LimitationEnd(new DateOnly(2026, 2, 10), 1);

        Assert.Contains("10 lutego 2027 r.", result.Result);
    }

    [Fact]
    public void LimitationRejectsYearsOutsideRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LegalCalculations.LimitationEnd(new DateOnly(2026, 1, 1), 0));
    }

    [Theory]
    // Środa 9 grudnia 2026: tygodnie od niedzieli 13 grudnia, koniec w sobotę 26 grudnia.
    [InlineData(5, 2026, 12, 9, "2 tygodnie", "26 grudnia 2026 r.")]
    // Wypowiedzenie złożone w niedzielę: liczymy od następnej niedzieli.
    [InlineData(0, 2026, 12, 13, "2 tygodnie", "2 stycznia 2027 r.")]
    [InlineData(6, 2026, 12, 9, "1 miesiąc", "31 stycznia 2027 r.")]
    [InlineData(35, 2026, 12, 9, "1 miesiąc", "31 stycznia 2027 r.")]
    [InlineData(36, 2026, 12, 9, "3 miesiące", "31 marca 2027 r.")]
    public void NoticePeriodDependsOnSeniorityAndEndsOnSaturdayOrMonthEnd(int months, int year, int month, int day, string length, string end)
    {
        var result = LegalCalculations.NoticePeriod(months, new DateOnly(year, month, day));

        Assert.Contains($"wynosi {length}", result.Result);
        Assert.Contains($"kończy się {end}", result.Result);
        Assert.Equal(["KP art. 36", "KP art. 30"], result.Basis);
    }

    [Fact]
    public void MonthlyWageBelowMinimumShowsShortfall()
    {
        var result = LegalCalculations.CheckMonthlyWage(4500m, 2027, 1m, Rates);

        Assert.Contains("4950,00 zł", result.Result);
        Assert.Contains("jest niższa od minimum o 450,00 zł", result.Result);
        Assert.Contains("Rozporządzenie o minimalnym wynagrodzeniu 2027 § 1", result.Basis);
    }

    [Fact]
    public void MonthlyMinimumIsProportionalToPartTime()
    {
        var result = LegalCalculations.CheckMonthlyWage(2475m, 2027, 0.5m, Rates);

        Assert.Contains("2475,00 zł", result.Result);
        Assert.Contains("nie jest niższa od minimum", result.Result);
    }

    [Fact]
    public void UnknownYearSaysSoInsteadOfGuessing()
    {
        var result = LegalCalculations.CheckMonthlyWage(5000m, 2030, 1m, Rates);

        Assert.Contains("Brak danych", result.Result);
        Assert.Contains("2026, 2027", result.Result);
        Assert.Empty(result.Basis);
    }

    [Fact]
    public void HourlyRateBelowMinimumShowsShortfall()
    {
        var result = LegalCalculations.CheckHourlyRate(30m, 2026, Rates);

        Assert.Contains("31,40 zł", result.Result);
        Assert.Contains("jest niższa od minimum o 1,40 zł", result.Result);
    }

    [Theory]
    [InlineData(1, "rok")]
    [InlineData(2, "lata")]
    [InlineData(5, "lat")]
    [InlineData(12, "lat")]
    [InlineData(22, "lata")]
    public void YearsAreDeclinedInPolish(int years, string expected)
    {
        Assert.Equal(expected, PolishFormat.Years(years));
    }
}
