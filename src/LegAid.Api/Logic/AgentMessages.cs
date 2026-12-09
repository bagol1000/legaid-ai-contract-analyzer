using LegAid.Api.Abstractions;
using LegAid.Api.Logic.Prompts;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace LegAid.Api.Logic;

// Wspólny początek rozmowy każdego agenta: instrukcje roli, przy włączonej bazie wszystkie przepisy, na końcu dzisiejsza data.
// Baza idzie zaraz po instrukcjach, żeby początek zapytania był stały i mógł trafić w cache promptu. Data zmienia się
// codziennie, więc jest osobno, za bazą. Model porównuje ją z dopiskami przy przepisach i wybiera obowiązujące brzmienie.
public sealed class AgentMessages(
    IKnowledgeSource knowledgeSource, IOptions<KnowledgeOptions> knowledgeOptions, IOptions<ClockOptions> clockOptions, TimeProvider timeProvider)
{
    // Serwer w chmurze zwykle działa w UTC, a dzień, od którego zależy obowiązujące brzmienie, liczymy w Polsce.
    private static readonly TimeZoneInfo Poland = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");

    // Dzisiejsza data w Polsce albo stała data z Clock:Today.
    public DateOnly Today =>
        clockOptions.Value.Today ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Poland).DateTime);

    public List<ChatMessage> Start(string instructions)
    {
        List<ChatMessage> messages = [new(ChatRole.System, instructions)];

        if (knowledgeOptions.Value.Enabled)
        {
            messages.Add(new(ChatRole.System, LegalAgentPrompts.KnowledgeContext(knowledgeSource.GetAll())));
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
