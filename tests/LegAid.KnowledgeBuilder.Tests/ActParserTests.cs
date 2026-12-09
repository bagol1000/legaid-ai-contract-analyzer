using LegAid.KnowledgeBuilder.Parsing;
using LegAid.KnowledgeBuilder.Pdf;

public class ActParserTests
{
    // Linie tekstu 10 pt na stronie 1; przypisy na dole strony mają 9 pt.
    private static List<TextLine> Lines(params string[] texts) => [.. texts.Select(t => new TextLine(1, 10, t))];

    private static TextLine Footnote(string text) => new(1, 9, text);

    private static IReadOnlyList<Article> Parse(IEnumerable<TextLine> lines) => ActParser.Parse([.. lines]).Articles;

    private static readonly string[] Start = ["USTAWA", "z dnia 26 czerwca 1974 r.", "Kodeks pracy"];

    [Fact]
    public void SplitsIntoArticlesWithStructurePath()
    {
        var articles = Parse(Lines([.. Start,
            "DZIAŁ PIERWSZY",
            "Przepisy ogólne",
            "Rozdział I",
            "Przepisy wstępne",
            "Art. 1. Kodeks pracy określa prawa i obowiązki pracowników i pracodawców.",
            "Art. 3¹. § 1. Za pracodawcę czynności dokonuje",
            "osoba wyznaczona."]));

        Assert.Equal([("art.", "1"), ("art.", "3¹")], articles.Select(a => (a.Unit, a.Number)));
        Assert.All(articles, a => Assert.Equal(["Przepisy ogólne", "Przepisy wstępne"], a.Path));
        Assert.Equal("Art. 3¹. § 1. Za pracodawcę czynności dokonuje osoba wyznaczona.", articles[1].Text);
    }

    [Fact]
    public void ArticleNumberCanEndWithPolishLetter()
    {
        // PIT: art. 22k, 22l, 22ł, 22m.
        var articles = Parse(Lines([.. Start, "Art. 22l. Tekst.", "Art. 22ł. 1. Od środków trwałych.", "Art. 22m. Tekst."]));

        Assert.Equal(["22l", "22ł", "22m"], articles.Select(a => a.Number));
    }

    [Fact]
    public void BodySizeComesFromUnitHeadingsWhenAnnexIsLonger()
    {
        // Jak w rozporządzeniu o świadectwie pracy: wzór w załączniku (12 pt) ma więcej linii niż samo rozporządzenie (10 pt).
        var annex = Enumerable.Range(1, 10).Select(i => new TextLine(2, 12, $"Pole wzoru {i}"));
        var articles = Parse([
            .. Lines("ROZPORZĄDZENIE", "§ 1. Rozporządzenie określa treść świadectwa.", "§ 2. Świadectwo wydaje się niezwłocznie."),
            new TextLine(2, 12, "Załącznik do rozporządzenia"),
            .. annex]);

        Assert.Equal(["1", "2"], articles.Select(a => a.Number));
    }

    [Fact]
    public void SkipsAnnouncementBeforeActText()
    {
        // Wstęp obwieszczenia cytuje artykuły innych ustaw.
        var articles = Parse(Lines([
            "OBWIESZCZENIE",
            "„Art. 2. Ustawa wchodzi w życie po upływie 6 miesięcy.”;",
            "Art. 6. Uprawnienia pracownicze przysługują od dnia nabycia.",
            .. Start,
            "Art. 1. Tekst."]));

        Assert.Equal("1", Assert.Single(articles).Number);
    }

    [Fact]
    public void DropsPageHeadersAndFootnotes()
    {
        List<TextLine> lines =
        [
            .. Lines([.. Start, "Art. 2. Pracownikiem jest osoba zatrudniona na podstawie umowy o pracę, powołania, wyboru, mianowania lub spół-"]),
            Footnote("⟦1⟧ Zmiany tekstu jednolitego wymienionej ustawy zostały ogłoszone w Dz. U. z 2025 r. poz. 321."),
            new(2, 10, "Dziennik Ustaw – 6 – Poz. 1245"),
            new(2, 10, "dzielczej umowy o pracę."),
        ];

        var article = Assert.Single(Parse(lines));

        Assert.Equal("Art. 2. Pracownikiem jest osoba zatrudniona na podstawie umowy o pracę, powołania, wyboru, mianowania lub spółdzielczej umowy o pracę.", article.Text);
        Assert.Equal(1, article.Page);
    }

    [Fact]
    public void MarksRepealedArticles()
    {
        var articles = Parse(Lines([.. Start, "Art. 4. (uchylony)", "Art. 5. Tekst."]));

        Assert.Equal([("4", true), ("5", false)], articles.Select(a => (a.Number, a.Repealed)));
    }

    [Fact]
    public void SkipsRangesRepealedTogether()
    {
        var articles = Parse(Lines([.. Start, "Art. 265. Tekst.", "Art. 266–280.", "(uchylone)", "Art. 281. Tekst."]));

        Assert.Equal(["265", "281"], articles.Select(a => a.Number));
        Assert.Equal("Art. 265. Tekst.", articles[0].Text);
    }

    [Fact]
    public void StartsParagraphsAndPointsOnNewLines()
    {
        var article = Assert.Single(Parse(Lines([.. Start,
            "Art. 30. § 1. Umowa o pracę rozwiązuje się:",
            "1) na mocy porozumienia stron;",
            "2) przez oświadczenie jednej ze stron",
            "z zachowaniem okresu wypowiedzenia;",
            "§ 2¹. Tekst."])));

        Assert.Equal("""
            Art. 30. § 1. Umowa o pracę rozwiązuje się:
            1) na mocy porozumienia stron;
            2) przez oświadczenie jednej ze stron z zachowaniem okresu wypowiedzenia;
            § 2¹. Tekst.
            """.ReplaceLineEndings("\n"), article.Text);
    }

    [Fact]
    public void StartsNumberedSubsectionsOnNewLines()
    {
        // Ustawy spoza kodeksów dzielą artykuły na ustępy „1.”, „2.”.
        var article = Assert.Single(Parse(Lines([.. Start,
            "Art. 6. 1. Zawarcie umowy najmu może być uzależnione od wpłacenia kaucji w wysokości do",
            "12. czynszu.",
            "2. Kaucja podlega zwrotowi."])));

        Assert.Equal("Art. 6. 1. Zawarcie umowy najmu może być uzależnione od wpłacenia kaucji w wysokości do 12. czynszu.\n2. Kaucja podlega zwrotowi.", article.Text);
    }

    [Fact]
    public void JoinsHyphenatedWordsButKeepsCompoundHyphen()
    {
        var articles = Parse(Lines([.. Start,
            "Art. 1. Pracodawca zapewnia urządzenia higieniczno-sanitarne.",
            "Art. 2. W przypadku okreś-",
            "lonym w art. 1 urządzenia higieniczno-",
            "sanitarne muszą być sprawne."]));

        Assert.Equal("Art. 2. W przypadku określonym w art. 1 urządzenia higieniczno-sanitarne muszą być sprawne.", articles[1].Text);
    }

    [Fact]
    public void LowerLevelsResetWithNewHeading()
    {
        var articles = Parse(Lines([.. Start,
            "DZIAŁ PIERWSZY", "Przepisy ogólne", "Rozdział III", "(uchylony)",
            "DZIAŁ DRUGI", "Stosunek pracy",
            "Art. 22. Tekst.",
            "Rozdział IIa", "Równe traktowanie", "w zatrudnieniu",
            "Art. 18³ᵃ. Tekst."]));

        Assert.Equal(["Stosunek pracy"], articles[0].Path);
        Assert.Equal(["Stosunek pracy", "Równe traktowanie w zatrudnieniu"], articles[1].Path);
    }

    [Fact]
    public void SectionsAreSeparateFromChapterAndArticleText()
    {
        var articles = Parse(Lines([.. Start,
            "Rozdział II", "Umowa o pracę",
            "Oddział 1", "Zawarcie umowy o pracę",
            "Art. 25. Tekst.",
            "Art. 31. (uchylony)",
            "Oddział 3", "Rozwiązanie umowy o pracę za wypowiedzeniem",
            "Art. 32. Tekst.",
            "Rozdział III", "Inny rozdział",
            "Art. 40. Tekst."]));

        Assert.Equal(
            [["Umowa o pracę", "Zawarcie umowy o pracę"],
             ["Umowa o pracę", "Zawarcie umowy o pracę"],
             ["Umowa o pracę", "Rozwiązanie umowy o pracę za wypowiedzeniem"],
             ["Inny rozdział"]],
            articles.Select(a => a.Path));
        Assert.True(articles[1].Repealed);
    }

    [Fact]
    public void BooksAndTitlesAreLevelsAboveDivisions()
    {
        // Układ Kodeksu cywilnego.
        var articles = Parse(Lines(["USTAWA", "z dnia 23 kwietnia 1964 r.", "Kodeks cywilny",
            "KSIĘGA TRZECIA", "ZOBOWIĄZANIA",
            "TYTUŁ XVIII", "NAJEM I DZIERŻAWA",
            "DZIAŁ I", "Najem",
            "Art. 659. § 1. Przez umowę najmu wynajmujący zobowiązuje się.",
            "TYTUŁ XIX", "UŻYCZENIE",
            "Art. 710. Przez umowę użyczenia użyczający zobowiązuje się."]));

        Assert.Equal(["ZOBOWIĄZANIA", "NAJEM I DZIERŻAWA", "Najem"], articles[0].Path);
        Assert.Equal(["ZOBOWIĄZANIA", "UŻYCZENIE"], articles[1].Path);
    }

    [Fact]
    public void ArticleNumbersCanHaveLetterSuffix()
    {
        // Ustawy spoza kodeksów dodają artykuły z literą: „Art. 21a.”, „Art. 26ab.”, punkty „1a)”, ustępy „2a.”.
        var articles = Parse(Lines([.. Start,
            "Art. 21. Tekst.",
            "Art. 21a. 1. Wolne od podatku są:",
            "1a) świadczenia,",
            "2a. Przepis stosuje się odpowiednio.",
            "Art. 26ab. Tekst.",
            "Art. 27a–27c. (uchylone)",
            "Art. 28. Tekst."]));

        Assert.Equal(["21", "21a", "26ab", "28"], articles.Select(a => a.Number));
        Assert.Equal("Art. 21a. 1. Wolne od podatku są:\n1a) świadczenia,\n2a. Przepis stosuje się odpowiednio.", articles[1].Text);
    }

    [Fact]
    public void TitleThatLooksLikeHeadingIsTitle()
    {
        // KC: „KSIĘGA PIERWSZA” ma tytuł „CZĘŚĆ OGÓLNA”, który pasuje do wzorca nagłówka części.
        var article = Assert.Single(Parse(Lines(["USTAWA", "Kodeks cywilny",
            "KSIĘGA PIERWSZA", "CZĘŚĆ OGÓLNA",
            "TYTUŁ I", "Przepisy wstępne",
            "Art. 1. Kodeks niniejszy reguluje stosunki cywilnoprawne."])));

        Assert.Equal(["CZĘŚĆ OGÓLNA", "Przepisy wstępne"], article.Path);
    }

    [Fact]
    public void AddsMissingSpaceAfterParagraphSign()
    {
        // Po indeksie górnym skład Dz.U. gubi spację: „art. 101¹ §1”.
        var article = Assert.Single(Parse(Lines([.. Start, "Art. 101². § 1. Przepis art. 101¹ §1 stosuje się odpowiednio."])));

        Assert.Equal("Art. 101². § 1. Przepis art. 101¹ § 1 stosuje się odpowiednio.", article.Text);
    }

    [Fact]
    public void ArticleReferenceAtLineStartIsNotHeading()
    {
        // Nagłówek to „Art. N.”; odwołanie w zdaniu nie ma kropki po numerze albo jest pisane małą literą.
        var article = Assert.Single(Parse(Lines([.. Start,
            "Art. 1. Przepis stosuje się zgodnie z",
            "art. 5. Zdanie dalej.",
            "Art. 5 stosuje się odpowiednio."])));

        Assert.Equal("Art. 1. Przepis stosuje się zgodnie z art. 5. Zdanie dalej. Art. 5 stosuje się odpowiednio.", article.Text);
    }

    [Fact]
    public void RegulationIsSplitIntoParagraphs()
    {
        var articles = Parse(Lines([
            "ROZPORZĄDZENIE RADY MINISTRÓW",
            "z dnia 11 września 2025 r.",
            "w sprawie wysokości minimalnego wynagrodzenia za pracę oraz wysokości minimalnej stawki godzinowej w 2026 r.",
            "Na podstawie art. 2 ust. 5 ustawy zarządza się, co następuje:",
            "§ 1. Ustala się minimalne wynagrodzenie za pracę w wysokości 4806 zł.",
            "§ 2. Ustala się minimalną stawkę godzinową w wysokości 31,40 zł.",
            "§ 3. Rozporządzenie wchodzi w życie z dniem 1 stycznia 2026 r.",
            "Prezes Rady Ministrów: D. Tusk"]));

        Assert.Equal([("§", "1"), ("§", "2"), ("§", "3")], articles.Select(a => (a.Unit, a.Number)));
        Assert.Equal("§ 3. Rozporządzenie wchodzi w życie z dniem 1 stycznia 2026 r.", articles[2].Text);
    }

    [Fact]
    public void StopsAtAnnex()
    {
        var article = Assert.Single(Parse(Lines([.. Start, "Art. 5. Tekst.", "Załącznik do ustawy z dnia 26 czerwca 1974 r.", "Art. 1. Wzór."])));

        Assert.Equal("Art. 5. Tekst.", article.Text);
    }

    [Fact]
    public void FootnotesBecomeDatedNotesOnBothVersions()
    {
        var articles = Parse([
            .. Lines([.. Start,
                "Art. 94³⟦28⟧. § 1. Pracodawca jest obowiązany przeciwdziałać mobbingowi.",
                "Art. 94³⟦29⟧. § 1. Pracodawca jest obowiązany systematycznie przeciwdziałać mobbingowi."]),
            Footnote("⟦28⟧ W tym brzmieniu obowiązuje do wejścia w życie zmiany, o której mowa w odnośniku 29."),
            Footnote("⟦29⟧ W brzmieniu ustalonym przez art. 1 pkt 5 ustawy z dnia 19 czerwca 2026 r. (Dz. U. poz. 1046), która wejdzie"),
            Footnote("w życie z dniem 5 listopada 2026 r."),
        ]);

        Assert.Equal(
            ["Art. 94³. [Brzmienie obowiązujące do 4 listopada 2026 r.] § 1. Pracodawca jest obowiązany przeciwdziałać mobbingowi.",
             "Art. 94³. [Brzmienie obowiązujące od 5 listopada 2026 r.] § 1. Pracodawca jest obowiązany systematycznie przeciwdziałać mobbingowi."],
            articles.Select(a => a.Text));
    }

    [Fact]
    public void FootnoteReferenceAfterHeadingDotStillStartsArticle()
    {
        // Odnośnik bywa w PDF-ie za kropką: „Art. 18³ᶜᵃ.⟦10⟧ § 1.”.
        var articles = Parse([
            .. Lines([.. Start, "Art. 18³ᶜ. Tekst.", "Art. 18³ᶜᵃ.⟦10⟧ § 1. Osoba ubiegająca się o zatrudnienie."]),
            Footnote("⟦10⟧ Dodany przez art. 1 pkt 1 ustawy (Dz. U. poz. 807), która weszła w życie z dniem 24 grudnia 2025 r."),
        ]);

        Assert.Equal(["18³ᶜ", "18³ᶜᵃ"], articles.Select(a => a.Number));
        Assert.Equal("Art. 18³ᶜᵃ. [Dodany z dniem 24 grudnia 2025 r.] § 1. Osoba ubiegająca się o zatrudnienie.", articles[1].Text);
    }

    [Fact]
    public void FootnoteBeforeParagraphNumberIsPlacedAfterIt()
    {
        var article = Assert.Single(Parse([
            .. Lines([.. Start,
                "Art. 18³ᵃ. § 1. Tekst.",
                "⟦5⟧§ 3. Stare brzmienie.",
                "⟦6⟧§ 3. Nowe brzmienie.",
                "§ 4¹⟦7⟧. Dodany paragraf."]),
            Footnote("⟦5⟧ W tym brzmieniu obowiązuje do wejścia w życie zmiany, o której mowa w odnośniku 6."),
            Footnote("⟦6⟧ W brzmieniu ustalonym przez art. 1 ustawy (Dz. U. poz. 1046), która wejdzie w życie z dniem 5 listopada 2026 r."),
            Footnote("⟦7⟧ Dodany przez art. 1 pkt 1 lit. b ustawy, o której mowa w odnośniku 6."),
        ]));

        Assert.Equal("""
            Art. 18³ᵃ. § 1. Tekst.
            § 3. [Brzmienie obowiązujące do 4 listopada 2026 r.] Stare brzmienie.
            § 3. [Brzmienie obowiązujące od 5 listopada 2026 r.] Nowe brzmienie.
            § 4¹. [Dodany z dniem 5 listopada 2026 r.] Dodany paragraf.
            """.ReplaceLineEndings("\n"), article.Text);
    }

    [Fact]
    public void DroppedFootnoteReferenceDisappearsAndOtherIsQuoted()
    {
        var article = Assert.Single(Parse([
            .. Lines([.. Start, "Art. 5. Stosuje się ustawę (Dz. U. z 2024 r. poz. 1530, z późn. zm.⟦3⟧).⟦4⟧"]),
            Footnote("⟦3⟧ Zmiany tekstu jednolitego wymienionej ustawy zostały ogłoszone w Dz. U. z 2025 r. poz. 321."),
            Footnote("⟦4⟧ Z dniem 11 kwietnia 2010 r. na podstawie wyroku Trybunału Konstytucyjnego."),
        ]));

        Assert.Equal("Art. 5. Stosuje się ustawę (Dz. U. z 2024 r. poz. 1530, z późn. zm.). [Przypis: Z dniem 11 kwietnia 2010 r. na podstawie wyroku Trybunału Konstytucyjnego.]", article.Text);
    }

    [Fact]
    public void NonBreakingSpacesBecomeSpacesSoFootnoteRulesMatch()
    {
        var article = Assert.Single(Parse([
            .. Lines([.. Start, "Art. 5. Tekst.⟦1⟧"]),
            Footnote("⟦1⟧ Niniejsze rozporządzenie było poprzedzone rozporządzeniem z 1996 r."),
        ]));

        Assert.Equal("Art. 5. Tekst.", article.Text);
    }

    [Fact]
    public void RepealedArticleWithFootnoteIsStillRepealed()
    {
        var articles = Parse([
            .. Lines([.. Start, "Art. 4⟦7⟧. (uchylony)"]),
            Footnote("⟦7⟧ Uchylony przez art. 1 ustawy (Dz. U. poz. 1), która weszła w życie z dniem 1 stycznia 2026 r."),
        ]);

        Assert.True(Assert.Single(articles).Repealed);
    }

    [Fact]
    public void ReportsHowFootnotesWereUsed()
    {
        var act = ActParser.Parse([
            .. Lines([.. Start, "Art. 5⟦1⟧. Tekst.⟦2⟧"]),
            Footnote("⟦1⟧ Dodany przez art. 1 ustawy (Dz. U. poz. 1), która weszła w życie z dniem 1 stycznia 2026 r."),
            Footnote("⟦2⟧ Z dniem 11 kwietnia 2010 r. na podstawie wyroku Trybunału Konstytucyjnego."),
        ]);

        Assert.Equal(["2"], act.VerbatimFootnotes);
    }
}
