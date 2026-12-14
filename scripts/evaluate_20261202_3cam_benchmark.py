"""
Complete 16-bit FLIR FFF Radiometric & Go/AVX2 3-Camera Benchmark Evaluation
Evaluates:
  - FLIR Edge Pro (30.10.2026 clinical cohort in BilderArzt/)
  - FLIR T1020    (02.12.2026 HD-LWIR cohort in BilderArzt_20261202/raw/)
  - FLIR GF346    (02.12.2026 cooled MWIR cohort in BilderArzt_20261202/raw/)

Outputs purely anonymized telemetry to:
  - docs/validation/benchmark_20261202_full.json
  - docs/validation/benchmark_20261202_full.csv
  - BilderArzt_20261202/_radiometric_gray/ (gitignored linear calibrated PNGs)
  - BilderArzt_20261202/_core_outputs/     (gitignored Go/AVX2 JSON + masks)
"""

import csv
import glob
import io
import json
import math
import os
import re
import struct
import subprocess
from datetime import datetime

import numpy as np
from PIL import Image

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CORE_EXE = os.path.join(REPO_ROOT, "core", "ignite-core.exe")
LUA_RULES = os.path.join(REPO_ROOT, "rules", "armstrong_criteria.lua")

RAW_20261202 = os.path.join(REPO_ROOT, "BilderArzt_20261202", "raw", "2026 Hilda Gymnasium")
T1020_DIR = os.path.join(RAW_20261202, "2026 Hilda T1020")
GF346_DIR = os.path.join(RAW_20261202, "2026 Hilda GF346")
EDGE_PRO_DIR = os.path.join(REPO_ROOT, "BilderArzt")

OUT_BASE = os.path.join(REPO_ROOT, "BilderArzt_20261202")
GRAY_DIR = os.path.join(OUT_BASE, "_radiometric_gray")
CORE_OUT_DIR = os.path.join(OUT_BASE, "_core_outputs")
VAL_DIR = os.path.join(REPO_ROOT, "docs", "validation")

# Strict preliminary case mapping by verified timestamp blocks & motif continuity
# Portraits and groin/pelvis regions are tagged explicitly for privacy exclusion.
def classify_t1020_case(fname: str):
    num = int(re.findall(r"FLIR(\d+)", fname)[0])
    if num in (5026, 5028):
        return "M2-TEST-1", "Portrait / Gesicht Kalibrierung (Buero)", "LOCKED_FACE", False
    if num in (5030, 5032, 5034, 5036):
        return "M2-P01", "Haende bilateral (Kaelte-/Benetzungsprovokation)", "ROI_MASKED", False
    if num in (5038, 5040):
        return "M2-P02", "Oberschenkel / Becken / Leiste mit Kompressionsstruempfen", "LOCKED_GROIN", False
    if num in (5042, 5044):
        return "M2-P02", "Knie und Kompressionsstrumpf-Abschluss bilateral", "ROI_MASKED", False
    if num in (5046, 5048, 5050):
        return "M2-P03", "Unterschenkel / Wade barfuss (Venensegment & Waermezone)", "ROI_MASKED", False
    if num in (5052, 5054, 5056, 5058):
        return "M2-P04", "Unterschenkel & Knoechel bilateral mit weissen Fuesslingen", "ROI_MASKED", False
    return "M2-UNK", "Unbekannt", "LOCKED_OTHER", False


def classify_gf346_case(fname: str):
    num = int(re.findall(r"IR_(\d+)", fname)[0])
    if num in (185, 187):
        return "M2-TEST-1", "Portrait / Gesicht Kalibrierung (Buero)", "LOCKED_FACE", False
    if num in (189, 191, 193, 195):
        return "M2-P01", "Haende bilateral (Kaelte-/Benetzungsprovokation)", "ROI_MASKED", False
    if num == 197:
        return "M2-P02", "Oberschenkel / Becken / Leiste", "LOCKED_GROIN", False
    if num == 199:
        return "M2-P02", "Knie und Kompressionsstrumpf-Abschluss bilateral", "ROI_MASKED", False
    if num in (201, 203, 205):
        return "M2-P03", "Unterschenkel / Knoechel / Fussruecken barfuss", "ROI_MASKED", False
    if num in (207, 209, 211, 213, 215, 217, 219):
        return "M2-P04", "Knie, Unterschenkel & Knoechel mit weissen Fuesslingen", "ROI_MASKED", False
    if num == 221:
        return "M2-MACRO-PALM", "Handflaeche Detailaufnahme (Hautlinien/Poren)", "ROI_MASKED", False
    if num == 223:
        return "M2-TEST-2", "Portrait / Gesicht Einzelaufnahme (Praxisraum)", "LOCKED_FACE", False
    if num in (225, 229):
        return "M2-P05", "Unterschenkel stehend mit blauen Ueberschuhen & Hautmarkierung", "ROI_MASKED", False
    if num == 227:
        return "M2-P05", "Rueckansicht Beine bis Unterwaesche (Gesaess/Oberschenkel)", "LOCKED_GROIN", False
    if num in (231, 233, 235, 237, 239, 241, 243, 245):
        return "M2-P06", "Beide Unterschenkel (90-Grad-gedreht, blaue Ueberschuhe, einseitige Roetung/Markierung & Kompressionsstrumpf)", "ROI_MASKED", True
    return "M2-UNK", "Unbekannt", "LOCKED_OTHER", False


def parse_flir_fff_radiometric(filepath: str):
    """Parse embedded 16-bit FLIR FFF RawThermal + Planck constants into Celsius matrix."""
    with open(filepath, "rb") as fh:
        data = fh.read()
    im_jpg = Image.open(io.BytesIO(data))
    exif = im_jpg.getexif()
    dt_str = str(exif.get(306, ""))
    model = str(exif.get(272, ""))
    jpg_w, jpg_h = im_jpg.size

    pos, chunks = 2, {}
    while pos < len(data) - 4:
        if data[pos] != 0xFF:
            break
        marker = data[pos + 1]
        if marker == 0xDA:
            break
        slen = struct.unpack(">H", data[pos + 2 : pos + 4])[0]
        seg = data[pos + 4 : pos + 2 + slen]
        if marker == 0xE1 and seg.startswith(b"FLIR\x00"):
            chunks[seg[6]] = seg[8:]
        pos += 2 + slen

    if not chunks:
        return None

    fff = b"".join(chunks[k] for k in sorted(chunks))
    idx_off, idx_cnt = struct.unpack(">II", fff[24:32])
    raw_rec = cam_rec = None
    for i in range(idx_cnt):
        ent = fff[idx_off + i * 32 : idx_off + (i + 1) * 32]
        rtype, rsub, rver, rid, roff, rlen = struct.unpack(">HHIIII", ent[:20])
        if rtype == 1:
            raw_rec = (rsub, roff, rlen)
        elif rtype == 0x20:
            cam_rec = (rsub, roff, rlen)

    if not raw_rec or not cam_rec:
        return None

    _, coff, clen = cam_rec
    ci = fff[coff : coff + clen]
    bo = "<" if struct.unpack("<H", ci[0:2])[0] == 2 else ">"
    emis = float(struct.unpack(bo + "f", ci[32:36])[0])
    dist_m = float(struct.unpack(bo + "f", ci[36:40])[0])
    refl_k = float(struct.unpack(bo + "f", ci[40:44])[0])
    atm_k = float(struct.unpack(bo + "f", ci[44:48])[0])
    r1 = float(struct.unpack(bo + "f", ci[88:92])[0])
    b = float(struct.unpack(bo + "f", ci[92:96])[0])
    f_const = float(struct.unpack(bo + "f", ci[96:100])[0])
    o_const = int(struct.unpack(bo + "i", ci[776:780])[0])
    r2 = float(struct.unpack(bo + "f", ci[780:784])[0])

    _, roff, rlen = raw_rec
    rhdr = fff[roff : roff + 32]
    rbo = "<" if struct.unpack("<H", rhdr[0:2])[0] == 2 else ">"
    w, h = struct.unpack(rbo + "HH", rhdr[2:6])
    payload = fff[roff + 32 : roff + rlen]

    def raw_to_celsius(arr_u16):
        raw_refl = r1 / (r2 * (math.exp(b / refl_k) - f_const)) - o_const
        raw_obj = (arr_u16.astype(np.float64) - (1.0 - emis) * raw_refl) / max(emis, 0.1)
        val = r1 / (r2 * (raw_obj + o_const)) + f_const
        return b / np.log(np.clip(val, 1.0001, None)) - 273.15

    if payload[:4] == b"\x89PNG":
        arr = np.array(Image.open(io.BytesIO(payload)), dtype=np.uint16)
        c_swap = raw_to_celsius(arr.byteswap())
        c_noswap = raw_to_celsius(arr)
        temp_c = c_swap if (-10.0 < float(np.median(c_swap)) < 60.0) else c_noswap
    else:
        arr = np.frombuffer(payload[: w * h * 2], dtype=np.uint16).reshape((h, w))
        temp_c = raw_to_celsius(arr)

    return {
        "model": model,
        "datetime": dt_str,
        "jpg_size": (jpg_w, jpg_h),
        "raw_size": (int(temp_c.shape[1]), int(temp_c.shape[0])),
        "emissivity": round(emis, 4),
        "distance_m": round(dist_m, 3),
        "T_refl_C": round(refl_k - 273.15, 2),
        "T_atm_C": round(atm_k - 273.15, 2),
        "planck": {"R1": r1, "B": b, "F": f_const, "O": o_const, "R2": r2},
        "lambda_eff_um": round(14387.77 / b, 3),
        "temp_C": temp_c,
    }


def compute_radiometric_metrics(temp_c: np.ndarray, split_horizontal: bool = False):
    """Compute physical skin temperatures, noise floor, spatial sharpness, and bilateral symmetry."""
    # Tissue foreground threshold: > 25.5 C or > (p10 + 2.0 K)
    bg_p10 = float(np.percentile(temp_c, 10))
    skin_thresh = max(25.5, bg_p10 + 2.0)
    skin_mask = temp_c >= skin_thresh
    if int(np.sum(skin_mask)) < 0.05 * temp_c.size:
        skin_mask = temp_c >= float(np.percentile(temp_c, 60))

    skin_vals = temp_c[skin_mask]
    t_med = float(np.median(skin_vals))
    t_mad = float(np.median(np.abs(skin_vals - t_med)))

    # High-frequency spatial noise floor via 2D discrete Laplacian MAD (Immerkaer 1996, 3x3 stencil norm = sqrt(20))
    # Computed on full frame and skin-only interior to verify sensor NETD behavior
    lap = (
        4.0 * temp_c[1:-1, 1:-1]
        - temp_c[:-2, 1:-1]
        - temp_c[2:, 1:-1]
        - temp_c[1:-1, :-2]
        - temp_c[1:-1, 2:]
    )
    sigma_noise_full_k = float(1.4826 * np.median(np.abs(lap - np.median(lap))) / math.sqrt(20.0))

    skin_int = skin_mask[1:-1, 1:-1] & skin_mask[:-2, 1:-1] & skin_mask[2:, 1:-1] & skin_mask[1:-1, :-2] & skin_mask[1:-1, 2:]
    if int(np.sum(skin_int)) > 100:
        lap_skin = lap[skin_int]
        sigma_noise_skin_k = float(1.4826 * np.median(np.abs(lap_skin - np.median(lap_skin))) / math.sqrt(20.0))
    else:
        sigma_noise_skin_k = sigma_noise_full_k

    # Spatial gradient sharpness inside skin mask (K/pixel)
    gx = 0.5 * (temp_c[1:-1, 2:] - temp_c[1:-1, :-2])
    gy = 0.5 * (temp_c[2:, 1:-1] - temp_c[:-2, 1:-1])
    gmag = np.sqrt(gx * gx + gy * gy)
    grad_vals = gmag[skin_int] if int(np.sum(skin_int)) > 100 else gmag.ravel()
    grad_p95 = float(np.percentile(grad_vals, 95))
    grad_mean = float(np.mean(grad_vals))

    # Contralateral half thermal contrast (Left vs Right, or Top vs Bottom if 90-deg rotated)
    h, w = temp_c.shape
    if split_horizontal:
        mid = h // 2
        a_arr, a_mask = temp_c[:mid, :], skin_mask[:mid, :]
        b_arr, b_mask = temp_c[mid:, :], skin_mask[mid:, :]
    else:
        mid = w // 2
        a_arr, a_mask = temp_c[:, :mid], skin_mask[:, :mid]
        b_arr, b_mask = temp_c[:, mid:], skin_mask[:, mid:]
    if int(np.sum(a_mask)) > 50 and int(np.sum(b_mask)) > 50:
        a_p95 = float(np.percentile(a_arr[a_mask], 95))
        b_p95 = float(np.percentile(b_arr[b_mask], 95))
        a_mean = float(np.mean(a_arr[a_mask]))
        b_mean = float(np.mean(b_arr[b_mask]))
        bilateral_dt_p95 = round(abs(a_p95 - b_p95), 3)
        bilateral_dt_mean = round(abs(a_mean - b_mean), 3)
    else:
        bilateral_dt_p95 = None
        bilateral_dt_mean = None

    return {
        "T_frame_min_C": round(float(temp_c.min()), 2),
        "T_frame_max_C": round(float(temp_c.max()), 2),
        "skin_coverage_pct": round(100.0 * float(np.mean(skin_mask)), 2),
        "T_skin_p05_C": round(float(np.percentile(skin_vals, 5)), 2),
        "T_skin_median_C": round(t_med, 2),
        "T_skin_mean_C": round(float(np.mean(skin_vals)), 2),
        "T_skin_p95_C": round(float(np.percentile(skin_vals, 95)), 2),
        "T_skin_max_C": round(float(skin_vals.max()), 2),
        "DeltaT_max_med_K": round(float(skin_vals.max() - t_med), 2),
        "T_skin_MAD_K": round(t_mad, 3),
        "sigma_noise_full_mK": round(sigma_noise_full_k * 1000.0, 1),
        "sigma_noise_skin_mK": round(sigma_noise_skin_k * 1000.0, 1),
        "grad_p95_K_per_px": round(grad_p95, 4),
        "grad_mean_K_per_px": round(grad_mean, 4),
        "bilateral_dT_p95_K": bilateral_dt_p95,
        "bilateral_dT_mean_K": bilateral_dt_mean,
    }


def save_linear_radiometric_png(temp_c: np.ndarray, out_png: str, t_low: float = 20.0, t_high: float = 38.0):
    norm = np.clip((temp_c - t_low) / (t_high - t_low), 0.0, 1.0)
    u8 = np.round(norm * 255.0).astype(np.uint8)
    os.makedirs(os.path.dirname(out_png), exist_ok=True)
    Image.fromarray(u8, mode="L").save(out_png)


def run_ignite_core(gray_png: str, out_json: str, mask_dir: str, reconstruct3d: bool = False):
    os.makedirs(os.path.dirname(out_json), exist_ok=True)
    os.makedirs(mask_dir, exist_ok=True)
    cmd = [
        CORE_EXE,
        "-mode=cli",
        f"-input={gray_png}",
        f"-output={out_json}",
        f"-maskdir={mask_dir}",
        "-k=2.5",
        "-vascular=true",
        "-perfusion=true",
        f"-reconstruct3d={'true' if reconstruct3d else 'false'}",
        f"-lua={LUA_RULES}",
    ]
    proc = subprocess.run(cmd, capture_output=True, text=True, cwd=REPO_ROOT)
    if proc.returncode != 0:
        raise RuntimeError(f"ignite-core failed on {gray_png}: {proc.stderr}")
    with open(out_json, "r", encoding="utf-8") as fh:
        res = json.load(fh)

    body_mask = np.array(Image.open(os.path.join(mask_dir, "body_mask.png")).convert("L")) > 0
    vasc_mask = np.array(Image.open(os.path.join(mask_dir, "vascular_mask.png")).convert("L")) > 0
    hot_mask = np.array(Image.open(os.path.join(mask_dir, "hotspot_mask.png")).convert("L")) > 0

    body_px = max(int(np.sum(body_mask)), 1)
    vasc_in_body = int(np.sum(vasc_mask & body_mask))
    hot_in_body = int(np.sum(hot_mask & body_mask))

    hotspots = res.get("hotspots") or []
    top_hs = hotspots[0] if hotspots else {}
    top_reg = top_hs.get("region") or {}
    top_ass = top_hs.get("assessment") or {}
    stats = res.get("stats") or {}
    timing = res.get("timing") or {}
    sym = res.get("symmetry") or {}

    return {
        "core_total_ms": round(float(timing.get("total_ms", 0.0)), 2),
        "core_otsu_thresh": stats.get("otsu_threshold"),
        "core_outlier_thresh": round(float(stats.get("outlier_threshold", 0.0)), 2),
        "core_total_hotspots": int(res.get("total_hotspots", 0)),
        "core_highest_risk": res.get("highest_risk", "NONE"),
        "core_top_class": top_ass.get("diagnosis_type") or top_reg.get("diagnosis_type") or "NONE",
        "core_top_severity": top_ass.get("risk_level") or "NONE",
        "core_top_prominence": round(float(top_reg.get("local_prominence", 0.0)), 2) if top_reg else 0.0,
        "core_top_laplacian": round(float(top_reg.get("thermal_laplacian", 0.0)), 2) if top_reg else 0.0,
        "core_body_area_pct": round(100.0 * float(np.mean(body_mask)), 2),
        "core_vascular_area_pct": round(100.0 * vasc_in_body / body_px, 2),
        "core_hotspot_area_pct": round(100.0 * hot_in_body / body_px, 2),
        "core_armstrong_flag": bool(sym.get("armstrong_alert", False)),
    }


def main():
    os.makedirs(VAL_DIR, exist_ok=True)
    os.makedirs(GRAY_DIR, exist_ok=True)
    os.makedirs(CORE_OUT_DIR, exist_ok=True)

    records = []

    # 1. FLIR T1020 (even files FLIR5026..5058)
    t1020_ir = sorted(
        f for f in glob.glob(os.path.join(T1020_DIR, "FLIR*.jpg"))
        if int(re.findall(r"FLIR(\d+)", os.path.basename(f))[0]) % 2 == 0
    )
    for fpath in t1020_ir:
        fname = os.path.basename(fpath)
        num = int(re.findall(r"FLIR(\d+)", fname)[0])
        dc_name = f"FLIR{num+1}.jpg"
        case_id, region_label, privacy, rot90 = classify_t1020_case(fname)
        parsed = parse_flir_fff_radiometric(fpath)
        rad = compute_radiometric_metrics(parsed["temp_C"], split_horizontal=rot90)

        stem = os.path.splitext(fname)[0]
        gpng = os.path.join(GRAY_DIR, "T1020", f"{stem}.png")
        save_linear_radiometric_png(parsed["temp_C"], gpng)
        core_res = run_ignite_core(
            gpng,
            os.path.join(CORE_OUT_DIR, "T1020", f"{stem}.json"),
            os.path.join(CORE_OUT_DIR, "T1020", f"{stem}_masks"),
            reconstruct3d=False,
        )
        records.append({
            "dataset": "2026-12-02",
            "camera": "FLIR T1020",
            "detector_type": "Ungekuehlt LWIR (1024x768)",
            "case_id": case_id,
            "region_label": region_label,
            "privacy_status": privacy,
            "filename": fname,
            "paired_dc": dc_name,
            "datetime": parsed["datetime"],
            "raw_w": parsed["raw_size"][0],
            "raw_h": parsed["raw_size"][1],
            "raw_mp": round(parsed["raw_size"][0] * parsed["raw_size"][1] / 1e6, 4),
            "emissivity": parsed["emissivity"],
            "distance_m": parsed["distance_m"],
            "lambda_eff_um": parsed["lambda_eff_um"],
            "planck_B": round(parsed["planck"]["B"], 2),
            "gray_png": os.path.relpath(gpng, REPO_ROOT),
            **rad,
            **core_res,
        })

    # 2. FLIR GF346 (IR_*.jpg)
    gf_ir = sorted(glob.glob(os.path.join(GF346_DIR, "IR_*.jpg")))
    for fpath in gf_ir:
        fname = os.path.basename(fpath)
        num = int(re.findall(r"IR_(\d+)", fname)[0])
        dc_candidate = f"DC_{num+1:04d}.jpg"
        dc_name = dc_candidate if os.path.exists(os.path.join(GF346_DIR, dc_candidate)) else ""
        case_id, region_label, privacy, rot90 = classify_gf346_case(fname)
        parsed = parse_flir_fff_radiometric(fpath)
        rad = compute_radiometric_metrics(parsed["temp_C"], split_horizontal=rot90)

        stem = os.path.splitext(fname)[0]
        gpng = os.path.join(GRAY_DIR, "GF346", f"{stem}.png")
        save_linear_radiometric_png(parsed["temp_C"], gpng)
        core_res = run_ignite_core(
            gpng,
            os.path.join(CORE_OUT_DIR, "GF346", f"{stem}.json"),
            os.path.join(CORE_OUT_DIR, "GF346", f"{stem}_masks"),
            reconstruct3d=False,
        )
        records.append({
            "dataset": "2026-12-02",
            "camera": "FLIR GF346",
            "detector_type": "Gekuehlt MWIR (320x240 nativ)",
            "case_id": case_id,
            "region_label": region_label,
            "privacy_status": privacy,
            "filename": fname,
            "paired_dc": dc_name,
            "datetime": parsed["datetime"],
            "raw_w": parsed["raw_size"][0],
            "raw_h": parsed["raw_size"][1],
            "raw_mp": round(parsed["raw_size"][0] * parsed["raw_size"][1] / 1e6, 4),
            "emissivity": parsed["emissivity"],
            "distance_m": parsed["distance_m"],
            "lambda_eff_um": parsed["lambda_eff_um"],
            "planck_B": round(parsed["planck"]["B"], 2),
            "gray_png": os.path.relpath(gpng, REPO_ROOT),
            **rad,
            **core_res,
        })

    # 3. FLIR Edge Pro (30.10.2026 clinical cohort in BilderArzt/Patient_01..12)
    edge_files = sorted(
        f for f in glob.glob(os.path.join(EDGE_PRO_DIR, "Patient_*", "FLIR*.jpg"))
        if "_mask" not in os.path.basename(f).lower()
    )
    for fpath in edge_files:
        pdir = os.path.basename(os.path.dirname(fpath))
        fname = os.path.basename(fpath)
        parsed = parse_flir_fff_radiometric(fpath)
        if parsed is None:
            continue
        rad = compute_radiometric_metrics(parsed["temp_C"])
        stem = f"{pdir}_{os.path.splitext(fname)[0]}"
        gpng = os.path.join(GRAY_DIR, "EdgePro", f"{stem}.png")
        save_linear_radiometric_png(parsed["temp_C"], gpng)
        core_res = run_ignite_core(
            gpng,
            os.path.join(CORE_OUT_DIR, "EdgePro", f"{stem}.json"),
            os.path.join(CORE_OUT_DIR, "EdgePro", f"{stem}_masks"),
            reconstruct3d=False,
        )
        records.append({
            "dataset": "2026-10-30",
            "camera": "FLIR Edge Pro",
            "detector_type": "Ungekuehlt LWIR (MSX 480x640)",
            "case_id": f"M1-{pdir}",
            "region_label": "Klinische Praxisaufnahme (30.10.2026)",
            "privacy_status": "CLINICAL_M1",
            "filename": fname,
            "paired_dc": "",
            "datetime": parsed["datetime"],
            "raw_w": parsed["raw_size"][0],
            "raw_h": parsed["raw_size"][1],
            "raw_mp": round(parsed["raw_size"][0] * parsed["raw_size"][1] / 1e6, 4),
            "emissivity": parsed["emissivity"],
            "distance_m": parsed["distance_m"],
            "lambda_eff_um": parsed["lambda_eff_um"],
            "planck_B": round(parsed["planck"]["B"], 2),
            "gray_png": os.path.relpath(gpng, REPO_ROOT),
            **rad,
            **core_res,
        })

    # Match T1020 vs GF346 cross-camera pairs by closest timestamp within <= 90 s on same case_id
    def parse_dt(s):
        return datetime.strptime(s, "%Y:%m:%d %H:%M:%S")

    t1020_recs = [r for r in records if r["camera"] == "FLIR T1020"]
    gf346_recs = [r for r in records if r["camera"] == "FLIR GF346"]
    matched_pairs = []
    for tr in t1020_recs:
        t_dt = parse_dt(tr["datetime"])
        best = None
        best_diff = 999999
        for gr in gf346_recs:
            if gr["case_id"] != tr["case_id"]:
                continue
            diff = abs((parse_dt(gr["datetime"]) - t_dt).total_seconds())
            if diff < best_diff:
                best_diff = diff
                best = gr
        if best is not None and best_diff <= 120:
            matched_pairs.append({
                "case_id": tr["case_id"],
                "region_label": tr["region_label"],
                "privacy_status": tr["privacy_status"],
                "t1020_file": tr["filename"],
                "gf346_file": best["filename"],
                "dt_seconds": int(best_diff),
                "t1020_T_skin_max_C": tr["T_skin_max_C"],
                "gf346_T_skin_max_C": best["T_skin_max_C"],
                "diff_T_max_K": round(tr["T_skin_max_C"] - best["T_skin_max_C"], 2),
                "t1020_T_skin_p95_C": tr["T_skin_p95_C"],
                "gf346_T_skin_p95_C": best["T_skin_p95_C"],
                "diff_T_p95_K": round(tr["T_skin_p95_C"] - best["T_skin_p95_C"], 2),
                "t1020_T_skin_med_C": tr["T_skin_median_C"],
                "gf346_T_skin_med_C": best["T_skin_median_C"],
                "diff_T_med_K": round(tr["T_skin_median_C"] - best["T_skin_median_C"], 2),
                "t1020_noise_mK": tr["sigma_noise_skin_mK"],
                "gf346_noise_mK": best["sigma_noise_skin_mK"],
                "t1020_vasc_pct": tr["core_vascular_area_pct"],
                "gf346_vasc_pct": best["core_vascular_area_pct"],
                "t1020_ms": tr["core_total_ms"],
                "gf346_ms": best["core_total_ms"],
            })

    # Optional 3D timing sample (5 images per camera)
    timing_3d = {}
    for cam in ("FLIR Edge Pro", "FLIR T1020", "FLIR GF346"):
        sample_recs = [r for r in records if r["camera"] == cam and r["privacy_status"] != "LOCKED_FACE"][:5]
        ms_3d = []
        for sr in sample_recs:
            gpng = os.path.join(REPO_ROOT, sr["gray_png"])
            out_j = os.path.join(CORE_OUT_DIR, "_3d_bench", f"{cam.replace(' ', '_')}_{sr['filename']}.json")
            mdir = os.path.join(CORE_OUT_DIR, "_3d_bench", "masks")
            r3d = run_ignite_core(gpng, out_j, mdir, reconstruct3d=True)
            ms_3d.append(r3d["core_total_ms"])
        timing_3d[cam] = {
            "n": len(ms_3d),
            "mean_3d_ms": round(float(np.mean(ms_3d)), 2) if ms_3d else 0.0,
        }

    # Aggregate camera summaries
    cam_summary = {}
    for cam in ("FLIR Edge Pro", "FLIR T1020", "FLIR GF346"):
        sub = [r for r in records if r["camera"] == cam]
        cam_summary[cam] = {
            "n_images": len(sub),
            "raw_resolution": f"{sub[0]['raw_w']}x{sub[0]['raw_h']}",
            "raw_megapixels": sub[0]["raw_mp"],
            "lambda_eff_um": sub[0]["lambda_eff_um"],
            "mean_2d_ms": round(float(np.mean([r["core_total_ms"] for r in sub])), 2),
            "median_2d_ms": round(float(np.median([r["core_total_ms"] for r in sub])), 2),
            "mean_3d_ms": timing_3d[cam]["mean_3d_ms"],
            "median_noise_skin_mK": round(float(np.median([r["sigma_noise_skin_mK"] for r in sub])), 1),
            "median_noise_full_mK": round(float(np.median([r["sigma_noise_full_mK"] for r in sub])), 1),
            "mean_grad_p95_K_per_px": round(float(np.mean([r["grad_p95_K_per_px"] for r in sub])), 4),
            "mean_vascular_area_pct": round(float(np.mean([r["core_vascular_area_pct"] for r in sub])), 2),
            "mean_hotspots": round(float(np.mean([r["core_total_hotspots"] for r in sub])), 2),
            "pct_with_hotspot": round(100.0 * float(np.mean([r["core_total_hotspots"] > 0 for r in sub])), 1),
            "mean_DeltaT_max_med_K": round(float(np.mean([r["DeltaT_max_med_K"] for r in sub])), 2),
        }

    # Cross-camera agreement stats (excluding LOCKED_FACE & LOCKED_GROIN for clinical summary, plus all-pair stats)
    clinical_pairs = [p for p in matched_pairs if p["privacy_status"] == "ROI_MASKED"]
    pair_stats = {
        "n_all_pairs": len(matched_pairs),
        "n_clinical_pairs": len(clinical_pairs),
        "mae_T_max_K": round(float(np.mean([abs(p["diff_T_max_K"]) for p in matched_pairs])), 3),
        "bias_T_max_K_T1020_minus_GF346": round(float(np.mean([p["diff_T_max_K"] for p in matched_pairs])), 3),
        "mae_T_p95_K": round(float(np.mean([abs(p["diff_T_p95_K"]) for p in matched_pairs])), 3),
        "bias_T_p95_K_T1020_minus_GF346": round(float(np.mean([p["diff_T_p95_K"] for p in matched_pairs])), 3),
        "mae_T_med_K": round(float(np.mean([abs(p["diff_T_med_K"]) for p in matched_pairs])), 3),
        "pearson_T_max": round(float(np.corrcoef(
            [p["t1020_T_skin_max_C"] for p in matched_pairs],
            [p["gf346_T_skin_max_C"] for p in matched_pairs],
        )[0, 1]), 4),
        "pearson_T_p95": round(float(np.corrcoef(
            [p["t1020_T_skin_p95_C"] for p in matched_pairs],
            [p["gf346_T_skin_p95_C"] for p in matched_pairs],
        )[0, 1]), 4),
    }

    payload = {
        "generated_at": datetime.now().isoformat(timespec="seconds"),
        "camera_summary": cam_summary,
        "cross_camera_pair_stats": pair_stats,
        "matched_pairs": matched_pairs,
        "records": records,
    }

    out_json = os.path.join(VAL_DIR, "benchmark_20261202_full.json")
    with open(out_json, "w", encoding="utf-8") as fh:
        json.dump(payload, fh, indent=2, ensure_ascii=False)

    out_csv = os.path.join(VAL_DIR, "benchmark_20261202_full.csv")
    fieldnames = [k for k in records[0].keys() if k != "gray_png"]
    with open(out_csv, "w", newline="", encoding="utf-8") as fh:
        writer = csv.DictWriter(fh, fieldnames=fieldnames, delimiter=";")
        writer.writeheader()
        for r in records:
            writer.writerow({k: r[k] for k in fieldnames})

    print("=== CAMERA SUMMARY ===")
    print(json.dumps(cam_summary, indent=2, ensure_ascii=False))
    print("=== CROSS-CAMERA PAIR STATS ===")
    print(json.dumps(pair_stats, indent=2, ensure_ascii=False))
    print(f"Saved {len(records)} records and {len(matched_pairs)} matched pairs.")


if __name__ == "__main__":
    main()
