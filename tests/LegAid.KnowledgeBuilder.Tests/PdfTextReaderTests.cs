using LegAid.KnowledgeBuilder.Pdf;
using static TestPdf;

public class PdfTextReaderTests
{
    [Fact]
    public void BracketedSmallTextAfterNumberIsSuperscript()
    {
        var pdf = new TestPdf().Line("Art. 18", new Small("[3b]"), ". Tekst.").Build();

        var lines = PdfTextReader.Read(pdf);

        Assert.Equal("Art. 18³ᵇ. Tekst.", Assert.Single(lines).Text);
    }

    [Fact]
    public void ParagraphNumberCanHaveSuperscript()
    {
        var pdf = new TestPdf().Line("§ 4", new Small("[1]"), ". Tekst.").Build();

        Assert.Equal("§ 4¹. Tekst.", Assert.Single(PdfTextReader.Read(pdf)).Text);
    }

    [Fact]
    public void SmallSpaceOnBaselineIsKept()
    {
        // Jak w ustawie o pracownikach tymczasowych: spacja 6,5 pt i przerwa poniżej progu brakującej spacji.
        var pdf = new TestPdf().Line("Art. 9a.", new SmallOnBaseline(" "), new Gap(-0.3), "Pracodawca.").Build();

        Assert.Equal("Art. 9a. Pracodawca.", Assert.Single(PdfTextReader.Read(pdf)).Text);
    }

    [Fact]
    public void RaisedSmallSpaceIsKept()
    {
        // Jak w ustawie o zwalczaniu nieuczciwej konkurencji: spacja 6,5 pt podniesiona jak odnośnik przypisu.
        var pdf = new TestPdf().Line("Art. 24a.", new Small(" "), new Gap(-0.3), "Kto organizuje.").Build();

        Assert.Equal("Art. 24a. Kto organizuje.", Assert.Single(PdfTextReader.Read(pdf)).Text);
    }

    [Fact]
    public void FootnoteReferenceIsMarked()
    {
        var pdf = new TestPdf().Line(new Small("7)"), "§ 3. Tekst.").Build();

        Assert.Equal("⟦7⟧§ 3. Tekst.", Assert.Single(PdfTextReader.Read(pdf)).Text);
    }

    [Fact]
    public void FootnoteReferenceAfterSuperscriptIsMarked()
    {
        var pdf = new TestPdf().Line("Art. 18", new Small("[3ca]10)"), ". Tekst.").Build();

        Assert.Equal("Art. 18³ᶜᵃ⟦10⟧. Tekst.", Assert.Single(PdfTextReader.Read(pdf)).Text);
    }

    [Fact]
    public void LetterAndAsteriskFootnoteReferencesAreMarked()
    {
        var pdf = new TestPdf()
            .Line("(Dz. U. z 2024 r. poz. 1530, z pozn. zm.)", new Small("a)"))
            .Line("Minister Pracy", new Small("*)"))
            .Build();

        Assert.Equal(["(Dz. U. z 2024 r. poz. 1530, z pozn. zm.)⟦a⟧", "Minister Pracy⟦*⟧"], PdfTextReader.Read(pdf).Select(l => l.Text));
    }

    [Fact]
    public void FootnoteTextKeepsItsMarker()
    {
        var pdf = new TestPdf().Line("Tekst ustawy.").Line(9, new Small("7)"), " Dodany przez art. 1.").Build();

        Assert.Equal("⟦7⟧ Dodany przez art. 1.", PdfTextReader.Read(pdf)[1].Text);
    }

    [Fact]
    public void SmallDigitsGluedToLetterAreSuperscript()
    {
        var pdf = new TestPdf().Line("powierzchnia 30 m", new Small("2"), " lokalu").Build();

        Assert.Equal("powierzchnia 30 m² lokalu", Assert.Single(PdfTextReader.Read(pdf)).Text);
    }

    [Fact]
    public void UnbracketedSmallDigitsGluedToNumberAreSuperscript()
    {
        // Tak wyglądają indeksy we wstępie obwieszczenia.
        var pdf = new TestPdf().Line("o ktorych mowa w art. 302", new Small("1"), " § 1-7").Build();

        Assert.Equal("o ktorych mowa w art. 302¹ § 1-7", Assert.Single(PdfTextReader.Read(pdf)).Text);
    }

    [Fact]
    public void SmallTextIsNotAttachedToLineAboveIt()
    {
        var pdf = new TestPdf()
            .Line("Pierwsza linia.")
            .Line("Art. 5", new Small("[2]"), ". Druga linia.")
            .Build();

        Assert.Equal(["Pierwsza linia.", "Art. 5². Druga linia."], PdfTextReader.Read(pdf).Select(l => l.Text));
    }

    [Fact]
    public void InsertsSpaceForGapWithoutSpaceCharacter()
    {
        var pdf = new TestPdf().Line("Art. 47.", new Gap(2.5), "§ 1. Tekst.").Build();

        Assert.Equal("Art. 47. § 1. Tekst.", Assert.Single(PdfTextReader.Read(pdf)).Text);
    }

    [Fact]
    public void KeepsPageNumberAndFontSize()
    {
        var pdf = new TestPdf()
            .Line("Tekst ustawy.")
            .NewPage()
            .Line(9, "Przypis.")
            .Build();

        var lines = PdfTextReader.Read(pdf);

        Assert.Equal([(1, 10.0), (2, 9.0)], lines.Select(l => (l.Page, Math.Round(l.FontSize, 1))));
    }
}
