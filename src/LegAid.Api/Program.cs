using LegAid.Api.Abstractions;
using LegAid.Api.Infrastructure;
using LegAid.Api.Infrastructure.Anonymization;
using LegAid.Api.Infrastructure.Documents;
using LegAid.Api.Infrastructure.Knowledge;
using LegAid.Api.Logic;
using LegAid.Api.Logic.ContractAnalysis;
using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Logic.Tools;
using LegAid.Api.Presentation.Endpoints;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenAI;

// Composition root: jedyne miejsce, które zna wszystkie warstwy i skleja je przez DI.
// Warstwy: Model, Abstractions, Logic, Infrastructure, Presentation (opis w docs/ARCHITEKTURA.md).
var builder = WebApplication.CreateBuilder(args);

// User-secrets domyślnie ładują się tylko w Development. Gdy aplikacja startuje bez profilu
// z launchSettings.json (np. uruchomienie DLL/exe), środowisko to Production i klucz byłby pusty.
// Ładujemy je więc zawsze, a zmienne środowiskowe dodajemy ponownie, by zachowały pierwszeństwo.
if (!builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);
    builder.Configuration.AddEnvironmentVariables();
}

// Model jest w appsettings.json, klucz w user-secrets albo w zmiennej OpenAI__ApiKey.
builder.Services.AddOptions<OpenAIOptions>()
    .Bind(builder.Configuration.GetSection(OpenAIOptions.SectionName))
    .Validate(o => !string.IsNullOrWhiteSpace(o.ApiKey),
        "Brak klucza OpenAI:ApiKey. Ustaw: dotnet user-secrets set \"OpenAI:ApiKey\" \"sk-...\" albo zmienną OpenAI__ApiKey.")
    .Validate(o => !string.IsNullOrWhiteSpace(o.Model),
        "Brak OpenAI:Model w appsettings.json.")
    .ValidateOnStart();

builder.Services
    .AddChatClient(sp =>
    {
        var openAI = sp.GetRequiredService<IOptions<OpenAIOptions>>().Value;

        // Responses API (/v1/responses), a nie Chat Completions: gpt-6-luna z rozumowaniem obsługuje narzędzia
        // (tool calling, ADR-0011) tylko tutaj; przez /v1/chat/completions zwraca błąd 400.
        // SDK oznacza ten interfejs jako eksperymentalny (OPENAI001), więc przy aktualizacji pakietów OpenAI sprawdzić, czy się nie zmienił.
#pragma warning disable OPENAI001
        return new OpenAIClient(openAI.ApiKey)
            .GetResponsesClient()
            .AsIChatClient(openAI.Model);
#pragma warning restore OPENAI001
    })
    .UseFunctionInvocation()
    .UseLogging();

builder.Services.Configure<KnowledgeOptions>(builder.Configuration.GetSection(KnowledgeOptions.SectionName));
builder.Services.Configure<EmbeddingOptions>(builder.Configuration.GetSection(EmbeddingOptions.SectionName));
builder.Services.Configure<ClockOptions>(builder.Configuration.GetSection(ClockOptions.SectionName));
builder.Services.Configure<MinimumWageOptions>(builder.Configuration.GetSection(MinimumWageOptions.SectionName));
builder.Services.AddSingleton<LegalTools>();

// Źródło przepisów według Knowledge:Source: mała baza z pliku (ADR-0003) albo Postgres z wyszukiwaniem (ADR-0012).
// Postgres bez danych połączenia to błąd przy starcie, bez cichego powrotu do pliku.
var knowledgeSource = builder.Configuration.GetSection(KnowledgeOptions.SectionName).Get<KnowledgeOptions>()?.Source ?? KnowledgeSourceKind.File;
if (knowledgeSource == KnowledgeSourceKind.Postgres)
{
    var connectionString = builder.Configuration.GetConnectionString("Knowledge");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "Knowledge:Source to Postgres, a brak ConnectionStrings:Knowledge. Ustaw: dotnet user-secrets set ConnectionStrings:Knowledge " +
            "\"Host=...;Database=...;Username=...;Password=...\" --project src/LegAid.Api albo zmień Knowledge:Source na File.");
    }

    // Przez fabrykę, żeby kontener zamknął pulę połączeń przy wyłączaniu aplikacji.
    builder.Services.AddSingleton(_ => PostgresKnowledgeSource.CreateDataSource(connectionString));
    // Jeden HttpClient na całą aplikację; PooledConnectionLifetime odświeża połączenia (np. po zmianie trasy w Tailscale).
    // Limit czasu z zapasem na długie zapytanie: serwer liczy ok. 285 tokenów na sekundę.
    builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp => new OllamaEmbeddingGenerator(
        new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromMinutes(2) },
        sp.GetRequiredService<IOptions<EmbeddingOptions>>()));
    builder.Services.AddSingleton<IKnowledgeSource>(sp => new PostgresKnowledgeSource(
        sp.GetRequiredService<NpgsqlDataSource>(),
        sp.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>(),
        sp.GetRequiredService<IOptions<EmbeddingOptions>>(),
        sp.GetRequiredService<ILogger<PostgresKnowledgeSource>>()));
}
else
{
    builder.Services.AddSingleton<IKnowledgeSource>(
        new FileKnowledgeSource(Path.Combine(AppContext.BaseDirectory, "Infrastructure", "Knowledge", "przepisy.txt")));
}

builder.Services.AddSingleton<KnowledgeSelector>();

builder.Services.AddSingleton<IAnonymizer, RegexAnonymizer>();
builder.Services.AddSingleton<IDocumentTextExtractor, DocumentTextExtractor>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AgentMessages>();

builder.Services.AddScoped<ILegalAgent, LegalAgent>();
builder.Services.AddScoped<ContractAnalystAgent>();
builder.Services.AddScoped<ClauseReviewerAgent>();
builder.Services.AddScoped<ReportVerifierAgent>();
builder.Services.AddScoped<ContractAnalyzer>();

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();

var app = builder.Build();

await LogKnowledgeBaseAsync(app);

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // /openapi/v1.json
    app.MapKnowledgeSearchEndpoint(); // /api/knowledge/search?q=…: co dostałby agent
}

// Prezentacja: czat z wwwroot/index.html pod adresem /. Folder zostaje w korzeniu projektu,
// bo ASP.NET Core domyślnie serwuje i publikuje pliki statyczne właśnie z wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapAgentEndpoints();
app.MapContractEndpoints();
app.MapKnowledgeEndpoints();

app.Run();

// Przy starcie: ile przepisów i skąd. Dla Postgresa sprawdzamy też model wektorów: wektory różnych modeli są nieporównywalne,
// a wyszukiwanie dawałoby wtedy przypadkowe wyniki bez żadnego błędu. Niedostępny serwer to tylko ostrzeżenie, bo może wrócić.
static async Task LogKnowledgeBaseAsync(WebApplication app)
{
    var knowledge = app.Services.GetRequiredService<IKnowledgeSource>();
    if (knowledge is not PostgresKnowledgeSource postgres)
    {
        app.Logger.LogInformation("Baza wiedzy: plik, wczytano {Count} przepisów", knowledge.GetAll().Count);
        return;
    }

    var model = app.Services.GetRequiredService<IOptions<EmbeddingOptions>>().Value.Model;
    KnowledgeBaseInfo info;
    try
    {
        info = await postgres.DescribeAsync();
    }
    // Tylko brak połączenia (serwer wyłączony, brak VPN). Błąd zwrócony przez Postgresa (złe hasło, brak tabeli przepisy)
    // to zła konfiguracja, więc aplikacja nie startuje.
    catch (Exception e) when (e is NpgsqlException and not PostgresException or TimeoutException)
    {
        app.Logger.LogWarning("Baza wiedzy: Postgres niedostępny ({Message}); wyszukiwanie nie zadziała, dopóki serwer nie wróci", e.Message);
        return;
    }

    if (info.Models.Any(m => m != model))
    {
        throw new InvalidOperationException(
            $"Wektory w bazie policzono modelem {string.Join(", ", info.Models)}, a Embeddings:Model to {model}. Przeładuj bazę albo popraw ustawienie.");
    }

    app.Logger.LogInformation("Baza wiedzy: Postgres, {Count} przepisów, model {Model}", info.Count, model);
}
