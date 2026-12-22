# ADR-0012: RAG na Postgresie z pgvector, embeddingi Qwen3-Embedding w Ollamie na serwerze, powołania wykrywane w kodzie

- Status: Zaakceptowana (2026-12-21)
- Data: 2026-12-09, zmieniona 2026-12-20 (model w Ollamie zamiast OpenRoutera)
- Decydenci: Adam Bagiński, Krzysztof Dąbrowski, Adam Drogowski

## Kontekst

Baza z ADR-0010 ma 3616 rekordów (ok. 1,2 mln tokenów), więc nie zmieści się w każdym zapytaniu jak mała baza z ADR-0003. Agenci mają dostawać tylko pasujące przepisy. Test modeli embeddingów na 79 pytaniach i fragmentach umów (`tools/embedding-test`, wyniki w `EWALUACJA-WYNIKI.md`) dał:

| Model | Recall@10 | Recall@15 | MRR |
|---|---|---|---|
| `Qwen3-Embedding-4B` (8-bit) | 0,949 | 0,994 | 0,819 |
| `Qwen3-Embedding-4B` w Ollamie (Q4_K_M) | 0,981 | 0,994 | 0,815 |
| Voyage `voyage-4` | 0,905 | 0,943 | 0,726 |
| OpenAI `text-embedding-3-large` | 0,835 | 0,880 | 0,647 |

Plan zakładał wyszukiwanie hybrydowe (wektory i pełnotekstowe Postgresa, łączone przez RRF). W teście RRF z równymi wagami obniżył recall@10 Qwen3-4B do 0,886, a MRR do 0,589: pełnotekstowe bez polskiej odmiany słów słabo radzi sobie z pytaniami opisowymi. Embedding bazy liczy się raz, ale embedding pytania serwer liczy przy każdym zapytaniu, a serwer z bazą ma GTX 1060 z 6 GB pamięci.

## Rozważane opcje

Wyszukiwanie:
1. **Hybrydowe z RRF:** łapie numery i rzadkie słowa, ale w teście pogorszyło wynik, a dobrą wersję blokuje brak polskiego słownika w Postgresie.
2. **Same wektory i narzędzie `pobierz_przepis`:** najlepsza kolejność wyników, ale powołany przepis trafi do kontekstu tylko wtedy, gdy model wywoła narzędzie.
3. **Same wektory, a powołania wykrywa kod przed wyszukiwaniem.**

Model embeddingów:
1. **Voyage `voyage-4` przez API:** prosto (wszystko w .NET), ale słabiej i kolejna zewnętrzna firma dostaje fragmenty umów.
2. **`Qwen3-Embedding` na serwerze z bazą (Ollama):** najlepszy wynik i dane zostają u nas, ale trzeba utrzymać serwis z modelem. Wersja Q4 zajmuje 4 GB pamięci karty i na RTX 5060 liczy pytanie w ok. 45 ms, więc GTX 1060 powinna liczyć je w ułamku sekundy.
3. **`Qwen3-Embedding` przez OpenRouter:** ten sam model z API zgodnego z OpenAI, ok. 0,01–0,02 USD za milion tokenów; do wyboru także wersja 8B, która nie mieści się na naszych kartach. Fragmenty umów trafiają do zewnętrznej firmy, jak przy Voyage.

## Decyzja

- **Baza:** Postgres z pgvector na serwerze jednego z członków zespołu (Linux), dostęp przez Tailscale. Bez trybu zapasowego: gdy serwer nie działa, RAG nie działa.
- **Wyszukiwanie (opcja 3):** podobieństwo wektorowe, 15 najlepszych przepisów (`Knowledge:TopK`, do potwierdzenia w ewaluacji całej aplikacji). Przed wyszukiwaniem kod wyrażeniami regularnymi wykrywa w pytaniu lub paragrafie powołania („art. 101¹ KP”, „art. 750 Kodeksu cywilnego”), zamienia je na etykiety i dokłada te przepisy przez `IKnowledgeSource.Find(etykieta)`. Narzędzie `pobierz_przepis` (ADR-0011) zostaje dla czatu, gdy rozmowa zejdzie na przepis spoza wyników. Bez wyszukiwania pełnotekstowego.
- **Model (opcja 2):** `qwen3-embedding:4b` (Q4_K_M) w Ollamie na serwerze z bazą, dostępnej tylko przez Tailscale; instalacja w `SERWER.md`. Wersja q8_0 dała ten sam wynik, ale z kontekstem 8192 zajmuje 5,8 GB i nie mieści się na karcie serwera. Aplikacja i narzędzie ładujące bazę wołają `/api/embed` z kontekstem 8192 i bez ucinania tekstu (najdłuższe rekordy mają ok. 1500 tokenów). Przed pytaniem dodają tę samą instrukcję co skrypt testowy (`QWEN_QUERY_PREFIX` w `test_embeddings.py`); rekordy bazy bez instrukcji. Adres Ollamy w ustawieniach aplikacji.
- Przy każdym rekordzie zapisujemy nazwę modelu. Wektor ma 2560 wymiarów (`halfvec(2560)`, pgvector co najmniej 0.7); przy kilku tysiącach rekordów wystarczy przeszukanie bez indeksu.

## Konsekwencje

- Zmiana miejsca liczenia (OpenRouter, wersja 8B, `voyage-4`) to przeliczenie bazy i inny adres albo `IEmbeddingGenerator`, bez zmian w reszcie aplikacji. Wektory tego samego modelu z różnych miejsc mogą się nieco różnić, więc bazę i pytania liczymy zawsze w tym samym miejscu.
- Fragmenty umów nie opuszczają naszego serwera i nie ma kosztów ani kluczy API.
- Serwer jest jednym punktem awarii dla bazy i modelu: gdy nie działa, wyszukiwanie nie działa. Ollama nie ma uwierzytelniania, więc jej port musi być dostępny tylko w Tailscale.
- Analiza umowy potrzebuje embeddingu każdego paragrafu, więc paragrafy wysyłamy w jednym żądaniu.
- Wyszukiwanie pełnotekstowe możemy dodać później z małą wagą albo z polskim słownikiem, jeśli ewaluacja pokaże braki (wyniki dla różnych wag w `EWALUACJA-WYNIKI.md`).
- Po przyjęciu: ADR-0003 zastąpiony; wyjątek od ADR-0004 dla wyników narzędzi do usunięcia (`TODO(RAG, ADR-0012)` w `Logic/Prompts/`).
