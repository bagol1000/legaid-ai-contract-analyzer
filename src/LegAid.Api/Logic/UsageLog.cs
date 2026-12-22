using Microsoft.Extensions.AI;

namespace LegAid.Api.Logic;

// Zużycie tokenów jednego wywołania modelu w logu, z nazwą agenta: koszt czatu i każdego kroku analizy umowy.
public static class UsageLog
{
    public static void LogUsage(this ILogger logger, string agent, ChatResponse response) =>
        logger.LogInformation(
            "{Agent}: model {Model}, {InputTokens} tokenów wejścia, {OutputTokens} tokenów wyjścia",
            agent,
            response.ModelId,
            response.Usage?.InputTokenCount,
            response.Usage?.OutputTokenCount);
}
