using LegAid.Api.Infrastructure.Knowledge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

// Prawdziwa baza na serwerze i Ollama z modelem (ADR-0012), przez Tailscale. Dane połączenia z user-secrets LegAid.Api;
// bez nich (albo bez VPN) testy są pomijane, więc zwykłe `dotnet test` działa wszędzie.
// Tylko te testy: dotnet test --filter Category=Postgres
[Trait("Category", "Postgres")]
public sealed class PostgresKnowledgeSourceTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [SkippableFact]
    public async Task DescribesLoadedBase()
    {
        var info = await Source().DescribeAsync();

        Assert.True(info.Count > 3000, $"W bazie tylko {info.Count} przepisów.");
        Assert.Equal(["qwen3-embedding:4b"], info.Models);
    }

    [SkippableTheory]
    [InlineData("Nowy pracodawca chce mnie zatrudnić najpierw na pół roku okresu próbnego. Czy może to być aż tak długo?", "KP art. 25")]
    [InlineData("§ 11. Za każde spóźnienie do pracy Pracodawca potrąci Pracownikowi z wynagrodzenia karę w wysokości 100 zł.", "KP art. 108")]
    [InlineData("Szef każe mi zostawać po godzinach, ale płaci tylko zwykłą stawkę, bez żadnego dodatku. Czy tak można?", "KP art. 151¹")]
    public async Task SearchFindsExpectedArticle(string query, string expected)
    {
        var found = await Source().SearchAsync(query, topK: 15);

        Assert.Contains(expected, found.Select(f => f.Source));
        Assert.True(found.Select(f => f.Source).Distinct().Count() <= 15);
    }

    // Paragrafy umowy naraz: wynik dla każdego zapytania osobno, w kolejności zapytań; puste zapytanie nic nie daje.
    [SkippableFact]
    public async Task SearchManyReturnsResultPerQuery()
    {
        var results = await Source().SearchManyAsync(
        [
            new("§ 11. Za każde spóźnienie do pracy Pracodawca potrąci Pracownikowi z wynagrodzenia karę w wysokości 100 zł.", 15),
            new("   ", 15),
            new("§ 6. Pracownik rezygnuje z prawa do urlopu wypoczynkowego w zamian za podwyższone wynagrodzenie zasadnicze.", 5),
        ]);

        Assert.Equal(3, results.Count);
        Assert.Contains("KP art. 108", results[0].Select(f => f.Source));
        Assert.Empty(results[1]);
        Assert.Contains("KP art. 152", results[2].Select(f => f.Source));
        Assert.True(results[2].Select(f => f.Source).Distinct().Count() <= 5);
    }

    // Z długiego artykułu: trafiona część i część 1 ze wstępem („Użyte w ustawie określenia oznaczają:”).
    [SkippableFact]
    public async Task SearchAddsFirstPartOfLongArticle()
    {
        var found = await Source().SearchAsync(
            "niepełnosprawność osoby, która nie ukończyła 16 lat, w rozumieniu ustawy o rehabilitacji zawodowej i społecznej", topK: 15);

        var parts = found.Where(f => f.Source == "Ustawa o pracowniczych planach kapitałowych art. 2").ToList();
        Assert.Equal(2, parts.Count);
        Assert.Equal(1, parts[0].Part);
        Assert.Contains("Użyte w ustawie określenia oznaczają", parts[0].Text);
        Assert.True(parts[1].Part > 1);
    }

    // Zapytanie dłuższe niż limit dzielimy na kawałki: przepisy pasujące do początku i do końca są w wyniku.
    // Limit 150 znaków zamiast 8000, żeby test trwał sekundy, a nie kilkanaście (serwer liczy ok. 285 tokenów na sekundę).
    [SkippableFact]
    public async Task LongQueryFindsArticlesForEachChunk()
    {
        Source();
        var source = new PostgresKnowledgeSource(fixture.Db!, PostgresFixture.Embeddings(), Options.Create(PostgresFixture.Settings()),
            NullLogger<PostgresKnowledgeSource>.Instance, maxQueryChars: 150);
        var query = "Nowy pracodawca chce mnie zatrudnić najpierw na pół roku okresu próbnego. Czy może to być aż tak długo?\n"
            + "Szef każe mi zostawać po godzinach, ale płaci tylko zwykłą stawkę, bez żadnego dodatku. Czy tak można?";
        Assert.Equal(2, QueryChunks.Split(query, 150).Count);

        var labels = (await source.SearchAsync(query, topK: 15)).Select(f => f.Source).ToList();

        Assert.Contains("KP art. 25", labels);
        Assert.Contains("KP art. 151¹", labels);
    }

    [SkippableFact]
    public async Task FindReturnsArticleWithoutParagraph()
    {
        var found = await Source().FindAsync("KP art. 101¹ § 1");

        Assert.NotEmpty(found);
        Assert.All(found, f => Assert.Equal("KP art. 101¹", f.Source));
    }

    [SkippableFact]
    public async Task FindReturnsAllPartsInOrder()
    {
        var found = await Source().FindAsync("Ustawa o pracowniczych planach kapitałowych art. 2");

        Assert.Equal([1, 2, 3, 4], found.Select(f => f.Part));
    }

    // Rdzeń i powołane jednym zapytaniem, w kolejności etykiet, części w kolejności z aktu.
    [SkippableFact]
    public async Task FindManyReturnsArticlesInOrderOfLabels()
    {
        var found = await Source().FindManyAsync(
            ["KP art. 18", "KP art. 9999", "Ustawa o pracowniczych planach kapitałowych art. 2", "KC art. 385¹ § 1"]);

        Assert.Equal(["KP art. 18", "Ustawa o pracowniczych planach kapitałowych art. 2", "KC art. 385¹"], found.Select(f => f.Source).Distinct());
        Assert.Equal([1, 2, 3, 4], found.Where(f => f.Parts == 4).Select(f => f.Part));
    }

    // Nowelizacje spoza tekstu jednolitego: model ma wiedzieć, że tekst może być nieaktualny.
    [SkippableFact]
    public async Task FragmentsCarryChangesNotInText()
    {
        var pit = Assert.Single(await Source().FindAsync("Ustawa o podatku dochodowym od osób fizycznych art. 1"));
        var kp = Assert.Single(await Source().FindAsync("KP art. 1"));

        Assert.Contains(pit.ChangesNotInText, change => change.StartsWith("Dz.U. "));
        Assert.Empty(kp.ChangesNotInText);
    }

    [SkippableFact]
    public async Task FindReturnsEmptyForUnknownLabel()
    {
        Assert.Empty(await Source().FindAsync("KP art. 9999"));
    }

    // Duża baza nie mieści się w kontekście modelu, więc nie oddajemy jej w całości.
    [Fact]
    public void GetAllIsNotSupported()
    {
        Assert.Throws<NotSupportedException>(() => Offline().GetAll());
    }

    // Puste zapytanie (np. sam odstęp w paragrafie) niczego nie szuka i nie woła Ollamy ani bazy.
    [Fact]
    public async Task BlankQueryFindsNothing()
    {
        Assert.Empty(await Offline().SearchAsync(new string(' ', 9000) + "\n\n", topK: 15));
    }

    // Źródło bez serwera: nieistniejący host bazy i Ollama, która oblewa test przy każdym wywołaniu.
    private static PostgresKnowledgeSource Offline() =>
        new(PostgresKnowledgeSource.CreateDataSource("Host=nieistniejacy"),
            new OllamaEmbeddingGenerator(new HttpClient(new FailingHandler()), Options.Create(new EmbeddingOptions())),
            Options.Create(new EmbeddingOptions()), NullLogger<PostgresKnowledgeSource>.Instance);

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new Xunit.Sdk.XunitException("Nie powinno wołać Ollamy.");
    }

    private PostgresKnowledgeSource Source()
    {
        Skip.If(fixture.Source is null, "Brak ConnectionStrings:Knowledge w user-secrets albo serwer z bazą niedostępny.");
        return fixture.Source!;
    }
}

// Połączenie sprawdzane raz dla wszystkich testów klasy, z krótkim limitem czasu, żeby bez VPN pominięcie trwało chwilę.
public sealed class PostgresFixture : IAsyncLifetime
{
    private static readonly IConfiguration Config = new ConfigurationBuilder()
        .AddUserSecrets<Program>(optional: true)
        .AddEnvironmentVariables()
        .Build();

    public NpgsqlDataSource? Db { get; private set; }
    public PostgresKnowledgeSource? Source { get; private set; }

    public static EmbeddingOptions Settings() => Config.GetSection(EmbeddingOptions.SectionName).Get<EmbeddingOptions>() ?? new();

    public static OllamaEmbeddingGenerator Embeddings() =>
        new(new HttpClient { Timeout = TimeSpan.FromSeconds(60) }, Options.Create(Settings()));

    public async Task InitializeAsync()
    {
        var connectionString = Config.GetConnectionString("Knowledge");
        if (string.IsNullOrWhiteSpace(connectionString))
            return;

        try
        {
            Db = PostgresKnowledgeSource.CreateDataSource(new NpgsqlConnectionStringBuilder(connectionString) { Timeout = 5 }.ConnectionString);
            var source = new PostgresKnowledgeSource(Db, Embeddings(), Options.Create(Settings()), NullLogger<PostgresKnowledgeSource>.Instance);
            await source.DescribeAsync();
            // Ollama też musi odpowiadać, inaczej testy wyszukiwania oblałyby się po kilku ponowieniach zamiast zostać pominięte.
            using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            using var tags = await probe.GetAsync($"{Settings().OllamaUrl.TrimEnd('/')}/api/tags");
            if (tags.IsSuccessStatusCode)
                Source = source;
        }
        catch (Exception e) when (e is NpgsqlException or TimeoutException or HttpRequestException or TaskCanceledException or ArgumentException)
        {
            // serwer niedostępny (np. bez VPN) albo zły format danych połączenia: testy zostaną pominięte
        }
    }

    public async Task DisposeAsync()
    {
        if (Db is not null)
            await Db.DisposeAsync();
    }
}
