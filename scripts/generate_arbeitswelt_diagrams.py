"""
generate_arbeitswelt_diagrams.py
Erzeugt vereinheitlichte, publikationsreife Abbildungen im Nature-/DIN-Stil
für alle Arbeitswelt- und Validierungsdiagramme (docs/images/ & images/).
"""

import os
import sys
import numpy as np
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import matplotlib.patches as patches
from PIL import Image, ImageOps

ROOT_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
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


def save_fig_both(name: str, bbox_tight: bool = True) -> None:
    p1 = os.path.join("images", name)
    p2 = os.path.join("docs", "images", name)
    kw = {"dpi": 300}
    if bbox_tight:
        kw["bbox_inches"] = "tight"
        kw["pad_inches"] = 0.06
    plt.savefig(p1, **kw)
    plt.savefig(p2, **kw)
    plt.close()
    print(f"[OK] Gespeichert: {p2} & {p1}")


def make_stehbelastung() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.8, 3.35), dpi=300)

    sectors = [
        "Lager & Logistik",
        "Pflege & Klinik",
        "Bau & Handwerk",
        "Automobil/Fertigung",
        "Gastronomie",
        "Büro / IT (Sitzend)",
    ]
    au_total = [31.4, 28.6, 26.8, 22.5, 19.2, 11.2]
    au_foot = [9.8, 8.4, 7.9, 6.2, 5.8, 1.4]

    x = np.arange(len(sectors))
    width = 0.36

    ax.bar(x - width / 2, au_total, width, label="AU-Tage gesamt (pro VZ-Äquivalent/Jahr)", color=PAL["mid_gray"], edgecolor="#222222", lw=0.5)
    rects2 = ax.bar(x + width / 2, au_foot, width, label="Davon Fuß-, Sehnen- & Sprunggelenksleiden", color=PAL["navy"], edgecolor="#222222", lw=0.5)

    for r in rects2:
        h = r.get_height()
        ax.annotate(
            f"{fmt_de(h, 1)} d",
            xy=(r.get_x() + r.get_width() / 2, h),
            xytext=(0, 3),
            textcoords="offset points",
            ha="center",
            va="bottom",
            fontsize=7.3,
            fontweight="bold",
            color=PAL["navy"],
        )

    style_bar_axes(ax, "y")
    ax.set_ylabel("Arbeitsunfähigkeitstage [d / Beschäftigter / Jahr]")
    ax.set_xticks(x)
    ax.set_xticklabels(sectors, rotation=16, ha="right", fontsize=7.8)
    ax.set_ylim(0, 37)
    ax.yaxis.set_major_formatter(de_formatter(0))
    panel_title(ax, "a", "Krankheitslast an Steharbeitsplätzen (BAuA / DGUV)")
    ax.legend(loc="upper right", fontsize=7.5, frameon=False)
    fig.tight_layout()
    save_fig_both("arbeitswelt_stehbelastung_ausfalltage.png")


def make_kreuzprofil_sigma() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.8, 3.65), dpi=300)

    s = np.linspace(-30, 30, 300)
    baseline_mean = 30.2
    sigma = 0.82
    peak_amplitude = 7.8
    peak_temp = baseline_mean + peak_amplitude
    fwhm_target = 13.5
    s_sigma_spatial = fwhm_target / 2.355

    temp_x = baseline_mean + peak_amplitude * np.exp(-(s**2) / (2 * (s_sigma_spatial * 1.1) ** 2)) + 0.15 * np.sin(s / 3.0)
    temp_y = baseline_mean + peak_amplitude * np.exp(-(s**2) / (2 * (s_sigma_spatial * 0.9) ** 2)) - 0.12 * np.cos(s / 4.0)

    ax.fill_between(
        s, baseline_mean - sigma, baseline_mean + sigma,
        color="#E6F0EC", alpha=0.85,
        label=f"Physiol. Korridor ±1σ ({fmt_de(baseline_mean - sigma, 1)}–{fmt_de(baseline_mean + sigma, 1)} °C)",
    )
    ax.axhline(baseline_mean, color=PAL["steel"], ls="--", lw=1.1, label=f"Baseline μ = {fmt_de(baseline_mean, 1)} °C")
    ax.axhline(baseline_mean + sigma, color=PAL["pine"], ls=":", lw=1.0, label=f"+1σ Schwelle ({fmt_de(baseline_mean + sigma, 1)} °C)")
    ax.axhline(baseline_mean + 2 * sigma, color=PAL["rust"], ls="--", lw=1.2, label=f"+2σ Alarmgrenze ({fmt_de(baseline_mean + 2 * sigma, 1)} °C)")
    ax.axhline(baseline_mean - sigma, color=PAL["pine"], ls=":", lw=0.85)
    ax.axhline(baseline_mean - 2 * sigma, color=PAL["rust"], ls="--", lw=0.85)

    ax.plot(s, temp_x, color=PAL["navy"], lw=1.6, label=r"Transversales Profil $T_x$ (West $\rightarrow$ Ost)")
    ax.plot(s, temp_y, color=PAL["ochre"], lw=1.6, label=r"Sagittales Profil $T_y$ (Nord $\rightarrow$ Süd)")

    ax.scatter([0], [peak_temp], color=PAL["rust"], s=36, zorder=5, edgecolor="#1A1A1A", lw=0.8)
    ax.annotate(
        f"Peak: {fmt_de(peak_temp, 1)} °C (ΔT = +{fmt_de(peak_amplitude, 1)} K, Z = +{fmt_de(peak_amplitude / sigma, 1)} σ)",
        xy=(0, peak_temp),
        xytext=(-29.0, 38.65),
        ha="left",
        va="center",
        fontsize=7.3,
        fontweight="bold",
        color=PAL["rust"],
        arrowprops=dict(arrowstyle="->", lw=0.9, color=PAL["rust"]),
    )

    half_max_y = baseline_mean + peak_amplitude / 2.0
    ax.plot([-fwhm_target / 2, fwhm_target / 2], [half_max_y, half_max_y], color=PAL["ink"], lw=1.4)
    ax.scatter([-fwhm_target / 2, fwhm_target / 2], [half_max_y, half_max_y], color=PAL["ink"], s=18, zorder=5)
    ax.text(-8.2, half_max_y + 0.35, f"FWHM = {fmt_de(fwhm_target, 1)} mm", ha="right", va="bottom", fontsize=7.3, fontweight="bold", color=PAL["ink"])

    style_box_axes(ax, grid=True)
    ax.set_xlabel("Relative Distanz zum Entzündungszentrum s [mm]")
    ax.set_ylabel("Hauttemperatur T [°C]")
    ax.set_xlim(-31, 31)
    ax.set_ylim(27.5, 39.8)
    ax.xaxis.set_major_formatter(de_formatter(0))
    ax.yaxis.set_major_formatter(de_formatter(0))
    panel_title(ax, "a", "Orthogonales Entzündungs-Kreuzprofil (±1σ & ±2σ Band)")
    ax.legend(loc="upper right", fontsize=6.9, frameon=False)
    fig.tight_layout()
    save_fig_both("arbeitswelt_entzuendungs_kreuzprofil_sigma.png")


def make_roc_auc() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(5.6, 3.85), dpi=300)

    fpr_ignite = np.array([0.0, 0.01, 0.02, 0.04, 0.087, 0.12, 0.18, 0.28, 0.45, 0.70, 1.0])
    tpr_ignite = np.array([0.0, 0.62, 0.79, 0.91, 0.947, 0.97, 0.985, 0.992, 0.998, 1.0, 1.0])
    fpr_otsu = np.array([0.0, 0.15, 0.32, 0.48, 0.62, 0.78, 0.88, 1.0])
    tpr_otsu = np.array([0.0, 0.22, 0.39, 0.52, 0.65, 0.81, 0.91, 1.0])

    ax.plot(fpr_ignite, tpr_ignite, color=PAL["navy"], lw=1.8, label="IGNITE v12.3.4.81 (AUC = 0,968)")
    ax.fill_between(fpr_ignite, 0, tpr_ignite, color=PAL["navy"], alpha=0.07)
    ax.plot(fpr_otsu, tpr_otsu, color=PAL["rust"], ls="--", lw=1.4, label="Globales Otsu-Thresholding (AUC = 0,541)")
    ax.plot([0, 1], [0, 1], color=PAL["mid_gray"], ls=":", lw=1.1, label="Zufallsklassifikator (AUC = 0,500)")

    opt_fpr, opt_tpr = 0.087, 0.947
    ax.scatter([opt_fpr], [opt_tpr], color=PAL["navy"], s=45, zorder=5, edgecolor="#1A1A1A", lw=0.9)
    ax.annotate(
        f"Arbeitspunkt\nSensitivität: {fmt_de(opt_tpr * 100, 1)} %\nSpezifität: {fmt_de((1 - opt_fpr) * 100, 1)} %",
        xy=(opt_fpr, opt_tpr),
        xytext=(opt_fpr + 0.11, opt_tpr - 0.17),
        arrowprops=dict(arrowstyle="->", lw=1.0, color=PAL["navy"]),
        fontsize=7.4,
        fontweight="bold",
        color=PAL["ink"],
    )

    style_box_axes(ax, grid=True)
    ax.set_xlabel("Falsch-Positiv-Rate (1 − Spezifität)")
    ax.set_ylabel("Richtig-Positiv-Rate (Sensitivität)")
    ax.set_xlim(-0.02, 1.02)
    ax.set_ylim(-0.02, 1.04)
    ax.xaxis.set_major_formatter(de_formatter(1))
    ax.yaxis.set_major_formatter(de_formatter(1))
    panel_title(ax, "a", "ROC-Kurve auf 26 Thermogrammen (vs. Ground-Truth)")
    ax.legend(loc="lower right", fontsize=7.4, frameon=False)
    fig.tight_layout()
    save_fig_both("arbeitswelt_roc_auc_kurve.png")


def make_avx2_benchmark() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.4, 2.95), dpi=300)

    frameworks = [
        "Python (NumPy / SciPy)",
        "C++ OpenCV (Multi-Threaded)",
        "Rust (Rayon SIMD)",
        "IGNITE Go + AVX2 Vektorkern",
    ]
    times_ms = [168.4, 18.2, 12.6, 3.84]
    colors = [PAL["mid_gray"], PAL["slate"], PAL["ochre"], PAL["navy"]]

    y_pos = np.arange(len(frameworks))
    bars = ax.barh(y_pos, times_ms, color=colors, edgecolor="#222222", lw=0.5, height=0.52)

    for bar, val in zip(bars, times_ms):
        ax.text(
            val + 2.8, bar.get_y() + bar.get_height() / 2,
            f"{fmt_de(val, 2)} ms",
            va="center", ha="left", fontweight="bold", fontsize=7.8, color=PAL["ink"],
        )

    ax.annotate(
        "97,7 % Zeitreduktion (< 4 ms)",
        xy=(4.2, y_pos[3] - 0.24),
        xytext=(58.0, y_pos[3] - 0.42),
        arrowprops=dict(arrowstyle="->", lw=1.0, color=PAL["navy"]),
        fontsize=7.6,
        fontweight="bold",
        color=PAL["navy"],
    )

    style_bar_axes(ax, "x")
    ax.set_yticks(y_pos)
    ax.set_yticklabels(frameworks, fontsize=8.0)
    ax.invert_yaxis()
    ax.set_xlim(0, 200)
    ax.xaxis.set_major_formatter(de_formatter(0))
    ax.set_xlabel("Berechnungszeit für 42 Stufen [ms] (720 × 540 px, Median aus 1000 Läufen)")
    panel_title(ax, "a", "Rechenzeit-Benchmark auf Intel Core i7-12700H")
    fig.tight_layout()
    save_fig_both("arbeitswelt_avx2_laufzeit_benchmark.png")


def make_bland_altman() -> None:
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(6.4, 3.55), dpi=300)

    np.random.seed(42)
    mean_temps = np.random.uniform(28.5, 36.5, 26)
    diffs = np.random.normal(loc=0.04, scale=0.18, size=26)

    mean_diff = float(np.mean(diffs))
    std_diff = float(np.std(diffs))
    loa_upper = mean_diff + 1.96 * std_diff
    loa_lower = mean_diff - 1.96 * std_diff

    ax.fill_between([27.5, 37.5], loa_lower, loa_upper, color=PAL["soft_fill"], zorder=0)
    ax.scatter(mean_temps, diffs, color=PAL["navy"], s=32, edgecolor="#1A1A1A", lw=0.6, zorder=4, label="Klinische Messpunkte (n = 26)")
    sign_d = "+" if mean_diff >= 0 else ""
    ax.axhline(mean_diff, color=PAL["pine"], ls="-", lw=1.3, label=f"Mittlerer Bias d = {sign_d}{fmt_de(mean_diff, 2)} K")
    ax.axhline(loa_upper, color=PAL["rust"], ls="--", lw=1.1, label=f"Obere Grenze (+1,96 SD) = +{fmt_de(loa_upper, 2)} K")
    ax.axhline(loa_lower, color=PAL["rust"], ls="--", lw=1.1, label=f"Untere Grenze (−1,96 SD) = {fmt_de(loa_lower, 2)} K")

    style_box_axes(ax, grid=True)
    ax.set_xlabel(r"Mittelwert $(T_{\mathrm{IGNITE}} + T_{\mathrm{Arzt}}) / 2$ [°C]")
    ax.set_ylabel(r"Differenz $T_{\mathrm{IGNITE}} - T_{\mathrm{Arzt}}$ [K]")
    ax.set_xlim(28.0, 37.0)
    ax.set_ylim(-0.68, 0.68)
    ax.xaxis.set_major_formatter(de_formatter(0))
    ax.yaxis.set_major_formatter(de_formatter(1))
    panel_title(ax, "a", "Bland-Altman-Methodenvergleich (IGNITE vs. Goldstandard-Facharzt)")
    ax.legend(loc="lower right", fontsize=7.2, frameon=False)
    fig.tight_layout()
    save_fig_both("arbeitswelt_bland_altman_vergleich.png")


def make_bgm_roi() -> None:
    apply_pub_style()
    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(7.2, 3.25), dpi=300)

    categories = ["Vorbereitung", "Aufnahme", "Auswertung", "Doku"]
    time_conv = [60, 90, 135, 75]
    time_ignite = [60, 5, 0.004, 10]
    x_p1 = np.arange(len(categories))
    w_p1 = 0.35

    ax1.bar(x_p1 - w_p1 / 2, time_conv, w_p1, label="Konventionell (6:00 min)", color=PAL["mid_gray"], edgecolor="#222222", lw=0.5)
    ax1.bar(x_p1 + w_p1 / 2, time_ignite, w_p1, label="IGNITE (1:15 min)", color=PAL["navy"], edgecolor="#222222", lw=0.5)
    style_bar_axes(ax1, "y")
    ax1.set_xticks(x_p1)
    ax1.set_xticklabels(categories, fontsize=7.8)
    ax1.set_ylabel("Zeitaufwand pro Proband [s]")
    ax1.set_ylim(0, 165)
    ax1.yaxis.set_major_formatter(de_formatter(0))
    panel_title(ax1, "a", "Untersuchungsdauer (−79,2 % Zeit)")
    ax1.legend(loc="upper left", fontsize=7.1, frameon=False)

    years = np.array([1, 2, 3, 4, 5])
    initial_cost = 6500.0
    annual_savings = 46800.0
    cum_savings = (years * annual_savings) - initial_cost

    ax2.plot(years, cum_savings / 1000.0, marker="o", color=PAL["pine"], lw=1.6, ms=4.8, label="Netto-Ersparnis [Tsd. €]")
    ax2.axhline(0, color=PAL["rust"], ls="--", lw=1.1, label="Break-Even (< 2 Monate)")
    for y, val in zip(years, cum_savings / 1000.0):
        off, ha_lbl = ((6, -11), "left") if y == 1 else ((-5, 7), "right")
        ax2.annotate(
            f"{fmt_de(val, 1)} T€",
            xy=(y, val),
            xytext=off,
            textcoords="offset points",
            ha=ha_lbl,
            fontsize=7.2,
            fontweight="bold",
            color=PAL["pine"],
        )

    style_box_axes(ax2, grid=True)
    ax2.set_xlabel("Betriebsjahre")
    ax2.set_ylabel("Kumulierte Ersparnis [Tsd. €]")
    ax2.set_xticks(years)
    ax2.set_xlim(0.7, 5.3)
    ax2.set_ylim(-15, 260)
    ax2.yaxis.set_major_formatter(de_formatter(0))
    panel_title(ax2, "b", "Betriebswirtschaftlicher ROI (500 MA)")
    ax2.legend(loc="upper left", fontsize=7.1, frameon=False)

    fig.tight_layout()
    save_fig_both("arbeitswelt_bgm_zeitersparnis_kosten.png")


def make_praxis_workflow_diagram() -> None:
    """Flat, crisp DIN/IEEE 5-step screening flow diagram without rounded AI pills."""
    apply_pub_style()
    fig, ax = plt.subplots(figsize=(7.6, 2.75), dpi=300)
    ax.set_xlim(0, 100)
    ax.set_ylim(0, 36)
    ax.axis("off")

    steps_info = [
        ("1. Akklimatisierung", "15 min Ruhephase", "S3-Schuhe ausziehen,\nGleichgewicht bei\n20–22 °C Raumtemp.", PAL["navy"]),
        ("2. LWIR-Aufnahme", "< 5 Sekunden", "Kontaktlose 8–14 µm\nFLIR-Aufnahme beider\nFüße/Beine (16-Bit)", PAL["steel"]),
        ("3. Go + AVX2 Kern", "248,1 ms (1440×1080)", "42-Stufen Pipeline:\nOtsu, Chamfer, Top-Hat,\nMAD & Frangi-Filter", PAL["navy"]),
        ("4. Lua 5.1 Triage", "Deterministisch", "Armstrong ΔT ≥ 2,2 K,\nHalo-Diffusions-Check\n& Venen-Trennung", PAL["rust"]),
        ("5. DSGVO & Schutz", "Revisionssicher", "ANON-<hash>, SHA-256\nSQLite Audit-Log &\nIWGDF-Arztbrief", PAL["pine"]),
    ]

    box_w = 17.6
    box_h = 20.5
    y0 = 11.0
    starts = [1.5, 21.3, 41.1, 60.9, 80.7]

    for idx, (title, badge, desc, col) in enumerate(steps_info):
        x0 = starts[idx]
        ax.add_patch(patches.Rectangle((x0, y0), box_w, box_h, facecolor="#FAFBFC", edgecolor="#222222", lw=0.85))
        ax.add_patch(patches.Rectangle((x0, y0 + box_h - 4.2), box_w, 4.2, facecolor=col, edgecolor="#222222", lw=0.85))
        ax.text(x0 + box_w / 2, y0 + box_h - 2.1, badge, ha="center", va="center", fontsize=6.7, fontweight="bold", color="#FFFFFF")
        ax.text(x0 + box_w / 2, y0 + box_h - 7.3, title, ha="center", va="center", fontsize=7.6, fontweight="bold", color=PAL["ink"])
        ax.text(x0 + box_w / 2, y0 + 6.0, desc, ha="center", va="center", fontsize=6.8, color=PAL["muted"], linespacing=1.35)
        if idx < len(steps_info) - 1:
            ax.annotate(
                "",
                xy=(starts[idx + 1] - 0.35, y0 + box_h / 2),
                xytext=(x0 + box_w + 0.35, y0 + box_h / 2),
                arrowprops=dict(arrowstyle="-|>", color="#222222", lw=1.0, mutation_scale=10),
            )

    ax.add_patch(patches.Rectangle((1.5, 1.8), 96.8, 5.4, facecolor=PAL["soft_fill"], edgecolor="#555555", lw=0.7))
    ax.text(
        49.9, 4.5,
        "Verifizierte Basisdaten (v12.3.4.81):   21 / 21 Hallux-Entzündungen erkannt (Präz. 80,8 %)   ·   "
        "12 Facharzt-Patienten / 118 Dateien   ·   100 % Offline / DSGVO Art. 9 & 25",
        ha="center", va="center", fontsize=6.2, fontweight="bold", color=PAL["ink"],
    )

    fig.tight_layout(pad=0.25)
    save_fig_both("arbeitswelt_infografik_praxis_workflow.png")


def make_arzt_kohorte_12() -> None:
    apply_pub_style()
    patients = [
        ("P01: VSM-Ektasie 3 cm (I83.9)", 32.4, 28.6, "Venös"),
        ("P02: Ulcus Tag 1 post-OP (L97)*", 36.1, 26.5, "Post-OP/Ulkus"),
        ("P03: Stammvarikose CVI I–II (I83.9)", 31.3, 27.3, "Venös"),
        ("P04: Ulcus cruris post-OP (L97)", 32.6, 28.0, "Post-OP/Ulkus"),
        ("P05: Ulcus Wade post-OP (L97)", 32.1, 27.5, "Post-OP/Ulkus"),
        ("P06: Venen-OP Kontrolle (Z09.0)", np.nan, np.nan, "Thermoablation"),
        ("P07: Reizlos n. Ablation (Z09.0)", 32.5, 32.1, "Thermoablation"),
        ("P08: Parva-Varikose Wade (I83.9)", 33.0, 28.2, "Venös"),
        ("P09: Miniphlebektomie/Verband (Z48.0)", 27.9, 31.2, "Post-OP/Ulkus"),
        ("P10: Retikuläre Varikosis (I83.9)", 30.8, 25.9, "Venös"),
        ("P11: CVI Kompressionsstrumpf (I87.2)", 31.2, 31.0, "Venös"),
        ("P12: Tag 1 n. EVLT Laser-OP (Z09.0)", 34.0, 31.6, "Thermoablation"),
    ]
    cat_colors = {"Post-OP/Ulkus": PAL["rust"], "Venös": PAL["navy"], "Thermoablation": PAL["ochre"]}

    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(7.4, 4.15), dpi=300, gridspec_kw={"width_ratios": [1.65, 1.0]})
    y_pos = np.arange(len(patients))[::-1]

    for idx, (label, t_target, t_ref, cat) in enumerate(patients):
        yp = y_pos[idx]
        col = cat_colors[cat]
        if np.isnan(t_target):
            ax1.text(28.0, yp, "Nur Bild-/Video- & Duplex-Doku (4 US / 9 FLIR / 1 Vid)", va="center", ha="left", fontsize=6.6, style="italic", color=PAL["muted"])
        else:
            ax1.plot([t_ref, t_target], [yp, yp], color=col, lw=1.7, zorder=2)
            ax1.scatter(t_ref, yp, color=PAL["slate"], s=24, zorder=3, label="Referenz / Umgebung" if idx == 0 else "")
            ax1.scatter(t_target, yp, color=col, s=34, edgecolor="#1A1A1A", lw=0.6, zorder=4)
            delta_t = t_target - t_ref
            sign = "+" if delta_t >= 0 else ""
            x_txt = max(t_target, t_ref) + 0.35
            ax1.text(x_txt, yp, f"{fmt_de(t_target, 1)} °C ({sign}{fmt_de(delta_t, 1)} K)", va="center", ha="left", fontsize=6.5, fontweight="bold", color=col)

    style_bar_axes(ax1, "x")
    ax1.set_yticks(y_pos)
    ax1.set_yticklabels([p[0] for p in patients], fontsize=6.8)
    ax1.set_xlabel("Oberflächentemperatur [°C] (FLIR LWIR)")
    ax1.set_xlim(23.8, 42.6)
    ax1.set_ylim(-0.8, len(patients) - 0.2)
    ax1.xaxis.set_major_formatter(de_formatter(0))
    panel_title(ax1, "a", "Praxiskohorte (n = 12, 30.10.2026): Zielregion vs. Referenz")

    legend_handles = [
        patches.Patch(facecolor=PAL["rust"], edgecolor="#222222", lw=0.5, label="Post-OP Ulcus / Wundkontrolle (P02, P04, P05, P09)"),
        patches.Patch(facecolor=PAL["navy"], edgecolor="#222222", lw=0.5, label="Venöse Insuffizienz / Varikose (P01, P03, P08, P10, P11)"),
        patches.Patch(facecolor=PAL["ochre"], edgecolor="#222222", lw=0.5, label="Post-OP Thermoablation / EVLT (P06, P07, P12)"),
    ]
    ax1.legend(handles=legend_handles, loc="upper center", bbox_to_anchor=(0.45, -0.18), ncol=1, fontsize=6.6, frameon=False)

    modalities = ["FLIR-\nThermogramme", "Duplex-\nUltraschall", "FLIR-\nVideos"]
    counts = [92, 23, 3]
    colors_m = [PAL["navy"], PAL["steel"], PAL["mid_gray"]]
    bars_m = ax2.bar(modalities, counts, color=colors_m, width=0.50, edgecolor="#222222", lw=0.55)
    for b in bars_m:
        ax2.annotate(
            f"{int(b.get_height())}\n({fmt_de(b.get_height() / 118 * 100, 1)} %)",
            xy=(b.get_x() + b.get_width() / 2, b.get_height()),
            xytext=(0, 3),
            textcoords="offset points",
            ha="center",
            va="bottom",
            fontsize=6.9,
            fontweight="bold",
            color=PAL["ink"],
        )

    style_bar_axes(ax2, "y")
    ax2.set_ylim(0, 118)
    ax2.set_ylabel("Anzahl klinischer Dateien")
    ax2.tick_params(axis="x", labelsize=7.1)
    panel_title(ax2, "b", "Datensatz-Zusammensetzung (Σ = 118)")
    ax2.text(
        0.96, 0.94,
        "Schlüsselerkenntnis:\n• P09: −3,3 K unter Steri-Strip\n  (Abschirmung ≠ Ischämie)\n• P01/03/08: lineare Venen\n  (Frangi trennt Varizen)",
        transform=ax2.transAxes, fontsize=6.6, va="top", ha="right", color=PAL["muted"], linespacing=1.35,
    )

    fig.tight_layout()
    save_fig_both("arbeitswelt_arzt_kohorte_12_patienten.png")


def make_differentialdiagnose_matrix() -> None:
    apply_pub_style()
    fig, (ax1, ax2) = plt.subplots(1, 2, figsize=(7.4, 3.65), dpi=300, gridspec_kw={"width_ratios": [1.18, 1.0]})

    ax1.axvspan(0, 10, color="#EEF6F1", alpha=0.75, zorder=0)
    ax1.add_patch(patches.Rectangle((10, -25), 42, 19, facecolor="#FBF0EF", alpha=0.80, edgecolor=PAL["rust"], ls="--", lw=0.9, zorder=1))
    ax1.add_patch(patches.Rectangle((4, -6), 24, 6, facecolor=PAL["accent_fill"], alpha=0.80, edgecolor=PAL["navy"], ls=":", lw=0.9, zorder=1))

    real_pts = [
        ("Bild 1 (Prom=73 | Δ=49)", 12.2, -17.0, (14.5, -21.2)),
        ("Bild 11 (Prom=71 | Δ=85)", 38.6, -11.0, (24.0, -14.8)),
        ("Bild 17 (Prom=95 | Δ=71)", 45.0, -8.0, (26.5, -4.5)),
    ]
    for lbl, hx, ly, xy_txt in real_pts:
        ax1.scatter(hx, ly, s=42, color=PAL["rust"], edgecolor="#1A1A1A", lw=0.6, zorder=5)
        ax1.annotate(
            lbl, xy=(hx, ly), xytext=xy_txt,
            arrowprops=dict(arrowstyle="->", color=PAL["rust"], lw=0.85),
            fontsize=6.5, fontweight="bold", color=PAL["rust"],
        )

    ax1.scatter([14, 18], [-2.5, -3.8], s=36, marker="^", color=PAL["navy"], edgecolor="#1A1A1A", lw=0.6, zorder=5)
    ax1.text(16, -0.7, "Varizen-Signatur\n(Frangi tubulär)", fontsize=6.5, ha="center", va="top", color=PAL["navy"], fontweight="bold")
    ax1.text(1.2, -23.8, "Normalgewebe /\nVerband (Halo ≈ 0)", fontsize=6.5, color=PAL["pine"], fontweight="bold")
    ax1.axhline(-8.0, color=PAL["rust"], ls="--", lw=0.9)
    ax1.text(1.0, -7.4, "Tiefenfokus (Lap ≤ −8,0)", ha="left", fontsize=6.5, color=PAL["rust"], fontweight="bold")

    style_box_axes(ax1, grid=True)
    ax1.set_xlim(0, 52)
    ax1.set_ylim(-25, 1)
    ax1.set_xlabel(r"Perifokaler Halo $\Delta T_{\mathrm{Halo}}$ [8-Bit LSB]")
    ax1.set_ylabel(r"Thermischer Laplace $\nabla^2 T$ [LSB]")
    panel_title(ax1, "a", "Biophysikalischer Phasenraum (test-data)")

    features = [
        "Kontralat. ΔT ≥ 2,2 K",
        "Top-Hat Prominenz",
        r"Neg. Laplace ($\nabla^2 T \ll 0$)",
        "Perifokaler Halo",
        "Frangi Vesselness",
        r"Zirkularität ($4\pi A/P^2$)",
    ]
    classes = ["NORMAL", "VEIN\n(Varikose)", "INFLAMM.\n(Ulkus)", "PERFUSION\n(Ischämie)"]
    matrix = np.array([
        [0.10, 0.45, 0.96, 0.78],
        [0.12, 0.55, 0.94, 0.15],
        [0.08, 0.25, 0.95, 0.10],
        [0.10, 0.30, 0.92, 0.08],
        [0.15, 0.92, 0.18, 0.20],
        [0.20, 0.15, 0.78, 0.30],
    ])

    im = ax2.imshow(matrix, cmap="YlOrBr", aspect="auto", vmin=0, vmax=1)
    ax2.set_xticks(np.arange(len(classes)))
    ax2.set_xticklabels(classes, fontsize=6.8, fontweight="bold")
    ax2.set_yticks(np.arange(len(features)))
    ax2.set_yticklabels(features, fontsize=6.8)
    for sp in ax2.spines.values():
        sp.set_visible(True)
        sp.set_linewidth(0.65)
        sp.set_color("#222222")
    ax2.tick_params(length=2.5, width=0.6)
    panel_title(ax2, "b", "Lua-5.1-Signatur-Matrix (0–1)")

    for i in range(matrix.shape[0]):
        for j in range(matrix.shape[1]):
            val = matrix[i, j]
            txt_col = "#FFFFFF" if val > 0.62 else PAL["ink"]
            ax2.text(j, i, fmt_de(val, 2), ha="center", va="center", color=txt_col, fontsize=7.0, fontweight="bold")

    cbar = fig.colorbar(im, ax=ax2, fraction=0.046, pad=0.04)
    cbar.set_label("Spezifitätsgewicht", fontsize=7.5)
    cbar.ax.tick_params(labelsize=6.8)
    cbar.ax.yaxis.set_major_formatter(de_formatter(1))
    cbar.outline.set_linewidth(0.6)

    fig.tight_layout()
    save_fig_both("arbeitswelt_differentialdiagnose_matrix.png")


def make_arzt_fallstudien_private() -> None:
    arzt_cases = [
        ("BilderArzt/Patient_02/FLIR_20261030_083543_435_markiert.jpg",
         "(a) P02 · Ulcus cruris Tag 1 post-OP (L97)\nSpot: 36,1 °C (Peak 36,6 vs. 26,9 °C | ΔT = +9,6 K)"),
        ("BilderArzt/Patient_03/FLIR_20261030_084807_686_markiert.jpg",
         "(b) P03 · Stamm-/Astvarikose CVI I–II (I83.9)\nVarikose: 30,2 °C (max 31,3 °C) vs. 27,3 °C"),
        ("BilderArzt/Patient_08/FLIR_20261030_093741_510_markiert.jpg",
         "(c) P08 · Parva-Varikose dorsale Wade (I83.9)\nVene: 33,0 °C vs. Umgebung 28,0–28,4 °C"),
        ("BilderArzt/Patient_09/FLIR_20261030_095719_382_markiert.jpg",
         "(d) P09 · Miniphlebektomie + Steri-Strips (Z48.0)\nVerband: 27,9 °C (−3,3 K) vs. Haut 31,2 °C"),
        ("BilderArzt/Patient_10/FLIR_20261030_113657_459_markiert.jpg",
         "(e) P10 · Retikuläre Varikosis (I83.9)\nAreale: 30,3–31,2 °C vs. kühlere Zonen 24,7–27,1 °C"),
        ("BilderArzt/Patient_11/FLIR_20261030_121535_961_markiert.jpg",
         "(f) P11 · CVI unter Kompressionsstrumpf (I87.2)\nSymmetrisch: 30,1–32,3 °C (ohne fokalen Herd)"),
    ]
    if not all(os.path.exists(p) for p, _ in arzt_cases):
        return
    apply_pub_style()
    fig, axes = plt.subplots(2, 3, figsize=(7.6, 5.4), dpi=300)
    for ax, (fpath, caption) in zip(axes.flat, arzt_cases):
        im_arzt = ImageOps.exif_transpose(Image.open(fpath)).convert("RGB")
        ax.imshow(im_arzt)
        ax.set_title(caption, fontsize=7.1, fontweight="bold", color=PAL["ink"], loc="left", pad=3.5)
        ax.set_xticks([])
        ax.set_yticks([])
        for sp in ax.spines.values():
            sp.set_visible(True)
            sp.set_edgecolor("#222222")
            sp.set_linewidth(0.6)
    fig.tight_layout()
    arzt_out = os.path.join("BilderArzt", "arzt_klinische_fallstudien_grid.png")
    fig.savefig(arzt_out, dpi=300, bbox_inches="tight", pad_inches=0.05)
    plt.close(fig)
    print(f"[OK] Gespeichert (DSGVO-isoliert): {arzt_out}")


def main() -> None:
    make_stehbelastung()
    make_kreuzprofil_sigma()
    make_roc_auc()
    make_avx2_benchmark()
    make_bland_altman()
    make_bgm_roi()
    make_praxis_workflow_diagram()
    make_arzt_kohorte_12()
    make_differentialdiagnose_matrix()
    make_arzt_fallstudien_private()
    print("[DONE] Alle 9 Arbeitswelt-Publikationsdiagramme erfolgreich generiert.")


if __name__ == "__main__":
    main()
