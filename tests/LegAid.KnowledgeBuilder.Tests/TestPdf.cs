using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

// Buduje PDF ułożony jak Dziennik Ustaw: tekst 10 pt, indeksy i odnośniki 6,5 pt podniesione o 3,5 pt.
// Czcionka standardowa zna tylko WinAnsi, więc w testach nie ma polskich liter.
public sealed class TestPdf
{
    public const double BodySize = 10;
    public const double SmallSize = 6.5;
    public const double SmallRise = 3.5;

    private readonly PdfDocumentBuilder _builder = new();
    private readonly PdfDocumentBuilder.AddedFont _font;
    private PdfPageBuilder _page = null!;
    private double _y;

    public TestPdf()
    {
        _font = _builder.AddStandard14Font(Standard14Font.TimesRoman);
        NewPage();
    }

    /// <summary>Mały tekst podniesiony nad linię: indeks górny albo odnośnik przypisu.</summary>
    public sealed record Small(string Text);

    /// <summary>Mały tekst na linii bazowej, np. spacja 6,5 pt za pogrubionym „Art. 24a.”.</summary>
    public sealed record SmallOnBaseline(string Text);

    /// <summary>Odstęp bez znaku spacji, jak w PDF-ach, które przesuwają litery zamiast wstawiać spację.</summary>
    public sealed record Gap(double Points);

    public TestPdf NewPage()
    {
        _page = _builder.AddPage(PageSize.A4);
        _y = 780;
        return this;
    }

    /// <summary>Jedna linia: napisy zwykłe w rozmiarze <paramref name="size"/>, <see cref="Small"/> mniejsze i wyżej.</summary>
    public TestPdf Line(double size, params object[] parts)
    {
        var x = 72.0;
        foreach (var part in parts)
        {
            if (part is Gap gap)
            {
                x += gap.Points;
                continue;
            }

            IReadOnlyList<Letter> letters = part switch
            {
                Small s => _page.AddText(s.Text, SmallSize, new PdfPoint(x, _y + SmallRise), _font),
                SmallOnBaseline s => _page.AddText(s.Text, SmallSize, new PdfPoint(x, _y), _font),
                string t => _page.AddText(t, size, new PdfPoint(x, _y), _font),
                _ => throw new ArgumentException($"Nieznany fragment: {part}")
            };
            if (letters.Count > 0)
            {
                x = letters[^1].EndBaseLine.X;
            }
        }

        _y -= size * 1.4;
        return this;
    }

    public TestPdf Line(params object[] parts) => Line(BodySize, parts);

    public byte[] Build() => _builder.Build();
}
