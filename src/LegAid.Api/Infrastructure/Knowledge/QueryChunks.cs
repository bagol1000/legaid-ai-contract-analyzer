namespace LegAid.Api.Infrastructure.Knowledge;

// Za długie zapytanie (bardzo długi paragraf umowy, długa wiadomość w czacie) dzielimy na kawałki zamiast ucinać:
// model embeddingów ma limit kontekstu, a przy truncate:false Ollama zwraca błąd. Kawałki szukamy osobno i łączymy wyniki.
public static class QueryChunks
{
    public static IReadOnlyList<string> Split(string text, int maxChars)
    {
        if (text.Length <= maxChars)
            return [text];

        List<string> chunks = [];
        var current = "";
        foreach (var piece in text.Split('\n').SelectMany(line => Pieces(line, maxChars)))
        {
            if (current.Length > 0 && current.Length + 1 + piece.Length > maxChars)
            {
                chunks.Add(current);
                current = "";
            }

            current = current.Length == 0 ? piece : current + "\n" + piece;
        }

        if (current.Length > 0)
            chunks.Add(current);
        return chunks;
    }

    // Paczki kolejnych tekstów do jednego żądania (początek, liczba): najwyżej maxItems tekstów i maxChars znaków;
    // tekst dłuższy niż limit idzie sam. Jedno żądanie z wieloma długimi tekstami przekroczyłoby limit czasu.
    public static List<(int Start, int Count)> Batches(IReadOnlyList<string> texts, int maxChars, int maxItems)
    {
        List<(int Start, int Count)> batches = [];
        var (start, count, size) = (0, 0, 0);
        for (var i = 0; i < texts.Count; i++)
        {
            if (count > 0 && (size + texts[i].Length > maxChars || count >= maxItems))
            {
                batches.Add((start, count));
                (start, count, size) = (i, 0, 0);
            }

            count++;
            size += texts[i].Length;
        }

        if (count > 0)
            batches.Add((start, count));
        return batches;
    }

    // Wiersz dłuższy niż limit dzielimy po spacjach, a słowo dłuższe niż limit tniemy.
    private static IEnumerable<string> Pieces(string line, int maxChars)
    {
        if (line.Length <= maxChars)
        {
            yield return line;
            yield break;
        }

        var current = "";
        foreach (var word in line.Split(' ').SelectMany(word => word.Chunk(maxChars).Select(c => new string(c))))
        {
            if (current.Length > 0 && current.Length + 1 + word.Length > maxChars)
            {
                yield return current;
                current = "";
            }

            current = current.Length == 0 ? word : current + " " + word;
        }

        if (current.Length > 0)
            yield return current;
    }
}
