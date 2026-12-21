using LegAid.Api.Model;

namespace LegAid.Api.Infrastructure.Knowledge;

/// <summary>Rekord bazy trafiony wyszukiwaniem: numer wiersza, etykieta i odległość cosinusowa (mniejsza = bliżej).</summary>
public sealed record SearchHit(int Nr, string Label, double Distance);

/// <summary>Rekord bazy z numerem wiersza (kolejność w akcie).</summary>
public sealed record KnowledgeRow(int Nr, KnowledgeFragment Fragment);

// Ranking wyników wyszukiwania, bez bazy, żeby dało się go testować.
public static class SearchRanking
{
    // Najlepsze trafienie każdej etykiety: części długiego artykułu i trafienia z kilku kawałków zapytania liczą się raz.
    public static IReadOnlyList<SearchHit> BestLabels(IEnumerable<SearchHit> hits, int topK) =>
    [
        .. hits.GroupBy(h => h.Label)
            .Select(g => g.MinBy(h => h.Distance)!)
            .OrderBy(h => h.Distance)
            .Take(topK),
    ];

    // Przepisy w kolejności rankingu, a części jednego artykułu (część 1, trafiona część) w kolejności z aktu.
    public static IReadOnlyList<KnowledgeFragment> InRankOrder(IEnumerable<KnowledgeRow> rows, IReadOnlyList<SearchHit> ranking)
    {
        var rank = ranking.Select((hit, i) => (hit.Label, i)).ToDictionary(x => x.Label, x => x.i);
        return [.. rows.OrderBy(r => rank[r.Fragment.Source]).ThenBy(r => r.Nr).Select(r => r.Fragment)];
    }
}
