# IGNITE · Druckanleitung für die 6 fühlbaren 3D-Wärmereliefs (Jugend forscht 2026)

Alle sechs STL-Dateien im Ordner `3d_models_relief/` wurden direkt aus den realen Infrarot-Messdaten erzeugt (`trimesh` geprüft: **100 % wasserdicht / watertight**, **434.172 Dreiecke** je Platte, Maße **`150,0 × 126,0 mm`**, flacher Boden ohne Stützstruktur). Warme bzw. entzündete Hautbereiche wachsen plastisch bis **`18,2 mm`** in die Höhe, sodass man Entzündungen, Kälteunterschiede und Krampfadern direkt mit den Fingern ertasten kann.

---

## Übersicht der 6 Modelle

| Nr. | STL-Datei | Messbasis | Außenmaße [mm] | Volumen [cm³] | PLA ca. [g] | Was man am Stand fühlen kann |
| :--- | :--- | :--- | :---: | :---: | :---: | :--- |
| **01** | `01_hallux_entzuendung_vergleich.stl` | `test-data/bild (11).jpeg` | `150,0 × 126,0 × 16,68` | `99,27` | `~51,7 g` | Entzündeter linker Großzeh steigt steil als Hotspot-Gipfel über die kühleren rechten Zehen hinaus |
| **02** | `02_vorfuss_tophat_fokus.stl` | `test-data/bild (1).jpeg` | `150,0 × 126,0 × 17,31` | `107,88` | `~56,2 g` | Durch White-Top-Hat herausgehobener fokaler Entzündungsdom über dem Vorfuß-Plateau |
| **03** | `03_haende_baseline_zeigefinger.stl` | `M2-P01 / FLIR5032.jpg` (`T1020`, 16-Bit) | `150,0 × 126,0 × 17,53` | `115,12` | `~60,0 g` | Rechter Zeigefinger (`31,97 °C`) deutlich höher und wulstiger als der kühlere linke (`27,30 °C`, `+4,67 K`) |
| **04** | `04_haende_kaelte_wassertest.stl` | `M2-P01 / FLIR5034.jpg` (`T1020`, 16-Bit) | `150,0 × 126,0 × 18,20` | `110,48` | `~57,5 g` | Nach dem Kälte-Wassertest fallen beide Finger ab, der rechte Zeigefinger bleibt aber spürbar höher (`+2,10 K`) |
| **05** | `05_krampfadern_unterschenkel_venen.stl` | `M2-P03 / FLIR5046.jpg` (`T1020`, 16-Bit) | `150,0 × 126,0 × 17,01` | `114,16` | `~59,5 g` | Längliche Venenrücken entlang beider Unterschenkel (Gegenbeispiel zu runden Entzündungsgipfeln) |
| **06** | `06_ulcus_postop_entzuendungspeak.stl` | `P02 / FLIR_20261030_083413_858.jpg` (16-Bit) | `150,0 × 126,0 × 17,74` | `102,96` | `~53,6 g` | Postoperativer Ulcus-Entzündungsberg (`36,1 °C`, `+9,6 K`) im starken Anstieg über dem kühleren Knöchel |

*(Vor dem Textschild unten rechts sitzt auf jeder Platte eine 4-stufige Tast-Skala bei `5,2 / 8,5 / 12,2 / 16,2 mm` von kalt nach heiß.)*

---

## Empfohlene Slicer-Einstellungen (Bambu Studio / PrusaSlicer / Cura)

- **Schichthöhe:** `0,16 mm` (für besonders glatte Gipfel gern mit *Adaptiver Schichthöhe* auf `0,12 mm` an den Übergängen; Standard `0,20 mm` funktioniert ebenfalls sauber)
- **Düse:** `0,4 mm`
- **Wandlinien:** `3` Perimeter
- **Füllung (Infill):** `15 %` Gyroid (für alle 6 Platten zusammen werden ca. **340 g PLA** benötigt)
- **Stützstruktur (Supports):** **AUS** (alle Flanken und die geprägte Schrift sind ohne Überhang modelliert)
- **Brim / Raft:** nicht nötig (abgerundeter `150 × 126 mm` Flachsockel haftet großflächig auf PEI-Platten)

---

## Farbwechsel-Tipp (Inferno-Wärmebild-Look mit AMS oder `M600`-Pause)

Wer die Platten nicht nur einfarbig, sondern genau wie das Wärmebild in **Inferno-Farben** drucken möchte, setzt im Slicer auf diesen Z-Höhen einen Filamentwechsel:

| Höhe `Z` [mm] | Ebene bei `0,16 mm` | Filament-Farbe | Dargestellter Bereich |
| :---: | :---: | :--- | :--- |
| `0,00 – 3,20 mm` | Schicht `1 – 20` | **Schwarz / Tiefblau** | Grundsockel & Raumhintergrund |
| `3,20 – 6,40 mm` | Schicht `21 – 40` | **Violett / Dunkellila** | Kühle Hautpartien, Museumsrahmen & Prägeschrift |
| `6,40 – 10,40 mm` | Schicht `41 – 65` | **Rot / Magenta** | Normal temperierte Hautbereiche |
| `10,40 – 14,40 mm` | Schicht `66 – 90` | **Orange** | Deutlich erwärmte Areale & Venenzüge |
| `14,40 – 18,20 mm` | Schicht `91 – 114` | **Gelb (oder Weiß)** | Entzündungsherde / Hotspot-Gipfel |

Auch ein **2-Farb-Druck** sieht schon sehr stark aus: `0,0–6,2 mm` in Matt-Schwarz/Anthrazit (Sockel, Rahmen, Hintergrund) und ab `6,2 mm` in Seiden-Orange oder Signalgelb.
