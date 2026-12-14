"""
Generates the Hector cover hero figure on crisp white academic paper:
  docs/images/jufo_cover_hero_thermografie.png (300 DPI)
from 16-bit FLIR FFF RawThermal data of M2-P01 (FLIR5034.jpg, cold-water test)
using verified ROI boxes from docs/validation/m2p01_m2p05_detail_analysis.json.
"""

import json
import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as patches

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(REPO_ROOT, "scripts"))
from evaluate_20261202_3cam_benchmark import parse_flir_fff_radiometric
from pub_figure_style import apply_pub_style, de_formatter, fmt_de

RAW_PATH = os.path.join(
    REPO_ROOT,
    "BilderArzt_20261202",
    "raw",
    "2026 Hilda Gymnasium",
    "2026 Hilda T1020",
    "FLIR5034.jpg",
)
DETAIL_JSON = os.path.join(REPO_ROOT, "docs", "validation", "m2p01_m2p05_detail_analysis.json")
OUT_PATH = os.path.join(REPO_ROOT, "docs", "images", "jufo_cover_hero_thermografie.png")


def main() -> None:
    apply_pub_style()
    with open(DETAIL_JSON, "r", encoding="utf-8") as fh:
        data = json.load(fh)

    rec = next(r for r in data["m2_p01_finger_course"] if r["file"] == "FLIR5034.jpg")
    temp_c = parse_flir_fff_radiometric(RAW_PATH)["temp_C"]
    h, w = temp_c.shape

    y_crop0, y_crop1 = 40, min(h, 728)
    cropped = temp_c[y_crop0:y_crop1, :]

    fig = plt.figure(figsize=(6.8, 4.15), dpi=300, facecolor="#FFFFFF")
    gs = fig.add_gridspec(1, 2, width_ratios=[1.0, 0.032], left=0.015, right=0.905, top=0.91, bottom=0.025, wspace=0.025)
    ax = fig.add_subplot(gs[0, 0])
    cax = fig.add_subplot(gs[0, 1])

    im = ax.imshow(
        cropped,
        cmap="inferno",
        vmin=19.5,
        vmax=32.5,
        interpolation="bilinear",
        extent=[0, w, y_crop1, y_crop0],
        aspect="auto",
    )
    ax.set_xlim(0, w)
    ax.set_ylim(y_crop1, y_crop0)
    ax.set_xticks([])
    ax.set_yticks([])
    for sp in ax.spines.values():
        sp.set_visible(True)
        sp.set_linewidth(0.7)
        sp.set_color("#222222")

    roi_specs = [
        ("R_index_symptom", f"R-ZF: {fmt_de(rec['R_index_symptom']['T_mean_C'], 2)} °C", "#38BDF8", "below"),
        ("L_index_control", f"L-ZF: {fmt_de(rec['L_index_control']['T_mean_C'], 2)} °C", "#4ADE80", "below"),
        ("R_palm", f"R-Hand: {fmt_de(rec['R_palm']['T_mean_C'], 2)} °C", "#FACC15", "above"),
        ("L_palm", f"L-Hand: {fmt_de(rec['L_palm']['T_mean_C'], 2)} °C", "#FB923C", "above"),
    ]

    for key, label, color, pos in roi_specs:
        x0, y0, x1, y1 = rec[key]["box_px"]
        ax.add_patch(
            patches.Rectangle((x0, y0), x1 - x0, y1 - y0, linewidth=1.6, edgecolor=color, facecolor="none")
        )
        cx = 0.5 * (x0 + x1)
        ty = (y0 - 12) if pos == "above" else (y1 + 10)
        va = "bottom" if pos == "above" else "top"
        ax.text(
            cx, ty, label, color="#FFFFFF", fontsize=7.6, fontweight="bold", ha="center", va=va,
            bbox=dict(boxstyle="square,pad=0.18", facecolor="#111111", edgecolor=color, linewidth=0.75, alpha=0.82),
        )

    dt_str = fmt_de(rec["DeltaT_index_mean_R_minus_L_K"], 2)
    ax.set_title(
        f"16-Bit-Radiometrie (FLIR T1020) · Kälte-Wassertest M2-P01 · ΔT(R-ZF − L-ZF) = +{dt_str} K",
        fontsize=8.6, fontweight="bold", color="#1A1A1A", pad=7,
    )

    cbar = fig.colorbar(im, cax=cax)
    cbar.set_label("Temperatur [°C]", color="#1A1A1A", fontsize=8.0, labelpad=5)
    cbar.ax.tick_params(colors="#222222", labelsize=7.4)
    cbar.ax.yaxis.set_major_formatter(de_formatter(0))
    cbar.outline.set_edgecolor("#222222")
    cbar.outline.set_linewidth(0.6)

    os.makedirs(os.path.dirname(OUT_PATH), exist_ok=True)
    fig.savefig(OUT_PATH, dpi=300, facecolor="#FFFFFF", bbox_inches="tight", pad_inches=0.05)
    plt.close(fig)
    print(f"Generated {OUT_PATH} ({os.path.getsize(OUT_PATH) // 1024} KB)")


if __name__ == "__main__":
    main()
