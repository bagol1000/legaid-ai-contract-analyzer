using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using LegAid.KnowledgeBuilder;
using LegAid.KnowledgeBuilder.Parsing;
using LegAid.KnowledgeBuilder.Pdf;
using LegAid.KnowledgeBuilder.Sejm;

// Buduje knowledge/przepisy.jsonl z tekstów z API Sejmu i zapisuje raport knowledge/raport.md.
// Uruchamiany ręcznie z katalogu repozytorium:
//   dotnet run --project tools/LegAid.KnowledgeBuilder
// Akty są w acts.json, pobrane pliki w tools/LegAid.KnowledgeBuilder/cache/.
// Ładowanie gotowej bazy z embeddingami do Postgresa (DatabaseLoader.cs):
//   dotnet run --project tools/LegAid.KnowledgeBuilder -- zaladuj
var root = FindRepositoryRoot();
if (args is ["zaladuj"])
{
    await DatabaseLoader.RunAsync(root);
    return;
}

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
var acts = JsonSerializer.Deserialize<List<ActInfo>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "acts.json")), json)!;

using var http = new HttpClient();
http.DefaultRequestHeaders.UserAgent.ParseAdd("LegAid.KnowledgeBuilder");
var eli = new EliClient(http, Path.Combine(root, "tools", "LegAid.KnowledgeBuilder", "cache"));

List<KnowledgeRecord> records = [];
var report = new StringBuilder($"# Raport budowy bazy\n\nWygenerowany {DateTime.Now:yyyy-MM-dd HH:mm} przez `tools/LegAid.KnowledgeBuilder`.\n\n");
List<string> failures = [];

foreach (var act in acts)
{
    Console.WriteLine($"{act.Label} ({act.Text})");
    try
    {
        var parsed = ActParser.Parse(PdfTextReader.Read(await eli.GetTextPdfAsync(act.Text)));
        // Metadane nie są w cache. Gdy API ich nie zwróci, budujemy bez nowelizacji i zaznaczamy to w raporcie.
        IReadOnlyList<Amendment> amendments = [];
        string? metadataError = null;
        DateTime? referencesSavedAt = null;
        try
        {
            var (referencesJson, savedAt) = await eli.GetReferencesAsync(act.Eli);
            amendments = ActMetadata.AmendmentsAfter(referencesJson, act.Text);
            referencesSavedAt = savedAt;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException)
        {
            metadataError = e.Message;
        }

        var actRecords = KnowledgeRecord.From(act, parsed.Articles, amendments);
        if (actRecords.Count == 0)
        {
            throw new InvalidOperationException("parser nie znalazł żadnego artykułu ani paragrafu");
        }

        records.AddRange(actRecords);
        report.Append($"## {act.Label}\n\n{act.Name}, tekst: {act.Text}. Jednostek: {parsed.Articles.Count}, uchylonych: {parsed.Articles.Count(a => a.Repealed)}, w bazie: {actRecords.Count}.\n\n");

        var versions = parsed.Articles.GroupBy(a => a.Number).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (versions.Count > 0)
        {
            report.Append($"- Kilka brzmień (z dopiskami o datach): {string.Join(", ", versions)}\n");
        }

        if (parsed.VerbatimFootnotes.Count > 0)
        {
            report.Append($"- Przypisy wstawione dosłownie, do przejrzenia: {parsed.VerbatimFootnotes.Count} (odnośniki {string.Join(", ", parsed.VerbatimFootnotes)})\n");
        }

        if (act.Checklist is not null)
        {
            var found = parsed.Articles.Select(a => a.Number).ToHashSet();
            var unit = parsed.Articles.Count > 0 ? parsed.Articles[0].Unit : "art.";
            var expected = StructChecklist.Parse(await eli.GetStructAsync(act.Checklist), unit).ToHashSet();
            report.Append($"- Porównanie z /struct {act.Checklist} (różnice powinny wynikać z nowelizacji): tylko w tekście: {List(found.Except(expected))}; tylko w /struct: {List(expected.Except(found))}\n");
        }

        if (metadataError is not null)
        {
            report.Append("- UWAGA: nie sprawdzono nowelizacji po tekście jednolitym, API nie zwróciło metadanych\n");
        }
        else if (referencesSavedAt is { } savedAt)
        {
            report.Append($"- Nowelizacje według zapisu z {savedAt:yyyy-MM-dd HH:mm}, API nie odpowiedziało\n");
        }

        foreach (var amendment in amendments)
        {
            var inForce = amendment.EntryIntoForce <= DateOnly.FromDateTime(DateTime.Today);
            report.Append($"- {(inForce ? "UWAGA, tekst nieaktualny" : "Nowelizacja po tekście jednolitym")}: {amendment.Eli}, wchodzi w życie {amendment.EntryIntoForce}\n");
        }

        report.Append('\n');
        Console.WriteLine($"  {actRecords.Count} przepisów, przypisy dosłownie: {parsed.VerbatimFootnotes.Count}, nowelizacje po tekście: {(metadataError is null ? amendments.Count : "nie sprawdzono")}");
    }
    catch (Exception e) when (e is HttpRequestException or InvalidOperationException or FormatException or ArgumentException or UglyToad.PdfPig.Core.PdfDocumentFormatException)
    {
        failures.Add($"- {act.Label} ({act.Text}): {e.Message}");
        Console.WriteLine($"  BŁĄD: {e.Message}");
    }
}

// Rekordy dopisane ręcznie (format w ManualRecords.cs): załączniki i akty ujednolicone ręcznie.
var manualDirectory = Path.Combine(root, "tools", "LegAid.KnowledgeBuilder", "reczne");
if (Directory.Exists(manualDirectory))
{
    foreach (var file in Directory.GetFiles(manualDirectory, "*.txt").Order())
    {
        try
        {
            var manual = ManualRecords.Parse(await File.ReadAllTextAsync(file), Path.GetFileName(file));
            records.AddRange(manual);
            report.Append($"## Ręcznie: {Path.GetFileName(file)}\n\n{string.Join(", ", manual.Select(r => r.Label))}\n\n");
        }
        catch (FormatException e)
        {
            failures.Add($"- {Path.GetFileName(file)}: {e.Message}");
        }
    }
}

if (failures.Count > 0)
{
    report.Append("## Nieudane\n\n").AppendJoin('\n', failures).Append('\n');
}

var output = Path.Combine(root, "knowledge");
Directory.CreateDirectory(output);
await File.WriteAllLinesAsync(Path.Combine(output, "przepisy.jsonl"), records.Select(r => JsonSerializer.Serialize(r, json)));
await File.WriteAllTextAsync(Path.Combine(output, "raport.md"), report.ToString());
Console.WriteLine($"Zapisano {records.Count} przepisów z {acts.Count - failures.Count} aktów do knowledge/przepisy.jsonl, raport w knowledge/raport.md");

static string List(IEnumerable<string> items) => items.Any() ? string.Join(", ", items) : "brak";

static string FindRepositoryRoot()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
    {
        if (File.Exists(Path.Combine(dir.FullName, "LegAid.slnx")))
        {
            return dir.FullName;
        }
    }

    throw new InvalidOperationException("Uruchom z katalogu repozytorium (tam, gdzie jest LegAid.slnx).");
}
