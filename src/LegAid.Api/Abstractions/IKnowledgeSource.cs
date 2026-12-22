using LegAid.Api.Model;

namespace LegAid.Api.Abstractions;

// Źródło przepisów dla agentów: mała baza z pliku (ADR-0003) albo duża w Postgresie z wyszukiwaniem po znaczeniu (ADR-0012).
// Logika nie wie, które dostała; wybiera je Program.cs według Knowledge:Source.
public interface IKnowledgeSource
{
    // Cała baza naraz. Ma ją tylko mała baza z pliku; duża nie mieści się w kontekście modelu, więc rzuca wyjątek.
    IReadOnlyList<KnowledgeFragment> GetAll();

    // Przepis po etykiecie (podgląd w czacie, powołania wprost). Wszystkie części i oba brzmienia w kolejności z aktu;
    // paragraf i punkt w etykiecie są pomijane. Pusta lista, gdy przepisu nie ma.
    Task<IReadOnlyList<KnowledgeFragment>> FindAsync(string label, CancellationToken cancellationToken = default);

    // Kilka przepisów naraz (stały rdzeń i powołane), w kolejności etykiet; jedno zapytanie zamiast kilkunastu.
    Task<IReadOnlyList<KnowledgeFragment>> FindManyAsync(IReadOnlyList<string> labels, CancellationToken cancellationToken = default);

    // Przepisy pasujące do pytania albo zapisu umowy, najlepsze najpierw, najwyżej topK różnych etykiet.
    Task<IReadOnlyList<KnowledgeFragment>> SearchAsync(string query, int topK, CancellationToken cancellationToken = default);

    // Wiele zapytań naraz (np. wszystkie paragrafy umowy): wektory liczone wspólnie, wynik w kolejności zapytań.
    Task<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>> SearchManyAsync(
        IReadOnlyList<SearchQuery> queries, CancellationToken cancellationToken = default);
}
