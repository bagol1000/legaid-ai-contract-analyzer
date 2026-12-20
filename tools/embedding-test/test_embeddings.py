"""Test modeli embeddingów na zestawie tests/LegAid.Eval/retrieval-cases.json (PLAN-BAZA.md, krok 2).

Sama wyszukiwarka: embedding każdego rekordu knowledge/przepisy.jsonl i każdego pytania,
ranking po podobieństwie cosinusowym, recall@10 i MRR; obok wariant hybrydowy (RRF z BM25,
przybliżenie pełnotekstowego Postgresa). Bez LLM i bez Postgresa.

Użycie:
    python tools/embedding-test/test_embeddings.py --list
    python tools/embedding-test/test_embeddings.py openai-3-small
    python tools/embedding-test/test_embeddings.py qwen3-0.6b --cpu-timing
    python tools/embedding-test/test_embeddings.py voyage-4 --slow   # Voyage bez metody płatności
    python tools/embedding-test/test_embeddings.py --summary   # tabela ze wszystkich wyników
    python tools/embedding-test/test_embeddings.py qwen3-4b-ollama   # najpierw: ollama pull qwen3-embedding:4b

Klucze API ze zmiennych środowiskowych: OPENAI_API_KEY, JINA_API_KEY, MISTRAL_API_KEY, VOYAGE_API_KEY,
OPENROUTER_API_KEY. Adres Ollamy w OLLAMA_URL (domyślnie http://127.0.0.1:11434; `localhost` na Windowsie dodaje ok. 2 s do każdego żądania).
Embeddingi bazy trafiają do cache/ obok skryptu (poza repo), więc kolejny przebieg ich nie liczy;
przerwane liczenie przez API wznawia się od ostatniej zapisanej partii.
"""

import os

# Konflikt libiomp5md (torch) z intel-openmp z anacondy; musi być ustawione przed importem torch.
os.environ.setdefault("KMP_DUPLICATE_LIB_OK", "TRUE")

import argparse
import hashlib
import json
import re
import statistics
import sys
import time
from collections import Counter
from dataclasses import dataclass, field, replace
from datetime import datetime
from pathlib import Path

import numpy as np
import requests

ROOT = Path(__file__).resolve().parents[2]
KNOWLEDGE = ROOT / "knowledge" / "przepisy.jsonl"
CASES = ROOT / "tests" / "LegAid.Eval" / "retrieval-cases.json"
CACHE = Path(__file__).resolve().parent / "cache"

# Instrukcja dla modeli Qwen3 (karta modelu zaleca instrukcję po angielsku, dopasowaną do zadania).
QWEN_TASK = "Given a question or a contract clause in Polish, retrieve the Polish legal provisions that apply to it"
QWEN_QUERY_PREFIX = f"Instruct: {QWEN_TASK}\nQuery:"


@dataclass
class ModelSpec:
    key: str
    provider: str  # openai | jina | mistral | voyage | openrouter | ollama | local
    model: str
    query_prefix: str = ""
    doc_prefix: str = ""
    batch_chars: int = 100_000  # budżet znaków na jedno żądanie API
    batch_items: int = 256
    min_interval: float = 0.0  # najmniejszy odstęp między żądaniami API (s)
    batch_size: int = 8  # modele lokalne: rozmiar partii na karcie
    local_kwargs: dict = field(default_factory=dict)
    note: str = ""


MODELS = {
    m.key: m
    for m in [
        ModelSpec("openai-3-small", "openai", "text-embedding-3-small", batch_chars=200_000),
        ModelSpec("openai-3-large", "openai", "text-embedding-3-large", batch_chars=200_000),
        # Jina: osobne zadania (adaptery LoRA) dla zapytań i dokumentów; limit ok. 100k tokenów/min.
        ModelSpec("jina-v3", "jina", "jina-embeddings-v3", batch_chars=60_000, batch_items=128),
        # Mistral: limit tokenów na jedno żądanie jest niski, więc małe partie.
        ModelSpec("mistral-embed", "mistral", "mistral-embed", batch_chars=25_000, batch_items=64),
        ModelSpec("voyage-4", "voyage", "voyage-4", batch_chars=150_000, batch_items=128),
        # Qwen3 przez OpenRouter (pełna precyzja u dostawcy), ta sama instrukcja co lokalnie.
        ModelSpec(
            "qwen3-4b-or",
            "openrouter",
            "qwen/qwen3-embedding-4b",
            query_prefix=QWEN_QUERY_PREFIX,
            batch_chars=100_000,
            batch_items=64,
        ),
        ModelSpec(
            "qwen3-8b-or",
            "openrouter",
            "qwen/qwen3-embedding-8b",
            query_prefix=QWEN_QUERY_PREFIX,
            batch_chars=100_000,
            batch_items=64,
        ),
        # Qwen3 przez Ollamę (GGUF): tak liczyłby serwer z bazą. Adres w OLLAMA_URL (domyślnie lokalnie).
        ModelSpec(
            "qwen3-4b-ollama",
            "ollama",
            "qwen3-embedding:4b",
            query_prefix=QWEN_QUERY_PREFIX,
            batch_chars=40_000,
            batch_items=16,
            note="Ollama, domyślna kwantyzacja",
        ),
        ModelSpec(
            "qwen3-4b-ollama-q8",
            "ollama",
            "qwen3-embedding:4b-q8_0",
            query_prefix=QWEN_QUERY_PREFIX,
            batch_chars=40_000,
            batch_items=16,
            note="Ollama, q8_0",
        ),
        ModelSpec(
            "stella-pl-8k",
            "local",
            "sdadas/stella-pl-retrieval-8k",
            query_prefix="Instruct: Given a web search query, retrieve relevant passages that answer the query.\nQuery: ",
            batch_size=4,
            local_kwargs={"trust_remote_code": True, "bf16": True},
            note="przedrostek s2p_query z karty modelu",
        ),
        ModelSpec(
            "qwen3-0.6b",
            "local",
            "Qwen/Qwen3-Embedding-0.6B",
            query_prefix=QWEN_QUERY_PREFIX,
            batch_size=8,
            local_kwargs={"left_padding": True, "bf16": True},
        ),
        ModelSpec(
            "qwen3-4b-8bit",
            "local",
            "Qwen/Qwen3-Embedding-4B",
            query_prefix=QWEN_QUERY_PREFIX,
            batch_size=2,
            local_kwargs={"left_padding": True, "int8": True},
            note="8-bit (bitsandbytes)",
        ),
    ]
}


# ---------- dane ----------


def load_records():
    with open(KNOWLEDGE, encoding="utf-8") as f:
        records = [json.loads(line) for line in f if line.strip()]
    return records


def doc_text(r):
    """Tekst rekordu do embeddingu: akt i miejsce w akcie (kontekst), potem treść przepisu."""
    where = " > ".join(r["path"])
    head = f"{r['act']}, {where}" if where else r["act"]
    return f"{head}\n{r['text']}"


def load_cases():
    with open(CASES, encoding="utf-8") as f:
        return json.load(f)


# ---------- embeddingi z API ----------


def batches(texts, max_chars, max_items):
    batch, size = [], 0
    for i, t in enumerate(texts):
        if batch and (size + len(t) > max_chars or len(batch) >= max_items):
            yield batch
            batch, size = [], 0
        batch.append(i)
        size += len(t)
    if batch:
        yield batch


def post_with_retry(url, headers, payload, attempts=8):
    delay = 5.0
    for attempt in range(attempts):
        try:
            resp = requests.post(url, headers=headers, json=payload, timeout=180)
        except requests.RequestException as e:
            print(f"    błąd sieci: {e}; ponawiam za {delay:.0f} s", file=sys.stderr)
            time.sleep(delay)
            delay = min(delay * 2, 120)
            continue
        if resp.status_code == 200:
            return resp.json()
        if resp.status_code in (429, 500, 502, 503, 504):
            wait = float(resp.headers.get("Retry-After") or delay)
            print(f"    HTTP {resp.status_code}; ponawiam za {wait:.0f} s", file=sys.stderr)
            time.sleep(wait)
            delay = min(delay * 2, 120)
            continue
        raise RuntimeError(f"HTTP {resp.status_code}: {resp.text[:500]}")
    raise RuntimeError(f"Nie udało się po {attempts} próbach: {url}")


def api_key(name):
    key = os.environ.get(name)
    if not key:
        sys.exit(f"Brak zmiennej środowiskowej {name}.")
    return key


OLLAMA_URL = os.environ.get("OLLAMA_URL", "http://127.0.0.1:11434").rstrip("/")


def ollama_request(spec, chunk):
    """Natywne /api/embed: `truncate: false`, żeby za długi tekst dał błąd zamiast cichego ucięcia,
    i kontekst 8192 tokenów (najdłuższe rekordy mają ok. 1500)."""
    payload = {"model": spec.model, "input": chunk, "truncate": False, "options": {"num_ctx": 8192}}
    return f"{OLLAMA_URL}/api/embed", {}, payload


def ollama_query_timing(spec, queries, n=20):
    """Czas embeddingu jednego pytania przez Ollamę (mediana), tak jak pytałaby aplikacja."""
    times = []
    for q in queries[: n + 2]:
        url, headers, payload = ollama_request(spec, [q])
        t0 = time.perf_counter()
        post_with_retry(url, headers, payload)
        times.append((time.perf_counter() - t0) * 1000)
    return statistics.median(times[2:])


def embed_api(spec, texts, kind, partial_path):
    """kind: 'query' albo 'document'. Postęp zapisuje po każdej partii, więc przerwany przebieg można wznowić."""
    out = [None] * len(texts)
    if partial_path.exists():
        with open(partial_path, encoding="utf-8") as f:
            for line in f:
                row = json.loads(line)
                out[row["i"]] = row["e"]
        print(f"    wznawiam: {sum(e is not None for e in out)}/{len(texts)} już policzone", file=sys.stderr)
    partial_path.parent.mkdir(parents=True, exist_ok=True)
    all_batches = list(batches(texts, spec.batch_chars, spec.batch_items))
    last_request = 0.0
    for n, idx in enumerate(all_batches, 1):
        if all(out[i] is not None for i in idx):
            continue
        wait = spec.min_interval - (time.monotonic() - last_request)
        if wait > 0:
            time.sleep(wait)
        last_request = time.monotonic()
        chunk = [texts[i] for i in idx]
        if spec.provider == "openai":
            url = "https://api.openai.com/v1/embeddings"
            headers = {"Authorization": f"Bearer {api_key('OPENAI_API_KEY')}"}
            payload = {"model": spec.model, "input": chunk}
        elif spec.provider == "jina":
            url = "https://api.jina.ai/v1/embeddings"
            headers = {"Authorization": f"Bearer {api_key('JINA_API_KEY')}"}
            task = "retrieval.query" if kind == "query" else "retrieval.passage"
            payload = {"model": spec.model, "task": task, "input": chunk}
        elif spec.provider == "mistral":
            url = "https://api.mistral.ai/v1/embeddings"
            headers = {"Authorization": f"Bearer {api_key('MISTRAL_API_KEY')}"}
            payload = {"model": spec.model, "input": chunk}
        elif spec.provider == "openrouter":
            url = "https://openrouter.ai/api/v1/embeddings"
            headers = {"Authorization": f"Bearer {api_key('OPENROUTER_API_KEY')}"}
            # Tylko dostawcy, którzy nie zbierają danych z zapytań.
            payload = {"model": spec.model, "input": chunk, "provider": {"data_collection": "deny"}}
        elif spec.provider == "voyage":
            url = "https://api.voyageai.com/v1/embeddings"
            headers = {"Authorization": f"Bearer {api_key('VOYAGE_API_KEY')}"}
            payload = {"model": spec.model, "input": chunk, "input_type": kind}
        elif spec.provider == "ollama":
            url, headers, payload = ollama_request(spec, chunk)
        else:
            raise ValueError(spec.provider)
        data = post_with_retry(url, headers, payload)
        if spec.provider == "ollama":
            items = [{"embedding": e} for e in data["embeddings"]]
        else:
            items = sorted(data["data"], key=lambda d: d["index"])
        with open(partial_path, "a", encoding="utf-8") as f:
            for i, item in zip(idx, items):
                out[i] = item["embedding"]
                f.write(json.dumps({"i": i, "e": item["embedding"]}) + "\n")
        if len(all_batches) > 1:
            print(f"    partia {n}/{len(all_batches)}", file=sys.stderr)
    return np.asarray(out, dtype=np.float32)


# ---------- modele lokalne ----------


def load_local(spec, device):
    import torch
    from sentence_transformers import SentenceTransformer

    kw = spec.local_kwargs
    model_kwargs, processor_kwargs = {}, {}
    if kw.get("left_padding"):
        processor_kwargs["padding_side"] = "left"
    if device == "cuda":
        if kw.get("int8"):
            from transformers import BitsAndBytesConfig

            model_kwargs["quantization_config"] = BitsAndBytesConfig(load_in_8bit=True)
            model_kwargs["device_map"] = "cuda"
        elif kw.get("bf16"):
            model_kwargs["dtype"] = torch.bfloat16
    else:
        # float32 na CPU: serwer może nie mieć sprzętowego bf16.
        model_kwargs["dtype"] = torch.float32
    model = SentenceTransformer(
        spec.model,
        device=None if kw.get("int8") and device == "cuda" else device,
        trust_remote_code=kw.get("trust_remote_code", False),
        model_kwargs=model_kwargs,
        processor_kwargs=processor_kwargs,
    )
    return model


def embed_local(model, spec, texts):
    return model.encode(
        texts,
        batch_size=spec.batch_size,
        normalize_embeddings=True,
        show_progress_bar=len(texts) > 100,
        convert_to_numpy=True,
    ).astype(np.float32)


def cpu_query_timing(spec, queries, n=20):
    """Czas embeddingu jednego pytania na procesorze (tak liczyłby serwer bez karty)."""
    import torch

    print(f"  pomiar na CPU ({torch.get_num_threads()} wątków)...", file=sys.stderr)
    model = load_local(spec, "cpu")
    for q in queries[:2]:
        model.encode([q], normalize_embeddings=True)
    times = []
    for q in queries[:n]:
        t0 = time.perf_counter()
        model.encode([q], normalize_embeddings=True)
        times.append((time.perf_counter() - t0) * 1000)
    del model
    return statistics.median(times)


# ---------- cache ----------


def cache_path(spec, kind, texts):
    h = hashlib.sha256()
    h.update(spec.model.encode())
    h.update((spec.query_prefix if kind == "query" else spec.doc_prefix).encode())
    for t in texts:
        h.update(t.encode())
        h.update(b"\0")
    return CACHE / spec.key / f"{kind}-{h.hexdigest()[:16]}.npy"


def embed_cached(spec, texts, kind, local_model_getter):
    prefix = spec.query_prefix if kind == "query" else spec.doc_prefix
    path = cache_path(spec, kind, texts)
    if path.exists():
        print(f"  {kind}: z cache ({path.name})", file=sys.stderr)
        return np.load(path), None
    print(f"  {kind}: liczę {len(texts)} embeddingów...", file=sys.stderr)
    full = [prefix + t for t in texts]
    t0 = time.perf_counter()
    if spec.provider == "local":
        emb = embed_local(local_model_getter(), spec, full)
    else:
        partial = path.with_suffix(".partial.jsonl")
        emb = embed_api(spec, full, kind, partial)
    elapsed = time.perf_counter() - t0
    path.parent.mkdir(parents=True, exist_ok=True)
    np.save(path, emb)
    if spec.provider != "local":
        partial.unlink(missing_ok=True)
    return emb, elapsed


# ---------- metryki ----------


def rank_labels(scores, labels):
    """Etykiety od najlepszej; rekordy wieloczęściowe (ta sama etykieta) liczą się raz."""
    order = np.argsort(-scores)
    seen, ranked = set(), []
    for i in order:
        lab = labels[i]
        if lab not in seen:
            seen.add(lab)
            ranked.append(lab)
    return ranked


def cosine(doc_emb, query_emb):
    doc_emb = doc_emb / np.linalg.norm(doc_emb, axis=1, keepdims=True)
    query_emb = query_emb / np.linalg.norm(query_emb, axis=1, keepdims=True)
    return query_emb @ doc_emb.T


TOKEN = re.compile(r"\w+")


def bm25(docs, queries, k1=1.2, b=0.75):
    """Przybliżenie wyszukiwania pełnotekstowego Postgresa z konfiguracją `simple`:
    słowa małymi literami bez odmiany, zapytanie jako OR wszystkich słów, ranking BM25."""
    doc_tokens = [TOKEN.findall(d.lower()) for d in docs]
    n = len(doc_tokens)
    avg_len = sum(map(len, doc_tokens)) / n
    df = Counter()
    for toks in doc_tokens:
        df.update(set(toks))
    tfs = [Counter(toks) for toks in doc_tokens]
    lens = np.array([len(t) for t in doc_tokens], dtype=np.float32)
    scores = np.zeros((len(queries), n), dtype=np.float32)
    for qi, q in enumerate(queries):
        for term in set(TOKEN.findall(q.lower())):
            if term not in df:
                continue
            idf = np.log(1 + (n - df[term] + 0.5) / (df[term] + 0.5))
            tf = np.array([t.get(term, 0) for t in tfs], dtype=np.float32)
            scores[qi] += idf * tf * (k1 + 1) / (tf + k1 * (1 - b + b * lens / avg_len))
    return scores


def rrf(vector_scores, text_scores, k=60, depth=50):
    """RRF jak w planowanym zapytaniu: po `depth` najlepszych z każdej listy, suma 1/(k + miejsce).
    Rekordy spoza obu list zostają na końcu w kolejności podobieństwa wektorowego."""
    fused = np.zeros_like(vector_scores)
    for qi in range(vector_scores.shape[0]):
        for scores, is_text in ((vector_scores[qi], False), (text_scores[qi], True)):
            top = np.argsort(-scores)[:depth]
            if is_text:
                top = top[scores[top] > 0]  # pełnotekstowe zwraca tylko rekordy z którymś słowem
            fused[qi, top] += 1.0 / (k + np.arange(1, len(top) + 1))
        fused[qi] += 1e-6 * vector_scores[qi]
    return fused


def evaluate(sims, labels, cases):
    per_case = []
    for c, scores in zip(cases, sims):
        ranked = rank_labels(scores, labels)
        pos = {lab: i + 1 for i, lab in enumerate(ranked)}
        ranks = [pos[e] for e in c["expected"]]
        per_case.append(
            {
                "id": c["id"],
                "type": c["type"],
                "ranks": dict(zip(c["expected"], ranks)),
                "recall@5": sum(r <= 5 for r in ranks) / len(ranks),
                "recall@10": sum(r <= 10 for r in ranks) / len(ranks),
                "recall@20": sum(r <= 20 for r in ranks) / len(ranks),
                "rr": 1.0 / min(ranks),
                "top3": ranked[:3],
            }
        )
    return per_case


def summarize(per_case):
    def mean(key, rows):
        return sum(r[key] for r in rows) / len(rows) if rows else float("nan")

    out = {k: mean(k, per_case) for k in ("recall@5", "recall@10", "recall@20")}
    out["mrr"] = mean("rr", per_case)
    out["by_type"] = {}
    for t in sorted({r["type"] for r in per_case}):
        rows = [r for r in per_case if r["type"] == t]
        out["by_type"][t] = {"n": len(rows), "recall@10": mean("recall@10", rows), "mrr": mean("rr", rows)}
    return out


# ---------- główny przebieg ----------


def run(spec, cpu_timing):
    records = load_records()
    cases = load_cases()
    labels = [r["label"] for r in records]
    docs = [doc_text(r) for r in records]
    queries = [c["query"] for c in cases]

    print(f"== {spec.key} ({spec.model})", file=sys.stderr)
    model_holder = {}

    def get_model():
        if "m" not in model_holder:
            model_holder["m"] = load_local(spec, "cuda")
        return model_holder["m"]

    doc_emb, doc_time = embed_cached(spec, docs, "document", get_model)
    query_emb, query_time = embed_cached(spec, queries, "query", get_model)
    model_holder.clear()

    vector = cosine(doc_emb, query_emb)
    per_case = evaluate(vector, labels, cases)
    summary = summarize(per_case)
    hybrid_per_case = evaluate(rrf(vector, bm25(docs, queries)), labels, cases)
    result = {
        "model": spec.key,
        "model_id": spec.model,
        "dim": int(doc_emb.shape[1]),
        "date": datetime.now().isoformat(timespec="seconds"),
        "records": len(records),
        "cases": len(cases),
        "doc_embedding_seconds": doc_time,
        "query_embedding_seconds": query_time,
        "note": spec.note,
        **summary,
        "hybrid": summarize(hybrid_per_case),
        "per_case": per_case,
        "hybrid_per_case": hybrid_per_case,
    }
    if cpu_timing and spec.provider == "local":
        import gc

        import torch

        gc.collect()
        torch.cuda.empty_cache()
        result["cpu_query_ms"] = cpu_query_timing(spec, [spec.query_prefix + q for q in queries])
    if spec.provider == "ollama":
        result["ollama_url"] = OLLAMA_URL
        result["ollama_query_ms"] = ollama_query_timing(spec, [spec.query_prefix + q for q in queries])

    res_dir = CACHE / "results"
    res_dir.mkdir(parents=True, exist_ok=True)
    previous = res_dir / f"{spec.key}.json"
    if "cpu_query_ms" not in result and previous.exists():
        # Przebieg bez --cpu-timing zachowuje wcześniejszy pomiar czasu.
        old = json.loads(previous.read_text(encoding="utf-8"))
        if "cpu_query_ms" in old:
            result["cpu_query_ms"] = old["cpu_query_ms"]
    (res_dir / f"{spec.key}.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    print_result(result)
    return result


def print_result(r):
    print(f"\n{r['model']} ({r['model_id']}, {r['dim']} wym.)")
    print(
        f"  recall@5 {r['recall@5']:.3f}  recall@10 {r['recall@10']:.3f}  "
        f"recall@20 {r['recall@20']:.3f}  MRR {r['mrr']:.3f}"
    )
    for t, s in r["by_type"].items():
        print(f"  {t:10s} n={s['n']:3d}  recall@10 {s['recall@10']:.3f}  MRR {s['mrr']:.3f}")
    if r.get("cpu_query_ms") is not None:
        print(f"  jedno pytanie na CPU: {r['cpu_query_ms']:.0f} ms (mediana)")
    if r.get("ollama_query_ms") is not None:
        print(f"  jedno pytanie przez Ollamę ({r['ollama_url']}): {r['ollama_query_ms']:.0f} ms (mediana)")
    print_misses(r["per_case"])
    h = r["hybrid"]
    print(f"  hybrydowo (RRF z BM25): recall@10 {h['recall@10']:.3f}  recall@20 {h['recall@20']:.3f}  MRR {h['mrr']:.3f}")
    print_misses(r["hybrid_per_case"])


def print_misses(per_case):
    misses = [c for c in per_case if c["recall@10"] < 1]
    print(f"  poza top 10 ({len(misses)}):")
    for c in misses:
        ranks = ", ".join(f"{k}: {v}" for k, v in c["ranks"].items())
        print(f"    {c['id']}  [{ranks}]  top3: {', '.join(c['top3'])}")


def print_summary():
    """Tabela ze wszystkich zapisanych wyników (cache/results), plus samo BM25."""
    records = load_records()
    cases = load_cases()
    text_only = summarize(evaluate(bm25([doc_text(r) for r in records], [c["query"] for c in cases]),
                                   [r["label"] for r in records], cases))
    rows = []
    for f in sorted((CACHE / "results").glob("*.json")):
        r = json.loads(f.read_text(encoding="utf-8"))
        if "hybrid" in r:
            rows.append(r)
    rows.sort(key=lambda r: -r["hybrid"]["recall@10"])
    print("| Model | Wymiar | Recall@10 | MRR | Hybrydowo: recall@10 | Hybrydowo: MRR | Jedno pytanie na CPU |")
    print("|---|---|---|---|---|---|---|")
    for r in rows:
        if r.get("cpu_query_ms"):
            cpu = f"ok. {r['cpu_query_ms']:.0f} ms"
        elif r.get("ollama_query_ms"):
            cpu = f"Ollama: ok. {r['ollama_query_ms']:.0f} ms"
        else:
            cpu = "API"
        print(f"| `{r['model_id']}` | {r['dim']} | {r['recall@10']:.3f} | {r['mrr']:.3f} | "
              f"{r['hybrid']['recall@10']:.3f} | {r['hybrid']['mrr']:.3f} | {cpu} |")
    print(f"| samo BM25 | – | {text_only['recall@10']:.3f} | {text_only['mrr']:.3f} | – | – | – |")


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("models", nargs="*", help="klucze modeli (patrz --list)")
    p.add_argument("--list", action="store_true", help="wypisz dostępne modele")
    p.add_argument("--summary", action="store_true", help="tabela ze wszystkich zapisanych wyników")
    p.add_argument(
        "--slow",
        action="store_true",
        help="małe partie i minuta odstępu (Voyage bez metody płatności: 10 tys. tokenów/min)",
    )
    p.add_argument("--cpu-timing", action="store_true", help="modele lokalne: zmierz czas jednego pytania na CPU")
    args = p.parse_args()

    if args.summary:
        print_summary()
        return
    if args.list or not args.models:
        for m in MODELS.values():
            print(f"{m.key:16s} {m.provider:8s} {m.model}")
        return
    unknown = [k for k in args.models if k not in MODELS]
    if unknown:
        sys.exit(f"Nieznane modele: {', '.join(unknown)}. Lista: --list")
    for k in args.models:
        spec = MODELS[k]
        if args.slow:
            # ok. 2,8 znaku na token: 25 tys. znaków to ok. 9 tys. tokenów na żądanie.
            spec = replace(spec, batch_chars=25_000, min_interval=62.0)
        run(spec, args.cpu_timing)


if __name__ == "__main__":
    main()
