# Braki bazy przepisów

Czego nie ma w `knowledge/przepisy.jsonl` albo co jest tam niepełne. Lista aktów jest w `tools/LegAid.KnowledgeBuilder/acts.json`, a szczegóły każdego przebiegu narzędzia w `knowledge/raport.md`.

## Kolejność uzupełniania (ustalona 2026-12-29)

| Co | Skąd | Priorytet |
|---|---|---|
| Rozporządzenie o urlopie wypoczynkowym | ręczne ujednolicenie | wysoki |
| RODO, wybrane artykuły | EUR-Lex, ręcznie do `reczne/` | wysoki |
| Rejestr klauzul i decyzje UOKiK | wniosek o eksport, wysłać od razu | wysoki, czeka na UOKiK |
| Rozporządzenia o odpowiedzialności materialnej za mienie | przepisać ręcznie | średni |
| Odsetki ustawowe | obwieszczenia, trzeba odświeżać | średni |
| Akty z nowelizacjami po tekście jednolitym | nowy tekst jednolity albo obsługa tekstu ujednoliconego | średni |
| Ustawa o ochronie danych osobowych (2018) | API Sejmu | niski: głównie Prezes UODO, postępowania i kary |
| Orzecznictwo SN i TSUE | SAOS, EUR-Lex | później |

**RODO:** art. 4–7, 9, 13–22, 26, 28, 44, 46, 49 i 82, z uwzględnieniem sprostowań. Trzeba też dopisać „RODO” w `ActNames.cs` i w wyrażeniu na etykiety w `tests/LegAid.Eval/Checks.cs`. Dane pracowników reguluje też KP (art. 22¹–22³), który jest w bazie.

**Klauzule UOKiK** trzymamy osobno od przepisów, jako przykłady podobnych zapisów; podstawą oceny zostaje KC art. 385¹.

## Akty bez tekstu jednolitego (do ujednolicenia ręcznie)

Były nowelizowane, a nie mają tekstu jednolitego, więc tekst pierwotny jest nieaktualny. Nie ma ich w `acts.json`.

**Do zrobienia:** ujednolicić ręcznie (tekst pierwotny plus kolejne nowelizacje, wszystkie są w API Sejmu) i zapisać w `tools/LegAid.KnowledgeBuilder/reczne/` jako rekordy, jeden na paragraf albo artykuł (format w `ManualRecords.cs`). Najpierw rozporządzenie urlopowe, bo jest potrzebne przy umowach o pracę i jest krótkie; nie ma też tekstu ujednoliconego. Ustawy o cudzoziemcach i o rynku pracy można zamiast tego wziąć z tekstu ujednoliconego, gdy parser go obsłuży (niżej).

| Akt | ELI | Nowelizacje |
|---|---|---|
| Rozporządzenie o urlopie wypoczynkowym | DU/1997/14 | DU/2002/1810, DU/2003/2290, DU/2006/1591, DU/2009/1353 |
| Ustawa o powierzaniu pracy cudzoziemcom | DU/2025/621 | DU/2025/1794, DU/2026/203, DU/2026/473, DU/2026/734 |
| Prawo komunikacji elektronicznej | DU/2024/1221 | DU/2025/637, DU/2025/820, DU/2026/252, DU/2026/815, DU/2026/1296 |
| Rozporządzenie o zwrocie kosztów używania prywatnego samochodu | DU/2002/271 | DU/2004/2376, DU/2007/1462, DU/2011/308, DU/2023/5 |
| Ustawa o rynku pracy i służbach zatrudnienia | DU/2025/620 | DU/2025/1746, DU/2025/1794, DU/2026/451, DU/2026/507, DU/2026/734, DU/2026/1123 (od 2028-01-01) |

## Akty, których parser nie przetworzył

Są w `acts-na-pozniej.json`. Do sprawdzenia, czym ich układ różni się od pozostałych.

- Rozporządzenia o odpowiedzialności materialnej za mienie powierzone (DU/1996/662) i o wspólnej odpowiedzialności materialnej (DU/1996/663). To skany dwukolumnowego Dziennika Ustaw z 1996 r., parser miesza kolumny i fragmenty sąsiednich aktów. Najprościej przepisać je ręcznie, są krótkie.
- Ustawa o timeshare (DU/2011/1370)
- Obwieszczenia o odsetkach ustawowych, ustawowych za opóźnienie i w transakcjach handlowych (MP/2026/368, MP/2026/367, MP/2026/642). To krótkie teksty bez artykułów. Zmieniają się przy każdej zmianie stóp NBP, więc trzeba je odświeżać.

## Akty z nowelizacjami po tekście jednolitym

Takie nowelizacje nie są w tekście. Każdy przepis z takiego aktu ma je w polu `changesNotInText`, a raport oznacza je jako „UWAGA, tekst nieaktualny”, gdy już obowiązują. Trzeba poczekać na nowy tekst jednolity, dołożyć zmianę ręcznie albo obsłużyć tekst ujednolicony (`ZMIANY-BAZA.md`). W bazie (stan na 8.12.2026): PIT, prawo autorskie, PPK, ochrona konkurencji i konsumentów, ustawa deweloperska, ZFŚS, związki zawodowe. Pełna lista jest w raporcie.

## Źródła spoza API Sejmu

**Na razie w bazie nie ma rejestru klauzul niedozwolonych ani decyzji Prezesa UOKiK, a trzeba je dodać.** Najpierw wniosek do UOKiK o eksport (opis w tabeli), potem import do `knowledge/klauzule.jsonl`, z którego recenzent paragrafu dostanie podobne klauzule.

| Źródło | Po co | Skąd |
|---|---|---|
| Rejestr klauzul niedozwolonych UOKiK | 7786 klauzul z wyroków SOKiK (do 2016 r.), najcenniejsze przy ocenie umów konsumenckich | rejestr.uokik.gov.pl: tylko wyszukiwarka, bez eksportu, `robots.txt` zabrania pobierania automatem; nie ma go na dane.gov.pl. Eksport trzeba zamówić wnioskiem do UOKiK |
| Decyzje Prezesa UOKiK (od 2016) | kontynuacja rejestru klauzul | decyzje.uokik.gov.pl: wyszukiwarka, zapytania automatyczne odrzucane; razem z rejestrem we wniosku |
| Orzecznictwo SN i sądów powszechnych | kwalifikacja umów, zakaz konkurencji, klauzule | sn.pl, orzeczenia.ms.gov.pl, SAOS (API) |
| Orzecznictwo TSUE (dyrektywa 93/13) | kredyty CHF, skutki abuzywności | curia.europa.eu, EUR-Lex |
| Akty UE: RODO, Rzym I, Bruksela I bis, 261/2004, 883/2004 | dane osobowe, prawo właściwe i sąd w umowach transgranicznych | EUR-Lex (wersje skonsolidowane, API) |
| Układy zbiorowe pracy, regulaminy | mogą dawać pracownikowi więcej niż KP | rejestr ministra pracy, okręgowe inspektoraty pracy |
| Stanowiska PIP, ZUS, ministerstwa pracy | kwalifikacja umów cywilnoprawnych, czas pracy, składki | pip.gov.pl, zus.pl |
| Interpretacje podatkowe i objaśnienia MF | skutki podatkowe umów | eureka.mf.gov.pl, podatki.gov.pl |
| Rekomendacje KNF, raporty Rzecznika Finansowego | standardy umów kredytowych i ubezpieczeń | knf.gov.pl, rf.gov.pl |
| Decyzje i wytyczne UODO, EROD | klauzule o danych, monitoring pracowników | uodo.gov.pl, edpb.europa.eu |
| Stopy NBP, WIBOR, WIRON | odsetki ustawowe i maksymalne, umowy kredytowe | nbp.pl, gpwbenchmark.pl |
| Wzory umów i dokumentów | ocena kompletności umowy | pip.gov.pl, biznes.gov.pl |
| Rejestry KRS, CEIDG, biała lista VAT, księgi wieczyste | weryfikacja strony umowy | API ekrs.ms.gov.pl, dane.biznes.gov.pl, wl-api.mf.gov.pl |

## Ograniczenia parsera

- **Tekst ujednolicony nie jest obsługiwany.** API ma go dla wielu aktów (`/eli/acts/{akt}/text/U/{plik}Lj.pdf`, typ „U” w metadanych) i jest aktualny, bo Kancelaria Sejmu nanosi każdą nowelizację. Ma jednak inny układ niż Dziennik Ustaw: nagłówki „©Kancelaria Sejmu s. N/M”, rozstrzelony tytuł („U S TAWA”), ramki na marginesie („Opracowano na podstawie…”, „Nowe brzmienie … wejdzie w życie z dn. 1.01.2028 r.”), stare i nowe brzmienie w nawiasach `[ ]` i `< >`. Obsługa wymaga osobnego trybu parsera; rozwiązałaby akty z nowelizacjami po tekście jednolitym i część aktów bez tekstu jednolitego.

- Załączniki aktów (tabele, wzory) są pomijane. Potrzebne dopisujemy ręcznie w `tools/LegAid.KnowledgeBuilder/reczne/`. W obecnych aktach mają je: prawa konsumenta (wzór pouczenia i formularza odstąpienia), podróże służbowe (diety i limity za granicą), świadectwo pracy (wzór), dokumentacja pracownicza.
- Wyraz złożony przeniesiony do następnej linii (np. „higieniczno-sanitarne”) zostanie sklejony bez dywizu, jeśli w akcie nie występuje nigdzie indziej.
- Przy aktach bez wcześniejszego tekstu z HTML nie ma listy kontrolnej, więc ich wynik trzeba przejrzeć ręcznie.
- Części długiego artykułu (68 artykułów, głównie PIT; w KP art. 180, 183, 229) nie powtarzają jego wstępu, więc np. środek słowniczka jest niezrozumiały bez części 1. Na razie `Search` dokłada część 1 do trafionej; na później: powtarzać wstęp w każdej części (przebudowa bazy i wektorów).
