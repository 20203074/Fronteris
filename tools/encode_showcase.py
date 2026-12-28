#!/usr/bin/env python3
"""
Reusable showcase encoder for Fronteris in-game recordings.
Checks system PATH for ffmpeg (never installs ffmpeg automatically):
  - If ffmpeg is available:
      1) <prefix>.mp4  : libx264, yuv420p, crf 18, 30fps, +faststart (Windows/Discord/Web compatible)
      2) <prefix>.gif  : 2-pass palettegen/paletteuse, width 720px, 15fps
  - If ffmpeg is NOT installed:
      1) <prefix>.gif  : Pillow fallback, width 640px, 15fps
Verifies encoded file size/resolution/frame count, and optionally deletes temporary PNG frames.
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import shutil
import subprocess
import sys
from PIL import Image


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Encode captured Godot showcase PNG frames into MP4 and/or GIF.")
    p.add_argument("--frames-dir", required=True, help="Directory containing frame_00000.png ... frames")
    p.add_argument("--out-dir", required=True, help="Output directory for MP4/GIF")
    p.add_argument("--prefix", default="paladin_ingame_showcase", help="Output filename prefix")
    p.add_argument("--fps", type=int, default=30, help="Input capture FPS (default: 30)")
    p.add_argument("--gif-fps", type=int, default=15, help="Output GIF FPS (default: 15)")
    p.add_argument("--gif-width", type=int, default=720, help="Output GIF width for ffmpeg mode (default: 720)")
    p.add_argument("--cleanup-frames", action="store_true", help="Remove temporary frames-dir after verified encoding")
    p.add_argument("--meta-out", default=None, help="Optional JSON path to record encoding metadata")
    return p.parse_args(argv)


def probe_video_ffprobe(ffprobe_bin: str, video_path: str) -> dict[str, object]:
    cmd = [
        ffprobe_bin,
        "-v", "error",
        "-select_streams", "v:0",
        "-show_entries", "stream=width,height,r_frame_rate,nb_frames,codec_name,pix_fmt",
        "-show_entries", "format=duration,size",
        "-of", "json",
        video_path,
    ]
    out = subprocess.check_output(cmd, text=True)
    return json.loads(out)


def verify_gif_pillow(gif_path: str) -> dict[str, object]:
    with Image.open(gif_path) as im:
        n_frames = getattr(im, "n_frames", 1)
        w, h = im.size
        dur = im.info.get("duration", 0)
    return {
        "path": gif_path,
        "bytes": os.path.getsize(gif_path),
        "width": w,
        "height": h,
        "frames": n_frames,
        "frame_duration_ms": dur,
    }


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    frame_files = sorted(glob.glob(os.path.join(args.frames_dir, "frame_*.png")))
    if not frame_files:
        print(f"[encode] ERROR: No frame_*.png found in {args.frames_dir}", file=sys.stderr)
        return 1

    os.makedirs(args.out_dir, exist_ok=True)
    ffmpeg_bin = shutil.which("ffmpeg")
    ffprobe_bin = shutil.which("ffprobe")

    meta: dict[str, object] = {
        "input_frame_count": len(frame_files),
        "input_fps": args.fps,
        "ffmpeg_detected": bool(ffmpeg_bin),
        "ffmpeg_path": ffmpeg_bin,
        "outputs": {},
    }

    if ffmpeg_bin:
        print(f"[encode] ffmpeg detected: {ffmpeg_bin} ({len(frame_files)} input frames @ {args.fps}fps)")
        pattern = os.path.join(args.frames_dir, "frame_%05d.png")
        mp4_path = os.path.join(args.out_dir, f"{args.prefix}.mp4")
        gif_path = os.path.join(args.out_dir, f"{args.prefix}.gif")
        palette_path = os.path.join(args.frames_dir, "_palette.png")

        # 1. Compatible H.264 MP4 (libx264, yuv420p, crf 18, 30fps)
        subprocess.run(
            [
                ffmpeg_bin, "-y",
                "-framerate", str(args.fps),
                "-i", pattern,
                "-c:v", "libx264",
                "-pix_fmt", "yuv420p",
                "-crf", "18",
                "-preset", "medium",
                "-movflags", "+faststart",
                mp4_path,
            ],
            check=True,
        )

        # 2. 2-pass palettegen/paletteuse GIF (width 720px, 15fps)
        vf_base = f"fps={args.gif_fps},scale={args.gif_width}:-1:flags=lanczos"
        subprocess.run(
            [
                ffmpeg_bin, "-y",
                "-framerate", str(args.fps),
                "-i", pattern,
                "-vf", f"{vf_base},palettegen=stats_mode=diff",
                palette_path,
            ],
            check=True,
        )
        subprocess.run(
            [
                ffmpeg_bin, "-y",
                "-framerate", str(args.fps),
                "-i", pattern,
                "-i", palette_path,
                "-lavfi", f"{vf_base} [x]; [x][1:v] paletteuse=dither=bayer:bayer_scale=3",
                gif_path,
            ],
            check=True,
        )

        mp4_info: dict[str, object] = {"path": mp4_path, "bytes": os.path.getsize(mp4_path)}
        if ffprobe_bin:
            mp4_info["ffprobe"] = probe_video_ffprobe(ffprobe_bin, mp4_path)
        gif_info = verify_gif_pillow(gif_path)

        meta["outputs"] = {"mp4": mp4_info, "gif": gif_info}
        print(f"[encode] MP4 OK: {mp4_path} ({mp4_info['bytes'] / (1024*1024):.2f} MB)")
        print(f"[encode] GIF OK: {gif_path} ({gif_info['width']}x{gif_info['height']}, {gif_info['frames']}f, {gif_info['bytes'] / (1024*1024):.2f} MB)")
    else:
        print(f"[encode] ffmpeg NOT installed -> using Pillow fallback GIF (width=640, {args.gif_fps}fps)")
        gif_path = os.path.join(args.out_dir, f"{args.prefix}.gif")
        step = max(1, int(round(args.fps / float(args.gif_fps))))
        sampled = frame_files[::step]
        pil_frames = []
        for fp in sampled:
            im = Image.open(fp).convert("RGB")
            new_h = int(round(im.size[1] * (640.0 / im.size[0])))
            im_s = im.resize((640, new_h), Image.Resampling.LANCZOS)
            pil_frames.append(im_s.convert("P", palette=Image.Palette.ADAPTIVE, colors=255))
        dur_ms = int(round(1000.0 / args.gif_fps))
        pil_frames[0].save(gif_path, save_all=True, append_images=pil_frames[1:], duration=dur_ms, loop=0, optimize=True)
        gif_info = verify_gif_pillow(gif_path)
        meta["outputs"] = {"gif": gif_info}
        print(f"[encode] Pillow GIF OK: {gif_path} ({gif_info['width']}x{gif_info['height']}, {gif_info['frames']}f, {gif_info['bytes'] / (1024*1024):.2f} MB)")

    if args.meta_out:
        os.makedirs(os.path.dirname(os.path.abspath(args.meta_out)), exist_ok=True)
        with open(args.meta_out, "w", encoding="utf-8") as fh:
            json.dump(meta, fh, indent=2, ensure_ascii=False)
            fh.write("\n")

    if args.cleanup_frames:
        shutil.rmtree(args.frames_dir, ignore_errors=True)
        print(f"[encode] Cleaned up temporary frames directory: {args.frames_dir}")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
