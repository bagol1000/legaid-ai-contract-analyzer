# Demo

## Przed zajęciami

Klucz OpenAI ustawiamy raz (w `src\LegAid.Api`):

```powershell
dotnet user-secrets set "OpenAI:ApiKey" "sk-..."
```

Albo tylko na bieżące okno: `$env:OpenAI__ApiKey = "sk-..."`.

Przepisy są w bazie na serwerze zespołu: potrzebny Tailscale i user-secrets z danymi połączenia i adresem Ollamy (`SERWER.md`, sekcja 4). Bez serwera: `$env:Knowledge__Source = "File"` (mała baza z pliku).

## Na zajęciach

1. Okno 1, serwer:

   ```powershell
   cd src\LegAid.Api
   dotnet run
   ```

   Czekamy na `Now listening on: http://localhost:5080`. Wyżej powinno być `Baza wiedzy: Postgres, 3616 przepisów, model qwen3-embedding:4b` (z małą bazą: `Baza wiedzy: plik, wczytano 22 przepisów`).

2. W przeglądarce otwieramy `http://localhost:5080`. Nad polem wpisywania są przyciski z pytaniami z listy niżej: kliknięcie wpisuje tekst, a wysyłamy go klawiszem Enter albo przyciskiem „Wyślij”. Czat pamięta rozmowę, więc po umowie najmu działa dopytanie „a co z § 7?” (też jest na przycisku). Odświeżenie strony zaczyna nową rozmowę.

   Bez przeglądarki: w drugim oknie PowerShella wklejamy komendy z listy niżej. Każda z nich to osobne pytanie, bez pamięci rozmowy.

3. Po każdej odpowiedzi pokazujemy powołane przepisy, np. `[KP art. 153]`: najechanie pokazuje ich treść. Przepis wyróżniony przerywanym podkreśleniem to taki, którego agent nie dostał (mógł go podać z pamięci).

4. Na koniec pokazujemy kod (lista na dole).

W czacie odpowiedź pojawia się na bieżąco, w miarę jak model ją pisze. Komendy z PowerShella zwracają ją w całości, po kilkunastu sekundach.

## Zapytania

### 1. Urlop w pierwszej pracy

Szef nie ma racji: urlop narasta co miesiąc po 1/12 (art. 153 KP), a roczny wymiar to 20 albo 26 dni (art. 154 KP).

```powershell
(Invoke-RestMethod http://localhost:5080/api/agent/ask -Method Post -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes('{"message":"Zaczynam pierwszą pracę i szef mówi, że w pierwszym roku urlop mi się nie należy. Czy to prawda?"}')) -TimeoutSec 120).answer
```

### 2. Umowa najmu

Kary umownej nie można zastrzec za spóźnienie z zapłatą, tylko za zobowiązania niepieniężne (art. 483 KC). Kaucja musi wrócić do najemcy (art. 6 ustawy o lokatorach), a wynajmujący może wypowiedzieć umowę tylko z powodów z ustawy (art. 11).

```powershell
(Invoke-RestMethod http://localhost:5080/api/agent/ask -Method Post -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes('{"message":"Mam podpisać umowę najmu mieszkania i niepokoją mnie te zapisy: § 5. Za każdy dzień spóźnienia z czynszem najemca płaci 1000 zł kary umownej. § 6. Wynajmujący może wypowiedzieć umowę w każdym czasie. § 7. Kaucja nie podlega zwrotowi. Podpisywać?"}')) -TimeoutSec 120).answer
```

### 3. Kaucja po wyprowadzce

Właściciel ma miesiąc na zwrot kaucji (art. 6 ustawy o lokatorach), więc już jest spóźniony.

```powershell
(Invoke-RestMethod http://localhost:5080/api/agent/ask -Method Post -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes('{"message":"Wyprowadziłem się z wynajmowanego mieszkania dwa miesiące temu, a właściciel dalej nie oddał mi kaucji. Może ją tak po prostu zatrzymać?"}')) -TimeoutSec 120).answer
```

### 4. Regulamin siłowni

Wszystkie trzy zapisy są w katalogu klauzul niedozwolonych (art. 385³ KC).

```powershell
(Invoke-RestMethod http://localhost:5080/api/agent/ask -Method Post -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes('{"message":"Zapisałem się na siłownię i w regulaminie jest: § 4. Klub może w każdym czasie zmienić cenę karnetu. § 7. Klubowicz nie może wypowiedzieć umowy przed upływem 24 miesięcy. § 9. Spory rozstrzyga sąd właściwy dla siedziby Klubu. Czy to w ogóle jest legalne?"}')) -TimeoutSec 120).answer
```

### 5. Wezwanie do zapłaty

Sama faktura z 2021 r. nie przesądza o przedawnieniu, bo termin zależy od rodzaju należności: 2 lata przy sprzedaży w ramach działalności (art. 554 KC), a poza tym 3 albo 6 lat (art. 118 KC). Po przedawnieniu nie można domagać się zapłaty od konsumenta (art. 117 § 2¹ KC).

```powershell
(Invoke-RestMethod http://localhost:5080/api/agent/ask -Method Post -ContentType "application/json; charset=utf-8" -Body ([Text.Encoding]::UTF8.GetBytes('{"message":"Przyszedł do mnie list: Wzywamy do zapłaty 2 340 zł z faktury nr 14/2021 w terminie 7 dni, inaczej sprawa trafi do sądu. Nawet nie pamiętam, za co to było. Muszę płacić?"}')) -TimeoutSec 120).answer
```

### 6. Pusta wiadomość

Błąd 400, zapytanie nawet nie trafia do modelu. Tylko z PowerShella, bo czat w ogóle nie wysyła pustej wiadomości.

```powershell
Invoke-RestMethod http://localhost:5080/api/agent/ask -Method Post -ContentType "application/json" -Body '{"message":""}'
```

Te same zapytania są w `src/LegAid.Api/LegAid.Api.http`, można je też puszczać z VS / Ridera.

### 7. Analiza umowy z pliku

W czacie klikamy spinacz albo przeciągamy `samples/umowa-najmu.pdf` (albo `.docx`) na stronę. Plik pojawia się nad polem tekstowym; można dopisać pytanie, np. „Czy mogę to podpisać?”, i wysyłamy. Czat pokazuje kolejne etapy, a po około minucie raport. Najpierw pokazujemy linię „Przed analizą ukryto…” i znaczniki [OSOBA_1] w streszczeniu: do modelu nie trafiły żadne dane osobowe. Potem ryzyka: kara umowna za czynsz (art. 483 KC), bezzwrotna kaucja (art. 6) i wypowiedzenie w każdym czasie (art. 11 ustawy o lokatorach). Jeśli dopisaliśmy pytanie, pod raportem pojawia się odpowiedź na nie. Najechanie myszką (albo kliknięcie) na etykietę przepisu w odpowiedzi pokazuje jego treść z bazy. Na koniec dopytujemy „a co z § 8?”.

## Testy i ewaluacja

Testy jednostkowe i całego API z udawanym modelem, bez sieci i kosztów:

```powershell
dotnet test tests\LegAid.Api.Tests
```

Ewaluacja na prawdziwym modelu (kilka groszy, ok. 3 minuty), przy działającym serwerze w drugim oknie. Serwer uruchamiamy ze stałą datą, bo przypadek „Mobbing – nowe brzmienie” sprawdza, czy model bierze brzmienie KP art. 94³ od 5 listopada 2026 r. i wspomina o zmianie, a o zmianie mówi tylko przez 6 miesięcy:

```powershell
# okno 1, serwer
cd src\LegAid.Api; dotnet run -- --Clock:Today=2026-12-08
# okno 2, ewaluacja, z katalogu repozytorium
dotnet run --project tests\LegAid.Eval
```

Wypisuje dla każdego pytania i umowy, które przepisy zostały powołane, czy padła oczekiwana fraza, czy każda powołana etykieta istnieje w bazie i czy w raporcie nie ma danych osobowych. Wyniki zapisujemy w `EWALUACJA-WYNIKI.md`. Z datą sprzed 5 listopada 2026 r. (np. `--Clock:Today=2026-11-01`) można ręcznie sprawdzić, że model bierze stare brzmienie.

## Kod do pokazania

Ścieżki względem `src/LegAid.Api`, po kolei według warstw (opis w `ARCHITEKTURA.md`):

- `wwwroot/index.html`: czat, cały w jednym pliku; historię rozmowy trzyma przeglądarka
- `Presentation/Endpoints/AgentEndpoints.cs`: endpoint i walidacja żądania
- `Logic/ContractAnalysis/ContractAnalyzer.cs`: orkiestrator analizy umowy, a obok trzej agenci
- `Infrastructure/Anonymization/RegexAnonymizer.cs`: usuwanie danych osobowych
- `Logic/LegalAgent.cs`: dokleja bazę przepisów do rozmowy, woła model
- `Logic/Prompts/LegalAgentPrompts.cs`: prompt
- `Abstractions/IKnowledgeSource.cs`: interfejs źródła przepisów, z którego korzysta agent
- `Infrastructure/Knowledge/FileKnowledgeSource.cs`: wczytuje przepisy z pliku i dzieli je na artykuły
- `Infrastructure/Knowledge/przepisy.txt`: baza, 21 artykułów wyciętych z KC, KP i dwóch ustaw (KP art. 94³ w dwóch brzmieniach z datami)
- `Program.cs`: skleja warstwy, rejestruje `IChatClient` (OpenAI) i bazę wiedzy, klucz spoza repo

## Jak coś nie działa

- Serwer nie wstaje: brak klucza, komunikat mówi, co ustawić.
- Zapytanie zwraca 500: przyczyna jest w oknie 1 (zły klucz, brak środków na koncie OpenAI).
- Baza wiedzy przeszkadza: w `appsettings.json` ustawiamy `"Knowledge": { "Enabled": false }` i restartujemy serwer. Agent odpowiada wtedy tylko z wiedzy modelu.
