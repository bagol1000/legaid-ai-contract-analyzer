# Zmiany: duża baza przepisów i brzmienia przepisów

Stan na 2026-12-08. Plan całości jest w `PLAN-BAZA.md`, braki w `BAZA-BRAKI.md`.

## Co zostało zrobione

- **Narzędzie do budowy bazy** (`tools/`, ADR-0010): pobiera teksty jednolite z API Sejmu i tnie je na artykuły (w rozporządzeniach na paragrafy) ze ścieżką księga, tytuł, dział, rozdział, oddział. Wynik trafia do `knowledge/przepisy.jsonl`, raport do `knowledge/raport.md`.
- **28 aktów w `acts.json`:** prawo pracy, KC i ustawy przydatne przy innych umowach (konsumenckie, kredyt konsumencki, najem, lokale i deweloperzy, prawo autorskie, nieuczciwa konkurencja, PIT). Pozostałe 58 z listy przygotowanej przez osobnego agenta czeka w `acts-na-pozniej.json`. Pole `category` aktu (np. `zatrudnienie`, `konsumenckie`) trafia do każdego rekordu, żeby wyszukiwanie mogło zawęzić bazę do rodzaju umowy. Ostatni przebieg (9 grudnia 2026 r.) dał 3616 rekordów (5 MB), z nowelizacjami sprawdzonymi dla wszystkich aktów. Wynik sprawdzamy listą artykułów z `/struct`: we wszystkich aktach z listą kontrolną różnice wynikają tylko z nowelizacji (sprawdzone w PDF-ach), a akty bez listy mają ciągłą numerację.
- **Brzmienia i zmiany** (ADR-0009): przypisy tekstu jednolitego zamieniamy na dopiski z datą, np. `[Brzmienie obowiązujące od 5 listopada 2026 r.]`, `[Dodany z dniem 24 grudnia 2025 r.]`, `[Przypis: …]` przy wyrokach TK. Oba brzmienia zostają.
- **API:** każdy agent dostaje dzisiejszą datę (ostatnia wiadomość systemowa, za bazą, żeby nie psuć cache promptu). Ta sama wiadomość podaje datę graniczną niedawnych zmian (dziś minus 6 miesięcy, `RecentChangeMonths` w `AgentMessages.cs`). Prompt każe opierać się na brzmieniu obowiązującym dziś, zawsze mówić o zmianach niedawnych albo przyszłych, a przy zdarzeniu z przeszłości brać brzmienie z tamtej daty.
- **Długie artykuły** (powyżej 6000 znaków, ok. 1500 tokenów) są dzielone na granicach paragrafów, ustępów i punktów. Każda część ma tę samą etykietę i nagłówek `Art. 50. [część 2 z 9]`, w rekordzie pola `part` i `parts`.
- **Rekordy ręczne:** pliki `tools/LegAid.KnowledgeBuilder/reczne/*.txt` (format w `ManualRecords.cs`) trafiają do bazy razem z przepisami, po uruchomieniu narzędzia (`dotnet run --project tools/LegAid.KnowledgeBuilder`). Na załączniki i akty ujednolicone ręcznie; są już zał. 1 i 2 do ustawy o prawach konsumenta.
- **Mała baza** `przepisy.txt` ma KP art. 94³ (mobbing) w obu brzmieniach, żeby nową funkcję dało się sprawdzić już teraz.

## Co działa

- Indeksy górne (`18³ᶜᵃ`), numery z literą (`21a`), odnośniki przypisów, przeniesienia wyrazów, brakujące spacje w PDF-ie, artykuły uchylone i zakresy uchylone razem.
- Daty z przypisów, także przez łańcuch „o której/którym mowa w odnośniku N”, oraz „Wejdzie w życie…” i „Obowiązuje do wejścia w życie zmiany…”. Przypisy bez znaczenia (nowe nazwy organów, publikacje zmian, numeracja) są usuwane, wyroki TK i utrata mocy zostają jako `[Przypis: …]`.
- Ostrzeżenia o nowelizacjach ogłoszonych po tekście jednolitym: w raporcie i w polu `changesNotInText` każdego przepisu.
- Testy: 93 dla narzędzia, 68 dla API, wszystkie przechodzą.
- Wybór brzmienia przez model: ewaluacja zalicza przypadek „Mobbing – nowe brzmienie”, a w ręcznych próbach model za każdym razem bierze brzmienie KP art. 94³ od 5 listopada 2026 r. i wspomina o zmianie (`EWALUACJA-WYNIKI.md`).

## Co nie działa

- API nie korzysta jeszcze z dużej bazy. Używa małej `przepisy.txt`, bo bez wyszukiwania cała baza nie zmieści się w zapytaniu.
- Kilka aktów z `acts-na-pozniej.json` parser przetwarza źle albo wcale, a 5 innych nie ma tekstu jednolitego (`BAZA-BRAKI.md`).
- 8 aktów ma obowiązujące już nowelizacje spoza tekstu jednolitego (m.in. PIT, prawo autorskie, PPK, ochrona konkurencji i konsumentów, ustawa deweloperska, ZFŚS, związki zawodowe), więc część ich przepisów może być nieaktualna. Tekst ujednolicony z API (`…Lj.pdf`) jest aktualny, ale ma inny układ (nagłówki Kancelarii Sejmu, daty zmian w ramkach na marginesie, stare i nowe brzmienie w nawiasach `[ ]` i `< >`), którego parser nie obsługuje.
- API Sejmu czasem odrzuca zapytania („Request Rejected”). Narzędzie próbuje wtedy `/references`, potem ostatniego zapisu w `cache/` (raport podaje jego datę), a bez zapisu zapisuje w raporcie „nie sprawdzono”.

## Co jeszcze potrzebne przy bazie

1. Obsłużyć tekst ujednolicony albo dołożyć ręcznie nowelizacje aktów z „UWAGA, tekst nieaktualny” w raporcie.
2. Dopisać ręcznie potrzebne załączniki (`reczne/`) i ujednolicić rozporządzenie urlopowe.
3. Przed dołożeniem aktów z `acts-na-pozniej.json` poprawić parser dla tych, których nie przetwarza (`BAZA-BRAKI.md`).
4. Embeddingi i wyszukiwanie hybrydowe w API, stały rdzeń przepisów, sprawdzanie powołań w kodzie (`PLAN-BAZA.md`, punkty 4–5).
5. Ewaluacja, w tym pytania o przepisy w dwóch brzmieniach.
6. Rejestr klauzul niedozwolonych UOKiK: do zdobycia przez wniosek do UOKiK (`BAZA-BRAKI.md`).

## Nowe pliki

| Plik | Za co odpowiada |
|---|---|
| `tools/LegAid.KnowledgeBuilder.Core/Pdf/PdfTextReader.cs` | składa linie z liter PDF-a, rozpoznaje indeksy górne i odnośniki przypisów, uzupełnia brakujące spacje |
| `tools/LegAid.KnowledgeBuilder.Core/Pdf/FootnoteMarker.cs` | znacznik odnośnika przypisu w tekście (`⟦7⟧`) |
| `tools/LegAid.KnowledgeBuilder.Core/Parsing/ActParser.cs` | tnie akt na artykuły lub paragrafy, ścieżka podziału, przypisy jako dopiski, uchylone, załączniki |
| `tools/LegAid.KnowledgeBuilder.Core/Parsing/FootnoteNotes.cs` | zamienia przypisy na dopiski z datami |
| `tools/LegAid.KnowledgeBuilder.Core/Parsing/PolishDate.cs` | daty w formacie „5 listopada 2026 r.” |
| `tools/LegAid.KnowledgeBuilder.Core/Parsing/Superscript.cs` | indeksy górne w Unicode (`3ca` → `³ᶜᵃ`) |
| `tools/LegAid.KnowledgeBuilder.Core/Sejm/StructChecklist.cs` | lista artykułów lub paragrafów z `/struct` do sprawdzenia parsera |
| `tools/LegAid.KnowledgeBuilder.Core/Sejm/ActMetadata.cs` | nowelizacje ogłoszone po tekście jednolitym, z metadanych aktu |
| `tools/LegAid.KnowledgeBuilder.Core/ActInfo.cs`, `KnowledgeRecord.cs` | akt z `acts.json` i wiersz `przepisy.jsonl` (etykieta, ścieżka, tekst, źródło, zmiany spoza tekstu) |
| `tools/LegAid.KnowledgeBuilder/Program.cs` | uruchamia całość, pisze `knowledge/przepisy.jsonl` i `knowledge/raport.md` |
| `tools/LegAid.KnowledgeBuilder/Sejm/EliClient.cs` | pobieranie z API Sejmu z cache w `tools/LegAid.KnowledgeBuilder/cache/` |
| `tools/LegAid.KnowledgeBuilder/acts.json` | lista aktów, z których budujemy bazę |
| `tools/LegAid.KnowledgeBuilder/acts-na-pozniej.json` | pozostałe akty, program ich nie czyta |
| `tools/LegAid.KnowledgeBuilder.Core/Parsing/ArticleSplitter.cs` | dzieli długie artykuły na części |
| `tools/LegAid.KnowledgeBuilder.Core/ManualRecords.cs` | czyta rekordy ręczne z `reczne/*.txt` |
| `tests/LegAid.KnowledgeBuilder.Tests/` | testy narzędzia; `TestPdf.cs` buduje PDF-y ułożone jak Dziennik Ustaw |
| `docs/BAZA-BRAKI.md` | akty nieprzetworzone, bez tekstu jednolitego, źródła spoza API |
| `docs/adr/0009-brzmienie-wybiera-model.md` | decyzja o dopiskach z datami i wyborze brzmienia przez model |

Zmienione: `AgentMessages.cs` (data), `LegalAgentPrompts.cs` i `ContractAnalysisPrompts.cs` (zasady o brzmieniach), `Program.cs` API (`TimeProvider`), `przepisy.txt` (KP art. 94³), testy API, `PLAN-BAZA.md`, `ARCHITEKTURA.md`, `DEMO.md`, `.gitignore`, `LegAid.slnx`.
