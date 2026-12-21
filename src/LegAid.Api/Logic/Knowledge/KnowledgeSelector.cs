using LegAid.Api.Abstractions;
using LegAid.Api.Model;
using Microsoft.Extensions.Options;

namespace LegAid.Api.Logic.Knowledge;

/// <summary>Przepisy dla jednego zapytania, w kolejności, w jakiej trafią do modelu.</summary>
/// <param name="Core">Stały rdzeń, potrzebny przy prawie każdej umowie.</param>
/// <param name="Cited">Przepisy wskazane po etykiecie: powołane wprost i zapamiętane z rozmowy, w całości.</param>
/// <param name="Found">Wyszukane po znaczeniu, bez tych, które już są wyżej.</param>
public sealed record KnowledgeSelection(
    IReadOnlyList<KnowledgeFragment> Core, IReadOnlyList<KnowledgeFragment> Cited, IReadOnlyList<KnowledgeFragment> Found)
{
    public static readonly KnowledgeSelection Empty = new([], [], []);

    public IReadOnlyList<KnowledgeFragment> All => [.. Core, .. Cited, .. Found];

    // Etykiety przepisów, które agent dostał (do sprawdzania powołań w odpowiedzi).
    public IReadOnlySet<string> Labels => All.Select(f => f.Source).ToHashSet();
}

/// <summary>Zapytanie o przepisy z dodatkami.</summary>
/// <param name="Query">Tekst do wyszukiwania po znaczeniu (Knowledge:TopK przepisów).</param>
public sealed record KnowledgeRequest(string Query)
{
    // Gdzie wykrywać powołania wprost, gdy w innym tekście niż Query (analityk: cała umowa, czat: cała rozmowa).
    public string? CitationText { get; init; }

    // Etykiety przepisów powołanych we wcześniejszych odpowiedziach czatu, najnowsze najpierw (Knowledge:MaxRemembered).
    public IReadOnlyList<string> Remembered { get; init; } = [];

    // Poprzednie pytanie w czacie: kilka przepisów więcej (Knowledge:PreviousQueryTopK) na dopytania typu „a co z § 7?”.
    public string? PreviousQuery { get; init; }
}

// Składa przepisy dla zapytania (ADR-0012): stały rdzeń, wskazane po etykiecie (wyszukiwanie po znaczeniu nie rozumie numerów)
// i wyszukane, bez duplikatów. Przy wyłączonej bazie (Knowledge:Enabled = false) nie zwraca nic i nie pyta źródła.
public sealed class KnowledgeSelector(IKnowledgeSource source, IOptions<KnowledgeOptions> options)
{
    // Wyszukiwanie ich nie znajdzie, bo paragraf mówi np. o urlopie, a nie o nieważności postanowień:
    // KC art. 385¹–385³ (klauzule niedozwolone w umowach z konsumentem), KP art. 18 (postanowienia mniej korzystne niż ustawa).
    public static readonly IReadOnlyList<string> CoreLabels = ["KC art. 385¹", "KC art. 385²", "KC art. 385³", "KP art. 18"];

    public Task<KnowledgeSelection> SelectAsync(string query, CancellationToken cancellationToken = default) =>
        SelectAsync(new KnowledgeRequest(query), cancellationToken);

    public async Task<KnowledgeSelection> SelectAsync(KnowledgeRequest request, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (!settings.Enabled)
            return KnowledgeSelection.Empty;

        var cited = Citations(request.CitationText ?? request.Query);
        var remembered = request.Remembered.Select(KnowledgeLabel.Normalize).OfType<string>()
            .Except(CoreLabels).Except(cited).Distinct().Take(settings.MaxRemembered);
        List<SearchQuery> queries = [new(request.Query, settings.TopK)];
        if (!string.IsNullOrWhiteSpace(request.PreviousQuery))
            queries.Add(new(request.PreviousQuery, settings.PreviousQueryTopK));

        // Wyszukiwanie (wektory z Ollamy) i przepisy po etykietach (jedno zapytanie) równolegle.
        var search = source.SearchManyAsync(queries, cancellationToken);
        var byLabel = source.FindManyAsync([.. CoreLabels, .. cited, .. remembered], cancellationToken);
        await Task.WhenAll(search, byLabel);

        return Compose(byLabel.Result, search.Result);
    }

    // Wiele zapytań naraz (recenzenci, każdy paragraf osobno): jedno wyszukiwanie i jedno pobranie po etykietach dla wszystkich.
    public async Task<IReadOnlyList<KnowledgeSelection>> SelectManyAsync(IReadOnlyList<string> queries, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        if (!settings.Enabled)
            return [.. queries.Select(_ => KnowledgeSelection.Empty)];

        var cited = queries.Select(Citations).ToList();
        var search = source.SearchManyAsync([.. queries.Select(q => new SearchQuery(q, settings.TopK))], cancellationToken);
        var byLabel = source.FindManyAsync([.. CoreLabels, .. cited.SelectMany(c => c).Distinct()], cancellationToken);
        await Task.WhenAll(search, byLabel);

        return [.. queries.Select((_, i) =>
        {
            var mine = cited[i].SelectMany(label => byLabel.Result.Where(f => f.Source == label));
            return Compose([.. byLabel.Result.Where(f => CoreLabels.Contains(f.Source)), .. mine], [search.Result[i]]);
        })];
    }

    // Bez wyszukiwania: rdzeń i podane przepisy (weryfikator dostaje przepisy powołane w zgłoszonych problemach).
    public async Task<KnowledgeSelection> SelectByLabelsAsync(IEnumerable<string> labels, CancellationToken cancellationToken = default)
    {
        if (!options.Value.Enabled)
            return KnowledgeSelection.Empty;

        var requested = labels.Select(KnowledgeLabel.Normalize).OfType<string>().Except(CoreLabels).Distinct();
        return Compose(await source.FindManyAsync([.. CoreLabels, .. requested], cancellationToken), []);
    }

    private List<string> Citations(string text) =>
        [.. CitationDetector.Find(text).Except(CoreLabels).Take(options.Value.MaxCitations)];

    // byLabel: rdzeń, potem wskazane po etykiecie (w tej kolejności, jak z FindManyAsync);
    // searches: wyniki kolejnych wyszukiwań (bieżące pytanie, poprzednie), każde najlepsze najpierw.
    private static KnowledgeSelection Compose(IReadOnlyList<KnowledgeFragment> byLabel, IEnumerable<IReadOnlyList<KnowledgeFragment>> searches)
    {
        var core = byLabel.Where(f => CoreLabels.Contains(f.Source)).ToList();
        var cited = byLabel.Where(f => !CoreLabels.Contains(f.Source)).ToList();

        // Wyszukane bez etykiet już obecnych wyżej; etykieta z dwóch wyszukiwań raz, ze wszystkimi rekordami z pierwszego.
        var taken = byLabel.Select(f => f.Source).ToHashSet();
        List<KnowledgeFragment> found = [];
        foreach (var search in searches)
        {
            var fresh = search.Select(f => f.Source).Where(label => !taken.Contains(label)).ToHashSet();
            found.AddRange(search.Where(f => fresh.Contains(f.Source)));
            taken.UnionWith(fresh);
        }

        return new KnowledgeSelection(core, cited, found);
    }
}
