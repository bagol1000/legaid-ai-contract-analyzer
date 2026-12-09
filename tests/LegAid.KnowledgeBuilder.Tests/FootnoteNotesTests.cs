using LegAid.KnowledgeBuilder.Parsing;

public class FootnoteNotesTests
{
    // Przypisy z KP 2026 (Dz.U. 2026 poz. 1245), skrócone.
    private static readonly Dictionary<string, string> Kp = new()
    {
        ["2"] = "Zdanie drugie w brzmieniu ustalonym przez art. 40 pkt 1 lit. a ustawy z dnia 5 listopada 2025 r. o układach zbiorowych pracy (Dz. U. poz. 1661), która weszła w życie z dniem 13 grudnia 2025 r.",
        ["3"] = "Zdanie drugie dodane przez art. 40 pkt 1 lit. b ustawy, o której mowa w odnośniku 2.",
        ["4"] = "Przez art. 40 pkt 1 lit. c ustawy, o której mowa w odnośniku 2.",
        ["6"] = "W brzmieniu ustalonym przez art. 1 pkt 1 lit. a ustawy z dnia 19 czerwca 2026 r. o zmianie ustawy – Kodeks pracy (Dz. U. poz. 1046), która wejdzie w życie z dniem 5 listopada 2026 r.",
        ["7"] = "Dodany przez art. 1 pkt 1 lit. b ustawy, o której mowa w odnośniku 6.",
        ["8"] = "W tym brzmieniu obowiązuje do wejścia w życie zmiany, o której mowa w odnośniku 9.",
        ["9"] = "W brzmieniu ustalonym przez art. 1 pkt 1 lit. c ustawy, o której mowa w odnośniku 6.",
        ["10"] = "Dodany przez art. 1 pkt 1 ustawy z dnia 4 czerwca 2025 r. o zmianie ustawy – Kodeks pracy (Dz. U. poz. 807), która weszła w życie z dniem 24 grudnia 2025 r.",
        ["20"] = "Ze zmianą wprowadzoną przez art. 1 pkt 2 lit. a ustawy, o której mowa w odnośniku 10.",
        ["21"] = "Ze zmianami wprowadzonymi przez art. 1 pkt 2 lit. b ustawy, o której mowa w odnośniku 10.",
        ["31"] = "Z dniem 11 kwietnia 2010 r. na podstawie wyroku Trybunału Konstytucyjnego z dnia 31 marca 2009 r. sygn. akt K 28/08 (Dz. U. poz. 485).",
        ["36"] = "Zdanie drugie uchylone przez art. 1 pkt 1 ustawy z dnia 18 października 2006 r. o zmianie ustawy – Kodeks pracy (Dz. U. poz. 1587), która weszła w życie z dniem 30 listopada 2006 r.",
        ["40"] = "Zdanie pierwsze ze zmianami wprowadzonymi przez art. 1 pkt 5 ustawy, o której mowa w odnośniku 10.",
        ["51"] = "Dział jedenasty uchylony przez art. 40 pkt 8 ustawy, o której mowa w odnośniku 2.",
        ["54"] = "Zmiany tekstu jednolitego wymienionej ustawy zostały ogłoszone w Dz. U. z 2025 r. poz. 321 i 368.",
        ["55"] = "Część wspólna ze zmianą wprowadzoną przez art. 3 pkt 1 lit. a tiret drugie ustawy, o której mowa w odnośniku 10.",
        ["1"] = "Niniejsza ustawa dokonuje w zakresie swojej regulacji wdrożenia następujących dyrektyw Wspólnot Europejskich: 1) dyrektywy 83/477/EWG.",
        ["90"] = "W brzmieniu ustalonym przez art. 1 ustawy, o której mowa w odnośniku 91.",
        // Z ustawy o systemie ubezpieczeń społecznych i rozporządzeń (rozporządzenie: „o którym mowa”, „weszło”).
        ["60"] = "Ustawa z dnia 22 października 2026 r. o zmianie ustawy (Dz. U. poz. 1605), która wejdzie w życie z dniem 1 stycznia 2028 r.",
        ["61"] = "Wejdzie w życie z dniem 1 stycznia 2027 r. na podstawie art. 43 pkt 3 ustawy, o której mowa w odnośniku 42.",
        ["62"] = "Obowiązuje do wejścia w życie zmiany, o której mowa w odnośniku 60.",
        ["63"] = "Wprowadzenie do wyliczenia w tym brzmieniu obowiązuje do wejścia w życie zmiany, o której mowa w odnośniku 60.",
        ["70"] = "Rozporządzenie Ministra Rodziny i Polityki Społecznej z dnia 11 maja 2023 r. zmieniające rozporządzenie w sprawie świadectwa pracy (Dz. U. poz. 912), które weszło w życie z dniem 18 maja 2023 r.",
        ["71"] = "W brzmieniu ustalonym przez § 1 pkt 2 rozporządzenia, o którym mowa w odnośniku 70.",
        ["72"] = "Dodany przez § 1 pkt 1 lit. a rozporządzenia, o którym mowa w odnośniku 70.",
        ["73"] = "Przez § 1 pkt 4 rozporządzenia, o którym mowa w odnośniku 70.",
        // Szum.
        ["80"] = "Obecnie minister właściwy do spraw pracy, na podstawie art. 4 ust. 1 ustawy z dnia 4 września 1997 r. o działach administracji rządowej.",
        ["81"] = "Ustawa została ogłoszona w dniu 10 listopada 1998 r.",
        ["82"] = "Ustawa z dnia 6 lutego 1997 r. o powszechnym ubezpieczeniu zdrowotnym (Dz. U. poz. 153 i 468, z 1998 r. poz. 756).",
        ["83"] = "Zmiany wymienionej ustawy zostały ogłoszone w Dz. U. z 2025 r. poz. 1 i 2.",
        ["84"] = "Zmiana wymienionej dyrektywy została ogłoszona w Dz. Urz. UE L 1 z 1.01.2020, str. 1.",
        ["85"] = "Oznaczenie § 1 nadane przez art. 4 ustawy, o której mowa w odnośniku 2; wszedł w życie z dniem 13 grudnia 2025 r.",
        ["86"] = "Rzeczpospolita Polska uzyskała członkostwo w Unii Europejskiej z dniem 1 maja 2004 r.",
        ["87"] = "Niniejsze rozporządzenie było poprzedzone rozporządzeniem Ministra Pracy i Polityki Socjalnej z dnia 15 maja 1996 r.",
        ["88"] = "Artykuł 3 zawiera zmiany do ustawy z dnia 20 kwietnia 2004 r. o pracowniczych programach emerytalnych.",
        // Do zachowania: utrata mocy, a nie zmiana brzmienia.
        ["89"] = "Ustawa utraciła moc z dniem 1 stycznia 2003 r. na podstawie art. 61 pkt 1 ustawy, o której mowa w odnośniku 2.",
    };

    private static readonly IReadOnlyDictionary<string, FootnoteNote> Notes = FootnoteNotes.Resolve(Kp);

    [Theory]
    [InlineData("8", "Brzmienie obowiązujące do 4 listopada 2026 r.")]
    [InlineData("9", "Brzmienie obowiązujące od 5 listopada 2026 r.")]
    [InlineData("6", "Brzmienie obowiązujące od 5 listopada 2026 r.")]
    [InlineData("2", "Zdanie drugie w brzmieniu obowiązującym od 13 grudnia 2025 r.")]
    [InlineData("7", "Dodany z dniem 5 listopada 2026 r.")]
    [InlineData("10", "Dodany z dniem 24 grudnia 2025 r.")]
    [InlineData("3", "Zdanie drugie dodane z dniem 13 grudnia 2025 r.")]
    [InlineData("20", "Zmieniony z dniem 24 grudnia 2025 r.")]
    [InlineData("21", "Zmieniony z dniem 24 grudnia 2025 r.")]
    [InlineData("40", "Zdanie pierwsze zmienione z dniem 24 grudnia 2025 r.")]
    [InlineData("55", "Część wspólna zmieniona z dniem 24 grudnia 2025 r.")]
    [InlineData("36", "Zdanie drugie uchylone z dniem 30 listopada 2006 r.")]
    [InlineData("51", "Dział jedenasty uchylony z dniem 13 grudnia 2025 r.")]
    [InlineData("4", "Zmiana z dniem 13 grudnia 2025 r.")]
    [InlineData("61", "Wchodzi w życie z dniem 1 stycznia 2027 r.")]
    [InlineData("62", "Brzmienie obowiązujące do 31 grudnia 2027 r.")]
    [InlineData("63", "Wprowadzenie do wyliczenia w tym brzmieniu obowiązuje do 31 grudnia 2027 r.")]
    [InlineData("71", "Brzmienie obowiązujące od 18 maja 2023 r.")]
    [InlineData("72", "Dodany z dniem 18 maja 2023 r.")]
    [InlineData("73", "Zmiana z dniem 18 maja 2023 r.")]
    public void TurnsAmendmentFootnotesIntoDatedNotes(string id, string expected)
    {
        Assert.Equal(new FootnoteNote(expected, FootnoteNoteKind.Dated), Notes[id]);
    }

    [Theory]
    [InlineData("54")]
    [InlineData("1")]
    [InlineData("80")]
    [InlineData("81")]
    [InlineData("82")]
    [InlineData("83")]
    [InlineData("84")]
    [InlineData("85")]
    [InlineData("86")]
    [InlineData("87")]
    [InlineData("88")]
    public void DropsFootnotesUnrelatedToValidity(string id)
    {
        Assert.Equal(FootnoteNoteKind.Dropped, Notes[id].Kind);
    }

    [Theory]
    [InlineData("31")]
    [InlineData("89")]
    public void KeepsOtherFootnotesVerbatim(string id)
    {
        Assert.Equal(new FootnoteNote(Kp[id], FootnoteNoteKind.Verbatim), Notes[id]);
    }

    [Fact]
    public void KeepsAmendmentFootnoteVerbatimWhenDateIsUnknown()
    {
        // Odnośnik 91 nie istnieje, więc daty nie da się ustalić; model dostaje wtedy przypis bez zmian.
        Assert.Equal(new FootnoteNote(Kp["90"], FootnoteNoteKind.Verbatim), Notes["90"]);
    }
}
