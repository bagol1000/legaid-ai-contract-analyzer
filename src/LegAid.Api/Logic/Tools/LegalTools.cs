using System.ComponentModel;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace LegAid.Api.Logic.Tools;

// Kwoty z rozporządzeń o minimalnym wynagrodzeniu (sekcja MinimumWage w appsettings.json, klucz = rok).
// Co roku we wrześniu dochodzi rozporządzenie na kolejny rok: dopisać je tu i w tools/LegAid.KnowledgeBuilder/acts.json.
public sealed class MinimumWageOptions
{
    public const string SectionName = "MinimumWage";

    public Dictionary<string, MinimumWageRate> Rates { get; set; } = [];

    public IReadOnlyDictionary<int, MinimumWageRate> ByYear() => Rates.ToDictionary(r => int.Parse(r.Key), r => r.Value);
}

// Narzędzia, które model wywołuje sam (tool calling), gdy potrzebuje terminu albo porównania z minimum.
// Model wybiera przepis i dane wejściowe, a liczy kod (LegalCalculations), bo w datach i kwotach model się myli.
// Przy złych danych narzędzie zwraca opis błędu zamiast wyjątku, żeby model mógł poprawić wywołanie.
public sealed class LegalTools(IOptions<MinimumWageOptions> minimumWage)
{
    public IList<AITool> All =>
    [
        AIFunctionFactory.Create(LimitationEnd, "oblicz_przedawnienie"),
        AIFunctionFactory.Create(NoticePeriod, "oblicz_okres_wypowiedzenia"),
        AIFunctionFactory.Create(CheckMonthlyWage, "sprawdz_minimalne_wynagrodzenie"),
        AIFunctionFactory.Create(CheckHourlyRate, "sprawdz_minimalna_stawke_godzinowa"),
    ];

    [Description("Koniec terminu przedawnienia roszczenia według KC art. 118 (termin co najmniej dwuletni kończy się z końcem roku). " +
                 "Liczbę lat wybierz według przepisów: zwykle 6, roszczenia okresowe i związane z działalnością gospodarczą 3.")]
    private CalculationResult LimitationEnd(
        [Description("Dzień, w którym roszczenie stało się wymagalne, np. termin zapłaty faktury (RRRR-MM-DD).")] DateOnly dueDate,
        [Description("Termin przedawnienia w latach, od 1 do 20.")] int years) =>
        Safe(() => LegalCalculations.LimitationEnd(dueDate, years));

    [Description("Okres wypowiedzenia umowy o pracę na czas nieokreślony albo określony (KP art. 36 § 1) i dzień, w którym się kończy (KP art. 30 § 2¹). " +
                 "Nie dotyczy umowy na okres próbny.")]
    private CalculationResult NoticePeriod(
        [Description("Staż pracy u tego pracodawcy w pełnych miesiącach.")] int seniorityMonths,
        [Description("Dzień złożenia wypowiedzenia (RRRR-MM-DD).")] DateOnly noticeDate) =>
        Safe(() => LegalCalculations.NoticePeriod(seniorityMonths, noticeDate));

    [Description("Czy miesięczne wynagrodzenie brutto z umowy o pracę nie jest niższe od minimalnego w danym roku, proporcjonalnie do wymiaru etatu.")]
    private CalculationResult CheckMonthlyWage(
        [Description("Wynagrodzenie miesięczne brutto w złotych.")] decimal grossAmount,
        [Description("Rok, którego dotyczy wynagrodzenie.")] int year,
        [Description("Wymiar etatu jako ułamek: 1 = pełny etat, 0.5 = pół etatu.")] decimal fullTimeFraction) =>
        Safe(() => LegalCalculations.CheckMonthlyWage(grossAmount, year, fullTimeFraction, minimumWage.Value.ByYear()));

    [Description("Czy stawka godzinowa brutto z umowy zlecenia albo o świadczenie usług nie jest niższa od minimalnej w danym roku.")]
    private CalculationResult CheckHourlyRate(
        [Description("Stawka za godzinę brutto w złotych.")] decimal grossRate,
        [Description("Rok, którego dotyczy stawka.")] int year) =>
        Safe(() => LegalCalculations.CheckHourlyRate(grossRate, year, minimumWage.Value.ByYear()));

    private static CalculationResult Safe(Func<CalculationResult> calculate)
    {
        try
        {
            return calculate();
        }
        catch (ArgumentOutOfRangeException e)
        {
            return new($"Błędne dane: {e.Message.Split(" (Parameter")[0]}", []);
        }
    }
}
