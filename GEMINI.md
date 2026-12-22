# GEMINI.md — Agent Context

Lies zuerst **[AGENTS.md](AGENTS.md)** und **[README.md](README.md)**.

## Kurzüberblick
- **Aktive App:** reines **Go** (`core/cmd/ignite-live/` → `core/ignite-live.exe`), **0 Python**, **0 externe Go-Pakete**, Google-Light-Oberfläche im lokalen Browser (`Bild`, `Video`, `Kamera`).
- **Funktionen:** `Live-Übersicht` (2×2), `Adern & Hotspots` (maskierter Umgebungsvergleich + Zaun-Regel: Blau = Ader, Rot = Hotspot), `Links vs. Rechts` (Spiegelvergleich `≥ 2,2 °C` bei FLIR 16-Bit).
- **Archiv:** Frühere `.NET 10` WPF / Python / Rust / Lua / 3D / Web-Version liegt unverändert im Git-Tag `v12.5.0`.
- **Datenschutz:** `BilderArzt/`, `BilderArzt_20261202/` und `BilderArzt_Verschluesselt.zip` niemals löschen, committen oder `LOCKED_FACE`/`LOCKED_GROIN` zeigen.
