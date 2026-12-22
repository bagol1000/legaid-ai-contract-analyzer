# Serwer z bazą przepisów

Debian z GTX 1060 (6 GB), dostęp tylko przez Tailscale. Działają na nim Ollama z modelem embeddingów i Postgres z pgvector (ADR-0012). Żaden z tych portów nie może być widoczny z internetu: Ollama nie ma haseł.

## 1. Ollama

1. Sterownik NVIDIA: `nvidia-smi` musi pokazywać kartę.
2. Instalacja: `curl -fsSL https://ollama.com/install.sh | sh` (zakłada usługę systemd `ollama`).
3. Model, dokładnie ta wersja (bazę i pytania liczymy tym samym modelem): `ollama pull qwen3-embedding:4b`.
4. Nasłuch w sieci i model stale w pamięci: `sudo systemctl edit ollama`, wpisać
   ```
   [Service]
   Environment="OLLAMA_HOST=0.0.0.0:11434"
   Environment="OLLAMA_KEEP_ALIVE=-1"
   Environment="OLLAMA_CONTEXT_LENGTH=8192"
   ```
   potem `sudo systemctl restart ollama`.
5. Zapora: port 11434 tylko z Tailscale, np. `sudo ufw allow in on tailscale0 to any port 11434` i brak innych reguł dla tego portu.
6. Sprawdzenie na serwerze: wysłać jedno zapytanie (punkt 3 niżej), potem `ollama ps`: w kolumnie PROCESSOR ma być `100% GPU`.

## 2. Postgres z pgvector

Potrzebny pgvector co najmniej 0.7 (typ `halfvec`). Najprościej z repozytorium PGDG (apt.postgresql.org, instrukcja na postgresql.org/download/linux/debian):

1. `sudo apt install postgresql-17 postgresql-17-pgvector`
2. Baza i użytkownik aplikacji (`sudo -u postgres psql`):
   ```sql
   CREATE USER legaid WITH PASSWORD '...';
   CREATE DATABASE legaid OWNER legaid;
   \c legaid
   CREATE EXTENSION vector;
   ```
3. Nasłuch: w `postgresql.conf` `listen_addresses = '*'`, w `pg_hba.conf` linia `host legaid legaid 100.64.0.0/10 scram-sha-256` (adresy Tailscale), restart Postgresa.
4. Zapora: `sudo ufw allow in on tailscale0 to any port 5432`.

Przy Postgresie w Dockerze (obraz `pgvector/pgvector:pg17`) uwaga: Docker omija `ufw`, więc port trzeba wystawić tylko na adresie Tailscale (`-p 100.x.y.z:5432:5432`).

Hasło przekazać zespołowi poza repo; w aplikacji trafia do user-secrets.

## 3. Sprawdzenie z innego komputera w Tailscale

```
curl http://<adres-tailscale>:11434/api/embed -d '{"model":"qwen3-embedding:4b","input":["test"]}'
psql "host=<adres-tailscale> dbname=legaid user=legaid" -c "select extversion from pg_extension where extname='vector'"
```

Pierwsze ma zwrócić wektor (2560 liczb), drugie wersję pgvector.

## 4. Aplikacja

Dane połączenia i adres Ollamy w user-secrets (wspólne dla `LegAid.Api` i narzędzia ładującego bazę):

```
dotnet user-secrets set ConnectionStrings:Knowledge "Host=<adres-tailscale>;Database=legaid;Username=legaid;Password=..." --project src/LegAid.Api
dotnet user-secrets set Embeddings:OllamaUrl "http://<adres-tailscale>:11434" --project src/LegAid.Api
```

Duża baza w API: `Knowledge:Source` = `Postgres` (w `appsettings.json` albo `$env:Knowledge__Source = "Postgres"`). Przy starcie log pokazuje liczbę przepisów i model; inny model niż `Embeddings:Model` zatrzymuje aplikację. W trybie Development `GET /api/knowledge/search?q=…` pokazuje przepisy, które dostałby agent. Testy na tej bazie: `dotnet test tests/LegAid.Api.Tests --filter Category=Postgres` (bez user-secrets albo VPN są pomijane).

GTX 1060 liczy ok. 285 tokenów na sekundę: krótkie pytanie ok. 0,25 s, 8000 znaków ok. 8,5 s.
