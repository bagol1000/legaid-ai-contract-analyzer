---
name: przebuduj-baze
description: Przebudowuje bazę przepisów knowledge/przepisy.jsonl narzędziem tools/LegAid.KnowledgeBuilder i sprawdza raport. Użyj po zmianie acts.json, plików w reczne/, parsera albo gdy wyszedł nowy tekst jednolity lub nowelizacja.
---

# Przebudowa bazy przepisów

Narzędzie pobiera teksty jednolite aktów z `tools/LegAid.KnowledgeBuilder/acts.json` z API Sejmu, tnie je na artykuły i zapisuje `knowledge/przepisy.jsonl` oraz `knowledge/raport.md`. Rekordy ręczne (załączniki, akty ujednolicone ręcznie) dokłada z `tools/LegAid.KnowledgeBuilder/reczne/*.txt`. Opis: `docs/ZMIANY-BAZA.md`, braki: `docs/BAZA-BRAKI.md`.

## Kroki

1. Testy narzędzia: `dotnet test tests/LegAid.KnowledgeBuilder.Tests`.
2. Przebieg z katalogu repozytorium: `dotnet run --project tools/LegAid.KnowledgeBuilder`. PDF-y są w `tools/LegAid.KnowledgeBuilder/cache/` (poza gitem), więc ponowny przebieg pobiera tylko nowe akty.
   Po przebudowie załaduj bazę do Postgresa: `dotnet run --project tools/LegAid.KnowledgeBuilder -- zaladuj` (liczy wektory tylko zmienionych przepisów), potem `python tools/embedding-test/test_postgres.py`.
3. Sprawdź `knowledge/raport.md`:
   - **„Porównanie z /struct”**: znane różnice to tylko KP art. 238–241³⁰ (dział przeniesiony do ustawy o układach zbiorowych) i prawo autorskie art. 15a (nie ma go w tekście). Każdą nową różnicę z „tylko w /struct” sprawdź w PDF-ie z `cache/`; zwykle to błąd czytnika albo parsera, a nie nowelizacja.
   - **„nie sprawdzono”**: API Sejmu czasem odrzuca zapytania („Request Rejected”). Narzędzie używa wtedy zapisu z `cache/*-references.json` i podaje jego datę; „nie sprawdzono” znaczy, że nie ma nawet zapisu. Nie obchodź blokady API (np. udając przeglądarkę), powtórz przebieg później.
   - **„UWAGA, tekst nieaktualny”**: obowiązująca nowelizacja spoza tekstu jednolitego; zgłoś użytkownikowi, nie poprawiaj tekstu ręcznie.
   - **„Przypisy wstawione dosłownie”**: nowa formuła daty, której `FootnoteNotes` nie zna, albo szum do dopisania w regułach (z testem).
4. Sprawdź `git diff --stat knowledge/przepisy.jsonl`: duża zmiana bez zmiany parsera albo listy aktów to sygnał błędu.
5. Przy zmianie parsera najpierw test, który odtwarza błąd na sztucznym PDF-ie (`tests/LegAid.KnowledgeBuilder.Tests/TestPdf.cs`, czcionka zna tylko znaki WinAnsi, bez polskich liter), potem poprawka.

## Uwagi

- `knowledge/przepisy.jsonl` jest w repo i oznaczony w `.gitattributes` jako wygenerowany; nie poprawiaj go ręcznie.
- Kwoty minimalnego wynagrodzenia są też w `src/LegAid.Api/appsettings.json` (sekcja `MinimumWage`) dla narzędzi do obliczeń; przy nowym rozporządzeniu zaktualizuj oba miejsca.
