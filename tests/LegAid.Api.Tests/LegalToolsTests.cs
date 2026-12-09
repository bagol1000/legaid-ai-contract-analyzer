using Microsoft.Extensions.AI;

// Narzędzia wywołane tak, jak wywołuje je model: po nazwie, z argumentami z JSON-a.
public class LegalToolsTests
{
    private static Task<object?> InvokeAsync(string name, AIFunctionArguments arguments) =>
        TestAgents.Tools.All.OfType<AIFunction>().Single(f => f.Name == name).InvokeAsync(arguments).AsTask();

    [Fact]
    public async Task MinimumWageToolComparesWithConfiguredRate()
    {
        var result = await InvokeAsync("sprawdz_minimalne_wynagrodzenie",
            new() { ["grossAmount"] = 4500m, ["year"] = 2026, ["fullTimeFraction"] = 1m });

        Assert.Contains("jest niższa od minimum o 306,00 zł", result?.ToString());
    }

    [Fact]
    public async Task LimitationToolAcceptsDateFromModel()
    {
        var result = await InvokeAsync("oblicz_przedawnienie", new() { ["dueDate"] = "2021-03-15", ["years"] = 3 });

        Assert.Contains("31 grudnia 2024 r.", result?.ToString());
    }

    [Fact]
    public async Task InvalidInputComesBackAsMessageForModel()
    {
        var result = await InvokeAsync("oblicz_przedawnienie", new() { ["dueDate"] = "2021-03-15", ["years"] = 0 });

        Assert.Contains("Błędne dane", result?.ToString());
    }
}
