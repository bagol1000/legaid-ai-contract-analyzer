using System.Runtime.CompilerServices;
using LegAid.Api.Abstractions;
using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Logic.Prompts;
using LegAid.Api.Logic.Tools;
using LegAid.Api.Model;
using Microsoft.Extensions.AI;

namespace LegAid.Api.Logic;

public sealed class LegalAgent(
    IChatClient chatClient,
    AgentMessages agentMessages,
    KnowledgeSelector knowledge,
    IAnonymizer anonymizer,
    LegalTools tools,
    ILogger<LegalAgent> logger) : ILegalAgent
{
    // Ostatnie wiadomości rozmowy, które dostaje model; starsze pomijamy, żeby nie rósł koszt.
    private const int MaxHistoryTurns = 20;

    // Poprzednie pytanie szukamy jeszcze raz tylko, gdy jest krótkie: po analizie umowy czat dopisuje do rozmowy całą umowę,
    // a jej wektor liczyłby się dziesiątki sekund dla kilku przepisów (przepisy z raportu i tak wracają jako zapamiętane).
    private const int MaxPreviousQueryChars = 1000;

    public async Task<LegalAgentAnswer> AskAsync(
        string message,
        IReadOnlyList<ChatTurn>? history = null,
        CancellationToken cancellationToken = default)
    {
        var (messages, selection) = await BuildMessagesAsync(message, history, cancellationToken);
        var response = await chatClient.GetResponseAsync(messages, Options(), cancellationToken);

        LogUsage(response);

        return new LegalAgentAnswer(response.Text, response.ModelId,
            Unverified(response.Text, selection, response.Messages.SelectMany(m => m.Contents)));
    }

    public async IAsyncEnumerable<LegalAgentUpdate> AskStreamingAsync(
        string message,
        IReadOnlyList<ChatTurn>? history = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var (messages, selection) = await BuildMessagesAsync(message, history, cancellationToken);
        List<ChatResponseUpdate> updates = [];

        await foreach (var update in chatClient.GetStreamingResponseAsync(messages, Options(), cancellationToken))
        {
            updates.Add(update);

            if (!string.IsNullOrEmpty(update.Text))
            {
                yield return new LegalAgentTextDelta(update.Text);
            }
        }

        var response = updates.ToChatResponse();
        LogUsage(response);

        // Etykiety sprawdzamy dopiero na całym tekście: tekstu już wysłanego nie da się poprawić, więc czat je oznacza.
        yield return new LegalAgentCompleted(Unverified(response.Text, selection, updates.SelectMany(u => u.Contents)));
    }

    // Narzędzia do obliczeń; wywołuje je model, a UseFunctionInvocation w Program.cs wykonuje i odsyła wynik.
    private ChatOptions Options() => new() { Tools = tools.All };

    private async Task<(List<ChatMessage> Messages, KnowledgeSelection Selection)> BuildMessagesAsync(
        string message, IReadOnlyList<ChatTurn>? history, CancellationToken cancellationToken)
    {
        // Anonimizujemy całą rozmowę naraz i przed przycięciem historii, żeby ta sama osoba
        // miała ten sam znacznik we wszystkich wiadomościach i przy każdym pytaniu.
        var all = history ?? [];
        var texts = anonymizer.Anonymize([.. all.Select(t => t.Text), message]).Texts;
        var turns = all.Select((t, i) => (t.Role, Text: texts[i])).TakeLast(MaxHistoryTurns).ToList();
        var question = texts[^1];

        // Wariant D (docs/PLAN-BAZA.md): bieżące pytanie, poprzednie pytanie na dopytania typu „a co z § 7?”, powołania wprost
        // z całej rozmowy i przepisy powołane we wcześniejszych odpowiedziach (także w raporcie z umowy), najnowsze najpierw.
        // Wszystko z tekstu po anonimizacji.
        // Powołania: najpierw z bieżącego pytania, potem z wcześniejszych, od najnowszych (limit Knowledge:MaxCitations).
        var userTexts = turns.Where(t => t.Role == ChatTurnRole.User).Select(t => t.Text).Reverse().ToList();
        var selection = await knowledge.SelectAsync(new KnowledgeRequest(question)
        {
            PreviousQuery = userTexts.FirstOrDefault() is { Length: <= MaxPreviousQueryChars } previous ? previous : null,
            CitationText = string.Join("\n", [question, .. userTexts]),
            Remembered = [.. turns.Where(t => t.Role == ChatTurnRole.Assistant).Reverse().SelectMany(t => CitationCheck.LabelsInText(t.Text))],
        }, cancellationToken);

        var messages = agentMessages.Start(LegalAgentPrompts.System, selection);
        messages.AddRange(turns.Select(t => new ChatMessage(t.Role == ChatTurnRole.Assistant ? ChatRole.Assistant : ChatRole.User, t.Text)));
        messages.Add(new(ChatRole.User, question));

        return (messages, selection);
    }

    // Bez bazy (Knowledge:Enabled = false) agent odpowiada z wiedzy modelu i nie ma czego sprawdzać.
    private static IReadOnlyList<string> Unverified(string answer, KnowledgeSelection selection, IEnumerable<AIContent> contents)
    {
        if (selection.All.Count == 0)
            return [];

        var given = selection.Labels.Concat(CitationCheck.ToolBasis(contents)).ToHashSet();
        return CitationCheck.Unverified(CitationCheck.LabelsInText(answer), given);
    }

    private void LogUsage(ChatResponse response) =>
        logger.LogInformation(
            "Model {Model}: {InputTokens} tokenów wejścia, {OutputTokens} tokenów wyjścia",
            response.ModelId,
            response.Usage?.InputTokenCount,
            response.Usage?.OutputTokenCount);
}
