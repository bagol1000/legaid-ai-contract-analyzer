namespace LegAid.KnowledgeBuilder.Sejm;

// Pobiera pliki z API Sejmu (ELI, bez klucza) i trzyma je w katalogu cache, żeby kolejne uruchomienia nie pobierały ich znowu.
public sealed class EliClient(HttpClient http, string cacheDirectory)
{
    public const string BaseAddress = "https://api.sejm.gov.pl/eli/acts/";

    /// <param name="eli">Np. "DU/2026/1245".</param>
    public Task<byte[]> GetTextPdfAsync(string eli) => GetAsync($"{eli}/text.pdf", $"{eli.Replace('/', '-')}.pdf");

    /// <summary>Odwołania aktu (m.in. akty zmieniające). Zmieniają się przy każdej nowelizacji, więc zawsze pytamy API.</summary>
    /// <remarks>Zapora API co jakiś czas zwraca stronę „Request Rejected” zamiast JSON, czasem tylko dla jednego z adresów.
    /// Dlatego próbujemy metadanych, potem /references, każdego dwa razy z przerwą. Udaną odpowiedź zapisujemy w cache;
    /// gdy API odmówi, zwracamy ostatni zapis z jego datą (<c>SavedAt</c>), a bez zapisu rzucamy wyjątek.</remarks>
    public async Task<(string Json, DateTime? SavedAt)> GetReferencesAsync(string eli)
    {
        var file = Path.Combine(cacheDirectory, $"{eli.Replace('/', '-')}-references.json");
        try
        {
            string json;
            try
            {
                json = await GetJsonAsync(eli);
            }
            catch (HttpRequestException)
            {
                json = await GetJsonAsync($"{eli}/references");
            }

            Directory.CreateDirectory(cacheDirectory);
            await File.WriteAllTextAsync(file, json);
            return (json, null);
        }
        catch (HttpRequestException) when (File.Exists(file))
        {
            return (await File.ReadAllTextAsync(file), File.GetLastWriteTime(file));
        }
    }

    private async Task<string> GetJsonAsync(string path)
    {
        const int attempts = 2;
        for (var attempt = 1; ; attempt++)
        {
            using var response = await http.GetAsync(BaseAddress + path);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentType?.MediaType == "application/json")
            {
                return await response.Content.ReadAsStringAsync();
            }

            if (attempt == attempts)
            {
                throw new HttpRequestException($"API zwróciło {response.Content.Headers.ContentType?.MediaType} zamiast JSON ({attempts} próby)");
            }

            await Task.Delay(TimeSpan.FromSeconds(10));
        }
    }

    public async Task<string> GetStructAsync(string eli) =>
        System.Text.Encoding.UTF8.GetString(await GetAsync($"{eli}/struct", $"{eli.Replace('/', '-')}-struct.json"));

    private async Task<byte[]> GetAsync(string path, string fileName)
    {
        var file = Path.Combine(cacheDirectory, fileName);
        if (File.Exists(file))
        {
            return await File.ReadAllBytesAsync(file);
        }

        var bytes = await http.GetByteArrayAsync(BaseAddress + path);
        Directory.CreateDirectory(cacheDirectory);
        await File.WriteAllBytesAsync(file, bytes);
        return bytes;
    }
}
