namespace LegAid.Api.Model;

/// <summary>Jeden artykuł z bazy przepisów albo jedna część długiego artykułu.</summary>
/// <param name="Source">Etykieta, np. "KC art. 483".</param>
/// <param name="Text">Treść artykułu albo części.</param>
/// <param name="Part">Numer części; długi artykuł jest w bazie w kilku rekordach z tą samą etykietą.</param>
/// <param name="Parts">Ile części ma artykuł.</param>
public sealed record KnowledgeFragment(string Source, string Text, int Part = 1, int Parts = 1);
