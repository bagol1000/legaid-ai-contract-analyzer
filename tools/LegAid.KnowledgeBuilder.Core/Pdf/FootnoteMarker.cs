using System.Text.RegularExpressions;

namespace LegAid.KnowledgeBuilder.Pdf;

// Odnośnik przypisu w tekście linii: ⟦7⟧. Takich nawiasów nie ma w tekstach ustaw, więc nie pomylą się z treścią.
public static partial class FootnoteMarker
{
    public static string Of(string id) => $"⟦{id}⟧";

    /// <summary>Jeden odnośnik, numer w grupie 1.</summary>
    [GeneratedRegex(@"⟦([^⟧]+)⟧")]
    public static partial Regex Pattern();
}
