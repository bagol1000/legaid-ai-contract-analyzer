namespace LegAid.Api.Logic;

public enum KnowledgeSourceKind
{
    File,     // mała baza z Infrastructure/Knowledge/przepisy.txt, cała w kontekście (ADR-0003)
    Postgres  // duża baza z wyszukiwaniem po znaczeniu (ADR-0012); dane połączenia w user-secrets
}

public sealed class KnowledgeOptions
{
    public const string SectionName = "Knowledge";

    // false = agent odpowiada bez bazy przepisów, tylko z wiedzy modelu.
    public bool Enabled { get; set; } = true;

    // Skąd przepisy; appsettings.json ustawia Postgres. Gdy Postgres nie działa, zapytanie kończy się błędem, bez cichego
    // powrotu do pliku (ADR-0012). Testy wymuszają File.
    public KnowledgeSourceKind Source { get; set; } = KnowledgeSourceKind.File;

    // Ile różnych przepisów zwraca wyszukiwanie (ADR-0012: 15, do potwierdzenia w ewaluacji).
    public int TopK { get; set; } = 15;

    // Najwięcej przepisów powołanych wprost w jednym zapytaniu, gdyby paragraf wymieniał ich kilkanaście.
    public int MaxCitations { get; set; } = 10;

    // Czat: najwięcej przepisów powołanych przez model we wcześniejszych odpowiedziach, dokładanych po etykiecie.
    public int MaxRemembered { get; set; } = 10;

    // Czat: ile przepisów dokłada wyszukiwanie po poprzednim pytaniu (dopytania typu „a co z § 7?”).
    public int PreviousQueryTopK { get; set; } = 5;
}
