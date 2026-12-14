"""
Shared Nature / DIN 461 / PGFPlots academic figure style for IGNITE documentation.
Eliminates dark dashboards, rainbow palettes, neon callouts, and oversized banners.
"""

import matplotlib
import matplotlib.pyplot as plt
from matplotlib.ticker import FuncFormatter


PAL = {
    "navy": "#1F4E79",
    "steel": "#4A789C",
    "slate": "#6E7B8B",
    "mid_gray": "#9AA5B1",
    "light_gray": "#D9DEE4",
    "grid": "#DCDCDC",
    "rust": "#A93226",
    "ochre": "#B9770E",
    "pine": "#1E6B52",
    "ink": "#1A1A1A",
    "muted": "#555555",
    "soft_fill": "#F5F7FA",
    "accent_fill": "#EBF1F6",
}


def apply_pub_style() -> None:
    """Apply clean serif academic publication rcParams matching Times New Roman."""
    plt.rcParams.update(
        {
            "font.family": "serif",
            "font.serif": ["Times New Roman", "DejaVu Serif"],
            "mathtext.fontset": "stix",
            "figure.facecolor": "#FFFFFF",
            "axes.facecolor": "#FFFFFF",
            "savefig.facecolor": "#FFFFFF",
            "savefig.dpi": 300,
            "figure.dpi": 300,
            "font.size": 8.5,
            "axes.labelsize": 8.8,
            "axes.titlesize": 9.0,
            "axes.titleweight": "bold",
            "axes.linewidth": 0.7,
            "axes.edgecolor": "#222222",
            "axes.labelcolor": "#1A1A1A",
            "xtick.labelsize": 8.0,
            "ytick.labelsize": 8.0,
            "xtick.major.width": 0.7,
            "ytick.major.width": 0.7,
            "xtick.major.size": 3.5,
            "ytick.major.size": 3.5,
            "xtick.color": "#222222",
            "ytick.color": "#222222",
            "lines.linewidth": 1.4,
            "lines.markersize": 5.0,
            "patch.linewidth": 0.65,
            "legend.fontsize": 7.8,
            "legend.frameon": False,
            "text.color": "#1A1A1A",
        }
    )


def fmt_de(val: float, dec: int = 1) -> str:
    """Format number with German decimal comma."""
    return f"{val:.{dec}f}".replace(".", ",")


def de_formatter(dec: int = 1) -> FuncFormatter:
    """Axis tick formatter using German decimal comma."""
    return FuncFormatter(lambda x, _pos: f"{x:.{dec}f}".replace(".", ","))


def style_bar_axes(ax, grid_axis: str = "y") -> None:
    """Clean L-shaped axes (top/right hidden) with subtle dotted grid."""
    ax.spines["top"].set_visible(False)
    ax.spines["right"].set_visible(False)
    ax.spines["left"].set_linewidth(0.7)
    ax.spines["bottom"].set_linewidth(0.7)
    ax.tick_params(axis="both", direction="out", top=False, right=False, length=3.5, width=0.7)
    if grid_axis in ("x", "y", "both"):
        ax.grid(True, axis=grid_axis, linestyle=":", linewidth=0.55, color=PAL["grid"])
    else:
        ax.grid(False)
    ax.set_axisbelow(True)


def style_box_axes(ax, grid: bool = True) -> None:
    """Nature / OriginPro 4-sided enclosed box with inward ticks."""
    for spine in ax.spines.values():
        spine.set_visible(True)
        spine.set_linewidth(0.7)
        spine.set_color("#222222")
    ax.tick_params(axis="both", direction="in", top=True, right=True, length=3.5, width=0.7)
    if grid:
        ax.grid(True, linestyle=":", linewidth=0.55, color=PAL["grid"])
    else:
        ax.grid(False)
    ax.set_axisbelow(True)


def panel_title(ax, letter: str, text: str) -> None:
    """Understated left-aligned panel title matching academic journal conventions."""
    ax.set_title(f"({letter}) {text}", loc="left", fontsize=8.8, fontweight="bold", color=PAL["ink"], pad=6)
