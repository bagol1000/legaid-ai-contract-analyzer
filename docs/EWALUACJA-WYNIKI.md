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
