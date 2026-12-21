namespace LegAid.Api.Model;

/// <summary>Jedno zapytanie do wyszukiwania po znaczeniu.</summary>
/// <param name="Text">Pytanie albo zapis umowy.</param>
/// <param name="TopK">Ile różnych przepisów zwrócić.</param>
public sealed record SearchQuery(string Text, int TopK);
