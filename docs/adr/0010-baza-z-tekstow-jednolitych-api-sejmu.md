# ADR-0010: Baza przepisów budowana narzędziem offline z tekstów jednolitych API Sejmu

- Status: Zaakceptowana
- Data: 2026-11-22
- Decydenci: Adam Bagiński, Krzysztof Dąbrowski, Adam Drogowski

## Kontekst

Analizator ma oceniać przede wszystkim umowy o pracę, a docelowo dowolne umowy. 20 ręcznie wklejonych artykułów z ADR-0003 nie wystarcza, potrzebne są pełne teksty kilkudziesięciu aktów, aktualne i z oficjalnego źródła.

## Rozważane opcje

1. **Ręczne wklejanie przepisów:** pracochłonne i łatwo o błąd przy kilkudziesięciu aktach.
2. **Komercyjne bazy (LEX, Legalis):** wygodne, ale płatne i z licencją, która nie pozwala na swobodne użycie.
3. **HTML z API Sejmu:** dobra struktura, ale najnowsze teksty jednolite mają tylko PDF.
4. **Tekst ujednolicony z API Sejmu:** zawsze aktualny, ale nieoficjalny i w innym układzie.
5. **Oficjalny tekst jednolity z API Sejmu w PDF, własny parser, narzędzie uruchamiane ręcznie.**

## Decyzja

Wybieramy opcję 5. Narzędzie `tools/LegAid.KnowledgeBuilder` pobiera teksty jednolite aktów z `acts.json`, tnie je na artykuły i zapisuje `knowledge/przepisy.jsonl` oraz raport. Działa poza API, uruchamiane ręcznie po zmianie listy aktów albo po nowym tekście jednolitym. Poprawność parsera sprawdzamy oficjalną listą artykułów (`/struct`).

## Konsekwencje

- Pełne, oficjalne teksty bez kosztów licencji, a każdy akt dokładamy jednym wpisem w `acts.json`.
- Nowelizacje ogłoszone po tekście jednolitym nie są w tekście: narzędzie je oznacza, a nanosimy je osobno albo czekamy na nowy tekst jednolity.
- Parser PDF trzeba utrzymywać: akty o nietypowym układzie (np. skany z lat 90.) wymagają poprawek albo ręcznych rekordów.
- Załączniki i akty bez tekstu jednolitego dopisujemy ręcznie (`tools/LegAid.KnowledgeBuilder/reczne/`).
