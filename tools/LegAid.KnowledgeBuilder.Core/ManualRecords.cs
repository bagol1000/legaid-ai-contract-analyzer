namespace LegAid.KnowledgeBuilder;

// Rekordy dopisane ręcznie (załączniki, akty ujednolicone ręcznie) z plików tools/LegAid.KnowledgeBuilder/reczne/*.txt.
// Format pliku:
//   Akt: Ustawa o prawach konsumenta
//   Źródło: Dz.U. 2026 poz. 1244
//   Kategoria: konsumenckie          (opcjonalnie, jak „category” w acts.json)
//
//   ### Ustawa o prawach konsumenta zał. 2
//   Treść, dowolnie wiele linii.
//
//   ### Ustawa o prawach konsumenta zał. 1
//   …
// Linia „### etykieta” zaczyna rekord; etykieta jest tym, co model powołuje, więc piszemy ją jak przy przepisach.
public static class ManualRecords
{
    public static IReadOnlyList<KnowledgeRecord> Parse(string text, string fileName)
    {
        string? act = null, source = null, category = null, label = null;
        List<string> body = [];
        List<KnowledgeRecord> records = [];

        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("### "))
            {
                Close();
                label = line[4..].Trim();
            }
            else if (label is null && line.StartsWith("Akt:"))
            {
                act = line[4..].Trim();
            }
            else if (label is null && line.StartsWith("Źródło:"))
            {
                source = line[7..].Trim();
            }
            else if (label is null && line.StartsWith("Kategoria:"))
            {
                category = line[10..].Trim();
            }
            else if (label is not null)
            {
                body.Add(line);
            }
        }

        Close();
        return records;

        void Close()
        {
            if (label is null)
            {
                return;
            }

            if (act is null || source is null)
            {
                throw new FormatException($"{fileName}: przed pierwszym „###” muszą być linie „Akt:” i „Źródło:”");
            }

            var content = string.Join('\n', body).Trim();
            if (content.Length == 0)
            {
                throw new FormatException($"{fileName}: rekord „{label}” nie ma treści");
            }

            records.Add(new KnowledgeRecord(label, act, [], content, source, [], Category: category));
            body.Clear();
        }
    }
}
