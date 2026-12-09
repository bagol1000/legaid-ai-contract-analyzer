using LegAid.Api.Model;

namespace LegAid.Api.Abstractions;

// Źródło przepisów dla agenta. Teraz to plik tekstowy (Infrastructure/Knowledge),
// później może to być baza wektorowa z wyszukiwaniem, bez zmian w logice agenta.
public interface IKnowledgeSource
{
    IReadOnlyList<KnowledgeFragment> GetAll();

    // Przepis po etykiecie (np. do podglądu w czacie). Kilka fragmentów, gdy artykuł ma dwa brzmienia
    // albo jest podzielony na części; pusta lista, gdy go nie ma.
    IReadOnlyList<KnowledgeFragment> Find(string label);
}
