---
name: uruchom-ewaluacje
description: Uruchamia ewaluację LegAId na prawdziwym modelu (tests/LegAid.Eval) i zapisuje wynik w docs/EWALUACJA-WYNIKI.md. Użyj, gdy trzeba sprawdzić jakość odpowiedzi po zmianie promptów, bazy przepisów albo wyszukiwania, porównać z wynikiem bazowym albo gdy użytkownik prosi o ewaluację.
---

# Ewaluacja LegAId

Ewaluacja wysyła pytania z `tests/LegAid.Eval/cases.json` do działającego serwera i sprawdza powołane przepisy, oczekiwane frazy, precyzję powołań i wycieki danych osobowych. Kosztuje kilka groszy (zapytania do OpenAI) i trwa ok. 3 minuty, więc uruchamiaj ją, gdy użytkownik o to prosi albo zgodził się na koszt.

## Kroki

1. Zatrzymaj serwer, jeśli działa w tle: działający serwer blokuje `src/LegAid.Api/bin/.../LegAid.Api.dll` i nowa wersja się nie zbuduje (błąd MSB3027).
2. Uruchom testy: `dotnet test tests/LegAid.Api.Tests`. Ewaluacja na zepsutym kodzie to stracone pieniądze.
3. Uruchom serwer w tle **ze stałą datą** (przypadek „Mobbing – nowe brzmienie” zakłada datę między 5.11.2026 a 4.05.2027):
   `cd src/LegAid.Api && dotnet run -- --Clock:Today=2026-12-08`
   Poczekaj na linię `Now listening on: http://localhost:5080`.
4. Z katalogu repozytorium: `dotnet run --project tests/LegAid.Eval`.
5. Zapisz wynik w `docs/EWALUACJA-WYNIKI.md`: nowa sekcja z datą i tym, co się zmieniło, tabela przypadków (✓/✗, etykiety, uwagi) i trzy liczby z końca przebiegu (przypadki, etykiety, precyzja powołań). Porównaj z punktem odniesienia z tego pliku.
6. Oblany przypadek sprawdź ręcznie, zanim uznasz go za regresję: wyślij to samo pytanie 2–3 razy (`POST /api/agent/ask`, treść JSON zapisana do pliku w UTF-8 i wysłana przez `--data-binary @plik`, bo polskie znaki w linii poleceń psują żądanie). Jeden przebieg na przypadek bywa przypadkowy; „Urlop w pierwszej pracy” oblewa od dawna (brak KP art. 154).

## Uwagi

- Klucz OpenAI jest w user-secrets projektu `src/LegAid.Api`; bez niego serwer nie wystartuje.
- Etykiety „spoza bazy” liczone są względem `src/LegAid.Api/Infrastructure/Knowledge/przepisy.txt`. Wynik narzędzia (np. rozporządzenie o minimalnym wynagrodzeniu) może dać etykietę spoza małej bazy; do czasu RAG to nie błąd modelu.
- Po ewaluacji zostaw serwer działający albo zrestartuj go bez `Clock:Today`, jeśli użytkownik chce korzystać z aplikacji.
