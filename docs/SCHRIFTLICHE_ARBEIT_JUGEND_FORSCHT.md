---
title: "IGNITE Medical Imaging Suite — Berührungslose Früherkennung berufsbedingter Fuß-, Venen- und Handdurchblutungsstörungen mittels deterministischer Infrarot-Thermografie im 3-Klassen-Kamerabenchmark"
author: "Jona Noack"
subtitle: "Schriftliche Ausarbeitung nach den Richtlinien der Stiftung Jugend forscht e. V. | Fachgebiet: Arbeitswelt"
date: "2026"
lang: "de"
---

![Hilda-Gymnasium Pforzheim](images/logo_hilda_gymnasium.png)

![IGNITE 16-Bit Radiometrie Kälte-Wassertest M2-P01](images/jufo_cover_hero_thermografie.png)

# IGNITE Medical Imaging Suite: Berührungslose Früherkennung berufsbedingter Fuß-, Venen- und Handdurchblutungsstörungen mittels deterministischer Infrarot-Thermografie im 3-Klassen-Kamerabenchmark

| Projekt-Metadaten | Angabe |
| :--- | :--- |
| **Verfasser** | Jona Noack |
| **Wettbewerb** | Jugend forscht 2026 |
| **Fachgebiet** | Arbeitswelt |
| **Schule / Jahrgang** | Hilda-Gymnasium Pforzheim (Klasse 10b) |
| **Regionalwettbewerb** | Pforzheim/Enz · Baden-Württemberg |
| **Projektbetreuung** | Joachim Götz |
| **Software-Architektur** | Go 1.24+ AVX2 Core · C# .NET 10 WPF Workstation · Lua 5.1 · SQLite |
| **Normativer Bezug** | DIN EN ISO 13485 · IEC 62366-1 · ArbSchG § 5 · BKV Nr. 2104 · DGUV 212-007 · DSGVO |

> *Hinweis: Die druckfertige PDF-Fassung im Hector-Design mit Hilda-Gymnasium-Logo (DIN A4, Times New Roman 12 pt, Ränder 2,5/2,5/2,5/2,0 cm, ≤ 15 Hauptseiten) liegt als [SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf](SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf) bzw. [SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.tex](SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.tex) vor; die synchronisierte Word-Fassung auf Basis der Hector-Vorlage liegt als [IGNITE_Dokumentation_HildaHector_2026.docx](IGNITE_Dokumentation_HildaHector_2026.docx) vor.*

---

## Fachliche Kurzfassung

In dieser Arbeit wird mit **IGNITE** ein Offline-Programm vorgestellt, das Wärmebilder von Füßen, Beinen und Händen automatisch für den Arbeitsalltag auswertet. Damit lassen sich lokale Entzündungen in Sicherheitsschuhen, venöse Stauungen bei Steharbeitsplätzen und Temperaturunterschiede an den Fingern bei Kälte objektiv erkennen. Die Software kombiniert einen schnellen Rechenkern in `Go 1.24` mit zwölf `AVX2/FMA`-Assembler-Routinen über `42` Verarbeitungsschritte, einer anpassbaren Regeldatei in `Lua 5.1` (Warnschwelle $\Delta T \ge 2{,}2\,\text{K}$ nach Armstrong) und einer Desktop-Oberfläche in `C#` (`.NET 10 / WPF`) samt lokaler `SQLite`-Datenbank und `SHA-256`-Prüfsummen.

Getestet wurde das Programm an vier Datensätzen sowie mit Softwaretests:
1. **Vorfuß-Bilder (`n = 21` / `n = 9`):** `21 / 21` erkannte Entzündungsstellen (`100 %`), Präzision `80,78 %` und `Mean Dice = 0,5199` gegenüber `0,0043` bei einfacher Otsu-Schwelle (Wilcoxon $p = 0{,}0046$), Rechenzeit im Mittel `248,1 ms` (`179,9 ms` in 2D).
2. **Gefäßpraxis I (30.10.2026, `FLIR Edge Pro`, `n = 12` Patienten, `118` Dateien):** Zeigt Temperaturdifferenzen bis $\Delta T = +9{,}6\,\text{K}$ (`P02`), trennt Krampfadern über den Frangi-Gefäßfilter von runden Entzündungen und erkennt eine Verbandskühlung von `-3,3 K` (`P09`).
3. **3-Kamera-Vergleich & Kältetest (02.12.2026, `n = 139` 16-Bit-Thermogramme):** Vergleicht `FLIR Edge Pro` (`91` Bilder, LWIR `10,18 µm`), `FLIR T1020` (`17` Bilder, HD-LWIR `9,98 µm`) und `FLIR GF346` (`31` Bilder, gekühltes MWIR `4,60 µm`). Alle drei Klassen bleiben unter `0,5 s` (`24,0–239,4 ms` in 2D; `29,9–300,1 ms` mit 3D). `T1020` und `GF346` stimmen gut überein ($r = 0{,}8510$, $\text{MAE} = 0{,}888\,\text{K}$; `< 0,1 K` bei engem Ausschnitt). Im Kälte-Wassertest (`M2-P01`, Schmerzen am rechten Zeigefinger) misst IGNITE `+4,67 K` (`T1020`) bzw. `+5,82 K` (`GF346`) vor dem Test und `+2,69 K` bzw. `+3,09 K` danach; bei `M2-P05`/`M2-P06` beträgt der Seitenunterschied am Bein bis $\Delta T_{P95} = 1{,}78\,\text{K}$.
4. **Softwaretests:** Alle `20 / 20` C#-Prüfungen sowie ein Live-Starttest bestehen ohne Fehler.

---

## 1. Einleitung

In vielen Berufen stehen oder laufen Beschäftigte acht bis zwölf Stunden am Tag auf harten Böden (**ASR A1.5/1,2**) und tragen geschlossene Sicherheitsschuhe (**S1–S3**, **DGUV Information 212-007**). Andere arbeiten bei Kälte oder mit vibrierenden Geräten (**BKV Anlage 1 Nr. 2104**). Daraus entstehen am Arbeitsplatz vor allem drei Risiken: Druckstellen und Wärmestau lösen am Großzehengrundgelenk (Hallux) oder Vorfuß Entzündungen aus, die bei Nervenschäden oft unbemerkt bleiben, während langes Stehen Krampfadern fördert. Bei Kälte- oder Vibrationsarbeit müssen dagegen Temperaturunterschiede zwischen beiden Händen objektiv erfasst werden. Nach **§ 5 ArbSchG** und **ArbMedVV** besteht zudem eine Vorsorgepflicht, da Beschwerden an den Extremitäten viele Arbeitsunfähigkeitstage verursachen. Gleichzeitig stellt sich für Betriebsärzte die Frage, ob bezahlbare Wärmekameras für Reihenuntersuchungen bereits ausreichen.

Ziel der Arbeit ist ein offline lauffähiges Auswertungsprogramm (**IGNITE**), das solche Thermogramme unter `0,5 s` verlässlich auswertet. Dafür werden drei Fragen geprüft:
* Trennt die Kombination aus White-Top-Hat, MAD-Statistik und Gefäßfilter lokale Entzündungen sicherer vom Hintergrund als eine globale Otsu-Schwelle ($p < 0{,}01$)?
* Bleibt die 42-stufige Berechnung dank `AVX2` ohne Grafikkarte über alle drei Kameraauflösungen (`320×240` bis `1440×1080 px`) im Schnitt unter `500 ms`?
* Lassen sich über direkte 16-Bit-Rohdaten alle drei Kameraklassen mit unter `1,0 K` Abweichung vergleichen und reale Effekte wie ein Kälte-Wassertest oder abschirmende Verbände und Strümpfe sauber erfassen?

---

## 2. Grundlagen, Materialien und Methoden

### 2.1 Infrarot-Radiometrie, 16-Bit-FLIR-FFF-Dekodierung und spektrale Kalibrierung
Über das Stefan-Boltzmann-Gesetz $M(T) = \varepsilon \cdot \sigma \cdot T^4$ ($\varepsilon \approx 0{,}98$ für unbedeckte Haut im LWIR-Band `8–14 µm`) kompensiert die Workstation abweichende Emissionsgrade und reflektierte Umgebungstemperatur $T_{\text{refl}}$ radiometrisch. Um Falschfarben- und Farbbalken-Artefakte auszuschließen, dekodiert das Auswertewerkzeug bei allen Praxisaufnahmen die binär eingebetteten FLIR-`APP1`-Segmente (`FFF`) samt `CameraInfo`-Planck-Konstanten ($R_1, B, F, O, R_2$). Die effektive Detektorwellenlänge $\lambda_{\text{eff}} \approx 14387{,}77\,\mu\text{m}\cdot\text{K}/B$ belegt die unterschiedlichen Spektralbänder: `FLIR Edge Pro` (`10,18 µm`, LWIR), `FLIR T1020` (`9,98 µm`, HD-LWIR) und `FLIR GF346` (`4,60 µm`, gekühlt MWIR). Für die Pipeline-Vergleiche werden alle 16-Bit-Temperaturfelder linear von `[20,0 °C, 38,0 °C]` auf 8-Bit-Graustufen (`14,17 LSB/K`) abgebildet.

### 2.2 Biophysikalischer Wärmetransport und deterministische Bildverarbeitung
Gemäß Pennes-Bioheat-Gleichung bilden fokale Entzündungen einen radialen Diffusionskranz ($\nabla^2 T \ll 0$), während Varizen entlang linearer Achsen erwärmen. Nach Armstrong et al. und IWGDF gilt $\Delta T \ge 2{,}2\,\text{K}$ als Warnschwelle; Gefäßterritorien orientieren sich an Taylor & Palmer. Algorithmisch kombiniert IGNITE Otsu-Binarisierung, 2-Pass-Chamfer-$L_2$-Erosion, White-Top-Hat, Hampel-MAD ($O(N)$-Histogramm) und Frangi-Hesse-Eigenwertfilterung unter DIN EN ISO 13485, IEC 62366-1 und DSGVO Art. 9, 25 & 30.

### 2.3 Systemarchitektur, 42-Stufen-Go/AVX2-Kern und C#-Workstation
![5-Schichten-Systemarchitektur](images/jufo_architektur_5tier_v5.png)
![42-Stufen-Pipeline kompakt](images/jufo_pipeline_kompakt_8stufen.png)
![Workstation Multi-ROI & Stefan-Boltzmann-Kalibrierung](images/jufo_workstation_roi_kalibrierung.png)

### 2.4 Versuchsaufbau, Testkollektive und Datenschutzprotokoll
1. **Vorfuß-Testreihe (`n = 21`) & Ground-Truth (`n = 9`):** `1440×1080 px` (`test-data/bild (1..21).jpeg`), Auswertung mittels Dice, IoU, Sensitivität, Präzision und gepaartem Wilcoxon-Test.
2. **Klinische Praxiskohorte I (30.10.2026, `FLIR Edge Pro`):** `n = 12` anonymisierte Patienten (`118` Dateien: `92` FLIR-Thermogramme, davon `91` FFF-auswertbar, `23` Duplex-Ultraschallbilder, `3` Videos) aus dem Venenzentrum Pforzheim (Dr. med. Thomas Weiler).
3. **Multi-Kamera- & Provokationskohorte II (02.12.2026, `FLIR T1020` & `FLIR GF346`):** `95` Aufnahmen (`48` IR + `47` DC) in Zusammenarbeit mit dem Venenzentrum Pforzheim (Dr. med. Thomas Weiler) und einem Vertriebsrepräsentanten für Teledyne-FLIR-Industriethermografie (`M2-P01` bis `M2-P06`, `M2-MACRO-PALM`, Testaufnahmen). Alle 5 Gesichts- und 4 Becken-/Gesäßaufnahmen sind gesperrt; sichtbare Extremitäten und Handregionen werden anatomisch eng zugeschnitten sowie datenschutzkonform pseudonymisiert dargestellt.
4. **Automatisierte Workstation-Verifikation:** Go-Tests und `20` C#-Assertions gegen die Release-Workstation inkl. 4-s-Live-Starttest.

---

## 3. Ergebnisse

### 3.1 Erkennungsleistung auf Vorfuß-Thermogrammen, Laufzeit & Workstation-Tests
* **21 / 21 (100 %)** erkannte Vorfuß-Entzündungen als `INFLAMMATION` (`CRITICAL`); auf `n = 9` Ground-Truth-Masken `Mean Dice = 0,5199`, `Mean IoU = 0,3536`, `Mean Sensitivity = 0,4027`, `Mean Precision = 80,78 %` (vs. `0,0043` Otsu-Baseline, Wilcoxon $p = 0{,}0046$).
* Mittlere Rechenzeit auf `1440×1080 px`: **`248,1 ms`** (`179,9 ms` im 2D-Pfad, davon `31,2 ms` AVX2-Morphologie; 3D-Rekonstruktion `+307,0 ms`).
* **20 / 20** bestandene C#-Assertions (`Multi-ROI` `5/5`, `Geometrie` `3/3`, `Mirror-ROI` `2/2`, `5-Zonen-Symmetrie` `2/2`, `SQLite & SHA-256` `4/4`, `3D-XYZ & XSS-freies Headless-PDF 86,7 KB` `4/4`).

![Ground-Truth-Auswertung](images/jufo_gt_validation_9bilder.png)
![Hallux-Detektion vs. Ground-Truth](images/testdaten_hallux_entzuendung_grid.png)
![42-Stufen-Laufzeitprofil](images/jufo_42stufen_laufzeitprofil.png)

### 3.2 Klinische Facharzt-Kohorte I (30.10.2026, `n = 12` Patienten)
![Klinische Kohorte I](images/jufo_klinische_studie_12patienten.png)

### 3.3 3-Klassen-Kamerabenchmark über 139 reale 16-Bit-FFF-Thermogramme

| Messgröße | `FLIR Edge Pro` (30.10.) | `FLIR T1020` (02.12.) | `FLIR GF346` (02.12.) |
| :--- | :---: | :---: | :---: |
| Detektortyp | Ungekühlt LWIR (`10,18 µm`) | Ungekühlt LWIR (`9,98 µm`) | Gekühlt MWIR (`4,60 µm`) |
| Anzahl / Auflösung | `91` / `640×480` (`0,31 MP`) | `17` / `1024×768` (`0,79 MP`) | `31` / `320×240` (`0,08 MP`) |
| Go/AVX2 2D (Mittel / Med.) | `104,7` / `89,3 ms` | `239,4` / `208,6 ms` | `24,0` / `22,1 ms` |
| Go/AVX2 + 3D-Mesh (`n=5`) | `122,31 ms` | `300,13 ms` | `29,94 ms` |
| Rauschboden $\sigma_{\text{skin}}$ | `5,6 mK` | `4,4 mK` | `28,4 mK` |
| Kantensteilheit P95 $\|\nabla T\|$ | `0,283 K/px` | `0,279 K/px` | `0,600 K/px` |
| Frangi-Gefäßfläche | `68,03 %` | `74,86 %` | `57,30 %` |
| Kontrast $\Delta T_{\text{max-med}}$ | `3,96 K` | `4,36 K` | `4,00 K` |
| Bestätigte Hotspots | `22,0 %` (`0,24`/Bild) | `35,3 %` (`0,47`/Bild) | `0,0 %` (Plateau) |

![3-Klassen-Kamerabenchmark](images/jufo_3kamera_sensor_benchmark.png)

Über `15` zeitlich gepaarte Aufnahmen ($\Delta t \le 120\,\text{s}$) zwischen `T1020` und `GF346` beträgt die Korrelation $r(T_{\max}) = 0{,}8510$ ($\text{MAE} = 0{,}888\,\text{K}$, $\text{Bias} = +0{,}839\,\text{K}$); bei engem Ausschnitt liegt die Abweichung unter `0,1 K` (`M2-P01`: `+0,03 K`; `M2-P03`: `-0,07 K`).

### 3.4 Hand-Kälteprovokation (`M2-P01`), Bein-Venen & perioperativer Verlauf (`M2-P03` bis `M2-P06`)
* **`M2-P01` (Kälte-Wassertest bei Schmerzen am rechten Zeigefinger):** In der senkrechten palmaren Baseline (`08:59`) liegt der rechte Zeigefinger mit `31,97 °C` (`T1020`) bzw. `31,35 °C` (`GF346`) um `+4,67 K` bzw. `+5,82 K` über der linken Kontrolle (`27,30 °C` / `25,53 °C`). Nach Benetzung (`09:01–09:02`) fallen beide Finger auf `25,16` vs. `23,06 °C` (`+2,10 K`, `T1020`) bzw. `25,79` vs. `22,41 °C` (`+3,38 K`, `GF346`) und behalten 2 min später (`09:03–09:04`) eine Seitendifferenz von `+2,69 K` (`25,24` vs. `22,55 °C`, `T1020`) bzw. `+3,09 K` (`26,52` vs. `23,43 °C`, `GF346`; Tropfenminima bis `16,8–18,6 °C`) bei symmetrischen Handmitten in `FLIR5036` (`29,45` vs. `29,55 °C`, `-0,10 K`).
* **`M2-P03` bis `M2-P06` & `M2-MACRO-PALM`:** Bei `M2-P03` (leichte Krampfadern) messen `T1020` (`34,39 °C`) und `GF346` (`34,67 °C`) übereinstimmend bei `79,4 %` Frangi-Gefäßabdeckung. Bei derselben Person im perioperativen Verlauf (`M2-P05` `10:41` vs. `M2-P06` `11:42–11:46`) steigt der Seitenkontrast $\Delta T_{P95}$ zwischen gerötetem, hautmarkiertem Bein (`34,56 °C` max) und bestrumpftem Gegenbein auf `1,78 K` (`IR_0245`). `M2-MACRO-PALM` (`IR_0221`) löst Palmarlinien bis `35,49 °C` auf.

![M2-P01 Kälte-Wassertest Zeigefinger](images/jufo_m2p01_kaeltetest_zeigefinger.png)
![Cross-Kamera-Vergleich mit ROI-Messboxen](images/jufo_t1020_vs_gf346_highlights_zensiert.png)
![Klinischer ROI-Atlas 02.12.2026](images/jufo_klinische_faelle_20261202_roi_atlas.png)
![Zusammenführung der 3 Arbeitswelt-Säulen](images/jufo_arbeitswelt_3saeulen_uebersicht.png)

---

## 4. Ergebnisdiskussion

Die Messwerte bestätigen alle drei Forschungsfragen, zeigen aber auch klare Grenzen. Bei den Vorfuß-Aufnahmen steigt der Dice-Wert von `0,0043` auf `0,5199` (`80,78 %` Präzision, `21 / 21` erkannte Entzündungen). Dass die Sensitivität bei `0,4027` liegt, ist durch den strengen Schwellwert gewollt, um Fehlalarme am Arbeitsplatz zu vermeiden. In Stufe~41 (Unterdrückung flacher Wärmepolster) zeigt sich bei der kleineren `GF346`-Auflösung (`320×240 px`) und fester `18 K`-Skala allerdings eine Grenze: Breite Venenerwärmungen ohne spitzen Kern werden komplett herausgefiltert (`0 %` Hotspots), weshalb der `KernelFactor` künftig an die Pixelauflösung angepasst werden muss.

Bei der Rechengeschwindigkeit liegen alle Kameras ohne Grafikkarte sicher unter einer halben Sekunde (`24,0–239,4 ms`). Überraschend ist der Vergleich im Praxisnutzen: Durch interne Hochskalierung rauscht die kleine `Edge Pro` mit `5,6 mK` kaum mehr als die teure `T1020` (`4,4 mK`), während die ungeglättete `GF346` zwar schärfere Kanten (`0,600 K/px`), aber auch mehr Pixelrauschen (`28,4 mK`) besitzt. Für normale Vorsorgeuntersuchungen im Betrieb genügt also bereits eine günstige LWIR-Kamera. Schließlich belegen Verbände (`-3,3 K`), Füßlinge und Strümpfe, dass Textilien vor jeder Messung abgelegt werden müssen. Beim Kälte-Wassertest (`M2-P01`) und bei `M2-P05/M2-P06` misst IGNITE die Temperaturunterschiede zuverlässig, die eigentliche ärztliche Diagnose bleibt aber Aufgabe des Facharztes.

---

## 5. Zusammenfassung und Ausblick

**IGNITE** verbindet schnelle Bildverarbeitung (`Go 1.24 + AVX2`, `24–239 ms`), anpassbare `Lua-5.1`-Regeln und eine `C#`-Workstation zu einem lokal lauffähigen Screening-Werkzeug für Steharbeitsplätze, Venenprobleme und Kälteuntersuchungen an den Händen. Als nächste Schritte sind ein direkter Praxistest in einem Betrieb mit S3-Sicherheitsschuhen, die automatische Anpassung von Stufe~41 an Kameras mit kleiner Auflösung und die direkte Live-Anbindung einer USB-C-Kamera geplant.

---

## 6. Quellen, Unterstützungsleistungen & Anhang

* **Förderung und Danksagung:** Die Untersuchungen wurden gefördert im Programm *mikromakro* der Landesstiftung Baden-Württemberg (Projekt-Nr. 1.46.700.301 – BildanalyseEntzündung). Wir möchten uns beim Venenzentrum Pforzheim bei Dr. med. Thomas Weiler für die Möglichkeit, IR- und RGB-Aufnahmen zu machen, und bei der Ausbildungswerkstatt der STÖBER Antriebstechnik GmbH + Co. KG (Ausbildungsmeister Hartmut Peichl) für Anpassungen der Versuchsapparaturen bedanken.
* **Quellen:** 29 bibliografische Einträge in [quellen.bib](quellen.bib) (inkl. `BMAS BKV Nr. 2104`, `BAuA`, `DGUV 212-007`, `ASR A1.5/1,2`, `ArbSchG/ArbMedVV`, `IWGDF`, `Armstrong et al.`, `Bonner Venenstudie`, `DIN EN ISO 13485`, `IEC 62366-1`, `DSGVO`).
* **Weitere Unterstützungsleistungen:** Vertriebsrepräsentant für Teledyne-FLIR-Industriethermografie (`T1020` & `GF346`), Hilda-Gymnasium Pforzheim sowie freie Open-Source-Software.
* **Anhang A.1 & A.2:** Vollständige Falltabellen (`P01–P12`, `M2-P01–M2-P06`) und die KI-Transparenzabgrenzung (ausschließlich für das visuelle Styling eingesetzt, sonst nicht) sind in [SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf](SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf) und [IGNITE_Dokumentation_HildaHector_2026.docx](IGNITE_Dokumentation_HildaHector_2026.docx) enthalten.
