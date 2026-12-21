using System.Text.Json;
using LegAid.Api.Logic.ContractAnalysis;
using LegAid.Api.Logic.Prompts;
using LegAid.Api.Model;
using Microsoft.Extensions.AI;

public class ContractAnalyzerTests
{
    private const string Contract = """
        UMOWA NAJMU zawarta z Jan Kowalski
        § 1. Przedmiotem najmu jest lokal.
        § 5. Za każdy dzień opóźnienia w zapłacie czynszu Najemca zapłaci karę umowną 1000 zł.
        § 6. Wynajmujący może wypowiedzieć umowę w każdym czasie.
        """;

    [Fact]
    public async Task RunsAgentsInOrderAndBuildsReport()
    {
        var chat = new FakeChatClient(Respond);

        var updates = await AnalyzeAsync(chat, Contract);

        Assert.Equal(
            ["Anonymizing", "Analyzing", "Reviewing 0/3", "Reviewing 1/3", "Reviewing 2/3", "Reviewing 3/3", "Verifying"],
            updates.OfType<ContractAnalysisProgress>().Select(p => p.Stage == ContractAnalysisStage.Reviewing
                ? $"Reviewing {p.Completed}/{p.Total}" : p.Stage.ToString()));

        var report = Assert.IsType<ContractAnalysisCompleted>(updates[^1]).Report;
        Assert.Equal("umowa najmu", report.ContractType);
        Assert.Equal(["§ 5", "§ 6"], report.Risks.Select(r => r.Clause));
        Assert.Equal(RiskLevel.High, report.Risks[0].Level);
        Assert.Equal(["KC art. 483"], report.Risks[0].LegalBasis);
        Assert.Equal(1, report.RemovedPersonalData[PersonalDataKind.Person]);
        Assert.Contains("[OSOBA_1]", report.AnonymizedText);

        Assert.Equal(1 + 3 + 1, chat.Calls.Count);
        Assert.DoesNotContain(chat.Calls.SelectMany(c => c), m => m.Text.Contains("Jan Kowalski"));
    }

    // Analityk szuka po początku umowy, a recenzenci po samych paragrafach, wszystkich jednym wywołaniem wyszukiwania.
    [Fact]
    public async Task AnalystSearchesBeginningAndReviewersSearchParagraphs()
    {
        var knowledge = new FakeKnowledgeSource();
        var longContract = Contract + "\n" + string.Concat(Enumerable.Range(10, 40).Select(i => $"§ {i}. Strony ustalają postanowienie numer {i} o długiej treści.\n"));

        await AnalyzeAsync(new FakeChatClient(Respond), longContract, knowledge);

        var searches = knowledge.Searches.ToList();
        Assert.StartsWith("UMOWA NAJMU zawarta z [OSOBA_1]", searches[0].Text);
        Assert.True(searches[0].Text.Length <= 2000);
        Assert.Equal(1 + 43, searches.Count);
        Assert.Equal("§ 1. Przedmiotem najmu jest lokal.", searches[1].Text);
    }

    // Każdy recenzent dostaje przepisy dobrane do swojego paragrafu, a weryfikator przepisy powołane w zgłoszonych problemach.
    [Fact]
    public async Task AgentsGetSelectedKnowledge()
    {
        var chat = new FakeChatClient(Respond);
        var knowledge = new FakeKnowledgeSource();

        await AnalyzeAsync(chat, Contract, knowledge);

        var reviewer = chat.Calls.First(c => c[0].Text == ContractAnalysisPrompts.Reviewer);
        Assert.Contains("[KC art. 385¹]", reviewer[1].Text);
        Assert.Contains("[KC art. 483]", reviewer[2].Text);
        var verifier = chat.Calls.Single(c => c[0].Text == ContractAnalysisPrompts.Verifier);
        Assert.Contains("[KC art. 483]", verifier[2].Text);
        Assert.DoesNotContain("[KP art. 36]", verifier[2].Text);
        Assert.Contains("KC art. 483", knowledge.Finds.Last());
    }

    // Etykiety, których agent nie dostał (podane z pamięci), raport oznacza, ale ich nie usuwa.
    [Fact]
    public async Task ReportMarksLabelsAgentsDidNotGet()
    {
        var chat = new FakeChatClient(messages => messages[0].Text switch
        {
            ContractAnalysisPrompts.Analyst => """{"contractType":"umowa najmu","summary":"Najem.","missingClauses":["Brak terminu zwrotu kaucji [Ustawa o ochronie praw lokatorów art. 6]."]}""",
            ContractAnalysisPrompts.Verifier => messages[^1].Text[messages[^1].Text.IndexOf('{')..],
            _ when messages[^1].Text.Contains("§ 5.") =>
                Risks(new("§ 5", "Kara [KC art. 483] i [KC art. 9999].", ["KC art. 483", "KC art. 484 § 1"], "High", "Odsetki.")),
            _ => NoRisks,
        });

        var report = Assert.IsType<ContractAnalysisCompleted>((await AnalyzeAsync(chat, Contract))[^1]).Report;

        Assert.Equal(["KC art. 484 § 1"], report.Risks[0].LegalBasis.Skip(1));
        Assert.Equal(["KC art. 484", "KC art. 9999"], report.UnverifiedLabels);
        Assert.Equal(["Ustawa o ochronie praw lokatorów art. 6"], report.UnverifiedMissingClauseLabels);
    }

    // Gdy analityk zawiedzie, wyszukiwanie dla paragrafów (wektory w Ollamie) jest przerywane, a nie liczy się dalej.
    [Fact]
    public async Task AnalystFailureCancelsParagraphSearch()
    {
        var knowledge = new BlockingKnowledgeSource();
        var chat = new FakeChatClient(messages => messages[0].Text == ContractAnalysisPrompts.Analyst ? throw new InvalidOperationException("OpenAI") : NoRisks);
        var analyzer = new ContractAnalyzer(new FakeAnonymizer(), TestAgents.Selector(knowledge),
            new ContractAnalystAgent(chat, TestAgents.Messages()), new ClauseReviewerAgent(chat, TestAgents.Messages(), TestAgents.Tools),
            new ReportVerifierAgent(chat, TestAgents.Messages()));

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in analyzer.AnalyzeAsync(Contract)) { }
        });

        Assert.True(await knowledge.ManyCancelled.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    // Wyszukiwanie wielu zapytań czeka, aż ktoś je anuluje; pojedyncze odpowiada od razu.
    private sealed class BlockingKnowledgeSource : LegAid.Api.Abstractions.IKnowledgeSource
    {
        private readonly FakeKnowledgeSource _inner = new();

        public TaskCompletionSource<bool> ManyCancelled { get; } = new();

        public IReadOnlyList<KnowledgeFragment> GetAll() => _inner.GetAll();

        public Task<IReadOnlyList<KnowledgeFragment>> FindAsync(string label, CancellationToken cancellationToken = default) =>
            _inner.FindAsync(label, cancellationToken);

        public Task<IReadOnlyList<KnowledgeFragment>> FindManyAsync(IReadOnlyList<string> labels, CancellationToken cancellationToken = default) =>
            _inner.FindManyAsync(labels, cancellationToken);

        public Task<IReadOnlyList<KnowledgeFragment>> SearchAsync(string query, int topK, CancellationToken cancellationToken = default) =>
            _inner.SearchAsync(query, topK, cancellationToken);

        public async Task<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>> SearchManyAsync(
            IReadOnlyList<SearchQuery> queries, CancellationToken cancellationToken = default)
        {
            if (queries.Count == 1)
                return await _inner.SearchManyAsync(queries, cancellationToken);

            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                ManyCancelled.TrySetResult(true);
                throw;
            }

            return [];
        }
    }

    [Fact]
    public async Task SkipsVerifierWhenNoRisksFound()
    {
        var chat = new FakeChatClient(messages => messages[0].Text == ContractAnalysisPrompts.Analyst ? Overview : NoRisks);

        var updates = await AnalyzeAsync(chat, "§ 1. Przedmiotem najmu jest lokal.");

        Assert.Empty(Assert.IsType<ContractAnalysisCompleted>(updates[^1]).Report.Risks);
        Assert.DoesNotContain(chat.Calls, c => c[0].Text == ContractAnalysisPrompts.Verifier);
    }

    private const string Overview = """{"contractType":"umowa najmu","summary":"Najem lokalu.","missingClauses":[]}""";
    private const string NoRisks = """{"risks":[]}""";

    // Recenzent zgłasza problemy w § 5 i § 6, a weryfikator obniża poziom § 6, żeby było widać, że jego wynik trafia do raportu.
    private static string Respond(IReadOnlyList<ChatMessage> messages)
    {
        var instructions = messages[0].Text;
        var input = messages[^1].Text;

        if (instructions == ContractAnalysisPrompts.Analyst)
            return Overview;
        if (instructions == ContractAnalysisPrompts.Verifier)
            return input[input.IndexOf('{')..].Replace("\"medium\"", "\"low\"", StringComparison.OrdinalIgnoreCase);
        if (input.Contains("§ 5."))
            return Risks(new("§ 5", "Kara za opóźnienie w zapłacie jest niedopuszczalna.", ["KC art. 483"], "High", "Odsetki ustawowe."));
        if (input.Contains("§ 6."))
            return Risks(new("§ 6", "Wypowiedzenie bez przyczyny.", [], "Medium", "Wypowiedzenie z ważnych przyczyn."));
        return NoRisks;
    }

    private static string Risks(Risk risk) => JsonSerializer.Serialize(new { risks = new[] { risk } }, JsonSerializerOptions.Web);

    private sealed record Risk(string Clause, string Problem, string[] LegalBasis, string Level, string Suggestion);

    private static async Task<List<ContractAnalysisUpdate>> AnalyzeAsync(FakeChatClient chat, string contract, FakeKnowledgeSource? knowledge = null)
    {
        var messages = TestAgents.Messages();
        var analyzer = new ContractAnalyzer(
            new FakeAnonymizer(),
            TestAgents.Selector(knowledge ?? new FakeKnowledgeSource()),
            new ContractAnalystAgent(chat, messages),
            new ClauseReviewerAgent(chat, messages, TestAgents.Tools),
            new ReportVerifierAgent(chat, messages));

        List<ContractAnalysisUpdate> updates = [];
        await foreach (var update in analyzer.AnalyzeAsync(contract))
        {
            updates.Add(update);
        }
        return updates;
    }
}
