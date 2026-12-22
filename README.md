<div align="center">

<img src="icon/LogoRund.png" width="84" alt="IGNITE Logo" />

# IGNITE

**Einfache, lokale Echtzeit-Wärmebildanalyse in reinem Go (ohne Python)**

*Jugend forscht 2026 · Fachgebiet Arbeitswelt · Hilda-Gymnasium Pforzheim · Jona Noack*

</div>

---

## Was dieses Programm macht

**IGNITE Live** (`core/ignite-live.exe`) ist eine einzige ausführbare Datei in reinem **Go** (ohne Python, ohne externe Go-Pakete, ohne Cloud). Nach dem Start öffnet sich lokal im Browser (`http://127.0.0.1:<port>`) eine schlichte Google-Light-Oberfläche mit **Bild**, **Video** und **Live-Kamera**.

Es gibt genau **3 Ansichten**:

1. **Live-Übersicht** — 2×2-Ansicht mit Wärmebild, Adern & Hotspots, Rechts-Links-Vergleich und 3 großen Kennzahlen (*Krampfadern*, *Hotspots*, *Max. L/R-Diff*).
2. **Adern & Hotspots** — markiert Stellen, die deutlich wärmer sind als ihre direkte Haut-Umgebung (der kalte Raum wird ignoriert). Die einfache **„Zaun-Regel“** (`Umfang² / (4π · Fläche)`) trennt:
   - **Blau** (`≥ 2,5`): längliche, geschlängelte Bereiche (z. B. Krampfadern)
   - **Rot** (`< 2,5`): runde, kompakte Bereiche (Hotspots)
3. **Links vs. Rechts** — teilt das Bild an einer verschiebbaren Mittellinie, spiegelt die rechte Seite auf die linke und vergleicht nur überlappende Haut (3 px vom Rand abgezogen gegen falsche Rand-Alarme). Abweichungen ab **2,2 °C** (bei echten FLIR-Daten) werden **rot** markiert.

> **Wichtiger Hinweis:** Das Programm ist ein Demonstrations- und Hilfswerkzeug für Jugend forscht — **kein Medizinprodukt und kein Arzt-Befund**.

---

## Woher die Bilder stammen (Datenschutz)

Die klinischen Wärmebilder liegen **ausschließlich lokal** und sind in Git gesperrt (`.gitignore` + CI Privacy Guard):

- **`BilderArzt/`** — Venenzentrum Pforzheim (Dr. med. Thomas Weiler), Aufnahme `30.10.2026`, `FLIR Edge Pro`
- **`BilderArzt_20261202/`** — Venenzentrum Pforzheim (Dr. med. Thomas Weiler), Aufnahme `02.12.2026`, `FLIR T1020` & `FLIR GF346`
- **`BilderArzt_Verschluesselt.zip`** — lokales verschlüsseltes Archiv (nicht in Git)
- **`test-data/`** — ergänzende Testbilder (Herkunft im Forschungsbericht nicht abschließend dokumentiert; in der Präsentation werden vorrangig die belegten Venenzentrum-Aufnahmen verwendet)

`core/cmd/ignite-live/flir.go` liest die eingebetteten **16-Bit-FLIR-FFF-Rohdaten** direkt in **°C** aus — ohne eingebrannte Farbskala oder Temperaturzahlen im Bild.

---

## Verifizierte Testergebnisse (`Venenzentrum Pforzheim`, `02.12.2026`, `FLIR GF346`)

| Aufnahme | Temperatur (2.–99,5. Perzentil) | Adern (blau) | Hotspots (rot) | L/R Ø | Max. Diff | Rechenzeit (`Analyze`) |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| `IR_0229.jpg` (`320×240`, seitlich) | `21.3–32.9 °C` | `2` | `6` | `30.2 / 29.0 °C` | `5.2 °C` | `11.92 ms` (`84 FPS`) |
| `IR_0203.jpg` (`320×240`, frontal) | `19.6–34.2 °C` | `1` | `8` | `32.3 / 31.7 °C` | `4.8 °C` | `11.98 ms` (`83 FPS`) |

End-to-End über die lokale HTTP-API (`/api/analyze` inkl. FLIR-Dekodierung, Analyse und 4 JPEG-Antworten): **`32.7 ms` (`30.6 FPS`)** auf `IR_0203.jpg`.

**Bekannte Grenzen:**
- Der Spiegel-Vergleich funktioniert am besten bei **frontalen, symmetrischen Aufnahmen** wie `IR_0203.jpg` (bei seitlichen Aufnahmen wie `IR_0229.jpg` überlappen die Beine schräg).
- Bei normalen Bildern, Videos oder Webcams ohne 16-Bit-FLIR-Daten wird eine einfache Helligkeits-Skala statt echter °C verwendet.
- Eine physische Live-Kamera war beim letzten Test nicht angeschlossen.

---

## Starten & selbst bauen

```powershell
# Direkt starten (öffnet den Browser lokal auf 127.0.0.1)
.\core\ignite-live.exe

# Einzelbild ohne Browser prüfen
.\core\ignite-live.exe -ir="pfad/zum/waermebild.jpg" -out="ausgabe" -bench=50

# Neu kompilieren (benötigt nur Go, keine Zusatzpakete)
cd core
go vet ./...
go build -ldflags="-s -w" -o ignite-live.exe ./cmd/ignite-live
```

---

## Ordnerstruktur

```text
JonaNoackIgnite/
├── core/
│   ├── cmd/ignite-live/
│   │   ├── main.go          # Lokaler HTTP-Server & CLI-Testmodus
│   │   ├── flir.go          # 16-Bit-FLIR-FFF-Decoder (echte °C) + Inferno-Farbtabelle
│   │   ├── analyze.go       # Hautmaske, Umgebungsvergleich, Zaun-Regel, L/R-Spiegelung
│   │   └── web/index.html   # Eingebettete Google-Light-Oberfläche (Bild, Video, Kamera)
│   ├── go.mod / go.sum
│   └── ignite-live.exe      # Vorkompilierte Windows-Datei (reines Go)
├── docs/                    # Schriftliche Arbeit (PDF/LaTeX/Word) & Doku
├── images/                  # Abbildungen für die Dokumentation
├── presentation/            # Standplakat & Vortragsunterlagen
├── icon/                    # Logo-Dateien
├── test-data/               # Testbilder
├── BilderArzt/              # LOKAL (gitignored): Venenzentrum 30.10.2026
├── BilderArzt_20261202/     # LOKAL (gitignored): Venenzentrum 02.12.2026
└── BilderArzt_Verschluesselt.zip # LOKAL (gitignored): verschlüsseltes Archiv
```

> **Archiv:** Die frühere größere Version (C# `.NET 10` WPF Desktop-Workstation, Python-Suite, Rust-FFI, Lua-Regeln, 42-Stufen-Pipeline, 3D-Modelle, Projektwebseite) ist vollständig im Git-Tag **[`v12.5.0`](https://github.com/noackjona-hash/JonaNoackIgnite/releases/tag/v12.5.0)** gesichert.

---

## Förderung & Dank

Die Untersuchungen wurden gefördert im Programm *mikromakro* der Landesstiftung Baden-Württemberg (Projekt-Nr. `1.46.700.301` – BildanalyseEntzündung). Vielen Dank an Dr. med. Thomas Weiler (Venenzentrum Pforzheim) für die Möglichkeit, IR- und RGB-Aufnahmen zu machen, sowie an die Ausbildungswerkstatt der STÖBER Antriebstechnik GmbH + Co. KG (Ausbildungsmeister Hartmut Peichl) für Anpassungen der Versuchsapparaturen.
