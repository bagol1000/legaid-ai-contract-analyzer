namespace LegAid.KnowledgeBuilder;

/// <summary>Akt z acts.json.</summary>
/// <param name="Label">Krótka nazwa do etykiet, np. "KP".</param>
/// <param name="Eli">Akt pierwotny, np. "DU/1974/141".</param>
/// <param name="Text">Ostatni tekst jednolity, z którego bierzemy brzmienie, np. "DU/2026/1245".</param>
/// <param name="Checklist">Starszy tekst jednolity z HTML, którego /struct sprawdza listę artykułów; null, gdy go nie ma.</param>
/// <param name="Category">Obszar prawa, np. "zatrudnienie", "konsumenckie"; trafia do rekordów, żeby wyszukiwanie mogło zawęzić bazę do rodzaju umowy.</param>
public sealed record ActInfo(string Label, string Name, string Eli, string Text, string? Checklist, string? Category = null);
