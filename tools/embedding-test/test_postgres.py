"""Ten sam test co test_embeddings.py, ale wyszukiwanie w Postgresie (tabela przepisy z db/schema.sql).

Sprawdza bazę załadowaną przez `dotnet run --project tools/LegAid.KnowledgeBuilder -- zaladuj`: pytania liczy Ollama,
ranking robi pgvector (odległość cosinusowa). Wynik powinien być taki jak `qwen3-4b-ollama` z test_embeddings.py.

Użycie:
    python tools/embedding-test/test_postgres.py

Połączenie z user-secrets LegAid.Api (ConnectionStrings:Knowledge) albo ze zmiennej KNOWLEDGE_DB w tym samym formacie
(Host=...;Port=...;Database=...;Username=...;Password=...). Adres Ollamy w OLLAMA_URL. Wymaga: pip install "psycopg[binary]".
"""

import json
import os
import statistics
import sys
import time
from pathlib import Path

import psycopg

sys.path.insert(0, str(Path(__file__).resolve().parent))
import test_embeddings as te  # noqa: E402

USER_SECRETS_ID = "6b3c8d29-78df-4d74-abc5-2488bf283ea4"  # UserSecretsId w src/LegAid.Api/LegAid.Api.csproj
SPEC = te.MODELS["qwen3-4b-ollama"]


def connection_string():
    value = os.environ.get("KNOWLEDGE_DB")
    if not value:
        secrets = Path(os.environ.get("APPDATA", "")) / "Microsoft" / "UserSecrets" / USER_SECRETS_ID / "secrets.json"
        if not secrets.exists():
            secrets = Path.home() / ".microsoft" / "usersecrets" / USER_SECRETS_ID / "secrets.json"
        value = json.loads(secrets.read_text(encoding="utf-8-sig"))["ConnectionStrings:Knowledge"]
    # Format Npgsql → parametry psycopg.
    names = {"host": "host", "server": "host", "port": "port", "database": "dbname", "username": "user",
             "user id": "user", "password": "password"}
    params = {}
    for part in value.split(";"):
        if "=" in part:
            key, val = part.split("=", 1)
            if key.strip().lower() in names:
                params[names[key.strip().lower()]] = val.strip()
    return params


def main():
    cases = te.load_cases()
    queries = [SPEC.query_prefix + c["query"] for c in cases]
    url, headers, _ = te.ollama_request(SPEC, [])
    embeddings = []
    for q in queries:
        _, _, payload = te.ollama_request(SPEC, [q])
        embeddings.append(te.post_with_retry(url, headers, payload)["embeddings"][0])

    per_case, sql_ms = [], []
    with psycopg.connect(**connection_string()) as conn:
        count, models = conn.execute("SELECT count(*), array_agg(DISTINCT embedding_model) FROM przepisy").fetchone()
        print(f"przepisy: {count} rekordów, model: {', '.join(models or [])}")
        for c, emb in zip(cases, embeddings):
            vector = "[" + ",".join(f"{v:.7g}" for v in emb) + "]"
            t0 = time.perf_counter()
            rows = conn.execute(
                "SELECT label FROM przepisy ORDER BY embedding <=> %s::halfvec LIMIT 100", (vector,)
            ).fetchall()
            sql_ms.append((time.perf_counter() - t0) * 1000)
            ranked = list(dict.fromkeys(label for (label,) in rows))  # części długiego artykułu liczą się raz
            ranks = [ranked.index(e) + 1 if e in ranked else 999 for e in c["expected"]]
            per_case.append({"id": c["id"], "ranks": dict(zip(c["expected"], ranks)), "rr": 1 / min(ranks),
                             **{f"r{k}": sum(r <= k for r in ranks) / len(ranks) for k in (10, 15)}})

    mean = lambda key: sum(p[key] for p in per_case) / len(per_case)  # noqa: E731
    print(f"recall@10 {mean('r10'):.3f}  recall@15 {mean('r15'):.3f}  MRR {mean('rr'):.3f}  "
          f"zapytanie SQL: {statistics.median(sql_ms):.0f} ms (mediana)")
    reference = te.CACHE / "results" / f"{SPEC.key}.json"
    if reference.exists():
        r = json.loads(reference.read_text(encoding="utf-8"))
        print(f"dla porównania {SPEC.key} z plików: recall@10 {r['recall@10']:.3f}  MRR {r['mrr']:.3f}")
    for p in per_case:
        if p["r15"] < 1:
            print(f"  poza top 15: {p['id']}  {p['ranks']}")


if __name__ == "__main__":
    main()
