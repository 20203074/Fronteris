#!/usr/bin/env python3
"""Build F1 (base vs v1 vs v2 design comparison sheet) and F6 (v1 vs v2 2x2 in-game compare sheet)
plus full 30-frame v1 vs v2 design match summary JSON for fire_elementalist_polish."""

from __future__ import annotations

import glob
import json
import os
import sys
import numpy as np
from PIL import Image, ImageDraw

sys.path.insert(0, r"d:\Fronteris\tools")
from run_comfy_class_batch import compute_design_match_metrics

BASE_PNG = r"d:\Fronteris\game\assets\sprites\classes\fire_elementalist\base.png"
V1_WIP = r"d:\Fronteris\art_src\wip\fire_elementalist\_v1_before_polish_backup\wip"
V2_WIP = r"d:\Fronteris\art_src\wip\fire_elementalist"
OUT_ROOT = r"d:\Fronteris\captures\class_fire_elementalist_polish"
STILLS = os.path.join(OUT_ROOT, "stills")


def make_checker(w: int, h: int, tile: int = 16) -> Image.Image:
    im = Image.new("RGB", (w, h), (34, 38, 50))
    dr = ImageDraw.Draw(im)
    for y in range(0, h, tile):
        for x in range(0, w, tile):
            if ((x // tile) + (y // tile)) % 2 == 0:
                dr.rectangle([(x, y), (x + tile - 1, y + tile - 1)], fill=(45, 50, 65))
    return im


def build_f1_design_sheet() -> dict[str, object]:
    keys = [("idle", 0), ("attack_1", 2), ("dash", 1), ("skill_q", 3)]
    cell = 256
    pad = 10
    lbl_w = 136
    hdr_h = 42
    ftr_h = 48

    cols = 1 + len(keys)  # BASE + 4 key frames
    rows = 2              # Row 0: v1 (before) | Row 1: v2 (polish)
    w = lbl_w + cols * (cell + pad) + pad
    h = hdr_h + rows * (cell + ftr_h + pad) + pad

    canvas = Image.new("RGB", (w, h), (16, 18, 26))
    dr = ImageDraw.Draw(canvas)
    dr.text((14, 13), "F1: fire_elementalist Design Consistency — base.png vs v1 (Before) vs v2 (Design-Locked Polish, 2x Nearest)", fill=(250, 224, 148))

    chk = make_checker(cell, cell)
    base_im = Image.open(BASE_PNG).convert("RGBA").resize((cell, cell), Image.Resampling.NEAREST)
    base_dm = compute_design_match_metrics(BASE_PNG, BASE_PNG)
    bb = base_dm["base_buckets"]

    row_defs = [
        ("v1 (Before)\nIP=0.69~0.74\nV only", V1_WIP, (235, 128, 120)),
        ("v2 (Polish)\nIP=0.83~0.87\nK+V C-pen", V2_WIP, (132, 240, 168)),
    ]

    for ri, (rtitle, root_dir, col_accent) in enumerate(row_defs):
        y0 = hdr_h + ri * (cell + ftr_h + pad)
        dr.rectangle([(pad, y0), (lbl_w - pad, y0 + cell)], fill=(26, 30, 42), outline=col_accent)
        dr.text((pad + 10, y0 + 24), rtitle, fill=col_accent)

        # Col 0: Anchor base.png
        bx = lbl_w
        canvas.paste(chk, (bx, y0))
        canvas.paste(base_im, (bx, y0), base_im)
        dr.rectangle([(bx, y0), (bx + cell - 1, y0 + cell - 1)], outline=(244, 198, 92))
        dr.line([(bx, y0 + 236), (bx + cell - 1, y0 + 236)], fill=(230, 180, 70))
        dr.text((bx + 6, y0 + 6), "BASE (base.png)", fill=(255, 240, 186))
        dr.text((bx + 4, y0 + cell + 6), f"H={base_dm['base_body_h']}px Anchor", fill=(240, 210, 130))
        dr.text((bx + 4, y0 + cell + 24), f"Blk:{bb['black_dark']}% Red:{bb['bright_red']}% Gld:{bb['orange_gold']}%", fill=(208, 216, 232))

        for ci, (anim, idx) in enumerate(keys, start=1):
            cx = lbl_w + ci * (cell + pad)
            fp = os.path.join(root_dir, anim, f"{anim}_{idx:02d}.png")
            dm = compute_design_match_metrics(BASE_PNG, fp)
            cb = dm["cand_buckets"]
            im = Image.open(fp).convert("RGBA").resize((cell, cell), Image.Resampling.NEAREST)
            canvas.paste(chk, (cx, y0))
            canvas.paste(im, (cx, y0), im)
            dr.rectangle([(cx, y0), (cx + cell - 1, y0 + cell - 1)], outline=col_accent)
            dr.line([(cx, y0 + 236), (cx + cell - 1, y0 + 236)], fill=(230, 180, 70))
            dr.text((cx + 6, y0 + 6), f"{anim}_{idx:02d}", fill=(255, 245, 210))
            dr.text((cx + 4, y0 + cell + 6), f"Cos:{dm['hist_cosine']:.3f} L1:{dm['hist_l1']:.2f} H:{dm['cand_body_h']}px", fill=col_accent)
            dr.text((cx + 4, y0 + cell + 24), f"Blk:{cb['black_dark']}% Red:{cb['bright_red']}% dBkt:{dm['bucket_mean_abs_diff_pp']:.1f}pp", fill=(208, 216, 232))

    os.makedirs(STILLS, exist_ok=True)
    out_f1 = os.path.join(STILLS, "F1_base_v1_v2_design_sheet.png")
    canvas.save(out_f1)
    print(f"[F1] Saved {out_f1} ({w}x{h})")

    # Compute full 30-frame v1 vs v2 averages for metrics.json
    def summarize_30f(root_dir: str) -> dict[str, object]:
        coss, l1s, dbkts, blks, reds, glds, hs = [], [], [], [], [], [], []
        for anim in ("idle", "walk", "attack_1", "dash", "skill_q"):
            for fp in sorted(glob.glob(os.path.join(root_dir, anim, f"{anim}_*.png"))):
                dm = compute_design_match_metrics(BASE_PNG, fp)
                coss.append(dm["hist_cosine"])
                l1s.append(dm["hist_l1"])
                dbkts.append(dm["bucket_mean_abs_diff_pp"])
                blks.append(dm["cand_buckets"]["black_dark"])
                reds.append(dm["cand_buckets"]["bright_red"])
                glds.append(dm["cand_buckets"]["orange_gold"])
                hs.append(dm["cand_body_h"])
        return {
            "frames": len(hs),
            "mean_hist_cosine": round(float(np.mean(coss)), 4),
            "mean_hist_l1": round(float(np.mean(l1s)), 4),
            "mean_bucket_diff_pp": round(float(np.mean(dbkts)), 2),
            "mean_black_dark_pct": round(float(np.mean(blks)), 1),
            "mean_bright_red_pct": round(float(np.mean(reds)), 1),
            "mean_orange_gold_pct": round(float(np.mean(glds)), 1),
            "body_h_min": int(min(hs)),
            "body_h_max": int(max(hs)),
            "body_h_spread_pct": round((max(hs) - min(hs)) / float(np.mean(hs)) * 100.0, 2),
        }

    return {
        "base": {"body_h": base_dm["base_body_h"], **bb},
        "v1_30f": summarize_30f(V1_WIP),
        "v2_30f": summarize_30f(V2_WIP),
    }


def build_f6_ingame_compare() -> None:
    p_v1_q = r"d:\Fronteris\captures\class_fire_elementalist\stills\S4_skill_q_action.png"
    p_v2_q = os.path.join(STILLS, "F4_skill_q_firestorm_and_clean_popups.png")
    p_v2_dummy = os.path.join(STILLS, "_tmp_f3a_dummy_stagger.png")
    p_v2_mon = os.path.join(STILLS, "_tmp_f3b_monster_stagger.png")

    for p in (p_v1_q, p_v2_q, p_v2_dummy, p_v2_mon):
        if not os.path.exists(p):
            raise FileNotFoundError(f"Missing F6 source still: {p}")

    pw, ph = 960, 540
    gap = 8
    hdr = 34
    w = pw * 2 + gap
    h = (ph + hdr) * 2 + gap
    canvas = Image.new("RGB", (w, h), (16, 18, 26))
    dr = ImageDraw.Draw(canvas)

    panels = [
        (0, 0, p_v1_q, "v1 (Before): Q Cast — Outfit drifted to red skirt & giant top fire", (240, 134, 124)),
        (1, 0, p_v2_q, "v2 (Polish): Q Cast — base.png black/gold tunic + clean '100' popups + visual stagger", (134, 242, 170)),
        (0, 1, p_v2_dummy, "v2 Visual CC (Dummy): Tilt recoil + pale tint + golden orbiting pixel stars (0 '[경직]' text)", (252, 224, 136)),
        (1, 1, p_v2_mon, "v2 Visual CC (Plains Monster): Tilt recoil + tint + pixel stars + AI paused (0 '[경직]' text)", (252, 224, 136)),
    ]

    for col, row, pth, label, col_txt in panels:
        x0 = col * (pw + gap)
        y0 = row * (ph + hdr + gap)
        dr.rectangle([(x0, y0), (x0 + pw - 1, y0 + hdr - 1)], fill=(24, 28, 40))
        dr.text((x0 + 12, y0 + 10), label, fill=col_txt)
        im = Image.open(pth).convert("RGB").resize((pw, ph), Image.Resampling.LANCZOS)
        canvas.paste(im, (x0, y0 + hdr))

    out_f6 = os.path.join(STILLS, "F6_v1_vs_v2_ingame_compare.png")
    canvas.save(out_f6)
    print(f"[F6] Saved {out_f6} ({w}x{h})")

    # Remove helper temp splits once F6 is composed
    for tmp in (p_v2_dummy, p_v2_mon):
        if os.path.exists(tmp):
            os.remove(tmp)


if __name__ == "__main__":
    mode = sys.argv[1] if len(sys.argv) > 1 else "all"
    if mode in ("f1", "all"):
        stats = build_f1_design_sheet()
        with open(os.path.join(OUT_ROOT, "v1_vs_v2_design_stats.json"), "w", encoding="utf-8") as fh:
            json.dump(stats, fh, indent=2, ensure_ascii=False)
            fh.write("\n")
        print("[STATS]", json.dumps(stats, ensure_ascii=False))
    if mode in ("f6", "all"):
        build_f6_ingame_compare()
