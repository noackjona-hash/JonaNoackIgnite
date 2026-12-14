# Auswertungsbericht 02.12.2026 — 3-Klassen-Kamerabenchmark (FLIR Edge Pro vs. FLIR T1020 vs. FLIR GF346) & Go/AVX2-Pipeline

> **Grundsatz (Null-Halluzinations- & Datenschutz-Standard):**
> Sämtliche Messwerte dieses Berichts stammen unmittelbar aus den eingebetteten 16-Bit-FLIR-FFF-Rohdaten (`RawThermalImage` + Planck-Kalibrierkonstanten) sowie realen Durchläufen des produktiven Rechenkerns (`core/ignite-core.exe`). Unbestätigte medizinische Verdachtsdiagnosen der Messreihe vom 02.12.2026 sind strikt getrennt in [PRUEFPROTOKOLL_JONA.md](../../BilderArzt_20261202/PRUEFPROTOKOLL_JONA.md) zur persönlichen Prüfung abgelegt und werden hier **nicht** als gesicherte ICD-Diagnosen dargestellt. Alle Personen- und Praxisbezüge sind neutral anonymisiert (`Facharztpraxis für Gefäßchirurgie und Phlebologie`, `Vertriebsrepräsentant für Teledyne-FLIR-Industriethermografie`).

---

## 1. Executive Summary & Arbeitswelt-Relevanz (3 Säulen)

In Ergänzung zur klinischen Messreihe vom 30.10.2026 (`n = 12` Patienten, `FLIR Edge Pro`) und der Hallux-Testreihe (`n = 21`, `test-data/`) wurden am 02.12.2026 in Kooperation mit einer **Facharztpraxis für Gefäßchirurgie und Phlebologie** und einem **Vertriebsrepräsentanten für Teledyne-FLIR-Industriethermografie** 95 neue Dateien (`48` radiometrische IR-Aufnahmen und `47` gekoppelte Tageslicht-Referenzbilder) mit zwei High-End-Kameraklassen aufgezeichnet:
- **`FLIR T1020`** (`17` IR + `17` DC): Ungekühlte HD-LWIR-Kamera (`1024×768` nativ, $\lambda_{\text{eff}} = 9{,}976\,\mu\text{m}$).
- **`FLIR GF346`** (`31` IR + `30` DC): Gekühlte MWIR-Kamera (`320×240` nativ, $\lambda_{\text{eff}} = 4{,}598\,\mu\text{m}$).

Zusammen mit den `91` radiometrisch auslesbaren `FLIR Edge Pro`-Aufnahmen vom 30.10.2026 ergibt sich ein vollständiger **3-Klassen-Sensorbenchmark über `n = 139` reale Thermogramme** für drei zentrale Säulen im Jugend-forscht-Fachgebiet **Arbeitswelt**:

1. **Säule 1 — Stehberufe, S1–S3-Sicherheitsschuhe & venöse Stauungen:** Quantifizierung fokaler Entzündungen ($\Delta T \ge 2{,}2\,\text{K}$ nach Armstrong), bilateraler Beinasymmetrien (z. B. `M2-P06` mit $\Delta T_{P95} = 1{,}78\,\text{K}$ und Spitzenwerten bis `34,56 °C` vs. Kompressionsstrumpf) sowie sicherer Gefäßabgrenzung (`Frangi-Hesse`).
2. **Säule 2 — Hand-Arm-Durchblutung & Kältestress (z. B. arbeitsmedizinische Vorsorge / BK 2104):** Dokumentierte bilaterale Kälte-/Benetzungsprovokation der Hände (`M2-P01`, Temperaturhub `35,25 °C` → `16,75 °C` bzw. `18,50 K`, Abkühlung der Fingerkuppen bis `18,6 °C` zwei Minuten nach Provokation) bei gleichzeitigem Cross-Camera-Abgleich (`ΔT_max = +0,03 K` bei `FLIR5034` vs. `IR_0193`).
3. **Säule 3 — Hardware-Ökonomie für den Betriebsarzt:** Empirischer Nachweis, dass bereits eine günstige, ungekühlte Prosumer-LWIR-Kamera (`FLIR Edge Pro`, `σ_skin = 5,6 mK`, `104,7 ms` 2D-Laufzeit) zusammen mit dem deterministischen Go/AVX2-Kern zuverlässige Früherkennung ohne kostenintensive gekühlte MWIR- oder HD-Industriekameras ermöglicht.

![Arbeitswelt-Validierung über alle 3 Säulen](../images/jufo_arbeitswelt_3saeulen_uebersicht.png)

---

## 2. Methodik: 16-Bit-FLIR-FFF-Radiometrie & Pipeline-Anbindung

### 2.1 Exakte physikalische Temperatur-Dekodierung
Um Falschfarben-, Kontrast- und Farbbalken-Artefakte in der Bildverarbeitung vollständig auszuschließen, liest das Auswerteskript (`scripts/evaluate_20261202_3cam_benchmark.py`) bei jeder Datei die eingebetteten FLIR-`APP1`-Segmente (`FFF`) binär aus:
- **Planck-Konstanten (`CameraInfo` Typ `0x20`):** Emissionsgrad $\varepsilon$, reflektierte Temperatur $T_{\text{refl}}$, $R_1$, $B$, $F$, vorzeichenbehafteter Offset $O$ (Int32 an Byte-Offset `776`) sowie $R_2$ (Float32 an Byte-Offset `780`).
- **Spektrale Bandverifikation über $\lambda_{\text{eff}} \approx 14387{,}77\,\mu\text{m}\cdot\text{K} / B$:**
  - `FLIR Edge Pro`: $B = 1452{,}1\,\text{K} \Rightarrow \lambda_{\text{eff}} = 10{,}179\,\mu\text{m}$ (**LWIR**) *(Anm.: leicht abweichende $B$-Kalibrierwerte je Einzelaufnahme möglich; Basiswert `1452,1 K`)*
  - `FLIR T1020`: $B = 1442{,}3\,\text{K} \Rightarrow \lambda_{\text{eff}} = 9{,}976\,\mu\text{m}$ (**LWIR**)
  - `FLIR GF346`: $B = 3129{,}4\,\text{K} \Rightarrow \lambda_{\text{eff}} = 4{,}598\,\mu\text{m}$ (**MWIR**, gekühlter Detektor)
- **Lineare Kalibrier-Eingabe für Go/AVX2:** Alle 16-Bit-Temperaturmatrizen (`temp_C`) werden einheitlich linear von `[20,0 °C, 38,0 °C]` auf `[0, 255]` quantisiert (`14,17 LSB/K`) und mit `core/ignite-core.exe -k=2.5 -vascular=true -perfusion=true -lua="rules/armstrong_criteria.lua"` ausgewertet.

---

## 3. Vollständige 3-Kamera-Benchmark-Ergebnisse (`n = 139`)

| Kennzahl | `FLIR Edge Pro` (30.10.) | `FLIR T1020` (02.12.) | `FLIR GF346` (02.12.) |
| :--- | :---: | :---: | :---: |
| **Spektralbereich / Detektor** | Ungekühlt LWIR (`10,18 µm`) | Ungekühlt HD-LWIR (`9,98 µm`) | Gekühlt MWIR (`4,60 µm`) |
| **Anzahl radiometrischer Bilder** | `91` | `17` | `31` |
| **Rohdaten-Auflösung (`RawThermal`)** | `640×480` (`0,307 MP`) | `1024×768` (`0,786 MP`) | `320×240` (`0,077 MP`) |
| **Go/AVX2 Laufzeit 2D (Mittel / Median)** | `104,71 ms` / `89,25 ms` | `239,44 ms` / `208,62 ms` | `24,04 ms` / `22,12 ms` |
| **Go/AVX2 Laufzeit inkl. 3D-Mesh (Mittel, `n=5`)** | `122,31 ms` | `300,13 ms` | `29,94 ms` |
| **Hochfrequenz-Rauschboden $\sigma_{\text{skin}}$ (Median)** | `5,6 mK` | `4,4 mK` | `28,4 mK` |
| **Räumlicher Kantengradient P95 $|\nabla T|$** | `0,283 K/px` | `0,279 K/px` | `0,600 K/px` |
| **Frangi-Gefäßfläche (% Körpermaske, Mittel)** | `68,03 %` | `74,86 %` | `57,30 %` |
| **Mittlerer Hautkontrast $\Delta T_{\text{max}-\text{med}}$** | `3,96 K` | `4,36 K` | `4,00 K` |
| **Bestätigte Hotspots (Anteil Bilder)** | `22,0 %` (`0,24` / Bild) | `35,3 %` (`0,47` / Bild) | `0,0 %` (Plateausuppression) |

![3-Klassen-Kamerabenchmark](images/jufo_3kamera_sensor_benchmark.png)

### 3.1 Vier zentrale technische Erkenntnisse aus dem Benchmark
1. **Echtzeitfähigkeit ohne GPU über alle Auflösungsklassen:** Selbst bei nativen `1024×768`-Thermogrammen (`FLIR T1020`, Faktor `10,2×` mehr Pixel als `GF346`) bleibt die vollständige 2D-Go/AVX2-Pipeline mit `239,4 ms` (bzw. `300,1 ms` inkl. 3D-Rekonstruktion) deutlich unter der `500 ms`-Grenze.
2. **Rauschboden vs. ungeglättete Kantenschärfe:** Die `FLIR T1020` erreicht dank großem HD-LWIR-Mikrobolometer den niedrigsten räumlichen Rauschboden (`4,4 mK`). Die `FLIR Edge Pro` zeigt ebenfalls niedrige `5,6 mK`, da der interne `160×120`-Sensor auf `480×640` hochskaliert gespeichert wird (räumliche Glättung). Die gekühlte `FLIR GF346` speichert uninterpolierte `320×240`-Rohpixel und erzielt dadurch mit `0,600 K/px` mehr als die **doppelte räumliche Kantensteilheit** (`2,15×` gegenüber T1020), zeigt jedoch ein ungeglättetes Hochfrequenzrauschen von `28,4 mK` und ein schmalbandig höheres MWIR-Rausch-/Emissivitätsverhalten.
3. **Hohe spektrale Übereinstimmung (`T1020` vs. `GF346`, `n = 15` Paare):**
   - Gesamtabgleich über alle 15 zeitlich gepaarten Aufnahmen ($\Delta t \le 120\,\text{s}$): **Pearson $r(T_{\max}) = 0{,}8510$**, **$\text{MAE}(T_{\max}) = 0{,}888\,\text{K}$**, **Bias ($T_{1020} - T_{\text{GF346}}$) $= +0{,}839\,\text{K}$** ($r(T_{P95}) = 0{,}8156$, $\text{MAE} = 0{,}861\,\text{K}$).
   - Bei identischem Bildausschnitt und minimalem Zeitversatz sinken die Abweichungen auf unter `0,1 K`: **`M2-P01` (`FLIR5034` vs. `IR_0193`, $\Delta t = 28\,\text{s}$): $\Delta T_{\max} = +0{,}03\,\text{K}$**, $\Delta T_{P95} = -0{,}05\,\text{K}$; **`M2-P03` (`FLIR5046` vs. `IR_0205`, $\Delta t = 41\,\text{s}$): $\Delta T_{\max} = -0{,}07\,\text{K}$**, $\Delta T_{P95} = +0{,}05\,\text{K}$.
   - Größere Einzelabweichungen (`+1,68 K` bis `+2,87 K` bei `M2-P02`) entstehen nachweislich durch unterschiedliche Bildausschnitte (T1020 mit wärmerer Oberschenkel-/Leistenumgebung vs. GF346 mit Knie-Fokus) und `26–67 s` Aufnahmeversatz.
4. **Befund zu Go/AVX2-Stufe 41 (`Diffuse Plateau Suppression`):** Auf der festen `18 K`-Skala (`20–38 °C`, `14,17 LSB/K`) stuft Stufe 41 großflächige, gleichmäßige Venenerwärmungen an Unterschenkeln (ohne scharfen fokalen Hallux-Peak) gezielt **nicht** als Entzündungs-Hotspot ein (`0 %` bei GF346, auch `0` bei T1020-Unterschenkeln `M2-P03/P04`), während fokale Wärmespots an Händen/Kalibrieraufnahmen (`FLIR5030/5032/5034`) korrekt als `INFLAMMATION` markiert werden. Für gekühlte `320×240`-Sensoren sollte zudem eine auflösungsadaptive Skalierung von `KernelFactor` und Kontrastspanne (Auto-Span statt fixer `18 K`) untersucht werden.

---

## 4. Kuratierte Top-Highlights für die Jugend-forscht-Dokumentation

Für die spätere Übernahme in die Hauptdokumentation eignen sich insbesondere folgende vier **vollständig ROI-zensierten und objektiv verifizierten** Ergebnisse:

1. **`M2-P01` — Dynamische Hände-Kälteprovokation (`T1020` + `GF346`, Arbeitswelt-Säule 2):**
   - `FLIR5034.jpg` / `IR_0193.jpg` dokumentieren den direkten Übergang von normal temperierten Handflächen (`34,2–35,3 °C` in `FLIR5030/5032`) zu benetzten Fingern mit sichtbaren Kältetropfen (`16,8–21,3 °C` lokal) und anhaltender akraler Auskühlung zwei Minuten später (`FLIR5036`, `18,6 °C`). Beide Kameras stimmen beim Spitzenwert auf **`+0,03 K`** exakt überein.
2. **`M2-P03` & `M2-P04` — Bilaterale Unterschenkel & Gefäßnetz (`T1020` vs. `GF346`, Säule 1):**
   - Scharfe Abbildung oberflächlicher Venensegmente bis `35,02 °C` (`IR_0207`) und Nachweis der thermischen Textilabschirmung durch Füßlinge (`~21,9–24,1 °C` über den Fußrücken vs. `34,7 °C` an der Wade in `FLIR5052–5058`). Die Frangi-Gefäßmaske erfasst im Mittel `79,4 %` (`FLIR5046`) bis `81,6 %` (`FLIR5058`) des wärmeaktiven Gewebes.
3. **`M2-P06` — Unilaterale Unterschenkel-Rötung/Markierung vs. Kompressionsstrumpf (`GF346` `IR_0231–0245`, Säule 1):**
   - Direkter In-Frame-Seitenvergleich auf demselben Bild (`IR_0237`, `IR_0239`, `IR_0245`): Ein Bein mit sichtbarer Rötung und Hautmarkierung erreicht `34,23–34,56 °C` (`IR_0241/0243`), während das kontralaterale Bein (teils mit beigem Kompressionsstrumpf) deutlich kühler bleibt (kontralaterales $\Delta T_{P95}$ bis **`1,78 K`** bei `IR_0245`).
4. **`M2-MACRO-PALM` (`IR_0221`) — Optischer Auflösungstest:** Demonstriert die thermische Mikroauflösung bis auf einzelne Palmarlinien/Papillarleisten (`35,49 °C`, `0,60 K/px` Steilheit) im Nahbereich.

![Anonymisierte und ROI-zensierte Vergleichsaufnahmen](images/jufo_t1020_vs_gf346_highlights_zensiert.png)

---

## 5. Datenschutz- & Prüfprotokoll

- **Isolierte Rohdatenablage:** Alle 95 Originaldateien sowie die linearen Graustufenbilder und Einzelmasken liegen ausschließlich im per `.gitignore` ausgeschlossenen Verzeichnis `BilderArzt_20261202/`.
- **Strikter Bildausschluss:**
  - **Gesichter/Portraits (`LOCKED_FACE`, 5 IR-Bilder):** `FLIR5026`, `FLIR5028`, `IR_0185`, `IR_0187`, `IR_0223` — vollständig von jeder Abbildung ausgeschlossen.
  - **Becken-/Leisten-/Gesäßregion (`LOCKED_GROIN`, 4 IR-Bilder):** `FLIR5038`, `FLIR5040`, `IR_0197`, `IR_0227` — vollständig von jeder Abbildung ausgeschlossen.
  - **Tageslichtfotos (`DC_*` / ungerade `FLIR*`):** Ausschließlich intern zur Motivverifikation geprüft; in keiner Ausgabegrafik verwendet.
- **Aggressive ROI-Schwärzung (`#000000`):** In allen öffentlichen Vergleichsabbildungen wurden ausschließlich eng zugeschnittene Hand- und Unterschenkel-ROIs verwendet und jeder Pixel außerhalb der Körpermaske hart auf `#000000` geschwärzt.
- **Nächster Schritt für Jona:** Einzelprüfung und Bestätigung der vorläufigen Arbeitshypothesen in [BilderArzt_20261202/PRUEFPROTOKOLL_JONA.md](../../BilderArzt_20261202/PRUEFPROTOKOLL_JONA.md) sowie Entscheidung über das gewünschte Endformat der Jugend-forscht-Dokumentation (offizielle LaTeX-Jufo-PDF vs. Hilda/Hector-Word-Vorlage `.docx` vs. beides).
