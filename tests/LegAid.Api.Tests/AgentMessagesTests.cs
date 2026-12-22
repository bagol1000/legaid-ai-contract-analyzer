using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Logic.Prompts;
using LegAid.Api.Model;

public class AgentMessagesTests
{
    private static readonly KnowledgeFragment Core = new("KC art. 385¹", "Art. 385¹. § 1. Postanowienia umowy …");
    private static readonly KnowledgeFragment Found = new("KP art. 36", "Art. 36. § 1. Okres wypowiedzenia …");

    [Fact]
    public void TodayIsPolishDateNotServerUtcDate()
    {
        // 23:30 UTC 22 listopada to już 00:30 23 listopada w Polsce.
        var messages = TestAgents.Messages(now: new DateTimeOffset(2026, 11, 22, 23, 30, 0, TimeSpan.Zero)).Start("instrukcje", KnowledgeSelection.Empty);

        Assert.StartsWith("Dzisiejsza data: 23 listopada 2026 r.", messages[^1].Text);
    }

    [Fact]
    public void GivesCutoffForRecentChangesSixMonthsBack()
    {
        // Model nie liczy sam „ostatnich 6 miesięcy”: dostaje gotową datę graniczną.
        var messages = TestAgents.Messages().Start("instrukcje", KnowledgeSelection.Empty);

        Assert.Equal(
            "Dzisiejsza data: 22 listopada 2026 r. Za niedawne uznaj zmiany obowiązujące od 22 maja 2026 r., a także te, które dopiero wejdą w życie.",
            messages[^1].Text);
    }

    [Fact]
    public void ConfiguredTodayOverridesClock()
    {
        // Clock:Today ustawia datę na stałe, np. w ewaluacji albo na pokazie.
        var messages = TestAgents.Messages(clockToday: new DateOnly(2026, 11, 1)).Start("instrukcje", KnowledgeSelection.Empty);

        Assert.StartsWith("Dzisiejsza data: 1 listopada 2026 r. Za niedawne uznaj zmiany obowiązujące od 1 maja 2026 r.", messages[^1].Text);
    }

    // Instrukcje, reguły i stały rdzeń są zawsze takie same, więc idą pierwsze (cache promptu); przepisy dobrane do sprawy po nich.
    [Fact]
    public void CoreComesRightAfterInstructionsAndFoundAfterIt()
    {
        var messages = TestAgents.Messages().Start("instrukcje", new KnowledgeSelection([Core], [], [Found]));

        Assert.Equal(4, messages.Count);
        Assert.Equal("instrukcje", messages[0].Text);
        Assert.Equal(LegalAgentPrompts.KnowledgeCore([Core]), messages[1].Text);
        Assert.Contains("[KC art. 385¹]", messages[1].Text);
        Assert.DoesNotContain("KP art. 36", messages[1].Text);
        Assert.Contains("[KP art. 36]\nArt. 36.", messages[2].Text);
        Assert.StartsWith("Dzisiejsza data:", messages[3].Text);
    }

    [Fact]
    public void CitedComeBeforeFound()
    {
        var cited = new KnowledgeFragment("KP art. 101¹", "Art. 101¹. …");

        var text = TestAgents.Messages().Start("instrukcje", new KnowledgeSelection([Core], [cited], [Found]))[2].Text;

        Assert.True(text.IndexOf("[KP art. 101¹]") < text.IndexOf("[KP art. 36]"));
    }

    [Fact]
    public void OnlyCoreWhenNothingElseSelected()
    {
        var messages = TestAgents.Messages().Start("instrukcje", new KnowledgeSelection([Core], [], []));

        Assert.Equal(3, messages.Count);
    }

    [Fact]
    public void DisabledKnowledgeLeavesInstructionsAndDate()
    {
        var messages = TestAgents.Messages(knowledgeEnabled: false).Start("instrukcje", new KnowledgeSelection([Core], [], [Found]));

        Assert.Equal(2, messages.Count);
    }

    // Nowelizacje spoza tekstu jednolitego raz na akt, a nie przy każdym przepisie (PIT ma ich 15 przy 316 przepisach).
    [Fact]
    public void ListsActsWithChangesNotInTextOnce()
    {
        string[] changes = ["Dz.U. 2026 poz. 1296, w życie od 2026-11-06"];
        var part1 = new KnowledgeFragment("Ustawa o prawie autorskim art. 1", "Art. 1. [część 1 z 2] …", 1, 2) { ChangesNotInText = changes };
        var other = new KnowledgeFragment("Ustawa o prawie autorskim art. 2", "Art. 2. …") { ChangesNotInText = changes };

        var text = TestAgents.Messages().Start("instrukcje", new KnowledgeSelection([Core], [], [part1, other]))[2].Text;

        var note = text[text.IndexOf("Akty, których tekst")..];
        Assert.Contains("Ustawa o prawie autorskim: Dz.U. 2026 poz. 1296, w życie od 2026-11-06", note);
        Assert.Equal(1, note.Split("Dz.U. 2026 poz. 1296").Length - 1);
        Assert.DoesNotContain("KC", note);
    }
}
