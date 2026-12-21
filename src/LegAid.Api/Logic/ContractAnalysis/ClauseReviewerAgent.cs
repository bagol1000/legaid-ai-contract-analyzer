using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Logic.Prompts;
using LegAid.Api.Logic.Tools;
using LegAid.Api.Model;
using Microsoft.Extensions.AI;

namespace LegAid.Api.Logic.ContractAnalysis;

// Agent 2: ocenia jeden zapis umowy. Orkiestrator uruchamia go równolegle dla wszystkich zapisów.
public sealed class ClauseReviewerAgent(IChatClient chatClient, AgentMessages agentMessages, LegalTools tools, ILogger<ClauseReviewerAgent> logger)
{
    public async Task<IReadOnlyList<ContractRisk>> ReviewAsync(
        ContractOverview overview,
        ContractClause clause,
        KnowledgeSelection knowledge,
        CancellationToken cancellationToken = default)
    {
        var messages = agentMessages.Start(ContractAnalysisPrompts.Reviewer, knowledge);
        messages.Add(new(ChatRole.User, $"""
            Rodzaj umowy: {overview.ContractType}
            Streszczenie: {overview.Summary}

            Zapis do oceny ({clause.Label}):
            {clause.Text}
            """));

        // Narzędzia do obliczeń, np. czy pensja w umowie nie jest niższa od minimalnej.
        var response = await chatClient.GetResponseAsync<RiskList>(messages, new ChatOptions { Tools = tools.All }, cancellationToken: cancellationToken);
        logger.LogUsage($"Recenzent {clause.Label}", response);

        // Oznaczenie zapisu znamy, więc nie polegamy na tym, co wpisał model.
        return [.. response.Result.Risks.Select(r => r.ToRisk() with { Clause = clause.Label })];
    }
}
