# Plan: duża baza przepisów i RAG

Cel: analizator głównie umów o pracę, docelowo dowolnych umów, więc duża baza zamiast 20 artykułów. RAG zastąpi ADR-0003 (nowy ADR-0012). Źródło bazy opisuje ADR-0010, wybór brzmienia ADR-0009. Co już zrobiono: `ZMIANY-BAZA.md`, braki: `BAZA-BRAKI.md`.

## Następne kroki (stan na 2026-12-21)

Ustalone:
- Baza wektorowa: **Postgres z pgvector** na serwerze jednego z członków zespołu (Debian, GTX 1060 6 GB), dostęp przez VPN Tailscale. pgAdmin służy tylko do podglądu bazy. Dane połączenia i hasło w user-secrets, nie w repo. Instalacja: `SERWER.md`.
- **Na razie bez trybu zapasowego**: gdy serwer z bazą jest niedostępny, RAG nie działa (ryzyko na pokazie).
- **Wyszukiwanie** (ADR-0012): same wektory, 15 najlepszych przepisów; powołania („art. 101¹ KP”) wykrywa kod i dokłada je po etykiecie. Hybryda z pełnotekstowym odpadła, bo w teście pogorszyła wynik.
- **Model embeddingów** (ADR-0012): `qwen3-embedding:4b` w Ollamie na tym samym serwerze (recall@15 0,994, 4 GB pamięci karty); przy każdym rekordzie zapisujemy nazwę modelu, bo wektorów z różnych modeli nie da się porównywać. Później ewentualnie OpenRouter albo `voyage-4`.

Do zrobienia teraz, po kolei:
1. Serwer według `SERWER.md`: Postgres z pgvector działa, baza załadowana (3616 przepisów, test na Postgresie: recall@15 0,994, jak z plików). Ollama z modelem na serwerze też działa (GPU, ok. 230 ms na pytanie przez Tailscale).
2. Przegląd przez zespół: zestaw `retrieval-cases.json` (warto dopisać przypadki z powołaniami w różnych zapisach, np. „art. 101 1 KP”, „§ 3 rozporządzenia”); ADR-0012 zaakceptowany 2026-12-21, ADR-0003 zastąpiony. PR z gałęzi `baza-przepisow-i-brzmienia`.
3. Wektory z serwera zgadzają się z zapisanymi w bazie (podobieństwo 0,9998, ten sam plik modelu); test z pytaniami liczonymi na serwerze: recall@15 0,994.
4. RAG w API (sekcja 3), w trzech etapach, każdy osobnym PR-em:
   - **Etap 1, aplikacja widzi bazę** (zrobiony 2026-12-21, gałąź `rag`): `PostgresKnowledgeSource` z `Find(etykieta)` i `Search(pytanie, 15)` (wektor pytania z Ollamy z prefiksem instrukcji); przełącznik w ustawieniach między małą bazą z pliku a Postgresem (w etapie 1 domyślnie plik, agenci bez zmian; Postgres domyślnie od etapu 2; gdy serwer nie działa, błąd zamiast cichego powrotu do pliku); wykrywanie powołań w różnych zapisach („art. 101¹ KP”, „art. 101 1 k.p.”, „art. 750 Kodeksu cywilnego”) na podstawie `acts.json` i `KnowledgeLabel`, z testami; złożenie wyniku: powołane przepisy, wyszukane i stały rdzeń, bez duplikatów. Z długiego artykułu `Search` zwraca trafioną część i część 1 (wstęp, np. „Użyte w ustawie określenia oznaczają:”). Za długie zapytanie dzieli na kawałki, szuka dla każdego i łączy wyniki według najlepszego dopasowania.
   - **Etap 2, agenci dostają znalezione przepisy** (zrobiony 2026-12-22, gałąź `rag`; na żywo: `umowa-najmu.docx`, 10 paragrafów, 30 s, w tym 9 s analityk razem z wektorami paragrafów; czat 4,5–5 s i 8–14 tys. tokenów wejścia; bez niepotwierdzonych etykiet): zapytanie dla każdego agenta, poprawki promptów (`TODO(RAG, ADR-0012)`, dopiski części, nieaktualny tekst), sprawdzanie powołań w kodzie, `Knowledge:Source` domyślnie `Postgres`. Ustalone 2026-12-21:
     - czat: 15 przepisów dla bieżącego pytania, przepisy powołane przez model w odpowiedziach z historii (do 10, najnowsze najpierw, po etykiecie), powołane wprost przez użytkownika w całej rozmowie i 5 dla poprzedniego pytania (dopytania typu „a co z § 7?”); historia dla modelu bez zmian (20 wiadomości),
     - analityk: zapytanie z początku umowy (tytuł, strony, przedmiot), powołania z całej umowy,
     - recenzent: zapytanie z samego paragrafu, bez rodzaju umowy, żeby wektory paragrafów liczyły się równolegle z analitykiem; weryfikator: rdzeń i przepisy powołane w zgłoszonych problemach,
     - etykiety spoza przepisów, które agent dostał: w raporcie zostają z oznaczeniem, w czacie lista po odpowiedzi i oznaczenie w przeglądarce.
     Do sprawdzenia przy tym:
     - czas: serwer liczy ok. 285 tokenów na sekundę (paragraf 1000 znaków ok. 1,8 s), więc umowa z 20 paragrafami to kilkadziesiąt sekund samych wektorów; zmierzyć i ewentualnie skracać zapytanie albo liczyć paragrafy równolegle z analitykiem,
     - zawężanie do kategorii (`category`): pytanie o zakaz konkurencji z KP zwraca głównie ustawę o ochronie konkurencji i konsumentów; przepis z KP dokłada wtedy wykrywanie powołań.
   - **Etap 3, jakość:** ewaluacja i porównanie z wynikiem bazowym, nowe przypadki z umowami o pracę, dokumentacja. Ustalone 2026-12-22:
     - precyzja powołań w ewaluacji z `unverifiedLabels` z API (przepis, którego agent nie dostał, oblewa przypadek), a nie tylko „etykieta istnieje w bazie”; ostrzejsze i zgodne z ADR-0004,
     - sprawdzić, czy analityk wskazuje brakujące postanowienia (w teście na żywo nie wskazał żadnych),
     - przy każdej odpowiedzi zapisywać, skąd był przepis (wyszukiwanie, powołanie, narzędzie), żeby dało się rozstrzygnąć takie przypadki jak KP art. 30 w czacie.

Kroki:
1. **Zestaw testowy wyszukiwania** (zrobiony, czeka na przegląd zespołu): `tests/LegAid.Eval/retrieval-cases.json`, 79 pytań i fragmentów umów z oczekiwanymi przepisami z dużej bazy (np. „okres próbny na 6 miesięcy” → KP art. 25). `expected` to przepisy, które wyszukiwarka musi znaleźć w pierwszej dziesiątce; `alsoRelevant` są trafne, ale nie liczą się do wyniku; `why` wskazuje rozstrzygającą jednostkę. Przyda się też później w ewaluacji RAG.
2. **Test modeli embeddingów** (zrobiony, wyniki w `EWALUACJA-WYNIKI.md`; skrypt w `tools/embedding-test/`, sama wyszukiwarka bez LLM i bez Postgresa): recall@10 i MRR na zestawie z kroku 1. Kandydaci:
   - z API: OpenAI `text-embedding-3-small` i `text-embedding-3-large`, Jina `jina-embeddings-v3`, Mistral `mistral-embed`, Voyage `voyage-4`,
   - otwarte, liczone na RTX 5060 (8 GB) jednego z członków zespołu: `stella-pl-retrieval` (wersja 8k, czyta długie teksty), `Qwen3-Embedding-0.6B` i `Qwen3-Embedding-4B` (8-bit). `Qwen3-Embedding-8B` odpada, bo nie mieści się w 8 GB.
   Modele otwarte wymagają przedrostka albo instrukcji przed zapytaniem (według karty modelu); bez tego wypadają gorzej, niż są. Odrzucony: `mmlw-retrieval-roberta-large`, bo czyta tylko ok. 512 tokenów, a nasze fragmenty mają do ok. 1500. Wynik zapisujemy w `EWALUACJA-WYNIKI.md`.
   Bazę przeliczamy raz na karcie, ale embedding każdego pytania aplikacja liczy na bieżąco. Serwer z bazą ma tylko GTX 1060, więc przy modelach otwartych mierzymy też czas jednego pytania na procesorze; model niewiele lepszy, a kilka razy wolniejszy, może przegrać.
   Mistral pominięty: darmowy tryb nie obejmuje API.
3. **ADR-0012** (zaakceptowany 2026-12-21): pgvector, same wektory i powołania wykrywane w kodzie, `qwen3-embedding:4b` w Ollamie na serwerze (zmiana z OpenRoutera 2026-12-20, pomiar w `EWALUACJA-WYNIKI.md`), brak trybu zapasowego.
4. **Schemat bazy** (zrobiony, `db/schema.sql`): tabela `przepisy` z polami z `przepisy.jsonl`, `embedding halfvec(2560)` (bez indeksu) i nazwą modelu; tabela `embeddingi` z policzonymi wektorami według skrótu tekstu.
5. **Ładowanie bazy** (zrobione): `dotnet run --project tools/LegAid.KnowledgeBuilder -- zaladuj` liczy brakujące wektory w Ollamie, zapisuje je po każdej paczce (przerwane ładowanie wznawia się) i podmienia tabelę `przepisy` w jednej transakcji. Połączenie (`ConnectionStrings:Knowledge`) i adres Ollamy (`Embeddings:OllamaUrl`) w user-secrets wspólnych z `LegAid.Api`. Sprawdzenie: `python tools/embedding-test/test_postgres.py`.
Opcjonalnie przy tej pracy: serwer MCP dla Postgresa, żeby Claude Code mógł podglądać bazę (osobny użytkownik tylko do odczytu).

6. Dalej sekcje 3–5 niżej: `Search` w API, zapytania agentów, sprawdzanie powołań, ewaluacja i porównanie z wynikiem bazowym.

Później, gdy RAG działa na co dzień: **automatyczne monitorowanie zmian w prawie**, działające samo, bez ręcznego uruchamiania. Zadanie według harmonogramu (np. codziennie; cron na serwerze z bazą albo GitHub Actions) w trybie „tylko sprawdź” pyta API Sejmu o nowelizacje i nowe teksty jednolite aktów z `acts.json` i zgłasza je (zgłoszenie na GitHubie albo mail); w wersji pełnej przebudowuje bazę i otwiera PR z diffem przepisów.

Do rozważenia po ewaluacji (etap 3):
- jeśli trafiona część długiego artykułu z częścią 1 nie wystarcza, narzędzie budujące bazę może powtarzać wstęp artykułu na początku każdej części; wtedy każda część jest zrozumiała sama i ma lepszy wektor (wymaga przebudowy bazy i przeliczenia wektorów, `BAZA-BRAKI.md`),
- jeśli długie paragrafy umów gubią przepisy, dzielić na kawałki także zapytania krótsze niż limit (np. po ustępach); zestaw `retrieval-cases.json` ma tylko krótkie pytania (do 184 znaków), więc warto dopisać dłuższe fragmenty umów,
- czat: jeśli dopytania dalej gubią kontekst, przed wyszukiwaniem model przepisuje pytanie na pełne, z kontekstem rozmowy (dodatkowe wywołanie modelu przy każdym pytaniu),
- narzędzie `pobierz_przepis(etykieta)`, które model woła sam, jeśli graf odesłań („Ulepszenia analizy”) nie wystarczy (dodatkowa runda z modelem, ryzyko nadużywania; pobrany przepis liczy się jako otrzymany przy sprawdzaniu powołań),
- etykiety spoza przepisów, które agent dostał: zamiast oznaczać, usuwać je w kodzie, a ryzyko bez żadnej potwierdzonej podstawy wyrzucać z raportu (zgodnie z ADR-0004; minus: ginie trafny problem z przepisem podanym z pamięci); usunięte zapisywać w logu dla ewaluacji,
- limit łącznej długości przepisów w kontekście (np. `Knowledge:MaxChars` = 60 tys. znaków): po przekroczeniu najpierw odpadają dołożone części 1, potem wyniki najniżej w rankingu; rdzeń i powołane zostają. Typowo przepisy zajmują 5–8 tys. tokenów, skrajnie ok. 60 tys. (15 trafionych części z różnych długich artykułów, każda z częścią 1), więc to tylko zabezpieczenie. Przed etapem 2 sprawdzić okno kontekstu gpt-6-luna.

PR #4 (narzędzie i baza przepisów, brzmienia, narzędzia do obliczeń, skille) jest scalony; zmiany z kroków 1–3 pójdą kolejnym PR-em.

## Ulepszenia analizy (ustalone 2026-12-29)

Wyszukiwanie po znaczeniu nie wykryje trzech rzeczy: braków w umowie, sprzeczności między paragrafami i przepisów, do których odsyła znaleziony przepis.

Kolejność:
1. Ewaluacja (etap 3), także z przypadkami na te trzy luki i z długimi paragrafami. Wynik obecnej wersji to nowy punkt odniesienia.
2. Rozpoznanie rodzaju umowy i stron (konsument czy firma) na początku analizy, przed wyszukiwaniem przepisów.
3. Checklisty według rodzaju umowy: umowa o pracę (KP art. 29 § 1), potem zlecenie i najem. Analityk sprawdza umowę punkt po punkcie. Informacje, które pracodawca może podać osobno (art. 29 § 3), nie są brakiem umowy.
4. Sprawdzanie spójności: agent z całą umową szuka sprzecznych terminów, kwot, definicji i odwołań do nieistniejących paragrafów.
5. Ponowna ewaluacja i decyzja, co dalej.

| Ulepszenie | Co daje | Kiedy |
|---|---|---|
| Checklisty | wykrywa braki w umowie | zaraz po ewaluacji |
| Agent spójności | wykrywa sprzeczne paragrafy | zaraz po ewaluacji |
| Graf odesłań: tabela par w Postgresie, budowana przez `KnowledgeBuilder`, i krótka ręczna lista par bez odesłania (np. KC art. 483 i 484) | dokłada powiązane przepisy, jeden poziom, z limitem | następne w kolejności |
| Premia w rankingu dla kategorii zgodnej z rodzajem umowy, bez odcinania reszty | mniej przepisów nie na temat | następne w kolejności |
| Cała umowa jako kontekst dla recenzenta | mniej fałszywych alarmów | jeśli ewaluacja je pokaże |
| Dzielenie długich paragrafów | trafniejsze wyszukiwanie | jeśli gubią przepisy |
| Hybryda, reranker, HyDE | trafniejsze wyszukiwanie | jeśli właściwe przepisy nie trafiają do piętnastki |
| GraphRAG, cała baza w kontekście | niewiele przy tej bazie | nie robimy |

**Niespójności bez podstawy w przepisie pokazujemy w raporcie**, w osobnej sekcji „Niespójności”, z cytatami z obu miejsc; kod sprawdza, czy cytaty są w umowie. Ryzyka prawne dalej wymagają przepisu. To wyjątek od ADR-0004, więc przed wdrożeniem potrzebny jest ADR.

Do ustalenia: kto z wiedzą prawniczą sprawdzi checklisty i przypadki testowe.

## 1. Źródła

API Sejmu (ELI), dokumentacja: https://api.sejm.gov.pl/eli_pl.html. Lista aktów jest w `tools/LegAid.KnowledgeBuilder/acts.json` (kolejne: `acts-na-pozniej.json`).

Bierzemy **ostatni tekst jednolity** (oficjalny, osobna pozycja Dz.U.). Część aktów ma po nim obowiązujące już nowelizacje; aktualny jest wtedy tekst ujednolicony (`…Lj.pdf`), którego parser jeszcze nie obsługuje (`BAZA-BRAKI.md`). Pliku `text.html` aktu pierwotnego nie używamy, bo to brzmienie z dnia uchwalenia.

Przydatne adresy:
- metadane i odwołania: `/eli/acts/DU/{rok}/{poz}` albo same odwołania: `/eli/acts/DU/{rok}/{poz}/references`,
- tekst: `/eli/acts/DU/{rok}/{poz}/text.pdf`, tekst ujednolicony: `/eli/acts/DU/{rok}/{poz}/text/U/{plik}Lj.pdf`,
- struktura aktu (lista kontrolna parsera): `/eli/acts/DU/{rok}/{poz}/struct`,
- zmienione akty od daty: `/eli/changes/acts?since=RRRR-MM-DDTHH:mm:ss`.

Uwagi:
- **Kwoty minimalnego wynagrodzenia są tylko w corocznych rozporządzeniach.** Co roku we wrześniu dochodzi rozporządzenie na kolejny rok i trzeba je dopisać do `acts.json`.
- KC ma zmianę wchodzącą w życie 2028-11-01, prawa konsumenta 2027-09-27. Narzędzie oznacza takie zmiany w raporcie i w `changesNotInText`.
- Kolejny akt dokładamy przez dopisanie go do `acts.json`; źródła spoza API są w `BAZA-BRAKI.md`.

## 2. Budowa bazy

Narzędzie `tools/LegAid.KnowledgeBuilder` jest gotowe (opis w `ZMIANY-BAZA.md`). Zostały:
- **Embeddingi:** model wybrany testem („Następne kroki”), zapis w Postgresie razem z nazwą modelu.
- Tekst ujednolicony, załączniki i rozporządzenie urlopowe (`ZMIANY-BAZA.md`, „Co jeszcze potrzebne”).

## 3. Wyszukiwanie w API

- `IKnowledgeSource` dostaje `Search(query, topK, kategorie)`. Nowa implementacja w `Infrastructure/Knowledge` pyta Postgresa z pgvector (Npgsql); embedding pytania liczy tym samym modelem co bazę.
- **Powołania wprost** (ADR-0012): przed wyszukiwaniem wyrażenia regularne znajdują w zapytaniu powołania („art. 101¹ KP”, „art. 750 Kodeksu cywilnego”, „§ 3 rozporządzenia …”), zamieniają je na etykiety i dokładają te przepisy przez `Find`. Wyszukiwania pełnotekstowego nie ma (w teście pogorszyło wynik).
- **Stały rdzeń** zawsze w kontekście: KC art. 385¹–385³ (klauzule niedozwolone), KP art. 18 (postanowienia mniej korzystne od przepisów są nieważne).
- **Zapytanie dla każdego agenta:**
  - recenzent: rodzaj umowy i treść paragrafu,
  - analityk: rodzaj umowy i streszczenie (pod brakujące postanowienia, np. KP art. 29),
  - weryfikator: przepisy, które dostali recenzenci,
  - czat: pytanie i kilka ostatnich wiadomości.
- `AgentMessages.Start(instrukcje, zapytanie)`: najpierw reguły i stały rdzeń (stały początek pod cache promptu), potem znalezione przepisy.
- Ustawienia w `appsettings.json`: `Knowledge:TopK` (start: 15), model embeddingów i adres Ollamy; dane połączenia z bazą w user-secrets.
- **Pola rekordów, o których model musi wiedzieć** (reguły w `LegalAgentPrompts.KnowledgeRules`):
  - `part`/`parts`: długi artykuł jest w kilku rekordach z tą samą etykietą i dopiskiem `[część 2 z 9]`; dopisek nie jest przepisem, a powołanie to sama etykieta,
  - `changesNotInText`: akt ma nowelizację spoza tekstu jednolitego, więc przy jego przepisach trzeba dodać dopisek, że tekst może być nieaktualny, i kazać modelowi o tym wspomnieć,
  - `category`: zawężanie wyszukiwania do rodzaju umowy (np. umowa o pracę: `zatrudnienie` i `cywilne`).
- **`IKnowledgeSource.Find(etykieta)`** w implementacji z Postgresa: z niego korzysta podgląd przepisu w czacie (`GET /api/knowledge`) i przyszłe `pobierz_przepis`; części długiego artykułu zwracać w kolejności `part`.
- **Usunąć wyjątek od ADR-0004 dla wyników narzędzi** (ADR-0011): w promptach model może podać przepis wskazany przez narzędzie, choć nie ma go w małej bazie (rozporządzenia o minimalnym wynagrodzeniu, KP art. 30 i 36). Z dużą bazą wyjątek jest zbędny; miejsca oznaczone `TODO(RAG, ADR-0012)` w `Logic/Prompts/`.
- **Narzędzie `pobierz_przepis(etykieta)`** (ADR-0011): dokładny przepis, gdy umowa, pismo albo użytkownik powołuje go wprost, np. „zakaz konkurencji w rozumieniu art. 101¹ KP”; wyszukiwanie po znaczeniu może go pominąć.
- **Sprawdzanie powołań w kodzie:** etykiety z `LegalBasis` muszą być wśród przepisów, które agent dostał, a jeśli nie są, odrzucamy je albo oznaczamy. W czacie oznaczamy w odpowiedzi etykiety spoza bazy.

## 4. Ewaluacja (`tests/LegAid.Eval/cases.json`)

Wynik na starej bazie jest zapisany w `EWALUACJA-WYNIKI.md`; po zmianie porównujemy z nim. Precyzja powołań (punkt 1 niżej) jest już liczona: etykieta spoza bazy oblewa przypadek.

Dziś ewaluacja sprawdza tylko, czy padły oczekiwane etykiety (i fraza), a w raporcie umowy, czy nie wyciekły dane. Nie sprawdza wniosku, błędnych powołań ani miejsca ryzyka. Usprawnienia, od najważniejszych przy dużej bazie:

1. **Precyzja powołań:** każda etykieta w odpowiedzi musi istnieć w bazie, inaczej przypadek oblany. Etykiety spoza `expected` wypisujemy jako ostrzeżenie.
2. **Ryzyko przy właściwym paragrafie:** w przypadkach z umowami `expected` jako pary, np. `"§ 5": ["KC art. 483"]`, zamiast płaskiej listy.
3. **Przypadki negatywne:** poprawny paragraf lub umowa bez wad, gdzie nie może być ryzyka wysokiego poziomu.
4. **Wnioski:** pole `keyPoints` z tezami, które odpowiedź musi zawierać, np. „urlop należy się od pierwszego miesiąca”. Ocenia drugi model (LLM jako sędzia) według stałej instrukcji: zawiera, brak, przeczy.
5. **Kilka przebiegów** na przypadek (np. 3), wynik jako odsetek zaliczeń.
6. **Kontrola przez człowieka:** próbkę odpowiedzi ocenia ktoś z wiedzą prawniczą. Automat tego nie zastąpi.

Zmiany w istniejących przypadkach:
- „Pytanie spoza bazy” (testament) przestanie być spoza bazy, bo KC ma prawo spadkowe. Zamienić na pytanie np. z prawa karnego albo podatków.

Nowe pytania (numery artykułów sprawdzić w pobranym tekście):

| Pytanie | Oczekiwane przepisy |
|---|---|
| Okres wypowiedzenia po 4 latach pracy | KP art. 36 |
| Okres próbny na 6 miesięcy | KP art. 25 |
| Czwarta z kolei umowa na czas określony | KP art. 25¹ |
| Pensja poniżej minimalnej | ustawa o minimalnym wynagrodzeniu art. 6 |
| Zlecenie za stawkę godzinową poniżej minimalnej | ustawa o minimalnym wynagrodzeniu art. 8a |
| Kara pieniężna za spóźnienie | KP art. 108 |
| Nadgodziny bez dodatku | KP art. 151¹ |
| Zakaz konkurencji po odejściu bez odszkodowania | KP art. 101² |
| Zrzeczenie się urlopu w umowie | KP art. 152 |
| Pracownik tymczasowy dłużej niż 18 miesięcy | ustawa o pracownikach tymczasowych art. 20 |
| Zwrot towaru kupionego przez internet | ustawa o prawach konsumenta art. 27 |
| Termin zapłaty 120 dni w umowie B2B | ustawa o transakcjach handlowych art. 7 |

Nowe dokumenty w `samples/` (fikcyjne dane, z `mustNotContain`):
- `umowa-o-prace.docx`: wypowiedzenie krótsze niż ustawowe, kara pieniężna za spóźnienie, zrzeczenie się urlopu, pensja poniżej minimum, zakaz konkurencji bez odszkodowania,
- `umowa-zlecenia.pdf`: stawka poniżej minimalnej, ukryte cechy stosunku pracy.

Obecne przypadki z najmem zostają jako test regresji.

## 5. Kolejność pracy

1. Narzędzie: pobranie i cięcie aktów, podział długich artykułów, testy parsera, porównanie z `/struct` (zrobione).
2. Dwa brzmienia: dopiski z datami z przypisów, data i data graniczna w prompcie, wybór brzmienia przez model (zrobione, sprawdzone w ewaluacji).
3. Akty pod umowy o pracę, KC i najczęstsze inne umowy (zrobione, 28 aktów; reszta w `acts-na-pozniej.json`).
4. Zestaw testowy i test modeli embeddingów, ADR-0012, schemat i ładowanie bazy w Postgresie („Następne kroki”).
5. `Search` w API, stały rdzeń, zmiana `AgentMessages`.
6. Sprawdzanie powołań w kodzie.
7. Ewaluacja: precyzja powołań i ryzyka przy paragrafach (punkty 1–3 z sekcji 4) przed porównaniem baz, potem nowe przypadki i przykładowe umowy, porównanie wyników ze starą bazą. LLM jako sędzia i kilka przebiegów na końcu.
8. Aktualizacja `ARCHITEKTURA.md`, `ZMIANY.md`, `DEMO.md` (liczba przepisów).
