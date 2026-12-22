# Changelog — IGNITE Medical Imaging Suite

Alle wesentlichen Änderungen an der **IGNITE Medical Imaging Suite** werden in dieser Datei dokumentiert. Das Format orientiert sich an [Keep a Changelog](https://keepachangelog.com/de/1.1.0/).

---

## [13.0.0-wip] - 2026-12-22 — Radikale Vereinfachung auf reines Go (`ignite-live.exe`)

### Hinzugefügt
- **`core/cmd/ignite-live/` (`core/ignite-live.exe`):** Eine einzige eigenständige Go-Datei ohne Python und ohne externe Go-Pakete mit eingebetteter Google-Light-Weboberfläche (`Live-Übersicht`, `Adern & Hotspots` mit Zaun-Regel, `Links vs. Rechts` Spiegelvergleich, `Bild` / `Video` / Live-`Kamera`).
- **Reiner Go-Decoder (`flir.go`):** Liest eingebettete 16-Bit-FLIR-FFF-Rohdaten direkt in °C ohne eingebrannte Farbskala oder Zahlen.

### Entfernt (weiterhin im Git-Tag `v12.5.0` archiviert)
- Frühere `.NET 10` WPF Desktop-Workstation (`desktop/`), Python-Suite & alte GUI (`*.py`, `gui/`, `ignite_explainer/`, `scripts/`, `tests/`), Rust-FFI (`src/`, `Cargo.*`), Lua-Regeln (`rules/`), 3D-Druckmodelle (`3d_models_relief/`), Webseite (`ignite-landing/`), Installer-/Build-Caches (`installer/`, `dist/`, `release/`, `target/`, `__pycache__/`) sowie die 42-Stufen-/3D-Kernpakete (`core/pkg/`, `core/cmd/ignite-core/`).
- **Alle lokalen Arzt-/Klinikbilder (`BilderArzt/`, `BilderArzt_20261202/`, `BilderArzt_Verschluesselt.zip`) sowie `test-data/`, `docs/`, `images/` und `presentation/` blieben vollständig unverändert.**

### Dokumentation & CI
- `README.md`, `AGENTS.md`, `GEMINI.md`, `docs/ALGORITHM.md`, `.github/workflows/ci.yml` und `.github/workflows/release.yml` ehrlich auf den schlanken Go-Stand umgestellt.

---

## [12.5.0] - 2026-12-22 — Google Material Design 3 & Brand Release

### Hinzugefügt
- **Projektwebseite & Cloudflare Pages (`ignite-landing/`):** Neugestaltete Projektwebseite im Google-Research-/Material-Design-3-Stil mit verifizierten Jugend-forscht-2026-Ergebnissen, Fallstudien und Cloudflare-Pages-Konfiguration.
- **Neues Markenlogo (`Entwurf D` — Swiss Monogram Loop):** Einheitliches zweifarbiges Thermografie-Vektorlogo (`icon/ignite_logo_minimal.svg`, `icon/LogoRund.png`, `icon/LogoRund.ico`, `ignite-landing/public/logo.svg`, `favicon.svg`).

### Geändert
- **`.NET 10` WPF Desktop-Workstation (`desktop/`):** Vollständiges Redesign im offiziellen Google Material Design 3 (`#F8F9FA` / `#FFFFFF` / `#DADCE0`, `#1A73E8`, `#EA4335`, `#F9AB00`, `#34A853`, matte Google-Charcoal-PACS-Viewports `#17181B`), 4-Farben-Markenleiste am oberen Fensterrand sowie eingebundenes Entwurf-D-App-Icon (`LogoRund.ico` / `LogoRund.png`).
- **Klinische Berichts- & Overlay-Farben:** `ClinicalReportService.cs`, `AnalysisModels.cs`, `ClinicalRoiModels.cs`, `ClinicalRoiService.cs` und `MainWindow.RoiAndTools.cs` auf dieselben Material-3-Tokens umgestellt.

---

## [12.4.0] - 2026-12-14 — Jugend forscht 2026 Release

### Hinzugefügt
- **GitHub Actions Release Pipeline (`.github/workflows/release.yml`):** Vollautomatisierter Windows-x64-Release mit DSGVO Privacy Guard, Tag-zu-`VERSION`-Abgleich, Go/AVX2-Tests, `.NET 10` xUnit-Tests, Python-Tests, Portable-ZIP, Inno-Setup-Installer, Jugend-forscht-Dokumentationspaketen und verifizierter `SHA256SUMS.txt`.
- **Unit-Tests & CI-Abdeckung:**
  - Go-Tests in 4 zuvor ungetesteten Kernpaketen (`imageutil`, `segmentation`, `statistics`, `symmetry`; nun alle 10 Testpakete unter `core/pkg/...` grün).
  - Neues `.NET 10` xUnit-Testprojekt (`desktop/Ignite.Desktop.Tests/Ignite.Desktop.Tests.csproj`) mit `ClinicalServicesTests.cs` (`5/5` Tests bestanden).
- **Wissenschaftliche Dokumente & taktile 3D-Druckmodelle:**
  - Schriftliche Langfassung (`docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf`, 22 Seiten, Hauptteil 13 Seiten) sowie Word-Fassung (`docs/IGNITE_Dokumentation_HildaHector_2026.docx`).
  - DIN-A0-Ausstellungs-Standplakat (`presentation/IGNITE_Standplakat_JuFo2026_A0.pdf` + hochauflösende Vorschau).
  - 6 wasserdichte 3D-Wärmereliefs (`.stl` via `scripts/generate_3d_thermal_reliefs.py`) inkl. Druckanleitung und Vorschau-Rendering (`3d_models_relief/`).
- **GitHub-Community & Zitierfähigkeit:** `CITATION.cff`, `CHANGELOG.md`, `.github/CODEOWNERS` sowie modernisierte Issue- und PR-Vorlagen.

### Geändert & Gehärtet
- **Go x86_64 AVX2 Assembler (`core/pkg/morphology/avx2_amd64.s`):** Framegröße in `thresholdMaskAVX2` korrigiert (`$0-48` → `$0-42`), sodass `go vet ./...` ohne Warnungen läuft.
- **C# .NET 10 Desktop Services:**
  - `EngineService.cs`: Sicheres Argument-Passing über `ProcessStartInfo.ArgumentList`, optionale `CancellationToken`-Unterstützung und Bereinigung alter Cache-Dateien (`CleanupStaleCacheFiles`).
  - `DatabaseService.cs`: Implementiert `IDisposable` für sauberes SQLite-Verbindungsmanagement.
- **Einheitlicher akademischer Abbildungsstil (`scripts/pub_figure_style.py`):** Alle 52 Abbildungen über Langfassung, Arbeitswelt-Diagramme, Skizzen und 3D-Vorschauen auf reinem Weiß (`#FFFFFF`) mit `Times New Roman`, konsistenter `PAL`-Farbpalette und deutscher Kommaschreibweise vereinheitlicht.
- **Dependabot (`.github/dependabot.yml`):** `.NET 10`-Verzeichnis `/desktop` korrekt auf `nuget` umgestellt und Minor/Patch-Updates gebündelt.

### Sicherheit & Datenschutz (DSGVO)
- Verbindlicher **DSGVO Privacy Guard** in `ci.yml` und `release.yml`, der getrackte klinische Originalaufnahmen (`BilderArzt/`, `BilderArzt_20261202/`) vor jedem Build und Release blockiert.

---

## [12.3.4.81] - 2026-12-10

### Zusammenfassung
- 42-stufige deterministische Diagnose-Pipeline in Go `1.24` mit x86_64 AVX2/FMA SIMD-Kernen und GopherLua 5.1 Regel-Engine (`rules/`).
- `.NET 10` WPF PACS-Workstation mit synchronisiertem Dual-Viewport, Curtain-Wipe, 3-Punkt-Goniometer (HVA/IMA), Angiosom-Auswertung und IWGDF/Armstrong-Arztbrief.
- 3-Klassen-Kamerabenchmark (`FLIR Edge Pro`, `FLIR T1020`, `FLIR GF346`, $n = 139$) und Hand-Kälte-Wassertest (`M2-P01`).

---

## [5.0.0] - 2026-11

### Zusammenfassung
- Einführung der modularen Go-Workstation- und AVX2-Architektur sowie Inno-Setup-6-Paketierung.

[12.5.0]: https://github.com/noackjona-hash/JonaNoackIgnite/releases/tag/v12.5.0
[12.4.0]: https://github.com/noackjona-hash/JonaNoackIgnite/releases/tag/v12.4.0
[12.3.4.81]: https://github.com/noackjona-hash/JonaNoackIgnite/releases/tag/v12.3.4.81
[5.0.0]: https://github.com/noackjona-hash/JonaNoackIgnite/releases/tag/v5.0.0
