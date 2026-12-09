using LegAid.KnowledgeBuilder.Sejm;

public class StructChecklistTests
{
    // Skrócony /struct z API Sejmu: part_1 to treść obwieszczenia, part_2 tekst ustawy.
    private const string Json = """
        [
          { "id": "part_1", "type": "part", "symbol": "part_1", "children": [
              { "id": "pass_1", "symbol": "pass_1", "type": "pass" } ] },
          { "id": "part_2", "type": "part", "symbol": "part_2", "children": [
              { "id": "bran_PIERWSZY", "symbol": "bran_PIERWSZY", "type": "bran", "children": [
                  { "id": "bran_PIERWSZY-chpt_I", "symbol": "chpt_I", "type": "chpt", "children": [
                      { "id": "bran_PIERWSZY-chpt_I-arti_1", "symbol": "arti_1", "type": "arti" },
                      { "id": "bran_PIERWSZY-chpt_I-arti_3_1", "symbol": "arti_3_1", "type": "arti", "children": [
                          { "id": "bran_PIERWSZY-chpt_I-arti_3_1-para_1", "symbol": "para_1", "type": "para" } ] },
                      { "id": "bran_PIERWSZY-chpt_I-arti_18_3_c_a", "symbol": "arti_18_3_c_a", "type": "arti" },
                      { "id": "bran_PIERWSZY-chpt_I-arti_266-280", "symbol": "arti_266-280", "type": "arti" } ] } ] } ] }
        ]
        """;

    [Fact]
    public void ListsArticlesOfActWithSuperscripts()
    {
        Assert.Equal(["1", "3¹", "18³ᶜᵃ"], StructChecklist.Parse(Json));
    }

    [Fact]
    public void ListsTopLevelParagraphsOfRegulation()
    {
        // Rozporządzenie: paragrafy bezpośrednio w rozdziałach; „para” w artykułach to paragrafy artykułów, nie jednostki.
        const string regulation = """
            [
              { "id": "part_1", "type": "part", "symbol": "part_1", "children": [
                  { "id": "chpt_1", "symbol": "chpt_1", "type": "chpt", "children": [
                      { "id": "chpt_1-para_1", "symbol": "para_1", "type": "para" },
                      { "id": "chpt_1-para_2a", "symbol": "para_2a", "type": "para" } ] } ] }
            ]
            """;

        Assert.Equal(["1", "2a"], StructChecklist.Parse(regulation, "§"));
    }
}
