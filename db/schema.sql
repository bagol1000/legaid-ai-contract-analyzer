-- Baza przepisów z embeddingami (ADR-0012). Uruchamia ją narzędzie ładujące przed każdym ładowaniem
-- (dotnet run --project tools/LegAid.KnowledgeBuilder -- zaladuj), więc ponowne uruchomienie niczego nie zmienia.
-- pgvector co najmniej 0.7 (typ halfvec).

CREATE EXTENSION IF NOT EXISTS vector;

-- Policzone wektory według skrótu z nazwy modelu i tekstu. Narzędzie zapisuje je po każdej paczce, więc przerwane
-- ładowanie wznawia się od miejsca przerwania, a przebudowa bazy liczy tylko zmienione rekordy.
CREATE TABLE IF NOT EXISTS embeddingi (
    embedding_hash  text PRIMARY KEY,
    embedding_model text NOT NULL,
    embedding       halfvec(2560) NOT NULL
);

-- Jeden wiersz knowledge/przepisy.jsonl. Etykieta z częścią nie jest unikalna (artykuł w dwóch brzmieniach
-- ma dwa rekordy z tą samą etykietą), więc kluczem jest numer wiersza w pliku; kolejność wierszy to kolejność w akcie.
CREATE TABLE IF NOT EXISTS przepisy (
    nr                  integer PRIMARY KEY,
    label               text NOT NULL,
    act                 text NOT NULL,
    path                text[] NOT NULL,
    text                text NOT NULL,
    source              text NOT NULL,
    changes_not_in_text text[] NOT NULL,
    part                integer NOT NULL,
    parts               integer NOT NULL,
    category            text,
    -- Wektory różnych modeli są nieporównywalne, więc przy każdym rekordzie nazwa modelu.
    embedding_model     text NOT NULL,
    -- SHA-256 z nazwy modelu i tekstu wysłanego do embeddingu: przy przebudowie liczymy tylko rekordy ze zmienionym skrótem.
    embedding_hash      text NOT NULL,
    embedding           halfvec(2560) NOT NULL
);

-- Find(etykieta) i zawężanie do rodzaju umowy. Wektorów bez indeksu: przy kilku tysiącach rekordów przeszukanie całości wystarcza.
CREATE INDEX IF NOT EXISTS przepisy_label ON przepisy (label);
CREATE INDEX IF NOT EXISTS przepisy_category ON przepisy (category);
