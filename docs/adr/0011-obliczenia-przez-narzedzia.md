# ADR-0011: Obliczenia prawne przez narzędzia (tool calling), bez wykonywania kodu przez model

- Status: Zaakceptowana
- Data: 2026-12-09
- Decydenci: Adam Bagiński, Krzysztof Dąbrowski, Adam Drogowski

## Kontekst

Model myli się w datach i kwotach: niepewnie liczył nawet „ostatnie 6 miesięcy” (ADR-0009, poprawione podaniem gotowej daty). Odpowiedzi o umowach wymagają takich obliczeń: koniec przedawnienia, okres wypowiedzenia i jego ostatni dzień, porównanie pensji z minimalnym wynagrodzeniem.

## Rozważane opcje

1. **Model liczy sam:** błędy w datach i progach, których nie da się przetestować.
2. **Model pisze i uruchamia kod (code execution):** wolniej, drożej, potrzebna piaskownica, a wynik i tak trudno sprawdzić.
3. **Narzędzia w C# wywoływane przez model (tool calling):** model wybiera przepis i dane, kod liczy.

## Decyzja

Opcja 3. `Logic/Tools/LegalCalculations.cs` liczy (czyste funkcje z testami), `Logic/Tools/LegalTools.cs` udostępnia je modelowi: `oblicz_przedawnienie` (KC art. 118), `oblicz_okres_wypowiedzenia` (KP art. 36 § 1, art. 30 § 2¹), `sprawdz_minimalne_wynagrodzenie` i `sprawdz_minimalna_stawke_godzinowa` (kwoty z `MinimumWage` w `appsettings.json`). Narzędzia dostają agent czatu i recenzent zapisów; wywołania wykonuje `UseFunctionInvocation` w `Program.cs`. Wynik narzędzia i przepisy, które zwraca, model może podać, nawet gdy nie ma ich w bazie (wyjątek od ADR-0004).

## Konsekwencje

- Obliczenia są pewne i przetestowane; model tylko wybiera, co policzyć, np. liczbę lat przedawnienia.
- `gpt-6-luna` z rozumowaniem przyjmuje narzędzia tylko przez Responses API (`/v1/responses`), więc aplikacja łączy się z OpenAI przez nie, a nie przez Chat Completions (`Program.cs`). SDK oznacza ten interfejs jako eksperymentalny, więc przy aktualizacji pakietów OpenAI trzeba sprawdzić, czy się nie zmienił.
- Kwoty minimalnego wynagrodzenia trzeba co roku dopisać w `appsettings.json` (i rozporządzenie w `acts.json`).
- Nowe obliczenie to nowa funkcja z testem. Planowane, gdy będzie RAG: `pobierz_przepis(etykieta)`, czyli dokładny przepis, gdy umowa, pismo albo użytkownik powołuje go wprost (wyszukiwanie po znaczeniu może go pominąć).
- MCP (protokół udostępniania narzędzi zewnętrznym asystentom AI) nie jest potrzebny w aplikacji, bo agenci wywołują funkcje bezpośrednio. Może się przydać przy pracy nad RAG (podgląd bazy Postgres z Claude Code, użytkownik tylko do odczytu) albo później do udostępnienia wyszukiwarki przepisów asystentom prawników.
- Powtarzalne czynności przy pracy nad projektem (ewaluacja, przebudowa bazy) są opisane jako skille Claude Code w `.claude/skills/`; w samej aplikacji skille nie mają zastosowania, bo używa modelu OpenAI.
