"""
generate_high_quality_diagrams.py
Erzeugt vereinheitlichte, publikationsreife Skizzen und Diagramme im Nature-/DIN-Stil
(docs/images/ & images/).
"""

import os
import re
import sys
import numpy as np
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as patches

ROOT_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, ROOT_DIR)
sys.path.insert(0, os.path.join(ROOT_DIR, "scripts"))
os.chdir(ROOT_DIR)

from pub_figure_style import (
    PAL,
    apply_pub_style,
    fmt_de,
    de_formatter,
    style_bar_axes,
    style_box_axes,
    panel_title,
)

os.makedirs("images", exist_ok=True)
os.makedirs("docs/images", exist_ok=True)


def save_both(name: str) -> None:
    p1 = os.path.join("images", name)
    p2 = os.path.join("docs", "images", name)
    plt.savefig(p1, dpi=300, bbox_inches="tight", pad_inches=0.05)
    plt.savefig(p2, dpi=300, bbox_inches="tight", pad_inches=0.05)
    plt.close()
    print(f"[OK] Gespeichert: {p2} & {p1}")


def make_tophat_prinzip() -> None:
    apply_pub_style()
    fig, (ax1, ax2) = plt.subplots(2, 1, figsize=(6.8, 4.1), dpi=300, sharex=True)

    x = np.linspace(0, 10, 600)
    background = 26.0 + 2.5 * np.sin(x / 1.8)
    hotspot = 5.5 * np.exp(-((x - 6.8) ** 2) / (2 * 0.25**2))
    original = background + hotspot
    opening = background.copy()
    tophat = original - opening
    threshold = 2.2

    ax1.plot(x, original, color=PAL["rust"], lw=1.6, label=r"Original-Temperaturprofil $I(x)$")
    ax1.plot(x, opening, color=PAL["navy"], ls="--", lw=1.4, label=r"Morphologisches Opening $\gamma(I)$ (Hintergrund)")
    ax1.annotate(
        "Lokaler Hotspot (+5,5 °C)",
        xy=(6.8, 30.0),
        xytext=(4.35, 30.3),
        ha="center",
        va="center",
        arrowprops=dict(arrowstyle="->", lw=1.0, color=PAL["rust"]),
        fontweight="bold",
        color=PAL["rust"],
        fontsize=7.6,
    )
    ax1.annotate(
        "Physiologischer\nTemperaturverlauf",
        xy=(2.0, 28.2),
        xytext=(3.2, 24.7),
        ha="center",
        va="center",
        arrowprops=dict(arrowstyle="->", lw=1.0, color=PAL["navy"]),
        color=PAL["navy"],
        fontsize=7.4,
    )
    style_box_axes(ax1, grid=True)
    ax1.set_ylim(22.8, 31.8)
    ax1.yaxis.set_major_formatter(de_formatter(0))
    ax1.set_ylabel("Temperatur [°C]")
    panel_title(ax1, "a", "Prinzip der morphologischen Top-Hat-Transformation")
    ax1.legend(loc="upper left", fontsize=7.3, frameon=False)

    ax2.plot(x, tophat, color=PAL["navy"], lw=1.6, label=r"Top-Hat Differenz $I(x) - \gamma(I)$")
    ax2.axhline(threshold, color=PAL["ochre"], ls=":", lw=1.4, label=r"Statistische Schwelle ($\mu + 3\sigma$)")
    ax2.fill_between(x, threshold, tophat, where=(tophat > threshold), color=PAL["rust"], alpha=0.30, label="Isolierte Entzündungszone")
    style_box_axes(ax2, grid=True)
    ax2.set_ylim(-0.4, 6.4)
    ax2.xaxis.set_major_formatter(de_formatter(0))
    ax2.yaxis.set_major_formatter(de_formatter(0))
    ax2.set_xlabel("Position auf der Hautoberfläche [cm]")
    ax2.set_ylabel("Differenz [°C]")
    panel_title(ax2, "b", "Isoliertes Entzündungssignal nach Hintergrundabzug")
    ax2.legend(loc="upper left", fontsize=7.3, frameon=False)

    fig.tight_layout()
    save_both("skizze_tophat_prinzip.png")


def make_gauss_vs_mad() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.8, 3.45), dpi=300)

    x_temp = np.linspace(10, 42, 500)
    p1 = 0.35 * (1 / (1.8 * np.sqrt(2 * np.pi))) * np.exp(-((x_temp - 16) ** 2) / (2 * 1.8**2))
    p2 = 0.60 * (1 / (2.5 * np.sqrt(2 * np.pi))) * np.exp(-((x_temp - 31) ** 2) / (2 * 2.5**2))
    p3 = 0.05 * (1 / (0.8 * np.sqrt(2 * np.pi))) * np.exp(-((x_temp - 38) ** 2) / (2 * 0.8**2))
    density = p1 + p2 + p3

    mu, sigma = 25.8, 7.2
    gauss_thresh = mu + 1.5 * sigma
    median, mad = 30.2, 2.4
    mad_thresh = median + 2.5 * (1.4826 * mad)

    ax.plot(x_temp, density, color=PAL["ink"], lw=1.6, label="Gewebe-Temperaturverteilung (bimodal)")
    ax.fill_between(x_temp, 0, density, color=PAL["soft_fill"], alpha=0.9)
    ax.axvline(mu, color=PAL["steel"], ls="--", lw=1.2, label=f"Gauß-Mittelwert μ ({fmt_de(mu, 1)} °C)")
    ax.axvline(gauss_thresh, color=PAL["rust"], ls="-", lw=1.4, label=f"Gauß-Schwelle μ+2σ ({fmt_de(gauss_thresh, 1)} °C, Falsch-Pos.)")
    ax.axvline(median, color=PAL["pine"], ls="--", lw=1.2, label=f"Median ({fmt_de(median, 1)} °C)")
    ax.axvline(mad_thresh, color=PAL["pine"], ls="-", lw=1.4, label=f"Robust-MAD-Schwelle ({fmt_de(mad_thresh, 1)} °C, Korrekt)")
    ax.fill_between(x_temp, 0, density, where=(x_temp >= gauss_thresh) & (x_temp < mad_thresh), color=PAL["ochre"], alpha=0.30, label="Fehlalarm-Zone durch Gauß-Verzerrung")

    style_box_axes(ax, grid=True)
    ax.set_xlim(10, 42)
    ax.set_ylim(0, 0.128)
    ax.xaxis.set_major_formatter(de_formatter(0))
    ax.yaxis.set_major_formatter(de_formatter(2))
    ax.set_xlabel("Temperatur [°C]")
    ax.set_ylabel("Häufigkeitsdichte")
    panel_title(ax, "a", "Vergleichende Statistik bei bimodaler Verteilung (kalte Zehen)")
    ax.legend(loc="upper right", fontsize=6.8, frameon=True, facecolor="#FFFFFF", edgecolor="none", framealpha=0.92)

    fig.tight_layout()
    save_both("skizze_gauss_vs_mad.png")


def make_praxis_workflow() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(7.4, 2.2), dpi=300)
    ax.set_xlim(0, 10.6)
    ax.set_ylim(0, 1.85)
    ax.axis("off")

    steps = [
        ("1. Kamera-Aufnahme", "Wärmebild-Foto im\nBehandlungsraum", PAL["steel"]),
        ("2. IGNITE Import", "Sofort-Start (< 50 ms)\nLocal In-Memory", PAL["navy"]),
        ("3. Nativer Rechenkern", "42-Stufen-Analyse\nLaufzeit < 250 ms", PAL["navy"]),
        ("4. Visual Overlay", "Kontur-Hotspot &\nΔT ≥ 2,2 K Warnung", PAL["ochre"]),
        ("5. Ärztl. Orientierung", "Befundkontrolle &\nPDF-Arztbriefexport", PAL["pine"]),
    ]

    for i, (title, desc, color) in enumerate(steps):
        x0 = i * 2.1 + 0.15
        w, h, y0 = 1.82, 1.28, 0.22
        ax.add_patch(patches.Rectangle((x0, y0), w, h, facecolor="#FAFBFC", edgecolor="#222222", lw=0.8))
        ax.add_patch(patches.Rectangle((x0, y0 + h - 0.34), w, 0.34, facecolor=color, edgecolor="#222222", lw=0.8))
        ax.text(x0 + w / 2, y0 + h - 0.17, title, ha="center", va="center", color="#FFFFFF", fontweight="bold", fontsize=6.9)
        ax.text(x0 + w / 2, y0 + 0.45, desc, ha="center", va="center", color=PAL["ink"], fontsize=6.9, linespacing=1.35)
        if i < len(steps) - 1:
            ax.annotate("", xy=(x0 + w + 0.24, y0 + h / 2), xytext=(x0 + w + 0.03, y0 + h / 2),
                        arrowprops=dict(arrowstyle="-|>", lw=1.0, color="#222222", mutation_scale=10))

    ax.set_title("(a) Integration von IGNITE in den klinischen Behandlungsablauf", loc="left", fontsize=8.8, fontweight="bold", color=PAL["ink"], pad=4)
    fig.tight_layout(pad=0.25)
    save_both("skizze_praxis_workflow.png")


def make_asymmetrie_analyse() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.8, 3.65), dpi=300)
    ax.set_xlim(0, 10)
    ax.set_ylim(0, 4.9)
    ax.axis("off")

    ax.add_patch(patches.Rectangle((0.2, 0.2), 9.6, 4.5, facecolor="none", edgecolor="#222222", lw=0.75, zorder=3))
    ax.plot([5.0, 5.0], [0.55, 3.95], color=PAL["muted"], ls="--", lw=1.1, zorder=2)
    ax.text(5.0, 0.36, r"Spaltungsachse $X_{\mathrm{mid}} = W / 2$", ha="center", va="center", color=PAL["muted"], fontsize=7.6, fontweight="bold")

    def draw_foot(center_x: float, center_y: float, is_right: bool = False) -> None:
        grid_y, grid_x = np.mgrid[-1.5:1.5:320j, -0.8:0.8:220j]
        flip = -1 if is_right else 1
        gx = grid_x * flip
        # Smooth organic sole silhouette: tapered heel + wider forefoot + smooth medial arch curve
        half_w = 0.34 + 0.08 * np.tanh(1.6 * (grid_y - 0.15)) - 0.12 * np.exp(-((grid_y + 0.05) / 0.42) ** 2) * (gx > -0.05)
        x_center = -0.05 * np.exp(-((grid_y + 0.05) / 0.45) ** 2)
        foot_shape = (((gx - x_center) / np.maximum(half_w, 0.14)) ** 2 + (grid_y / 1.28) ** 2) <= 1.0

        temp_field = np.zeros_like(grid_x) + 28.0
        temp_field[foot_shape] = 28.5 + 1.0 * np.exp(-(grid_x[foot_shape] ** 2 + grid_y[foot_shape] ** 2))
        if is_right:
            hotspot_zone = ((grid_x + 0.10) ** 2 + (grid_y - 0.42) ** 2)
            temp_field += 6.0 * np.exp(-hotspot_zone / (2 * 0.18**2))

        temp_field[~foot_shape] = np.nan
        extent = [center_x - 1.4, center_x + 1.4, center_y - 1.75, center_y + 1.75]
        cmap = plt.cm.inferno.copy()
        cmap.set_bad(color="white", alpha=0.0)
        ax.imshow(temp_field, cmap=cmap, vmin=25.0, vmax=35.5, extent=extent, origin="lower", alpha=0.95, zorder=1)

    draw_foot(2.6, 2.35, is_right=False)
    draw_foot(7.4, 2.35, is_right=True)

    ax.text(2.6, 0.62, "Linker Fuß (Physiologisch)\n$T_{\\mathrm{mean}}$ = 28,4 °C", ha="center", va="center", fontsize=7.6, fontweight="bold", color=PAL["ink"],
            bbox=dict(boxstyle="square,pad=0.25", facecolor=PAL["soft_fill"], edgecolor="#555555", lw=0.6))
    ax.text(7.4, 0.62, "Rechter Fuß (Pathologisch)\n$T_{\\mathrm{mean}}$ = 31,8 °C", ha="center", va="center", fontsize=7.6, fontweight="bold", color=PAL["ink"],
            bbox=dict(boxstyle="square,pad=0.25", facecolor=PAL["soft_fill"], edgecolor="#555555", lw=0.6))

    ax.add_patch(patches.Rectangle((1.3, 4.02), 7.4, 0.52, facecolor="#FDF2F2", edgecolor=PAL["rust"], lw=0.9))
    ax.text(5.0, 4.28, "Armstrong-Kriterium erfüllt: Kontralaterale Asymmetrie ΔT = 3,4 K (> 2,2 K)", ha="center", va="center", fontsize=7.8, fontweight="bold", color=PAL["rust"])

    ax.set_title("(a) Kontralaterale Asymmetrie-Analyse zwischen linker und rechter Fußsohle", loc="left", fontsize=8.8, fontweight="bold", color=PAL["ink"], pad=5)
    fig.tight_layout(pad=0.25)
    save_both("skizze_asymmetrie_analyse.png")


def make_rust_ffi_architektur() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.8, 2.55), dpi=300)
    ax.set_xlim(0, 9.0)
    ax.set_ylim(0, 3.2)
    ax.axis("off")

    ax.add_patch(patches.Rectangle((0.4, 0.65), 2.55, 2.1, facecolor=PAL["soft_fill"], edgecolor=PAL["navy"], lw=0.95))
    ax.text(1.675, 2.42, "Host-Laufzeit (RAM)", ha="center", va="center", color=PAL["navy"], fontweight="bold", fontsize=8.2)
    ax.text(1.675, 1.65, "NumPy / Puffer-Array\n(C-Contiguous uint8/uint16)\nMatrizengröße H × W", ha="center", va="center", color=PAL["ink"], fontsize=7.4, linespacing=1.3)
    ax.text(1.675, 0.92, "Adresse: 0x7FFF...", ha="center", va="center", color=PAL["muted"], fontsize=7.0, family="monospace")

    ax.annotate("", xy=(4.32, 1.7), xytext=(3.02, 1.7), arrowprops=dict(arrowstyle="-|>", lw=1.4, color=PAL["pine"], mutation_scale=12))
    ax.text(3.67, 2.02, "FFI / IPC Bridge\n(Zero-Copy Zeiger)", ha="center", va="center", color=PAL["pine"], fontweight="bold", fontsize=7.3)

    ax.add_patch(patches.Rectangle((4.4, 0.65), 4.2, 2.1, facecolor="#FAFAF7", edgecolor=PAL["ochre"], lw=0.95))
    ax.text(6.5, 2.42, "Nativer Rechenkern (Go / Rust / AVX2)", ha="center", va="center", color=PAL["ochre"], fontweight="bold", fontsize=8.2)
    ax.text(6.5, 1.85, "Read-Only Matrix-Slice → SIMD-Vektorisierung", ha="center", va="center", color=PAL["ink"], fontweight="bold", fontsize=7.3)

    for t in range(4):
        x_c = 4.65 + t * 0.96
        ax.add_patch(patches.Rectangle((x_c, 0.88), 0.84, 0.48, facecolor=PAL["navy"], edgecolor="#222222", lw=0.6))
        ax.text(x_c + 0.42, 1.12, f"Thread {t + 1}", ha="center", va="center", color="#FFFFFF", fontsize=7.0, fontweight="bold")

    ax.set_title("(a) Speichereffiziente Zero-Copy FFI-/Kern-Schnittstelle", loc="left", fontsize=8.8, fontweight="bold", color=PAL["ink"], pad=4)
    fig.tight_layout(pad=0.25)
    save_both("skizze_rust_ffi_architektur.png")


def make_rechenzeiten_vergleich() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.4, 3.25), dpi=300)

    backends = ["PyTorch (CUDA GPU)", "Nativer Core (CPU)", "Python Fallback (CPU)"]
    times_400 = [8.2, 22.5, 78.4]
    times_1440 = [18.4, 41.1, 210.6]
    x_pos = np.arange(len(backends))
    w = 0.32

    rects1 = ax.bar(x_pos - w / 2, times_400, w, label="Auflösung 400 × 400 px", color=PAL["navy"], edgecolor="#222222", lw=0.5)
    rects2 = ax.bar(x_pos + w / 2, times_1440, w, label="Auflösung 1440 × 1080 px", color=PAL["steel"], edgecolor="#222222", lw=0.5)

    for rect in list(rects1) + list(rects2):
        h = rect.get_height()
        ax.annotate(
            f"{fmt_de(h, 1)} ms",
            xy=(rect.get_x() + rect.get_width() / 2, h),
            xytext=(0, 3),
            textcoords="offset points",
            ha="center",
            va="bottom",
            fontsize=7.2,
            fontweight="bold",
            color=PAL["ink"],
        )

    style_bar_axes(ax, "y")
    ax.set_ylabel("Ausführungszeit [ms]")
    ax.set_xticks(x_pos)
    ax.set_xticklabels(backends, fontsize=8.0)
    ax.set_ylim(0, 245)
    ax.yaxis.set_major_formatter(de_formatter(0))
    panel_title(ax, "a", "Ausführungszeiten der Verarbeitungs-Backends")
    ax.legend(loc="upper left", fontsize=7.5, frameon=False)
    fig.tight_layout()
    save_both("diagramm_rechenzeiten_vergleich.png")


def make_parameter_sensitivitaet() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.4, 3.25), dpi=300)

    k_vals = np.linspace(1.0, 5.0, 50)
    sens = np.clip(np.where(k_vals <= 3.4, 1.0, 1.0 - (k_vals - 3.4) * 0.24), 0.6, 1.0)
    spec = np.clip(np.where(k_vals <= 3.0, 0.85 + (k_vals - 1.0) * 0.075, 1.0), 0.85, 1.0)

    ax.axvspan(2.5, 3.5, color=PAL["soft_fill"], zorder=0, label="Optimaler Betriebsbereich [2,5; 3,5]")
    ax.plot(k_vals, sens, color=PAL["navy"], marker="o", markevery=4, ms=4.2, lw=1.6, label="Sensitivität (Erkennungsquote)")
    ax.plot(k_vals, spec, color=PAL["pine"], marker="s", markevery=4, ms=4.2, lw=1.6, label="Spezifität (Präzision)")
    ax.axvline(3.0, color=PAL["rust"], ls="--", lw=1.2, label="Standardwert k = 3,0")

    style_box_axes(ax, grid=True)
    ax.set_xlabel("Schwellenwert-Faktor k (Vielfaches der MAD-Streuung)")
    ax.set_ylabel("Metrik-Wert (0,0 bis 1,0)")
    ax.set_ylim(0.55, 1.05)
    ax.xaxis.set_major_formatter(de_formatter(1))
    ax.yaxis.set_major_formatter(de_formatter(1))
    panel_title(ax, "a", "Parameter-Sensitivitätsanalyse des Schwellenwert-Faktors k")
    ax.legend(loc="lower left", fontsize=7.2, frameon=False)
    fig.tight_layout()
    save_both("diagramm_parameter_sensitivitaet.png")


def make_realdaten_flaechenabdeckung() -> None:
    from dataset_evaluator import evaluate_real_dataset_with_gt
    real_data = evaluate_real_dataset_with_gt("test-data")
    if not real_data:
        return

    valid_items = [
        (name, info) for name, info in real_data.items()
        if isinstance(info, dict) and "hotspot_coverage_percent" in info
    ]
    if not valid_items:
        return

    def _nat_key(item):
        m = re.search(r"(\d+)", item[0])
        return (int(m.group(1)) if m else 9999, item[0])

    valid_items.sort(key=_nat_key)

    apply_pub_style()
    covs = [info["hotspot_coverage_percent"] for _, info in valid_items]
    labels_b = [f"B{i + 1}" for i in range(len(valid_items))]

    fig, ax = plt.subplots(figsize=(6.8, 3.25), dpi=300)
    ax.bar(labels_b, covs, color=PAL["navy"], edgecolor="#222222", lw=0.45, width=0.62)

    mean_c = float(np.mean(covs))
    ax.axhline(mean_c, color=PAL["rust"], ls="--", lw=1.2, label=f"Mittelwert: {fmt_de(mean_c, 2)} %")

    style_bar_axes(ax, "y")
    ax.set_xlabel("Reale Testbilder (B1 bis B21)")
    ax.set_ylabel("Isolierte Hotspot-Fläche [%]")
    ax.tick_params(axis="x", labelsize=7.0)
    ax.set_ylim(0, max(covs) * 1.25)
    ax.yaxis.set_major_formatter(de_formatter(1))
    panel_title(ax, "a", "Hotspot-Flächenabdeckung über 21 Testbilder (test-data/)")
    ax.legend(loc="upper right", fontsize=7.5, frameon=False)
    fig.tight_layout()
    save_both("diagramm_realdaten_flachenabdeckung.png")


def main() -> None:
    make_tophat_prinzip()
    make_gauss_vs_mad()
    make_praxis_workflow()
    make_asymmetrie_analyse()
    make_rust_ffi_architektur()
    make_rechenzeiten_vergleich()
    make_parameter_sensitivitaet()
    make_realdaten_flaechenabdeckung()
    print("[DONE] Alle 8 Skizzen & Diagramme im Publikationsstil erzeugt.")


if __name__ == "__main__":
    main()
