using System.Text.Json;
using System.Text.RegularExpressions;

// Sprawdzanie odpowiedzi: dopasowanie etykiet przepisów i odczyt strumienia SSE z analizy umowy.
static class Checks
{
    // Po etykiecie nie może stać cyfra ani indeks górny, więc "KC art. 48" nie pasuje do "KC art. 483".
    // Przed "art." dopuszczamy przecinek, bo model pisze też "Ustawa o ochronie praw lokatorów, art. 6".
    public static bool ContainsLabel(string text, string label) =>
        Regex.IsMatch(text, Regex.Escape(label).Replace(@"\ art\.", @",?\ art\.") + @"(?![\d¹²³⁴⁵⁶⁷⁸⁹⁰])", RegexOptions.IgnoreCase);

    public static List<string> MissingLabels(string text, IEnumerable<string> expected) =>
        expected.Where(label => !ContainsLabel(text, label)).ToList();

    // Etykieta w tekście: akt (KC, KP… albo „Ustawa …”, „Rozporządzenie …”), potem „art.” albo „§” i numer.
    // „KC art. 484 § 2” daje „KC art. 484”, a „Ustawa o ochronie praw lokatorów, art. 6” daje etykietę bez przecinka.
    private static readonly Regex CitedLabel = new(
        @"(?<act>K[A-Z]{1,2}|(?:Ustawa|Rozporządzenie) [^\[\],;]+?),? (?<unit>art\.|§) (?<num>\d+[a-zł]{0,3}[⁰¹²³⁴⁵⁶⁷⁸⁹ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖʳˢᵗᵘᵛʷˣʸᶻ]*)");

    public static List<string> CitedLabels(IEnumerable<string> texts) =>
        texts.SelectMany(t => CitedLabel.Matches(t))
            .Select(m => $"{m.Groups["act"].Value} {m.Groups["unit"].Value} {m.Groups["num"].Value}")
            .Distinct()
            .ToList();

    // Agent czatu oznacza powołania w nawiasach kwadratowych, np. [KC art. 484].
    public static IEnumerable<string> Bracketed(string answer) =>
        Regex.Matches(answer, @"\[([^\[\]]+)\]").Select(m => m.Groups[1].Value);

    // Etykiety przepisów z przepisy.txt, według tej samej reguły co KnowledgeFileParser w API:
    // wiersz „Ustawa z dnia … r. Kodeks cywilny” daje „KC”, „… r. o ochronie praw lokatorów, …” daje „Ustawa o ochronie praw lokatorów”.
    public static HashSet<string> KnowledgeLabels(IEnumerable<string> lines)
    {
        HashSet<string> labels = [];
        var act = "";
        foreach (var line in lines)
        {
            if (line.StartsWith("Ustawa z dnia"))
            {
                var name = line[(line.IndexOf(" r. ") + 4)..].Split(',')[0];
                act = name.StartsWith("Kodeks ") ? "K" + char.ToUpper(name[7]) : "Ustawa " + name;
            }
            else if (Regex.Match(line, @"^Art\. (\S+?)\.") is { Success: true } article)
            {
                labels.Add($"{act} art. {article.Groups[1].Value}");
            }
        }

        return labels;
    }

    // Zwraca dane zdarzenia "report"; zdarzenie "error" kończy się wyjątkiem, "progress" jest pomijane.
    public static async Task<JsonElement> ReadReportAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream);
        string type = "message", data = "";

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.StartsWith("event:"))
                type = line[6..].Trim();
            else if (line.StartsWith("data:"))
                data += line[5..].TrimStart(' ');
            else if (line == "")
            {
                if (type == "report")
                    return JsonDocument.Parse(data).RootElement.Clone();
                if (type == "error")
                    throw new InvalidOperationException(JsonSerializer.Deserialize<string>(data));
                (type, data) = ("message", "");
            }
        }

        throw new InvalidOperationException("Strumień skończył się bez raportu.");
    }

    // Wszystkie teksty z JSON-a, już bez escape'owania \uXXXX, żeby szukać w nich wycieku danych osobowych.
    public static string AllStrings(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString()!,
        JsonValueKind.Array => string.Join("\n", element.EnumerateArray().Select(AllStrings)),
        JsonValueKind.Object => string.Join("\n", element.EnumerateObject().Select(p => p.Name + "\n" + AllStrings(p.Value))),
        _ => element.ToString()
    };

    public static List<string> LegalBasis(JsonElement report) =>
        report.GetProperty("risks").EnumerateArray()
            .SelectMany(risk => risk.GetProperty("legalBasis").EnumerateArray())
            .Select(label => label.GetString()!)
            .ToList();
}
