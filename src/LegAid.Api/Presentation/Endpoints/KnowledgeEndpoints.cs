using LegAid.Api.Abstractions;
using LegAid.Api.Model;
using Microsoft.AspNetCore.Http.HttpResults;

namespace LegAid.Api.Presentation.Endpoints;

/// <param name="Label">Etykieta przepisu w bazie, np. "KC art. 484" (bez paragrafu, o który pytano).</param>
/// <param name="Texts">Treść; kilka pozycji, gdy przepis ma dwa brzmienia albo kilka części.</param>
public sealed record KnowledgeArticleResponse(string Label, IReadOnlyList<string> Texts);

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
}
