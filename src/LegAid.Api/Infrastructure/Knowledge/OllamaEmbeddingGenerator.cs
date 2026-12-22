using System.Net.Http.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace LegAid.Api.Infrastructure.Knowledge;

// Embeddingi z Ollamy przez natywne /api/embed, z tymi samymi ustawieniami co narzędzie ładujące bazę (ADR-0012):
// truncate:false, żeby za długi tekst dał błąd zamiast cichego ucięcia, i kontekst 8192 tokenów.
// Interfejs IEmbeddingGenerator z Microsoft.Extensions.AI, jak IChatClient dla modelu czatu (ADR-0001).
public sealed class OllamaEmbeddingGenerator(HttpClient http, IOptions<EmbeddingOptions> options, TimeSpan? retryDelay = null)
    : IEmbeddingGenerator<string, Embedding<float>>
{
    public const int ContextTokens = 8192;
    private const int MaxAttempts = 3;

    private readonly TimeSpan _retryDelay = retryDelay ?? TimeSpan.FromSeconds(1);

    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? generationOptions = null, CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        List<string> input = [.. values];
        var request = new { model = settings.Model, input, truncate = false, options = new { num_ctx = ContextTokens } };
        var url = $"{settings.OllamaUrl.TrimEnd('/')}/api/embed";

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var response = await http.PostAsJsonAsync(url, request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException(
                        $"Ollama ({url}) zwróciła {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(cancellationToken)}");
                }

                var result = await response.Content.ReadFromJsonAsync<EmbedResponse>(cancellationToken);
                if (result?.Embeddings is not { } embeddings || embeddings.Length != input.Count)
                    throw new InvalidOperationException($"Ollama ({url}) zwróciła inną liczbę wektorów niż tekstów.");

                return [.. embeddings.Select(e => new Embedding<float>(e) { ModelId = settings.Model })];
            }
            // Chwilowa przerwa w VPN. Przekroczonego czasu nie ponawiamy: karta jest zajęta, a ponowienie wysłałoby tę samą pracę
            // jeszcze raz i kazało czekać kilka razy dłużej. Anulowania przez wywołującego też nie.
            catch (HttpRequestException) when (!cancellationToken.IsCancellationRequested && attempt < MaxAttempts)
            {
                await Task.Delay(_retryDelay * attempt, cancellationToken);
            }
        }
    }

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose() => http.Dispose();

    private sealed record EmbedResponse(float[][] Embeddings);
}
