#!/usr/bin/env python3
"""
Post-process SDXL-generated sprite frames (e.g., 1024x1024) into crisp 128x128 pixel-art frames:
1) Integer center/nearest downsample (e.g., 1024 -> 128)
2) 4-edge outer-connected BFS chromakey removal (preserves 100% of interior dark outlines/eyes)
3) Optional 1px fringe cleanup + green/magenta chromakey despill on silhouette edge
4) Redmean weighted RGB palette snapping against reference base.png
   (--max-snap-dist 0 locks completely to reference palette; > 0 preserves bright glow/slash smears)
5) Baseline alignment (foot bottom -> y=118, foot horizontal center -> x=64; skip with --no-align)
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

    # Exact center-of-cell sampling (ideal for 1024x1024 -> 128x128 8x8 pixel cells)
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
        kind = "green" if (cg > cr + 30 and cg > cb + 30) else ("magenta" if (cr > cg + 30 and cb > cg + 30) else "custom")
        return kind, np.array([float(cr), float(cg), float(cb)], dtype=np.float32)

    if spec == "green":
        # Prefer actual green border median when border is genuinely green-dominant (absorbs slight SDXL green shade shift)
        if g > r + 30.0 and g > b + 30.0:
            return "green", med
        return "green", np.array([0.0, 255.0, 0.0], dtype=np.float32)
    if spec == "magenta":
        if r > g + 30.0 and b > g + 30.0:
            return "magenta", med
        return "magenta", np.array([255.0, 0.0, 255.0], dtype=np.float32)
    if spec == "black":
        return "black", np.array([0.0, 0.0, 0.0], dtype=np.float32)

    # Auto-detect dominant 4-border pixel color
    if g > r + 30.0 and g > b + 30.0:
        return "green", med
    if r > g + 30.0 and b > g + 30.0:
        return "magenta", med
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
        # Green-dominant chromakey with dark/bright lighting variance from SDXL
        green_excess = g - max(r, b)
        if green_excess >= max(24.0, 72.0 - tol * 0.4) and g >= 68.0:
            return True
    elif kind == "magenta":
        mag_excess = min(r, b) - g
        if mag_excess >= max(24.0, 72.0 - tol * 0.4) and r >= 68.0 and b >= 68.0:
            return True
    elif kind == "black":
        if max(r, g, b) <= max(18.0, tol * 0.45):
            return True
    return False


def outer_bfs_chromakey(arr: np.ndarray, kind: str, key_rgb: np.ndarray, tol: float, grad_tol: float = 18.0) -> np.ndarray:
    """
    Strictly 4-edge outer-connected BFS so interior dark outlines, boots, and eyes are 100% preserved.
    When grad_tol > 0, allows smooth neighbor-to-neighbor background gradient traversal while
    stopping strictly at dark outline boundaries (max(R,G,B) <= 58) or abrupt hue jumps.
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
                            accepted = (g - max(r, b)) >= 12.0
                        elif kind == "magenta":
                            accepted = (min(r, b) - g) >= 12.0
                        elif kind == "custom":
                            accepted = True
                if accepted:
                    visited[ny, nx] = True
                    q.append((ny, nx))

    # Harden remaining opaque alpha cleanly
    opaque = out[:, :, 3] >= 128
    out[opaque, 3] = 255
    out[~opaque] = (0, 0, 0, 0)
    return out


def remove_interior_chroma_pockets(arr: np.ndarray, kind: str, key_rgb: np.ndarray, pocket_dist: float = 45.0) -> np.ndarray:
    """
    Punch out completely enclosed interior chromakey pockets (e.g. gaps trapped between hair,
    arm, torso, and shield) that 4-edge outer BFS cannot reach, without ever touching dark
    outlines, navy blue armor, gold trim, skin, or hair.
    """
    if kind not in ("green", "magenta") or pocket_dist <= 0.0:
        return arr

    out = arr.copy()
    alpha = out[:, :, 3] >= 128
    rgb = out[:, :, :3].astype(np.float32)
    dr = rgb[:, :, 0] - float(key_rgb[0])
    dg = rgb[:, :, 1] - float(key_rgb[1])
    db = rgb[:, :, 2] - float(key_rgb[2])
    dist = np.sqrt(dr * dr + dg * dg + db * db)

    r = rgb[:, :, 0]
    g = rgb[:, :, 1]
    b = rgb[:, :, 2]
    max_c = np.maximum(np.maximum(r, g), b)

    if kind == "green":
        # Strict high-saturation green/mint guard: excludes dark outlines (max<=90),
        # navy armor (g<=r+45 or b>>g), gold/skin/hair (r>=g)
        mask = alpha & (dist <= pocket_dist) & (g > r + 45.0) & (g > b - 20.0) & (g >= 140.0) & (max_c > 90.0)
    else:
        mask = alpha & (dist <= pocket_dist) & (np.minimum(r, b) > g + 45.0) & (r >= 140.0) & (b >= 140.0) & (max_c > 90.0)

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
                if kind == "green" and (g - max(r, b) >= 18 and g >= 60):
                    to_remove[y, x] = True
                elif kind == "magenta" and (min(r, b) - g >= 18 and r >= 60 and b >= 60):
                    to_remove[y, x] = True
        out[to_remove] = (0, 0, 0, 0)

    if despill and kind in ("green", "magenta"):
        a = out[:, :, 3] > 0
        for y in range(h):
            for x in range(w):
                if not a[y, x]:
                    continue
                touches_bg = (
                    y == 0 or y == h - 1 or x == 0 or x == w - 1
                    or not a[y - 1, x] or not a[y + 1, x] or not a[y, x - 1] or not a[y, x + 1]
                )
                # Preserve crisp dark outlines untouched; only despill chromakey bleed
                r, g, b = int(out[y, x, 0]), int(out[y, x, 1]), int(out[y, x, 2])
                if max(r, g, b) <= 50:
                    continue
                if kind == "green":
                    limit = max(r, b) + (2 if touches_bg else 14)
                    if g > limit and g > max(r, b) + 8:
                        out[y, x, 1] = min(255, limit)
                elif kind == "magenta":
                    avg_rb = (r + b) // 2
                    if touches_bg and min(r, b) > g + 20:
                        out[y, x, 0] = min(r, g + 16)
                        out[y, x, 2] = min(b, g + 16)
                    elif avg_rb > g + 45:
                        out[y, x, 1] = min(255, g + 12)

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


def snap_to_palette_redmean(arr: np.ndarray, palette_ref_path: str, max_snap_dist: float) -> np.ndarray:
    """
    Snap opaque pixel colors to reference base.png palette using Redmean weighted RGB distance:
      r_bar = (r1 + r2) / 2
      d = sqrt((2 + r_bar/256)*dr^2 + 4*dg^2 + (2 + (255 - r_bar)/256)*db^2)
    If max_snap_dist <= 0: always snaps every pixel to nearest reference palette color.
    If max_snap_dist > 0: only snaps pixels with d <= max_snap_dist (preserving bright glow/slash smears!).
    """
    ref_arr = np.array(Image.open(palette_ref_path).convert("RGBA"), dtype=np.uint8)
    ref_opaque = ref_arr[ref_arr[:, :, 3] >= 128][:, :3]
    if len(ref_opaque) == 0:
        return arr

    palette = np.unique(ref_opaque, axis=0).astype(np.float32)  # (P, 3)
    out = arr.copy()
    ys, xs = np.where(out[:, :, 3] >= 128)
    if len(ys) == 0:
        return out

    pixels = out[ys, xs, :3].astype(np.float32)  # (N, 3)
    # Chunked evaluation to keep memory small even for rich palettes
    chunk = 512
    for start in range(0, len(pixels), chunk):
        end = min(len(pixels), start + chunk)
        p = pixels[start:end, None, :]          # (C, 1, 3)
        q = palette[None, :, :]                 # (1, P, 3)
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

    # baseline_y = 118 means bottom opaque row lands at y = baseline_y - 1 (row 117, bottom edge at 118)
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
    p.add_argument("--chroma", choices=["green", "magenta", "black", "auto"], default="green", help="Chromakey background color (default: green)")
    p.add_argument("--key-color", type=str, default=None, help="Override key color ('green', 'magenta', 'black', 'auto', or '#RRGGBB')")
    p.add_argument("--chroma-tol", type=float, default=85.0, help="Chromakey Euclidean tolerance for outer BFS (default: 85)")
    p.add_argument("--grad-tol", type=float, default=18.0, help="Neighbor RGB gradient step tolerance during outer BFS (0 disables, default: 18)")
    p.add_argument("--pocket-dist", type=float, default=45.0, help="Max RGB distance from key_rgb for interior enclosed chroma pocket removal (0 disables, default: 45)")
    p.add_argument("--erode-fringe", type=int, default=1, help="1px residual chromakey fringe passes (default: 1)")
    p.add_argument("--no-despill", action="store_true", help="Disable green/magenta border despill")
    p.add_argument("--palette-ref", type=str, default=None, help="Reference base.png for Redmean weighted RGB palette snapping")
    p.add_argument("--max-snap-dist", type=float, default=0.0, help="0 = full palette lock; > 0 (e.g. 120) preserves bright attack smears")
    p.add_argument("--baseline-y", type=int, default=118, help="Foot sole baseline Y (default: 118)")
    p.add_argument("--center-x", type=int, default=64, help="Foot horizontal center X (default: 64)")
    p.add_argument("--no-align", action="store_true", help="Skip foot baseline/center alignment")
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    im = Image.open(args.input)
    arr = downsample_image(im, args.size, args.downsample)
    key_spec = args.key_color if args.key_color is not None else args.chroma
    kind, key_rgb = detect_chroma_key(arr, key_spec)
    arr = outer_bfs_chromakey(arr, kind, key_rgb, args.chroma_tol, grad_tol=args.grad_tol)
    arr = remove_interior_chroma_pockets(arr, kind, key_rgb, pocket_dist=args.pocket_dist)
    arr = clean_fringe_and_despill(arr, kind, args.erode_fringe, despill=not args.no_despill)

    if args.palette_ref:
        arr = snap_to_palette_redmean(arr, args.palette_ref, args.max_snap_dist)

    if not args.no_align:
        arr = align_to_baseline(arr, args.baseline_y, args.center_x)

    os.makedirs(os.path.dirname(os.path.abspath(args.output)), exist_ok=True)
    Image.fromarray(arr).save(args.output)

    ys, xs = np.where(arr[:, :, 3] >= 128)
    if len(ys) > 0:
        print(f"[postprocess] OK: {args.output} ({args.size}x{args.size}, opaque={len(ys)}px, bbox=({xs.min()},{ys.min()})..({xs.max()},{ys.max()}), chroma={kind})")
    else:
        print(f"[postprocess] WARN: {args.output} has 0 opaque pixels!", file=sys.stderr)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
