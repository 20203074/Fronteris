#!/usr/bin/env python3
"""
Reusable batch extractor for patch-gg/pixelfx -> Fronteris Godot 4.8 VFX sprite sheets.
Renders effects via Node.js from d:/Fronteris/tools/vendor/pixelfx/tools/render.mjs,
repacks frames into clean 1-row horizontal strips, strips any dark low-alpha fringe,
and writes standardized metadata JSONs into game/assets/vfx/pixelfx/{combat,env}/.

Usage:
  python d:/Fronteris/tools/extract_pixelfx_vfx.py
  python d:/Fronteris/tools/extract_pixelfx_vfx.py --only slash_basic_gold --palette "#6b3e12,#c98220,#f6c648,#fff2a8,#ffffff"
"""

from __future__ import annotations

import argparse
import json
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path
import numpy as np
from PIL import Image

REPO_ROOT = Path("d:/Fronteris")
PIXELFX_ROOT = REPO_ROOT / "tools/vendor/pixelfx"
RENDER_SCRIPT = PIXELFX_ROOT / "tools/render.mjs"
OUT_BASE = REPO_ROOT / "game/assets/vfx/pixelfx"

# Curated Fronteris VFX recipe table using verified patch-gg/pixelfx effect IDs
RECIPES: list[dict[str, object]] = [
    # --- COMBAT / PALADIN SKILLS ---
    {
        "key": "slash_basic_gold",
        "group": "combat",
        "fx_id": "melee/sword-slash",
        "fps": 20,
        "blend_mode": "add",
        "clean_alpha_threshold": 18,
        "opts": {
            "palette": ["#7a4e16", "#b87a22", "#e8b43c", "#ffd966", "#ffefaa", "#fffbe0", "#ffffff"],
            "sparks": ["#fff4b0", "#ffe066", "#ff9e2c", "#ffffff"],
            "radius": 44,
            "light": 0.55,
            "seed": 2,
        },
    },
    {
        "key": "spin_slash_gold",
        "group": "combat",
        "fx_id": "melee/spin-slash",
        "fps": 20,
        "blend_mode": "add",
        "clean_alpha_threshold": 18,
        "opts": {
            "palette": ["#6e4614", "#b27820", "#e8b43c", "#ffd966", "#fff0a8", "#fffbe2", "#ffffff"],
            "sparks": ["#fff4b0", "#ffe066", "#ff9e2c", "#ffffff"],
            "radius": 48,
            "light": 0.55,
            "seed": 3,
        },
    },
    {
        "key": "spin_slash_crimson",
        "group": "combat",
        "fx_id": "melee/spin-slash",
        "fps": 20,
        "blend_mode": "add",
        "clean_alpha_threshold": 18,
        "opts": {
            "palette": ["#6e1410", "#b82218", "#e84824", "#ff7c36", "#ffbe5c", "#fff0aa", "#ffffff"],
            "sparks": ["#fff0aa", "#ff9e36", "#ff4a24", "#ffffff"],
            "radius": 50,
            "light": 0.65,
            "seed": 7,
        },
    },
    {
        "key": "hit_spark",
        "group": "combat",
        "fx_id": "impacts/hit-spark",
        "fps": 24,
        "blend_mode": "add",
        "clean_alpha_threshold": 16,
        "opts": {
            "palette": ["#8a3810", "#d45818", "#ff8c28", "#ffc444", "#ffe878", "#fff8c2", "#ffffff"],
            "height": 20,
            "aim": 0.08,
            "light": 0.60,
            "seed": 4,
        },
    },
    {
        "key": "dash_burst",
        "group": "combat",
        "fx_id": "spawn/poof",
        "fps": 18,
        "max_frames": 14,
        "blend_mode": "mix",
        "clean_alpha_threshold": 36,
        "opts": {
            "palette": ["#7e7a8c", "#a4a0b2", "#c8c5d6", "#e4e2ee", "#f6f5fc", "#ffffff"],
            "stars": ["#ffe474", "#fff4b8", "#ffffff"],
            "light": 0.0,
            "seed": 21,
        },
    },
    {
        "key": "divine_shield",
        "group": "combat",
        "fx_id": "holy/divine-shield",
        "fps": 14,
        "blend_mode": "add",
        "clean_alpha_threshold": 16,
        "opts": {
            "palette": ["#8c5c16", "#c98c24", "#f0be42", "#ffe278", "#fff4b4", "#ffffff"],
            "radius": 30,
            "light": 0.55,
            "seed": 8,
        },
    },
    {
        "key": "gather_burst",
        "group": "combat",
        "fx_id": "spawn/poof",
        "fps": 18,
        "max_frames": 14,
        "blend_mode": "mix",
        "clean_alpha_threshold": 36,
        "opts": {
            "palette": ["#5e462d", "#846442", "#ad885c", "#d0b082", "#ebd4ae", "#faf0d8"],
            "stars": ["#ffd84a", "#fff3a6", "#ffffff"],
            "light": 0.0,
            "seed": 11,
        },
    },
    {
        "key": "firestorm_tornado",
        "group": "combat",
        "fx_id": "fire/fire-tornado",
        "fps": 18,
        "max_frames": 16,
        "blend_mode": "add",
        "clean_alpha_threshold": 24,
        "opts": {
            "palette": ["#6e1810", "#b82818", "#e84a1e", "#ff7828", "#ffae38", "#ffd85a", "#fff098", "#fff9d2", "#ffffff"],
            "height": 76,
            "seed": 4,
        },
    },
    {
        "key": "flame_pillar",
        "group": "combat",
        "fx_id": "fire/flame-pillar",
        "fps": 20,
        "frame_slice": [11, 27],
        "blend_mode": "add",
        "clean_alpha_threshold": 24,
        "opts": {
            "palette": ["#6e1810", "#b82818", "#e84a1e", "#ff7828", "#ffae38", "#ffd85a", "#fff098", "#fff9d2", "#ffffff"],
            "stone": "#100808",
            "height": 110,
            "seed": 5,
        },
    },
    {
        "key": "holy_judgment_pillar",
        "group": "combat",
        "fx_id": "holy/holy-pillar",
        "fps": 20,
        "frame_slice": [18, 66],
        "max_frames": 14,
        "blend_mode": "add",
        "clean_alpha_threshold": 42,
        "min_add_luma": 44,
        "opts": {
            "palette": ["#426cb4", "#669ce8", "#9cd0ff", "#dff2ff", "#ffe286", "#fff2b6", "#fffce6", "#ffffff"],
            "shafts": 7,
            "seed": 3,
        },
    },
    {
        "key": "holy_sunburst",
        "group": "combat",
        "fx_id": "holy/sunburst",
        "fps": 18,
        "frame_slice": [0, 60],
        "max_frames": 12,
        "blend_mode": "add",
        "clean_alpha_threshold": 96,
        "min_add_luma": 62,
        "opts": {
            "palette": ["#4a76c2", "#72a8f2", "#b0dcff", "#ffe48a", "#fff4be", "#fffce8", "#ffffff"],
            "rays": 8,
            "seed": 3,
        },
    },
    # --- ENVIRONMENT VFX ---
    {
        "key": "campfire_loop",
        "group": "env",
        "fx_id": "fire/campfire",
        "fps": 12,
        "blend_mode": "mix",
        "clean_alpha_threshold": 48,
        "opts": {
            "palette": ["#5c1c12", "#9e2618", "#d6381c", "#f6621e", "#ff962a", "#ffc83d", "#ffe872", "#fff6b4", "#ffffff"],
            "wood": ["#180d0a", "#2e1912", "#4a2a1c", "#6c4026", "#96623a", "#c28f58"],
            "height": 26,
            "light": 0.08,
            "seed": 3,
        },
    },
    {
        "key": "smoke_plume",
        "group": "env",
        "fx_id": "explosions/smoke-bomb",
        "fps": 10,
        "frame_slice": [8, 20],
        "blend_mode": "mix",
        "clean_alpha_threshold": 36,
        "crop_center": [96, 96],
        "opts": {
            "palette": ["#5e5b68", "#747280", "#8c8a98", "#a6a5b2", "#c0c0cc", "#d8d8e2", "#ededf4"],
            "canister": ["#5e5b68", "#747280", "#8c8a98", "#a6a5b2", "#c0c0cc"],
            "sparks": ["#d8d8e2", "#d8d8e2", "#ededf4", "#ededf4"],
            "light": 0.0,
            "seed": 5,
        },
    },
    {
        "key": "portal_rift",
        "group": "env",
        "fx_id": "arcane/portal",
        "fps": 14,
        "blend_mode": "add",
        "clean_alpha_threshold": 16,
        "opts": {
            "palette": ["#3e1e78", "#6834b8", "#965ce8", "#be8eff", "#dec8ff", "#ffffff"],
            "width": 19,
            "height": 31,
            "light": 0.65,
            "seed": 4,
        },
    },
    {
        "key": "portal_rune_circle",
        "group": "env",
        "fx_id": "arcane/rune-circle",
        "fps": 12,
        "blend_mode": "add",
        "clean_alpha_threshold": 16,
        "opts": {
            "palette": ["#4a2888", "#7842cc", "#aa72f6", "#d8b4ff", "#ffe896", "#ffffff"],
            "light": 0.65,
            "seed": 8,
        },
    },
    {
        "key": "falling_leaves_loop",
        "group": "env",
        "fx_id": "weather/falling-leaves",
        "fps": 10,
        "max_frames": 24,
        "blend_mode": "mix",
        "clean_alpha_threshold": 48,
        "crop_center": [160, 128],
        "opts": {
            "palette": ["#3c5e24", "#588432", "#7aa842", "#a2cc56", "#d4e678", "#f0f8b4"],
            "reds": ["#6b3818", "#9e5220", "#cc7428", "#ec9e3a", "#f8c866", "#ffe8a4"],
            "golds": ["#5c4c18", "#8e7824", "#bfa434", "#e4ca4c", "#f6e67e", "#fff8c2"],
            "light": 0.0,
            "seed": 8,
        },
    },
    {
        "key": "fireflies_loop",
        "group": "env",
        "fx_id": "weather/fireflies",
        "fps": 10,
        "max_frames": 24,
        "blend_mode": "add",
        "clean_alpha_threshold": 14,
        "crop_center": [160, 112],
        "opts": {
            "palette": ["#6a881a", "#a2cc2e", "#d6ff5a", "#f4ffb8", "#fff8c8", "#ffffff"],
            "grass": ["#000000", "#000000", "#000000", "#000000", "#000000", "#000000"],
            "light": 0.70,
            "seed": 2,
        },
    },
]


def clean_fringe(arr: np.ndarray, alpha_thresh: int, blend_mode: str, min_add_luma: int = 0) -> np.ndarray:
    """Eliminate muddy low-alpha dark fringe so effects look razor-clean over bright Golden Hour terrain."""
    out = arr.copy()
    a = out[..., 3]
    if blend_mode == "add":
        # For additive sheets, zero out ultra-faint dark dust pixels; premultiply subtle alpha into RGB
        mask = a < alpha_thresh
        out[mask] = 0
        # Weight RGB by alpha so Godot additive BlendMode never adds dark colors at low alpha
        af = (out[..., 3:4].astype(np.float32) / 255.0)
        rgb = np.clip(out[..., :3].astype(np.float32) * af, 0, 255).astype(np.uint8)
        if min_add_luma > 0:
            dark_halo = np.max(rgb, axis=2) < min_add_luma
            rgb[dark_halo] = 0
            mask = mask | dark_halo
        out[..., :3] = rgb
        out[..., 3] = np.where(~mask, 255, 0).astype(np.uint8)
    else:
        # For alpha-blended opaque pixel art (campfire, smoke, dust, leaves), crisp hard/stepped alpha cutoff
        mask = a < alpha_thresh
        out[mask] = 0
        # Lift semi-transparent dark edges so no black outline bleed forms over bright grass
        semi = (a >= alpha_thresh) & (a < 210)
        out[..., 3] = np.where(semi, np.clip(a.astype(np.int32) * 255 // 210, 0, 255), out[..., 3]).astype(np.uint8)
    return out


def extract_one(recipe: dict[str, object], tmp_dir: Path, palette_override: list[str] | None = None) -> dict[str, object]:
    key = str(recipe["key"])
    group = str(recipe["group"])
    fx_id = str(recipe["fx_id"])
    fps = int(recipe["fps"])
    blend_mode = str(recipe["blend_mode"])
    alpha_thresh = int(recipe.get("clean_alpha_threshold", 24))
    opts = dict(recipe.get("opts", {}))  # type: ignore[arg-type]
    if palette_override:
        opts["palette"] = palette_override

    cmd = [
        "node",
        str(RENDER_SCRIPT),
        fx_id,
        "--sheet",
        "--no-actor",
        "--bg",
        "none",
        "--fps",
        str(fps),
        "--opts",
        json.dumps(opts),
        "--out",
        str(tmp_dir),
    ]
    res = subprocess.run(cmd, capture_output=True, text=True, check=False)
    if res.returncode != 0:
        raise RuntimeError(f"render.mjs failed for {key} ({fx_id}):\n{res.stderr}\n{res.stdout}")

    fx_name = fx_id.split("/")[1]
    src_dir = tmp_dir / fx_id
    src_png = src_dir / f"{fx_name}.png"
    src_json = src_dir / f"{fx_name}.json"
    meta_in = json.loads(src_json.read_text(encoding="utf-8"))
    pfx = meta_in["meta"]["pixelfx"]
    fw, fh = int(pfx["frameSize"][0]), int(pfx["frameSize"][1])
    cols = int(pfx["columns"])
    n_total = int(pfx["frames"])
    pivot = list(pfx.get("pivot", [fw // 2, fh // 2]))
    loop = bool(pfx.get("loop", False))

    sheet = Image.open(src_png).convert("RGBA")
    frames: list[np.ndarray] = []
    for i in range(n_total):
        cx = (i % cols) * fw
        cy = (i // cols) * fh
        crop = np.array(sheet.crop((cx, cy, cx + fw, cy + fh)), dtype=np.uint8)
        frames.append(crop)

    # Optional slice & frame cap for punchy in-game strips
    if "frame_slice" in recipe:
        s0, s1 = recipe["frame_slice"]  # type: ignore[misc]
        frames = frames[int(s0):int(s1)]
    if "max_frames" in recipe and len(frames) > int(recipe["max_frames"]):
        cap = int(recipe["max_frames"])
        idx = np.linspace(0, len(frames) - 1, cap).round().astype(int).tolist()
        frames = [frames[i] for i in idx]

    # Optional center crop for oversized weather/explosion canvases
    if "crop_center" in recipe:
        tw, th = recipe["crop_center"]  # type: ignore[misc]
        tw, th = min(int(tw), fw), min(int(th), fh)
        x0 = max(0, min(fw - tw, pivot[0] - tw // 2))
        y0 = max(0, min(fh - th, pivot[1] - int(th * 0.72)))
        frames = [fr[y0:y0 + th, x0:x0 + tw, :] for fr in frames]
        pivot = [pivot[0] - x0, pivot[1] - y0]
        fw, fh = tw, th

    # Clean alpha fringe per frame & pack into 1-row horizontal strip
    min_add_luma = int(recipe.get("min_add_luma", 0))
    strip = np.zeros((fh, fw * len(frames), 4), dtype=np.uint8)
    for idx, fr in enumerate(frames):
        cleaned = clean_fringe(fr, alpha_thresh, blend_mode, min_add_luma=min_add_luma)
        strip[:, idx * fw:(idx + 1) * fw, :] = cleaned

    out_dir = OUT_BASE / group
    out_dir.mkdir(parents=True, exist_ok=True)
    out_png = out_dir / f"{key}.png"
    out_json = out_dir / f"{key}.json"
    Image.fromarray(strip, "RGBA").save(out_png)

    out_meta = {
        "key": key,
        "sourceId": fx_id,
        "sourceRepo": "https://github.com/patch-gg/pixelfx",
        "license": "MIT",
        "file": f"{key}.png",
        "frameCount": len(frames),
        "frameWidth": fw,
        "frameHeight": fh,
        "fps": fps,
        "loop": loop,
        "blendMode": blend_mode,
        "pivot": pivot,
    }
    out_json.write_text(json.dumps(out_meta, indent=2), encoding="utf-8")
    print(f"[pixelfx] OK {group}/{key}.png <- {fx_id} ({len(frames)}f x {fw}x{fh} @ {fps}fps, blend={blend_mode})")
    return out_meta


def main() -> int:
    parser = argparse.ArgumentParser(description="Extract patch-gg/pixelfx VFX sheets for Fronteris.")
    parser.add_argument("--only", help="Extract only a single recipe key (e.g. slash_basic_gold)")
    parser.add_argument("--palette", help="Optional comma-separated hex palette override (used with --only)")
    args = parser.parse_args()

    if not RENDER_SCRIPT.exists():
        print(f"ERROR: pixelfx not found at {PIXELFX_ROOT}", file=sys.stderr)
        return 1

    pal_override = [s.strip() for s in args.palette.split(",") if s.strip()] if args.palette else None
    selected = [r for r in RECIPES if not args.only or r["key"] == args.only]
    if not selected:
        print(f"ERROR: Unknown recipe key '{args.only}'", file=sys.stderr)
        return 1

    manifest_entries: list[dict[str, object]] = []
    with tempfile.TemporaryDirectory(prefix="fronteris_pixelfx_") as td:
        tmp_dir = Path(td)
        for recipe in selected:
            manifest_entries.append(extract_one(recipe, tmp_dir, pal_override))

    if not args.only:
        (OUT_BASE / "catalog.json").write_text(json.dumps({"effects": manifest_entries}, indent=2), encoding="utf-8")
        print(f"[pixelfx] Wrote catalog with {len(manifest_entries)} effects to {OUT_BASE / 'catalog.json'}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
