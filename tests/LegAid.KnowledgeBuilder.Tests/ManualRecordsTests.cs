using LegAid.KnowledgeBuilder;

public class ManualRecordsTests
{
    [Fact]
    public void ReadsRecordsWithActAndSource()
    {
        const string file = """
            Akt: Ustawa o prawach konsumenta
            Źródło: Dz.U. 2026 poz. 1244
            Kategoria: konsumenckie

            ### Ustawa o prawach konsumenta zał. 2
            Wzór formularza odstąpienia od umowy
            Adresat: [nazwa przedsiębiorcy]

            ### Ustawa o prawach konsumenta zał. 1
            Pouczenie o prawie odstąpienia od umowy
            """;

        var records = ManualRecords.Parse(file, "konsument.txt");

        Assert.Equal(["Ustawa o prawach konsumenta zał. 2", "Ustawa o prawach konsumenta zał. 1"], records.Select(r => r.Label));
        Assert.Equal("Wzór formularza odstąpienia od umowy\nAdresat: [nazwa przedsiębiorcy]", records[0].Text);
        Assert.All(records, r => Assert.Equal(("Ustawa o prawach konsumenta", "Dz.U. 2026 poz. 1244", "konsumenckie"), (r.Act, r.Source, r.Category)));
    }

    [Fact]
    public void RequiresActAndSourceBeforeFirstRecord()
    {
        var error = Assert.Throws<FormatException>(() => ManualRecords.Parse("### Etykieta\nTreść", "zly.txt"));

        Assert.Contains("zly.txt", error.Message);
    }
}
