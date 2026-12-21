# Architektura

Kod w `src/LegAid.Api` jest podzielony na warstwy. Każda ma swój folder, a namespace odpowiada folderowi. Wszystko jest w jednym projekcie, bo przy tej wielkości osobne projekty nic by nie dały. Reguły zależności pilnujemy sami.

Uzasadnienia decyzji, także tej o podziale na warstwy (ADR-0005), są w [`adr/`](adr/README.md).

```
src/LegAid.Api/
├── Model/                 czym system operuje
│   ├── ChatTurn.cs            wiadomość rozmowy (rola jako enum)
│   ├── ContractReport.cs      raport ryzyk, zapis umowy, postęp analizy
│   ├── KnowledgeFragment.cs   jeden artykuł z bazy albo część długiego artykułu
│   ├── KnowledgeLabel.cs      etykieta przepisu bez paragrafu i punktu („KC art. 484 § 2” → „KC art. 484”)
│   ├── LegalAgentAnswer.cs    odpowiedź agenta
│   └── PersonalData.cs        rodzaje danych osobowych, wynik anonimizacji
├── Abstractions/          czego logika potrzebuje, bez „jak”
│   ├── IAnonymizer.cs         usuwanie danych osobowych
│   ├── IDocumentTextExtractor.cs  tekst z PDF i DOCX
│   ├── IKnowledgeSource.cs    źródło przepisów: GetAll (tylko plik), FindAsync, FindManyAsync, SearchAsync
│   └── ILegalAgent.cs
├── Logic/                 co system robi
│   ├── AgentMessages.cs       wspólny początek rozmowy agentów: instrukcje, reguły ze stałym rdzeniem, przepisy dobrane do sprawy, data
│   ├── LegalAgent.cs          agent czatu
│   ├── KnowledgeOptions.cs    baza: włączona, źródło (File albo Postgres), TopK, MaxCitations
│   ├── Knowledge/             przepisy dla zapytania (ADR-0012)
│   │   ├── CitationDetector.cs    powołania w tekście („art. 101¹ KP”) → etykiety z bazy
│   │   ├── ActNames.cs            nazwy aktów z acts.json w zapisach z umów („Kodeksu pracy”, „ustawy o …”)
│   │   ├── KnowledgeSelector.cs   stały rdzeń + powołane + wyszukane, bez duplikatów (czat, paragrafy umowy, weryfikator)
│   │   └── CitationCheck.cs       etykiety w odpowiedzi, których agent nie dostał (do oznaczenia)
│   ├── ClockOptions.cs        stała „dzisiejsza” data dla ewaluacji i pokazu (Clock:Today)
│   ├── PolishFormat.cs        daty, lata i kwoty po polsku
│   ├── Tools/                 obliczenia dla modelu (ADR-0011): LegalCalculations, LegalTools, MinimumWageOptions
│   ├── ContractAnalysis/      analiza umowy przez kilku agentów
│   │   ├── ContractAnalyzer.cs    orkiestrator
│   │   ├── ContractAnalystAgent.cs, ClauseReviewerAgent.cs, ReportVerifierAgent.cs
│   │   ├── ClauseSplitter.cs      podział na paragrafy
│   │   └── RiskList.cs            format odpowiedzi agentów (JSON)
│   └── Prompts/               LegalAgentPrompts.cs, ContractAnalysisPrompts.cs
├── Infrastructure/        jak to technicznie zrobić
│   ├── OpenAIOptions.cs       klucz i model OpenAI
│   ├── Anonymization/         RegexAnonymizer.cs, PolishFirstNames.cs
│   ├── Documents/             DocumentTextExtractor.cs (PdfPig, OpenXml)
│   └── Knowledge/
│       ├── FileKnowledgeSource.cs   IKnowledgeSource z pliku (mała baza, ADR-0003)
│       ├── KnowledgeFileParser.cs   format przepisy.txt -> artykuły
│       ├── przepisy.txt
│       ├── PostgresKnowledgeSource.cs  IKnowledgeSource z Postgresa z pgvector (duża baza, ADR-0012)
│       ├── OllamaEmbeddingGenerator.cs, EmbeddingOptions.cs  wektor pytania z Ollamy na serwerze
│       └── QueryChunks.cs, SearchRanking.cs  dzielenie długiego zapytania i ranking wyników
├── Presentation/          jak świat rozmawia z systemem
│   └── Endpoints/
│       ├── AgentEndpoints.cs      czat: /api/agent/ask i /ask/stream
│       ├── ContractEndpoints.cs   POST /api/contract/analyze
│       ├── KnowledgeEndpoints.cs  GET /api/knowledge?label=…: podgląd przepisu w czacie;
│       │                          GET /api/knowledge/search?q=… (tylko Development): co dostałby agent
│       ├── ServerSentEventStream.cs  wspólne strumieniowanie SSE
│       └── AgentDtos.cs, ContractDtos.cs  kształt JSON-a w API
├── wwwroot/index.html     czat z raportem (prezentacja)
└── Program.cs             composition root: skleja warstwy przez DI
```

Testy są w `tests/LegAid.Api.Tests` (jednostkowe i całego API z udawanym modelem), a ewaluacja na prawdziwym modelu w `tests/LegAid.Eval`.

Dużą bazę przepisów buduje osobne narzędzie w `tools/`, uruchamiane ręcznie: `LegAid.KnowledgeBuilder.Core` (PDF z API Sejmu → artykuły z dopiskami o brzmieniu, bez sieci) i `LegAid.KnowledgeBuilder` (pobieranie, zapis `knowledge/`). Testy: `tests/LegAid.KnowledgeBuilder.Tests`. API czyta ją z Postgresa (`Knowledge:Source` = `Postgres`, domyślnie; `SERWER.md`), a każdy agent dostaje stały rdzeń i przepisy dobrane do swojego zapytania (ADR-0012). Mała baza z pliku (`File`) zostaje dla testów i pracy bez VPN. Plan: `PLAN-BAZA.md`, co zrobiono: `ZMIANY-BAZA.md`, braki: `BAZA-BRAKI.md`.

Powtarzalne czynności przy pracy nad projektem (ewaluacja, przebudowa bazy) opisują skille Claude Code w `.claude/skills/`.

## Analiza umowy

```
PDF/DOCX → DocumentTextExtractor → RegexAnonymizer → ClauseSplitter
         → analityk (cała umowa: rodzaj, streszczenie, luki; przepisy szukane po początku umowy)
         → recenzenci (każdy paragraf osobno, do 4 naraz; przepisy szukane po paragrafie)
         → weryfikator (usuwa niepotwierdzone i duplikaty; dostaje przepisy powołane w problemach)
         → raport z oznaczonymi przepisami, których agent nie dostał, na bieżąco przez SSE
```

Każdy agent to zwykła klasa z `IChatClient`, a odpowiedź dostaje jako JSON według schematu. Kolejnością steruje kod w `ContractAnalyzer`, a nie model. Wektory paragrafów (Ollama) liczą się w tym samym czasie, w którym pracuje analityk.

Czat szuka przepisów po bieżącym i poprzednim pytaniu i dokłada przepisy powołane w rozmowie i we wcześniejszych odpowiedziach (`PLAN-BAZA.md`, etap 2).

## Warstwy

| Warstwa | Odpowiada za | Nie może zależeć od |
|---|---|---|
| Model | pojęcia domeny: wiadomość, przepis, odpowiedź | niczego |
| Abstractions | interfejsy, których potrzebuje logika | Logic, Infrastructure, Presentation |
| Logic | działanie agentów: historia, baza w kontekście, prompty, orkiestracja | Infrastructure, Presentation |
| Infrastructure | plik z przepisami, anonimizacja, odczyt dokumentów, konfiguracja OpenAI | Logic, Presentation |
| Presentation | HTTP, walidacja żądań, DTO, czat w przeglądarce | Infrastructure |

Zależności idą do środka:

```
Presentation ──► Logic ──► Abstractions ◄── Infrastructure
      └────────────┴──────► Model ◄──────────────┘
```

Tylko `Program.cs` zna wszystkie warstwy. Tam jest wybierana implementacja każdego interfejsu.

## Zasady

- **Wejście do systemu to prezentacja, wyjście to infrastruktura.** Nasze API i czat są w `Presentation`, a wywołania OpenAI i czytanie pliku w infrastrukturze.
- **Logika zna tylko interfejsy.** `LegalAgent` dostaje `KnowledgeSelector` (nad `IKnowledgeSource`) i `IChatClient` (interfejs z biblioteki Microsoft.Extensions.AI). Plik z przepisami można zamienić na bazę wektorową, a OpenAI na model z PCSS. Wtedy zmienia się tylko `Program.cs` i dochodzi nowa klasa w `Infrastructure`.
- **API ma własne DTO.** `ChatTurnDto` z rolą jako tekst `"user"` lub `"assistant"` to format JSON-a, a `ChatTurn` z enumem to model, z którym pracuje agent. Endpoint tłumaczy jedno na drugie, więc zmiana formatu API nie zmienia logiki.
- **Interfejs tylko tam, gdzie coś realnie się wymienia** albo potrzebna jest atrapa do testów. Nie robimy interfejsu do każdej klasy.

## Odstępstwa

- `wwwroot/` jest w korzeniu projektu, a nie w `Presentation/`, bo ASP.NET Core domyślnie serwuje i publikuje pliki statyczne właśnie stamtąd.
- `KnowledgeOptions` jest w `Logic`, bo decyduje o działaniu agenta. Wartość pochodzi z `appsettings.json` i ładuje ją `Program.cs`.
