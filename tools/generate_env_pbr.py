#!/usr/bin/env python3
"""
Reusable CLI tool: generate tangent-space *_normal.png and *_roughness.png PBR maps
from any pixel-art environment albedo PNGs (ground tiles, brick walls, roof tiles, wood, stone).

Usage:
  python d:/Fronteris/tools/generate_env_pbr.py --input-dir d:/Fronteris/game/assets/textures/env
  python d:/Fronteris/tools/generate_env_pbr.py --files path/to/my_tile.png --strength 2.2
"""

from __future__ import annotations

import argparse
import os
import sys
import numpy as np
from PIL import Image


def is_derived_map(filename: str) -> bool:
    low = filename.lower()
    return low.endswith("_normal.png") or low.endswith("_roughness.png") or low.endswith("_splat.png")


def generate_pbr_for_texture(
    albedo_path: str,
    strength: float = 2.1,
    rough_min: float = 0.42,
    rough_max: float = 0.94,
    tileable: bool = True,
) -> tuple[str, str]:
    im = Image.open(albedo_path).convert("RGB")
    arr = np.array(im, dtype=np.float32) / 255.0
    luma = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]

    # Periodic (tileable) or clamped Sobel gradient for crisp pixel relief
    pad_mode = "wrap" if tileable else "edge"
    p = np.pad(luma, 1, mode=pad_mode)

    gx = (
        (p[:-2, 2:] + 2.0 * p[1:-1, 2:] + p[2:, 2:])
        - (p[:-2, :-2] + 2.0 * p[1:-1, :-2] + p[2:, :-2])
    ) * 0.25
    gy = (
        (p[2:, :-2] + 2.0 * p[2:, 1:-1] + p[2:, 2:])
        - (p[:-2, :-2] + 2.0 * p[:-2, 1:-1] + p[:-2, 2:])
    ) * 0.25

    # OpenGL tangent space (+X right, +Y up -> negate image-down gy)
    nx = -gx * strength
    ny = gy * strength
    nz = np.ones_like(nx)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    nx *= inv_len
    ny *= inv_len
    nz *= inv_len

    norm_rgb = np.stack(
        [
            np.clip((nx * 0.5 + 0.5) * 255.0, 0, 255),
            np.clip((ny * 0.5 + 0.5) * 255.0, 0, 255),
            np.clip((nz * 0.5 + 0.5) * 255.0, 0, 255),
        ],
        axis=-1,
    ).astype(np.uint8)

    # Roughness: darker crevices & high-gradient mortar lines are rougher; brighter worn stone/tile faces are smoother
    grad_mag = np.clip(np.sqrt(gx * gx + gy * gy) * 2.4, 0.0, 1.0)
    luma_norm = np.clip((luma - float(np.percentile(luma, 5))) / max(0.05, float(np.percentile(luma, 95) - np.percentile(luma, 5))), 0.0, 1.0)
    rough = rough_max - (rough_max - rough_min) * (luma_norm * 0.72) + grad_mag * 0.14
    rough = np.clip(rough, rough_min, rough_max)
    rough_u8 = (rough * 255.0).astype(np.uint8)

    stem, _ = os.path.splitext(albedo_path)
    norm_path = f"{stem}_normal.png"
    rough_path = f"{stem}_roughness.png"
    Image.fromarray(norm_rgb, mode="RGB").save(norm_path)
    Image.fromarray(rough_u8, mode="L").save(rough_path)
    return norm_path, rough_path


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Generate pixel-art PBR normal & roughness maps for environment textures.")
    p.add_argument("--input-dir", default=None, help="Directory to scan for albedo PNGs (recursive)")
    p.add_argument("--files", nargs="*", default=[], help="Explicit albedo PNG file paths")
    p.add_argument("--strength", type=float, default=2.1, help="Normal map Sobel strength (default: 2.1)")
    p.add_argument("--rough-min", type=float, default=0.44, help="Minimum roughness on bright worn surfaces")
    p.add_argument("--rough-max", type=float, default=0.94, help="Maximum roughness in dark mortar/crevices")
    p.add_argument("--non-tileable", action="store_true", help="Use edge clamping instead of periodic wrap")
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    targets: list[str] = list(args.files)
    if args.input_dir:
        for dp, _, fns in os.walk(args.input_dir):
            # Skip foliage/splats folders unless explicitly passed via --files
            norm_dp = dp.replace("\\", "/").lower()
            if "/foliage" in norm_dp or "/splats" in norm_dp:
                continue
            for fn in sorted(fns):
                if fn.lower().endswith(".png") and not is_derived_map(fn):
                    targets.append(os.path.join(dp, fn))

    if not targets:
        print("[generate_env_pbr] No albedo PNGs found.", file=sys.stderr)
        return 1

    for fp in targets:
        np_out, rp_out = generate_pbr_for_texture(
            fp,
            strength=args.strength,
            rough_min=args.rough_min,
            rough_max=args.rough_max,
            tileable=not args.non_tileable,
        )
        print(f"[generate_env_pbr] OK: {os.path.basename(fp)} -> {os.path.basename(np_out)}, {os.path.basename(rp_out)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
