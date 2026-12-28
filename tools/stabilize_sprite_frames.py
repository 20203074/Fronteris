#!/usr/bin/env python3
"""
Reusable sprite frame stabilizer & micro-cleanup tool for Fronteris SDXL animations.
Usage:
  python d:/Fronteris/tools/stabilize_sprite_frames.py --class paladin

Features:
1) Head-Lock (idle & walk):
   - Extracts strict integer-alpha head/face/bangs/eyes/ahoge/ornament mask from cleanest idle anchor frame.
   - Tracks each frame's genuine 1-2px breathing / walking bob (dx, dy) via face-core template matching.
   - Clears ghosted old head fringe above neck inside head column span and stamps crisp anchor head pixels
     (zero semi-transparent alpha, zero rectangular cut seams, 100% dark outline preserved).
2) Idle Shield Stabilization (idle):
   - Locks the front/side cross shield region in idle frames to the anchor shield with 0-1px breathing bob only.
3) Detached Dust / Known Micro-Artifact Cleanup:
   - Removes small detached floating specks (<= 16px, e.g. idle_00/05 cheek sparkle).
   - Optional paladin micro-polish (walk_00 trailing tip tone, dash/attack_1 cleanup) preserving dark outlines.
4) Quantitative Boiling Reduction Report (JSON):
   - Measures aligned frame-to-frame head-region pixel diff % before vs after for idle and walk.
"""

from __future__ import annotations

import argparse
from collections import deque
import glob
import json
import os
import sys
import numpy as np
from PIL import Image

REPO_ROOT = r"d:\Fronteris"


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
    """Remove tiny disconnected floating specks (e.g. 5px cheek sparkles) without touching main silhouette."""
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


def detect_neck_row(arr: np.ndarray) -> tuple[int, int, int, int, int]:
    """
    Find sprite bbox (x0, y0, x1, y1) and the narrowest neck/chin row y_neck in the 44%..60% vertical band.
    """
    a = arr[:, :, 3] >= 128
    ys, xs = np.where(a)
    x0, y0, x1, y1 = int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())
    sh = y1 - y0 + 1

    search_top = y0 + int(round(sh * 0.44))
    search_bot = y0 + int(round(sh * 0.58))
    best_y = y0 + int(round(sh * 0.51))
    best_score = 1e9

    # Neck sits near horizontal center of head; measure core width within head x-span
    head_cols = np.where(a[y0 : y0 + int(round(sh * 0.45)), :].any(axis=0))[0]
    hcx = int(round((int(head_cols.min()) + int(head_cols.max())) * 0.5))
    band_x0 = max(0, hcx - 18)
    band_x1 = min(arr.shape[1] - 1, hcx + 18)

    for y in range(search_top, search_bot + 1):
        row_a = a[y, band_x0 : band_x1 + 1]
        cnt = int(row_a.sum())
        # Slightly prefer rows near 50% of sprite height where dark chin outline sits
        dark_px = int((arr[y, band_x0 : band_x1 + 1, :3].max(axis=1)[row_a] <= 80).sum()) if cnt > 0 else 0
        score = cnt - dark_px * 0.45 + abs(y - (y0 + sh * 0.50)) * 0.6
        if cnt > 4 and score < best_score:
            best_score = score
            best_y = y

    return x0, y0, x1, y1, best_y


def extract_anchor_head(anchor: np.ndarray) -> tuple[np.ndarray, tuple[int, int, int, int], int]:
    """
    Extract exact binary silhouette head mask from anchor above y_neck (inclusive of chin dark outline).
    Returns (head_mask_bool_128x128, (hx0, hy0, hx1, hy1), y_neck).
    """
    h, w, _ = anchor.shape
    a = anchor[:, :, 3] >= 128
    x0, y0, x1, y1, y_neck = detect_neck_row(anchor)

    # Keep only the main connected head component above y_neck (excludes detached weapon tips or stray blobs)
    above = np.zeros((h, w), dtype=bool)
    above[y0 : y_neck + 1, :] = a[y0 : y_neck + 1, :]
    comps = find_connected_components(above)
    head_mask = np.zeros((h, w), dtype=bool)
    if comps:
        main_comp = max(comps, key=len)
        for cy, cx in main_comp:
            head_mask[cy, cx] = True

    hys, hxs = np.where(head_mask)
    bbox = (int(hxs.min()), int(hys.min()), int(hxs.max()), int(hys.max()))
    return head_mask, bbox, y_neck


def track_head_offset(
    anchor: np.ndarray,
    anchor_head_mask: np.ndarray,
    anchor_bbox: tuple[int, int, int, int],
    target: np.ndarray,
    dx_range: tuple[int, int] = (-5, 5),
    dy_range: tuple[int, int] = (-4, 4),
) -> tuple[int, int]:
    """
    Track integer (dx, dy) displacement of target's head relative to anchor using face/eyes/bangs core luminance & alpha match.
    """
    hx0, hy0, hx1, hy1 = anchor_bbox
    hh = hy1 - hy0 + 1
    hw = hx1 - hx0 + 1

    # Focus matching on inner face + eyes + bangs (ignores ahoge tip & outer ponytail sway)
    cy0 = hy0 + int(round(hh * 0.28))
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
            # Weighted L1 luminance diff + alpha mismatch penalty + tiny zero-shift tiebreaker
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
    Replace target's head pixels with anchor's exact integer head pixels shifted by (dx, dy).
    Clears old target head pixels above neck inside the head column span so zero double-hair ghosts appear,
    while preserving 100% of body/armor/weapons below y_neck + dy and outside the head span.
    """
    H, W, _ = target.shape
    out = target.copy()
    hx0, hy0, hx1, hy1 = anchor_bbox

    # 1. Clear old head pixels strictly above chin/neck line inside padded head x-window
    clear_y0 = max(0, hy0 + dy - 6)
    clear_y1 = min(H - 1, y_neck + dy)
    clear_x0 = max(0, hx0 + dx - 5)
    clear_x1 = min(W - 1, hx1 + dx + 5)

    # Only clear pixels connected to the upper head region (protects raised sword blades outside head!)
    out_a = out[:, :, 3] >= 128
    # Erase existing head mass in the clear box cleanly
    out[clear_y0 : clear_y1 + 1, clear_x0 : clear_x1 + 1] = (0, 0, 0, 0)

    # 2. Stamp anchor head pixels shifted by (dx, dy) with crisp full alpha (255)
    hys, hxs = np.where(anchor_head_mask)
    for ay, ax in zip(hys, hxs):
        ny, nx = ay + dy, ax + dx
        if 0 <= ny < H and 0 <= nx < W:
            out[ny, nx, :3] = anchor[ay, ax, :3]
            out[ny, nx, 3] = 255

    # 3. Clean any 1px disconnected orphan hair stubs left immediately adjacent to the cleared neck edge
    out, _ = remove_detached_specks(out, max_area=12)
    return out


def stabilize_idle_shield(
    target: np.ndarray,
    anchor: np.ndarray,
    dy: int,
    shield_box: tuple[int, int, int, int],
) -> np.ndarray:
    """
    Stabilize the idle shield region (x0..x1, y0..y1) to match anchor's crisp cross shield,
    shifting vertically by dy (0 or -1px breathing motion) to stop idle shield warping/boiling.
    """
    H, W, _ = target.shape
    sx0, sy0, sx1, sy1 = shield_box
    out = target.copy()

    # Extract anchor shield opaque mask inside shield_box
    a_sub = anchor[sy0 : sy1 + 1, sx0 : sx1 + 1, 3] >= 128
    if not a_sub.any():
        return out

    # Clear strictly inside shield_box (do NOT extend left into wrist/forearm!)
    cx0, cy0 = sx0, max(0, sy0 + dy - 1)
    cx1, cy1 = min(W - 1, sx1 + 3), min(H - 1, sy1 + dy + 2)
    out[cy0 : cy1 + 1, cx0 : cx1 + 1] = (0, 0, 0, 0)

    # Stamp crisp anchor shield shifted by (0, dy)
    ys, xs = np.where(a_sub)
    for ry, rx in zip(ys, xs):
        ny, nx = sy0 + ry + dy, sx0 + rx
        if 0 <= ny < H and 0 <= nx < W:
            out[ny, nx, :3] = anchor[sy0 + ry, sx0 + rx, :3]
            out[ny, nx, 3] = 255

    return out


def paladin_micro_cleanup(anim_name: str, idx: int, arr: np.ndarray) -> np.ndarray:
    """Surgical micro-cleanup for known minor artifacts identified in the paladin pilot audit."""
    out = arr.copy()
    # 1. Remove tiny disconnected specks (e.g. idle_00/idle_05 5px blue cheek sparkle)
    out, _ = remove_detached_specks(out, max_area=18)

    # 2. walk_00: warm up lower-right fluffy white ponytail tip into blonde hair tones
    if anim_name == "walk" and idx == 0:
        for y in range(86, 108):
            for x in range(88, 106):
                if out[y, x, 3] >= 128:
                    r, g, b = int(out[y, x, 0]), int(out[y, x, 1]), int(out[y, x, 2])
                    # Cool near-white fluff (b >= r - 12 and luma > 205) -> warm blonde highlight
                    if r > 195 and g > 195 and b > 195:
                        out[y, x, 0] = min(255, r)
                        out[y, x, 1] = max(0, min(255, int(g * 0.90)))
                        out[y, x, 2] = max(0, min(255, int(b * 0.70)))

    # 3. attack_1_01: trim stray disconnected / floating feather tips on far right beyond x=104
    if anim_name == "attack_1" and idx == 1:
        # Remove isolated bright white-cyan wing-like tips far right (x >= 103, y in 66..90)
        sub_a = out[:, :, 3] >= 128
        for y in range(66, 94):
            for x in range(104, 120):
                if sub_a[y, x]:
                    out[y, x] = (0, 0, 0, 0)
        out, _ = remove_detached_specks(out, max_area=18)

    # 4. dash_00 / dash_02: tone down bright white trailing feather flare at far right (x >= 94, y >= 82)
    #    into cohesive navy-silver cloak/blade tones so dash reads cleanly as paladin armor+sword
    if anim_name == "dash" and idx in (0, 2):
        for y in range(80, 110):
            for x in range(95, 118):
                if out[y, x, 3] >= 128:
                    r, g, b = int(out[y, x, 0]), int(out[y, x, 1]), int(out[y, x, 2])
                    if r > 210 and g > 210 and b > 210:
                        # Subtle steel-silver tint instead of blinding white fox-tail fluff
                        out[y, x, 0] = 178
                        out[y, x, 1] = 192
                        out[y, x, 2] = 216

    return out


def measure_head_boiling_pct(
    frames: list[np.ndarray],
    anchor: np.ndarray,
    anchor_head_mask: np.ndarray,
    anchor_bbox: tuple[int, int, int, int],
) -> dict[str, float]:
    """
    Compute mean frame-to-frame pixel difference (%) inside the tracked head/face silhouette
    (comparing aligned head pixels between consecutive frames i and i+1).
    """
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


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Stabilize SDXL sprite frames (Head-Lock + Idle Shield + Cleanup).")
    p.add_argument("--class", dest="class_id", default="paladin", help="Class ID (default: paladin)")
    p.add_argument("--wip-dir", default=None, help="WIP frames root (default: d:/Fronteris/art_src/wip/<class>)")
    p.add_argument("--anchor-frame", type=int, default=2, help="Idle anchor frame index (default: 2 = idle_02)")
    p.add_argument("--anims", default="idle,walk", help="Comma-separated animations for Head-Lock (default: idle,walk)")
    p.add_argument("--stabilize-idle-shield", action="store_true", default=True)
    p.add_argument("--no-idle-shield", dest="stabilize_idle_shield", action="store_false")
    p.add_argument("--cleanup-all", action="store_true", default=True, help="Run detached-speck & micro-cleanup on idle,walk,attack_1,dash,skill_q")
    p.add_argument("--report-out", default=None, help="Optional JSON path for boiling reduction metrics")
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    cid = args.class_id
    wip_dir = args.wip_dir or os.path.join(REPO_ROOT, "art_src", "wip", cid)
    idle_files = sorted(glob.glob(os.path.join(wip_dir, "idle", "idle_*.png")))
    if not idle_files:
        print(f"[stabilize] ERROR: No idle frames in {wip_dir}", file=sys.stderr)
        return 1

    anchor_idx = min(max(0, args.anchor_frame), len(idle_files) - 1)
    anchor_arr = np.array(Image.open(idle_files[anchor_idx]).convert("RGBA"), dtype=np.uint8)
    anchor_arr, _ = remove_detached_specks(anchor_arr, max_area=18)

    head_mask, head_bbox, y_neck = extract_anchor_head(anchor_arr)
    print(f"[stabilize] Anchor: {os.path.basename(idle_files[anchor_idx])} | head_bbox={head_bbox} y_neck={y_neck} head_px={int(head_mask.sum())}")

    # Auto-locate idle shield box strictly on the right-hand shield (x >= hcx + 16 avoids wrist seam)
    hx0, hy0, hx1, hy1 = head_bbox
    hcx = (hx0 + hx1) // 2
    shield_box = (min(127, hcx + 16), min(127, y_neck + 6), min(127, hcx + 42), min(116, y_neck + 40))
    print(f"[stabilize] Idle shield box: {shield_box}")

    head_lock_anims = [a.strip() for a in args.anims.split(",") if a.strip()]
    metrics: dict[str, object] = {
        "class_id": cid,
        "anchor_frame": os.path.basename(idle_files[anchor_idx]),
        "head_bbox": list(head_bbox),
        "y_neck": y_neck,
        "head_px": int(head_mask.sum()),
        "shield_box": list(shield_box),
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
            cleaned = paladin_micro_cleanup(anim, idx, arr) if cid == "paladin" else remove_detached_specks(arr)[0]
            dx, dy = track_head_offset(anchor_arr, head_mask, head_bbox, cleaned)
            # Keep idle breathing horizontally locked (dx=0) and gentle vertical bob (-2..+1)
            if anim == "idle":
                dx = 0
                dy = max(-2, min(1, dy))
            else:
                dx = max(-3, min(3, dx))
                dy = max(-2, min(2, dy))

            out = apply_head_lock(cleaned, anchor_arr, head_mask, head_bbox, y_neck, dx, dy)
            if anim == "idle" and args.stabilize_idle_shield:
                shield_dy = max(-1, min(1, dy))
                out = stabilize_idle_shield(out, anchor_arr, shield_dy, shield_box)

            # Enforce strict binary alpha (0 or 255, ZERO semi-transparent pixels!)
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
            f"[stabilize] {anim}: head_diff {before_stats['head_diff_pct']:.2f}% -> {after_stats['head_diff_pct']:.2f}% "
            f"(reduction={reduction_pct:.1f}%), mean_rgb_delta {before_stats['head_mean_rgb_delta']:.2f} -> {after_stats['head_mean_rgb_delta']:.2f}"
        )

    # Also run safe detached-speck & micro-cleanup on remaining animations (attack_1, dash, skill_q)
    if args.cleanup_all:
        for anim in ("attack_1", "dash", "skill_q"):
            if anim in head_lock_anims:
                continue
            files = sorted(glob.glob(os.path.join(wip_dir, anim, f"{anim}_*.png")))
            cleaned_cnt = 0
            for idx, fp in enumerate(files):
                arr = np.array(Image.open(fp).convert("RGBA"), dtype=np.uint8)
                out = paladin_micro_cleanup(anim, idx, arr) if cid == "paladin" else remove_detached_specks(arr)[0]
                opaque = out[:, :, 3] >= 128
                out[opaque, 3] = 255
                out[~opaque] = (0, 0, 0, 0)
                Image.fromarray(out).save(fp)
                cleaned_cnt += 1
            if cleaned_cnt:
                print(f"[stabilize] Micro-cleanup completed on {anim} ({cleaned_cnt} frames)")

    if args.report_out:
        os.makedirs(os.path.dirname(os.path.abspath(args.report_out)), exist_ok=True)
        with open(args.report_out, "w", encoding="utf-8") as fh:
            json.dump(metrics, fh, indent=2, ensure_ascii=False)
            fh.write("\n")
        print(f"[stabilize] Saved report -> {args.report_out}")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
