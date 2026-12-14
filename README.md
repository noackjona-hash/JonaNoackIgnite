# IGNITE Medical Imaging Suite (v12.3.4.81)

[![Build, Test & Package IGNITE Suite](https://github.com/noackjona-hash/JonaNoackIgnite/actions/workflows/ci.yml/badge.svg)](https://github.com/noackjona-hash/JonaNoackIgnite/actions/workflows/ci.yml)

**IGNITE** ist eine deterministische, vollständig offline lauffähige Infrarot-Thermografie-Suite zur berührungslosen Früherkennung berufsbedingter Fuß-, Venen- und Handdurchblutungsstörungen mittels 16-Bit-FLIR-Radiometrie.

Entwickelt für **Jugend forscht 2026** (Fachgebiet **Arbeitswelt**, Hilda-Gymnasium Pforzheim) von **Jona Noack**.

---

## Klinische Kernmission & Messergebnisse

| Teilstudie / Benchmark | Verifiziertes Ergebnis |
| :--- | :--- |
| **Vorfuß-Entzündungen (`test-data/`, $n = 21 / 9$ GT)** | **21/21 (100 %)** als `INFLAMMATION (CRITICAL)` erkannt · Mean Dice **$0{,}5199$** (Otsu: $0{,}0043$, Wilcoxon $p = 0{,}0046$) · Präzision **$80{,}78\,\%$** |
| **CPU-Echtzeit auf Standard-Hardware (`1440 × 1080 px`)** | **$179{,}9\,\text{ms}$** im 2D-Pfad ($248{,}1\,\text{ms}$ inkl. 3D-Oberflächenkorrektur) — ohne Grafikkarte |
| **3-Klassen-Kamerabenchmark (16-Bit FFF, $n = 139$)** | `FLIR Edge Pro` ($24{,}0$–$104{,}7\,\text{ms}$, $\sigma = 5{,}6\,\text{mK}$), `FLIR T1020` ($239{,}4\,\text{ms}$, $\sigma = 4{,}4\,\text{mK}$), `FLIR GF346` ($24{,}0\,\text{ms}$, $\sigma = 28{,}4\,\text{mK}$) · $r(T_{\max}) = 0{,}8510$, $\text{MAE} = 0{,}89\,\text{K}$ |
| **Hand-Kälte-Wassertest (`M2-P01`, `T1020` & `GF346`)** | Rechtsbetonte Zeigefinger-Erwärmung über alle 4 Phasen messbar: $+4{,}67\,\text{K}$ Baseline, $+2{,}10 / +3{,}38\,\text{K}$ Wassertest, $+2{,}69\,\text{K}$ nach 2 min |
| **Gefäßchirurgische Praxiskohorte I ($n = 12$, 118 Dateien)** | Ulcus cruris bis $+9{,}6\,\text{K}$ (`P02`), lineare Varikose bis $+4{,}9\,\text{K}$ (`P10`, Frangi-Filter trennt Venen von Herden), Steri-Strip-Abschirmung $-3{,}3\,\text{K}$ (`P09`) |

<p align="center">
  <img src="images/jufo_architektur_5tier_v5.png" width="88%" alt="IGNITE 5-Schichten-Architektur"/>
</p>

<p align="center">
  <img src="images/jufo_3kamera_sensor_benchmark.png" width="49%" alt="3-Klassen-Kamerabenchmark"/>
  <img src="images/jufo_m2p01_kaeltetest_zeigefinger.png" width="49%" alt="Hand-Kälte-Wassertest M2-P01"/>
</p>

---

## 5-Schichten-Architektur

1. **Desktop-Workstation & CLI (`desktop/`, `desktop-go/`, `cli.py`):**
   * **C# .NET 10 / WPF Workstation (`desktop/`):** Klinische Dual-Viewport-PACS-Oberfläche mit synchronem Fadenkreuz, Curtain-Wipe, Multi-ROI- & Spiegel-ROI-Werkzeugen, kalibriertem 3-Punkt-Goniometer (HVA/IMA), Stefan-Boltzmann-$T^4$-Emissionsgradkorrektur, 6 Taylor-Palmer-Angiosomen, 3D-Export (`OBJ`, `PLY`, `STL`, `XYZ`) und IWGDF-Arztbrief.
   * **Python-Suite (`cli.py`, `image_processing.py`):** 16-Bit-FLIR-FFF-Rohdecoder und Validierungswerkzeuge.
2. **Go `1.24+` 42-Stufen-Rechenkern (`core/`):**
   * Multi-Otsu-Segmentierung & 2-Pass-Chamfer-$L_2$-Erosion, Lambertian-3D-Kantenkorrektur, White Top-Hat, $O(N)$-Histogramm-Median/Hampel-MAD ($\tau = \text{Median} + k \cdot 1{,}4826 \cdot \text{MAD}$), multiskaliger Frangi-Hesse-Gefäßfilter und Pennes-2D-Bioheat-Perfusion.
3. **x86_64 AVX2 / FMA Assembler (`core/pkg/morphology/avx2_amd64.s`):**
   * `12` hardwarenahe Vektor- und FMA-Routinen in Plan-9-Syntax (`go tool asm`, ohne CGO/C-Compiler).
4. **Eingebettete Lua 5.1 Regel-Engine (`rules/`):**
   * Dynamische medizinische Entscheidungslogik ([`armstrong_criteria.lua`](rules/armstrong_criteria.lua), [`vein_detection.lua`](rules/vein_detection.lua), [`perfusion_eval.lua`](rules/perfusion_eval.lua)) ohne Neukompilierung anpassbar.
5. **Forensisches SQLite-Audit (`desktop/Services/DatabaseService.cs`):**
   * DSGVO-Pseudonymisierung (`ANON-<hash>`), verkettete SHA-256-Prüfsummen (`VerifyAuditChainIntegrity`) und 100 % lokale Datenhaltung.

---

## Dokumentation, Standplakat & 3D-Wärmereliefs

* **Langfassung (PDF, DIN A4):** [`docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf`](docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf) (13 Seiten Hauptteil) · [LaTeX-Quelle](docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.tex) · [Word-Fassung (.docx)](docs/IGNITE_Dokumentation_HildaHector_2026.docx)
* **Ausstellungs-Standplakat (DIN A0):** [`presentation/IGNITE_Standplakat_JuFo2026_A0.pdf`](presentation/IGNITE_Standplakat_JuFo2026_A0.pdf) · [LaTeX-Quelle](presentation/IGNITE_Standplakat_JuFo2026_A0.tex)
* **6 taktile 3D-Wärmereliefs (FDM 3D-Druck):** [`3d_models_relief/DRUCKANLEITUNG_3D_RELIEF.md`](3d_models_relief/DRUCKANLEITUNG_3D_RELIEF.md) · [`scripts/generate_3d_thermal_reliefs.py`](scripts/generate_3d_thermal_reliefs.py)
* **Technische Detaildokumentation:** [42-Stufen PAP](docs/PROGRAMMABLAUFPLAN_42_STUFEN.md) · [Algorithmen](docs/ALGORITHM.md) · [Architektur v5](docs/ARCHITECTURE_v5.md)

---

## Build & Tests

### 1. Go Rechenkern & AVX2-Tests (`core/`)
```powershell
cd core
go vet ./...
go test -v ./pkg/...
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

---

## Förderung, Danksagung & Datenschutz

Die Untersuchungen wurden gefördert im Programm *mikromakro* der **Landesstiftung Baden-Württemberg** (Projekt-Nr. `1.46.700.301` – *BildanalyseEntzündung*). Dank gilt dem **Venenzentrum Pforzheim** (Dr. med. Thomas Weiler) für die Möglichkeit, IR- und RGB-Aufnahmen zu machen, der Ausbildungswerkstatt der **STÖBER Antriebstechnik GmbH + Co. KG** (Ausbildungsmeister Hartmut Peichl) für Anpassungen der Versuchsapparaturen sowie der Leihstellung der Messkameras `FLIR T1020` und `FLIR GF346`.

KI-Hilfsmittel wurden ausschließlich für das visuelle Styling eingesetzt; Methodik, Bildverarbeitungsalgorithmen und Messauswertung wurden vollständig eigenständig entwickelt. Rohe Praxisaufnahmen (`BilderArzt/`, `BilderArzt_20261202/`) sind strikt per `.gitignore` ausgeschlossen und nicht Teil dieses Repositories.
