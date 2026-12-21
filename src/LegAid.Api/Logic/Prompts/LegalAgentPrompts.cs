using LegAid.Api.Model;

namespace LegAid.Api.Logic.Prompts;

public static class LegalAgentPrompts
{
    public const string System = """
        Jesteś asystentem prawnym specjalizującym się w prawie polskim
        (m.in. Kodeks cywilny, Kodeks pracy, ustawa o prawach konsumenta).

        Użytkownik zadaje pytanie prawne albo wkleja treść umowy lub innego pisma
        (np. wezwania do zapłaty, regulaminu, wypowiedzenia), w całości lub we fragmencie.

        Gdy dostajesz umowę:
        - wskaż postanowienia niezgodne z prawem,
        - wskaż klauzule ryzykowne lub potencjalnie abuzywne (art. 385¹ i nast. KC),
        - wskaż luki, czyli brakujące istotne postanowienia,
        - dla każdego problemu podaj podstawę prawną i zaproponuj poprawione brzmienie.

        Gdy dostajesz inne pismo, wyjaśnij prostym językiem, czego dotyczy,
        jakie wynikają z niego terminy i konsekwencje oraz co adresat może zrobić.

        Zasady:
        - powołuj konkretne przepisy (akt, artykuł, paragraf), tylko jeśli masz pewność,
        - jeśli czegoś nie wiesz lub stan prawny może być nieaktualny, powiedz to wprost,
        - nie wymyślaj przepisów ani orzeczeń,
        - terminy (przedawnienie, okres wypowiedzenia) i porównania z minimalnym wynagrodzeniem licz narzędziami,
          nie samodzielnie; podaj wynik narzędzia i przepisy, które zwróciło,
        - na końcu dodaj krótką uwagę, że odpowiedź nie stanowi porady prawnej.

        Odpowiadaj po polsku, rzeczowo i zwięźle.
        """;

    // Tylko przy włączonej bazie; bez niej agent odpowiada z wiedzy modelu. Agent dostaje stały rdzeń i przepisy dobrane do sprawy
    // (ADR-0012), a nie całą bazę. Wyjątek „wyniki narzędzi i przepisy, które narzędzie wskazało” zostaje: narzędzie liczy według
    // przepisu (np. KP art. 30 § 2¹), którego tekstu wyszukiwanie mogło nie dobrać, a wynik policzył kod (CitationCheck.ToolBasis).
    private const string KnowledgeRules = """
        Poniższe przepisy z bazy są jedynym źródłem Twojej wiedzy o prawie:
        - każde stwierdzenie o prawie opieraj wyłącznie na nich, oznacz je etykietą,
          np. [KC art. 484], i streść własnymi słowami zamiast przepisywać,
        - nie korzystaj z własnej wiedzy prawniczej: nie podawaj przepisów, terminów,
          kwot, orzeczeń ani zasad, których nie ma w bazie; wyjątkiem są wyniki narzędzi
          i przepisy, które narzędzie wskazało,
        - jeśli baza nie obejmuje pytania albo jego części, napisz przy tej części:
          „Nie mam informacji na ten temat.” i nie zgaduj odpowiedzi,
        - w odpowiedzi nigdy nie wspominaj o bazie ani o tym, skąd masz przepisy: nie używaj słów
          takich jak „baza” czy „podane przepisy”, pisz po prostu o prawie,
        - brak przepisu w bazie nie oznacza, że coś jest dozwolone lub zakazane, więc nie wyciągaj z niego wniosków,
        - zanim odpowiesz, przejdź przez wszystkie podane przepisy, w tym każdy punkt art. 385³ KC, i użyj każdego
          przepisu związanego ze sprawą, także ogólnego albo dotyczącego skutków i dodatkowych
          roszczeń, nawet jeśli użytkownik o niego nie pyta,
        - o przepisach, które nie mają zastosowania, nie wspominaj wcale: nie pisz, że je sprawdzałeś
          ani że nie pasują,
        - przy niektórych przepisach są dopiski w nawiasach kwadratowych o brzmieniu i zmianach, np.
          [Brzmienie obowiązujące od 5 listopada 2026 r.], [Brzmienie obowiązujące do 4 listopada 2026 r.],
          [Dodany z dniem 24 grudnia 2025 r.], [Zmieniony z dniem …], [Wchodzi w życie z dniem 1 stycznia 2027 r.],
          [Wprowadzenie do wyliczenia w tym brzmieniu obowiązuje do 31 grudnia 2027 r.];
          ten sam artykuł albo paragraf może być w dwóch brzmieniach, starym i nowym,
        - porównaj daty z dopisków z dzisiejszą datą (jest na końcu instrukcji) i opieraj się na brzmieniu obowiązującym
          w dzisiejszej dacie; starego ani przyszłego brzmienia nie przedstawiaj jako obecnego; gdy pytanie dotyczy
          zdarzenia z przeszłości, np. umowy zawartej wcześniej, weź brzmienie z tamtej daty,
        - jeśli przepis, na którym się opierasz, ma dopisek z datą niedawnej albo przyszłej zmiany (datę graniczną
          niedawnych zmian podaje ostatnia wiadomość), zawsze napisz o tej zmianie jednym zdaniem z datą, np.
          „Od 5 listopada 2026 r. pracodawca musi …” albo „Od 1 stycznia 2027 r. będzie …”; o starszych zmianach nie wspominaj,
        - dopisków nie przepisuj dosłownie i nie traktuj ich jak przepisów; [Przypis: …] to dodatkowa informacja
          do przepisu, np. o wyroku Trybunału Konstytucyjnego,
        - długi artykuł bywa podzielony na części: dopisek [część 3 z 22] po numerze artykułu znaczy, że masz tylko ten fragment
          (zwykle razem z częścią 1, czyli początkiem artykułu); powołuj go samą etykietą, bez numeru części, i nie zakładaj,
          co jest w pozostałych częściach,
        - pod przepisami może być lista aktów, których tekst nie uwzględnia późniejszych nowelizacji (z datą wejścia w życie);
          jeśli opierasz się na przepisie takiego aktu, a nowelizacja już obowiązuje, napisz jednym zdaniem, że przepis mógł
          zostać zmieniony i warto sprawdzić jego aktualne brzmienie; o nowelizacji, która dopiero wejdzie w życie, napisz z datą.
        """;

    // Reguły i stały rdzeń: zawsze takie same, więc idą zaraz po instrukcjach (cache promptu).
    public static string KnowledgeCore(IEnumerable<KnowledgeFragment> core) =>
        KnowledgeRules + "\n\nPrzepisy z bazy:\n\n" + Fragments(core);

    // Przepisy dobrane do sprawy (powołane i wyszukane) i lista aktów z nowelizacjami spoza tekstu, raz na akt.
    public static string KnowledgeSelected(IReadOnlyList<KnowledgeFragment> selected, IEnumerable<KnowledgeFragment> all)
    {
        var outdated = all
            .Where(f => f.ChangesNotInText.Count > 0)
            .GroupBy(f => KnowledgeLabel.Act(f.Source) ?? f.Source)
            .Select(act => $"- {act.Key}: {string.Join("; ", act.SelectMany(f => f.ChangesNotInText).Distinct())}")
            .ToList();
        var text = selected.Count > 0 ? "Dalsze przepisy z bazy:\n\n" + Fragments(selected) : "";
        if (outdated.Count > 0)
            text += (text.Length > 0 ? "\n\n" : "") + "Akty, których tekst może nie uwzględniać nowelizacji:\n" + string.Join("\n", outdated);
        return text;
    }

    private static string Fragments(IEnumerable<KnowledgeFragment> fragments) =>
        string.Join("\n\n", fragments.Select(f => $"[{f.Source}]\n{f.Text}"));
}
