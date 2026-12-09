# ADR-0009: Brzmienie przepisu wybiera model na podstawie dopisków z datami

- Status: Zaakceptowana
- Data: 2026-11-22
- Decydenci: Adam Bagiński, Krzysztof Dąbrowski, Adam Drogowski

## Kontekst

Tekst jednolity może zawierać ten sam artykuł albo paragraf w dwóch brzmieniach, obecnym i przyszłym (np. KP art. 94³ przed i po 5 listopada 2026 r.). Które obowiązuje, mówią tylko przypisy. Chcemy też, żeby asystent mówił o zmianach niedawnych i nadchodzących.

## Rozważane opcje

1. **Kod wybiera brzmienie według daty i zostawia jedno:** pewne, ale model nie wie, że coś się zmieniło.
2. **Model ocenia przypisy sam:** elastycznie, ale musi zgadywać daty z łańcucha odsyłaczy.
3. **Narzędzie ustala daty z przypisów, model wybiera brzmienie.**

## Decyzja

Narzędzie zamienia przypisy na dopiski z datą, np. `[Brzmienie obowiązujące od 5 listopada 2026 r.]`, i zostawia oba brzmienia. Model dostaje dzisiejszą datę i datę graniczną niedawnych zmian (dziś minus 6 miesięcy, liczoną w kodzie) jako ostatnią wiadomość systemową, opiera się na brzmieniu obowiązującym dziś i mówi o zmianach niedawnych albo przyszłych. Przypis bez znanej formuły trafia do tekstu jako `[Przypis: …]`.

## Konsekwencje

- Daty są ustalone kodem, więc model ich nie wymyśla, a odpowiedź może wspomnieć o zmianie.
- Wybór brzmienia zależy od modelu, więc trzeba go sprawdzać w ewaluacji.
- Data jest za bazą przepisów, więc stały początek zapytania nadal trafia w cache promptu.
