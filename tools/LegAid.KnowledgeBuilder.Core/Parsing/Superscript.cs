namespace LegAid.KnowledgeBuilder.Parsing;

// Indeksy górne w numerach artykułów i paragrafów: 385¹, 18³ᶜᵃ. Zapisujemy je znakami Unicode, jak w przepisy.txt.
public static class Superscript
{
    private const string Plain = "0123456789abcdefghijklmnoprstuvwxyz";
    private const string Raised = "⁰¹²³⁴⁵⁶⁷⁸⁹ᵃᵇᶜᵈᵉᶠᵍʰⁱʲᵏˡᵐⁿᵒᵖʳˢᵗᵘᵛʷˣʸᶻ"; // „q” nie ma odpowiednika

    public static string ToUnicode(string index) => Map(index, Plain, Raised);

    public static string FromUnicode(string superscript) => Map(superscript, Raised, Plain);

    public static bool IsSuperscript(char c) => Raised.Contains(c);

    private static string Map(string text, string from, string to) =>
        string.Concat(text.Select(c => from.IndexOf(c) is var i and >= 0
            ? to[i]
            : throw new FormatException($"Znak '{c}' w indeksie „{text}” nie ma odpowiednika.")));
}
