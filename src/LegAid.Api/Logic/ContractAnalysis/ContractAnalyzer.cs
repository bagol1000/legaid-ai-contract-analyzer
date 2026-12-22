using System.Runtime.CompilerServices;
using LegAid.Api.Abstractions;
using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Model;

namespace LegAid.Api.Logic.ContractAnalysis;

// Orkiestrator analizy umowy, sterowany kodem: anonimizacja → analityk → recenzenci zapisów (równolegle) → weryfikator.
// Każdy agent dostaje przepisy dobrane do swojego zadania (KnowledgeSelector). Na bieżąco zwraca postęp, a na końcu raport.
public sealed class ContractAnalyzer(
    IAnonymizer anonymizer,
    KnowledgeSelector knowledge,
    ContractAnalystAgent analyst,
    ClauseReviewerAgent reviewer,
    ReportVerifierAgent verifier)
{
    // Ile zapisów oceniamy naraz, żeby długa umowa nie przekroczyła limitów zapytań do modelu.
    private const int MaxParallelReviews = 4;

    // Analityk szuka przepisów po początku umowy (tytuł, strony, przedmiot): o rodzaju umowy mówi on najwięcej,
    // a brakujących postanowień i tak nie znajdzie się w tekście. Szczegóły paragrafów sprawdzają recenzenci.
    private const int AnalystQueryChars = 2000;

    public async IAsyncEnumerable<ContractAnalysisUpdate> AnalyzeAsync(
        string documentText,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return new ContractAnalysisProgress(ContractAnalysisStage.Anonymizing, 0, 1);
        var anonymized = anonymizer.Anonymize([documentText]);
        var text = anonymized.Texts[0];
        var clauses = ClauseSplitter.Split(text);

        yield return new ContractAnalysisProgress(ContractAnalysisStage.Analyzing, 0, 1);
        // Krótkie zapytanie analityka najpierw, żeby nie czekało w kolejce Ollamy za paragrafami.
        var analystKnowledge = await knowledge.SelectAsync(new KnowledgeRequest(Beginning(text)) { CitationText = text }, cancellationToken);
        // Przepisy dla paragrafów liczą się (wektory w Ollamie) w tym samym czasie, w którym pracuje analityk; zapytanie bez rodzaju
        // umowy, bo ten zna dopiero analityk, a paragrafy zwykle same go zdradzają („Pracownik”, „Najemca”).
        using var clauseCancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var clauseKnowledge = knowledge.SelectManyAsync([.. clauses.Select(c => c.Text)], clauseCancel.Token);
        ContractOverview overview;
        try
        {
            overview = await analyst.AnalyzeAsync(text, analystKnowledge, cancellationToken);
        }
        catch
        {
            // Analiza i tak się nie uda: przerywamy wyszukiwanie dla paragrafów (wektory w Ollamie) i odbieramy jego wynik,
            // żeby wyjątek z niego nie został nieobsłużony.
            await clauseCancel.CancelAsync();
            _ = clauseKnowledge.ContinueWith(t => t.Exception, TaskScheduler.Default);
            throw;
        }

        var clauseSelections = await clauseKnowledge;

        yield return new ContractAnalysisProgress(ContractAnalysisStage.Reviewing, 0, clauses.Count);
        using var limiter = new SemaphoreSlim(MaxParallelReviews);
        var reviews = clauses.Select((clause, i) => ReviewAsync(clause, clauseSelections[i])).ToList();
        var completed = 0;

        await foreach (var _ in Task.WhenEach(reviews))
        {
            yield return new ContractAnalysisProgress(ContractAnalysisStage.Reviewing, ++completed, clauses.Count);
        }

        // Problemy w kolejności zapisów, niezależnie od tego, który recenzent skończył pierwszy.
        var risks = reviews.SelectMany(r => r.Result).ToList();

        yield return new ContractAnalysisProgress(ContractAnalysisStage.Verifying, 0, 1);
        // Weryfikator nie szuka: dostaje rdzeń i treść przepisów powołanych w zgłoszonych problemach.
        var verifierKnowledge = risks.Count > 0
            ? await knowledge.SelectByLabelsAsync(risks.SelectMany(CitationCheck.Labels), cancellationToken)
            : KnowledgeSelection.Empty;
        var verified = await verifier.VerifyAsync(overview, risks, verifierKnowledge, cancellationToken);

        yield return new ContractAnalysisCompleted(new ContractReport(
            overview.ContractType,
            overview.Summary,
            [.. verified.OrderByDescending(r => r.Level)],
            overview.MissingClauses,
            anonymized.Removed,
            text,
            Unverified(verified.SelectMany(CitationCheck.Labels), verifierKnowledge),
            Unverified(overview.MissingClauses.SelectMany(CitationCheck.LabelsInText), analystKnowledge)));

        async Task<IReadOnlyList<ContractRisk>> ReviewAsync(ContractClause clause, KnowledgeSelection clauseKnowledge)
        {
            await limiter.WaitAsync(cancellationToken);
            try
            {
                return await reviewer.ReviewAsync(overview, clause, clauseKnowledge, cancellationToken);
            }
            finally
            {
                limiter.Release();
            }
        }
    }

    // Początek umowy do pełnego wiersza, najwyżej AnalystQueryChars znaków.
    private static string Beginning(string text)
    {
        if (text.Length <= AnalystQueryChars)
            return text;

        var end = text.LastIndexOf('\n', AnalystQueryChars);
        return text[..(end > 0 ? end : AnalystQueryChars)];
    }

    // Etykiety, których agent nie dostał; bez bazy (albo bez ryzyk do weryfikacji) nic do sprawdzenia.
    private static IReadOnlyList<string> Unverified(IEnumerable<string> labels, KnowledgeSelection given) =>
        given.All.Count == 0 ? [] : CitationCheck.Unverified(labels, given.Labels);
}
