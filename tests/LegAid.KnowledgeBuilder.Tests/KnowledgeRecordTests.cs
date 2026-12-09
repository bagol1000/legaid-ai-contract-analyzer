using System.Text.RegularExpressions;
using LegAid.KnowledgeBuilder;
using LegAid.KnowledgeBuilder.Parsing;
using LegAid.KnowledgeBuilder.Sejm;

public class KnowledgeRecordTests
{
    private static readonly ActInfo Kp = new("KP", "Kodeks pracy", "DU/1974/141", "DU/2026/1245", "DU/2023/1465", "zatrudnienie");

    [Fact]
    public void LabelsArticleWithActShortNameAndSource()
    {
        var record = Assert.Single(KnowledgeRecord.From(Kp,
            [new Article("art.", "18³ᵇ", ["Przepisy ogólne", "Równe traktowanie w zatrudnieniu"], "Art. 18³ᵇ. § 1. Tekst.", 9, false)]));

        Assert.Equal(("KP art. 18³ᵇ", "Kodeks pracy", "Art. 18³ᵇ. § 1. Tekst.", "Dz.U. 2026 poz. 1245"), (record.Label, record.Act, record.Text, record.Source));
        Assert.Equal(["Przepisy ogólne", "Równe traktowanie w zatrudnieniu"], record.Path);
        Assert.Equal("zatrudnienie", record.Category);
    }

    [Fact]
    public void LabelsRegulationParagraph()
    {
        var act = new ActInfo("Rozporządzenie o minimalnym wynagrodzeniu 2026", "Rozporządzenie RM w sprawie minimalnego wynagrodzenia w 2026 r.", "DU/2025/1242", "DU/2025/1242", null);

        var record = Assert.Single(KnowledgeRecord.From(act, [new Article("§", "1", [], "§ 1. Ustala się 4806 zł.", 1, false)]));

        Assert.Equal("Rozporządzenie o minimalnym wynagrodzeniu 2026 § 1", record.Label);
    }

    [Fact]
    public void ListsChangesMissingFromConsolidatedText()
    {
        var records = KnowledgeRecord.From(Kp,
            [new Article("art.", "5", [], "Art. 5. Tekst.", 6, false)],
            [new("DU/2026/1296", new DateOnly(2026, 10, 1)), new("DU/2027/12", null)]);

        Assert.Equal(["Dz.U. 2026 poz. 1296, w życie od 2026-10-01", "Dz.U. 2027 poz. 12"], Assert.Single(records).ChangesNotInText);
    }

    [Fact]
    public void ShortArticleIsOneRecord()
    {
        var record = Assert.Single(KnowledgeRecord.From(Kp, [new Article("art.", "5", [], "Art. 5. § 1. Tekst.\n§ 2. Tekst.", 6, false)], maxChars: 100));

        Assert.Equal((1, 1, "Art. 5. § 1. Tekst.\n§ 2. Tekst."), (record.Part, record.Parts, record.Text));
    }

    [Fact]
    public void LongArticleIsSplitAtUnitsWithRepeatedHeader()
    {
        var text = "Art. 180. § 1. Pierwszy paragraf jest długi.\n§ 2. Drugi paragraf jest długi.\n§ 3. Trzeci paragraf jest długi.";

        var records = KnowledgeRecord.From(Kp, [new Article("art.", "180", ["Urlopy"], text, 6, false)], maxChars: 80);

        Assert.Equal(
            [
                "Art. 180. [część 1 z 2] § 1. Pierwszy paragraf jest długi.\n§ 2. Drugi paragraf jest długi.",
                "Art. 180. [część 2 z 2]\n§ 3. Trzeci paragraf jest długi.",
            ],
            records.Select(r => r.Text));
        Assert.All(records, r => Assert.Equal(("KP art. 180", 2), (r.Label, r.Parts)));
        Assert.Equal([1, 2], records.Select(r => r.Part));
    }

    [Fact]
    public void UnitLongerThanLimitIsCutAtSentence()
    {
        var text = "Art. 50. 1. Zdanie pierwsze ustępu; zdanie drugie ustępu; zdanie trzecie ustępu.";

        var records = KnowledgeRecord.From(Kp, [new Article("art.", "50", [], text, 6, false)], maxChars: 45);

        // Tniemy za średnikiem, więc nic nie ginie, a każda część mieści się w limicie (plus nagłówek z numerem części).
        Assert.Equal(
            [
                "Art. 50. [część 1 z 2] 1. Zdanie pierwsze ustępu;",
                "Art. 50. [część 2 z 2]\nzdanie drugie ustępu; zdanie trzecie ustępu.",
            ],
            records.Select(r => r.Text));
        Assert.Equal(Squash(text["Art. 50.".Length..]), Squash(string.Concat(records.Select(r => Regex.Replace(r.Text, @"^Art\. 50\. \[część \d z \d\]", "")))));
    }

    private static string Squash(string text) => Regex.Replace(text, @"\s", "");

    [Fact]
    public void SkipsRepealedArticles()
    {
        var records = KnowledgeRecord.From(Kp,
            [new Article("art.", "4", [], "Art. 4. (uchylony)", 6, true), new Article("art.", "5", [], "Art. 5. Tekst.", 6, false)]);

        Assert.Equal(["KP art. 5"], records.Select(r => r.Label));
    }
}
