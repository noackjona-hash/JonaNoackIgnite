"""
Detailed Radiometric Analysis for:
  1. M2-P01: Cold-water provocation test on patient's RIGHT index finger (pain on cold)
     vs. contralateral LEFT index finger & hand-center reference (T1020 + GF346, 8 images).
  2. M2-P05 (10:41) -> M2-P06 (11:42): Same-person perioperative lower-leg comparison.

Outputs:
  - BilderArzt_20261202/_internal_review_sheets/m2p01_finger_roi_verify.jpg (visual ROI check)
  - docs/validation/m2p01_m2p05_detail_analysis.json
  - docs/images/jufo_m2p01_kaeltetest_zeigefinger.png (300 DPI, strictly ROI-censored)
"""

import json
import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from PIL import Image, ImageDraw

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(REPO_ROOT, "scripts"))
from evaluate_20261202_3cam_benchmark import parse_flir_fff_radiometric
from pub_figure_style import PAL, apply_pub_style, de_formatter, fmt_de, panel_title, style_box_axes

RAW_T1020 = os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium", "2026 Hilda T1020")
RAW_GF346 = os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium", "2026 Hilda GF346")
VERIFY_SHEET = os.path.join(REPO_ROOT, "BilderArzt_20261202", "_internal_review_sheets", "m2p01_finger_roi_verify.jpg")
OUT_JSON = os.path.join(REPO_ROOT, "docs", "validation", "m2p01_m2p05_detail_analysis.json")
OUT_FIG = os.path.join(REPO_ROOT, "docs", "images", "jufo_m2p01_kaeltetest_zeigefinger.png")

# Exact normalized ROI boxes (x0, y0, x1, y1) in raw thermal coordinates,
# verified pixel-accurately against m2p01_grid_debug.jpg & FLIR5037.jpg:
# Patient faces camera in ALL 8 palmar views (thumbs point outward):
#   - Patient's RIGHT hand is on LEFT half (x < 0.5): R_idx = 2nd digit from FAR LEFT (next to left thumb).
#   - Patient's LEFT hand is on RIGHT half (x >= 0.5): L_idx = 2nd digit from FAR RIGHT (next to right thumb).
M2_P01_CONFIG = [
    {
        "phase": "1. Baseline (palmar, schräg)",
        "time": "08:57",
        "camera": "FLIR T1020",
        "file": "FLIR5030.jpg",
        "dir": RAW_T1020,
        "R_idx": (0.125, 0.610, 0.215, 0.770),
        "L_idx": (0.560, 0.665, 0.660, 0.800),
        "R_palm": (0.240, 0.450, 0.340, 0.570),
        "L_palm": (0.570, 0.470, 0.675, 0.590),
    },
    {
        "phase": "2. Baseline (palmar, senkrecht)",
        "time": "08:59",
        "camera": "FLIR T1020",
        "file": "FLIR5032.jpg",
        "dir": RAW_T1020,
        "R_idx": (0.195, 0.670, 0.265, 0.955),
        "L_idx": (0.675, 0.670, 0.745, 0.935),
        "R_palm": (0.240, 0.400, 0.340, 0.540),
        "L_palm": (0.650, 0.400, 0.750, 0.540),
    },
    {
        "phase": "3. Kälte-Wassertest (palmar)",
        "time": "09:01",
        "camera": "FLIR T1020",
        "file": "FLIR5034.jpg",
        "dir": RAW_T1020,
        "R_idx": (0.185, 0.610, 0.255, 0.895),
        "L_idx": (0.720, 0.610, 0.790, 0.905),
        "R_palm": (0.280, 0.380, 0.380, 0.510),
        "L_palm": (0.660, 0.370, 0.760, 0.500),
    },
    {
        "phase": "4. Verlauf +2 min (palmar)",
        "time": "09:03",
        "camera": "FLIR T1020",
        "file": "FLIR5036.jpg",
        "dir": RAW_T1020,
        "R_idx": (0.225, 0.590, 0.295, 0.925),
        "L_idx": (0.750, 0.585, 0.820, 0.880),
        "R_palm": (0.290, 0.360, 0.390, 0.490),
        "L_palm": (0.665, 0.355, 0.765, 0.485),
    },
    {
        "phase": "1. Baseline (palmar, schräg)",
        "time": "08:57",
        "camera": "FLIR GF346",
        "file": "IR_0189.jpg",
        "dir": RAW_GF346,
        "R_idx": (0.220, 0.625, 0.285, 0.880),
        "L_idx": (0.775, 0.630, 0.845, 0.830),
        "R_palm": (0.260, 0.450, 0.365, 0.570),
        "L_palm": (0.660, 0.450, 0.765, 0.570),
    },
    {
        "phase": "2. Baseline (palmar, senkrecht)",
        "time": "08:59",
        "camera": "FLIR GF346",
        "file": "IR_0191.jpg",
        "dir": RAW_GF346,
        "R_idx": (0.220, 0.630, 0.285, 0.895),
        "L_idx": (0.720, 0.630, 0.785, 0.885),
        "R_palm": (0.260, 0.400, 0.360, 0.540),
        "L_palm": (0.660, 0.400, 0.760, 0.540),
    },
    {
        "phase": "3. Kälte-Wassertest (palmar)",
        "time": "09:02",
        "camera": "FLIR GF346",
        "file": "IR_0193.jpg",
        "dir": RAW_GF346,
        "R_idx": (0.195, 0.600, 0.260, 0.875),
        "L_idx": (0.725, 0.600, 0.790, 0.885),
        "R_palm": (0.280, 0.370, 0.380, 0.500),
        "L_palm": (0.650, 0.370, 0.750, 0.500),
    },
    {
        "phase": "4. Verlauf +2 min (palmar)",
        "time": "09:04",
        "camera": "FLIR GF346",
        "file": "IR_0195.jpg",
        "dir": RAW_GF346,
        "R_idx": (0.205, 0.600, 0.270, 0.895),
        "L_idx": (0.740, 0.600, 0.805, 0.875),
        "R_palm": (0.290, 0.360, 0.390, 0.490),
        "L_palm": (0.655, 0.355, 0.755, 0.485),
    },
]


def roi_stats(temp_c: np.ndarray, box):
    h, w = temp_c.shape
    x0, y0, x1, y1 = int(round(box[0] * w)), int(round(box[1] * h)), int(round(box[2] * w)), int(round(box[3] * h))
    patch = temp_c[y0:y1, x0:x1]
    # Keep skin/finger pixels above 17 C (inside water/cold drop range, excluding distant background if any)
    # Wait: let's report both raw box mean/p90 and skin-filtered (>=20C or >=p25)
    vals = patch[patch >= 18.0] if np.any(patch >= 18.0) else patch.ravel()
    return {
        "box_px": [x0, y0, x1, y1],
        "T_min_C": round(float(vals.min()), 2),
        "T_mean_C": round(float(vals.mean()), 2),
        "T_median_C": round(float(np.median(vals)), 2),
        "T_p90_C": round(float(np.percentile(vals, 90)), 2),
        "T_max_C": round(float(vals.max()), 2),
    }


def main():
    os.makedirs(os.path.dirname(VERIFY_SHEET), exist_ok=True)
    results_m2p01 = []

    # Build verification sheet (4 rows x 2 cols: T1020 left, GF346 right)
    tw, th = 520, 390
    sheet = Image.new("RGB", (tw * 2, th * 4), (15, 23, 42))
    draw_s = ImageDraw.Draw(sheet)

    for idx, cfg in enumerate(M2_P01_CONFIG):
        fpath = os.path.join(cfg["dir"], cfg["file"])
        parsed = parse_flir_fff_radiometric(fpath)
        temp_c = parsed["temp_C"]

        r_idx_s = roi_stats(temp_c, cfg["R_idx"])
        l_idx_s = roi_stats(temp_c, cfg["L_idx"])
        r_palm_s = roi_stats(temp_c, cfg["R_palm"])
        l_palm_s = roi_stats(temp_c, cfg["L_palm"])

        dt_idx_mean = round(r_idx_s["T_mean_C"] - l_idx_s["T_mean_C"], 2)
        dt_idx_med = round(r_idx_s["T_median_C"] - l_idx_s["T_median_C"], 2)
        dt_palm_mean = round(r_palm_s["T_mean_C"] - l_palm_s["T_mean_C"], 2)

        results_m2p01.append({
            "phase": cfg["phase"],
            "time": cfg["time"],
            "camera": cfg["camera"],
            "file": cfg["file"],
            "R_index_symptom": r_idx_s,
            "L_index_control": l_idx_s,
            "R_palm": r_palm_s,
            "L_palm": l_palm_s,
            "DeltaT_index_mean_R_minus_L_K": dt_idx_mean,
            "DeltaT_index_median_R_minus_L_K": dt_idx_med,
            "DeltaT_palm_mean_R_minus_L_K": dt_palm_mean,
        })

        # Render radiometric heatmap for verification sheet
        norm = np.clip((temp_c - 18.0) / 17.0, 0.0, 1.0)
        rgb = (plt.get_cmap("inferno")(norm)[:, :, :3] * 255).astype(np.uint8)
        im_vis = Image.fromarray(rgb).resize((tw - 16, th - 48), Image.Resampling.BILINEAR)
        dv = ImageDraw.Draw(im_vis)
        vw, vh = im_vis.size
        for key, col, lbl in [
            ("R_idx", (0, 255, 255), f"R-ZF:{r_idx_s['T_mean_C']:.1f}C"),
            ("L_idx", (80, 255, 80), f"L-ZF:{l_idx_s['T_mean_C']:.1f}C"),
            ("R_palm", (255, 200, 0), "R-Hand"),
            ("L_palm", (255, 140, 0), "L-Hand"),
        ]:
            bx = cfg[key]
            rc = (int(bx[0] * vw), int(bx[1] * vh), int(bx[2] * vw), int(bx[3] * vh))
            dv.rectangle(rc, outline=col, width=2)
            dv.text((rc[0], max(2, rc[1] - 13)), lbl, fill=col)

        col_idx = 0 if cfg["camera"] == "FLIR T1020" else 1
        row_idx = idx % 4
        x0, y0 = col_idx * tw, row_idx * th
        sheet.paste(im_vis, (x0 + 8, y0 + 40))
        draw_s.text(
            (x0 + 10, y0 + 6),
            f"{cfg['camera']} {cfg['file']} | {cfg['phase']} ({cfg['time']})",
            fill=(248, 250, 252),
        )
        draw_s.text(
            (x0 + 10, y0 + 22),
            f"R-Zeigefinger={r_idx_s['T_mean_C']:.2f}C | L-Zeigefinger={l_idx_s['T_mean_C']:.2f}C | dT(R-L)={dt_idx_mean:+.2f}K",
            fill=(56, 189, 248),
        )

    sheet.save(VERIFY_SHEET, quality=92)
    print("Saved verification sheet:", VERIFY_SHEET)

    # 2. M2-P05 (10:41) -> M2-P06 (11:42) same-person longitudinal summary
    with open(os.path.join(REPO_ROOT, "docs", "validation", "benchmark_20261202_full.json"), encoding="utf-8") as fh:
        bench = json.load(fh)
    p05 = [r for r in bench["records"] if r["case_id"] == "M2-P05"]
    p06 = [r for r in bench["records"] if r["case_id"] == "M2-P06"]

    p05_p06_summary = {
        "M2-P05_1041_1042": [
            {
                "file": r["filename"],
                "time": r["datetime"][11:],
                "privacy": r["privacy_status"],
                "T_med_C": r["T_skin_median_C"],
                "T_p95_C": r["T_skin_p95_C"],
                "T_max_C": r["T_skin_max_C"],
                "bilat_dT_p95_K": r["bilateral_dT_p95_K"],
                "vasc_pct": r["core_vascular_area_pct"],
            }
            for r in p05
        ],
        "M2-P06_1142_1146": [
            {
                "file": r["filename"],
                "time": r["datetime"][11:],
                "privacy": r["privacy_status"],
                "T_med_C": r["T_skin_median_C"],
                "T_p95_C": r["T_skin_p95_C"],
                "T_max_C": r["T_skin_max_C"],
                "bilat_dT_p95_K": r["bilateral_dT_p95_K"],
                "vasc_pct": r["core_vascular_area_pct"],
            }
            for r in p06
        ],
    }

    with open(OUT_JSON, "w", encoding="utf-8") as fh:
        json.dump({"m2_p01_finger_course": results_m2p01, "m2_p05_p06_same_person": p05_p06_summary}, fh, indent=2, ensure_ascii=False)
    print("Saved detail JSON:", OUT_JSON)

    # 3. Generate publication-style Figure jufo_m2p01_kaeltetest_zeigefinger.png
    apply_pub_style()
    t1020_rows = [r for r in results_m2p01 if r["camera"] == "FLIR T1020"]
    gf346_rows = [r for r in results_m2p01 if r["camera"] == "FLIR GF346"]

    fig = plt.figure(figsize=(7.2, 4.25), dpi=300, facecolor="#FFFFFF")
    gs = fig.add_gridspec(2, 3, width_ratios=[1.22, 1.0, 1.0], left=0.075, right=0.985, top=0.92, bottom=0.14, wspace=0.16, hspace=0.28)

    ax1 = fig.add_subplot(gs[:, 0])
    x = np.arange(4)
    phase_labels = ["1. Baseline\nschräg", "2. Baseline\nsenkrecht", "3. Wasser-\ntest", "4. +2 min"]

    ax1.plot(x, [r["R_index_symptom"]["T_mean_C"] for r in t1020_rows], "-o", color=PAL["rust"], lw=1.5, ms=4.5, label="Rechts [Symptom] (T1020)")
    ax1.plot(x, [r["L_index_control"]["T_mean_C"] for r in t1020_rows], "-s", color=PAL["navy"], lw=1.5, ms=4.5, label="Links [Kontrolle] (T1020)")
    ax1.plot(x, [r["R_index_symptom"]["T_mean_C"] for r in gf346_rows], "--^", color=PAL["ochre"], lw=1.2, ms=4.0, label="Rechts [Symptom] (GF346)")
    ax1.plot(x, [r["L_index_control"]["T_mean_C"] for r in gf346_rows], "--v", color=PAL["pine"], lw=1.2, ms=4.0, label="Links [Kontrolle] (GF346)")
    ax1.plot(x, [r["R_palm"]["T_mean_C"] for r in t1020_rows], ":d", color=PAL["slate"], lw=1.1, ms=3.8, label="Handmitte rechts (T1020)")

    for i in range(4):
        rv = t1020_rows[i]["R_index_symptom"]["T_mean_C"]
        lv = t1020_rows[i]["L_index_control"]["T_mean_C"]
        if i == 2:
            ax1.annotate(f"{fmt_de(rv, 1)} °C", (x[i], rv), xytext=(0, -12), textcoords="offset points", ha="center", fontsize=6.5, fontweight="bold", color=PAL["rust"])
            ax1.annotate(f"{fmt_de(lv, 1)} °C", (x[i], lv), xytext=(0, 6), textcoords="offset points", ha="center", fontsize=6.5, fontweight="bold", color=PAL["navy"])
        else:
            ax1.annotate(f"{fmt_de(rv, 1)} °C", (x[i], rv), xytext=(0, 7), textcoords="offset points", ha="center", fontsize=6.5, fontweight="bold", color=PAL["rust"])
            ax1.annotate(f"{fmt_de(lv, 1)} °C", (x[i], lv), xytext=(0, -11), textcoords="offset points", ha="center", fontsize=6.5, fontweight="bold", color=PAL["navy"])

    ax1.axvspan(1.75, 3.25, color=PAL["soft_fill"], zorder=0, label="Kälte-Wassertest")
    style_box_axes(ax1, grid=True)
    ax1.set_xticks(x)
    ax1.set_xticklabels(phase_labels, fontsize=7.2)
    ax1.yaxis.set_major_formatter(de_formatter(0))
    ax1.set_ylabel("Mittlere Temperatur [°C]", fontsize=8.0)
    panel_title(ax1, "a", "Temperaturverlauf M2-P01 (16-Bit)")
    ax1.set_ylim(20.0, 35.8)
    ax1.set_xlim(-0.25, 3.25)
    ax1.legend(fontsize=6.3, loc="lower left", frameon=False, handlelength=1.8)

    panel_specs = [
        (gs[0, 1], M2_P01_CONFIG[1], results_m2p01[1], "b", "T1020 Baseline (08:59)", (22.0, 35.2), (0.04, 0.96, 0.14, 0.98)),
        (gs[0, 2], M2_P01_CONFIG[2], results_m2p01[2], "c", "T1020 Wassertest (09:01)", (19.5, 33.5), (0.04, 0.96, 0.14, 0.96)),
        (gs[1, 1], M2_P01_CONFIG[3], results_m2p01[3], "d", "T1020 Verlauf +2 min", (19.5, 35.0), (0.04, 0.96, 0.14, 0.97)),
        (gs[1, 2], M2_P01_CONFIG[6], results_m2p01[6], "e", "GF346 Wassertest (09:02)", (19.5, 33.2), (0.04, 0.96, 0.14, 0.96)),
    ]

    for gpos, cfg, res_row, letter, ptitle, (vmin, vmax), (xf0, xf1, yf0, yf1) in panel_specs:
        axp = fig.add_subplot(gpos)
        tc = parse_flir_fff_radiometric(os.path.join(cfg["dir"], cfg["file"]))["temp_C"]
        h, w = tc.shape
        x0, x1 = int(round(xf0 * w)), int(round(xf1 * w))
        y0, y1 = int(round(yf0 * h)), int(round(yf1 * h))
        roi_img = tc[y0:y1, x0:x1]
        axp.imshow(roi_img, cmap="inferno", vmin=vmin, vmax=vmax)

        boxes = [
            ("R_idx", "#38BDF8", f"R-ZF: {fmt_de(res_row['R_index_symptom']['T_mean_C'], 1)}°C"),
            ("L_idx", "#4ADE80", f"L-ZF: {fmt_de(res_row['L_index_control']['T_mean_C'], 1)}°C"),
            ("R_palm", "#FACC15", f"R-Hand: {fmt_de(res_row['R_palm']['T_mean_C'], 1)}°C"),
            ("L_palm", "#FB923C", f"L-Hand: {fmt_de(res_row['L_palm']['T_mean_C'], 1)}°C"),
        ]
        for key, col, lbl in boxes:
            bx = cfg[key]
            rx0, ry0 = bx[0] * w - x0, bx[1] * h - y0
            rx1, ry1 = bx[2] * w - x0, bx[3] * h - y0
            axp.add_patch(plt.Rectangle((rx0, ry0), rx1 - rx0, ry1 - ry0, fill=False, edgecolor=col, linewidth=1.2))
            axp.text(
                rx0, max(12, ry0 - 5), lbl, color="#FFFFFF", fontsize=5.8, fontweight="bold",
                va="bottom", ha="left",
                bbox=dict(boxstyle="square,pad=0.12", facecolor="#111111", alpha=0.78, edgecolor="none"),
            )

        dt_val = res_row["DeltaT_index_mean_R_minus_L_K"]
        axp.text(
            0.5, 0.03, f"ΔT(R−L) = +{fmt_de(dt_val, 2)} K" if dt_val >= 0 else f"ΔT(R−L) = {fmt_de(dt_val, 2)} K",
            transform=axp.transAxes, ha="center", va="bottom", fontsize=6.0, fontweight="bold", color="#FFFFFF",
            bbox=dict(boxstyle="square,pad=0.14", facecolor="#111111", alpha=0.82, edgecolor="none"),
        )
        panel_title(axp, letter, ptitle)
        axp.set_xticks([])
        axp.set_yticks([])
        for sp in axp.spines.values():
            sp.set_visible(True); sp.set_linewidth(0.6); sp.set_color("#222222")

    plt.savefig(OUT_FIG, dpi=300, bbox_inches="tight", pad_inches=0.05)
    plt.close(fig)
    print("Saved figure:", OUT_FIG)


if __name__ == "__main__":
    main()
