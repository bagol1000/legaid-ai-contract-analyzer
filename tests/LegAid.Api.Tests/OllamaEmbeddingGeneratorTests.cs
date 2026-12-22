using System.Net;
using System.Text;
using System.Text.Json;
using LegAid.Api.Infrastructure.Knowledge;
using Microsoft.Extensions.Options;

public class OllamaEmbeddingGeneratorTests
{
    private static readonly EmbeddingOptions Settings = new() { OllamaUrl = "http://serwer:11434/", Model = "qwen3-embedding:4b" };

    // Tak samo jak narzędzie ładujące bazę (ADR-0012): bez ucinania tekstu i z kontekstem 8192.
    [Fact]
    public async Task SendsTextsToApiEmbedWithoutTruncation()
    {
        var handler = new FakeOllama(_ => Ok([[1f, 2f], [3f, 4f]]));

        await Generator(handler).GenerateAsync(["pierwszy", "drugi"]);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("http://serwer:11434/api/embed", request.Url);
        var body = JsonDocument.Parse(request.Body).RootElement;
        Assert.Equal("qwen3-embedding:4b", body.GetProperty("model").GetString());
        Assert.Equal(["pierwszy", "drugi"], body.GetProperty("input").EnumerateArray().Select(e => e.GetString()));
        Assert.False(body.GetProperty("truncate").GetBoolean());
        Assert.Equal(8192, body.GetProperty("options").GetProperty("num_ctx").GetInt32());
    }

    [Fact]
    public async Task ReturnsVectorsInOrderOfTexts()
    {
        var embeddings = await Generator(new FakeOllama(_ => Ok([[1f, 2f], [3f, 4f]]))).GenerateAsync(["pierwszy", "drugi"]);

        Assert.Equal([[1f, 2f], [3f, 4f]], embeddings.Select(e => e.Vector.ToArray()));
    }

    // Połączenie przez Tailscale czasem się zrywa, więc ponawiamy.
    [Fact]
    public async Task RetriesAfterConnectionFailure()
    {
        var handler = new FakeOllama(attempt => attempt == 1 ? throw new HttpRequestException("zerwane połączenie") : Ok([[1f]]));

        var embeddings = await Generator(handler).GenerateAsync(["tekst"]);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Single(embeddings);
    }

    [Fact]
    public async Task GivesUpAfterThreeAttempts()
    {
        var handler = new FakeOllama(_ => throw new HttpRequestException("serwer wyłączony"));

        await Assert.ThrowsAsync<HttpRequestException>(() => Generator(handler).GenerateAsync(["tekst"]));
        Assert.Equal(3, handler.Requests.Count);
    }

    // Przekroczony czas to zwykle zajęta karta; ponowienie wysłałoby tę samą pracę jeszcze raz i kazało czekać kilka razy dłużej.
    [Fact]
    public async Task DoesNotRetryAfterTimeout()
    {
        var handler = new FakeOllama(_ => throw new TaskCanceledException("timeout", new TimeoutException()));

        await Assert.ThrowsAsync<TaskCanceledException>(() => Generator(handler).GenerateAsync(["tekst"]));
        Assert.Single(handler.Requests);
    }

    // Błąd Ollamy (np. za długi tekst) nie minie po ponowieniu, więc od razu zgłaszamy go z treścią odpowiedzi.
    [Fact]
    public async Task ReportsOllamaErrorWithoutRetrying()
    {
        var handler = new FakeOllama(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"error":"input length exceeds the context length"}""")
        });

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Generator(handler).GenerateAsync(["tekst"]));
        Assert.Contains("input length exceeds the context length", error.Message);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task RejectsWrongNumberOfVectors()
    {
        var handler = new FakeOllama(_ => Ok([[1f]]));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Generator(handler).GenerateAsync(["pierwszy", "drugi"]));
    }

    private static OllamaEmbeddingGenerator Generator(FakeOllama handler) =>
        new(new HttpClient(handler), Options.Create(Settings), retryDelay: TimeSpan.Zero);

    private static HttpResponseMessage Ok(float[][] embeddings) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(new { embeddings }), Encoding.UTF8, "application/json")
    };

    // Udawana Ollama: zapamiętuje żądania, odpowiedź zależy od numeru próby.
    private sealed class FakeOllama(Func<int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), await request.Content!.ReadAsStringAsync(cancellationToken)));
            return respond(Requests.Count);
        }
    }
}
