using System.Net.Http.Json;
using System.Text.Json;
using LegAid.KnowledgeBuilder.Embeddings;
using Microsoft.Extensions.Configuration;
using Npgsql;
using NpgsqlTypes;
using Pgvector;
using Pgvector.Npgsql;

namespace LegAid.KnowledgeBuilder;

/// <summary>
/// Ładuje knowledge/przepisy.jsonl z embeddingami z Ollamy do Postgresa z pgvector (ADR-0012, db/schema.sql).
/// Wektory zapisuje w tabeli <c>embeddingi</c> po każdej paczce, a tabelę <c>przepisy</c> podmienia w całości w jednej transakcji.
/// </summary>
internal static class DatabaseLoader
{
    private const int Dimensions = 2560;
    private const int BatchItems = 16;
    private const int BatchChars = 40_000;

    public static async Task RunAsync(string root)
    {
        // User-secrets wspólne z LegAid.Api (ten sam UserSecretsId), zmienne środowiskowe nadpisują, np. ConnectionStrings__Knowledge.
        var config = new ConfigurationBuilder().AddUserSecrets(typeof(DatabaseLoader).Assembly).AddEnvironmentVariables().Build();
        var connectionString = config.GetConnectionString("Knowledge")
            ?? throw new InvalidOperationException(
                "Brak ConnectionStrings:Knowledge. Ustaw: dotnet user-secrets set ConnectionStrings:Knowledge \"Host=...;Database=...;Username=...;Password=...\" --project src/LegAid.Api");
        var ollamaUrl = (config["Embeddings:OllamaUrl"] ?? "http://127.0.0.1:11434").TrimEnd('/');
        var model = config["Embeddings:Model"] ?? "qwen3-embedding:4b";

        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var records = File.ReadLines(Path.Combine(root, "knowledge", "przepisy.jsonl"))
            .Where(line => line.Length > 0)
            .Select(line => JsonSerializer.Deserialize<KnowledgeRecord>(line, json)!)
            .ToList();
        var texts = records.Select(EmbeddingText.For).ToList();
        var hashes = texts.Select(text => EmbeddingText.Hash(model, text)).ToArray();
        Console.WriteLine($"{records.Count} przepisów, model {model}, Ollama {ollamaUrl}");

        // Schemat zwykłym połączeniem: typ halfvec musi istnieć, zanim połączenie z pgvector wczyta typy.
        await using (var plain = new NpgsqlConnection(connectionString))
        {
            await plain.OpenAsync();
            await using var schema = new NpgsqlCommand(await File.ReadAllTextAsync(Path.Combine(root, "db", "schema.sql")), plain);
            await schema.ExecuteNonQueryAsync();
        }

        var builder = new NpgsqlDataSourceBuilder(connectionString);
        builder.UseVector();
        await using var db = builder.Build();

        var known = new HashSet<string>();
        await using (var select = db.CreateCommand("SELECT embedding_hash FROM embeddingi WHERE embedding_hash = ANY($1)"))
        {
            select.Parameters.Add(new NpgsqlParameter { Value = hashes });
            await using var reader = await select.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                known.Add(reader.GetString(0));
            }
        }

        // Ten sam tekst w kilku rekordach liczymy raz.
        var missing = hashes.Select((hash, i) => (hash, text: texts[i]))
            .Where(item => !known.Contains(item.hash))
            .DistinctBy(item => item.hash)
            .ToList();
        Console.WriteLine($"W bazie już policzone: {known.Count}, do policzenia: {missing.Count}");

        if (missing.Count > 0)
        {
            await EmbedMissingAsync(db, ollamaUrl, model, missing);
        }

        var vectors = new Dictionary<string, HalfVector>();
        await using (var select = db.CreateCommand("SELECT embedding_hash, embedding FROM embeddingi WHERE embedding_hash = ANY($1)"))
        {
            select.Parameters.Add(new NpgsqlParameter { Value = hashes });
            await using var reader = await select.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                vectors[reader.GetString(0)] = reader.GetFieldValue<HalfVector>(1);
            }
        }

        await ReplaceRecordsAsync(db, model, records, hashes, vectors);

        // Wektory tego modelu dla tekstów, których już nie ma w bazie, są zbędne; wektory innych modeli zostają.
        await using (var prune = db.CreateCommand("DELETE FROM embeddingi WHERE embedding_model = $1 AND NOT (embedding_hash = ANY($2))"))
        {
            prune.Parameters.Add(new NpgsqlParameter { Value = model });
            prune.Parameters.Add(new NpgsqlParameter { Value = hashes });
            var pruned = await prune.ExecuteNonQueryAsync();
            Console.WriteLine($"Zapisano {records.Count} przepisów do tabeli przepisy; usunięte nieużywane wektory: {pruned}");
        }
    }

    private static async Task EmbedMissingAsync(NpgsqlDataSource db, string ollamaUrl, string model, List<(string hash, string text)> missing)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        var batches = EmbeddingText.Batches(Enumerable.Range(0, missing.Count).Select(i => missing[i].text), BatchChars, BatchItems);
        var done = 0;
        var started = DateTime.Now;
        foreach (var batch in batches)
        {
            var embeddings = await EmbedAsync(http, ollamaUrl, model, batch);
            if (embeddings.FirstOrDefault(e => e.Length != Dimensions) is { } wrong)
            {
                throw new InvalidOperationException($"Model zwrócił wektor o {wrong.Length} wymiarach, schemat ma {Dimensions}.");
            }

            await SaveEmbeddingsAsync(db, model, missing.Skip(done).Take(batch.Count).Select(m => m.hash).ToList(), embeddings);
            done += batch.Count;
            var elapsed = DateTime.Now - started;
            var left = TimeSpan.FromSeconds(elapsed.TotalSeconds / done * (missing.Count - done));
            Console.WriteLine($"  {done}/{missing.Count}, zostało ok. {left:hh\\:mm\\:ss}");
        }
    }

    // Zapis jest idempotentny (ON CONFLICT DO NOTHING), więc po zerwanym połączeniu z bazą (np. przerwa w VPN) można go powtórzyć.
    private static async Task SaveEmbeddingsAsync(NpgsqlDataSource db, string model, List<string> hashes, float[][] embeddings)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var insert = db.CreateBatch();
                for (var i = 0; i < hashes.Count; i++)
                {
                    var command = new NpgsqlBatchCommand(
                        "INSERT INTO embeddingi (embedding_hash, embedding_model, embedding) VALUES ($1, $2, $3) ON CONFLICT DO NOTHING");
                    command.Parameters.Add(new NpgsqlParameter { Value = hashes[i] });
                    command.Parameters.Add(new NpgsqlParameter { Value = model });
                    command.Parameters.Add(new NpgsqlParameter { Value = new HalfVector(Array.ConvertAll(embeddings[i], v => (Half)v)) });
                    insert.BatchCommands.Add(command);
                }

                await insert.ExecuteNonQueryAsync();
                return;
            }
            catch (NpgsqlException e) when (e is not PostgresException && attempt < 5)
            {
                Console.WriteLine($"  błąd połączenia z bazą ({e.Message}), ponawiam za {attempt * 10} s");
                db.Clear();
                await Task.Delay(TimeSpan.FromSeconds(attempt * 10));
            }
        }
    }

    private sealed record EmbedResponse(float[][] Embeddings);

    // Natywne /api/embed: `truncate: false`, żeby za długi tekst dał błąd zamiast cichego ucięcia; najdłuższe rekordy mają ok. 2500 tokenów.
    private static async Task<float[][]> EmbedAsync(HttpClient http, string ollamaUrl, string model, List<string> input)
    {
        var request = new { model, input, truncate = false, options = new { num_ctx = 8192 } };
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var response = await http.PostAsJsonAsync($"{ollamaUrl}/api/embed", request);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException($"Ollama zwróciła {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
                }

                var result = await response.Content.ReadFromJsonAsync<EmbedResponse>();
                return result?.Embeddings is { } embeddings && embeddings.Length == input.Count
                    ? embeddings
                    : throw new InvalidOperationException("Ollama zwróciła inną liczbę wektorów niż tekstów.");
            }
            catch (Exception e) when ((e is HttpRequestException or TaskCanceledException) && attempt < 5)
            {
                // Chwilowa przerwa w VPN albo restart Ollamy: policzone paczki są już w bazie, więc ponawiamy tylko tę.
                Console.WriteLine($"  błąd połączenia z Ollamą ({e.Message}), ponawiam za {attempt * 10} s");
                await Task.Delay(TimeSpan.FromSeconds(attempt * 10));
            }
        }
    }

    private static async Task ReplaceRecordsAsync(
        NpgsqlDataSource db, string model, List<KnowledgeRecord> records, string[] hashes, Dictionary<string, HalfVector> vectors)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // DELETE, nie TRUNCATE: aplikacja czytająca w trakcie widzi starą zawartość aż do zatwierdzenia.
        await using (var delete = new NpgsqlCommand("DELETE FROM przepisy", connection, transaction))
        {
            await delete.ExecuteNonQueryAsync();
        }

        await using (var writer = await connection.BeginBinaryImportAsync(
            "COPY przepisy (nr, label, act, path, text, source, changes_not_in_text, part, parts, category, embedding_model, embedding_hash, embedding) FROM STDIN (FORMAT BINARY)"))
        {
            for (var i = 0; i < records.Count; i++)
            {
                var r = records[i];
                await writer.StartRowAsync();
                await writer.WriteAsync(i + 1, NpgsqlDbType.Integer);
                await writer.WriteAsync(r.Label, NpgsqlDbType.Text);
                await writer.WriteAsync(r.Act, NpgsqlDbType.Text);
                await writer.WriteAsync(r.Path.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text);
                await writer.WriteAsync(r.Text, NpgsqlDbType.Text);
                await writer.WriteAsync(r.Source, NpgsqlDbType.Text);
                await writer.WriteAsync(r.ChangesNotInText.ToArray(), NpgsqlDbType.Array | NpgsqlDbType.Text);
                await writer.WriteAsync(r.Part, NpgsqlDbType.Integer);
                await writer.WriteAsync(r.Parts, NpgsqlDbType.Integer);
                if (r.Category is null)
                {
                    await writer.WriteNullAsync();
                }
                else
                {
                    await writer.WriteAsync(r.Category, NpgsqlDbType.Text);
                }

                await writer.WriteAsync(model, NpgsqlDbType.Text);
                await writer.WriteAsync(hashes[i], NpgsqlDbType.Text);
                await writer.WriteAsync(vectors[hashes[i]], "halfvec");
            }

            await writer.CompleteAsync();
        }

        await transaction.CommitAsync();
    }
}
