# AGENTS.md — Projekt-Leitfaden für IGNITE (Schlanke Go-Version)

> **Wichtig:** Das Repository wurde bewusst radikal verschlankt (ohne Python, ohne C#-WPF-Desktop-App, ohne Rust-FFI, ohne 3D-Rekonstruktion, ohne Lua). Der frühere Komplettstand ist im Git-Tag **`v12.5.0`** archiviert.

## 1. Kernmission & Architektur

- **Projekt:** IGNITE — Jugend forscht 2026 (Arbeitswelt), Hilda-Gymnasium Pforzheim, Jona Noack.
- **Einzige aktive Anwendung:** [`core/cmd/ignite-live/`](core/cmd/ignite-live/) → kompiliert ohne externe Pakete zu **`core/ignite-live.exe`**:
  - `main.go`: Embedded HTTP-Server (`127.0.0.1:<port>`), JSON/JPEG-Endpoint `POST /api/analyze`, CLI-Testmodus (`-ir`, `-out`, `-bench`).
  - `flir.go`: Reiner Go-Decoder für 16-Bit-FLIR-FFF-JPEGs (echte °C-Matrix nach Planck) + Fallback für normale JPG/PNG + Inferno-LUT.
  - `analyze.go`:
    1. Glätten + Otsu-Hautmaske (`morphOpen`).
    2. Lokaler Haut-Umgebungsvergleich (`boxBlurFloat` nur über Hautpixel — kalter Raum zählt nicht).
    3. **Zaun-Regel** (`Umfang² / (4π · Fläche)`): länglich (`>= 2,5`) = **Krampfader (Blau `#1A73E8`)**, rund = **Hotspot (Rot `#EA4335`)**.
    4. **Links-Rechts-Vergleich**: Teilen an `Mitte`, rechte Hälfte spiegeln, 3 px Rand abziehen (`morphErode`), `|L − R| >= Grenze` (`2,2 °C` bei FLIR) = **Rot `#EA4335`**.
  - `web/index.html`: Offline eingebettete Google-Light-Oberfläche (`Live-Übersicht`, `Adern & Hotspots`, `Links vs. Rechts`) mit `Bild`, `Video` und Live-`Kamera`.

## 2. Datenschutz (strikt verbindlich!)

- **`BilderArzt/`**, **`BilderArzt_20261202/`** und **`BilderArzt_Verschluesselt.zip`** bleiben **immer lokal & unberührt** (`0` Dateien in Git).
- Niemals `LOCKED_FACE`- oder `LOCKED_GROIN`-Aufnahmen anzeigen, exportieren oder committen.
- Keine privaten E-Mail-Adressen oder Konferenz-Links in Dateien oder Antworten übernehmen.

## 3. Build & Test

```powershell
cd core
go mod tidy
go vet ./...
go build -ldflags="-s -w" -o ignite-live.exe ./cmd/ignite-live
```

Einzelbild-Check (mit freigegebenem, nicht-personenbezogenem Motiv):
```powershell
.\core\ignite-live.exe -ir="pfad/zum/waermebild.jpg" -out="ausgabe" -bench=50
```

## 4. Coding-Regeln

- **Einfach & frei erklärbar halten:** Keine unnötigen Frameworks, keine externen Abhängigkeiten, kein Python, keine künstliche Komplexität.
- **Keine Halluzinationen:** Nur gemessene Werte und belegte Datenherkunft (Venenzentrum Pforzheim) angeben.
- **Kein Arzt-Befund:** Deutlich als Jugend-forscht-Demonstrationswerkzeug kennzeichnen.
