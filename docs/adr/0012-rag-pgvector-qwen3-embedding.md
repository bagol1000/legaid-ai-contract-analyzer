# ADR-0012: RAG na Postgresie z pgvector, embeddingi Qwen3-Embedding przez OpenRouter, powołania wykrywane w kodzie

- Status: Proponowana
- Data: 2026-12-09
- Decydenci: Adam Bagiński, Krzysztof Dąbrowski, Adam Drogowski

## Kontekst

Baza z ADR-0010 ma 3616 rekordów (ok. 1,2 mln tokenów), więc nie zmieści się w każdym zapytaniu jak mała baza z ADR-0003. Agenci mają dostawać tylko pasujące przepisy. Test modeli embeddingów na 79 pytaniach i fragmentach umów (`tools/embedding-test`, wyniki w `EWALUACJA-WYNIKI.md`) dał:

| Model | Recall@10 | Recall@15 | MRR |
|---|---|---|---|
| `Qwen3-Embedding-4B` (8-bit) | 0,949 | 0,994 | 0,819 |
| Voyage `voyage-4` | 0,905 | 0,943 | 0,726 |
| OpenAI `text-embedding-3-large` | 0,835 | 0,880 | 0,647 |

Plan zakładał wyszukiwanie hybrydowe (wektory i pełnotekstowe Postgresa, łączone przez RRF). W teście RRF z równymi wagami obniżył recall@10 Qwen3-4B do 0,886, a MRR do 0,589: pełnotekstowe bez polskiej odmiany słów słabo radzi sobie z pytaniami opisowymi. Embedding bazy liczymy raz na RTX 5060, ale embedding pytania serwer liczy przy każdym zapytaniu, a serwer z bazą ma tylko GTX 1060.

## Rozważane opcje

Wyszukiwanie:
1. **Hybrydowe z RRF:** łapie numery i rzadkie słowa, ale w teście pogorszyło wynik, a dobrą wersję blokuje brak polskiego słownika w Postgresie.
2. **Same wektory i narzędzie `pobierz_przepis`:** najlepsza kolejność wyników, ale powołany przepis trafi do kontekstu tylko wtedy, gdy model wywoła narzędzie.
3. **Same wektory, a powołania wykrywa kod przed wyszukiwaniem.**

Model embeddingów:
1. **Voyage `voyage-4` przez API:** prosto (wszystko w .NET), ale słabiej i kolejna zewnętrzna firma dostaje fragmenty umów.
2. **`Qwen3-Embedding` na serwerze z bazą (Ollama):** najlepszy wynik i dane zostają u nas, ale trzeba utrzymać serwis z modelem, a GTX 1060 i procesor liczą wolno (ok. 1,2 s na pytanie na szybkim procesorze).
3. **`Qwen3-Embedding` przez OpenRouter:** ten sam model z API zgodnego z OpenAI, ok. 0,01–0,02 USD za milion tokenów; do wyboru także wersja 8B, która nie mieści się na naszych kartach. Fragmenty umów trafiają do zewnętrznej firmy, jak przy Voyage.

## Decyzja

- **Baza:** Postgres z pgvector na serwerze jednego z członków zespołu (Linux), dostęp przez Tailscale. Bez trybu zapasowego: gdy serwer nie działa, RAG nie działa.
- **Wyszukiwanie (opcja 3):** podobieństwo wektorowe, 15 najlepszych przepisów (`Knowledge:TopK`, do potwierdzenia w ewaluacji całej aplikacji). Przed wyszukiwaniem kod wyrażeniami regularnymi wykrywa w pytaniu lub paragrafie powołania („art. 101¹ KP”, „art. 750 Kodeksu cywilnego”), zamienia je na etykiety i dokłada te przepisy przez `IKnowledgeSource.Find(etykieta)`. Narzędzie `pobierz_przepis` (ADR-0011) zostaje dla czatu, gdy rozmowa zejdzie na przepis spoza wyników. Bez wyszukiwania pełnotekstowego.
- **Model (opcja 3):** `Qwen3-Embedding` przez OpenRouter, wersja 4B albo 8B według pomiaru tym samym skryptem (`qwen3-4b-or`, `qwen3-8b-or`). Aplikacja woła OpenRouter klientem OpenAI z innym adresem (`IEmbeddingGenerator` z Microsoft.Extensions.AI), z `provider.data_collection = "deny"`, czyli tylko u dostawców, którzy nie zbierają danych. Przed pytaniem dodaje tę samą instrukcję co skrypt testowy (`QWEN_QUERY_PREFIX` w `test_embeddings.py`); rekordy bazy bez instrukcji. Klucz w user-secrets.
- Przy każdym rekordzie zapisujemy nazwę modelu. Wektor 4B ma 2560 wymiarów (`halfvec(2560)`), 8B 4096; przy kilku tysiącach rekordów wystarczy przeszukanie bez indeksu (indeks HNSW na `halfvec` obsługuje do 4000 wymiarów).

## Konsekwencje

- **Przed schematem bazy:** zmierzyć 4B i 8B przez OpenRouter (inna precyzja niż testowana lokalnie 8-bit) i wybrać wersję.
- Zmiana miejsca liczenia (OpenRouter, Ollama na serwerze, `voyage-4`) to przeliczenie bazy i inny adres albo `IEmbeddingGenerator`, bez zmian w reszcie aplikacji. Wektory tego samego modelu z różnych miejsc mogą się nieco różnić, więc bazę i pytania liczymy zawsze w tym samym miejscu.
- Fragmenty umów (po anonimizacji z ADR-0007) trafiają do OpenRoutera i jego dostawcy. Jeśli zespół zechce trzymać je u siebie, przenosimy model do Ollamy na serwerze.
- Kolejna zależność od zewnętrznego API: gdy OpenRouter nie działa, wyszukiwanie nie działa.
- Analiza umowy potrzebuje embeddingu każdego paragrafu, więc paragrafy wysyłamy w jednym żądaniu.
- Wyszukiwanie pełnotekstowe możemy dodać później z małą wagą albo z polskim słownikiem, jeśli ewaluacja pokaże braki (wyniki dla różnych wag w `EWALUACJA-WYNIKI.md`).
- Po przyjęciu: ADR-0003 zastąpiony; wyjątek od ADR-0004 dla wyników narzędzi do usunięcia (`TODO(RAG, ADR-0012)` w `Logic/Prompts/`).
