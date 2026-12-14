"""
Generates 4 publication-style (300 DPI) German scientific figures for Messreihe II:
  1. docs/images/jufo_3kamera_sensor_benchmark.png
  2. docs/images/jufo_t1020_vs_gf346_highlights_zensiert.png
  3. docs/images/jufo_arbeitswelt_3saeulen_uebersicht.png
  4. docs/images/jufo_klinische_faelle_20261202_roi_atlas.png
"""

import json
import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np
from PIL import Image

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(REPO_ROOT, "scripts"))
from evaluate_20261202_3cam_benchmark import parse_flir_fff_radiometric
from pub_figure_style import (
    PAL,
    apply_pub_style,
    de_formatter,
    fmt_de,
    panel_title,
    style_bar_axes,
    style_box_axes,
)

OUT_DIR = os.path.join(REPO_ROOT, "docs", "images")
RAW_T1020 = os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium", "2026 Hilda T1020")
RAW_GF346 = os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium", "2026 Hilda GF346")
MASK_BASE = os.path.join(REPO_ROOT, "BilderArzt_20261202", "_core_outputs")


def fig1_sensor_benchmark(data):
    apply_pub_style()
    cs = data["camera_summary"]
    cams = ["FLIR Edge Pro", "FLIR T1020", "FLIR GF346"]
    short_names = [
        "FLIR Edge Pro\n(LWIR, 30.10.)",
        "FLIR T1020\n(HD-LWIR, 02.12.)",
        "FLIR GF346\n(MWIR, 02.12.)",
    ]
    cam_cols = [PAL["navy"], PAL["pine"], PAL["slate"]]

    fig, axes = plt.subplots(2, 2, figsize=(7.2, 5.15), dpi=300)

    # (a) Runtime 2D vs 3D
    ax = axes[0, 0]
    x = np.arange(len(cams))
    w = 0.34
    rt2d = [cs[c]["mean_2d_ms"] for c in cams]
    rt3d = [cs[c]["mean_3d_ms"] for c in cams]
    b1 = ax.bar(x - w / 2, rt2d, width=w, color=PAL["navy"], edgecolor="#222222", lw=0.5, label="2D-Pipeline")
    b2 = ax.bar(x + w / 2, rt3d, width=w, color=PAL["light_gray"], edgecolor="#222222", lw=0.5, hatch="///", label="Inkl. 3D-Netz")
    ax.axhline(500, color=PAL["rust"], ls="--", lw=1.0, label="500-ms-Grenze")
    style_bar_axes(ax, "y")
    ax.set_xticks(x)
    ax.set_xticklabels(short_names, fontsize=7.3)
    ax.set_ylabel("Mittlere Rechenzeit [ms]")
    panel_title(ax, "a", "Laufzeit nach Sensorauflösung")
    ax.set_ylim(0, 390)
    ax.legend(fontsize=6.8, loc="upper left", frameon=False)
    for bar in list(b1) + list(b2):
        h = bar.get_height()
        ax.text(bar.get_x() + bar.get_width() / 2, h + 7, f"{h:.0f}", ha="center", va="bottom", fontsize=7.0, color=PAL["ink"])

    # (b) Noise floor vs Spatial gradient
    ax = axes[0, 1]
    noise = [cs[c]["median_noise_skin_mK"] for c in cams]
    grad = [cs[c]["mean_grad_p95_K_per_px"] * 1000.0 for c in cams]
    ax2 = ax.twinx()
    b_n = ax.bar(x - 0.18, noise, width=0.34, color=PAL["ochre"], edgecolor="#222222", lw=0.5, label="$\\sigma_{\\mathrm{Haut}}$ [mK] (links)")
    b_g = ax2.bar(x + 0.18, grad, width=0.34, color=PAL["steel"], edgecolor="#222222", lw=0.5, label="P95 $|\\nabla T|$ [mK/px] (rechts)")
    style_bar_axes(ax, "y")
    ax2.spines["top"].set_visible(False)
    ax2.spines["right"].set_linewidth(0.7)
    ax2.tick_params(axis="y", direction="out", length=3.5, width=0.7, labelsize=7.5)
    ax.set_xticks(x)
    ax.set_xticklabels(short_names, fontsize=7.3)
    ax.set_ylabel("Rauschboden $\\sigma_{\\mathrm{Haut}}$ [mK]", color=PAL["ochre"])
    ax2.set_ylabel("Kantensteilheit P95 [mK/px]", color=PAL["navy"])
    panel_title(ax, "b", "Rauschboden vs. Kantenschärfe")
    ax.set_ylim(0, 38)
    ax2.set_ylim(0, 760)
    ax.yaxis.set_major_formatter(de_formatter(0))
    for bar in b_n:
        h = bar.get_height()
        ax.text(bar.get_x() + bar.get_width() / 2, h + 0.8, fmt_de(h, 1), ha="center", va="bottom", fontsize=7.0, color=PAL["ink"])
    for bar in b_g:
        h = bar.get_height()
        ax2.text(bar.get_x() + bar.get_width() / 2, h + 15, f"{h:.0f}", ha="center", va="bottom", fontsize=7.0, color=PAL["navy"])
    l1, lb1 = ax.get_legend_handles_labels()
    l2, lb2 = ax2.get_legend_handles_labels()
    ax.legend(l1 + l2, lb1 + lb2, fontsize=6.8, loc="upper left", frameon=False)

    # (c) Cross-camera radiometric agreement (Nature enclosed box + inward ticks)
    ax = axes[1, 0]
    pairs = data["matched_pairs"]
    t_vals = [p["t1020_T_skin_max_C"] for p in pairs]
    g_vals = [p["gf346_T_skin_max_C"] for p in pairs]
    p_cols = [PAL["pine"] if p["privacy_status"] == "ROI_MASKED" else PAL["mid_gray"] for p in pairs]
    ax.scatter(t_vals, g_vals, c=p_cols, s=34, edgecolors="#222222", linewidths=0.6, zorder=3)
    lims = [31.5, 38.5]
    ax.plot(lims, lims, "k--", lw=0.95, label="1:1-Linie ($\\Delta = 0\\,\\mathrm{K}$)")
    ps = data["cross_camera_pair_stats"]
    ax.fill_between(lims, [l - 1.0 for l in lims], [l + 1.0 for l in lims], color=PAL["accent_fill"], alpha=0.85, zorder=1, label="$\\pm 1{,}0\\,\\mathrm{K}$-Korridor")
    style_box_axes(ax, grid=True)
    ax.set_xlim(lims)
    ax.set_ylim(lims)
    ax.xaxis.set_major_formatter(de_formatter(0))
    ax.yaxis.set_major_formatter(de_formatter(0))
    ax.set_xlabel("FLIR T1020 (LWIR 10,0 µm) — $T_{\\max}$ [°C]")
    ax.set_ylabel("FLIR GF346 (MWIR 4,6 µm) — $T_{\\max}$ [°C]")
    panel_title(ax, "c", f"Spektraler Abgleich (n = {ps['n_all_pairs']} Paare)")
    ax.legend(fontsize=6.8, loc="upper left", frameon=False)
    ax.text(
        0.96, 0.06,
        f"r = {fmt_de(ps['pearson_T_max'], 3)}\nMAE = {fmt_de(ps['mae_T_max_K'], 2)} K\nBias = +{fmt_de(ps['bias_T_max_K_T1020_minus_GF346'], 2)} K",
        transform=ax.transAxes, ha="right", va="bottom", fontsize=7.2, color=PAL["ink"],
    )

    # (d) Frangi Vascular Coverage & Contrast
    ax = axes[1, 1]
    vasc = [cs[c]["mean_vascular_area_pct"] for c in cams]
    dt_med = [cs[c]["mean_DeltaT_max_med_K"] for c in cams]
    b_v = ax.bar(x - 0.18, vasc, width=0.34, color=cam_cols, edgecolor="#222222", lw=0.5, label="Frangi-Fläche [% Gewebe]")
    ax2_d = ax.twinx()
    b_dt = ax2_d.bar(x + 0.18, dt_med, width=0.34, color=PAL["rust"], edgecolor="#222222", lw=0.5, label="$\\Delta T_{\\mathrm{max-Med}}$ [K]")
    ax2_d.axhline(2.2, color=PAL["pine"], ls="--", lw=1.0, label="Armstrong-Schwelle (2,2 K)")
    style_bar_axes(ax, "y")
    ax2_d.spines["top"].set_visible(False)
    ax2_d.spines["right"].set_linewidth(0.7)
    ax2_d.tick_params(axis="y", direction="out", length=3.5, width=0.7, labelsize=7.5)
    ax.set_xticks(x)
    ax.set_xticklabels(short_names, fontsize=7.3)
    ax.set_ylabel("Frangi-Gefäßanteil [%]")
    ax2_d.set_ylabel("Kontrast $\\Delta T_{\\mathrm{max-Med}}$ [K]", color=PAL["rust"])
    panel_title(ax, "d", "Frangi-Gefäßfläche & Kontrast")
    ax.set_ylim(0, 124)
    ax2_d.set_ylim(0, 7.5)
    ax2_d.yaxis.set_major_formatter(de_formatter(1))
    for bar in b_v:
        h = bar.get_height()
        ax.text(bar.get_x() + bar.get_width() / 2, h + 1.5, f"{fmt_de(h, 1)} %", ha="center", va="bottom", fontsize=6.7, color=PAL["ink"])
    for bar in b_dt:
        h = bar.get_height()
        ax2_d.text(bar.get_x() + bar.get_width() / 2, h + 0.12, f"{fmt_de(h, 2)} K", ha="center", va="bottom", fontsize=6.7, color=PAL["rust"])
    l1, lb1 = ax.get_legend_handles_labels()
    l2, lb2 = ax2_d.get_legend_handles_labels()
    ax.legend(l1 + l2, lb1 + lb2, fontsize=6.6, loc="upper center", ncol=2, frameon=False)

    fig.subplots_adjust(left=0.08, right=0.92, top=0.93, bottom=0.10, wspace=0.40, hspace=0.38)
    out_p = os.path.join(OUT_DIR, "jufo_3kamera_sensor_benchmark.png")
    fig.savefig(out_p, dpi=300, bbox_inches="tight", pad_inches=0.06)
    plt.close(fig)
    print("Saved", out_p)


def render_inferno_roi_panel(ax, temp_c: np.ndarray, crop_frac, vmin: float, vmax: float, boxes: list, title: str, badge: str = "", frangi_mask: np.ndarray = None):
    """Render full-detail Inferno ROI panel on white academic paper with thin crisp frames."""
    h, w = temp_c.shape
    xf0, xf1, yf0, yf1 = crop_frac
    x0, x1 = int(round(xf0 * w)), int(round(xf1 * w))
    y0, y1 = int(round(yf0 * h)), int(round(yf1 * h))
    roi = temp_c[y0:y1, x0:x1]
    rh, rw = roi.shape

    norm = np.clip((roi - vmin) / max(vmax - vmin, 0.5), 0.0, 1.0)
    rgb = plt.get_cmap("inferno")(norm)[:, :, :3].copy()

    if frangi_mask is not None:
        fm = frangi_mask[y0:y1, x0:x1]
        skin = roi >= max(24.5, vmin)
        ov = fm & skin
        rgb[ov] = 0.50 * rgb[ov] + 0.50 * np.array([0.0, 0.90, 1.0])

    ax.imshow(rgb)
    measured = []
    for prefix, col, (bx0, by0, bx1, by1), mode in boxes:
        px0, px1 = int(round(bx0 * rw)), int(round(bx1 * rw))
        py0, py1 = int(round(by0 * rh)), int(round(by1 * rh))
        patch = roi[py0:py1, px0:px1]
        if mode == "max":
            val = float(patch.max())
        else:
            vals = patch[patch >= 18.0] if np.any(patch >= 18.0) else patch.ravel()
            val = float(vals.mean())
        measured.append(val)
        ax.add_patch(plt.Rectangle((px0, py0), px1 - px0, py1 - py0, fill=False, edgecolor=col, linewidth=1.25))
        tx, ha_box = (px1, "right") if bx0 >= 0.70 else (px0, "left")
        ax.text(
            tx, max(14, py0 - 5), f"{prefix}: {fmt_de(val, 1)} °C",
            color="#FFFFFF", fontsize=5.9, fontweight="bold", ha=ha_box, va="bottom",
            bbox=dict(boxstyle="square,pad=0.12", facecolor="#111111", alpha=0.78, edgecolor="none"),
        )

    if badge:
        ax.text(
            0.5, 0.03, badge,
            transform=ax.transAxes, ha="center", va="bottom", fontsize=5.9, fontweight="bold", color="#FFFFFF",
            bbox=dict(boxstyle="square,pad=0.14", facecolor="#111111", alpha=0.82, edgecolor="none"),
        )
    ax.set_title(title, fontsize=7.5, fontweight="bold", color=PAL["ink"], loc="left", pad=3.5)
    ax.set_xticks([])
    ax.set_yticks([])
    for sp in ax.spines.values():
        sp.set_visible(True)
        sp.set_edgecolor("#222222")
        sp.set_linewidth(0.6)
    return measured


def fig2_censored_highlights():
    """Clean white-paper 3x3 cross-camera comparison with full-detail Inferno ROI boxes & Frangi overlay."""
    apply_pub_style()
    fig, axes = plt.subplots(3, 3, figsize=(7.2, 5.75), dpi=300)

    t_5034 = parse_flir_fff_radiometric(os.path.join(RAW_T1020, "FLIR5034.jpg"))["temp_C"]
    g_0193 = parse_flir_fff_radiometric(os.path.join(RAW_GF346, "IR_0193.jpg"))["temp_C"]
    m_5034_vasc = np.array(Image.open(os.path.join(MASK_BASE, "T1020", "FLIR5034_masks", "vascular_mask.png")).convert("L")) > 0

    t_5046 = parse_flir_fff_radiometric(os.path.join(RAW_T1020, "FLIR5046.jpg"))["temp_C"]
    g_0203 = parse_flir_fff_radiometric(os.path.join(RAW_GF346, "IR_0203.jpg"))["temp_C"]
    m_5046_vasc = np.array(Image.open(os.path.join(MASK_BASE, "T1020", "FLIR5046_masks", "vascular_mask.png")).convert("L")) > 0

    g_0237 = parse_flir_fff_radiometric(os.path.join(RAW_GF346, "IR_0237.jpg"))["temp_C"]
    g_0241 = parse_flir_fff_radiometric(os.path.join(RAW_GF346, "IR_0241.jpg"))["temp_C"]
    m_0241_vasc = np.array(Image.open(os.path.join(MASK_BASE, "GF346", "IR_0241_masks", "vascular_mask.png")).convert("L")) > 0

    r1_boxes_t = [
        ("R-ZF", "#38BDF8", (0.158, 0.573, 0.234, 0.921), "mean"),
        ("L-ZF", "#4ADE80", (0.739, 0.573, 0.815, 0.933), "mean"),
        ("R-Hand", "#FACC15", (0.261, 0.293, 0.370, 0.451), "mean"),
    ]
    r1_boxes_g = [
        ("R-ZF", "#38BDF8", (0.168, 0.561, 0.239, 0.896), "mean"),
        ("L-ZF", "#4ADE80", (0.745, 0.561, 0.815, 0.909), "mean"),
        ("R-Hand", "#FACC15", (0.261, 0.280, 0.370, 0.439), "mean"),
    ]
    m1 = render_inferno_roi_panel(axes[0, 0], t_5034, (0.04, 0.96, 0.14, 0.96), 19.5, 33.5, r1_boxes_t, "(a) M2-P01 · T1020 (FLIR5034)")
    axes[0, 0].texts[-1].set_text(f"R-Hand: {fmt_de(m1[2], 1)} °C")
    m2 = render_inferno_roi_panel(axes[0, 1], g_0193, (0.04, 0.96, 0.14, 0.96), 19.5, 33.2, r1_boxes_g, "(b) M2-P01 · GF346 (IR_0193)")
    render_inferno_roi_panel(
        axes[0, 2], t_5034, (0.04, 0.96, 0.14, 0.96), 19.5, 33.5, r1_boxes_t[:2],
        "(c) M2-P01 Frangi-Maske (Cyan)",
        badge=f"T1020 Δ={fmt_de(m1[0]-m1[1], 2)} K | GF346 Δ={fmt_de(m2[0]-m2[1], 2)} K",
        frangi_mask=m_5034_vasc,
    )

    r2_boxes_t = [
        ("Wade R", "#38BDF8", (0.16, 0.42, 0.32, 0.62), "mean"),
        ("Wade L", "#4ADE80", (0.64, 0.42, 0.80, 0.62), "mean"),
        ("Knöchel", "#FACC15", (0.24, 0.78, 0.38, 0.90), "mean"),
    ]
    r2_boxes_g = [
        ("Wade R", "#38BDF8", (0.14, 0.36, 0.30, 0.56), "mean"),
        ("Wade L", "#4ADE80", (0.66, 0.34, 0.82, 0.54), "mean"),
        ("Knöchel", "#FACC15", (0.66, 0.72, 0.82, 0.86), "mean"),
    ]
    m3 = render_inferno_roi_panel(axes[1, 0], t_5046, (0.16, 0.90, 0.04, 0.98), 26.5, 34.8, r2_boxes_t, "(d) M2-P03 · T1020 (FLIR5046)", badge=f"$T_{{\\mathrm{{max}}}}$ = {fmt_de(t_5046.max(), 1)} °C")
    render_inferno_roi_panel(axes[1, 1], g_0203, (0.08, 0.94, 0.04, 0.98), 26.5, 34.8, r2_boxes_g, "(e) M2-P03 · GF346 (IR_0203)", badge=f"$T_{{\\mathrm{{max}}}}$ = {fmt_de(g_0203.max(), 1)} °C (Δ = −0,28 K)")
    render_inferno_roi_panel(axes[1, 2], t_5046, (0.16, 0.90, 0.04, 0.98), 26.5, 34.8, r2_boxes_t[:2], "(f) M2-P03 Frangi-Netz (79,4 %)", badge=f"Wade R {fmt_de(m3[0], 1)} vs. Knöchel {fmt_de(m3[2], 1)} °C", frangi_mask=m_5046_vasc)

    r3_boxes_a = [
        ("Strumpf", "#4ADE80", (0.48, 0.24, 0.78, 0.37), "mean"),
        ("Knie", "#FACC15", (0.22, 0.18, 0.40, 0.33), "mean"),
        ("Rötung", "#38BDF8", (0.58, 0.75, 0.84, 0.89), "mean"),
    ]
    r3_boxes_b = [
        ("Kern", "#38BDF8", (0.30, 0.46, 0.56, 0.65), "max"),
        ("Rand", "#4ADE80", (0.12, 0.26, 0.28, 0.42), "mean"),
    ]
    m5 = render_inferno_roi_panel(axes[2, 0], g_0237, (0.04, 0.86, 0.03, 0.97), 24.5, 33.8, r3_boxes_a, "(g) M2-P06 · GF346 (IR_0237)")
    axes[2, 0].text(0.5, 0.03, f"Rötung {fmt_de(m5[2], 1)} vs. Strumpf {fmt_de(m5[0], 1)} °C", transform=axes[2, 0].transAxes, ha="center", va="bottom", fontsize=5.8, fontweight="bold", color="#FFFFFF", bbox=dict(boxstyle="square,pad=0.14", facecolor="#111111", alpha=0.82, edgecolor="none"))
    m6 = render_inferno_roi_panel(axes[2, 1], g_0241, (0.04, 0.90, 0.22, 0.98), 25.0, 34.8, r3_boxes_b, "(h) M2-P06 · GF346 (IR_0241)")
    axes[2, 1].text(0.5, 0.03, f"Peak {fmt_de(m6[0], 1)} vs. Rand {fmt_de(m6[1], 1)} °C", transform=axes[2, 1].transAxes, ha="center", va="bottom", fontsize=5.8, fontweight="bold", color="#FFFFFF", bbox=dict(boxstyle="square,pad=0.14", facecolor="#111111", alpha=0.82, edgecolor="none"))
    render_inferno_roi_panel(axes[2, 2], g_0241, (0.04, 0.90, 0.22, 0.98), 25.0, 34.8, r3_boxes_b[:1], "(i) M2-P06 Frangi-Overlay", badge="Bilat. $\\Delta T_{\\mathrm{P95}}$ bis 1,78 K (IR_0245)", frangi_mask=m_0241_vasc)

    sm = plt.cm.ScalarMappable(cmap="inferno", norm=plt.Normalize(vmin=20.0, vmax=35.0))
    sm.set_array([])
    cbar_ax = fig.add_axes([0.92, 0.08, 0.016, 0.84])
    cbar = fig.colorbar(sm, cax=cbar_ax)
    cbar.set_label("Temperatur [°C] (16-Bit FFF)", fontsize=8.2)
    cbar.ax.tick_params(labelsize=7.4)
    cbar.ax.yaxis.set_major_formatter(de_formatter(0))
    cbar.outline.set_linewidth(0.6)

    fig.subplots_adjust(left=0.015, right=0.90, top=0.95, bottom=0.03, wspace=0.08, hspace=0.19)
    out_p = os.path.join(OUT_DIR, "jufo_t1020_vs_gf346_highlights_zensiert.png")
    plt.savefig(out_p, dpi=300, bbox_inches="tight", pad_inches=0.05)
    plt.close(fig)
    print("Saved", out_p)


def fig4_roi_atlas_20261202():
    """Clean white-paper 2x3 ROI Atlas covering all remaining non-sensitive M2 blocks."""
    apply_pub_style()
    fig, axes = plt.subplots(2, 3, figsize=(7.2, 4.45), dpi=300)

    t_5032 = parse_flir_fff_radiometric(os.path.join(RAW_T1020, "FLIR5032.jpg"))["temp_C"]
    t_5042 = parse_flir_fff_radiometric(os.path.join(RAW_T1020, "FLIR5042.jpg"))["temp_C"]
    t_5050 = parse_flir_fff_radiometric(os.path.join(RAW_T1020, "FLIR5050.jpg"))["temp_C"]
    t_5056 = parse_flir_fff_radiometric(os.path.join(RAW_T1020, "FLIR5056.jpg"))["temp_C"]
    g_0229 = parse_flir_fff_radiometric(os.path.join(RAW_GF346, "IR_0229.jpg"))["temp_C"]
    g_0221 = parse_flir_fff_radiometric(os.path.join(RAW_GF346, "IR_0221.jpg"))["temp_C"]

    specs = [
        (axes[0, 0], t_5032, (0.04, 0.96, 0.14, 0.98), 22.0, 35.2, [
            ("R-ZF", "#38BDF8", (0.168, 0.631, 0.245, 0.970), "mean"),
            ("L-ZF", "#4ADE80", (0.690, 0.631, 0.766, 0.946), "mean"),
            ("R-Hand", "#FACC15", (0.217, 0.310, 0.326, 0.476), "mean"),
        ], "(a) M2-P01 Hände (FLIR5032)"),
        (axes[0, 1], t_5042, (0.08, 0.92, 0.28, 0.97), 27.0, 36.2, [
            ("Knie R", "#38BDF8", (0.10, 0.16, 0.28, 0.32), "mean"),
            ("Strumpf R", "#4ADE80", (0.12, 0.56, 0.30, 0.74), "mean"),
            ("Strumpf L", "#FACC15", (0.72, 0.54, 0.88, 0.72), "mean"),
        ], "(b) M2-P02 Knie (FLIR5042)"),
        (axes[0, 2], t_5050, (0.04, 0.85, 0.04, 0.96), 27.5, 34.4, [
            ("Wärmezone", "#38BDF8", (0.28, 0.34, 0.52, 0.58), "max"),
            ("Rand-Wade", "#4ADE80", (0.42, 0.74, 0.60, 0.90), "mean"),
        ], "(c) M2-P03 Wade (FLIR5050)"),
        (axes[1, 0], t_5056, (0.12, 0.88, 0.12, 0.98), 24.0, 34.8, [
            ("Schienb. R", "#38BDF8", (0.12, 0.32, 0.28, 0.52), "mean"),
            ("Schienb. L", "#FACC15", (0.83, 0.42, 0.95, 0.62), "mean"),
            ("Füßling R", "#4ADE80", (0.08, 0.75, 0.24, 0.89), "mean"),
        ], "(d) M2-P04 Beine (FLIR5056)"),
        (axes[1, 1], g_0229, (0.18, 0.85, 0.22, 0.94), 23.0, 34.4, [
            ("Varizen", "#38BDF8", (0.26, 0.14, 0.44, 0.42), "max"),
            ("Gegenbein", "#FACC15", (0.50, 0.18, 0.66, 0.42), "mean"),
            ("Überschuh", "#4ADE80", (0.54, 0.72, 0.76, 0.86), "mean"),
        ], "(e) M2-P05 Stehend (IR_0229)"),
        (axes[1, 2], g_0221, (0.02, 0.98, 0.02, 0.98), 29.5, 35.5, [
            ("Hautfeld", "#38BDF8", (0.52, 0.48, 0.72, 0.66), "max"),
            ("Linie", "#4ADE80", (0.34, 0.32, 0.48, 0.44), "mean"),
        ], "(f) M2-MACRO-PALM (IR_0221)"),
    ]

    for ax, tc, cfrac, vmin, vmax, boxes, title in specs:
        vals = render_inferno_roi_panel(ax, tc, cfrac, vmin, vmax, boxes, title)
        if len(vals) >= 2:
            if "M2-P01" in title:
                btxt = f"ΔT(R−L) = +{fmt_de(vals[0]-vals[1], 2)} K"
            elif "M2-P02" in title:
                btxt = f"Knie {fmt_de(vals[0], 1)} vs. Strumpf {fmt_de(vals[1], 1)} °C"
            elif "M2-P04" in title:
                btxt = f"Bein {fmt_de(vals[0], 1)} vs. Füßling {fmt_de(vals[2], 1)} °C"
            else:
                btxt = f"Spanne = +{fmt_de(vals[0]-vals[1], 2)} K"
            ax.text(
                0.5, 0.03, btxt, transform=ax.transAxes, ha="center", va="bottom",
                fontsize=5.8, fontweight="bold", color="#FFFFFF",
                bbox=dict(boxstyle="square,pad=0.14", facecolor="#111111", alpha=0.82, edgecolor="none"),
            )

    sm = plt.cm.ScalarMappable(cmap="inferno", norm=plt.Normalize(vmin=23.0, vmax=35.5))
    sm.set_array([])
    cbar_ax = fig.add_axes([0.92, 0.08, 0.016, 0.84])
    cbar = fig.colorbar(sm, cax=cbar_ax)
    cbar.set_label("Temperatur [°C] (16-Bit FFF)", fontsize=8.2)
    cbar.ax.tick_params(labelsize=7.4)
    cbar.ax.yaxis.set_major_formatter(de_formatter(1))
    cbar.outline.set_linewidth(0.6)

    fig.subplots_adjust(left=0.015, right=0.90, top=0.93, bottom=0.03, wspace=0.08, hspace=0.20)
    out_p = os.path.join(OUT_DIR, "jufo_klinische_faelle_20261202_roi_atlas.png")
    plt.savefig(out_p, dpi=300, bbox_inches="tight", pad_inches=0.05)
    plt.close(fig)
    print("Saved", out_p)


def fig3_arbeitswelt_3saeulen(data):
    """Clean white-paper 1x2 summary linking all verified cohorts without AI buzzwords."""
    apply_pub_style()
    categories = [
        "Vorfuß-Entzündung\n(test-data, n = 21)",
        "Ulcus cruris post-OP\n(P02, Edge Pro)",
        "Krampfadern\n(P01/03/08, Edge Pro)",
        "Bein-Rötung vs. Strumpf\n(M2-P06, GF346)",
        "Hände Kältetest\n(M2-P01, T1020/GF346)",
    ]
    recs = data["records"]
    m2_p01 = [r for r in recs if r["case_id"] == "M2-P01"]
    m2_p06 = [r for r in recs if r["case_id"] == "M2-P06"]
    m1_p02 = [r for r in recs if r["case_id"] == "M1-Patient_02"]
    m1_var = [r for r in recs if r["case_id"] in ("M1-Patient_01", "M1-Patient_03", "M1-Patient_08")]

    t_max_p01 = max(r["T_skin_max_C"] for r in m2_p01)
    t_min_p01 = min(r["T_frame_min_C"] for r in m2_p01)
    vals = [
        2.20,
        round(max(r["DeltaT_max_med_K"] for r in m1_p02), 2),
        round(max(r["DeltaT_max_med_K"] for r in m1_var), 2),
        round(max(r["bilateral_dT_p95_K"] for r in m2_p06 if r["bilateral_dT_p95_K"] is not None), 2),
        round(t_max_p01 - t_min_p01, 2),
    ]
    labels_exact = [
        "21/21 ≥ 2,2 K (Präz. 80,8 %)",
        f"$\\Delta T_{{\\mathrm{{max-Med}}}}$ = {fmt_de(vals[1], 2)} K",
        f"$\\Delta T_{{\\mathrm{{max-Med}}}}$ = {fmt_de(vals[2], 2)} K (Frangi aktiv)",
        f"Bilat. $\\Delta T_{{\\mathrm{{P95}}}}$ = {fmt_de(vals[3], 2)} K",
        f"Kühlhub = {fmt_de(vals[4], 2)} K ({fmt_de(t_max_p01, 1)} → {fmt_de(t_min_p01, 1)} °C)",
    ]

    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(7.2, 2.95), dpi=300, gridspec_kw={"width_ratios": [1.35, 1.0]})

    y = np.arange(len(categories))
    bar_colors = [PAL["rust"], PAL["rust"], PAL["ochre"], PAL["steel"], PAL["pine"]]
    bars = ax1.barh(y, vals, color=bar_colors, height=0.56, edgecolor="#222222", lw=0.5)
    ax1.axvline(2.2, color=PAL["rust"], ls="--", lw=1.0, label="Armstrong-Schwelle (2,2 K)")
    style_bar_axes(ax1, "x")
    ax1.set_yticks(y)
    ax1.set_yticklabels(categories, fontsize=7.1)
    ax1.invert_yaxis()
    ax1.xaxis.set_major_formatter(de_formatter(0))
    ax1.set_xlabel("Gemessener Temperaturkontrast ΔT [K]")
    panel_title(ax1, "a", "Kontraste über alle Messreihen")
    ax1.set_xlim(0, max(vals) + 10.5)
    ax1.legend(fontsize=6.8, loc="upper right", frameon=False)
    for bar, txt in zip(bars, labels_exact):
        w = bar.get_width()
        ax1.text(w + 0.35, bar.get_y() + bar.get_height() / 2, txt, va="center", ha="left", fontsize=6.8, color=PAL["ink"])

    # (b) Sensor vs runtime operating points (plain text labels, no rounded neon boxes)
    cs = data["camera_summary"]
    cams = ["FLIR Edge Pro", "FLIR T1020", "FLIR GF346"]
    mps = [cs[c]["raw_megapixels"] for c in cams]
    rts = [cs[c]["mean_2d_ms"] for c in cams]
    noises = [cs[c]["median_noise_skin_mK"] for c in cams]
    c_cols = [PAL["navy"], PAL["pine"], PAL["slate"]]

    for c, mp, rt, ns, col in zip(cams, mps, rts, noises, c_cols):
        ax2.scatter([mp], [rt], s=55, color=col, edgecolors="#222222", linewidths=0.7, zorder=4)
        offset_y = 6 if c != "FLIR T1020" else -26
        offset_x = 0.03 if mp < 0.5 else -0.03
        ha = "left" if mp < 0.5 else "right"
        res_lbl = str(cs[c]["raw_resolution"]).replace("x", " × ")
        ax2.text(
            mp + offset_x, rt + offset_y,
            f"{c}\n{res_lbl} · {fmt_de(rt, 1)} ms · $\\sigma$ = {fmt_de(ns, 1)} mK",
            ha=ha, va="center", fontsize=6.7, color=PAL["ink"],
        )

    ax2.axhline(250, color=PAL["mid_gray"], ls=":", lw=0.9)
    style_box_axes(ax2, grid=True)
    ax2.set_xlim(-0.02, 1.04)
    ax2.set_ylim(0, 285)
    ax2.xaxis.set_major_formatter(de_formatter(1))
    ax2.set_xlabel("Radiometrische Rohauflösung [MP]")
    ax2.set_ylabel("Mittlere 2D-Laufzeit [ms]")
    panel_title(ax2, "b", "Kameraauflösung vs. Laufzeit")

    fig.subplots_adjust(left=0.22, right=0.99, top=0.89, bottom=0.16, wspace=0.28)
    out_p = os.path.join(OUT_DIR, "jufo_arbeitswelt_3saeulen_uebersicht.png")
    plt.savefig(out_p, dpi=300, bbox_inches="tight", pad_inches=0.06)
    plt.close(fig)
    print("Saved", out_p)


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    with open(os.path.join(REPO_ROOT, "docs", "validation", "benchmark_20261202_full.json"), encoding="utf-8") as fh:
        data = json.load(fh)
    fig1_sensor_benchmark(data)
    fig2_censored_highlights()
    fig3_arbeitswelt_3saeulen(data)
    fig4_roi_atlas_20261202()


if __name__ == "__main__":
    main()
