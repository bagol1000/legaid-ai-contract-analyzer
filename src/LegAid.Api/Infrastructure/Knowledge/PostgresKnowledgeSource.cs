using LegAid.Api.Abstractions;
using LegAid.Api.Model;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Npgsql;
using Pgvector;
using Pgvector.Npgsql;

namespace LegAid.Api.Infrastructure.Knowledge;

/// <summary>Ile przepisów jest w bazie i jakim modelem policzono ich wektory.</summary>
public sealed record KnowledgeBaseInfo(int Count, IReadOnlyList<string> Models);

// Duża baza przepisów w Postgresie z pgvector (ADR-0012, db/schema.sql), ładowana narzędziem tools/LegAid.KnowledgeBuilder.
// Search: wektor pytania z Ollamy, 100 najbliższych rekordów na kawałek zapytania, z nich topK różnych etykiet.
// Z długiego artykułu zwraca trafioną część i część 1 (wstęp); z krótkiego cały artykuł, także oba brzmienia.
public sealed class PostgresKnowledgeSource(
    NpgsqlDataSource db,
    IEmbeddingGenerator<string, Embedding<float>> embeddings,
    IOptions<EmbeddingOptions> options,
    ILogger<PostgresKnowledgeSource> logger,
    int maxQueryChars = PostgresKnowledgeSource.MaxQueryChars) : IKnowledgeSource
{
    // Kawałek zapytania: ok. 2,5 tys. tokenów, wyraźnie poniżej kontekstu modelu embeddingów (8192).
    // Na GTX 1060 na serwerze taki kawałek liczy się ok. 8 s, krótkie pytanie ok. 0,25 s.
    public const int MaxQueryChars = 8000;

    // Ponad 80 tys. znaków to już nie paragraf ani pytanie; dalszy tekst pomijamy, żeby nie blokować serwera
    // (10 kawałków to ok. 85 s liczenia, poniżej 2 minut limitu żądania do Ollamy w Program.cs).
    private const int MaxChunks = 10;

    // Rekordów na kawałek zapytania: części jednego artykułu i dwa brzmienia mają tę samą etykietę,
    // więc bierzemy z zapasem i dopiero z nich wybieramy topK różnych etykiet (jak tools/embedding-test/test_postgres.py).
    private const int Candidates = 100;

    // Paczka tekstów w jednym żądaniu do Ollamy: ok. 5 tys. tokenów, ok. 20 s na GTX 1060, poniżej limitu czasu żądania.
    private const int BatchChars = 16_000;
    private const int BatchItems = 16;

    public static NpgsqlDataSource CreateDataSource(string connectionString)
    {
        var builder = new NpgsqlDataSourceBuilder(connectionString);
        builder.UseVector();
        return builder.Build();
    }

    public IReadOnlyList<KnowledgeFragment> GetAll() =>
        throw new NotSupportedException("Duża baza przepisów nie mieści się w kontekście modelu; użyj SearchAsync albo FindAsync.");

    public Task<IReadOnlyList<KnowledgeFragment>> FindAsync(string label, CancellationToken cancellationToken = default) =>
        FindManyAsync([label], cancellationToken);

    public async Task<IReadOnlyList<KnowledgeFragment>> FindManyAsync(IReadOnlyList<string> labels, CancellationToken cancellationToken = default)
    {
        var normalized = labels.Select(KnowledgeLabel.Normalize).OfType<string>().Distinct().ToArray();
        if (normalized.Length == 0)
            return [];

        await using var command = db.CreateCommand(
            "SELECT nr, label, text, part, parts, changes_not_in_text FROM przepisy WHERE label = ANY($1) ORDER BY array_position($1, label), nr");
        command.Parameters.Add(new NpgsqlParameter { Value = normalized });
        return [.. (await ReadRowsAsync(command, cancellationToken)).Select(r => r.Fragment)];
    }

    public async Task<IReadOnlyList<KnowledgeFragment>> SearchAsync(string query, int topK, CancellationToken cancellationToken = default) =>
        (await SearchManyAsync([new SearchQuery(query, topK)], cancellationToken))[0];

    public async Task<IReadOnlyList<IReadOnlyList<KnowledgeFragment>>> SearchManyAsync(
        IReadOnlyList<SearchQuery> queries, CancellationToken cancellationToken = default)
    {
        // Kawałki wszystkich zapytań z numerem zapytania; puste zapytanie (np. sam odstęp) nie ma kawałków.
        List<(int Query, string Text)> chunks = [];
        for (var q = 0; q < queries.Count; q++)
        {
            if (string.IsNullOrWhiteSpace(queries[q].Text))
                continue;

            var parts = QueryChunks.Split(queries[q].Text, maxQueryChars);
            if (parts.Count > MaxChunks)
            {
                logger.LogWarning("Zapytanie ma {Length} znaków; szukam tylko w pierwszych {Chars}", queries[q].Text.Length, MaxChunks * maxQueryChars);
                parts = [.. parts.Take(MaxChunks)];
            }

            chunks.AddRange(parts.Select(part => (q, part)));
        }

        var hits = queries.Select(_ => new List<SearchHit>()).ToList();
        if (chunks.Count > 0)
        {
            // Instrukcja przed pytaniem jak przy pomiarze modelu (QWEN_QUERY_PREFIX w test_embeddings.py), bez spacji po „Query:”.
            var prefix = $"Instruct: {options.Value.QueryInstruction}\nQuery:";
            var texts = chunks.Select(c => prefix + c.Text).ToList();
            foreach (var (start, count) in QueryChunks.Batches(texts, BatchChars, BatchItems))
            {
                var vectors = await embeddings.GenerateAsync(texts.GetRange(start, count), cancellationToken: cancellationToken);
                for (var i = 0; i < count; i++)
                    hits[chunks[start + i].Query].AddRange(await NearestAsync(vectors[i], cancellationToken));
            }
        }

        var best = hits.Select((h, q) => SearchRanking.BestLabels(h, queries[q].TopK)).ToList();
        if (best.All(b => b.Count == 0))
            return [.. queries.Select(_ => (IReadOnlyList<KnowledgeFragment>)[])];

        // Jedno zapytanie po rekordy dla wszystkich zapytań: krótki artykuł w całości (parts = 1, także drugie brzmienie),
        // z długiego część 1 i trafiona część.
        await using var command = db.CreateCommand(
            "SELECT nr, label, text, part, parts, changes_not_in_text FROM przepisy WHERE label = ANY($1) AND (parts = 1 OR part = 1 OR nr = ANY($2))");
        command.Parameters.Add(new NpgsqlParameter { Value = best.SelectMany(b => b).Select(h => h.Label).Distinct().ToArray() });
        command.Parameters.Add(new NpgsqlParameter { Value = best.SelectMany(b => b).Select(h => h.Nr).Distinct().ToArray() });
        var rows = await ReadRowsAsync(command, cancellationToken);

        // Rekord trafiony w jednym zapytaniu nie należy do innego, w którym ta sama etykieta trafiła inną częścią.
        return [.. best.Select(b =>
        {
            var hitNrs = b.Select(h => h.Nr).ToHashSet();
            var labels = b.Select(h => h.Label).ToHashSet();
            return SearchRanking.InRankOrder(
                rows.Where(r => labels.Contains(r.Fragment.Source) && (r.Fragment.Parts == 1 || r.Fragment.Part == 1 || hitNrs.Contains(r.Nr))), b);
        })];
    }

    private async Task<List<SearchHit>> NearestAsync(Embedding<float> vector, CancellationToken cancellationToken)
    {
        await using var nearest = db.CreateCommand("SELECT nr, label, embedding <=> $1 AS distance FROM przepisy ORDER BY distance LIMIT $2");
        nearest.Parameters.Add(new NpgsqlParameter { Value = new HalfVector(Array.ConvertAll(vector.Vector.ToArray(), v => (Half)v)) });
        nearest.Parameters.Add(new NpgsqlParameter { Value = Candidates });
        List<SearchHit> hits = [];
        await using var reader = await nearest.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            hits.Add(new SearchHit(reader.GetInt32(0), reader.GetString(1), reader.GetDouble(2)));
        return hits;
    }

    public async Task<KnowledgeBaseInfo> DescribeAsync(CancellationToken cancellationToken = default)
    {
        await using var command = db.CreateCommand(
            "SELECT count(*), coalesce(array_agg(DISTINCT embedding_model), '{}') FROM przepisy");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new KnowledgeBaseInfo((int)reader.GetInt64(0), reader.GetFieldValue<string[]>(1));
    }

    private static async Task<List<KnowledgeRow>> ReadRowsAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        List<KnowledgeRow> rows = [];
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new KnowledgeRow(reader.GetInt32(0),
                new KnowledgeFragment(reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetInt32(4))
                {
                    ChangesNotInText = reader.GetFieldValue<string[]>(5),
                }));
        }

        return rows;
    }
}
