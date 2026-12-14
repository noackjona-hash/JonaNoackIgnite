"""
Interaktives Befund- & Prüfprogramm für die Aufnahmen vom 02.12.2026 (FLIR T1020 & GF346).

Funktionen:
  - Modus "Pro Person / Block" (Standard, 9 Blöcke: M2-TEST-1 .. M2-P06) mit Blättern durch alle
    dazugehörigen IR+DC-Bilder innerhalb der Person (< Bild / Bild >)
  - Modus "Alle 48 Einzelbilder" zum seriellen Durchgehen jeder einzelnen Aufnahme
  - IR-Bild (links) & Tageslicht-Foto (rechts) nebeneinander
  - Direkte Eingabe von Befund/Beschreibung + Zusatznotiz + Datenschutz-Einstufung
  - Enter speichert sofort und springt zum nächsten Eintrag
  - Automatisches Speichern & Nachladen in:
      BilderArzt_20261202/jona_befunde_20261202.json
      BilderArzt_20261202/jona_befunde_20261202.csv
"""

import argparse
import csv
import json
import os
import sys
import tkinter as tk
from datetime import datetime
from tkinter import messagebox, ttk

from PIL import Image, ImageTk

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BENCHMARK_JSON = os.path.join(REPO_ROOT, "docs", "validation", "benchmark_20261202_full.json")
RAW_BASE = os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium")
T1020_DIR = os.path.join(RAW_BASE, "2026 Hilda T1020")
GF346_DIR = os.path.join(RAW_BASE, "2026 Hilda GF346")

OUT_DIR = os.path.join(REPO_ROOT, "BilderArzt_20261202")
SAVE_JSON = os.path.join(OUT_DIR, "jona_befunde_20261202.json")
SAVE_CSV = os.path.join(OUT_DIR, "jona_befunde_20261202.csv")

CASE_ORDER = [
    "M2-TEST-1",
    "M2-P01",
    "M2-P02",
    "M2-P03",
    "M2-P04",
    "M2-MACRO-PALM",
    "M2-TEST-2",
    "M2-P05",
    "M2-P06",
]

PRIVACY_LABELS = [
    ("ROI-zensiert OK", "ROI_MASKED"),
    ("Gesperrt (Gesicht/Intim)", "LOCKED"),
    ("Testaufnahme", "TEST"),
]


def resolve_image_paths(rec: dict):
    cam_dir = T1020_DIR if rec["camera"] == "FLIR T1020" else GF346_DIR
    ir_path = os.path.join(cam_dir, rec["filename"])
    dc_name = rec.get("paired_dc") or ""
    dc_path = os.path.join(cam_dir, dc_name) if dc_name else ""
    if dc_path and not os.path.exists(dc_path):
        dc_path = ""
    return ir_path, dc_path


def load_dataset():
    with open(BENCHMARK_JSON, "r", encoding="utf-8") as fh:
        data = json.load(fh)

    recs = [r for r in data["records"] if r.get("dataset") == "2026-12-02"]
    for r in recs:
        ir_p, dc_p = resolve_image_paths(r)
        r["_ir_path"] = ir_p
        r["_dc_path"] = dc_p

    # Group into ordered cases
    grouped = {}
    for cid in CASE_ORDER:
        items = [r for r in recs if r["case_id"] == cid]
        if items:
            # Prefer ROI_MASKED non-locked photo first when viewing a case, and keep chronological order
            items_sorted = sorted(items, key=lambda x: (x["datetime"], x["filename"]))
            grouped[cid] = items_sorted

    cases = []
    for cid, items in grouped.items():
        priv_default = "LOCKED" if all(i["privacy_status"].startswith("LOCKED") for i in items) else "ROI_MASKED"
        if cid.startswith("M2-TEST"):
            priv_default = "TEST"
        # Pick representative non-locked photo first if mixed (e.g., M2-P02 knees / M2-P05 standing)
        rep_idx = 0
        for idx, it in enumerate(items):
            if it["privacy_status"] == "ROI_MASKED":
                rep_idx = idx
                break
        cases.append({
            "key": cid,
            "case_id": cid,
            "hint": items[rep_idx]["region_label"],
            "default_privacy": priv_default,
            "items": items,
            "default_sub_idx": rep_idx,
        })

    # Individual image entries (48 total)
    singles = []
    for r in sorted(recs, key=lambda x: (x["datetime"], x["camera"], x["filename"])):
        priv_default = "TEST" if r["case_id"].startswith("M2-TEST") else ("LOCKED" if r["privacy_status"].startswith("LOCKED") else "ROI_MASKED")
        singles.append({
            "key": f"{r['camera']}::{r['filename']}",
            "case_id": r["case_id"],
            "hint": r["region_label"],
            "default_privacy": priv_default,
            "items": [r],
            "default_sub_idx": 0,
        })

    return cases, singles


def run_self_test():
    cases, singles = load_dataset()
    missing = []
    opened = 0
    for entry in singles:
        rec = entry["items"][0]
        for key in ("_ir_path", "_dc_path"):
            p = rec[key]
            if not p:
                if key == "_ir_path":
                    missing.append(rec["filename"])
                continue
            if not os.path.exists(p):
                missing.append(p)
                continue
            with Image.open(p) as im:
                im.verify()
            opened += 1
    print(f"Self-test OK: cases={len(cases)}, single_ir={len(singles)}, verified_images={opened}, missing={len(missing)}")
    if missing:
        print("Missing:", missing)
        return 1
    return 0


class ReviewApp:
    def __init__(self, root: tk.Tk, initial_mode: str = "cases"):
        self.root = root
        self.root.title("IGNITE 02.12.2026 — Bildprüfung & Befundeingabe (Jona)")
        self.root.geometry("1280x860")
        self.root.configure(bg="#0F172A")

        self.cases, self.singles = load_dataset()
        self.saved = self._load_existing_saves()
        self.mode_var = tk.StringVar(value=initial_mode)
        self.privacy_var = tk.StringVar(value="ROI_MASKED")
        self.label_var = tk.StringVar()
        self.note_var = tk.StringVar()

        self.idx = 0
        self.sub_idx = 0
        self._tk_ir = None
        self._tk_dc = None

        self._build_ui()
        self._jump_to_first_unanswered()
        self._render_current()

    def _load_existing_saves(self):
        if os.path.exists(SAVE_JSON):
            try:
                with open(SAVE_JSON, "r", encoding="utf-8") as fh:
                    data = json.load(fh)
                return data.get("entries", {})
            except Exception:
                return {}
        return {}

    def _persist_saves(self):
        os.makedirs(OUT_DIR, exist_ok=True)
        payload = {
            "updated_at": datetime.now().isoformat(timespec="seconds"),
            "entries": self.saved,
        }
        with open(SAVE_JSON, "w", encoding="utf-8") as fh:
            json.dump(payload, fh, indent=2, ensure_ascii=False)

        with open(SAVE_CSV, "w", newline="", encoding="utf-8-sig") as fh:
            writer = csv.writer(fh, delimiter=";")
            writer.writerow(["Key", "Modus", "Anonyme_ID", "Dateien", "Was_ist_es", "Zusatznotiz", "Datenschutz", "Gespeichert_am"])
            for k, v in self.saved.items():
                writer.writerow([
                    k,
                    v.get("mode", ""),
                    v.get("case_id", ""),
                    ", ".join(v.get("files", [])),
                    v.get("label", ""),
                    v.get("note", ""),
                    v.get("privacy", ""),
                    v.get("saved_at", ""),
                ])

    def _current_list(self):
        return self.cases if self.mode_var.get() == "cases" else self.singles

    def _jump_to_first_unanswered(self):
        items = self._current_list()
        for i, ent in enumerate(items):
            if ent["key"] not in self.saved:
                self.idx = i
                self.sub_idx = ent["default_sub_idx"]
                return
        self.idx = 0
        self.sub_idx = items[0]["default_sub_idx"]

    def _build_ui(self):
        # Top control bar
        top = tk.Frame(self.root, bg="#1E293B", padx=12, pady=8)
        top.pack(fill=tk.X)

        tk.Label(top, text="Ansichtsmodus:", bg="#1E293B", fg="#E2E8F0", font=("Segoe UI", 10, "bold")).pack(side=tk.LEFT, padx=(0, 8))
        tk.Radiobutton(
            top, text=f"Pro Person / Block ({len(self.cases)})", variable=self.mode_var, value="cases",
            command=self._on_mode_change, bg="#1E293B", fg="#38BDF8", selectcolor="#0F172A",
            activebackground="#1E293B", activeforeground="#38BDF8", font=("Segoe UI", 10, "bold")
        ).pack(side=tk.LEFT, padx=6)
        tk.Radiobutton(
            top, text=f"Alle Einzelbilder ({len(self.singles)})", variable=self.mode_var, value="all",
            command=self._on_mode_change, bg="#1E293B", fg="#CBD5E1", selectcolor="#0F172A",
            activebackground="#1E293B", activeforeground="#CBD5E1", font=("Segoe UI", 10)
        ).pack(side=tk.LEFT, padx=6)

        self.progress_lbl = tk.Label(top, text="", bg="#1E293B", fg="#38BDF8", font=("Segoe UI", 11, "bold"))
        self.progress_lbl.pack(side=tk.RIGHT)

        # Metadata banner
        meta = tk.Frame(self.root, bg="#0B1120", padx=14, pady=8)
        meta.pack(fill=tk.X)
        self.meta_title = tk.Label(meta, text="", bg="#0B1120", fg="#F8FAFC", font=("Segoe UI", 12, "bold"), anchor="w")
        self.meta_title.pack(fill=tk.X)
        self.meta_sub = tk.Label(meta, text="", bg="#0B1120", fg="#94A3B8", font=("Consolas", 10), anchor="w")
        self.meta_sub.pack(fill=tk.X, pady=(2, 0))
        self.hint_lbl = tk.Label(meta, text="", bg="#0B1120", fg="#FBBF24", font=("Segoe UI", 10), anchor="w")
        self.hint_lbl.pack(fill=tk.X, pady=(4, 0))

        # Image viewport (IR left, DC right)
        vp = tk.Frame(self.root, bg="#0F172A", padx=12, pady=8)
        vp.pack(fill=tk.BOTH, expand=True)
        vp.columnconfigure(0, weight=1)
        vp.columnconfigure(1, weight=1)
        vp.rowconfigure(1, weight=1)

        self.ir_hdr = tk.Label(vp, text="Infrarot (IR)", bg="#0F172A", fg="#38BDF8", font=("Segoe UI", 10, "bold"))
        self.ir_hdr.grid(row=0, column=0, sticky="w", padx=6)
        self.dc_hdr = tk.Label(vp, text="Tageslicht-Referenz (DC)", bg="#0F172A", fg="#CBD5E1", font=("Segoe UI", 10, "bold"))
        self.dc_hdr.grid(row=0, column=1, sticky="w", padx=6)

        self.ir_panel = tk.Label(vp, bg="#020617", bd=1, relief=tk.SOLID)
        self.ir_panel.grid(row=1, column=0, sticky="nsew", padx=6, pady=4)
        self.dc_panel = tk.Label(vp, bg="#020617", bd=1, relief=tk.SOLID, fg="#64748B", font=("Segoe UI", 11))
        self.dc_panel.grid(row=1, column=1, sticky="nsew", padx=6, pady=4)

        # Sub-image switcher inside a person/block
        sub_bar = tk.Frame(self.root, bg="#0F172A", padx=14, pady=2)
        sub_bar.pack(fill=tk.X)
        self.btn_sub_prev = tk.Button(sub_bar, text="◀ Vorheriges Foto dieser Person", command=lambda: self._step_sub(-1), bg="#1E293B", fg="#E2E8F0", relief=tk.FLAT, padx=10, pady=4)
        self.btn_sub_prev.pack(side=tk.LEFT)
        self.sub_lbl = tk.Label(sub_bar, text="", bg="#0F172A", fg="#CBD5E1", font=("Segoe UI", 10, "bold"))
        self.sub_lbl.pack(side=tk.LEFT, padx=14)
        self.btn_sub_next = tk.Button(sub_bar, text="Nächstes Foto dieser Person ▶", command=lambda: self._step_sub(1), bg="#1E293B", fg="#E2E8F0", relief=tk.FLAT, padx=10, pady=4)
        self.btn_sub_next.pack(side=tk.LEFT)

        # Input form
        form = tk.Frame(self.root, bg="#1E293B", padx=14, pady=12)
        form.pack(fill=tk.X)

        r1 = tk.Frame(form, bg="#1E293B")
        r1.pack(fill=tk.X, pady=(0, 6))
        tk.Label(r1, text="Was ist das / Befund:", bg="#1E293B", fg="#F8FAFC", font=("Segoe UI", 10, "bold"), width=22, anchor="w").pack(side=tk.LEFT)
        self.entry_label = tk.Entry(r1, textvariable=self.label_var, font=("Segoe UI", 11), bg="#0F172A", fg="#F8FAFC", insertbackground="#38BDF8", relief=tk.SOLID, bd=1)
        self.entry_label.pack(side=tk.LEFT, fill=tk.X, expand=True, padx=(0, 8), ipady=4)
        tk.Button(r1, text="Vorschlag übernehmen", command=self._copy_hint, bg="#334155", fg="#FBBF24", relief=tk.FLAT, padx=10, pady=4).pack(side=tk.LEFT)

        r2 = tk.Frame(form, bg="#1E293B")
        r2.pack(fill=tk.X, pady=(0, 8))
        tk.Label(r2, text="Zusatznotiz (optional):", bg="#1E293B", fg="#CBD5E1", font=("Segoe UI", 10), width=22, anchor="w").pack(side=tk.LEFT)
        self.entry_note = tk.Entry(r2, textvariable=self.note_var, font=("Segoe UI", 10), bg="#0F172A", fg="#E2E8F0", insertbackground="#38BDF8", relief=tk.SOLID, bd=1)
        self.entry_note.pack(side=tk.LEFT, fill=tk.X, expand=True, ipady=3)

        r3 = tk.Frame(form, bg="#1E293B")
        r3.pack(fill=tk.X)
        tk.Label(r3, text="Datenschutz-Freigabe:", bg="#1E293B", fg="#CBD5E1", font=("Segoe UI", 10), width=22, anchor="w").pack(side=tk.LEFT)
        for text_lbl, val in PRIVACY_LABELS:
            tk.Radiobutton(
                r3, text=text_lbl, variable=self.privacy_var, value=val,
                bg="#1E293B", fg="#E2E8F0", selectcolor="#0F172A",
                activebackground="#1E293B", activeforeground="#E2E8F0", font=("Segoe UI", 10)
            ).pack(side=tk.LEFT, padx=8)

        # Bottom action buttons
        actions = tk.Frame(self.root, bg="#0F172A", padx=14, pady=10)
        actions.pack(fill=tk.X)

        tk.Button(actions, text="← Zurück", command=self._prev_entry, bg="#334155", fg="#F8FAFC", font=("Segoe UI", 10, "bold"), relief=tk.FLAT, padx=14, pady=7).pack(side=tk.LEFT)
        tk.Button(actions, text="Überspringen →", command=self._skip_entry, bg="#334155", fg="#CBD5E1", font=("Segoe UI", 10), relief=tk.FLAT, padx=14, pady=7).pack(side=tk.LEFT, padx=8)

        self.save_status_lbl = tk.Label(actions, text="", bg="#0F172A", fg="#4ADE80", font=("Segoe UI", 10))
        self.save_status_lbl.pack(side=tk.LEFT, padx=12)

        tk.Button(actions, text="Speichern & Weiter (Enter) ✓", command=self._save_and_next, bg="#0284C7", fg="#FFFFFF", font=("Segoe UI", 11, "bold"), relief=tk.FLAT, padx=18, pady=7).pack(side=tk.RIGHT)

        self.entry_label.bind("<Return>", lambda _e: self._save_and_next())
        self.entry_note.bind("<Return>", lambda _e: self._save_and_next())
        self.root.bind("<Left>", lambda e: self._step_sub(-1) if self.root.focus_get() not in (self.entry_label, self.entry_note) else None)
        self.root.bind("<Right>", lambda e: self._step_sub(1) if self.root.focus_get() not in (self.entry_label, self.entry_note) else None)

    def _on_mode_change(self):
        self._jump_to_first_unanswered()
        self._render_current()

    def _fit_photo(self, path: str, max_w: int = 590, max_h: int = 470):
        with Image.open(path) as im:
            im = im.convert("RGB")
            im.thumbnail((max_w, max_h), Image.Resampling.LANCZOS)
            return ImageTk.PhotoImage(im)

    def _render_current(self):
        items = self._current_list()
        ent = items[self.idx]
        sub_list = ent["items"]
        self.sub_idx = max(0, min(self.sub_idx, len(sub_list) - 1))
        rec = sub_list[self.sub_idx]

        done_cnt = sum(1 for x in items if x["key"] in self.saved)
        self.progress_lbl.configure(text=f"Eintrag {self.idx + 1} / {len(items)}   |   Ausgefüllt: {done_cnt} / {len(items)}")

        self.meta_title.configure(text=f"[{ent['case_id']}]   {rec['camera']} · {rec['filename']}   ({rec['datetime']})")
        self.meta_sub.configure(
            text=(
                f"Haut-Median: {rec['T_skin_median_C']} °C  |  P95: {rec['T_skin_p95_C']} °C  |  Max: {rec['T_skin_max_C']} °C  |  "
                f"ΔT_max-med: {rec['DeltaT_max_med_K']} K  |  Bilat ΔT_P95: {rec['bilateral_dT_p95_K']} K  |  "
                f"Frangi-Gefäße: {rec['core_vascular_area_pct']} %"
            )
        )
        self.hint_lbl.configure(text=f"KI-Vorschlag (ungeprüft): {ent['hint']}")

        # Render IR & DC
        self.ir_hdr.configure(text=f"Infrarot (IR): {rec['filename']} ({rec['raw_w']}×{rec['raw_h']} nativ)")
        self._tk_ir = self._fit_photo(rec["_ir_path"])
        self.ir_panel.configure(image=self._tk_ir, text="")

        if rec["_dc_path"]:
            self.dc_hdr.configure(text=f"Tageslicht-Referenz (DC): {rec['paired_dc']}")
            self._tk_dc = self._fit_photo(rec["_dc_path"])
            self.dc_panel.configure(image=self._tk_dc, text="")
        else:
            self.dc_hdr.configure(text="Tageslicht-Referenz (DC): nicht vorhanden")
            self._tk_dc = None
            self.dc_panel.configure(image="", text="Kein gekoppeltes Tageslicht-Foto vorhanden.")

        # Sub-photo controls
        has_multi = len(sub_list) > 1
        state = tk.NORMAL if has_multi else tk.DISABLED
        self.btn_sub_prev.configure(state=state)
        self.btn_sub_next.configure(state=state)
        self.sub_lbl.configure(text=f"Foto {self.sub_idx + 1} von {len(sub_list)} dieser Person")

        # Load saved values if present
        existing = self.saved.get(ent["key"])
        if existing:
            self.label_var.set(existing.get("label", ""))
            self.note_var.set(existing.get("note", ""))
            self.privacy_var.set(existing.get("privacy", ent["default_privacy"]))
            self.save_status_lbl.configure(text=f"Bereits gespeichert ({existing.get('saved_at', '')})")
        else:
            self.label_var.set("")
            self.note_var.set("")
            self.privacy_var.set(ent["default_privacy"])
            self.save_status_lbl.configure(text="Noch offen")

        self.entry_label.focus_set()
        self.entry_label.icursor(tk.END)

    def _copy_hint(self):
        items = self._current_list()
        self.label_var.set(items[self.idx]["hint"])
        self.entry_label.focus_set()
        self.entry_label.icursor(tk.END)

    def _step_sub(self, delta: int):
        items = self._current_list()
        sub_list = items[self.idx]["items"]
        if len(sub_list) <= 1:
            return
        self.sub_idx = (self.sub_idx + delta) % len(sub_list)
        self._render_current()

    def _prev_entry(self):
        items = self._current_list()
        self.idx = (self.idx - 1) % len(items)
        self.sub_idx = items[self.idx]["default_sub_idx"]
        self._render_current()

    def _skip_entry(self):
        items = self._current_list()
        self.idx = (self.idx + 1) % len(items)
        self.sub_idx = items[self.idx]["default_sub_idx"]
        self._render_current()

    def _save_and_next(self):
        txt = self.label_var.get().strip()
        if not txt:
            messagebox.showwarning("Eingabe fehlt", "Bitte gib kurz ein, was auf dem Bild zu sehen ist (oder klicke auf 'Vorschlag übernehmen').")
            self.entry_label.focus_set()
            return

        items = self._current_list()
        ent = items[self.idx]
        now_str = datetime.now().strftime("%H:%M:%S")
        self.saved[ent["key"]] = {
            "mode": self.mode_var.get(),
            "case_id": ent["case_id"],
            "files": [r["filename"] for r in ent["items"]],
            "label": txt,
            "note": self.note_var.get().strip(),
            "privacy": self.privacy_var.get(),
            "saved_at": now_str,
        }
        self._persist_saves()

        done_cnt = sum(1 for x in items if x["key"] in self.saved)
        if self.idx == len(items) - 1 and done_cnt == len(items):
            self._render_current()
            messagebox.showinfo(
                "Fertig!",
                f"Alle {len(items)} Einträge wurden gespeichert in:\n{SAVE_JSON}\n\nDu kannst das Fenster jetzt schließen und mir hier Bescheid geben.",
            )
            return

        self.idx = (self.idx + 1) % len(items)
        self.sub_idx = items[self.idx]["default_sub_idx"]
        self._render_current()


def main():
    parser = argparse.ArgumentParser(description="IGNITE 02.12.2026 Bildprüfung & Befundeingabe")
    parser.add_argument("--mode", choices=["cases", "all"], default="cases", help="cases = pro Person (9), all = alle 48 Einzelbilder")
    parser.add_argument("--self-test", action="store_true", help="Prüft alle Bildpfade und beendet sich ohne GUI")
    args = parser.parse_args()

    if args.self_test:
        sys.exit(run_self_test())

    root = tk.Tk()
    ReviewApp(root, initial_mode=args.mode)
    root.mainloop()


if __name__ == "__main__":
    main()
