using LegAid.Api.Logic;
using LegAid.Api.Logic.Prompts;
using LegAid.Api.Model;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

public class LegalAgentTests
{
    private readonly FakeKnowledgeSource _knowledge = new();
    private FakeChatClient _chat = new(_ => "Odpowiedź modelu");

    private LegalAgent CreateAgent(bool knowledgeEnabled = true) =>
        new(_chat, TestAgents.Messages(knowledgeEnabled), TestAgents.Selector(_knowledge, knowledgeEnabled),
            new FakeAnonymizer(), TestAgents.Tools, NullLogger<LegalAgent>.Instance);

    [Fact]
    public async Task SendsInstructionsKnowledgeHistoryAndMessage()
    {
        var answer = await CreateAgent().AskAsync("a co z § 7?",
            [new(ChatTurnRole.User, "umowa"), new(ChatTurnRole.Assistant, "analiza")]);

        var messages = Assert.Single(_chat.Calls);
        Assert.Equal([ChatRole.System, ChatRole.System, ChatRole.System, ChatRole.System, ChatRole.User, ChatRole.Assistant, ChatRole.User],
            messages.Select(m => m.Role));
        Assert.Equal(LegalAgentPrompts.System, messages[0].Text);
        Assert.Contains("[KC art. 385¹]", messages[1].Text);
        Assert.Contains("[KC art. 483]", messages[2].Text);
        Assert.StartsWith("Dzisiejsza data: 22 listopada 2026 r.", messages[3].Text);
        Assert.Equal("a co z § 7?", messages[^1].Text);
        Assert.Equal("Odpowiedź modelu", answer.Text);
    }

    // Wariant D: bieżące pytanie (15), poprzednie pytanie użytkownika (5) i przepisy powołane we wcześniejszych odpowiedziach.
    [Fact]
    public async Task SearchesCurrentAndPreviousQuestionAndRemembersCitedArticles()
    {
        await CreateAgent().AskAsync("a co z § 7?",
        [
            new(ChatTurnRole.User, "Ile wynosi okres wypowiedzenia po 4 latach?"),
            new(ChatTurnRole.Assistant, "Trzy miesiące [KP art. 36 § 1]."),
            new(ChatTurnRole.User, "Mam w umowie karę umowną."),
            new(ChatTurnRole.Assistant, "Kara umowna [KC art. 483] dotyczy …"),
        ]);

        Assert.Equal([new("a co z § 7?", 15), new("Mam w umowie karę umowną.", 5)], _knowledge.Searches);
        var byLabel = Assert.Single(_knowledge.Finds);
        Assert.Equal(["KC art. 483", "KP art. 36"], byLabel.Except(LegAid.Api.Logic.Knowledge.KnowledgeSelector.CoreLabels));
        var knowledge = Assert.Single(_chat.Calls)[2].Text;
        Assert.Contains("[KP art. 36]", knowledge);
    }

    // Powołania wprost wykrywamy w całej rozmowie, nie tylko w bieżącym pytaniu.
    [Fact]
    public async Task CitationsComeFromWholeConversation()
    {
        await CreateAgent().AskAsync("a jak to liczyć?", [new(ChatTurnRole.User, "Co mówi art. 36 KP?"), new(ChatTurnRole.Assistant, "Odpowiedź.")]);

        Assert.Contains("KP art. 36", Assert.Single(_knowledge.Finds));
    }

    // Powołania z bieżącego pytania mają pierwszeństwo przed wcześniejszymi (limit Knowledge:MaxCitations).
    [Fact]
    public async Task CitationsInQuestionComeFirst()
    {
        var contract = string.Join("\n", Enumerable.Range(1, 12).Select(i => $"§ {i}. Zgodnie z art. {i} KP."));

        await CreateAgent().AskAsync("A co mówi art. 94 KP?", [new(ChatTurnRole.User, contract), new(ChatTurnRole.Assistant, "Raport.")]);

        Assert.Equal("KP art. 94", Assert.Single(_knowledge.Finds).Except(LegAid.Api.Logic.Knowledge.KnowledgeSelector.CoreLabels).First());
    }

    // Poprzednie „pytanie” bywa całą umową (po analizie czat dopisuje ją do rozmowy): tylko krótkie pytania szukamy jeszcze raz.
    [Fact]
    public async Task LongPreviousTurnIsNotSearchedAgain()
    {
        await CreateAgent().AskAsync("a co z kaucją?", [new(ChatTurnRole.User, new string('x', 5000)), new(ChatTurnRole.Assistant, "Raport.")]);

        Assert.Equal(["a co z kaucją?"], _knowledge.Searches.Select(s => s.Text));
    }

    [Fact]
    public async Task SearchesAnonymizedText()
    {
        await CreateAgent().AskAsync("Czy Jan Kowalski może wypowiedzieć umowę?");

        Assert.Equal("Czy [OSOBA_1] może wypowiedzieć umowę?", Assert.Single(_knowledge.Searches).Text);
    }

    // Etykiety przepisów, których model nie dostał (podał z pamięci), oznaczamy w odpowiedzi.
    [Fact]
    public async Task ReportsLabelsModelDidNotGet()
    {
        _chat = new(_ => "Kara umowna [KC art. 483 § 1] i zwrot kaucji [Ustawa o ochronie praw lokatorów art. 6].");

        var answer = await CreateAgent().AskAsync("pytanie");

        Assert.Equal(["Ustawa o ochronie praw lokatorów art. 6"], answer.UnverifiedLabels);
    }

    [Fact]
    public async Task GivesModelCalculationTools()
    {
        await CreateAgent().AskAsync("pytanie");

        var tools = Assert.Single(_chat.Options)!.Tools!;
        Assert.Equal(
            ["oblicz_przedawnienie", "oblicz_okres_wypowiedzenia", "sprawdz_minimalne_wynagrodzenie", "sprawdz_minimalna_stawke_godzinowa"],
            tools.Select(t => t.Name));
    }

    [Fact]
    public async Task SkipsKnowledgeWhenDisabled()
    {
        _chat = new(_ => "Według [KP art. 36] …");

        var answer = await CreateAgent(knowledgeEnabled: false).AskAsync("pytanie");

        // Bez bazy zostają instrukcje i dzisiejsza data; nic nie szukamy i nie oznaczamy etykiet.
        Assert.Equal([ChatRole.System, ChatRole.System, ChatRole.User], Assert.Single(_chat.Calls).Select(m => m.Role));
        Assert.Empty(_knowledge.Searches);
        Assert.Empty(answer.UnverifiedLabels);
    }

    [Fact]
    public async Task SendsOnlyLast20Turns()
    {
        var history = Enumerable.Range(1, 25).Select(i => new ChatTurn(ChatTurnRole.User, $"wiadomość {i}")).ToList();

        await CreateAgent().AskAsync("pytanie", history);

        var messages = Assert.Single(_chat.Calls);
        Assert.Equal(4 + 20 + 1, messages.Count);
        Assert.Equal("wiadomość 6", messages[4].Text);
    }

    [Fact]
    public async Task AnonymizesHistoryAndMessageBeforeSendingToModel()
    {
        await CreateAgent().AskAsync("Czy Jan Kowalski może wypowiedzieć umowę?", [new(ChatTurnRole.User, "Wynajmuje mi Jan Kowalski.")]);

        var messages = Assert.Single(_chat.Calls);
        Assert.DoesNotContain(messages, m => m.Text.Contains("Jan Kowalski"));
        Assert.Equal("Czy [OSOBA_1] może wypowiedzieć umowę?", messages[^1].Text);
    }

    // Tekst przychodzi kawałkami, a na końcu lista etykiet, których model nie dostał.
    [Fact]
    public async Task StreamsAnswerInChunksThenUnverifiedLabels()
    {
        _chat = new(_ => "Według [KP art. 999] tak.");
        List<LegalAgentUpdate> updates = [];
        await foreach (var update in CreateAgent().AskStreamingAsync("pytanie"))
        {
            updates.Add(update);
        }

        var chunks = updates.OfType<LegalAgentTextDelta>().Select(d => d.Text).ToList();
        Assert.True(chunks.Count > 1);
        Assert.Equal("Według [KP art. 999] tak.", string.Concat(chunks).Trim());
        Assert.Equal(["KP art. 999"], Assert.IsType<LegalAgentCompleted>(updates[^1]).UnverifiedLabels);
    }
}
