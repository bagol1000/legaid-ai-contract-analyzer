public class AgentMessagesTests
{
    [Fact]
    public void TodayIsPolishDateNotServerUtcDate()
    {
        // 23:30 UTC 22 listopada to już 00:30 23 listopada w Polsce.
        var messages = TestAgents.Messages(now: new DateTimeOffset(2026, 11, 22, 23, 30, 0, TimeSpan.Zero)).Start("instrukcje");

        Assert.StartsWith("Dzisiejsza data: 23 listopada 2026 r.", messages[^1].Text);
    }

    [Fact]
    public void GivesCutoffForRecentChangesSixMonthsBack()
    {
        // Model nie liczy sam „ostatnich 6 miesięcy”: dostaje gotową datę graniczną.
        var messages = TestAgents.Messages().Start("instrukcje");

        Assert.Equal(
            "Dzisiejsza data: 22 listopada 2026 r. Za niedawne uznaj zmiany obowiązujące od 22 maja 2026 r., a także te, które dopiero wejdą w życie.",
            messages[^1].Text);
    }

    [Fact]
    public void ConfiguredTodayOverridesClock()
    {
        // Clock:Today ustawia datę na stałe, np. w ewaluacji albo na pokazie.
        var messages = TestAgents.Messages(clockToday: new DateOnly(2026, 11, 1)).Start("instrukcje");

        Assert.StartsWith("Dzisiejsza data: 1 listopada 2026 r. Za niedawne uznaj zmiany obowiązujące od 1 maja 2026 r.", messages[^1].Text);
    }
}
