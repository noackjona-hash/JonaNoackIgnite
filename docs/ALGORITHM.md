# Algorithmus — IGNITE Live (einfache Go-Version)

> Die frühere 42-Stufen-Pipeline (inkl. 3D-Winkelkorrektur, Frangi-Filter und Lua-Regeln) ist vollständig im Git-Tag **`v12.5.0`** archiviert. Dieses Dokument beschreibt den aktuellen, schlichten und frei erklärbaren Code in [`core/cmd/ignite-live/`](../core/cmd/ignite-live/).

## 1. Daten einlesen (`flir.go`)
- Bei **16-Bit-FLIR-JPEGs** liest der reine Go-Decoder die eingebetteten Rohdaten und Planck-Konstanten (`R1`, `R2`, `B`, `F`, `O`, Emissionsgrad, reflektierte Temperatur) direkt in eine Temperatur-Matrix in **°C** aus. Dadurch stören weder eingebrannte Farbskalen noch Temperaturzahlen.
- Bei normalen Bildern, Videos oder Webcam-Frames wird direkt das Graustufenbild (`0–255`) verwendet.

## 2. Adern & Hotspots (`analyze.go`)
1. **Glätten & Haut maskieren:** Leichtes Box-Blur (Radius `2`), danach Otsu-Schwellenwert + morphologisches Öffnen (Radius `2`), um den kühlen Raum auszublenden.
2. **Lokaler Umgebungsvergleich:** Für jeden Hautpixel wird der gewichtete Mittelwert seiner direkten Umgebung berechnet — **es zählen nur Hautpixel** (der kalte Raum wird ignoriert). So entstehen an dünnen Knöcheln keine Block-Artefakte.
3. **„Zaun-Regel“:** Zusammenhängende Regionen über der Schwelle (Standard `18`, Mindestgröße `50 px` bei `320×240`) werden über den Formfaktor getrennt:

   $$\text{Zaun-Zahl} = \frac{\text{Umfang}^2}{4\pi \cdot \text{Fläche}}$$

   - Ein perfekter Kreis hat den Wert `1,0`.
   - Werte **`≥ 2,5`** (Standard) sind länglich/geschlängelt → **Krampfader (Blau `#1A73E8`)**.
   - Werte **`< 2,5`** sind kompakt → **Hotspot (Rot `#EA4335`)**.

## 3. Rechts-Links-Vergleich (`analyze.go`)
1. Das Bild wird an der verschiebbaren Linie `Mitte` (Standard `50 %`) geteilt.
2. Die rechte Hälfte wird horizontal gespiegelt und auf die linke gelegt.
3. Es wird nur dort verglichen, wo **auf beiden Seiten Haut** ist — zusätzlich um `3 px` nach innen erodiert, damit kleine Verschiebungen am Beinrand keinen falschen Alarm auslösen.
4. Überschreitet `|Links − Rechts|` die Grenze (Standard **`2,2 °C`** bei FLIR-Daten; bei normalen Bildern ohne °C eine einfache Helligkeits-Skala), wird die Stelle **Rot (`#EA4335`)** markiert.

## 4. Bekannte Grenzen
- Der Spiegel-Vergleich ist für **frontale, symmetrische Aufnahmen** (z. B. `IR_0203.jpg`) gedacht; bei seitlichen Aufnahmen (`IR_0229.jpg`) liegen beide Beine schräg übereinander.
- Die Zaun-Regel beschreibt ausschließlich die **Form** warmer Flächen — sie ist **keine medizinische Diagnose**.
