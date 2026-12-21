using System.Runtime.CompilerServices;
using System.Text.Json;
using LegAid.Api.Logic.Knowledge;

public class CitationDetectorTests
{
    [Theory]
    // Kodeksy: skróty, pełne nazwy w różnych przypadkach, indeks górny zapisany na kilka sposobów.
    [InlineData("Zgodnie z art. 101¹ KP pracownik nie może prowadzić działalności konkurencyjnej.", "KP art. 101¹")]
    [InlineData("zakaz konkurencji (art. 101^1 k.p.)", "KP art. 101¹")]
    [InlineData("zakaz konkurencji w rozumieniu art. 101 1 KP", "KP art. 101¹")]
    [InlineData("na podstawie art. 101 2 k.p.", "KP art. 101²")]
    [InlineData("art. 750 Kodeksu cywilnego", "KC art. 750")]
    [InlineData("stosuje się art. 750 k.c.", "KC art. 750")]
    [InlineData("w trybie art. 52 Kodeksu pracy", "KP art. 52")]
    [InlineData("przewidziane w art. 30 kodeksie pracy", "KP art. 30")]
    // Paragraf, ustęp, punkt i litera po numerze artykułu nie zmieniają etykiety.
    [InlineData("art. 22 § 1 pkt 2 KP", "KP art. 22")]
    [InlineData("art. 30 § 4 Kodeksu pracy", "KP art. 30")]
    [InlineData("art. 8 ust. 1 pkt 3 lit. a ustawy o prawach konsumenta", "Ustawa o prawach konsumenta art. 8")]
    // Kilka artykułów jednego aktu.
    [InlineData("art. 25 i 25¹ KP", "KP art. 25; KP art. 25¹")]
    [InlineData("art. 8 ust. 1 i art. 9 KP", "KP art. 8; KP art. 9")]
    [InlineData("art. 385¹–385³ KC", "KC art. 385¹; KC art. 385²; KC art. 385³")]
    [InlineData("art. 22-24 KP", "KP art. 22; KP art. 23; KP art. 24")]
    // Ustawy: dopełniacz, data uchwalenia w środku, pełna nazwa dłuższa niż etykieta, litera po numerze, skróty.
    [InlineData("art. 27 ustawy o prawach konsumenta", "Ustawa o prawach konsumenta art. 27")]
    [InlineData("art. 27 ustawy z dnia 30 maja 2014 r. o prawach konsumenta", "Ustawa o prawach konsumenta art. 27")]
    [InlineData("art. 8a ustawy o minimalnym wynagrodzeniu za pracę", "Ustawa o minimalnym wynagrodzeniu za pracę art. 8a")]
    [InlineData("art. 1 ustawy o prawie autorskim i prawach pokrewnych", "Ustawa o prawie autorskim art. 1")]
    [InlineData("art. 7 ustawy o przeciwdziałaniu nadmiernym opóźnieniom w transakcjach handlowych",
        "Ustawa o przeciwdziałaniu opóźnieniom w transakcjach handlowych art. 7")]
    [InlineData("art. 10 ustawy o szczególnych zasadach rozwiązywania z pracownikami stosunków pracy z przyczyn niedotyczących pracowników",
        "Ustawa o zwolnieniach grupowych art. 10")]
    [InlineData("art. 3 ustawy deweloperskiej", "Ustawa o ochronie praw nabywcy lokalu art. 3")]
    [InlineData("art. 27 u.p.k.", "Ustawa o prawach konsumenta art. 27")]
    // Zapis jak etykieta w bazie (akt przed numerem), także z przecinkiem.
    [InlineData("KC art. 484 § 2", "KC art. 484")]
    [InlineData("Ustawa o ochronie praw lokatorów, art. 6 ust. 4", "Ustawa o ochronie praw lokatorów art. 6")]
    [InlineData("Rozporządzenie o minimalnym wynagrodzeniu 2027 § 1", "Rozporządzenie o minimalnym wynagrodzeniu 2027 § 1")]
    // Rozporządzenia: jednostką jest paragraf.
    [InlineData("§ 2 rozporządzenia w sprawie świadectwa pracy", "Rozporządzenie o świadectwie pracy § 2")]
    [InlineData("§ 3 rozporządzenia Ministra Rodziny, Pracy i Polityki Społecznej z dnia 10 grudnia 2018 r. w sprawie dokumentacji pracowniczej",
        "Rozporządzenie o dokumentacji pracowniczej § 3")]
    // Kilka aktów w jednym tekście, powtórzenia raz, w kolejności wystąpienia.
    [InlineData("art. 101¹ KP oraz art. 484 KC, a także ponownie art. 101¹ KP", "KP art. 101¹; KC art. 484")]
    [InlineData("KC art. 484 i art. 30 KP", "KC art. 484; KP art. 30")]
    // Nazwa aktu zamykająca poprzednie powołanie nie należy do następnego.
    [InlineData("art. 22 KP, art. 8 ustawy o minimalnym wynagrodzeniu za pracę", "KP art. 22; Ustawa o minimalnym wynagrodzeniu za pracę art. 8")]
    [InlineData("art. 6 KC, art. 27 ustawy o prawach konsumenta", "KC art. 6; Ustawa o prawach konsumenta art. 27")]
    [InlineData("art. 5 u.s.u.s. art. 6 KP", "Ustawa o systemie ubezpieczeń społecznych art. 5; KP art. 6")]
    [InlineData("art. 36 KP, § 3 rozporządzenia w sprawie świadectwa pracy", "KP art. 36; Rozporządzenie o świadectwie pracy § 3")]
    // Litera po indeksie górnym i indeks zgubiony przy kopiowaniu przed paragrafem albo spójnikiem.
    [InlineData("art. 18³a KP", "KP art. 18³ᵃ")]
    [InlineData("art. 22 1 § 1 pkt 3 KP", "KP art. 22¹")]
    [InlineData("art. 101 1 i 101 2 KP", "KP art. 101¹; KP art. 101²")]
    public void FindsCitedLabels(string text, string expected)
    {
        Assert.Equal(expected, string.Join("; ", CitationDetector.Find(text)));
    }

    [Theory]
    [InlineData("§ 5 umowy stanowi o karze umownej.")]
    [InlineData("Zgodnie z art. 5 umowa wchodzi w życie z dniem podpisania.")]
    [InlineData("art. 5 umowy")]
    [InlineData("Kodeks pracy przewiduje urlop.")]
    [InlineData("KP")]
    [InlineData("Wynagrodzenie wynosi 4806 zł.")]
    // Paragraf w artykule kodeksu nie jest powołaniem rozporządzenia ani osobnym przepisem.
    [InlineData("§ 1 i 2 umowy")]
    // Inne kodeksy niż KP i KC: „k.p.c.” to nie „k.p.”.
    [InlineData("art. 187 k.p.c.")]
    [InlineData("art. 128 k.p.k.")]
    [InlineData("tytuł egzekucyjny z art. 777 § 1 pkt 4 k.p.c.")]
    // „art. 3 umowy” to artykuł umowy, nawet gdy wcześniej pada nazwa kodeksu.
    [InlineData("Pracownik, zgodnie z kodeksem pracy, art. 3 umowy")]
    // Nazwa rozporządzenia nie ciągnie się przez koniec zdania.
    [InlineData("§ 3 rozporządzenia w sprawie BHP. Spory w sprawie świadectwa pracy rozstrzyga sąd.")]
    // Zgubiony indeks, którego nie da się odczytać: lepiej nic niż inny, istniejący artykuł.
    [InlineData("art. 8 1 ustawy o prawach konsumenta")]
    public void IgnoresTextWithoutCitation(string text)
    {
        Assert.Empty(CitationDetector.Find(text));
    }

    [Fact]
    public void ParagraphOfCodeArticleIsNotSeparateCitation()
    {
        Assert.Equal(["KP art. 22"], CitationDetector.Find("art. 22 § 1 i 2 KP"));
    }

    [Fact]
    public void EveryActFromKnowledgeBuilderHasNames()
    {
        var acts = JsonDocument.Parse(File.ReadAllText(RepoPath("tools/LegAid.KnowledgeBuilder/acts.json"))).RootElement.EnumerateArray()
            .Select(a => a.GetProperty("label").GetString()!);

        Assert.Empty(acts.Except(ActNames.All.Select(a => a.Label)));
    }

    // Model i użytkownicy powołują przepisy etykietami z bazy, więc każda etykieta musi wracać jako ona sama
    // (wszystkie akty i zapisy numerów: „18³ᵃ”, „22ł”, „§ 1”). Załączniki („zał. 1”) nie są powołaniami artykułów.
    [Fact]
    public void EveryLabelFromKnowledgeBaseIsFoundAsItself()
    {
        var labels = File.ReadLines(RepoPath("knowledge/przepisy.jsonl"))
            .Where(line => line.Length > 0)
            .Select(line => JsonDocument.Parse(line).RootElement.GetProperty("label").GetString()!)
            .Where(label => !label.Contains(" zał. "))
            .Distinct();

        // Lista zamiast Assert.DoesNotContain, żeby błąd pokazał wszystkie nierozpoznane etykiety naraz.
        var notFound = labels.Where(label => !CitationDetector.Find(label).SequenceEqual([label])).ToList();
        Assert.Empty(notFound);
    }

    // Względem pliku źródłowego testu, jak SamplePath w EndpointTests.
    private static string RepoPath(string relative, [CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", relative));
}
