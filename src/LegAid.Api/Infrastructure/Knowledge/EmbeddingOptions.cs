namespace LegAid.Api.Infrastructure.Knowledge;

// Model embeddingów w Ollamie (ADR-0012). Te same klucze czyta narzędzie ładujące bazę (tools/LegAid.KnowledgeBuilder),
// a user-secrets są wspólne, więc bazę i pytania liczy ten sam model w tym samym miejscu.
public sealed class EmbeddingOptions
{
    public const string SectionName = "Embeddings";

    // Ollama na serwerze z bazą, dostępna tylko w Tailscale; adres w user-secrets (Embeddings:OllamaUrl).
    // 127.0.0.1, a nie localhost: na Windowsie localhost najpierw próbuje IPv6 i każde żądanie trwa ok. 2 s dłużej.
    public string OllamaUrl { get; set; } = "http://127.0.0.1:11434";

    public string Model { get; set; } = "qwen3-embedding:4b";

    // Instrukcja przed pytaniem (karta modelu Qwen3-Embedding); ta sama co QWEN_TASK w tools/embedding-test/test_embeddings.py,
    // którym mierzyliśmy wyniki. Rekordy bazy są liczone bez instrukcji.
    public string QueryInstruction { get; set; } =
        "Given a question or a contract clause in Polish, retrieve the Polish legal provisions that apply to it";
}
