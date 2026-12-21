namespace LegAid.Api.Model;

/// <param name="Text">Odpowiedź agenta.</param>
/// <param name="Model">Model, który ją wygenerował.</param>
/// <param name="UnverifiedLabels">Etykiety przepisów z odpowiedzi, których agent nie dostał (mógł je podać z pamięci).</param>
public sealed record LegalAgentAnswer(string Text, string? Model, IReadOnlyList<string> UnverifiedLabels);

/// <summary>Kawałek odpowiedzi strumieniowej albo jej koniec.</summary>
public abstract record LegalAgentUpdate;

public sealed record LegalAgentTextDelta(string Text) : LegalAgentUpdate;

/// <param name="UnverifiedLabels">Jak w <see cref="LegalAgentAnswer"/>; znane dopiero po całej odpowiedzi.</param>
public sealed record LegalAgentCompleted(IReadOnlyList<string> UnverifiedLabels) : LegalAgentUpdate;
