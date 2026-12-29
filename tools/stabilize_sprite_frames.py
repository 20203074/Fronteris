#!/usr/bin/env python3
"""
Universal sprite frame stabilizer & Head-Lock tool for Fronteris SDXL animations.
Usage:
  python d:/Fronteris/tools/stabilize_sprite_frames.py --class flame_rogue
  python d:/Fronteris/tools/stabilize_sprite_frames.py --class paladin --anchor-frame 2

Features:
1) Automatic backup of raw 30 frames to art_src/wip/<class>/_raw_v1_backup/ (never overwrites existing backup).
2) Automatic cleanest idle anchor frame selection (--anchor-frame auto, or explicit int index).
3) Morphology-safe Head-Lock (idle & walk):
   - Extracts strict binary silhouette head mask above class-configured neck ratio band.
   - Clears ONLY a dilated 4px silhouette halo around the anchor head (never clips adjacent fox tails,
     staffs, bows, or floating fire spirits!), then stamps crisp anchor head pixels shifted by tracked (dx, dy)
     1-2px breathing/walk bob with strict binary alpha (0 or 255).
4) Optional paladin idle shield lock & micro-cleanup (disabled automatically for other classes).
5) Quantitative Boiling Reduction Report (JSON).
"""

from __future__ import annotations

import argparse
from collections import deque
import glob
import json
import os
import shutil
import sys
import numpy as np
from PIL import Image

REPO_ROOT = r"d:\Fronteris"
CONFIG_JSON = os.path.join(REPO_ROOT, "tools", "class_sprite_configs.json")


def find_connected_components(mask: np.ndarray) -> list[list[tuple[int, int]]]:
    h, w = mask.shape
    vis = np.zeros((h, w), dtype=bool)
    comps: list[list[tuple[int, int]]] = []
    for y in range(h):
        for x in range(w):
            if mask[y, x] and not vis[y, x]:
                q = deque([(y, x)])
                vis[y, x] = True
                comp = []
                while q:
                    cy, cx = q.popleft()
                    comp.append((cy, cx))
                    for dy in (-1, 0, 1):
                        for dx in (-1, 0, 1):
                            if dy == 0 and dx == 0:
                                continue
                            ny, nx = cy + dy, cx + dx
                            if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not vis[ny, nx]:
                                vis[ny, nx] = True
                                q.append((ny, nx))
                comps.append(comp)
    return comps


def remove_detached_specks(arr: np.ndarray, max_area: int = 16) -> tuple[np.ndarray, int]:
    out = arr.copy()
    a = out[:, :, 3] >= 128
    comps = find_connected_components(a)
    if len(comps) <= 1:
        return out, 0
    comps.sort(key=len, reverse=True)
    removed = 0
    for comp in comps[1:]:
        if len(comp) <= max_area:
            for cy, cx in comp:
                out[cy, cx] = (0, 0, 0, 0)
            removed += len(comp)
    return out, removed


def dilate_mask(mask: np.ndarray, radius: int = 4) -> np.ndarray:
    h, w = mask.shape
    out = mask.copy()
    for _ in range(radius):
        p = np.pad(out, 1, mode="constant", constant_values=False)
        out = (
            p[:-2, :-2] | p[:-2, 1:-1] | p[:-2, 2:]
            | p[1:-1, :-2] | p[1:-1, 1:-1] | p[1:-1, 2:]
            | p[2:, :-2] | p[2:, 1:-1] | p[2:, 2:]
        )
    return out


def detect_neck_row(
    arr: np.ndarray,
    ratio_min: float = 0.44,
    ratio_max: float = 0.58,
    ratio_prefer: float = 0.50,
) -> tuple[int, int, int, int, int]:
    a = arr[:, :, 3] >= 128
    ys, xs = np.where(a)
    x0, y0, x1, y1 = int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())
    sh = y1 - y0 + 1

    search_top = y0 + int(round(sh * ratio_min))
    search_bot = y0 + int(round(sh * ratio_max))
    best_y = y0 + int(round(sh * ratio_prefer))
    best_score = 1e9

    # Locate head horizontal center around upper-middle head band (excluding tall ears & far-right tails)
    head_band_top = y0 + int(round(sh * 0.24))
    head_band_bot = y0 + int(round(sh * ratio_prefer))
    sub = a[head_band_top : max(head_band_top + 1, head_band_bot), :]
    col_sums = sub.sum(axis=0)
    hcx = int(np.argmax(col_sums)) if col_sums.max() > 0 else (x0 + x1) // 2
    band_x0 = max(0, hcx - 16)
    band_x1 = min(arr.shape[1] - 1, hcx + 16)

    for y in range(search_top, search_bot + 1):
        row_a = a[y, band_x0 : band_x1 + 1]
        cnt = int(row_a.sum())
        dark_px = int((arr[y, band_x0 : band_x1 + 1, :3].max(axis=1)[row_a] <= 80).sum()) if cnt > 0 else 0
        score = cnt - dark_px * 0.45 + abs(y - (y0 + sh * ratio_prefer)) * 0.65
        if cnt > 4 and score < best_score:
            best_score = score
            best_y = y

    return x0, y0, x1, y1, best_y


def extract_anchor_head(
    anchor: np.ndarray,
    ratio_min: float = 0.44,
    ratio_max: float = 0.58,
    ratio_prefer: float = 0.50,
) -> tuple[np.ndarray, tuple[int, int, int, int], int]:
    h, w, _ = anchor.shape
    a = anchor[:, :, 3] >= 128
    x0, y0, x1, y1, y_neck = detect_neck_row(anchor, ratio_min, ratio_max, ratio_prefer)

    above = np.zeros((h, w), dtype=bool)
    above[y0 : y_neck + 1, :] = a[y0 : y_neck + 1, :]
    comps = find_connected_components(above)
    head_mask = np.zeros((h, w), dtype=bool)
    if comps:
        # Pick largest component centered near upper sprite center (ignores far-side tails/staff tips!)
        main_comp = max(comps, key=len)
        for cy, cx in main_comp:
            head_mask[cy, cx] = True

    hys, hxs = np.where(head_mask)
    bbox = (int(hxs.min()), int(hys.min()), int(hxs.max()), int(hys.max()))
    return head_mask, bbox, y_neck


def select_best_idle_anchor(idle_arrays: list[np.ndarray], base_png: str | None) -> int:
    """Automatically choose the cleanest idle anchor frame closest to median height & base.png silhouette."""
    heights = []
    areas = []
    for arr in idle_arrays:
        ys, _ = np.where(arr[:, :, 3] >= 128)
        heights.append(int(ys.max() - ys.min() + 1) if len(ys) else 0)
        areas.append(int(len(ys)))
    med_h = float(np.median(heights))
    med_a = float(np.median(areas))

    base_arr = None
    if base_png and os.path.exists(base_png):
        base_arr = np.array(Image.open(base_png).convert("RGBA"), dtype=np.uint8)

    best_i = 0
    best_score = 1e18
    for i, arr in enumerate(idle_arrays):
        score = abs(heights[i] - med_h) * 4.0 + abs(areas[i] - med_a) / 80.0
        if base_arr is not None:
            # Prefer frame whose upper half (head) overlaps nicely with base.png
            a1 = arr[:72, :, 3] >= 128
            a0 = base_arr[:72, :, 3] >= 128
            inter = int((a1 & a0).sum())
            union = max(1, int((a1 | a0).sum()))
            iou = inter / float(union)
            score -= iou * 20.0
        if score < best_score:
            best_score = score
            best_i = i
    return best_i


def track_head_offset(
    anchor: np.ndarray,
    anchor_head_mask: np.ndarray,
    anchor_bbox: tuple[int, int, int, int],
    target: np.ndarray,
    dx_range: tuple[int, int] = (-5, 5),
    dy_range: tuple[int, int] = (-4, 4),
) -> tuple[int, int]:
    hx0, hy0, hx1, hy1 = anchor_bbox
    hh = hy1 - hy0 + 1
    hw = hx1 - hx0 + 1

    cy0 = hy0 + int(round(hh * 0.36))
    cy1 = hy1 - 1
    cx0 = hx0 + int(round(hw * 0.14))
    cx1 = hx1 - int(round(hw * 0.14))

    tpl_mask = anchor_head_mask[cy0 : cy1 + 1, cx0 : cx1 + 1]
    a_rgb = anchor[cy0 : cy1 + 1, cx0 : cx1 + 1, :3].astype(np.float32)
    a_luma = 0.299 * a_rgb[:, :, 0] + 0.587 * a_rgb[:, :, 1] + 0.114 * a_rgb[:, :, 2]

    t_alpha = target[:, :, 3] >= 128
    t_rgb = target[:, :, :3].astype(np.float32)
    t_luma = 0.299 * t_rgb[:, :, 0] + 0.587 * t_rgb[:, :, 1] + 0.114 * t_rgb[:, :, 2]

    H, W = anchor.shape[:2]
    best_dx, best_dy = 0, 0
    best_cost = 1e18

    for dy in range(dy_range[0], dy_range[1] + 1):
        ty0, ty1 = cy0 + dy, cy1 + dy
        if ty0 < 0 or ty1 >= H:
            continue
        for dx in range(dx_range[0], dx_range[1] + 1):
            tx0, tx1 = cx0 + dx, cx1 + dx
            if tx0 < 0 or tx1 >= W:
                continue
            sub_luma = t_luma[ty0 : ty1 + 1, tx0 : tx1 + 1]
            sub_a = t_alpha[ty0 : ty1 + 1, tx0 : tx1 + 1]
            diff = np.abs(sub_luma - a_luma)
            luma_err = float(diff[tpl_mask].mean()) if tpl_mask.any() else 1e9
            alpha_mismatch = float((sub_a != tpl_mask).mean()) * 140.0
            cost = luma_err + alpha_mismatch + (abs(dx) * 0.35 + abs(dy) * 0.25)
            if cost < best_cost:
                best_cost = cost
                best_dx, best_dy = dx, dy

    return best_dx, best_dy


def apply_head_lock(
    target: np.ndarray,
    anchor: np.ndarray,
    anchor_head_mask: np.ndarray,
    anchor_bbox: tuple[int, int, int, int],
    y_neck: int,
    dx: int,
    dy: int,
) -> np.ndarray:
    """
    Morphology-safe Head-Lock:
    Clears ONLY pixels inside a 4px dilated silhouette halo of the shifted anchor head above y_neck + dy
    (so adjacent fox tails, staffs, bows, or floating spirits are NEVER clipped!), then stamps crisp anchor
    head pixels with strict binary alpha.
    """
    H, W, _ = target.shape
    out = target.copy()

    # Build shifted dilated clear mask strictly above neck line
    dilated = dilate_mask(anchor_head_mask, radius=4)
    dys, dxs = np.where(dilated)
    neck_limit = min(H - 1, y_neck + dy)
    for ay, ax in zip(dys, dxs):
        ny, nx = ay + dy, ax + dx
        if 0 <= ny <= neck_limit and 0 <= nx < W:
            out[ny, nx] = (0, 0, 0, 0)

    # Stamp crisp anchor head pixels
    hys, hxs = np.where(anchor_head_mask)
    for ay, ax in zip(hys, hxs):
        ny, nx = ay + dy, ax + dx
        if 0 <= ny < H and 0 <= nx < W:
            out[ny, nx, :3] = anchor[ay, ax, :3]
            out[ny, nx, 3] = 255

    # Clean tiny disconnected orphan stubs around neck/ear edge (<= 10px only, preserves floating petals/spirits > 10px)
    out, _ = remove_detached_specks(out, max_area=10)
    return out


def stabilize_idle_shield(target: np.ndarray, anchor: np.ndarray, dy: int, shield_box: tuple[int, int, int, int]) -> np.ndarray:
    H, W, _ = target.shape
    sx0, sy0, sx1, sy1 = shield_box
    out = target.copy()
    a_sub = anchor[sy0 : sy1 + 1, sx0 : sx1 + 1, 3] >= 128
    if not a_sub.any():
        return out
    cx0, cy0 = sx0, max(0, sy0 + dy - 1)
    cx1, cy1 = min(W - 1, sx1 + 3), min(H - 1, sy1 + dy + 2)
    out[cy0 : cy1 + 1, cx0 : cx1 + 1] = (0, 0, 0, 0)
    ys, xs = np.where(a_sub)
    for ry, rx in zip(ys, xs):
        ny, nx = sy0 + ry + dy, sx0 + rx
        if 0 <= ny < H and 0 <= nx < W:
            out[ny, nx, :3] = anchor[sy0 + ry, sx0 + rx, :3]
            out[ny, nx, 3] = 255
    return out


def paladin_micro_cleanup(anim_name: str, idx: int, arr: np.ndarray) -> np.ndarray:
    out = arr.copy()
    out, _ = remove_detached_specks(out, max_area=18)
    if anim_name == "walk" and idx == 0:
        for y in range(86, 108):
            for x in range(88, 106):
                if out[y, x, 3] >= 128:
                    r, g, b = int(out[y, x, 0]), int(out[y, x, 1]), int(out[y, x, 2])
                    if r > 195 and g > 195 and b > 195:
                        out[y, x, 1] = max(0, min(255, int(g * 0.90)))
                        out[y, x, 2] = max(0, min(255, int(b * 0.70)))
    if anim_name == "attack_1" and idx == 1:
        sub_a = out[:, :, 3] >= 128
        for y in range(66, 94):
            for x in range(104, 120):
                if sub_a[y, x]:
                    out[y, x] = (0, 0, 0, 0)
        out, _ = remove_detached_specks(out, max_area=18)
    if anim_name == "dash" and idx in (0, 2):
        for y in range(80, 110):
            for x in range(95, 118):
                if out[y, x, 3] >= 128:
                    r, g, b = int(out[y, x, 0]), int(out[y, x, 1]), int(out[y, x, 2])
                    if r > 210 and g > 210 and b > 210:
                        out[y, x, 0], out[y, x, 1], out[y, x, 2] = 178, 192, 216
    return out


def measure_head_boiling_pct(
    frames: list[np.ndarray],
    anchor: np.ndarray,
    anchor_head_mask: np.ndarray,
    anchor_bbox: tuple[int, int, int, int],
) -> dict[str, float]:
    if len(frames) < 2:
        return {"head_diff_pct": 0.0, "head_mean_rgb_delta": 0.0}
    H, W = anchor.shape[:2]
    offsets = [track_head_offset(anchor, anchor_head_mask, anchor_bbox, f) for f in frames]
    hys, hxs = np.where(anchor_head_mask)
    n_px = max(1, len(hys))
    changed_pcts = []
    rgb_deltas = []
    for i in range(len(frames) - 1):
        dx0, dy0 = offsets[i]
        dx1, dy1 = offsets[i + 1]
        changed = 0
        total_delta = 0.0
        for ay, ax in zip(hys, hxs):
            y0, x0 = min(H - 1, max(0, ay + dy0)), min(W - 1, max(0, ax + dx0))
            y1, x1 = min(H - 1, max(0, ay + dy1)), min(W - 1, max(0, ax + dx1))
            p0 = frames[i][y0, x0].astype(np.int32)
            p1 = frames[i + 1][y1, x1].astype(np.int32)
            d = float(np.abs(p0[:3] - p1[:3]).mean()) + (255.0 if (p0[3] >= 128) != (p1[3] >= 128) else 0.0)
            total_delta += d
            if d > 8.0:
                changed += 1
        changed_pcts.append(changed / float(n_px) * 100.0)
        rgb_deltas.append(total_delta / float(n_px))
    return {
        "head_diff_pct": round(float(np.mean(changed_pcts)), 2),
        "head_mean_rgb_delta": round(float(np.mean(rgb_deltas)), 2),
    }


def backup_raw_wip_frames(wip_dir: str) -> str:
    backup_dir = os.path.join(wip_dir, "_raw_v1_backup")
    if os.path.isdir(backup_dir):
        print(f"[stabilize] Backup already exists (preserved): {backup_dir}")
        return backup_dir
    os.makedirs(backup_dir, exist_ok=True)
    copied = 0
    for anim in ("idle", "walk", "attack_1", "dash", "skill_q"):
        src_d = os.path.join(wip_dir, anim)
        if not os.path.isdir(src_d):
            continue
        dst_d = os.path.join(backup_dir, anim)
        os.makedirs(dst_d, exist_ok=True)
        for fp in sorted(glob.glob(os.path.join(src_d, f"{anim}_*.png"))):
            shutil.copy2(fp, os.path.join(dst_d, os.path.basename(fp)))
            copied += 1
    print(f"[stabilize] Backed up {copied} raw frames -> {backup_dir}")
    return backup_dir


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Universal SDXL sprite stabilizer (auto backup + Head-Lock + cleanup).")
    p.add_argument("--class", dest="class_id", required=True, help="Class ID (e.g. flame_rogue, archer, fire_elementalist, priest, paladin)")
    p.add_argument("--wip-dir", default=None)
    p.add_argument("--anchor-frame", default="auto", help="Idle anchor index or 'auto' (default: auto)")
    p.add_argument("--anims", default="idle,walk")
    p.add_argument("--stabilize-idle-shield", action="store_true", default=None)
    p.add_argument("--no-idle-shield", dest="stabilize_idle_shield", action="store_false")
    p.add_argument("--no-backup", action="store_true", help="Skip automatic _raw_v1_backup copy")
    p.add_argument("--cleanup-all", action="store_true", default=True)
    p.add_argument("--report-out", default=None)
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    cid = args.class_id
    wip_dir = args.wip_dir or os.path.join(REPO_ROOT, "art_src", "wip", cid)
    base_png = os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", cid, "base.png")

    # Load class-specific neck ratio & shield config if present
    stab_cfg = {}
    if os.path.exists(CONFIG_JSON):
        with open(CONFIG_JSON, "r", encoding="utf-8") as fh:
            classes = json.load(fh).get("classes", {})
            stab_cfg = classes.get(cid, {}).get("stabilize", {})

    r_min = float(stab_cfg.get("neck_ratio_min", 0.44))
    r_max = float(stab_cfg.get("neck_ratio_max", 0.58))
    r_pref = float(stab_cfg.get("neck_ratio_prefer", 0.50))
    use_shield = args.stabilize_idle_shield if args.stabilize_idle_shield is not None else bool(stab_cfg.get("stabilize_idle_shield", cid == "paladin"))

    if not args.no_backup:
        backup_raw_wip_frames(wip_dir)

    idle_files = sorted(glob.glob(os.path.join(wip_dir, "idle", "idle_*.png")))
    if not idle_files:
        print(f"[stabilize] ERROR: No idle frames in {wip_dir}", file=sys.stderr)
        return 1

    idle_arrays = [np.array(Image.open(f).convert("RGBA"), dtype=np.uint8) for f in idle_files]
    if str(args.anchor_frame).strip().lower() == "auto":
        anchor_idx = select_best_idle_anchor(idle_arrays, base_png)
    else:
        anchor_idx = min(max(0, int(args.anchor_frame)), len(idle_files) - 1)

    anchor_arr, _ = remove_detached_specks(idle_arrays[anchor_idx], max_area=12)
    head_mask, head_bbox, y_neck = extract_anchor_head(anchor_arr, r_min, r_max, r_pref)
    print(f"[stabilize] Class={cid} Anchor={os.path.basename(idle_files[anchor_idx])} | head_bbox={head_bbox} y_neck={y_neck} head_px={int(head_mask.sum())}")

    hx0, hy0, hx1, hy1 = head_bbox
    hcx = (hx0 + hx1) // 2
    shield_box = (min(127, hcx + 16), min(127, y_neck + 6), min(127, hcx + 42), min(116, y_neck + 40))

    head_lock_anims = [a.strip() for a in args.anims.split(",") if a.strip()]
    metrics: dict[str, object] = {
        "class_id": cid,
        "anchor_frame": os.path.basename(idle_files[anchor_idx]),
        "head_bbox": list(head_bbox),
        "y_neck": y_neck,
        "head_px": int(head_mask.sum()),
        "stabilize_idle_shield": use_shield,
        "animations": {},
    }

    for anim in head_lock_anims:
        files = sorted(glob.glob(os.path.join(wip_dir, anim, f"{anim}_*.png")))
        if not files:
            continue
        before_frames = [np.array(Image.open(f).convert("RGBA"), dtype=np.uint8) for f in files]
        before_stats = measure_head_boiling_pct(before_frames, anchor_arr, head_mask, head_bbox)

        after_frames = []
        offsets_log = []
        for idx, (fp, arr) in enumerate(zip(files, before_frames)):
            cleaned = paladin_micro_cleanup(anim, idx, arr) if cid == "paladin" else remove_detached_specks(arr, max_area=10)[0]
            dx, dy = track_head_offset(anchor_arr, head_mask, head_bbox, cleaned)
            if anim == "idle":
                dx = 0
                dy = max(-2, min(1, dy))
            else:
                dx = max(-3, min(3, dx))
                dy = max(-2, min(2, dy))

            out = apply_head_lock(cleaned, anchor_arr, head_mask, head_bbox, y_neck, dx, dy)
            if anim == "idle" and use_shield:
                out = stabilize_idle_shield(out, anchor_arr, max(-1, min(1, dy)), shield_box)

            opaque = out[:, :, 3] >= 128
            out[opaque, 3] = 255
            out[~opaque] = (0, 0, 0, 0)

            Image.fromarray(out).save(fp)
            after_frames.append(out)
            offsets_log.append({"frame": os.path.basename(fp), "dx": dx, "dy": dy})

        after_stats = measure_head_boiling_pct(after_frames, anchor_arr, head_mask, head_bbox)
        reduction_pct = round(
            (before_stats["head_diff_pct"] - after_stats["head_diff_pct"]) / max(0.01, before_stats["head_diff_pct"]) * 100.0,
            1,
        )
        metrics["animations"][anim] = {
            "before": before_stats,
            "after": after_stats,
            "boiling_reduction_pct": reduction_pct,
            "tracked_offsets": offsets_log,
        }
        print(
            f"[stabilize] {cid}/{anim}: head_diff {before_stats['head_diff_pct']:.2f}% -> {after_stats['head_diff_pct']:.2f}% "
            f"(reduction={reduction_pct:.1f}%), mean_rgb_delta {before_stats['head_mean_rgb_delta']:.2f} -> {after_stats['head_mean_rgb_delta']:.2f}"
        )

    if args.cleanup_all:
        for anim in ("attack_1", "dash", "skill_q"):
            if anim in head_lock_anims:
                continue
            files = sorted(glob.glob(os.path.join(wip_dir, anim, f"{anim}_*.png")))
            cleaned_cnt = 0
            for idx, fp in enumerate(files):
                arr = np.array(Image.open(fp).convert("RGBA"), dtype=np.uint8)
                out = paladin_micro_cleanup(anim, idx, arr) if cid == "paladin" else remove_detached_specks(arr, max_area=10)[0]
                opaque = out[:, :, 3] >= 128
                out[opaque, 3] = 255
                out[~opaque] = (0, 0, 0, 0)
                Image.fromarray(out).save(fp)
                cleaned_cnt += 1
            if cleaned_cnt:
                print(f"[stabilize] Speck cleanup completed on {cid}/{anim} ({cleaned_cnt} frames)")

    report_out = args.report_out or os.path.join(REPO_ROOT, "captures", f"class_{cid}", f"{cid}_stabilize_metrics.json")
    os.makedirs(os.path.dirname(os.path.abspath(report_out)), exist_ok=True)
    with open(report_out, "w", encoding="utf-8") as fh:
        json.dump(metrics, fh, indent=2, ensure_ascii=False)
        fh.write("\n")
    print(f"[stabilize] Saved report -> {report_out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
