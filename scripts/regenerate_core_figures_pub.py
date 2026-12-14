"""
Regenerates the 7 core & Cohort-I publication figures in docs/images/ using the
unified Nature / DIN 461 academic style (scripts/pub_figure_style.py).
All metrics trace directly to docs/validation/ and SCHRIFTLICHE_ARBEIT_JUGEND_FORSCHT.tex.
"""

import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as patches
from matplotlib.colors import Normalize
from matplotlib.cm import ScalarMappable
import numpy as np
from PIL import Image, ImageOps

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(REPO_ROOT, "scripts"))
from pub_figure_style import (
    PAL,
    apply_pub_style,
    de_formatter,
    fmt_de,
    panel_title,
    style_bar_axes,
    style_box_axes,
)

DOCS_IMG = os.path.join(REPO_ROOT, "docs", "images")
STAGE_BACKUP = (
    r"C:\Users\jonan\.gemini\antigravity\brain\19a4bd75-a0e9-4d41-954f-d945cf4d70f2"
    r"\scratch\stage_backup\jufo_pipeline_kompakt_8stufen_orig.png"
)


def make_architektur():
    """Fig 1: Clean DIN/IEEE 5-tier block diagram on white paper."""
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(7.2, 4.4), dpi=300)
    ax.set_xlim(0, 100)
    ax.set_ylim(0, 62)
    ax.axis("off")

    def draw_box(x, y, w, h, title, lines, fill="#FFFFFF", lw=0.85, edge="#222222"):
        box = patches.Rectangle((x, y), w, h, facecolor=fill, edgecolor=edge, linewidth=lw)
        ax.add_patch(box)
        cy_title = y + h - 2.6
        ax.text(x + w / 2, cy_title, title, ha="center", va="top", fontsize=8.4, fontweight="bold", color=PAL["ink"])
        body_y = cy_title - 2.9
        ax.text(x + w / 2, body_y, "\n".join(lines), ha="center", va="top", fontsize=7.2, color="#2B2B2B", linespacing=1.32)

    def arrow(x0, y0, x1, y1, ls="-"):
        ax.annotate(
            "",
            xy=(x1, y1),
            xytext=(x0, y0),
            arrowprops=dict(arrowstyle="-|>", color="#222222", lw=0.9, ls=ls, shrinkA=0, shrinkB=0, mutation_scale=10),
        )

    # Tier 1: Three frontends
    draw_box(2, 48, 41, 12, "Schicht 1a: C# .NET 10 / WPF Workstation", [
        "Klinische PACS-Oberfläche · Dual-Viewport & Split",
        "Multi-ROI, Spiegel-ROI, Goniometer · PDF-Arztbrief",
    ], fill=PAL["soft_fill"])
    draw_box(46, 48, 25, 12, "Schicht 1b: Go Wails v2", [
        "In-Process-Anbindung",
        "HTML5-Canvas-UI",
    ], fill=PAL["soft_fill"])
    draw_box(74, 48, 24, 12, "Schicht 1c: Python CLI", [
        "16-Bit-FFF-Dekoder",
        "Batch- & Benchmark-Skripte",
    ], fill=PAL["soft_fill"])

    # Tier 2: Go Core (subtle academic tint)
    draw_box(2, 31, 96, 12.5, "Schicht 2: Go 1.24+ Deterministischer Bildverarbeitungskern (core/pkg/pipeline)", [
        "42 Stufen in 7 Phasen · Multi-Otsu-Maskierung · 2-Pass-Chamfer-L₂-Erosion · Lambertian 3D-Korrektur",
        "O(N)-Histogramm-Median & Hampel-MAD · Morphologischer White Top-Hat · Frangi-Hesse-Gefäßfilter",
    ], fill=PAL["accent_fill"], lw=1.05, edge=PAL["navy"])

    # Tier 3 & 4
    draw_box(2, 15.5, 46, 11.5, "Schicht 3: 12× x86-64 AVX2 / FMA Assembler", [
        "Plan-9-Syntax (avx2_amd64.s, 32 B/Takt)",
        "min, max, sub, absDiff, thresholdMask, laplacian2D",
    ], fill="#FFFFFF")
    draw_box(52, 15.5, 46, 11.5, "Schicht 4: Embedded Lua 5.1 Regel-Engine", [
        "GopherLua-Sandbox (rules/armstrong_criteria.lua)",
        "Armstrong ΔT ≥ 2,2 K · Tiefenfokus · Venen-Ausschluss",
    ], fill="#FFFFFF")

    # Tier 5: SQLite & Audit
    draw_box(2, 1.5, 96, 10.0, "Schicht 5: Lokale SQLite-Datenbank & Forensisches Audit (DSGVO Art. 9 / 25 / 30)", [
        "Patienten-Pseudonymisierung (ANON-<hash>) · verkettete SHA-256-Prüfsumme (tamper_checksum) · ISO 13485",
    ], fill=PAL["soft_fill"])

    # Clean orthogonal routing (no crossing over boxes!)
    arrow(22.5, 48, 22.5, 43.5)
    arrow(58.5, 48, 58.5, 43.5)
    arrow(86.0, 48, 86.0, 43.5)

    arrow(25.0, 31, 25.0, 27.0)
    arrow(75.0, 31, 75.0, 27.0)

    # Clean side bus from Tier 2 right edge down to Tier 5 without crossing Tier 4
    ax.plot([98, 99.3, 99.3], [37.2, 37.2, 6.5], color="#222222", lw=0.85, ls="--")
    arrow(99.3, 6.5, 98.0, 6.5, ls="--")
    arrow(50.0, 15.5, 50.0, 11.5)

    out = os.path.join(DOCS_IMG, "jufo_architektur_5tier_v5.png")
    fig.savefig(out, dpi=300, bbox_inches="tight", pad_inches=0.06)
    plt.close(fig)
    print(f"[OK] {out}")


def make_pipeline_8stufen():
    """Fig 2: Re-layout the 8 real Go-core stage images on clean white academic grid."""
    apply_pub_style()
    src_path = STAGE_BACKUP if os.path.exists(STAGE_BACKUP) else os.path.join(DOCS_IMG, "jufo_pipeline_kompakt_8stufen.png")
    src = Image.open(src_path).convert("RGB")
    cols = [(34, 561), (599, 1126), (1164, 1690), (1728, 2255)]
    rows = [(220, 616), (819, 1215)]
    titles = [
        "(a) Roh-Thermogramm (LWIR)",
        "(b) Multi-Otsu Gewebemaske",
        "(c) Chamfer-$L_2$ & 3D-Tiefe",
        "(d) Lambertian-Kantenkorrektur",
        "(e) AVX2 White Top-Hat",
        "(f) Hampel-MAD Hotspot-Maske",
        "(g) Frangi-Hesse Gefäßbaum",
        "(h) Finales Diagnose-Overlay",
    ]

    fig, axes = plt.subplots(2, 4, figsize=(7.2, 3.65), dpi=300)
    for idx, ax in enumerate(axes.flat):
        r, c = divmod(idx, 4)
        x0, x1 = cols[c]
        y0, y1 = rows[r]
        crop = np.asarray(src.crop((x0, y0, x1, y1)))
        ax.imshow(crop)
        ax.set_title(titles[idx], fontsize=7.6, fontweight="bold", color=PAL["ink"], pad=3.5)
        ax.set_xticks([])
        ax.set_yticks([])
        for sp in ax.spines.values():
            sp.set_visible(True)
            sp.set_linewidth(0.6)
            sp.set_color("#222222")

    fig.subplots_adjust(left=0.015, right=0.985, top=0.93, bottom=0.02, wspace=0.07, hspace=0.18)
    out = os.path.join(DOCS_IMG, "jufo_pipeline_kompakt_8stufen.png")
    fig.savefig(out, dpi=300, bbox_inches="tight", pad_inches=0.05)
    plt.close(fig)
    print(f"[OK] {out}")


def make_workstation_roi_calib():
    """Fig 3: (a) Multi-ROI & Mirror on real bild (11); (b) Stefan-Boltzmann curve."""
    apply_pub_style()
    fig = plt.figure(figsize=(7.2, 3.15), dpi=300)
    ax_img = fig.add_axes([0.065, 0.145, 0.365, 0.74])
    cax = fig.add_axes([0.440, 0.145, 0.014, 0.74])
    ax_cur = fig.add_axes([0.585, 0.145, 0.395, 0.74])

    im = Image.open(os.path.join(REPO_ROOT, "test-data", "bild (11).jpeg")).convert("RGB")
    arr = np.asarray(im)
    h, w, _ = arr.shape
    ax_img.imshow(arr, extent=[0, w, h, 0])
    style_box_axes(ax_img, grid=False)
    ax_img.tick_params(direction="out", top=False, right=False, labelsize=7.2)
    ax_img.set_xlabel("X [px] (Maßstab: 0,60 mm/px)", fontsize=8.0)
    ax_img.set_ylabel("Y [px]", fontsize=8.0)
    panel_title(ax_img, "a", "Kalibriertes Multi-ROI- & Spiegelprinzip")

    # Interpedal symmetry axis
    ax_img.axvline(792, color="#E2E8F0", ls="--", lw=1.0)
    # R1 Hallux focus & mirrored contralateral ROI
    ax_img.add_patch(patches.Rectangle((520, 295), 82, 130, lw=1.5, edgecolor="#38BDF8", facecolor="none"))
    ax_img.add_patch(patches.Rectangle((982, 315), 82, 110, lw=1.5, edgecolor="#4ADE80", facecolor="none", ls="--"))
    ax_img.annotate("", xy=(975, 365), xytext=(608, 355), arrowprops=dict(arrowstyle="<->", color="#F8FAFC", lw=1.1))
    # Calibrated ruler at bottom-left
    ax_img.plot([425, 625], [845, 845], color="#FACC15", lw=1.8)
    ax_img.plot([425, 425], [832, 858], color="#FACC15", lw=1.4)
    ax_img.plot([625, 625], [832, 858], color="#FACC15", lw=1.4)

    # Crisp minimal text callouts (no neon boxes)
    txt_kw = dict(color="#FFFFFF", fontsize=6.7, fontweight="bold", bbox=dict(boxstyle="square,pad=0.18", facecolor="#111111", edgecolor="none", alpha=0.78))
    ax_img.text(510, 265, "R1 Hallux (Max 39,2 °C)", ha="right", va="bottom", **txt_kw)
    ax_img.text(985, 285, "Spiegel-ROI (26,0 °C)", ha="left", va="bottom", **txt_kw)
    ax_img.text(792, 175, "ΔT = +8,6 K (≥ 2,2 K)", ha="center", va="center", color="#FDE047", fontsize=7.0, fontweight="bold",
                bbox=dict(boxstyle="square,pad=0.2", facecolor="#111111", edgecolor="#FDE047", lw=0.6, alpha=0.82))
    ax_img.text(525, 925, "120,0 mm (200 px)", ha="center", va="top", color="#FACC15", fontsize=6.7, fontweight="bold",
                bbox=dict(boxstyle="square,pad=0.15", facecolor="#111111", edgecolor="none", alpha=0.75))

    sm = ScalarMappable(norm=Normalize(20.0, 42.0), cmap=plt.cm.inferno)
    sm.set_array([])
    cb = fig.colorbar(sm, cax=cax)
    cb.set_label("Temperatur [°C] (ε = 0,98)", fontsize=7.8)
    cb.ax.tick_params(labelsize=7.0)
    cb.ax.yaxis.set_major_formatter(de_formatter(1))
    cb.outline.set_linewidth(0.6)

    # Panel (b) Stefan-Boltzmann curve
    eps = np.linspace(0.85, 1.00, 200)
    t_refl_k = 22.0 + 273.15
    for t_app_c, lbl, col, ls in [
        (37.0, "$T_{\\mathrm{app}} = 37{,}0\\,^\\circ\\mathrm{C}$ (Entzündung)", PAL["rust"], "-"),
        (35.0, "$T_{\\mathrm{app}} = 35{,}0\\,^\\circ\\mathrm{C}$ (Hyperthermie)", PAL["ochre"], "--"),
        (32.0, "$T_{\\mathrm{app}} = 32{,}0\\,^\\circ\\mathrm{C}$ (Normale Haut)", PAL["navy"], "-."),
    ]:
        t_app_k = t_app_c + 273.15
        t_obj_c = ((t_app_k**4 - (1.0 - eps) * t_refl_k**4) / eps) ** 0.25 - 273.15
        ax_cur.plot(eps, t_obj_c, color=col, ls=ls, lw=1.4, label=lbl)

    ax_cur.axvspan(0.87, 0.93, color=PAL["soft_fill"], zorder=0)
    ax_cur.axvline(0.98, color=PAL["pine"], ls=":", lw=1.1)
    ax_cur.text(0.90, 35.15, "Verband/Textil\n(Abschirmung)", ha="center", va="center", fontsize=6.8, color=PAL["muted"])
    ax_cur.text(0.974, 39.42, "Haut (ε = 0,98)", ha="right", va="top", fontsize=6.8, fontweight="bold", color=PAL["pine"])

    style_box_axes(ax_cur, grid=True)
    ax_cur.set_xlim(0.85, 1.005)
    ax_cur.set_ylim(30.3, 39.7)
    ax_cur.xaxis.set_major_formatter(de_formatter(2))
    ax_cur.yaxis.set_major_formatter(de_formatter(0))
    ax_cur.set_xlabel("Eingestellter Emissionsgrad ε", fontsize=8.0)
    ax_cur.set_ylabel("Rekonstruierte Objekttemperatur $T_{\\mathrm{obj}}$ [°C]", fontsize=8.0)
    panel_title(ax_cur, "b", "Stefan-Boltzmann-$T^4$-Korrektur ($T_{\\mathrm{refl}} = 22\\,^\\circ\\mathrm{C}$)")
    ax_cur.legend(loc="lower left", fontsize=6.8, frameon=False)

    out = os.path.join(DOCS_IMG, "jufo_workstation_roi_kalibrierung.png")
    fig.savefig(out, dpi=300, bbox_inches="tight", pad_inches=0.06)
    plt.close(fig)
    print(f"[OK] {out}")


def make_gt_validation_9bilder():
    """Fig 4: Per-image Dice/Precision & method comparison matching Tab. 1 exactly."""
    apply_pub_style()
    labels = ["B1", "B10", "B11", "B12", "B13", "B14", "B15", "B16", "B17"]
    dice = [0.5451, 0.5262, 0.4502, 0.5823, 0.6269, 0.5567, 0.5010, 0.4625, 0.4284]
    prec = [0.5246, 0.9933, 0.9294, 0.8651, 0.8741, 0.8334, 0.6335, 0.6169, 1.0000]

    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(7.2, 3.05), dpi=300, gridspec_kw={"width_ratios": [1.45, 1.0]})

    x = np.arange(len(labels))
    w = 0.36
    b1 = ax1.bar(x - w / 2, dice, w, label="Dice (Mittelwert 0,5199)", color=PAL["navy"], edgecolor="#222222", lw=0.5)
    b2 = ax1.bar(x + w / 2, prec, w, label="Präzision (Mittelwert 0,8078)", color=PAL["steel"], edgecolor="#222222", lw=0.5, hatch="///")
    ax1.axhline(0.5199, color=PAL["navy"], ls="--", lw=0.9)
    ax1.axhline(0.8078, color=PAL["steel"], ls=":", lw=1.0)

    for rect in b1:
        v = rect.get_height()
        ax1.text(rect.get_x() + rect.get_width() / 2, v + 0.02, fmt_de(v, 2), ha="center", va="bottom", fontsize=6.4, rotation=90, color=PAL["ink"])
    for rect in b2:
        v = rect.get_height()
        ax1.text(rect.get_x() + rect.get_width() / 2, v + 0.02, fmt_de(v, 2), ha="center", va="bottom", fontsize=6.4, rotation=90, color=PAL["muted"])

    style_bar_axes(ax1, "y")
    ax1.set_xticks(x)
    ax1.set_xticklabels(labels)
    ax1.set_ylim(0, 1.38)
    ax1.yaxis.set_major_formatter(de_formatter(1))
    ax1.set_ylabel("Metrik-Wert (0 bis 1)")
    panel_title(ax1, "a", "Ground-Truth-Validierung (n = 9 Aufnahmen)")
    ax1.legend(loc="upper left", ncol=2, fontsize=6.8, frameon=False)

    # Panel (b): method comparison
    m_names = ["Otsu-\nBasis", "Py/Rust-\nBasis", "Go/AVX2\nMean Dice", "Go/AVX2\nPräzision"]
    m_vals = [0.0043, 0.3250, 0.5199, 0.8078]
    m_cols = [PAL["mid_gray"], PAL["ochre"], PAL["navy"], PAL["pine"]]
    bars = ax2.bar(np.arange(4), m_vals, width=0.54, color=m_cols, edgecolor="#222222", lw=0.55)
    for bar, v in zip(bars, m_vals):
        ax2.text(bar.get_x() + bar.get_width() / 2, v + 0.025, fmt_de(v, 4), ha="center", va="bottom", fontsize=7.4, fontweight="bold", color=PAL["ink"])

    ax2.text(
        0.04, 0.94,
        "Hallux-Testreihe: 21/21 erkannt (100 %)\nWilcoxon vs. Otsu: p = 0,0046",
        transform=ax2.transAxes, va="top", ha="left", fontsize=7.2, color=PAL["ink"],
    )
    style_bar_axes(ax2, "y")
    ax2.set_xticks(np.arange(4))
    ax2.set_xticklabels(m_names, fontsize=7.5)
    ax2.set_ylim(0, 1.12)
    ax2.yaxis.set_major_formatter(de_formatter(1))
    ax2.set_ylabel("Vergleichskennzahl")
    panel_title(ax2, "b", "Verfahrensvergleich")

    fig.subplots_adjust(left=0.07, right=0.99, top=0.88, bottom=0.14, wspace=0.25)
    out = os.path.join(DOCS_IMG, "jufo_gt_validation_9bilder.png")
    fig.savefig(out, dpi=300, bbox_inches="tight", pad_inches=0.06)
    plt.close(fig)
    print(f"[OK] {out}")


def make_hallux_grid():
    """Fig 5: Clean white-paper 3x3 comparison grid for Bild 1, Bild 11, Bild 17."""
    apply_pub_style()
    cases = [
        {
            "title": "Bild 1 (Plantarer Hallux)",
            "img": os.path.join(REPO_ROOT, "test-data", "bild (1).jpeg"),
            "gt": os.path.join(REPO_ROOT, "test-data", "ground_truth", "bild (1)_mask.png"),
            "bbox": [496, 316, 572, 459],
            "center": (533, 372),
            "lines": [
                "Klasse: INFLAMMATION",
                "Kontralat. ΔT: 49 LSB",
                "Top-Hat-Prominenz: 73 LSB",
                "Laplace $\\nabla^2 T$: −17,0 | Halo: +12,2",
                "Dice: 0,5451 | Präz.: 52,5 %",
            ],
        },
        {
            "title": "Bild 11 (Großzehengrundgelenk)",
            "img": os.path.join(REPO_ROOT, "test-data", "bild (11).jpeg"),
            "gt": os.path.join(REPO_ROOT, "test-data", "ground_truth", "bild (11).png"),
            "bbox": [521, 286, 597, 389],
            "center": (561, 316),
            "lines": [
                "Klasse: INFLAMMATION",
                "Kontralat. ΔT: 85 LSB",
                "Top-Hat-Prominenz: 71 LSB",
                "Laplace $\\nabla^2 T$: −11,0 | Halo: +38,6",
                "Dice: 0,4502 | Präz.: 92,9 %",
            ],
        },
        {
            "title": "Bild 17 (Subklinischer Herd)",
            "img": os.path.join(REPO_ROOT, "test-data", "bild (17).jpeg"),
            "gt": os.path.join(REPO_ROOT, "test-data", "ground_truth", "bild (17).png"),
            "bbox": [547, 501, 607, 598],
            "center": (571, 525),
            "lines": [
                "Klasse: INFLAMMATION",
                "Kontralat. ΔT: 71 LSB",
                "Top-Hat-Prominenz: 95 LSB",
                "Laplace $\\nabla^2 T$: −8,0 | Halo: +45,0",
                "Dice: 0,4284 | Präz.: 100,0 %",
            ],
        },
    ]

    fig, axes = plt.subplots(3, 3, figsize=(7.2, 6.45), dpi=300, gridspec_kw={"width_ratios": [1.0, 1.0, 1.08]})
    for row, rc in enumerate(cases):
        im_rgb = np.array(ImageOps.exif_transpose(Image.open(rc["img"])).convert("RGB"))
        gt_arr = np.array(Image.open(rc["gt"]).convert("L")) > 127
        x1, y1, x2, y2 = rc["bbox"]
        cx, cy = rc["center"]

        # Col 1: Go detection
        ax_o = axes[row, 0]
        ax_o.imshow(im_rgb)
        ax_o.add_patch(patches.Rectangle((x1, y1), x2 - x1, y2 - y1, lw=1.4, edgecolor="#38BDF8", facecolor="none"))
        ax_o.scatter([cx], [cy], color="#38BDF8", marker="+", s=45, linewidths=1.1)
        ax_o.set_xticks([]); ax_o.set_yticks([])
        for sp in ax_o.spines.values():
            sp.set_visible(True); sp.set_linewidth(0.6); sp.set_color("#222222")
        ax_o.set_title(f"(a) Go/AVX2-Detektion · {rc['title']}" if row == 0 else rc["title"], loc="left", fontsize=7.4, fontweight="bold", pad=3)

        # Col 2: Ground-Truth contour overlay
        ax_g = axes[row, 1]
        overlay = im_rgb.copy().astype(np.float32)
        overlay[gt_arr] = overlay[gt_arr] * 0.50 + np.array([210.0, 45.0, 45.0]) * 0.50
        ax_g.imshow(overlay.astype(np.uint8))
        ax_g.contour(gt_arr.astype(float), levels=[0.5], colors=["#FDE047"], linewidths=1.0)
        ax_g.set_xticks([]); ax_g.set_yticks([])
        for sp in ax_g.spines.values():
            sp.set_visible(True); sp.set_linewidth(0.6); sp.set_color("#222222")
        if row == 0:
            ax_g.set_title("(b) Experten-Referenzmaske", loc="left", fontsize=7.4, fontweight="bold", pad=3)

        # Col 3: Clean white scientific telemetry box + inset zoom
        ax_t = axes[row, 2]
        ax_t.set_facecolor("#FFFFFF")
        for sp in ax_t.spines.values():
            sp.set_visible(True); sp.set_linewidth(0.6); sp.set_color("#777777")
        ax_t.set_xticks([]); ax_t.set_yticks([])
        ax_t.text(0.05, 0.93, "\n".join(rc["lines"]), transform=ax_t.transAxes, va="top", ha="left", fontsize=7.0, linespacing=1.38, color=PAL["ink"])

        h_img, w_img = im_rgb.shape[:2]
        pad = 95
        zx1, zy1 = max(0, cx - pad), max(0, cy - pad)
        zx2, zy2 = min(w_img, cx + pad), min(h_img, cy + pad)
        crop = im_rgb[zy1:zy2, zx1:zx2]
        ax_in = ax_t.inset_axes([0.58, 0.06, 0.38, 0.42])
        ax_in.imshow(crop)
        ax_in.add_patch(patches.Rectangle((x1 - zx1, y1 - zy1), x2 - x1, y2 - y1, lw=1.1, edgecolor="#38BDF8", facecolor="none"))
        ax_in.set_xticks([]); ax_in.set_yticks([])
        for sp in ax_in.spines.values():
            sp.set_visible(True); sp.set_linewidth(0.5); sp.set_color("#222222")
        ax_in.set_title("Detail", fontsize=6.4, pad=1.5)
        if row == 0:
            ax_t.set_title("(c) Messwerte & Ausschnitt", loc="left", fontsize=7.4, fontweight="bold", pad=3)

    fig.subplots_adjust(left=0.015, right=0.985, top=0.96, bottom=0.02, wspace=0.08, hspace=0.14)
    out = os.path.join(DOCS_IMG, "testdaten_hallux_entzuendung_grid.png")
    fig.savefig(out, dpi=300, bbox_inches="tight", pad_inches=0.05)
    plt.close(fig)
    print(f"[OK] {out}")


def make_runtime_42():
    """Fig 6: Clean horizontal phase runtimes + per-image bars."""
    apply_pub_style()
    phases = [
        "Phase 1: Kalibrierung & Filter (1–6)",
        "Phase 2: Multi-Otsu & Chamfer-L₂ (7–12)",
        "Phase 3: 3D-Silhouette [opt.] (13–18)",
        "Phase 4: AVX2 White Top-Hat (19–24)",
        "Phase 5: Hampel-MAD & Schwelle (25–30)",
        "Phase 6: Frangi-Hesse-Filter (31–36)",
        "Phase 7: Merkmale & Lua-Triage (37–42)",
    ]
    ms = [19.0, 41.1, 307.0, 31.2, 48.8, 14.1, 25.7]
    cols = [PAL["navy"], PAL["navy"], PAL["mid_gray"], PAL["navy"], PAL["navy"], PAL["navy"], PAL["navy"]]

    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(7.2, 2.95), dpi=300, gridspec_kw={"width_ratios": [1.35, 1.0]})

    y = np.arange(len(phases))[::-1]
    bars = ax1.barh(y, ms, height=0.60, color=cols, edgecolor="#222222", lw=0.5)
    for bar, v in zip(bars, ms):
        ax1.text(v + 5, bar.get_y() + bar.get_height() / 2, f"{fmt_de(v, 1)} ms", va="center", ha="left", fontsize=7.0, color=PAL["ink"])

    ax1.text(0.97, 0.08, "2D-Pfad (Standard): 179,9 ms\nInkl. opt. 3D-Ansicht: 486,8 ms", transform=ax1.transAxes,
             ha="right", va="bottom", fontsize=7.0, color=PAL["muted"])
    style_bar_axes(ax1, "x")
    ax1.set_yticks(y)
    ax1.set_yticklabels(phases, fontsize=7.2)
    ax1.set_xlim(0, 385)
    ax1.set_xlabel("Gemessene Rechenzeit [ms] (1440×1080 px)")
    panel_title(ax1, "a", "Phasenprofil der 42 Stufen (Go + AVX2)")

    b_labels = ["B1", "B10", "B11", "B12", "B13", "B14", "B15", "B16", "B17"]
    b_vals = [265.1, 333.2, 238.3, 253.8, 272.1, 223.3, 234.8, 235.8, 176.7]
    bx = np.arange(len(b_labels))
    bars2 = ax2.bar(bx, b_vals, width=0.58, color=PAL["steel"], edgecolor="#222222", lw=0.5, label="Einzelmessung")
    ax2.axhline(248.1, color=PAL["navy"], ls="--", lw=1.0, label="Mittelwert: 248,1 ms")
    ax2.axhline(500.0, color=PAL["rust"], ls=":", lw=1.0, label="Echtzeitlimit: 500 ms")
    for bar, v in zip(bars2, b_vals):
        y_lbl = v + 12 if 215 <= v <= 248 else v + 8
        ax2.text(bar.get_x() + bar.get_width() / 2, y_lbl, f"{int(round(v))}", ha="center", va="bottom", fontsize=6.6, color=PAL["ink"],
                 bbox=dict(boxstyle="square,pad=0.05", facecolor="#FFFFFF", edgecolor="none", alpha=0.88))

    style_bar_axes(ax2, "y")
    ax2.set_xticks(bx)
    ax2.set_xticklabels(b_labels, fontsize=7.3)
    ax2.set_ylim(0, 700)
    ax2.set_ylabel("Laufzeit [ms]")
    panel_title(ax2, "b", "Einzellaufzeiten (n = 9)")
    ax2.legend(loc="upper right", fontsize=6.8, frameon=False)

    fig.subplots_adjust(left=0.28, right=0.99, top=0.88, bottom=0.15, wspace=0.28)
    out = os.path.join(DOCS_IMG, "jufo_42stufen_laufzeitprofil.png")
    fig.savefig(out, dpi=300, bbox_inches="tight", pad_inches=0.06)
    plt.close(fig)
    print(f"[OK] {out}")


def make_klinische_studie_12():
    """Fig 7: Cohort I (30.10.2026) horizontal diverging bars + file count without label collisions."""
    apply_pub_style()
    cases = [
        ("P01 (VSM-Ektasie, I83.9)", +3.8, "varikose", "32,4 vs. 28,6 °C"),
        ("P02 (Ulcus post-OP, Z48.0/L97)", +9.6, "ulcus", "36,1 vs. 26,5 °C"),
        ("P03 (Stammvarikose, I83.9)", +4.0, "varikose", "31,3 vs. 27,3 °C"),
        ("P04 (Ulcus post-OP, Z48.0/L97)", +4.6, "ulcus", "32,6 vs. 28,0 °C"),
        ("P05 (Ulcus Wade, Z48.0/L97)", +4.6, "ulcus", "32,1 vs. 27,5 °C"),
        ("P07 (Reizlos post-OP, Z09.0)", +0.4, "normal", "32,5 vs. 32,1 °C"),
        ("P08 (Parva-Varikose, I83.9)", +4.8, "varikose", "33,0 vs. 28,2 °C"),
        ("P09 (Steri-Strips, Z48.0)", -3.3, "verband", "27,9 vs. 31,2 °C"),
        ("P10 (Retikul. Varikose, I83.9)", +4.9, "varikose", "30,8 vs. 25,9 °C"),
        ("P11 (Kompression CVI, I87.2)", +0.2, "normal", "31,2 vs. 31,0 °C"),
        ("P12 (EVLT Laser Tag 1, Z48.0)", +2.4, "varikose", "34,0 vs. 31,6 °C"),
    ]
    cat_cols = {
        "ulcus": PAL["rust"],
        "varikose": PAL["ochre"],
        "verband": PAL["navy"],
        "normal": PAL["pine"],
    }
    cat_labels = {
        "ulcus": "Ulcus / Entzündung",
        "varikose": "Varikose / EVLT",
        "verband": "Verband-Abschirmung",
        "normal": "Reizlos / Kompression",
    }

    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(7.2, 3.6), dpi=300, gridspec_kw={"width_ratios": [1.75, 0.95]})

    y = np.arange(len(cases))[::-1]
    vals = [c[1] for c in cases]
    cols = [cat_cols[c[2]] for c in cases]

    ax1.axvline(0.0, color="#444444", lw=0.7)
    ax1.axvline(2.2, color=PAL["rust"], ls="--", lw=0.95)
    ax1.axvline(-2.2, color=PAL["navy"], ls="--", lw=0.95)
    bars = ax1.barh(y, vals, height=0.62, color=cols, edgecolor="#222222", lw=0.45, zorder=3)

    for yi, (_, val, _, rng) in zip(y, cases):
        sign = "+" if val > 0 else ""
        txt = f"{sign}{fmt_de(val, 1)} K ({rng})"
        if val < 0:
            ax1.text(val - 0.30, yi, txt, va="center", ha="right", fontsize=6.4, color=PAL["ink"])
        else:
            # Place label past the 2.2 K dashed line if bar itself is tiny (< 2.1) so text never crosses the line!
            xpos = max(val, 2.35) + 0.25 if val < 2.2 else val + 0.25
            ax1.text(xpos, yi, txt, va="center", ha="left", fontsize=6.4, color=PAL["ink"])

    ax1.text(2.35, len(cases) - 0.15, "+2,2 K Armstrong", fontsize=6.7, color=PAL["rust"], va="bottom", ha="left")
    ax1.text(-2.35, len(cases) - 0.15, "−2,2 K Abschirmung", fontsize=6.7, color=PAL["navy"], va="bottom", ha="right")

    style_bar_axes(ax1, "x")
    ax1.set_yticks(y)
    ax1.set_yticklabels([c[0] for c in cases], fontsize=7.0)
    ax1.set_xlim(-13.2, 15.6)
    ax1.set_ylim(-0.7, len(cases) + 0.35)
    ax1.xaxis.set_major_formatter(de_formatter(1))
    ax1.set_xlabel("Temperaturdifferenz ΔT (Zielregion − Referenz) [K]")
    panel_title(ax1, "a", "Praxiskohorte I (30.10.2026): Kontraste je Befund")

    handles = [patches.Patch(facecolor=cat_cols[k], edgecolor="#222222", lw=0.45, label=cat_labels[k]) for k in ["ulcus", "varikose", "verband", "normal"]]
    ax1.legend(handles=handles, loc="lower center", bbox_to_anchor=(0.48, -0.36), ncol=2, fontsize=6.9, frameon=False)

    # Panel (b): File count breakdown (restrained uniform steel/navy tones)
    types = ["FLIR-LWIR\nThermogramme", "Duplex-\nUltraschall", "Radiometrische\nFLIR-Videos"]
    counts = [92, 23, 3]
    bx = np.arange(3)
    b_cols = [PAL["navy"], PAL["steel"], PAL["mid_gray"]]
    bars2 = ax2.bar(bx, counts, width=0.52, color=b_cols, edgecolor="#222222", lw=0.5)
    for bar, cnt in zip(bars2, counts):
        ax2.text(bar.get_x() + bar.get_width() / 2, cnt + 2.2, str(cnt), ha="center", va="bottom", fontsize=7.6, fontweight="bold", color=PAL["ink"])

    ax2.text(
        0.96, 0.94,
        "12 Patienten + P00 (Σ = 118):\n• 5× Varikose / EVLT (I83.9)\n• 3× Ulcus cruris (L97)\n• 3× Kontrolle / Kompression\n• 1× Verband-Artefakt (−3,3 K)",
        transform=ax2.transAxes, ha="right", va="top", fontsize=6.7, color=PAL["muted"], linespacing=1.35,
    )
    style_bar_axes(ax2, "y")
    ax2.set_xticks(bx)
    ax2.set_xticklabels(types, fontsize=7.1)
    ax2.set_ylim(0, 112)
    ax2.set_ylabel("Anzahl erfasster Dateien")
    panel_title(ax2, "b", "Datensatz-Zusammensetzung")

    fig.subplots_adjust(left=0.25, right=0.99, top=0.90, bottom=0.22, wspace=0.26)
    out = os.path.join(DOCS_IMG, "jufo_klinische_studie_12patienten.png")
    fig.savefig(out, dpi=300, bbox_inches="tight", pad_inches=0.06)
    plt.close(fig)
    print(f"[OK] {out}")


def main() -> None:
    make_architektur()
    make_pipeline_8stufen()
    make_workstation_roi_calib()
    make_gt_validation_9bilder()
    make_hallux_grid()
    make_runtime_42()
    make_klinische_studie_12()
    print("[DONE] All 7 core publication figures regenerated.")


if __name__ == "__main__":
    main()
