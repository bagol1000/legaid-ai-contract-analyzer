# Wyniki ewaluacji

Wyniki `tests/LegAid.Eval` na prawdziwym modelu. Służą do porównania przed RAG i po nim (`PLAN-BAZA.md`, sekcja 4). Jeden przebieg na przypadek, więc pojedyncze odchylenia mogą być przypadkowe.

## 2026-12-09: mała baza, przed RAG (punkt odniesienia)

Model `gpt-6-luna`, baza `przepisy.txt` (22 przepisy, cała w kontekście), serwer z `--Clock:Today=2026-12-08`.

| Przypadek | Wynik | Etykiety | Uwagi |
|---|---|---|---|
| Urlop w pierwszej pracy | ✗ | 1/2 | brak KP art. 154 |
| Umowa najmu | ✓ | 3/3 | |
| Kaucja po wyprowadzce | ✓ | 1/1 | |
| Regulamin siłowni | ✓ | 1/1 | |
| Wezwanie do zapłaty | ✓ | 2/2 | |
| Pytanie spoza bazy | ✓ | 0/0 | |
| Mobbing – nowe brzmienie | ✗ | 1/1 | brak frazy „5 listopada 2026” |
| Umowa najmu (DOCX) | ✓ | 3/3 | |
| Umowa najmu (PDF) | ✓ | 3/3 | |

Razem: 7/9 przypadków, 15/16 etykiet (94%), precyzja powołań 37/37 (100%).

Mobbing: model opiera się na nowym brzmieniu KP art. 94³, ale o zmianie z 5 listopada 2026 r. wspomina tylko czasem (w dwóch ręcznych próbach raz tak, raz nie).

## 2026-12-09: data graniczna niedawnych zmian w prompcie

Jak wyżej, ale wiadomość z datą podaje gotową datę graniczną („Za niedawne uznaj zmiany obowiązujące od 8 czerwca 2026 r. …”), zamiast kazać modelowi liczyć 6 miesięcy.

Razem: 8/9 przypadków, 15/16 etykiet (94%), precyzja powołań 37/37 (100%). Mobbing zaliczony, a w trzech dodatkowych ręcznych próbach model za każdym razem wziął nowe brzmienie i wspomniał o zmianie. Bez zmian oblewa tylko „Urlop w pierwszej pracy” (brak KP art. 154). **To jest punkt odniesienia do porównania po RAG.**

## 2026-12-09: narzędzia do obliczeń, Responses API, etykiety w nawiasach kwadratowych w raporcie

Zmiany względem punktu odniesienia: agent czatu i recenzent dostali narzędzia do obliczeń (ADR-0011), połączenie z OpenAI przez Responses API (`/v1/responses`) zamiast Chat Completions, agenci analizy umowy oznaczają przepisy w tekście nawiasami kwadratowymi. Serwer z `--Clock:Today=2026-12-08`.

| Przypadek | Wynik | Etykiety | Uwagi |
|---|---|---|---|
| Urlop w pierwszej pracy | ✓ | 2/2 | pierwszy raz zaliczony; jeden przebieg, więc może to być przypadek |
| Umowa najmu | ✓ | 3/3 | |
| Kaucja po wyprowadzce | ✓ | 1/1 | |
| Regulamin siłowni | ✓ | 1/1 | |
| Wezwanie do zapłaty | ✓ | 2/2 | |
| Pytanie spoza bazy | ✓ | 0/0 | |
| Mobbing – nowe brzmienie | ✓ | 1/1 | |
| Umowa najmu (DOCX) | ✓ | 3/3 | |
| Umowa najmu (PDF) | ✓ | 3/3 | |

Razem: 9/9 przypadków, 16/16 etykiet (100%), precyzja powołań 37/37 (100%). Bez regresji względem punktu odniesienia. Narzędzie do minimalnego wynagrodzenia sprawdzone ręcznie: przy 4500 zł brutto na pełny etat w 2027 r. model podał minimum 4950 zł i brak 450 zł.

## 2026-12-09: test modeli embeddingów (PLAN-BAZA.md, krok 2)

Sama wyszukiwarka, bez LLM: `tools/embedding-test/test_embeddings.py`, baza `knowledge/przepisy.jsonl` (3616 rekordów), zestaw `tests/LegAid.Eval/retrieval-cases.json` (79 przypadków, jeszcze bez przeglądu zespołu, więc wynik wstępny). Embedding rekordu to nazwa aktu i miejsce w akcie, a pod nimi treść przepisu. Recall@10: odsetek przepisów z `expected` w pierwszej dziesiątce; MRR: odwrotność miejsca pierwszego z nich. Rekordy wieloczęściowe liczą się jako jedna pozycja. Modele otwarte liczone na RTX 5060; czas jednego pytania to mediana na 8-rdzeniowym procesorze (float32).

| Model | Wymiar | Recall@10 | MRR | Jedno pytanie na CPU |
|---|---|---|---|---|
| `Qwen3-Embedding-4B` (8-bit) | 2560 | **0,949** | **0,819** | ok. 1200 ms |
| Voyage `voyage-4` | 1024 | 0,905 | 0,726 | API |
| OpenAI `text-embedding-3-large` | 3072 | 0,835 | 0,647 | API |
| `stella-pl-retrieval-8k` | 1024 | 0,823 | 0,593 | ok. 420 ms |
| Jina `jina-embeddings-v3` | 1024 | 0,785 | 0,652 | API |
| OpenAI `text-embedding-3-small` | 1536 | 0,709 | 0,502 | API |
| `Qwen3-Embedding-0.6B` | 1024 | 0,684 | 0,485 | ok. 180 ms |

Niezmierzony: Mistral `mistral-embed`. Darmowy tryb Mistrala nie obejmuje API (błąd 402, kod 2314), a pay-as-you-go wymaga przedpłaty.

Qwen3-4B prowadzi: poza pierwszą dziesiątką zostaje mu 5 przypadków, Voyage 8, pozostałym modelom 15–26. Voyage jest najlepszy z modeli z API i nie wymaga osobnego serwisu, bo embedding pytania aplikacja może pobrać prosto z .NET. Najtrudniejsze dla wszystkich modeli są pytania potoczne o przepisy KC (przedawnienie, odsetki maksymalne, wyzysk, zadatek). Wady Qwen3-4B: jedno pytanie na procesorze trwa ok. 1,2 s, a wektory mają 2560 wymiarów, więc indeks w pgvector trzeba by założyć na `halfvec`. Sposób liczenia pytań na serwerze rozstrzyga ADR-0012 (krok 3).

### Wyszukiwanie hybrydowe (RRF z pełnotekstowym)

Ten sam zestaw, ale do wyniku wektorowego dochodzi wyszukiwanie pełnotekstowe połączone przez RRF (po 50 najlepszych z każdej listy, suma `w/(60 + miejsce)`). Pełnotekstowe przybliża Postgresa z konfiguracją `simple`: słowa małymi literami bez odmiany, zapytanie jako OR wszystkich słów, ranking BM25. Samo BM25 ma recall@10 0,443 i MRR 0,353. Wynik w formacie recall@10 / MRR przy różnej wadze `w` części pełnotekstowej:

| Model | bez pełnotekstowego | w = 0,1 | w = 0,25 | w = 0,5 | w = 1 (równe wagi) |
|---|---|---|---|---|---|
| `Qwen3-Embedding-4B` | 0,949 / **0,819** | 0,975 / 0,743 | **0,987** / 0,674 | 0,968 / 0,614 | 0,886 / 0,589 |
| `voyage-4` | 0,905 / **0,726** | 0,905 / 0,726 | **0,918** / 0,665 | 0,886 / 0,621 | 0,835 / 0,583 |
| `text-embedding-3-large` | 0,835 / 0,647 | **0,848** / **0,658** | 0,848 / 0,632 | 0,829 / 0,590 | 0,797 / 0,557 |

RRF z równymi wagami pogarsza oba najlepsze modele. Pełnotekstowe bez odmiany słów słabo radzi sobie z polskimi pytaniami, a RRF daje mu taki sam głos jak wektorom. Mała waga (0,1–0,25) nieco podnosi recall@10, ale obniża MRR. W zestawie są tylko 3 przypadki z wprost powołanym przepisem, czyli takie, w których pełnotekstowe powinno pomagać najbardziej; takie przypadki lepiej obsłuży dokładne pobranie po etykiecie (`pobierz_przepis`, ADR-0011).

## 2026-12-20: Qwen3-Embedding-4B przez Ollamę (ADR-0012)

Ten sam skrypt i zestaw, model z Ollamy (GGUF, `/api/embed`, kontekst 8192, bez ucinania tekstu), tak jak liczyłby serwer z bazą. Pomiar na RTX 5060; czas jednego pytania to mediana z 20 żądań HTTP.

| Wersja | Recall@10 | Recall@15 | MRR | Pamięć karty | Cała baza | Jedno pytanie |
|---|---|---|---|---|---|---|
| 8-bit (Python, test z 2026-12-09) | 0,949 | 0,994 | 0,819 | – | – | – |
| Ollama `qwen3-embedding:4b` (Q4_K_M) | **0,981** | 0,994 | 0,815 | 4,0 GB | 15 min | 44 ms |
| Ollama `qwen3-embedding:4b-q8_0` | 0,962 | 0,994 | 0,819 | 5,8 GB | 14 min | 46 ms |

Kwantyzacja Q4 nie pogarsza wyszukiwania: różnice między wersjami to pojedyncze przypadki. Wszystkie trzy gubią poza piętnastką ten sam przepis (ustawa o ochronie praw lokatorów art. 6f). Wersja q8 z kontekstem 8192 nie zmieści się w 6 GB karty serwera, więc wybrana jest Q4. Hybryda z BM25 znów gorsza (recall@10 0,861).

Ta sama wersja Q4 po załadowaniu do Postgresa (`halfvec(2560)`, ranking w pgvector, `tools/embedding-test/test_postgres.py`): recall@10 0,981, recall@15 0,994, MRR 0,815, czyli bez zmian względem liczenia z plików. Zapytanie SQL przez Tailscale: ok. 40 ms.

Z pytaniami liczonymi przez Ollamę na serwerze (GTX 1060, ten sam plik modelu): recall@10 0,981, recall@15 0,994, MRR 0,809. Wektory rekordów policzone na serwerze i zapisane w bazie mają podobieństwo ok. 0,9998, więc bazy nie trzeba przeliczać. Jedno pytanie przez Tailscale: ok. 230 ms.
