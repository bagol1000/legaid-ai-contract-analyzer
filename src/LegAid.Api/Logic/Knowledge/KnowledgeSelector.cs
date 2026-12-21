using LegAid.Api.Abstractions;
using LegAid.Api.Model;
using Microsoft.Extensions.Options;

namespace LegAid.Api.Logic.Knowledge;

/// <summary>Przepisy dla jednego zapytania, w kolejności, w jakiej trafią do modelu.</summary>
/// <param name="Core">Stały rdzeń, potrzebny przy prawie każdej umowie.</param>
/// <param name="Cited">Przepisy powołane w zapytaniu wprost, w całości.</param>
/// <param name="Found">Wyszukane po znaczeniu, bez tych, które już są wyżej.</param>
public sealed record KnowledgeSelection(
    IReadOnlyList<KnowledgeFragment> Core, IReadOnlyList<KnowledgeFragment> Cited, IReadOnlyList<KnowledgeFragment> Found)
{
    public IReadOnlyList<KnowledgeFragment> All => [.. Core, .. Cited, .. Found];
}

// Składa przepisy dla zapytania (ADR-0012): stały rdzeń, powołane wprost (wyszukiwanie po znaczeniu nie rozumie numerów)
// i wyszukane, bez duplikatów. Agenci dostaną to w etapie 2 RAG; na razie korzysta z tego podgląd /api/knowledge/search.
public sealed class KnowledgeSelector(IKnowledgeSource source, IOptions<KnowledgeOptions> options)
{
    // Wyszukiwanie ich nie znajdzie, bo paragraf mówi np. o urlopie, a nie o nieważności postanowień:
    // KC art. 385¹–385³ (klauzule niedozwolone w umowach z konsumentem), KP art. 18 (postanowienia mniej korzystne niż ustawa).
    public static readonly IReadOnlyList<string> CoreLabels = ["KC art. 385¹", "KC art. 385²", "KC art. 385³", "KP art. 18"];

    public async Task<KnowledgeSelection> SelectAsync(string query, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var citedLabels = CitationDetector.Find(query).Except(CoreLabels).Take(settings.MaxCitations);

        // Wyszukiwanie (wektor z Ollamy) i rdzeń z powołanymi (jedno zapytanie po etykietach) równolegle.
        var search = source.SearchAsync(query, settings.TopK, cancellationToken);
        var byLabel = source.FindManyAsync([.. CoreLabels, .. citedLabels], cancellationToken);
        await Task.WhenAll(search, byLabel);

        var core = byLabel.Result.Where(f => CoreLabels.Contains(f.Source)).ToList();
        var cited = byLabel.Result.Where(f => !CoreLabels.Contains(f.Source)).ToList();
        var known = byLabel.Result.Select(f => f.Source).ToHashSet();
        var found = search.Result.Where(f => !known.Contains(f.Source)).ToList();

        return new KnowledgeSelection(core, cited, found);
    }
}
