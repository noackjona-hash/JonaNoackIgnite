<div align="center">

<img src="icon/LogoRund.png" width="112" alt="IGNITE Logo" />

# IGNITE Medical Imaging Suite

**Deterministische, vollständig offline lauffähige Infrarot-Thermografie-Workstation zur berührungslosen Früherkennung berufsbedingter Fuß-, Venen- und Handdurchblutungsstörungen**

*Jugend forscht 2026 · Fachgebiet Arbeitswelt · Hilda-Gymnasium Pforzheim · Jona Noack*

[![Build, Test & Package IGNITE Suite](https://github.com/noackjona-hash/JonaNoackIgnite/actions/workflows/ci.yml/badge.svg)](https://github.com/noackjona-hash/JonaNoackIgnite/actions/workflows/ci.yml)
[![Release IGNITE Medical Imaging Suite](https://github.com/noackjona-hash/JonaNoackIgnite/actions/workflows/release.yml/badge.svg)](https://github.com/noackjona-hash/JonaNoackIgnite/actions/workflows/release.yml)
[![Release v12.4.0](https://img.shields.io/badge/Release-v12.4.0-0284C7)](https://github.com/noackjona-hash/JonaNoackIgnite/releases/tag/v12.4.0)
[![Go 1.24 + AVX2](https://img.shields.io/badge/Core-Go%201.24%20%2B%20AVX2-00ADD8)](core/)
[![.NET 10 WPF](https://img.shields.io/badge/Workstation-.NET%2010%20WPF-512BD4)](desktop/)
[![Python 3.10+](https://img.shields.io/badge/Radiometry-Python%203.10%2B-3776AB)](cli.py)
[![DSGVO Offline-First](https://img.shields.io/badge/Privacy-DSGVO%20Offline--First-16A34A)](SECURITY.md)

[Download](#download) · [Messergebnisse](#klinische-kernmission--messergebnisse) · [Architektur](#5-schichten-architektur) · [Visuelle Galerie](#visuelle-galerie) · [Dokumentation & 3D-Reliefs](#dokumentation--3d-reliefs) · [Build & Tests](#build--tests) · [Zitieren](#zitieren)

</div>

---

## Download

Die geprüfte Vollversion **v12.4.0** steht als signierbarer Windows-Installer, portables Paket sowie inklusive aller Jugend-forscht-2026-Dokumente über **[GitHub Releases](https://github.com/noackjona-hash/JonaNoackIgnite/releases/tag/v12.4.0)** bereit:

| Artefakt | Beschreibung | Direktdownload (`v12.4.0`) |
| :--- | :--- | :--- |
| **Windows Setup Installer** | Inno Setup 6 (`x64`) inkl. `.NET 10` WPF Workstation, Go-AVX2-Kern, Lua-Regeln, Testdaten & Dokumentation | [`IGNITE_Medical_Suite_v12.4.0_Setup.exe`](https://github.com/noackjona-hash/JonaNoackIgnite/releases/download/v12.4.0/IGNITE_Medical_Suite_v12.4.0_Setup.exe) |
| **Portable Suite** | Direkt ausführbares Windows-x64-Bundle ohne Installation | [`IGNITE_Portable_Windows_x64.zip`](https://github.com/noackjona-hash/JonaNoackIgnite/releases/download/v12.4.0/IGNITE_Portable_Windows_x64.zip) |
| **Schriftliche Arbeit (PDF)** | Wissenschaftliche Langfassung (22 Seiten, 13 Seiten Hauptteil) | [`IGNITE_JuFo2026_Schriftliche_Arbeit.pdf`](https://github.com/noackjona-hash/JonaNoackIgnite/releases/download/v12.4.0/IGNITE_JuFo2026_Schriftliche_Arbeit.pdf) |
| **Ausstellungs-Standplakat** | Wissenschaftliches DIN-A0-Plakat (druckfertiges PDF) | [`IGNITE_JuFo2026_Standplakat_A0.pdf`](https://github.com/noackjona-hash/JonaNoackIgnite/releases/download/v12.4.0/IGNITE_JuFo2026_Standplakat_A0.pdf) |
| **Begleitdokumentation (Word)** | Vollständige Dokumentation im Hilda/Hector-Layout | [`IGNITE_JuFo2026_Dokumentation.docx`](https://github.com/noackjona-hash/JonaNoackIgnite/releases/download/v12.4.0/IGNITE_JuFo2026_Dokumentation.docx) |
| **SHA-256 Prüfsummen** | Kryptografische Integritätsliste für alle 5 Release-Pakete | [`SHA256SUMS.txt`](https://github.com/noackjona-hash/JonaNoackIgnite/releases/download/v12.4.0/SHA256SUMS.txt) |

> [!TIP]
> **Integritätsprüfung (PowerShell):** Nach dem Download lassen sich alle Dateien lokal gegen `SHA256SUMS.txt` prüfen:
> ```powershell
> Get-FileHash -Algorithm SHA256 .\IGNITE_*
> ```

---

## Klinische Kernmission & Messergebnisse

**IGNITE** kombiniert **16-Bit-FLIR-FFF-Radiometrie** mit einer deterministischen **42-Stufen-Diagnose-Pipeline**, um subklinische Entzündungsprozesse ($\Delta T \ge 2{,}2\,\text{K}$ nach Armstrong/IWGDF), venöse Stauungen und akral bedingte Perfusionsstörungen ohne Kontakt und ohne Cloud-Abhängigkeit reproduzierbar zu erkennen.

| Teilstudie / Benchmark | Verifiziertes Ergebnis |
| :--- | :--- |
| **Vorfuß-Entzündungen (`test-data/`, $n = 21 / 9$ GT)** | **21/21 (100 %)** als `INFLAMMATION (CRITICAL)` erkannt · Mean Dice **$0{,}5199$** (Otsu: $0{,}0043$, Wilcoxon $p = 0{,}0046$) · Präzision **$80{,}78\,\%$** |
| **CPU-Echtzeit auf Standard-Hardware (`1440 × 1080 px`)** | **$179{,}9\,\text{ms}$** im 2D-Pfad ($248{,}1\,\text{ms}$ inkl. 3D-Oberflächenkorrektur) — ohne Grafikkarte |
| **3-Klassen-Kamerabenchmark (16-Bit FFF, $n = 139$)** | `FLIR Edge Pro` ($24{,}0$–$104{,}7\,\text{ms}$, $\sigma = 5{,}6\,\text{mK}$), `FLIR T1020` ($239{,}4\,\text{ms}$, $\sigma = 4{,}4\,\text{mK}$), `FLIR GF346` ($24{,}0\,\text{ms}$, $\sigma = 28{,}4\,\text{mK}$) · $r(T_{\max}) = 0{,}8510$, $\text{MAE} = 0{,}89\,\text{K}$ |
| **Hand-Kälte-Wassertest (`M2-P01`, `T1020` & `GF346`)** | Rechtsbetonte Zeigefinger-Erwärmung über alle 4 Phasen messbar: $+4{,}67\,\text{K}$ Baseline, $+2{,}10 / +3{,}38\,\text{K}$ Wassertest, $+2{,}69\,\text{K}$ nach 2 min |
| **Gefäßchirurgische Praxiskohorte I ($n = 12$, 118 Dateien)** | Ulcus cruris bis $+9{,}6\,\text{K}$ (`P02`), lineare Varikose bis $+4{,}9\,\text{K}$ (`P10`, Frangi-Filter trennt Venen von Herden), Steri-Strip-Abschirmung $-3{,}3\,\text{K}$ (`P09`) |

---

## 5-Schichten-Architektur

<p align="center">
  <img src="images/jufo_architektur_5tier_v5.png" width="90%" alt="IGNITE 5-Schichten-Architektur"/>
</p>

1. **Desktop-Workstation & CLI ([`desktop/`](desktop/), [`cli.py`](cli.py)):**
   * **C# .NET 10 / WPF Workstation:** Klinische Dual-Viewport-PACS-Oberfläche mit synchronem Fadenkreuz, Curtain-Wipe, Multi-ROI- & Spiegel-ROI-Werkzeugen, kalibriertem 3-Punkt-Goniometer (HVA/IMA), Stefan-Boltzmann-$T^4$-Emissionsgradkorrektur, 6 Taylor-Palmer-Angiosomen, 3D-Export (`OBJ`, `PLY`, `STL`, `XYZ`) und IWGDF-Arztbrief.
   * **Python-Suite (`cli.py`, `image_processing.py`):** 16-Bit-FLIR-FFF-Rohdecoder und wissenschaftliche Validierungsskripte.
2. **Go `1.24+` 42-Stufen-Rechenkern ([`core/`](core/)):**
   * Multi-Otsu-Segmentierung & 2-Pass-Chamfer-$L_2$-Erosion, Lambertian-3D-Kantenkorrektur, White Top-Hat, $O(N)$-Histogramm-Median/Hampel-MAD ($\tau = \text{Median} + k \cdot 1{,}4826 \cdot \text{MAD}$), multiskaliger Frangi-Hesse-Gefäßfilter und Pennes-2D-Bioheat-Perfusion.
3. **x86_64 AVX2 / FMA Assembler ([`core/pkg/morphology/avx2_amd64.s`](core/pkg/morphology/avx2_amd64.s)):**
   * `12` hardwarenahe Vektor- und FMA-Routinen in Plan-9-Syntax (`go tool asm`, ohne CGO/C-Compiler).
4. **Eingebettete Lua 5.1 Regel-Engine ([`rules/`](rules/)):**
   * Dynamische medizinische Entscheidungslogik ([`armstrong_criteria.lua`](rules/armstrong_criteria.lua), [`vein_detection.lua`](rules/vein_detection.lua), [`perfusion_eval.lua`](rules/perfusion_eval.lua)) ohne Neukompilierung anpassbar.
5. **Forensisches SQLite-Audit ([`desktop/Services/DatabaseService.cs`](desktop/Services/DatabaseService.cs)):**
   * DSGVO-Pseudonymisierung (`ANON-<hash>`), verkettete SHA-256-Prüfsummen (`VerifyAuditChainIntegrity`) und 100 % lokale Datenhaltung.

---

## Visuelle Galerie

<p align="center">
  <img src="images/jufo_3kamera_sensor_benchmark.png" width="49%" alt="3-Klassen-Kamerabenchmark"/>
  <img src="images/jufo_m2p01_kaeltetest_zeigefinger.png" width="49%" alt="Hand-Kälte-Wassertest M2-P01"/>
</p>

<details>
<summary><strong>Weitere Abbildungen: Vorfuß-Validierung, DIN-A0 Standplakat &amp; Taktile 3D-Wärmereliefs</strong></summary>

<p align="center">
  <img src="images/testdaten_hallux_entzuendung_grid.png" width="92%" alt="Vorfuß-Entzündungs-Validierung (test-data/)"/>
</p>

<p align="center">
  <img src="presentation/IGNITE_Standplakat_JuFo2026_A0_preview.png" width="52%" alt="DIN-A0 Ausstellungs-Standplakat Jugend forscht 2026"/>
</p>

<p align="center">
  <img src="3d_models_relief/vorschau_alle_6_3d_reliefs.png" width="92%" alt="6 taktile 3D-Wärmereliefs für FDM-3D-Druck"/>
</p>

</details>

---

## Dokumentation & 3D-Reliefs

* **Langfassung (PDF, DIN A4):** [`docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf`](docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf) · [LaTeX-Quelle](docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.tex) · [Word-Fassung (`.docx`)](docs/IGNITE_Dokumentation_HildaHector_2026.docx)
* **Ausstellungs-Standplakat (DIN A0):** [`presentation/IGNITE_Standplakat_JuFo2026_A0.pdf`](presentation/IGNITE_Standplakat_JuFo2026_A0.pdf) · [LaTeX-Quelle](presentation/IGNITE_Standplakat_JuFo2026_A0.tex)
* **6 taktile 3D-Wärmereliefs (FDM 3D-Druck):** [`3d_models_relief/DRUCKANLEITUNG_3D_RELIEF.md`](3d_models_relief/DRUCKANLEITUNG_3D_RELIEF.md) · [`scripts/generate_3d_thermal_reliefs.py`](scripts/generate_3d_thermal_reliefs.py)
* **Technische Detaildokumentation:** [42-Stufen PAP](docs/PROGRAMMABLAUFPLAN_42_STUFEN.md) · [Algorithmen](docs/ALGORITHM.md) · [Architektur v5](docs/ARCHITECTURE_v5.md)
* **Projekt-Governance:** [`CHANGELOG.md`](CHANGELOG.md) · [`CONTRIBUTING.md`](CONTRIBUTING.md) · [`SECURITY.md`](SECURITY.md) · [`CITATION.cff`](CITATION.cff)

---

## Build & Tests

<details>
<summary><strong>Kommandos für lokalen Build, Unit-Tests &amp; Gesamtdokumentation anzeigen</strong></summary>

### 1. Go Rechenkern & AVX2-Tests (`core/`)
```powershell
cd core
go vet ./...
go test -count=1 -v ./pkg/...
go build -ldflags="-s -w" -o ignite-core.exe ./cmd/ignite-core
```

### 2. C# .NET 10 WPF Desktop & xUnit-Tests (`desktop/`)
```powershell
dotnet build desktop/Ignite.Desktop.csproj -c Release
dotnet test desktop/Ignite.Desktop.Tests/Ignite.Desktop.Tests.csproj -c Release
```

### 3. Python-Suite & Gesamtdokumentation
```bash
pytest tests/test_versioning.py tests/test_utils.py tests/test_cli.py tests/test_advanced_algorithms.py -v
bash scripts/rebuild_docs.sh --with-figures --clean
```

</details>

---

## Zitieren

Dieses Repository unterstützt GitHubs **Cite this repository**-Funktion über [`CITATION.cff`](CITATION.cff):

```bibtex
@software{noack2026ignite,
  author       = {Noack, Jona},
  title        = {IGNITE Medical Imaging Suite},
  version      = {12.4.0},
  year         = {2026},
  url          = {https://github.com/noackjona-hash/JonaNoackIgnite/releases/tag/v12.4.0},
  note         = {Jugend forscht 2026, Fachgebiet Arbeitswelt, Hilda-Gymnasium Pforzheim}
}
```

---

## Förderung, Danksagung & Datenschutz

Die Untersuchungen wurden gefördert im Programm *mikromakro* der **Landesstiftung Baden-Württemberg** (Projekt-Nr. `1.46.700.301` – *BildanalyseEntzündung*). Wir möchten uns beim **Venenzentrum Pforzheim** bei **Dr. med. Thomas Weiler** für die Möglichkeit, IR- und RGB-Aufnahmen zu machen, bei der Ausbildungswerkstatt der **STÖBER Antriebstechnik GmbH + Co. KG** (Ausbildungsmeister **Hartmut Peichl**) für Anpassungen der Versuchsapparaturen sowie für die Leihstellung der Messkameras `FLIR T1020` und `FLIR GF346` bedanken.

KI-Hilfsmittel wurden ausschließlich für das visuelle Styling eingesetzt; Methodik, Bildverarbeitungsalgorithmen und Messauswertung wurden vollständig eigenständig entwickelt. Rohe Praxisaufnahmen (`BilderArzt/`, `BilderArzt_20261202/`) sind strikt per `.gitignore` sowie automatisierten CI/Release-Checks ausgeschlossen und nicht Teil dieses Repositories.
