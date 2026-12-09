using LegAid.KnowledgeBuilder.Sejm;

public class ActMetadataTests
{
    // Skrócone metadane ustawy o prawach konsumenta (DU/2014/827) z API Sejmu.
    private const string Json = """
        {
          "title": "Ustawa z dnia 30 maja 2014 r. o prawach konsumenta",
          "references": {
            "Akty zmieniające": [
              { "id": "DU/2026/1353", "date": "2027-09-27" },
              { "id": "DU/2026/1100", "date": "2026-08-01" },
              { "id": "DU/2025/1172", "date": "2025-11-27" }
            ],
            "Inf. o tekście jednolitym": [ { "id": "DU/2026/1244" } ]
          }
        }
        """;

    [Fact]
    public void ListsAmendmentsPublishedAfterConsolidatedText()
    {
        Assert.Equal([new Amendment("DU/2026/1353", new DateOnly(2027, 9, 27))], ActMetadata.AmendmentsAfter(Json, "DU/2026/1244"));
    }

    [Fact]
    public void ReadsReferencesEndpointFormat()
    {
        // /eli/acts/{eli}/references: odwołania bez opakowania, akt zmieniający w polu „act”.
        const string references = """
            {
              "Akty zmieniające": [
                { "act": { "ELI": "DU/2026/1353", "title": "Ustawa o zmianie" }, "date": "2027-09-27" },
                { "act": { "ELI": "DU/2025/1172", "title": "Ustawa o zmianie" }, "date": "2025-11-27" }
              ]
            }
            """;

        Assert.Equal([new Amendment("DU/2026/1353", new DateOnly(2027, 9, 27))], ActMetadata.AmendmentsAfter(references, "DU/2026/1244"));
    }

    [Fact]
    public void NoAmendmentsWhenTextIsNewest()
    {
        Assert.Empty(ActMetadata.AmendmentsAfter(Json, "DU/2027/5"));
    }
}
