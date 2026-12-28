#!/usr/bin/env python3
"""
Pack individual 128x128 sprite frames into a single horizontal strip PNG (e.g. 6 frames = 768x128)
and safely merge animation metadata (fps, loop, hitFrames, nextAnim, allowMove, normalFile)
into anims.json without overwriting unrelated animations.
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import re
import sys
from PIL import Image


def natural_key(path: str) -> list[object]:
    base = os.path.basename(path)
    return [int(tok) if tok.isdigit() else tok.lower() for tok in re.split(r"(\d+)", base)]


def parse_hit_frames(raw: str | None) -> list[int]:
    if not raw or not raw.strip():
        return []
    out: list[int] = []
    for part in raw.split(","):
        p = part.strip()
        if p:
            out.append(int(p))
    return sorted(set(out))


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Pack 128x128 frame PNGs into a horizontal strip and merge anims.json.")
    p.add_argument("--frames", nargs="*", default=[], help="Ordered list of frame PNG paths")
    p.add_argument("--input-dir", type=str, default=None, help="Directory of frames (used with --glob)")
    p.add_argument("--glob", dest="pattern", type=str, default="*.png", help="Glob inside --input-dir (default: *.png)")
    p.add_argument("--output", required=True, help="Output horizontal strip PNG path (e.g. .../anims/idle.png)")
    p.add_argument("--manifest", required=True, help="Target anims.json path (created or safely merged)")
    p.add_argument("--anim-name", required=True, help="Animation state key (e.g. idle, walk, attack_1, dash)")
    p.add_argument("--normal-file", type=str, default=None, help="Optional normal map filename (e.g. idle_normal.png)")
    p.add_argument("--fps", type=float, default=10.0, help="Stepped playback FPS (default: 10)")
    p.add_argument("--loop", dest="loop", action="store_true", default=True, help="Loop animation (default: True)")
    p.add_argument("--no-loop", dest="loop", action="store_false", help="Play once (non-looping)")
    p.add_argument("--hit-frames", type=str, default="", help="Comma-separated 0-based hit frames (e.g. '2' or '1,4,7')")
    p.add_argument("--next-anim", type=str, default=None, help="Optional nextAnim key (e.g. 'idle')")
    p.add_argument("--allow-move", dest="allow_move", action="store_true", default=True, help="Allow movement while playing")
    p.add_argument("--no-allow-move", dest="allow_move", action="store_false", help="Lock movement while playing")
    p.add_argument("--frame-width", type=int, default=128)
    p.add_argument("--frame-height", type=int, default=128)
    p.add_argument("--baseline-y", type=int, default=118)
    p.add_argument("--default-facing-right", action="store_true", default=False)
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)

    frame_paths: list[str] = list(args.frames)
    if args.input_dir:
        found = glob.glob(os.path.join(args.input_dir, args.pattern))
        frame_paths.extend(sorted(found, key=natural_key))

    if not frame_paths:
        print("[pack_anim_strip] ERROR: No input frames provided.", file=sys.stderr)
        return 1

    fw, fh = args.frame_width, args.frame_height
    count = len(frame_paths)
    strip = Image.new("RGBA", (fw * count, fh), (0, 0, 0, 0))

    for idx, fp in enumerate(frame_paths):
        im = Image.open(fp).convert("RGBA")
        if im.size != (fw, fh):
            im = im.resize((fw, fh), Image.Resampling.NEAREST)
        strip.paste(im, (idx * fw, 0))

    out_abs = os.path.abspath(args.output)
    os.makedirs(os.path.dirname(out_abs), exist_ok=True)
    strip.save(out_abs)

    # Load existing anims.json if present so other animations are safely preserved
    man_abs = os.path.abspath(args.manifest)
    os.makedirs(os.path.dirname(man_abs), exist_ok=True)
    if os.path.exists(man_abs):
        with open(man_abs, "r", encoding="utf-8") as fh_in:
            manifest = json.load(fh_in)
    else:
        manifest = {
            "frameWidth": fw,
            "frameHeight": fh,
            "baselineY": args.baseline_y,
            "defaultFacingRight": bool(args.default_facing_right),
            "animations": {},
        }

    manifest.setdefault("frameWidth", fw)
    manifest.setdefault("frameHeight", fh)
    manifest.setdefault("baselineY", args.baseline_y)
    manifest.setdefault("defaultFacingRight", bool(args.default_facing_right))
    anims = manifest.setdefault("animations", {})

    rel_file = os.path.relpath(out_abs, os.path.dirname(man_abs)).replace("\\", "/")
    hit_frames = [h for h in parse_hit_frames(args.hit_frames) if 0 <= h < count]

    entry: dict[str, object] = {
        "file": rel_file,
        "frameCount": count,
        "fps": args.fps,
        "loop": bool(args.loop),
        "hitFrames": hit_frames,
        "allowMove": bool(args.allow_move),
    }
    if args.normal_file:
        entry["normalFile"] = args.normal_file
    elif args.anim_name in anims and "normalFile" in anims[args.anim_name]:
        entry["normalFile"] = anims[args.anim_name]["normalFile"]

    if args.next_anim:
        entry["nextAnim"] = args.next_anim

    anims[args.anim_name] = entry

    with open(man_abs, "w", encoding="utf-8") as fh_out:
        json.dump(manifest, fh_out, indent=2, ensure_ascii=False)
        fh_out.write("\n")

    print(f"[pack_anim_strip] OK: {out_abs} ({fw * count}x{fh}, {count}f) -> merged '{args.anim_name}' into {man_abs}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
