#!/usr/bin/env bash
# ==============================================================================
# rebuild_docs.sh — Rebuilds the IGNITE Jugend forscht 2026 / Hilda-Hector Docs
# Outputs:
#   - docs/SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.pdf  (XeLaTeX + BibTeX)
#   - docs/IGNITE_Dokumentation_HildaHector_2026.docx (Pandoc + Hector template)
# ==============================================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
DOCS_DIR="$REPO_ROOT/docs"
TEX_BASE="SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT"
TEX_FILE="$DOCS_DIR/${TEX_BASE}.tex"
PDF_FILE="$DOCS_DIR/${TEX_BASE}.pdf"
AUX_FILE="$DOCS_DIR/${TEX_BASE}.aux"
DOCX_FILE="$DOCS_DIR/IGNITE_Dokumentation_HildaHector_2026.docx"

WITH_FIGURES=0
CLEAN_AUX=0
BUILD_WORD=1
AUTO_SYNC=1
BACKUP_WIN_DIR="${IGNITE_BACKUP_DIR:-G:\\JonaNoackIgnite_Backup_2026-12-09}"

usage() {
  cat <<'EOF'
Verwendung: scripts/rebuild_docs.sh [OPTIONEN]

Optionen:
  --with-figures, --all   Erzeugt vorab sämtliche Publikations-Abbildungen, Diagramme
                          und 3D-Relief-Vorschaubilder neu (inkl. images/-Spiegelung).
  --clean                 Entfernt vorherige LaTeX-Hilfsdateien (.aux/.log/.bbl/...)
                          in docs/ vor der Neukompilierung.
  --no-word               Überspringt den Word-Build (.docx).
  --no-sync               Überspringt die automatische Backup-Synchronisation auf G:\
                          (Standard: aktiv, Ziel über IGNITE_BACKUP_DIR anpassbar).
  -h, --help              Zeigt diese Hilfe an.
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --with-figures|--all)
      WITH_FIGURES=1
      shift
      ;;
    --clean)
      CLEAN_AUX=1
      shift
      ;;
    --no-word)
      BUILD_WORD=0
      shift
      ;;
    --no-sync)
      AUTO_SYNC=0
      shift
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      echo "[FEHLER] Unbekannte Option: $1" >&2
      usage >&2
      exit 2
      ;;
  esac
done

detect_python() {
  for cand in python3 python; do
    if command -v "$cand" >/dev/null 2>&1; then
      if "$cand" -c "import sys; assert sys.version_info >= (3, 10)" >/dev/null 2>&1; then
        echo "$cand"
        return 0
      fi
    fi
  done
  return 1
}

to_native_path() {
  if command -v cygpath >/dev/null 2>&1; then
    cygpath -m "$1"
  else
    printf '%s' "$1"
  fi
}

if [[ -n "${LOCALAPPDATA:-}" ]]; then
  LOCAL_BIN_ROOT="$(cygpath -u "$LOCALAPPDATA" 2>/dev/null || printf '%s' "$LOCALAPPDATA")"
  for extra_dir in \
    "$LOCAL_BIN_ROOT/Programs/MiKTeX/miktex/bin/x64" \
    "$LOCAL_BIN_ROOT/Microsoft/WinGet/Links" \
    "$LOCAL_BIN_ROOT"/Microsoft/WinGet/Packages/JohnMacFarlane.Pandoc_* \
    "$LOCAL_BIN_ROOT"/Microsoft/WinGet/Packages/JohnMacFarlane.Pandoc_*/* \
    "$LOCAL_BIN_ROOT/Pandoc"; do
    if [[ -d "$extra_dir" ]] && [[ ":$PATH:" != *":$extra_dir:"* ]]; then
      PATH="$PATH:$extra_dir"
    fi
  done
  export PATH
fi

PYTHON_BIN="$(detect_python)" || {
  echo "[FEHLER] Python >= 3.10 wurde nicht im PATH gefunden." >&2
  exit 1
}

for tool in xelatex bibtex; do
  command -v "$tool" >/dev/null 2>&1 || {
    echo "[FEHLER] Benoetigtes Werkzeug '$tool' fehlt im PATH." >&2
    exit 1
  }
done

POSTER_TEX="$REPO_ROOT/presentation/IGNITE_Standplakat_JuFo2026_A0.tex"
if [[ -f "$POSTER_TEX" ]]; then
  echo "  -> Kompiliere Standplakat (DIN A0) ..."
  cd "$REPO_ROOT/presentation"
  xelatex -interaction=nonstopmode -halt-on-error "IGNITE_Standplakat_JuFo2026_A0.tex" >/dev/null
  xelatex -interaction=nonstopmode -halt-on-error "IGNITE_Standplakat_JuFo2026_A0.tex" >/dev/null
  rm -f "IGNITE_Standplakat_JuFo2026_A0.aux" "IGNITE_Standplakat_JuFo2026_A0.log"
  if command -v pdftoppm >/dev/null 2>&1; then
    pdftoppm -png -r 90 -singlefile "IGNITE_Standplakat_JuFo2026_A0.pdf" "IGNITE_Standplakat_JuFo2026_A0_preview"
  fi
fi

if [[ "$BUILD_WORD" -eq 1 ]]; then
  command -v pandoc >/dev/null 2>&1 || {
    echo "[FEHLER] 'pandoc' fehlt im PATH (oder --no-word verwenden)." >&2
    exit 1
  }
fi

if [[ ! -f "$TEX_FILE" ]]; then
  echo "[FEHLER] LaTeX-Quelldatei nicht gefunden: $TEX_FILE" >&2
  exit 1
fi

echo "========================================================================"
echo "IGNITE Doku-Build"
echo "  Repo   : $REPO_ROOT"
echo "  Python : $PYTHON_BIN ($("$PYTHON_BIN" --version 2>&1))"
echo "  Flags  : with_figures=$WITH_FIGURES, clean=$CLEAN_AUX, build_word=$BUILD_WORD, auto_sync=$AUTO_SYNC"
echo "========================================================================"

if [[ "$WITH_FIGURES" -eq 1 ]]; then
  echo "[1/5] Generiere Abbildungen neu ..."
  cd "$REPO_ROOT"
  "$PYTHON_BIN" "$(to_native_path "$REPO_ROOT/scripts/regenerate_core_figures_pub.py")"
  "$PYTHON_BIN" "$(to_native_path "$REPO_ROOT/scripts/analyze_m2p01_and_m2p05.py")"
  "$PYTHON_BIN" "$(to_native_path "$REPO_ROOT/scripts/generate_20261202_figures.py")"
  "$PYTHON_BIN" "$(to_native_path "$REPO_ROOT/scripts/generate_cover_hero.py")"
  "$PYTHON_BIN" "$(to_native_path "$REPO_ROOT/scripts/generate_arbeitswelt_diagrams.py")"
  "$PYTHON_BIN" "$(to_native_path "$REPO_ROOT/scripts/generate_high_quality_diagrams.py")"
  "$PYTHON_BIN" "$(to_native_path "$REPO_ROOT/scripts/generate_3d_thermal_reliefs.py")" --previews-only
  if ! "$PYTHON_BIN" -c "import os,sys; sys.exit(0 if os.path.realpath('docs/images')==os.path.realpath('images') else 1)"; then
    mkdir -p "$REPO_ROOT/images"
    cp -f "$REPO_ROOT"/docs/images/*.png "$REPO_ROOT/images/"
  fi
else
  echo "[1/5] Ueberspringe Abbildungs-Neugenerierung (--with-figures nicht gesetzt)."
fi

if [[ "$CLEAN_AUX" -eq 1 ]]; then
  echo "[Bereinigung] Entferne LaTeX-Hilfsdateien in $DOCS_DIR ..."
  rm -f \
    "$DOCS_DIR/${TEX_BASE}.aux" \
    "$DOCS_DIR/${TEX_BASE}.log" \
    "$DOCS_DIR/${TEX_BASE}.out" \
    "$DOCS_DIR/${TEX_BASE}.toc" \
    "$DOCS_DIR/${TEX_BASE}.bbl" \
    "$DOCS_DIR/${TEX_BASE}.blg" \
    "$DOCS_DIR/${TEX_BASE}.fls" \
    "$DOCS_DIR/${TEX_BASE}.fdb_latexmk" \
    "$DOCS_DIR/${TEX_BASE}.synctex.gz"
fi

echo "[2/5] Kompiliere PDF via XeLaTeX + BibTeX ..."
cd "$DOCS_DIR"
xelatex -interaction=nonstopmode -halt-on-error "${TEX_BASE}.tex"
bibtex "${TEX_BASE}"
xelatex -interaction=nonstopmode -halt-on-error "${TEX_BASE}.tex"
xelatex -interaction=nonstopmode -halt-on-error "${TEX_BASE}.tex"

MAIN_PAGES="$("$PYTHON_BIN" - "$(to_native_path "$AUX_FILE")" <<'PY'
import re, sys
aux = open(sys.argv[1], encoding="utf-8").read()
m = re.search(r"\\newlabel\{jufo:mainbodyend\}\{\{[^}]*\}\{(\d+)\}", aux)
if not m:
    sys.exit(1)
print(m.group(1))
PY
)" || {
  echo "[FEHLER] Konnte jufo:mainbodyend nicht aus $AUX_FILE lesen." >&2
  exit 1
}

echo "  -> Hauptteil-Seitenzahl (jufo:mainbodyend): $MAIN_PAGES"
if [[ "$MAIN_PAGES" -gt 15 ]]; then
  echo "[FEHLER] Hauptteil ueberschreitet 15-Seiten-Grenze ($MAIN_PAGES > 15)!" >&2
  exit 1
fi

POSTER_TEX="$REPO_ROOT/presentation/IGNITE_Standplakat_JuFo2026_A0.tex"
if [[ -f "$POSTER_TEX" ]]; then
  echo "  -> Kompiliere Standplakat (DIN A0) ..."
  cd "$REPO_ROOT/presentation"
  xelatex -interaction=nonstopmode -halt-on-error "IGNITE_Standplakat_JuFo2026_A0.tex" >/dev/null
  xelatex -interaction=nonstopmode -halt-on-error "IGNITE_Standplakat_JuFo2026_A0.tex" >/dev/null
  rm -f "IGNITE_Standplakat_JuFo2026_A0.aux" "IGNITE_Standplakat_JuFo2026_A0.log"
  if command -v pdftoppm >/dev/null 2>&1; then
    pdftoppm -png -r 90 -singlefile "IGNITE_Standplakat_JuFo2026_A0.pdf" "IGNITE_Standplakat_JuFo2026_A0_preview"
  fi
fi

if [[ "$BUILD_WORD" -eq 1 ]]; then
  echo "[3/5] Erzeuge Word-Dokument (.docx) ..."
  cd "$REPO_ROOT"
  "$PYTHON_BIN" "$(to_native_path "$REPO_ROOT/scripts/build_word_doc_2026.py")"
else
  echo "[3/5] Ueberspringe Word-Build (--no-word)."
fi

echo "[4/5] Pruefe Stil-Audit und Ausgabegroessen ..."
HITS="$("$PYTHON_BIN" - "$(to_native_path "$TEX_FILE")" <<'PY'
import re, sys
tex = open(sys.argv[1], encoding="utf-8").read()
start_idx = tex.find(r"\section{Einleitung}")
end_idx = tex.find(r"\section{Zusammenfassung und Ausblick}")
if start_idx == -1 or end_idx == -1:
    sys.exit(2)
end_idx = tex.find(r"\clearpage", end_idx)
main_clean = re.sub(r"%.*", "", tex[start_idx:end_idx])
hits = re.findall(r"\b(ich|wir|unser\w*|mein\w*|man)\b", main_clean, flags=re.I)
print(len(hits))
if hits:
    print("TREFFER:", hits[:10], file=sys.stderr)
    sys.exit(1)
PY
)"
echo "  -> Pronoun-Audit-Treffer im Hauptteil: $HITS"

if [[ -f "$PDF_FILE" ]]; then
  PDF_SIZE="$(wc -c < "$PDF_FILE" | tr -d '[:space:]')"
  echo "  -> PDF  : $PDF_FILE (${PDF_SIZE} Bytes)"
fi
if [[ -f "$REPO_ROOT/presentation/IGNITE_Standplakat_JuFo2026_A0.pdf" ]]; then
  POSTER_SIZE="$(wc -c < "$REPO_ROOT/presentation/IGNITE_Standplakat_JuFo2026_A0.pdf" | tr -d '[:space:]')"
  echo "  -> A0   : $REPO_ROOT/presentation/IGNITE_Standplakat_JuFo2026_A0.pdf (${POSTER_SIZE} Bytes)"
fi
if [[ "$BUILD_WORD" -eq 1 && -f "$DOCX_FILE" ]]; then
  DOCX_SIZE="$(wc -c < "$DOCX_FILE" | tr -d '[:space:]')"
  echo "  -> DOCX : $DOCX_FILE (${DOCX_SIZE} Bytes)"
fi

if [[ "$AUTO_SYNC" -eq 1 ]]; then
  echo "[5/5] Synchronisiere Backup auf externe SSD ($BACKUP_WIN_DIR) ..."
  if command -v robocopy >/dev/null 2>&1 && command -v cygpath >/dev/null 2>&1; then
    DRIVE_POSIX="$(cygpath -u "${BACKUP_WIN_DIR:0:3}")"
    if [[ -d "$DRIVE_POSIX" ]]; then
      SRC_WIN="$(cygpath -w "$REPO_ROOT")"
      set +e
      MSYS_NO_PATHCONV=1 robocopy "$SRC_WIN" "$BACKUP_WIN_DIR" /E /FFT /MT:16 /R:2 /W:1 /NP /NFL /NDL
      RC=$?
      set -e
      echo "  -> Robocopy-Exit-Code: $RC"
      if [[ "$RC" -ge 8 ]]; then
        echo "[FEHLER] Backup-Synchronisation auf $BACKUP_WIN_DIR fehlgeschlagen (Code $RC)!" >&2
        exit "$RC"
      fi
    else
      echo "[HINWEIS] Externes Laufwerk ${BACKUP_WIN_DIR:0:3} nicht eingehaengt -- Synchronisation uebersprungen."
    fi
  else
    echo "[HINWEIS] robocopy/cygpath nicht verfuegbar -- Backup-Synchronisation uebersprungen."
  fi
else
  echo "[5/5] Ueberspringe Backup-Synchronisation (--no-sync)."
fi

echo "[OK] Dokumentation erfolgreich neu erstellt."
