using System.Text.RegularExpressions;

namespace LegAid.Api.Model;

// Etykieta przepisu tak, jak jest w bazie: akt, „art.” albo „§” i numer, np. „KC art. 484”.
// Model i użytkownicy dopisują paragraf, punkt albo przecinek („KC art. 484 § 2”, „Ustawa o ochronie praw lokatorów, art. 6”),
// a baza trzyma cały artykuł, więc przed wyszukaniem ucinamy wszystko po numerze.
public static partial class KnowledgeLabel
{
    public static string? Normalize(string label)
    {
        var match = Pattern().Match(label.Trim());
        return match.Success ? $"{match.Groups["act"].Value} {match.Groups["unit"].Value} {match.Groups["num"].Value}" : null;
    }

    // Akt z etykiety, np. „KC” z „KC art. 484 § 2”.
    public static string? Act(string label)
    {
        var match = Pattern().Match(label.Trim());
        return match.Success ? match.Groups["act"].Value : null;
    }

    // Akt nie zaczyna się od „art.” ani „§”: w „art. 30 § 1 KP” aktem nie jest „art. 30”.
    [GeneratedRegex(@"^(?!(?:art\.|§)\s)(?<act>.+?),? (?<unit>art\.|§) (?<num>\d+[a-zł]{0,3}[⁰¹²³⁴⁵⁶⁷⁸⁹ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖʳˢᵗᵘᵛʷˣʸᶻ]*)")]
    private static partial Regex Pattern();
}
