#!/usr/bin/env python3
"""
Post-process SDXL-generated sprite frames (e.g., 1024x1024) into crisp 128x128 pixel-art frames:
1) Integer center/nearest downsample (e.g., 1024 -> 128)
2) 4-edge outer-connected BFS chromakey removal supporting green (#00FF00), magenta (#FF00FF), blue (#0000FF), auto
   (preserves 100% of interior dark outlines/eyes/clothing)
3) Enclosed interior chromakey pocket removal + 1px fringe cleanup + chromakey despill on silhouette edge
4) Ground shadow / foot puddle removal pass in bottom y=110..127 foot zone (eliminates SDXL shadow ovals & tint puddles)
5) Redmean weighted RGB palette snapping against reference base.png
   (--max-snap-dist 0 locks completely to reference palette; > 0 preserves bright glow/slash smears)
6) Baseline alignment (foot bottom -> y=118, foot horizontal center -> x=64; skip with --no-align)
"""

from __future__ import annotations

import argparse
from collections import deque
import math
import os
import sys
import numpy as np
from PIL import Image


def downsample_image(im: Image.Image, target_size: int, mode: str) -> np.ndarray:
    rgba = im.convert("RGBA")
    w, h = rgba.size
    if w == target_size and h == target_size:
        return np.array(rgba, dtype=np.uint8)

    if mode == "nearest":
        resized = rgba.resize((target_size, target_size), Image.Resampling.NEAREST)
        return np.array(resized, dtype=np.uint8)

    arr = np.array(rgba, dtype=np.uint8)
    step_x = w / float(target_size)
    step_y = h / float(target_size)
    xs = np.clip(np.floor((np.arange(target_size) + 0.5) * step_x).astype(int), 0, w - 1)
    ys = np.clip(np.floor((np.arange(target_size) + 0.5) * step_y).astype(int), 0, h - 1)
    return arr[np.ix_(ys, xs)].copy()


def detect_chroma_key(arr: np.ndarray, key_spec: str) -> tuple[str, np.ndarray]:
    border = np.concatenate([arr[0, :, :3], arr[-1, :, :3], arr[:, 0, :3], arr[:, -1, :3]], axis=0).astype(np.float32)
    med = np.median(border, axis=0)
    r, g, b = float(med[0]), float(med[1]), float(med[2])

    spec = key_spec.strip().lower()
    if spec.startswith("#") and len(spec) == 7:
        cr = int(spec[1:3], 16)
        cg = int(spec[3:5], 16)
        cb = int(spec[5:7], 16)
        if cg > cr + 30 and cg > cb + 30:
            kind = "green"
        elif cr > cg + 30 and cb > cg + 30:
            kind = "magenta"
        elif cb > cr + 30 and cb > cg + 30:
            kind = "blue"
        else:
            kind = "custom"
        return kind, np.array([float(cr), float(cg), float(cb)], dtype=np.float32)

    if spec == "green":
        # Accept both pure green AND mint/cyan-shifted green borders produced by SDXL (e.g. RGB 0,238,200)
        if g > r + 35.0 and g >= 110.0 and g >= b - 40.0:
            return "green", med
        return "green", np.array([0.0, 255.0, 0.0], dtype=np.float32)
    if spec == "magenta":
        if r > g + 30.0 and b > g + 30.0:
            return "magenta", med
        return "magenta", np.array([255.0, 0.0, 255.0], dtype=np.float32)
    if spec == "blue":
        if b > r + 30.0 and b > g + 30.0:
            return "blue", med
        return "blue", np.array([0.0, 0.0, 255.0], dtype=np.float32)
    if spec == "black":
        return "black", np.array([0.0, 0.0, 0.0], dtype=np.float32)

    # Auto-detect dominant 4-border pixel color (supports mint/cyan-green chroma shift)
    if g > r + 35.0 and g >= 110.0 and g >= b - 40.0:
        return "green", med
    if r > g + 30.0 and b > g + 30.0:
        return "magenta", med
    if b > r + 30.0 and b > g + 30.0:
        return "blue", med
    if r < 40.0 and g < 40.0 and b < 40.0:
        return "black", med
    return "custom", med


def is_bg_pixel(r: float, g: float, b: float, a: int, kind: str, key_rgb: np.ndarray, tol: float) -> bool:
    if a < 128:
        return True
    dist = math.sqrt((r - key_rgb[0]) ** 2 + (g - key_rgb[1]) ** 2 + (b - key_rgb[2]) ** 2)
    if dist <= tol:
        if kind == "custom" and max(r, g, b) <= 55.0:
            return False
        return True
    if kind == "green":
        # Pure green OR mint/turquoise-shifted green chromakey from SDXL
        green_excess = g - max(r, b)
        if green_excess >= max(24.0, 72.0 - tol * 0.4) and g >= 68.0:
            return True
        if (g - r) >= 48.0 and (g >= b - 35.0) and g >= 120.0 and dist <= tol * 1.45:
            return True
    elif kind == "magenta":
        # Protect soft pale-lavender hair (min(r,b)-g <= 35, G high) while catching vivid magenta bg
        mag_excess = min(r, b) - g
        if mag_excess >= max(56.0, 96.0 - tol * 0.4) and r >= 120.0 and b >= 120.0 and g <= 115.0:
            return True
    elif kind == "blue":
        blue_excess = b - max(r, g)
        if blue_excess >= max(24.0, 72.0 - tol * 0.4) and b >= 68.0:
            return True
    elif kind == "black":
        if max(r, g, b) <= max(18.0, tol * 0.45):
            return True
    return False


def outer_bfs_chromakey(arr: np.ndarray, kind: str, key_rgb: np.ndarray, tol: float, grad_tol: float = 18.0) -> np.ndarray:
    """
    Strictly 4-edge outer-connected BFS so interior dark outlines, boots, and eyes are 100% preserved.
    """
    h, w, _ = arr.shape
    src = arr.copy()
    out = arr.copy()
    visited = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()

    def try_seed(y: int, x: int) -> None:
        if visited[y, x]:
            return
        r, g, b, a = int(src[y, x, 0]), int(src[y, x, 1]), int(src[y, x, 2]), int(src[y, x, 3])
        if is_bg_pixel(r, g, b, a, kind, key_rgb, tol):
            visited[y, x] = True
            q.append((y, x))

    for x in range(w):
        try_seed(0, x)
        try_seed(h - 1, x)
    for y in range(h):
        try_seed(y, 0)
        try_seed(y, w - 1)

    max_grad_global_dist = tol * 1.6

    while q:
        cy, cx = q.popleft()
        pr, pg, pb = float(src[cy, cx, 0]), float(src[cy, cx, 1]), float(src[cy, cx, 2])
        out[cy, cx] = (0, 0, 0, 0)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            ny, nx = cy + dy, cx + dx
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx]:
                r, g, b, a = float(src[ny, nx, 0]), float(src[ny, nx, 1]), float(src[ny, nx, 2]), int(src[ny, nx, 3])
                accepted = is_bg_pixel(r, g, b, a, kind, key_rgb, tol)
                if not accepted and grad_tol > 0.0 and max(r, g, b) > 58.0:
                    step_dist = math.sqrt((r - pr) ** 2 + (g - pg) ** 2 + (b - pb) ** 2)
                    glob_dist = math.sqrt((r - key_rgb[0]) ** 2 + (g - key_rgb[1]) ** 2 + (b - key_rgb[2]) ** 2)
                    if step_dist <= grad_tol and glob_dist <= max_grad_global_dist:
                        if kind == "green":
                            accepted = (g - max(r, b)) >= 12.0 or ((g - r) >= 35.0 and g >= b - 35.0)
                        elif kind == "magenta":
                            accepted = (min(r, b) - g) >= 48.0 and g <= 115.0 and r >= 115.0 and b >= 115.0
                        elif kind == "blue":
                            accepted = (b - max(r, g)) >= 12.0
                        elif kind == "custom":
                            accepted = True
                if accepted:
                    visited[ny, nx] = True
                    q.append((ny, nx))

    opaque = out[:, :, 3] >= 128
    out[opaque, 3] = 255
    out[~opaque] = (0, 0, 0, 0)
    return out


def remove_interior_chroma_pockets(arr: np.ndarray, kind: str, key_rgb: np.ndarray, pocket_dist: float = 45.0) -> np.ndarray:
    """Punch out completely enclosed interior chromakey pockets without touching dark outlines or clothing."""
    if kind not in ("green", "magenta", "blue") or pocket_dist <= 0.0:
        return arr

    out = arr.copy()
    alpha = out[:, :, 3] >= 128
    rgb = out[:, :, :3].astype(np.float32)
    dr = rgb[:, :, 0] - float(key_rgb[0])
    dg = rgb[:, :, 1] - float(key_rgb[1])
    db = rgb[:, :, 2] - float(key_rgb[2])
    dist = np.sqrt(dr * dr + dg * dg + db * db)

    r, g, b = rgb[:, :, 0], rgb[:, :, 1], rgb[:, :, 2]
    max_c = np.maximum(np.maximum(r, g), b)

    if kind == "green":
        mask = alpha & (dist <= pocket_dist * 1.25) & (g > r + 42.0) & (g > b - 38.0) & (g >= 130.0) & (max_c > 90.0)
    elif kind == "magenta":
        # Strict distance & saturation guard so interior bright purple eyes (dist>=105) are never touched
        mask = alpha & (dist <= pocket_dist * 1.25) & (np.minimum(r, b) > g + 95.0) & (r >= 160.0) & (b >= 160.0) & (g <= 105.0) & (max_c > 110.0)
    else:  # blue
        mask = alpha & (dist <= pocket_dist) & (b > r + 45.0) & (b > g + 35.0) & (b >= 140.0) & (max_c > 90.0)

    out[mask] = (0, 0, 0, 0)
    return out


def clean_fringe_and_despill(arr: np.ndarray, kind: str, erode_fringe: int, despill: bool) -> np.ndarray:
    out = arr.copy()
    h, w, _ = out.shape

    for _ in range(max(0, erode_fringe)):
        a = out[:, :, 3] > 0
        to_remove = np.zeros((h, w), dtype=bool)
        for y in range(h):
            for x in range(w):
                if not a[y, x]:
                    continue
                touches_bg = (
                    y == 0 or y == h - 1 or x == 0 or x == w - 1
                    or not a[y - 1, x] or not a[y + 1, x] or not a[y, x - 1] or not a[y, x + 1]
                )
                if not touches_bg:
                    continue
                r, g, b = int(out[y, x, 0]), int(out[y, x, 1]), int(out[y, x, 2])
                if kind == "green" and (((g - max(r, b) >= 18) or (g - r >= 38 and g >= b - 35)) and g >= 60):
                    to_remove[y, x] = True
                elif kind == "magenta" and (min(r, b) - g >= 52 and r >= 110 and b >= 110 and g <= 135):
                    to_remove[y, x] = True
                elif kind == "blue" and (b - max(r, g) >= 18 and b >= 60):
                    to_remove[y, x] = True
        out[to_remove] = (0, 0, 0, 0)

    if despill and kind in ("green", "magenta", "blue"):
        a = out[:, :, 3] > 0
        for y in range(h):
            for x in range(w):
                if not a[y, x]:
                    continue
                touches_bg = (
                    y == 0 or y == h - 1 or x == 0 or x == w - 1
                    or not a[y - 1, x] or not a[y + 1, x] or not a[y, x - 1] or not a[y, x + 1]
                )
                r, g, b = int(out[y, x, 0]), int(out[y, x, 1]), int(out[y, x, 2])
                if max(r, g, b) <= 50:
                    continue
                if kind == "green":
                    limit = max(r, b) + (2 if touches_bg else 14)
                    if g > limit and g > max(r, b) + 8:
                        out[y, x, 1] = min(255, limit)
                    elif touches_bg and (g - r >= 36) and (b - r >= 26) and max(r, g, b) >= 95:
                        # Mint-cyan edge despill when SDXL shifted green chroma slightly toward cyan
                        out[y, x, 1] = min(g, r + 18)
                        out[y, x, 2] = min(b, r + 18)
                elif kind == "magenta":
                    # Only despill true hot-magenta outer halo; leave pale lavender hair (excess<=35) & purple eyes untouched!
                    if touches_bg and min(r, b) > g + 46 and r >= 105 and b >= 105 and g <= 155:
                        out[y, x, 0] = min(r, g + 30)
                        out[y, x, 2] = min(b, g + 30)
                    elif (not touches_bg) and min(r, b) > g + 145 and g <= 70:
                        out[y, x, 1] = min(255, g + 12)
                elif kind == "blue":
                    limit = max(r, g) + (2 if touches_bg else 14)
                    if b > limit and b > max(r, g) + 8:
                        out[y, x, 2] = min(255, limit)

    # Remove tiny isolated 1-2px chromakey dust specks
    a = out[:, :, 3] > 0
    vis = np.zeros((h, w), dtype=bool)
    for y in range(h):
        for x in range(w):
            if a[y, x] and not vis[y, x]:
                comp = []
                q = deque([(y, x)])
                vis[y, x] = True
                while q:
                    cy, cx = q.popleft()
                    comp.append((cy, cx))
                    for dy in (-1, 0, 1):
                        for dx in (-1, 0, 1):
                            if dy == 0 and dx == 0:
                                continue
                            ny, nx = cy + dy, cx + dx
                            if 0 <= ny < h and 0 <= nx < w and a[ny, nx] and not vis[ny, nx]:
                                vis[ny, nx] = True
                                q.append((ny, nx))
                if len(comp) <= 2:
                    for cy, cx in comp:
                        out[cy, cx] = (0, 0, 0, 0)
    return out


def remove_foot_puddle_and_shadow(arr: np.ndarray, kind: str) -> tuple[np.ndarray, int]:
    """
    Eliminate SDXL ground-shadow ovals, disconnected under-foot blobs, and cool/chroma-tinted puddles
    in the lower foot zone (bottom ~16px of sprite) before baseline alignment, while preserving 100% of
    crisp dark-outlined boots/sandals.
    """
    out = arr.copy()
    h, w, _ = out.shape
    a = out[:, :, 3] >= 128
    ys, xs = np.where(a)
    if len(ys) < 120:
        return out, 0

    y_min, y_max = int(ys.min()), int(ys.max())
    removed = 0

    # 1. Remove any disconnected components living exclusively in the bottom foot-shadow band (y >= y_max - 14)
    vis = np.zeros((h, w), dtype=bool)
    comps: list[list[tuple[int, int]]] = []
    for y in range(h):
        for x in range(w):
            if a[y, x] and not vis[y, x]:
                comp = []
                q = deque([(y, x)])
                vis[y, x] = True
                while q:
                    cy, cx = q.popleft()
                    comp.append((cy, cx))
                    for dy in (-1, 0, 1):
                        for dx in (-1, 0, 1):
                            if dy == 0 and dx == 0:
                                continue
                            ny, nx = cy + dy, cx + dx
                            if 0 <= ny < h and 0 <= nx < w and a[ny, nx] and not vis[ny, nx]:
                                vis[ny, nx] = True
                                q.append((ny, nx))
                comps.append(comp)

    if len(comps) > 1:
        comps.sort(key=len, reverse=True)
        for comp in comps[1:]:
            cys = [p[0] for p in comp]
            cxs = [p[1] for p in comp]
            ch = max(cys) - min(cys) + 1
            cw = max(cxs) - min(cxs) + 1
            # Detached flat oval/puddle or ground specks in bottom 16px band
            if min(cys) >= max(y_min + 20, y_max - 16) and (len(comp) <= 140 and (ch <= 9 or cw >= ch * 1.8)):
                for cy, cx in comp:
                    out[cy, cx] = (0, 0, 0, 0)
                removed += len(comp)

    # 2. Trim chroma-tinted / flat cyan-green-grey ground shadow puddle fringes attached beneath ankles
    a = out[:, :, 3] >= 128
    ys, _ = np.where(a)
    if len(ys) == 0:
        return out, removed
    y_max = int(ys.max())
    foot_zone_top = max(y_min + 24, y_max - 14)

    # Estimate normal shin/ankle horizontal span in [y_max - 13 .. y_max - 7]
    shin_cols = np.where(a[max(0, y_max - 13) : max(1, y_max - 6), :].any(axis=0))[0]
    shin_x0 = int(shin_cols.min()) if len(shin_cols) > 0 else 0
    shin_x1 = int(shin_cols.max()) if len(shin_cols) > 0 else w - 1

    for y in range(foot_zone_top, y_max + 1):
        for x in range(w):
            if not a[y, x]:
                continue
            r, g, b = int(out[y, x, 0]), int(out[y, x, 1]), int(out[y, x, 2])
            max_c = max(r, g, b)
            min_c = min(r, g, b)
            sat = max_c - min_c
            # Never touch crisp dark outlines of boots/sandals
            if max_c <= 56:
                continue
            is_chroma_puddle = False
            if kind == "green" and (g >= r + 14 and (g >= b - 10) and max_c >= 75):
                is_chroma_puddle = True
            elif kind == "green" and (b >= r + 24 and g >= r + 14 and max_c >= 80):
                # Classic paladin-V2 cyan/teal ground-puddle tint!
                is_chroma_puddle = True
            elif kind == "magenta" and (min(r, b) >= g + 48 and r >= 105 and b >= 105 and g <= 135):
                is_chroma_puddle = True
            elif kind == "blue" and (b >= max(r, g) + 20 and max_c >= 85):
                is_chroma_puddle = True

            # Flat neutral-grey ground shadow wing spilling wide past ankle bounds in bottom 5px
            is_shadow_wing = (
                y >= y_max - 5
                and (x < shin_x0 - 5 or x > shin_x1 + 5)
                and sat <= 24
                and 58 <= max_c <= 175
            )

            # Cool slate / mauve-slate flat ground shadow oval under boots in bottom 5px (green chroma);
            # min_c >= 48 protects deep dark-navy boot/robe shading (g=22..37) from ever being touched!
            is_cool_ground_shadow = (
                kind == "green"
                and y >= y_max - 5
                and 72 <= max_c <= 135
                and min_c >= 48
                and r <= 115
                and b >= r - 10
                and b >= g + 10
                and sat <= 42
            )

            if is_chroma_puddle or is_shadow_wing or is_cool_ground_shadow:
                out[y, x] = (0, 0, 0, 0)
                removed += 1

    return out, removed


def snap_to_palette_redmean(arr: np.ndarray, palette_ref_path: str, max_snap_dist: float) -> np.ndarray:
    ref_arr = np.array(Image.open(palette_ref_path).convert("RGBA"), dtype=np.uint8)
    ref_opaque = ref_arr[ref_arr[:, :, 3] >= 128][:, :3]
    if len(ref_opaque) == 0:
        return arr

    palette = np.unique(ref_opaque, axis=0).astype(np.float32)
    out = arr.copy()
    ys, xs = np.where(out[:, :, 3] >= 128)
    if len(ys) == 0:
        return out

    pixels = out[ys, xs, :3].astype(np.float32)
    chunk = 512
    for start in range(0, len(pixels), chunk):
        end = min(len(pixels), start + chunk)
        p = pixels[start:end, None, :]
        q = palette[None, :, :]
        r_bar = 0.5 * (p[:, :, 0] + q[:, :, 0])
        dr = p[:, :, 0] - q[:, :, 0]
        dg = p[:, :, 1] - q[:, :, 1]
        db = p[:, :, 2] - q[:, :, 2]
        dist_sq = (2.0 + r_bar / 256.0) * (dr * dr) + 4.0 * (dg * dg) + (2.0 + (255.0 - r_bar) / 256.0) * (db * db)
        best_idx = np.argmin(dist_sq, axis=1)
        best_dist = np.sqrt(dist_sq[np.arange(end - start), best_idx])

        snapped = palette[best_idx].astype(np.uint8)
        if max_snap_dist > 0.0:
            mask = best_dist <= max_snap_dist
            for i_loc in np.where(mask)[0]:
                out[ys[start + i_loc], xs[start + i_loc], :3] = snapped[i_loc]
        else:
            out[ys[start:end], xs[start:end], :3] = snapped

    return out


def align_to_baseline(arr: np.ndarray, baseline_y: int, center_x: int) -> np.ndarray:
    h, w, _ = arr.shape
    ys, xs = np.where(arr[:, :, 3] >= 128)
    if len(ys) == 0:
        return arr

    y_min, y_max = int(ys.min()), int(ys.max())
    foot_band = max(2, int(round((y_max - y_min + 1) * 0.08)))
    foot_cols = np.where((arr[max(0, y_max - foot_band + 1) : y_max + 1, :, 3] >= 128).any(axis=0))[0]
    foot_cx = int(round((int(foot_cols.min()) + int(foot_cols.max())) * 0.5)) if len(foot_cols) > 0 else int(round((int(xs.min()) + int(xs.max())) * 0.5))

    dx = center_x - foot_cx
    dy = (baseline_y - 1) - y_max

    aligned = np.zeros_like(arr)
    for y in range(h):
        ny = y + dy
        if 0 <= ny < h:
            src_x0 = max(0, -dx)
            src_x1 = min(w, w - dx)
            if src_x0 < src_x1:
                aligned[ny, src_x0 + dx : src_x1 + dx] = arr[y, src_x0:src_x1]
    return aligned


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Post-process SDXL sprite frame into crisp aligned 128x128 pixel art.")
    p.add_argument("input", help="Input frame image path (e.g. 1024x1024 PNG)")
    p.add_argument("output", help="Output 128x128 PNG path")
    p.add_argument("--size", type=int, default=128, help="Output square pixel size (default: 128)")
    p.add_argument("--downsample", choices=["center", "nearest"], default="center", help="Downsample sampler (default: center)")
    p.add_argument("--chroma", choices=["green", "magenta", "blue", "black", "auto"], default="green", help="Chromakey background color")
    p.add_argument("--chroma-mode", choices=["auto", "green", "magenta", "blue"], default=None, help="Universal chromakey mode override")
    p.add_argument("--key-color", type=str, default=None, help="Override key color ('green', 'magenta', 'blue', 'black', 'auto', or '#RRGGBB')")
    p.add_argument("--chroma-tol", type=float, default=85.0, help="Chromakey Euclidean tolerance for outer BFS (default: 85)")
    p.add_argument("--grad-tol", type=float, default=18.0, help="Neighbor RGB gradient step tolerance during outer BFS (default: 18)")
    p.add_argument("--pocket-dist", type=float, default=45.0, help="Max RGB distance from key_rgb for interior enclosed chroma pocket removal")
    p.add_argument("--erode-fringe", type=int, default=1, help="1px residual chromakey fringe passes (default: 1)")
    p.add_argument("--no-despill", action="store_true", help="Disable border despill")
    p.add_argument("--no-foot-puddle-clean", action="store_true", help="Disable bottom y=110..127 foot shadow/puddle removal pass")
    p.add_argument("--palette-ref", type=str, default=None, help="Reference base.png for Redmean weighted RGB palette snapping")
    p.add_argument("--max-snap-dist", type=float, default=0.0, help="0 = full palette lock; > 0 preserves bright attack smears")
    p.add_argument("--baseline-y", type=int, default=118, help="Foot sole baseline Y (default: 118)")
    p.add_argument("--center-x", type=int, default=64, help="Foot horizontal center X (default: 64)")
    p.add_argument("--no-align", action="store_true", help="Skip foot baseline/center alignment")
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    im = Image.open(args.input)
    arr = downsample_image(im, args.size, args.downsample)
    if args.chroma_mode is not None:
        key_spec = args.chroma_mode
    elif args.key_color is not None:
        key_spec = args.key_color
    else:
        key_spec = args.chroma

    kind, key_rgb = detect_chroma_key(arr, key_spec)
    arr = outer_bfs_chromakey(arr, kind, key_rgb, args.chroma_tol, grad_tol=args.grad_tol)
    arr = remove_interior_chroma_pockets(arr, kind, key_rgb, pocket_dist=args.pocket_dist)
    arr = clean_fringe_and_despill(arr, kind, args.erode_fringe, despill=not args.no_despill)

    puddle_px = 0
    if not args.no_foot_puddle_clean:
        arr, puddle_px = remove_foot_puddle_and_shadow(arr, kind)

    if args.palette_ref:
        arr = snap_to_palette_redmean(arr, args.palette_ref, args.max_snap_dist)

    if not args.no_align:
        arr = align_to_baseline(arr, args.baseline_y, args.center_x)

    os.makedirs(os.path.dirname(os.path.abspath(args.output)), exist_ok=True)
    Image.fromarray(arr).save(args.output)

    ys, xs = np.where(arr[:, :, 3] >= 128)
    if len(ys) > 0:
        print(
            f"[postprocess] OK: {args.output} ({args.size}x{args.size}, opaque={len(ys)}px, "
            f"bbox=({xs.min()},{ys.min()})..({xs.max()},{ys.max()}), chroma={kind}, puddle_scrubbed={puddle_px}px)"
        )
    else:
        print(f"[postprocess] WARN: {args.output} has 0 opaque pixels!", file=sys.stderr)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
