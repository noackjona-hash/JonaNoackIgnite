"""
Generates 6 watertight, 3D-printable tactile thermal relief STL models
from real IGNITE project thermograms so inflammation peaks, cold-test finger
asymmetries, and varicose vein ridges can be felt physically by hand.

Outputs in 3d_models_relief/:
  - 01_hallux_entzuendung_vergleich.stl
  - 02_vorfuss_tophat_fokus.stl
  - 03_haende_baseline_zeigefinger.stl
  - 04_haende_kaelte_wassertest.stl
  - 05_krampfadern_unterschenkel_venen.stl
  - 06_ulcus_postop_entzuendungspeak.stl
  - vorschau_alle_6_3d_reliefs.png       (300 DPI studio 3D shaded renders)
  - vorschau_hoehenprofile_top.png       (300 DPI top-down elevation maps)
"""

import json
import os
import sys

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from matplotlib.colors import LightSource, Normalize
from matplotlib.cm import ScalarMappable
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter, grey_opening
import trimesh

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
sys.path.insert(0, os.path.join(REPO_ROOT, "scripts"))
from evaluate_20261202_3cam_benchmark import parse_flir_fff_radiometric
from pub_figure_style import apply_pub_style, PAL, fmt_de, de_formatter

OUT_DIR = os.path.join(REPO_ROOT, "3d_models_relief")
FONT_PATH = r"C:\Windows\Fonts\arialbd.ttf"

# Physical plaque geometry (mm)
WIDTH_MM = 150.0
HEIGHT_MM = 126.0
CORNER_R_MM = 6.0
NX = 360  # ~0.418 mm XY pitch (ideal for 0.4 mm FDM nozzle)
NY = 302

BASE_Z = 3.0
RIM_Z = 5.4
NAMEPLATE_Z = 4.4
TEXT_BOOST_Z = 1.60
SKIN_MIN_Z = 4.0
SKIN_MAX_Z = 9.8
PEAK_MAX_Z = 18.2


def smoothstep(edge0: float, edge1: float, x: np.ndarray) -> np.ndarray:
    if edge0 > edge1:
        t = np.clip((x - edge1) / max(edge0 - edge1, 1e-6), 0.0, 1.0)
        return 1.0 - (t * t * (3.0 - 2.0 * t))
    t = np.clip((x - edge0) / max(edge1 - edge0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def rounded_rect_sdf(x: np.ndarray, y: np.ndarray, x0: float, y0: float, x1: float, y1: float, r: float) -> np.ndarray:
    """Signed distance function: < 0 inside, > 0 outside."""
    cx = 0.5 * (x0 + x1)
    cy = 0.5 * (y0 + y1)
    hx = 0.5 * (x1 - x0) - r
    hy = 0.5 * (y1 - y0) - r
    dx = np.abs(x - cx) - hx
    dy = np.abs(y - cy) - hy
    out_d = np.hypot(np.maximum(dx, 0.0), np.maximum(dy, 0.0))
    in_d = np.minimum(np.maximum(dx, dy), 0.0)
    return out_d + in_d - r


def extract_ironbow_field(path: str, crop_box) -> np.ndarray:
    """Extract monotonic perceptual temperature proxy [0..1] from RGB thermogram."""
    im = Image.open(path).convert("RGB")
    w, h = im.size
    x0, y0, x1, y1 = crop_box
    crop = im.crop((int(x0 * w), int(y0 * h), int(x1 * w), int(y1 * h)))
    arr = np.asarray(crop, dtype=np.float32) / 255.0
    # Ironbow perceptual luminance ramp (black/blue -> violet -> orange -> yellow -> white)
    val = 0.26 * arr[:, :, 0] + 0.62 * arr[:, :, 1] + 0.12 * arr[:, :, 2]
    return np.clip(val, 0.0, 1.0)


def extract_fff_field(path: str, crop_box, rotate_ccw90: bool = False) -> tuple[np.ndarray, dict]:
    """Extract 16-bit Celsius matrix via FLIR FFF decoder and crop safely."""
    res = parse_flir_fff_radiometric(path)
    t = res["temp_C"].astype(np.float32)
    if rotate_ccw90:
        t = np.rot90(t, k=1)
    h, w = t.shape
    x0, y0, x1, y1 = crop_box
    tc = t[int(y0 * h):int(y1 * h), int(x0 * w):int(x1 * w)]
    return tc, res


def fit_field_to_grid(field: np.ndarray, grid_w: int, grid_h: int, pad_val: float) -> np.ndarray:
    """Resize preserving aspect ratio centered inside (grid_h, grid_w)."""
    fh, fw = field.shape
    scale = min(grid_w / fw, grid_h / fh)
    nw = max(4, int(round(fw * scale)))
    nh = max(4, int(round(fh * scale)))
    im = Image.fromarray(field.astype(np.float32)).resize((nw, nh), Image.Resampling.BICUBIC)
    resized = np.asarray(im, dtype=np.float32)
    out = np.full((grid_h, grid_w), pad_val, dtype=np.float32)
    ox = (grid_w - nw) // 2
    oy = (grid_h - nh) // 2
    out[oy:oy + nh, ox:ox + nw] = resized
    return out


def render_embossed_title_mask(text: str, win_nx: int, win_ny: int) -> np.ndarray:
    """Render 3x-supersampled raised nameplate text mask [0..1] for crisp 3D printing."""
    scale = 3
    img = Image.new("L", (win_nx * scale, win_ny * scale), 0)
    draw = ImageDraw.Draw(img)
    font_size = int(win_ny * scale * 0.56)
    font = ImageFont.truetype(FONT_PATH, font_size)
    bbox = draw.textbbox((0, 0), text, font=font)
    tw = bbox[2] - bbox[0]
    th = bbox[3] - bbox[1]
    max_w = int(win_nx * scale * 0.80)
    while tw > max_w and font_size > 14:
        font_size -= 2
        font = ImageFont.truetype(FONT_PATH, font_size)
        bbox = draw.textbbox((0, 0), text, font=font)
        tw = bbox[2] - bbox[0]
        th = bbox[3] - bbox[1]
    tx = int(win_nx * scale * 0.03) - bbox[0]
    ty = (win_ny * scale - th) // 2 - bbox[1]
    draw.text((tx, ty), text, fill=255, font=font)
    arr = np.asarray(img.resize((win_nx, win_ny), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0
    # Flip Y for world-up mesh grid (row 0 = y_min) and soften slightly for chamfered FDM printing
    arr = gaussian_filter(arr[::-1, :], sigma=0.55)
    return np.clip(arr * 1.15, 0.0, 1.0)


def sculpt_thermal_plaque(spec: dict) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray, np.ndarray, dict]:
    """Build 2D heightfield Z[NY, NX] (mm) and active rounded-rectangle cell mask."""
    xs = np.linspace(0.0, WIDTH_MM, NX, dtype=np.float64)
    ys = np.linspace(0.0, HEIGHT_MM, NY, dtype=np.float64)
    X, Y = np.meshgrid(xs, ys)

    # 1. Load & prepare 2D thermal scalar field [0..1] (image row 0 = top -> flip for Y-up)
    meta = {}
    if spec["kind"] == "ironbow":
        raw = extract_ironbow_field(spec["path"], spec["crop"])
        lo, hi = spec["range"]
        norm = np.clip((raw - lo) / (hi - lo), 0.0, 1.0)
        if spec.get("tophat_boost", 0.0) > 0.0:
            opened = grey_opening(norm, size=spec.get("tophat_k", 31))
            tophat = np.clip(norm - opened, 0.0, 1.0)
            norm = np.clip(norm + spec["tophat_boost"] * tophat, 0.0, 1.0)
        meta["unit"] = "rel"
        meta["t_range_str"] = "Ironbow Kalibriert"
    else:
        tc, info = extract_fff_field(spec["path"], spec["crop"], rotate_ccw90=spec.get("rot90", False))
        lo, hi = spec["range"]
        norm = np.clip((tc - lo) / (hi - lo), 0.0, 1.0)
        meta["unit"] = "C"
        meta["t_min_c"] = round(float(tc.min()), 2)
        meta["t_max_c"] = round(float(tc.max()), 2)
        meta["t_range_str"] = f"{lo:.1f}–{hi:.1f} °C (Peak {tc.max():.1f} °C)"

    # 2. Compute specimen window bounds in plaque coordinates (mm)
    # Bottom nameplate bar: y in [4.5, 21.0], Specimen bed: y in [22.5, 121.0], x in [5.5, 144.5]
    wx0, wy0, wx1, wy1 = 6.0, 23.0, WIDTH_MM - 6.0, HEIGHT_MM - 5.5
    c0 = int(np.searchsorted(xs, wx0))
    c1 = int(np.searchsorted(xs, wx1))
    r0 = int(np.searchsorted(ys, wy0))
    r1 = int(np.searchsorted(ys, wy1))
    win_w, win_h = c1 - c0, r1 - r0

    # Resize image upright first, then flip vertically so top of image = top of plaque (high Y)
    norm_win_img = fit_field_to_grid(norm, win_w, win_h, pad_val=0.0)
    norm_win = norm_win_img[::-1, :]
    norm_win = gaussian_filter(norm_win, sigma=spec.get("sigma", 1.35))

    # 3. Sculpt tactile specimen elevation inside window
    bg_cut = spec["bg_cut"]
    hot_cut = spec["hot_cut"]

    tissue_blend = smoothstep(bg_cut - 0.06, bg_cut + 0.08, norm_win)
    normal_u = np.clip((norm_win - bg_cut) / max(hot_cut - bg_cut, 1e-4), 0.0, 1.0)
    normal_z = SKIN_MIN_Z + (SKIN_MAX_Z - SKIN_MIN_Z) * (normal_u ** 0.85)

    hot_u = np.clip((norm_win - hot_cut) / max(1.0 - hot_cut, 1e-4), 0.0, 1.0)
    hot_blend = smoothstep(hot_cut - 0.03, hot_cut + 0.06, norm_win)
    hot_boost_z = (PEAK_MAX_Z - SKIN_MAX_Z) * (hot_u ** 1.15) * hot_blend

    specimen_z = BASE_Z * (1.0 - tissue_blend) + (normal_z + hot_boost_z) * tissue_blend

    # 4. Assemble full plaque Z[NY, NX] with raised museum frame & bottom nameplate
    Z = np.full((NY, NX), BASE_Z, dtype=np.float64)

    # Place specimen with smooth fade at window boundary so relief never intersects the rim harshly
    sdf_win = rounded_rect_sdf(X[r0:r1, c0:c1], Y[r0:r1, c0:c1], wx0 + 0.8, wy0 + 0.8, wx1 - 0.8, wy1 - 0.8, 3.0)
    win_fade = smoothstep(1.2, -1.0, sdf_win)
    Z[r0:r1, c0:c1] = BASE_Z + (specimen_z - BASE_Z) * win_fade

    # Raised nameplate bar at bottom (y: 4.5 .. 21.2, x: 5.5 .. 144.5)
    nx0, ny0, nx1, ny1 = 5.5, 4.5, WIDTH_MM - 5.5, 21.2
    sdf_plate = rounded_rect_sdf(X, Y, nx0, ny0, nx1, ny1, 2.5)
    plate_w = smoothstep(0.8, -0.8, sdf_plate)
    Z = np.maximum(Z, BASE_Z + (NAMEPLATE_Z - BASE_Z) * plate_w)

    # Embossed title text + 4-step tactile height legend on nameplate
    nr0 = int(np.searchsorted(ys, ny0))
    nr1 = int(np.searchsorted(ys, ny1))
    nc0 = int(np.searchsorted(xs, nx0))
    nc1 = int(np.searchsorted(xs, nx1))
    txt_mask = render_embossed_title_mask(spec["label"], nc1 - nc0, nr1 - nr0)
    Z[nr0:nr1, nc0:nc1] += TEXT_BOOST_Z * txt_mask

    # 4-step tactile calibration bar on right of nameplate (4.8, 8.2, 12.2, 16.5 mm)
    step_heights = [5.2, 8.5, 12.2, 16.2]
    for si, sh in enumerate(step_heights):
        sx0 = WIDTH_MM - 27.5 + si * 5.2
        sx1 = sx0 + 3.8
        sy0, sy1 = 7.5, 18.2
        sdf_s = rounded_rect_sdf(X, Y, sx0, sy0, sx1, sy1, 0.8)
        sw = smoothstep(0.6, -0.5, sdf_s)
        Z = np.where(sw > 0.01, np.maximum(Z, NAMEPLATE_Z + (sh - NAMEPLATE_Z) * sw), Z)

    # Outer museum frame rim (rounded rectangle shell between outer edge and inner chamfer)
    sdf_outer = rounded_rect_sdf(X, Y, 0.0, 0.0, WIDTH_MM, HEIGHT_MM, CORNER_R_MM)
    sdf_inner = rounded_rect_sdf(X, Y, 4.2, 4.2, WIDTH_MM - 4.2, HEIGHT_MM - 4.2, CORNER_R_MM - 2.0)
    # Beveled raised frame along outer perimeter + divider above nameplate
    rim_mask = smoothstep(-2.2, -0.2, sdf_inner) * (1.0 - smoothstep(-0.3, 0.5, sdf_outer))
    Z = np.maximum(Z, BASE_Z + (RIM_Z - BASE_Z) * rim_mask)

    # Subtle outer top bevel (-0.35 mm on outermost 0.8 mm for comfortable handling)
    outer_edge_bevel = smoothstep(-0.9, 0.2, sdf_outer)
    Z = np.maximum(1.5, Z - 0.55 * outer_edge_bevel)

    # Cell active mask for rounded-rectangle footprint (quad centers inside outer boundary)
    xc = 0.5 * (xs[:-1] + xs[1:])
    yc = 0.5 * (ys[:-1] + ys[1:])
    XC, YC = np.meshgrid(xc, yc)
    active = rounded_rect_sdf(XC, YC, 0.0, 0.0, WIDTH_MM, HEIGHT_MM, CORNER_R_MM) <= 0.0

    meta["max_z_mm"] = round(float(Z[nr1:r1, :].max()), 2)
    return xs, ys, Z, active, (X, Y), meta


def build_watertight_stl(xs: np.ndarray, ys: np.ndarray, Z: np.ndarray, active: np.ndarray, out_path: str) -> dict:
    """Convert masked heightfield Z[NY, NX] into a 100% watertight binary STL."""
    ny, nx = Z.shape
    X, Y = np.meshgrid(xs, ys)

    # Top vertices [0..ny*nx-1], Bottom vertices [ny*nx..2*ny*nx-1] at z=0
    n_grid = ny * nx
    top_v = np.column_stack([X.ravel(), Y.ravel(), Z.ravel()])
    bot_v = np.column_stack([X.ravel(), Y.ravel(), np.zeros(n_grid, dtype=np.float64)])
    verts = np.vstack([top_v, bot_v])

    def tidx(r, c):
        return r * nx + c

    def bidx(r, c):
        return n_grid + r * nx + c

    ar, ac = np.nonzero(active)
    v00 = tidx(ar, ac)
    v01 = tidx(ar, ac + 1)
    v10 = tidx(ar + 1, ac)
    v11 = tidx(ar + 1, ac + 1)

    b00 = bidx(ar, ac)
    b01 = bidx(ar, ac + 1)
    b10 = bidx(ar + 1, ac)
    b11 = bidx(ar + 1, ac + 1)

    # Outward normals: Top = +Z, Bottom = -Z
    faces = [
        np.column_stack([v00, v01, v11]),
        np.column_stack([v00, v11, v10]),
        np.column_stack([b00, b11, b01]),
        np.column_stack([b00, b10, b11]),
    ]

    # Exposed boundary walls along 4 quad sides
    # 1) South edge (normal -Y): neighbor (r-1, c) missing
    pad_s = np.zeros_like(active)
    pad_s[1:, :] = active[:-1, :]
    sr, sc = np.nonzero(active & (~pad_s))
    faces.append(np.column_stack([bidx(sr, sc), bidx(sr, sc + 1), tidx(sr, sc + 1)]))
    faces.append(np.column_stack([bidx(sr, sc), tidx(sr, sc + 1), tidx(sr, sc)]))

    # 2) North edge (normal +Y): neighbor (r+1, c) missing
    pad_n = np.zeros_like(active)
    pad_n[:-1, :] = active[1:, :]
    nr, nc = np.nonzero(active & (~pad_n))
    faces.append(np.column_stack([bidx(nr + 1, nc + 1), bidx(nr + 1, nc), tidx(nr + 1, nc)]))
    faces.append(np.column_stack([bidx(nr + 1, nc + 1), tidx(nr + 1, nc), tidx(nr + 1, nc + 1)]))

    # 3) West edge (normal -X): neighbor (r, c-1) missing
    pad_w = np.zeros_like(active)
    pad_w[:, 1:] = active[:, :-1]
    wr, wc = np.nonzero(active & (~pad_w))
    faces.append(np.column_stack([bidx(wr + 1, wc), bidx(wr, wc), tidx(wr, wc)]))
    faces.append(np.column_stack([bidx(wr + 1, wc), tidx(wr, wc), tidx(wr + 1, wc)]))

    # 4) East edge (normal +X): neighbor (r, c+1) missing
    pad_e = np.zeros_like(active)
    pad_e[:, :-1] = active[:, 1:]
    er, ec = np.nonzero(active & (~pad_e))
    faces.append(np.column_stack([bidx(er, ec + 1), bidx(er + 1, ec + 1), tidx(er + 1, ec + 1)]))
    faces.append(np.column_stack([bidx(er, ec + 1), tidx(er + 1, ec + 1), tidx(er, ec + 1)]))

    all_faces = np.vstack(faces)
    mesh = trimesh.Trimesh(vertices=verts, faces=all_faces, process=True)
    if mesh.volume < 0:
        mesh.invert()
    assert mesh.is_watertight, f"{out_path} is NOT watertight!"
    assert mesh.is_winding_consistent, f"{out_path} has inconsistent winding!"
    assert mesh.volume > 0, f"{out_path} has non-positive volume!"

    mesh.export(out_path, file_type="stl")
    return {
        "file": os.path.basename(out_path),
        "triangles": int(len(mesh.faces)),
        "vertices": int(len(mesh.vertices)),
        "volume_cm3": round(float(mesh.volume) / 1000.0, 2),
        "est_pla_g": round(float(mesh.volume) / 1000.0 * 1.24 * 0.42, 1),  # ~15% infill + 3 shells factor
        "bounds_mm": [round(float(x), 2) for x in (mesh.bounds[1] - mesh.bounds[0])],
        "watertight": bool(mesh.is_watertight),
        "winding_ok": bool(mesh.is_winding_consistent),
    }


SPECS = [
    {
        "filename": "01_hallux_entzuendung_vergleich.stl",
        "title": "01 · Hallux-Entzündung vs. Gegenseite (test-data/bild 11)",
        "label": "01 HALLUX ENTZUENDUNG (LINKS HOTSPOT)",
        "kind": "ironbow",
        "path": os.path.join(REPO_ROOT, "test-data", "bild (11).jpeg"),
        "crop": (0.12, 0.16, 0.88, 0.94),
        "range": (0.08, 0.96),
        "bg_cut": 0.24,
        "hot_cut": 0.72,
        "sigma": 1.35,
    },
    {
        "filename": "02_vorfuss_tophat_fokus.stl",
        "title": "02 · Vorfuß Top-Hat Fokus (test-data/bild 1)",
        "label": "02 VORFUSZ TOP-HAT FOKUS",
        "kind": "ironbow",
        "path": os.path.join(REPO_ROOT, "test-data", "bild (1).jpeg"),
        "crop": (0.14, 0.18, 0.86, 0.92),
        "range": (0.10, 0.96),
        "tophat_boost": 0.45,
        "tophat_k": 31,
        "bg_cut": 0.26,
        "hot_cut": 0.70,
        "sigma": 1.35,
    },
    {
        "filename": "03_haende_baseline_zeigefinger.stl",
        "title": "03 · Hände Baseline M2-P01 (+4,7 K R-ZF, T1020)",
        "label": "03 HAENDE BASELINE (+4.7 K R-ZF)",
        "kind": "fff",
        "path": os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium", "2026 Hilda T1020", "FLIR5032.jpg"),
        "crop": (0.04, 0.04, 0.96, 0.98),
        "range": (21.0, 35.5),
        "bg_cut": 0.28,
        "hot_cut": 0.66,
        "sigma": 1.4,
    },
    {
        "filename": "04_haende_kaelte_wassertest.stl",
        "title": "04 · Hände Kälte-Wassertest M2-P01 (+2,1 K R-ZF, T1020)",
        "label": "04 HAENDE KAELTETEST (+2.1 K R-ZF)",
        "kind": "fff",
        "path": os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium", "2026 Hilda T1020", "FLIR5034.jpg"),
        "crop": (0.02, 0.05, 0.98, 0.96),
        "range": (20.0, 32.5),
        "bg_cut": 0.23,
        "hot_cut": 0.56,
        "sigma": 1.65,
    },
    {
        "filename": "05_krampfadern_unterschenkel_venen.stl",
        "title": "05 · Krampfadern Unterschenkel M2-P03 (Venenrücken, T1020)",
        "label": "05 KRAMPFADERN VENENRUECKEN",
        "kind": "fff",
        "path": os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium", "2026 Hilda T1020", "FLIR5046.jpg"),
        "crop": (0.14, 0.04, 0.86, 0.94),
        "range": (22.0, 34.8),
        "bg_cut": 0.25,
        "hot_cut": 0.72,
        "sigma": 1.35,
    },
    {
        "filename": "06_ulcus_postop_entzuendungspeak.stl",
        "title": "06 · Post-OP Ulcus Entzündungsberg P02 (+9,6 K, Edge Pro FFF)",
        "label": "06 ULCUS POST-OP PEAK (+9.6 K)",
        "kind": "fff",
        "path": os.path.join(REPO_ROOT, "BilderArzt", "Patient_02", "FLIR_20261030_083413_858.jpg"),
        "rot90": True,
        "crop": (0.04, 0.00, 0.96, 0.62),
        "range": (23.0, 36.2),
        "bg_cut": 0.20,
        "hot_cut": 0.68,
        "sigma": 1.35,
    },
]


def render_previews(records: list[dict]) -> None:
    """Render unified white-paper 3D shaded perspective sheet and top-down elevation contour sheet."""
    apply_pub_style()
    ls = LightSource(azdeg=315, altdeg=38)
    letters = ["a", "b", "c", "d", "e", "f"]

    # 1. White-paper 3D perspective overview
    fig1 = plt.figure(figsize=(11.2, 7.2), dpi=300, facecolor="#FFFFFF")
    for idx, rec in enumerate(records, 1):
        ax = fig1.add_subplot(2, 3, idx, projection="3d", facecolor="#FFFFFF")
        X, Y, Z, active = rec["X"], rec["Y"], rec["Z"], rec["active"]
        Xs, Ys, Zs = X[::2, ::2], Y[::2, ::2], Z[::2, ::2]
        Zc = Zs.copy()
        sdf = rounded_rect_sdf(Xs, Ys, 0.0, 0.0, WIDTH_MM, HEIGHT_MM, CORNER_R_MM)
        Zc[sdf > 0.2] = np.nan
        rgb = ls.shade(
            np.nan_to_num(Zc, nan=BASE_Z),
            cmap=plt.cm.inferno,
            vert_exag=1.2,
            blend_mode="soft",
            vmin=BASE_Z,
            vmax=PEAK_MAX_Z,
        )
        ax.plot_surface(
            Xs, Ys, Zc,
            facecolors=rgb,
            rstride=1, cstride=1,
            linewidth=0, antialiased=True, shade=False,
        )
        ax.view_init(elev=38, azim=-68)
        ax.set_box_aspect((WIDTH_MM, HEIGHT_MM, 42.0))
        ax.set_axis_off()
        info = rec["stl_info"]
        tris_str = f"{info['triangles']:,}".replace(",", ".")
        ax.set_title(
            f"({letters[idx - 1]}) {rec['spec']['title']}\n"
            f"Max {fmt_de(rec['meta']['max_z_mm'], 1)} mm · {tris_str} Dreiecke · ~{fmt_de(info['est_pla_g'], 1)} g PLA",
            color=PAL["ink"],
            fontsize=7.8,
            fontweight="bold",
            loc="left",
            pad=2,
        )
    fig1.subplots_adjust(left=0.02, right=0.98, top=0.93, bottom=0.02, wspace=0.04, hspace=0.14)
    out1 = os.path.join(OUT_DIR, "vorschau_alle_6_3d_reliefs.png")
    fig1.savefig(out1, dpi=300, facecolor="#FFFFFF", bbox_inches="tight", pad_inches=0.06)
    plt.close(fig1)

    # 2. White-paper top-down shaded elevation maps + height contours
    fig2, axes = plt.subplots(2, 3, figsize=(11.2, 7.2), dpi=300, facecolor="#FFFFFF")
    for idx, (ax, rec) in enumerate(zip(axes.flat, records)):
        ax.set_facecolor("#FFFFFF")
        X, Y, Z = rec["X"], rec["Y"], rec["Z"]
        Zp = Z.copy()
        sdf = rounded_rect_sdf(X, Y, 0.0, 0.0, WIDTH_MM, HEIGHT_MM, CORNER_R_MM)
        Zp[sdf > 0.2] = np.nan
        shaded = ls.shade(
            np.nan_to_num(Zp, nan=BASE_Z),
            cmap=plt.cm.inferno,
            vert_exag=1.0,
            blend_mode="soft",
            vmin=BASE_Z,
            vmax=PEAK_MAX_Z,
        )
        rgba = np.zeros((NY, NX, 4), dtype=np.float32)
        rgba[:, :, :3] = shaded[:, :, :3]
        rgba[:, :, 3] = np.where(sdf <= 0.2, 1.0, 0.0)
        ax.imshow(rgba, origin="lower", extent=[0, WIDTH_MM, 0, HEIGHT_MM])
        Zc_win = Z.copy()
        Zc_win[Y < 23.0] = np.nan
        ax.contour(X, Y, Zc_win, levels=[6, 9, 12, 15, 17], colors="#E2E8F0", linewidths=0.55, alpha=0.65)
        ax.set_title(
            f"({letters[idx]}) {rec['spec']['title']}\n"
            f"({rec['meta']['t_range_str'].replace('.', ',')} → Relief {BASE_Z:.0f}–{fmt_de(rec['meta']['max_z_mm'], 1)} mm)",
            color=PAL["ink"],
            fontsize=7.3,
            fontweight="bold",
            loc="left",
            pad=4,
        )
        ax.set_xlabel("Breite [mm]", color=PAL["ink"], fontsize=7.6)
        ax.set_ylabel("Tiefe [mm]", color=PAL["ink"], fontsize=7.6)
        ax.tick_params(colors=PAL["ink"], direction="out", top=False, right=False, labelsize=7.0, width=0.65)
        for sp in ax.spines.values():
            sp.set_visible(True)
            sp.set_color("#222222")
            sp.set_linewidth(0.65)

    cax = fig2.add_axes([0.925, 0.10, 0.015, 0.78])
    sm = ScalarMappable(norm=Normalize(vmin=BASE_Z, vmax=PEAK_MAX_Z), cmap=plt.cm.inferno)
    sm.set_array([])
    cbar = fig2.colorbar(sm, cax=cax)
    cbar.set_label("Relief-Höhe Z [mm]", color=PAL["ink"], fontsize=8.4)
    cbar.ax.tick_params(colors=PAL["ink"], labelsize=7.5)
    cbar.ax.yaxis.set_major_formatter(de_formatter(0))
    cbar.outline.set_linewidth(0.65)
    fig2.subplots_adjust(left=0.05, right=0.905, top=0.92, bottom=0.07, wspace=0.22, hspace=0.30)
    out2 = os.path.join(OUT_DIR, "vorschau_hoehenprofile_top.png")
    fig2.savefig(out2, dpi=300, facecolor="#FFFFFF", bbox_inches="tight", pad_inches=0.06)
    plt.close(fig2)
    print(f"Saved previews:\n  {out1}\n  {out2}")


def main() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)
    previews_only = "--previews-only" in sys.argv[1:]
    manifest_path = os.path.join(OUT_DIR, "models_manifest.json")
    manifest_by_file = {}
    if previews_only and os.path.exists(manifest_path):
        with open(manifest_path, encoding="utf-8") as fh:
            for item in json.load(fh):
                manifest_by_file[item["file"]] = item

    records = []
    manifest = []
    for spec in SPECS:
        xs, ys, Z, active, (X, Y), meta = sculpt_thermal_plaque(spec)
        out_stl = os.path.join(OUT_DIR, spec["filename"])
        if previews_only and spec["filename"] in manifest_by_file and os.path.exists(out_stl):
            stl_info = manifest_by_file[spec["filename"]]
        else:
            stl_info = build_watertight_stl(xs, ys, Z, active, out_stl)
            stl_info["title"] = spec["title"]
            stl_info["meta"] = meta
            print(
                f"[OK] {stl_info['file']:40s} | tris={stl_info['triangles']:,} | "
                f"vol={stl_info['volume_cm3']} cm3 (~{stl_info['est_pla_g']} g PLA) | "
                f"bounds={stl_info['bounds_mm']} | watertight={stl_info['watertight']}"
            )
        records.append({"spec": spec, "X": X, "Y": Y, "Z": Z, "active": active, "meta": meta, "stl_info": stl_info})
        manifest.append(stl_info)

    if not previews_only or not os.path.exists(manifest_path):
        with open(manifest_path, "w", encoding="utf-8") as fh:
            json.dump(manifest, fh, indent=2, ensure_ascii=False)

    render_previews(records)


if __name__ == "__main__":
    main()
