#!/usr/bin/env python3
"""
Reusable CLI tool: generate tangent-space pixel-art *_normal.png maps from character, monster,
or NPC sprite PNGs (single frames like base.png OR horizontal animation strips like idle.png).

Algorithm per frame (zero cross-frame bleeding):
1) Silhouette Euclidean-approx chamfer distance field -> smooth pillowed 3D volume normal
2) Interior luminance Sobel gradient -> subtle armor / hair / cloth relief
3) 1px dark outline protection -> dark outline pixels stay flat (128, 128, 255) so outlines never wash out
4) Optionally updates anims.json with matching "normalFile" entries (--update-manifest)

Usage:
  python d:/Fronteris/tools/generate_sprite_normals.py --input d:/Fronteris/game/assets/sprites/classes/paladin/anims --update-manifest
  python d:/Fronteris/tools/generate_sprite_normals.py --input d:/Fronteris/game/assets/sprites/monsters/plains_slime/base.png
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import numpy as np
from PIL import Image


def chamfer_distance_inside(mask: np.ndarray) -> np.ndarray:
    """Fast pure-NumPy 2-pass Chamfer 3-4 distance transform inside an opaque silhouette mask."""
    h, w = mask.shape
    inf = 1e6
    dist = np.where(mask, inf, 0.0).astype(np.float32)

    # Forward pass
    for y in range(h):
        for x in range(w):
            if not mask[y, x]:
                continue
            d = dist[y, x]
            if y > 0:
                d = min(d, dist[y - 1, x] + 1.0)
                if x > 0:
                    d = min(d, dist[y - 1, x - 1] + 1.414)
                if x + 1 < w:
                    d = min(d, dist[y - 1, x + 1] + 1.414)
            if x > 0:
                d = min(d, dist[y, x - 1] + 1.0)
            dist[y, x] = d

    # Backward pass
    for y in range(h - 1, -1, -1):
        for x in range(w - 1, -1, -1):
            if not mask[y, x]:
                continue
            d = dist[y, x]
            if y + 1 < h:
                d = min(d, dist[y + 1, x] + 1.0)
                if x > 0:
                    d = min(d, dist[y + 1, x - 1] + 1.414)
                if x + 1 < w:
                    d = min(d, dist[y + 1, x + 1] + 1.414)
            if x + 1 < w:
                d = min(d, dist[y, x + 1] + 1.0)
            dist[y, x] = d

    return dist


def generate_frame_normal(
    frame_rgba: np.ndarray,
    volume_strength: float = 0.85,
    detail_strength: float = 0.95,
    outline_luma_thresh: float = 68.0,
) -> np.ndarray:
    h, w, _ = frame_rgba.shape
    alpha = frame_rgba[:, :, 3] >= 128
    rgb = frame_rgba[:, :, :3].astype(np.float32)
    luma = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]

    # 1. Silhouette pillowed volume height (saturates smoothly at ~8px inside edge)
    edt = chamfer_distance_inside(alpha)
    max_r = max(4.0, min(11.0, float(np.percentile(edt[alpha], 92)) if alpha.any() else 8.0))
    vol_h = np.sqrt(np.clip(edt / max_r, 0.0, 1.0))

    # Mild box blur on volume height for organic rounded pixel character volume
    p_vol = np.pad(vol_h, 1, mode="edge")
    vol_s = (
        p_vol[:-2, :-2] + p_vol[:-2, 1:-1] + p_vol[:-2, 2:]
        + p_vol[1:-1, :-2] + 2.0 * p_vol[1:-1, 1:-1] + p_vol[1:-1, 2:]
        + p_vol[2:, :-2] + p_vol[2:, 1:-1] + p_vol[2:, 2:]
    ) / 10.0

    pv = np.pad(vol_s, 1, mode="edge")
    vx = (pv[1:-1, 2:] - pv[1:-1, :-2]) * 0.5
    vy = (pv[2:, 1:-1] - pv[:-2, 1:-1]) * 0.5

    # 2. Interior luminance Sobel relief (masked strictly inside silhouette so background jump doesn't spike)
    luma_in = np.where(alpha, luma / 255.0, float(np.median(luma[alpha]) / 255.0) if alpha.any() else 0.5)
    pl = np.pad(luma_in, 1, mode="edge")
    gx = ((pl[:-2, 2:] + 2.0 * pl[1:-1, 2:] + pl[2:, 2:]) - (pl[:-2, :-2] + 2.0 * pl[1:-1, :-2] + pl[2:, :-2])) * 0.25
    gy = ((pl[2:, :-2] + 2.0 * pl[2:, 1:-1] + pl[2:, 2:]) - (pl[:-2, :-2] + 2.0 * pl[:-2, 1:-1] + pl[:-2, 2:])) * 0.25

    # Combine volume slope + luminance relief (OpenGL tangent space: +X right, +Y up)
    nx = -(vx * volume_strength + gx * detail_strength)
    ny = (vy * volume_strength + gy * detail_strength)
    nz = np.ones((h, w), dtype=np.float32)

    # 3. Protect dark 1px outlines -> flat normal (0, 0, +1) -> RGB (128, 128, 255)
    dark_outline = alpha & ((luma <= outline_luma_thresh) | ((edt <= 1.5) & (luma <= outline_luma_thresh + 28.0)))
    nx = np.where(dark_outline | (~alpha), 0.0, nx)
    ny = np.where(dark_outline | (~alpha), 0.0, ny)

    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nx *= inv_len
    ny *= inv_len
    nz *= inv_len

    out_rgb = np.stack(
        [
            np.clip(np.round((nx * 0.5 + 0.5) * 255.0), 0, 255),
            np.clip(np.round((ny * 0.5 + 0.5) * 255.0), 0, 255),
            np.clip(np.round((nz * 0.5 + 0.5) * 255.0), 0, 255),
        ],
        axis=-1,
    ).astype(np.uint8)
    # Neutral flat normal on transparent background
    out_rgb[~alpha] = (128, 128, 255)
    return out_rgb


def process_sprite_png(
    src_path: str,
    frame_width: int | None = None,
    volume_strength: float = 0.85,
    detail_strength: float = 0.95,
) -> str:
    im = Image.open(src_path).convert("RGBA")
    arr = np.array(im, dtype=np.uint8)
    h, w, _ = arr.shape

    fw = frame_width if (frame_width and frame_width > 0 and w >= frame_width and w % frame_width == 0) else h
    if w % fw != 0:
        fw = w
    n_frames = max(1, w // fw)

    out = np.zeros((h, w, 3), dtype=np.uint8)
    for i in range(n_frames):
        x0, x1 = i * fw, (i + 1) * fw
        out[:, x0:x1, :] = generate_frame_normal(
            arr[:, x0:x1, :],
            volume_strength=volume_strength,
            detail_strength=detail_strength,
        )

    stem, _ = os.path.splitext(src_path)
    dst_path = f"{stem}_normal.png"
    Image.fromarray(out, mode="RGB").save(dst_path)
    return dst_path


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Generate tangent-space pixel-art *_normal.png maps for sprites/strips.")
    p.add_argument("--input", required=True, help="Single sprite PNG or directory containing sprite PNGs / anims.json")
    p.add_argument("--frame-width", type=int, default=0, help="Frame width override (0 = infer from anims.json or image height)")
    p.add_argument("--volume-strength", type=float, default=0.85, help="Silhouette volume curvature strength (default: 0.85)")
    p.add_argument("--detail-strength", type=float, default=0.95, help="Internal luminance relief strength (default: 0.95)")
    p.add_argument("--update-manifest", action="store_true", help="If anims.json exists in input dir, register normalFile on clips")
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    inp = os.path.abspath(args.input)

    if os.path.isfile(inp):
        dst = process_sprite_png(inp, args.frame_width or None, args.volume_strength, args.detail_strength)
        print(f"[generate_sprite_normals] OK: {os.path.basename(inp)} -> {os.path.basename(dst)}")
        return 0

    if not os.path.isdir(inp):
        print(f"[generate_sprite_normals] ERROR: Path not found: {inp}", file=sys.stderr)
        return 1

    man_path = os.path.join(inp, "anims.json")
    manifest = None
    inferred_fw = args.frame_width or None
    if os.path.exists(man_path):
        with open(man_path, "r", encoding="utf-8") as fh:
            manifest = json.load(fh)
        if not inferred_fw:
            inferred_fw = int(manifest.get("frameWidth", 128))

    processed: dict[str, str] = {}
    for fn in sorted(os.listdir(inp)):
        if not fn.lower().endswith(".png") or fn.lower().endswith("_normal.png"):
            continue
        fp = os.path.join(inp, fn)
        dst = process_sprite_png(fp, inferred_fw, args.volume_strength, args.detail_strength)
        processed[fn] = os.path.basename(dst)
        print(f"[generate_sprite_normals] OK: {fn} -> {os.path.basename(dst)}")

    if args.update_manifest and manifest is not None:
        anims = manifest.get("animations", {})
        updated = 0
        for anim_key, clip in anims.items():
            src_file = os.path.basename(str(clip.get("file", "")))
            if src_file in processed:
                clip["normalFile"] = processed[src_file]
                updated += 1
        with open(man_path, "w", encoding="utf-8") as fh:
            json.dump(manifest, fh, indent=2, ensure_ascii=False)
            fh.write("\n")
        print(f"[generate_sprite_normals] Updated {updated} clips with normalFile in {man_path}")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
