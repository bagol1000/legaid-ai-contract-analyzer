using LegAid.Api.Abstractions;
using LegAid.Api.Logic.Knowledge;
using LegAid.Api.Model;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LegAid.Api.Presentation.Endpoints;

/// <param name="Label">Etykieta przepisu w bazie, np. "KC art. 484" (bez paragrafu, o który pytano).</param>
/// <param name="Texts">Treść; kilka pozycji, gdy przepis ma dwa brzmienia albo kilka części.</param>
public sealed record KnowledgeArticleResponse(string Label, IReadOnlyList<string> Texts);

/// <summary>Jeden rekord bazy: artykuł albo część długiego artykułu.</summary>
public sealed record KnowledgeFragmentDto(string Label, int Part, int Parts, string Text);

/// <summary>Przepisy, które dostałby agent dla zapytania, w kolejności, w jakiej trafią do modelu.</summary>
public sealed record KnowledgeSearchResponse(
    IReadOnlyList<KnowledgeFragmentDto> Core, IReadOnlyList<KnowledgeFragmentDto> Cited, IReadOnlyList<KnowledgeFragmentDto> Found);

public static class KnowledgeEndpoints
{
    public static IEndpointRouteBuilder MapKnowledgeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/knowledge", GetAsync)
            .WithTags("Przepisy")
            .WithName("GetKnowledgeArticle")
            .WithSummary("Treść przepisu z bazy po etykiecie, np. ?label=KC art. 484 § 2. Służy do podglądu przepisu w czacie.");

        return app;
    }

    // Tylko w trybie Development (Program.cs): narzędzie zespołu do sprawdzania wyszukiwania, np. czy agent przeoczył
    // przepis, bo go nie dostał, czy dostał i nie użył. Każde wywołanie liczy wektor w Ollamie na serwerze.
    public static IEndpointRouteBuilder MapKnowledgeSearchEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/knowledge/search", SearchAsync)
            .WithTags("Przepisy")
            .WithName("SearchKnowledge")
            .WithSummary("Przepisy, które dostałby agent dla zapytania ?q=…: stały rdzeń, powołane wprost i wyszukane.");

        return app;
    }

    private static async Task<Results<Ok<KnowledgeArticleResponse>, NotFound, ValidationProblem>> GetAsync(
        string? label, IKnowledgeSource knowledge, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(label) || KnowledgeLabel.Normalize(label) is not { } normalized)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["label"] = ["Podaj etykietę przepisu, np. KC art. 483."]
            });
        }

        var fragments = await knowledge.FindAsync(label, cancellationToken);
        return fragments.Count == 0
            ? TypedResults.NotFound()
            : TypedResults.Ok(new KnowledgeArticleResponse(normalized, [.. fragments.Select(f => f.Text)]));
    }

    private static async Task<Results<Ok<KnowledgeSearchResponse>, ValidationProblem>> SearchAsync(
        string? q, KnowledgeSelector selector, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["q"] = ["Podaj pytanie albo zapis umowy."]
            });
        }

        var selection = await selector.SelectAsync(q, cancellationToken);
        return TypedResults.Ok(new KnowledgeSearchResponse(Dto(selection.Core), Dto(selection.Cited), Dto(selection.Found)));

        static List<KnowledgeFragmentDto> Dto(IEnumerable<KnowledgeFragment> fragments) =>
            [.. fragments.Select(f => new KnowledgeFragmentDto(f.Source, f.Part, f.Parts, f.Text))];
    }
}
