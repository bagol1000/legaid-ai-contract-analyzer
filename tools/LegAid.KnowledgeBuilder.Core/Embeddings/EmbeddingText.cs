using System.Security.Cryptography;
using System.Text;

namespace LegAid.KnowledgeBuilder.Embeddings;

/// <summary>Tekst rekordu wysyłany do modelu embeddingów, jego skrót i podział na żądania (ADR-0012).</summary>
public static class EmbeddingText
{
    /// <summary>Akt i miejsce w akcie (kontekst), potem treść; tak samo jak <c>doc_text</c> w tools/embedding-test/test_embeddings.py.</summary>
    public static string For(KnowledgeRecord record)
    {
        var where = string.Join(" > ", record.Path);
        var head = where.Length > 0 ? $"{record.Act}, {where}" : record.Act;
        return $"{head}\n{record.Text}";
    }

    /// <summary>SHA-256 z nazwy modelu i tekstu: ten sam skrót znaczy, że zapisany wektor można użyć ponownie.</summary>
    public static string Hash(string model, string text) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{model}\n{text}")));

    /// <summary>Kolejne paczki tekstów do jednego żądania; tekst dłuższy niż limit znaków idzie sam.</summary>
    public static List<List<string>> Batches(IEnumerable<string> texts, int maxChars, int maxItems)
    {
        List<List<string>> batches = [];
        List<string> batch = [];
        var size = 0;
        foreach (var text in texts)
        {
            if (batch.Count > 0 && (size + text.Length > maxChars || batch.Count >= maxItems))
            {
                batches.Add(batch);
                batch = [];
                size = 0;
            }

            batch.Add(text);
            size += text.Length;
        }

        if (batch.Count > 0)
        {
            batches.Add(batch);
        }

        return batches;
    }
}
