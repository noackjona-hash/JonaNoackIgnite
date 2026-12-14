# Contributing to IGNITE Medical Imaging Suite

Vielen Dank für dein Interesse an der **IGNITE Medical Imaging Suite (v12.4.0)** — entwickelt für **Jugend forscht 2026** (Fachgebiet Arbeitswelt).

Bitte lies vor umfangreichen Code-Änderungen zusätzlich [AGENTS.md](AGENTS.md), da dort alle klinischen Leitlinien (IWGDF, Armstrong-Kriterien, DIN EN ISO 13485) und Architektur-Konventionen verbindlich dokumentiert sind.

---

## Inhaltsverzeichnis

1. [Code of Conduct](#code-of-conduct)
2. [Fehler melden & Features vorschlagen](#fehler-melden--features-vorschlagen)
3. [Lokale Entwicklungsumgebung](#lokale-entwicklungsumgebung)
4. [Architektur- & Entwicklungsregeln](#architektur---entwicklungsregeln)
5. [Tests & Dokumentation](#tests--dokumentation)
6. [Datenschutz (DSGVO)](#datenschutz-dsgvo)
7. [Pull-Request-Workflow](#pull-request-workflow)

---

## Code of Conduct

Mit jedem Beitrag gilt unser [Code of Conduct](CODE_OF_CONDUCT.md). Wir legen Wert auf sachliche, respektvolle und wissenschaftlich präzise Zusammenarbeit.

---

## Fehler melden & Features vorschlagen

- **Fehlerberichte:** Bitte nutze das [Bug-Report-Formular](.github/ISSUE_TEMPLATE/bug_report.yml) mit genauen Reproduktionsschritten und Testdaten-Referenzen (`test-data/`).
- **Funktionswünsche:** Bitte nutze das [Feature-Request-Formular](.github/ISSUE_TEMPLATE/feature_request.yml) inklusive klinischer oder mathematischer Begründung.
- **Sicherheitslücken:** Melde Sicherheitsprobleme bitte **nicht** öffentlich als Issue, sondern vertraulich gemäß [SECURITY.md](SECURITY.md) über GitHub Security Advisories.

---

## Lokale Entwicklungsumgebung

```bash
git clone https://github.com/noackjona-hash/JonaNoackIgnite.git
cd JonaNoackIgnite
```

### 1. Go `1.24+` & x86_64 AVX2 Rechenkern (`core/`)
```powershell
cd core
go vet ./...
go test -v ./pkg/...
go build -ldflags="-s -w" -o ignite-core.exe ./cmd/ignite-core
```

### 2. C# .NET 10 WPF Desktop Workstation (`desktop/`)
```powershell
dotnet build desktop/Ignite.Desktop.csproj -c Release
dotnet test desktop/Ignite.Desktop.Tests/Ignite.Desktop.Tests.csproj -c Release
```

### 3. Python `3.10+` Suite (`cli.py`, `tests/`, `scripts/`)
```bash
pip install -r requirements.txt
pytest tests/test_versioning.py tests/test_utils.py tests/test_cli.py tests/test_advanced_algorithms.py -v
```

---

## Architektur- & Entwicklungsregeln

1. **Deterministische Reproduzierbarkeit:** Medizinische Algorithmen dürfen keine unkontrollierten Zufallswerte enthalten. Identische radiometrische Eingaben müssen bit-identische Befunde liefern.
2. **Klinische Integrität:** Bestehende Formeln, anatomische Bezeichnungen und wissenschaftliche Kommentare dürfen nicht stillschweigend verändert werden.
3. **WPF Inspector-Navigation (`desktop/`):** Tab-Wechsel im rechten Inspector müssen immer semantisch über `SelectInspectorTab(...)` erfolgen (niemals über feste Integer-Indizes auf `InspectorTabs.SelectedIndex`).
4. **Lua-Regeln (`rules/`):** Klinische Grenzwerte (`armstrong_criteria.lua`, `vein_detection.lua`, `perfusion_eval.lua`) bleiben sauber vom Rechenkern entkoppelt.
5. **Versionskonsistenz:** Versionsänderungen erfolgen zentral über `python scripts/bump_version.py <version>` und müssen `pytest tests/test_versioning.py` bestehen.

---

## Tests & Dokumentation

```bash
# Dokumentation, Standplakat & Abbildungen neu bauen
bash scripts/rebuild_docs.sh --with-figures --clean
```

Vor jedem Pull Request sollten lokal folgende Prüfungen grün sein:
- `cd core && go vet ./... && go test -count=1 ./pkg/...`
- `dotnet test desktop/Ignite.Desktop.Tests/Ignite.Desktop.Tests.csproj -c Release`
- `pytest tests/test_versioning.py tests/test_utils.py tests/test_cli.py tests/test_advanced_algorithms.py -v`

---

## Datenschutz (DSGVO)

- **Keine Patientendaten im Repository:** Rohaufnahmen unter `BilderArzt/` und `BilderArzt_20261202/` sind per `.gitignore` ausgeschlossen und werden durch den automatisierten **DSGVO Privacy Guard** in CI & Release blockiert.
- Logs, SQLite-Audits und Exporte dürfen ausschließlich pseudonymisierte IDs (`ANON-<hash>`) verwenden.

---

## Pull-Request-Workflow

1. Erstelle einen Branch ausgehend von `main` (z. B. `feat/mein-feature` oder `fix/bug-beschreibung`).
2. Ergänze passende Unit-Tests (Go `_test.go`, xUnit in `desktop/Ignite.Desktop.Tests/` oder Python `tests/`).
3. Führe alle lokalen Checks aus und nutze beim Erstellen des PR die [Pull-Request-Vorlage](.github/PULL_REQUEST_TEMPLATE.md).
