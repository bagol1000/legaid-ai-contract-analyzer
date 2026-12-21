using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Logic.Prompts;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace LegAid.Api.Logic;

// Wspólny początek rozmowy każdego agenta: instrukcje roli, przy włączonej bazie reguły ze stałym rdzeniem, potem przepisy
// dobrane do sprawy (KnowledgeSelector), na końcu dzisiejsza data. Instrukcje, reguły i rdzeń są zawsze takie same, więc idą
// pierwsze i mogą trafić w cache promptu. Data zmienia się codziennie, więc jest osobno, na końcu. Model porównuje ją
// z dopiskami przy przepisach i wybiera obowiązujące brzmienie.
public sealed class AgentMessages(IOptions<KnowledgeOptions> knowledgeOptions, IOptions<ClockOptions> clockOptions, TimeProvider timeProvider)
{
    // Serwer w chmurze zwykle działa w UTC, a dzień, od którego zależy obowiązujące brzmienie, liczymy w Polsce.
    private static readonly TimeZoneInfo Poland = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    // Dzisiejsza data w Polsce albo stała data z Clock:Today.
    public DateOnly Today =>
        clockOptions.Value.Today ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Poland).DateTime);

    public List<ChatMessage> Start(string instructions, KnowledgeSelection knowledge)
    {
        List<ChatMessage> messages = [new(ChatRole.System, instructions)];

        if (knowledgeOptions.Value.Enabled)
        {
            messages.Add(new(ChatRole.System, LegalAgentPrompts.KnowledgeCore(knowledge.Core)));
            var selected = LegalAgentPrompts.KnowledgeSelected([.. knowledge.Cited, .. knowledge.Found], knowledge.All);
            if (selected.Length > 0)
                messages.Add(new(ChatRole.System, selected));
        }

        // Model niepewnie liczy „ostatnie 6 miesięcy”, więc datę graniczną niedawnych zmian podajemy gotową.
        messages.Add(new(ChatRole.System,
            $"Dzisiejsza data: {PolishFormat.Date(Today)} Za niedawne uznaj zmiany obowiązujące od {PolishFormat.Date(Today.AddMonths(-RecentChangeMonths))}, " +
            "a także te, które dopiero wejdą w życie."));
        return messages;
    }

    // Przez ile miesięcy model wspomina o zmianie przepisu (reguły w LegalAgentPrompts i ContractAnalysisPrompts).
    private const int RecentChangeMonths = 6;
}
