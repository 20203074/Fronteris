#!/usr/bin/env python3
"""
Reusable 2D sprite preview generator for Fronteris character animation sets (--class <id>).
Generates into d:/Fronteris/captures/class_<id>/sprite_previews/ (or --out-dir):
  1) <id>_30f_contact_sheet.png (5 rows x up to 8 cols, 2x Nearest with baseline y=118 guide & HIT badges)
  2) <id>_before_after_base_sheet.png (base.png vs key frames idle_00, walk_02, attack_1_02, dash_01, skill_q_02)
  3) Individual 4x Nearest (512x512) looping GIFs for all 5 clips
  4) Optional Head-Lock Before vs After comparison GIFs (idle, walk) & static sheet when --before-dir is given
"""

from __future__ import annotations

import argparse
import glob
import json
import os
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = r"d:\Fronteris"

DEFAULT_ANIM_SPEC = [
    ("idle", "idle", 7.0, []),
    ("walk", "walk", 10.0, []),
    ("attack_1", "attack1", 13.0, [2]),
    ("dash", "dash", 14.0, []),
    ("skill_q", "skill_q", 14.0, [2, 4, 6]),
]


def load_font(size: int) -> ImageFont.ImageFont:
    for path in (
        r"C:\Windows\Fonts\malgunbd.ttf",
        r"C:\Windows\Fonts\malgun.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\arial.ttf",
    ):
        if os.path.exists(path):
            try:
                return ImageFont.truetype(path, size)
            except Exception:
                pass
    return ImageFont.load_default()


def make_checkerboard(w: int, h: int, cell: int = 16, c1=(34, 38, 48), c2=(46, 51, 64)) -> Image.Image:
    ys = (np.arange(h) // cell)[:, None]
    xs = (np.arange(w) // cell)[None, :]
    mask = ((xs + ys) % 2) == 0
    arr = np.empty((h, w, 3), dtype=np.uint8)
    arr[mask] = c1
    arr[~mask] = c2
    return Image.fromarray(arr, mode="RGB")


def measure_frame(im: Image.Image) -> tuple[int, int, int, int]:
    arr = np.array(im.convert("RGBA"))
    a = arr[:, :, 3] >= 128
    ys, xs = np.where(a)
    if len(ys) == 0:
        return 0, 0, 0, 0
    return int(a.sum()), int(ys.max() - ys.min() + 1), int(xs.max() - xs.min() + 1), int(ys.max())


def render_tile(
    frame_im: Image.Image,
    scale: int,
    label: str = "",
    sublabel: str = "",
    baseline_y: int = 118,
    draw_baseline: bool = True,
    hit_badge: bool = False,
) -> Image.Image:
    tw, th = frame_im.size[0] * scale, frame_im.size[1] * scale
    bg = make_checkerboard(tw, th, cell=max(8, 8 * (scale // 2) if scale >= 2 else 8)).convert("RGBA")

    if draw_baseline:
        dr_bg = ImageDraw.Draw(bg)
        by = int(baseline_y * scale)
        if 0 <= by < th:
            for x in range(0, tw, 12):
                dr_bg.line([(x, by), (min(tw - 1, x + 6), by)], fill=(230, 175, 65, 190), width=max(1, scale // 2))

    up = frame_im.convert("RGBA").resize((tw, th), Image.Resampling.NEAREST)
    bg.alpha_composite(up)

    dr = ImageDraw.Draw(bg)
    f_main = load_font(max(13, 4 * scale))
    f_sub = load_font(max(11, 3 * scale))

    if label:
        dr.rectangle([(0, 0), (tw, max(22, 6 * scale + 8))], fill=(14, 16, 22, 195))
        dr.text((8, 4), label, fill=(246, 232, 180, 255), font=f_main)
    if sublabel:
        bar_h = max(18, 5 * scale + 4)
        dr.rectangle([(0, th - bar_h), (tw, th)], fill=(14, 16, 22, 185))
        dr.text((8, th - bar_h + 2), sublabel, fill=(186, 212, 240, 255), font=f_sub)
    if hit_badge:
        bw, bh = max(54, 18 * scale), max(22, 7 * scale)
        bx0, by0 = tw - bw - 8, 8
        dr.rounded_rectangle([(bx0, by0), (bx0 + bw, by0 + bh)], radius=6, fill=(215, 48, 38, 235), outline=(255, 220, 110, 255), width=2)
        dr.text((bx0 + 10, by0 + 3), "HIT!", fill=(255, 252, 235, 255), font=f_main)

    return bg.convert("RGB")


def save_loop_gif(frames_rgb: list[Image.Image], out_path: str, fps: float) -> None:
    duration_ms = max(20, int(round(1000.0 / max(1.0, fps))))
    pal_frames = [fr.convert("P", palette=Image.Palette.ADAPTIVE, colors=255, dither=Image.Dither.NONE) for fr in frames_rgb]
    pal_frames[0].save(
        out_path,
        save_all=True,
        append_images=pal_frames[1:],
        duration=duration_ms,
        loop=0,
        optimize=False,
        disposal=2,
    )


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Generate 2D sprite contact sheets, base comparisons, and 4x looping GIFs.")
    p.add_argument("--class", dest="class_id", default="paladin", help="Character class ID")
    p.add_argument("--wip-dir", default=None, help="WIP individual frames directory")
    p.add_argument("--before-dir", default=None, help="Optional _raw_v1_backup directory for Head-Lock Before/After GIFs & sheet")
    p.add_argument("--base-png", default=None, help="Original base.png path")
    p.add_argument("--anims-json", default=None, help="Optional anims.json to read FPS and hitFrames")
    p.add_argument("--out-dir", default=None, help="Output directory (default: captures/class_<id>/sprite_previews)")
    p.add_argument("--baseline-y", type=int, default=118)
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)
    cid = args.class_id
    wip_dir = args.wip_dir or os.path.join(REPO_ROOT, "art_src", "wip", cid)
    base_png = args.base_png or os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", cid, "base.png")
    out_dir = args.out_dir or os.path.join(REPO_ROOT, "captures", f"class_{cid}", "sprite_previews")
    os.makedirs(out_dir, exist_ok=True)

    anim_specs: list[tuple[str, str, float, list[int]]] = []
    man_anims: dict[str, dict] = {}
    anims_json_path = args.anims_json or os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", cid, "anims", "anims.json")
    if os.path.exists(anims_json_path):
        with open(anims_json_path, "r", encoding="utf-8") as fh:
            man_anims = json.load(fh).get("animations", {})

    loaded: dict[str, list[tuple[str, Image.Image]]] = {}
    for anim_key, slug, def_fps, def_hits in DEFAULT_ANIM_SPEC:
        files = sorted(glob.glob(os.path.join(wip_dir, anim_key, f"{anim_key}_*.png")))
        if not files:
            continue
        ent = man_anims.get(anim_key, {})
        fps = float(ent.get("fps", def_fps))
        hits = [int(x) for x in ent.get("hitFrames", def_hits)]
        anim_specs.append((anim_key, slug, fps, hits))
        loaded[anim_key] = [(os.path.basename(f), Image.open(f).convert("RGBA")) for f in files]

    if not loaded:
        print(f"[preview] ERROR: No frames found in {wip_dir}", file=sys.stderr)
        return 1

    total_frames = sum(len(v) for v in loaded.values())

    # 1. Contact sheet (2x Nearest = 256x256 per cell)
    cell_scale = 2
    cell_px = 128 * cell_scale
    max_cols = max(len(v) for v in loaded.values())
    pad = 10
    header_h = 46
    row_label_w = 140
    sheet_w = row_label_w + max_cols * (cell_px + pad) + pad
    sheet_h = header_h + len(anim_specs) * (cell_px + pad) + pad

    contact = Image.new("RGB", (sheet_w, sheet_h), (18, 20, 28))
    dr_c = ImageDraw.Draw(contact)
    f_title = load_font(22)
    f_row = load_font(18)
    f_small = load_font(13)
    dr_c.text((16, 10), f"Fronteris '{cid}' {total_frames}-Frame Contact Sheet (2x Nearest, baseline y={args.baseline_y})", fill=(248, 224, 152), font=f_title)

    for r_idx, (anim_key, slug, fps, hits) in enumerate(anim_specs):
        y0 = header_h + pad + r_idx * (cell_px + pad)
        dr_c.rectangle([(pad, y0), (row_label_w - pad, y0 + cell_px)], fill=(26, 30, 42), outline=(80, 92, 120), width=1)
        dr_c.text((pad + 10, y0 + 20), f"{anim_key}", fill=(245, 228, 170), font=f_row)
        dr_c.text((pad + 10, y0 + 50), f"{len(loaded[anim_key])} frames", fill=(185, 205, 232), font=f_small)
        dr_c.text((pad + 10, y0 + 70), f"{fps:g} fps", fill=(160, 215, 195), font=f_small)
        if hits:
            dr_c.text((pad + 10, y0 + 92), f"hit: {hits}", fill=(255, 130, 115), font=f_small)

        for c_idx, (_, im) in enumerate(loaded[anim_key]):
            x0 = row_label_w + c_idx * (cell_px + pad)
            opaque, sh, sw, ymax = measure_frame(im)
            tile = render_tile(
                im,
                scale=cell_scale,
                label=f"{anim_key}_{c_idx:02d}",
                sublabel=f"h={sh}px w={sw}px y={ymax} px={opaque}",
                baseline_y=args.baseline_y,
                draw_baseline=True,
                hit_badge=(c_idx in hits),
            )
            contact.paste(tile, (x0, y0))

    contact_path = os.path.join(out_dir, f"{cid}_{total_frames}f_contact_sheet.png")
    contact.save(contact_path)
    print(f"[preview] Saved contact sheet: {contact_path} ({contact.size[0]}x{contact.size[1]})")

    # 2. base.png vs Key Frames Before/After Comparison Sheet
    if os.path.exists(base_png):
        base_im = Image.open(base_png).convert("RGBA")
        picks: list[tuple[str, Image.Image]] = [("BASE (base.png)", base_im)]
        for k, idx in [("idle", 0), ("walk", 2), ("attack_1", 2), ("dash", 1), ("skill_q", 2)]:
            if k in loaded and len(loaded[k]) > idx:
                picks.append((f"{k}_{idx:02d}", loaded[k][idx][1]))
        sc = 2
        cp = 128 * sc
        bw = pad + len(picks) * (cp + pad)
        bh = 48 + cp + pad
        ba_sheet = Image.new("RGB", (bw, bh), (18, 20, 28))
        dr_b = ImageDraw.Draw(ba_sheet)
        dr_b.text((14, 10), f"Fronteris '{cid}' base.png vs Generated Key Frames (2x Nearest)", fill=(248, 224, 152), font=f_title)
        for pi, (lbl, im) in enumerate(picks):
            opaque, sh, sw, ymax = measure_frame(im)
            tile = render_tile(im, sc, label=lbl, sublabel=f"h={sh}px w={sw}px y={ymax}", baseline_y=args.baseline_y)
            ba_sheet.paste(tile, (pad + pi * (cp + pad), 48))
        ba_path = os.path.join(out_dir, f"{cid}_before_after_base_sheet.png")
        ba_sheet.save(ba_path)
        print(f"[preview] Saved base comparison sheet: {ba_path} ({ba_sheet.size[0]}x{ba_sheet.size[1]})")

    # 3. Individual 4x Nearest (512x512) looping GIFs
    for anim_key, slug, fps, hits in anim_specs:
        gif_frames: list[Image.Image] = []
        for idx, (_, im) in enumerate(loaded[anim_key]):
            tile = render_tile(
                im,
                scale=4,
                label=f"{cid.upper()} | {anim_key} [{idx + 1}/{len(loaded[anim_key])}] ({fps:g} fps)",
                sublabel="128x128 @ 4x Nearest (512x512)",
                baseline_y=args.baseline_y,
                draw_baseline=True,
                hit_badge=(idx in hits),
            )
            gif_frames.append(tile)
        gif_path = os.path.join(out_dir, f"{cid}_{slug}_4x.gif")
        save_loop_gif(gif_frames, gif_path, fps=fps)
        print(f"[preview] Saved GIF: {gif_path} (512x512, {len(gif_frames)}f @ {fps:g}fps, {os.path.getsize(gif_path)/1024.0:.1f} KB)")

    # 4. Head-Lock Before vs After comparison GIFs & Sheet (when --before-dir is given)
    if args.before_dir and os.path.isdir(args.before_dir):
        for cmp_anim in ("idle", "walk"):
            bef_files = sorted(glob.glob(os.path.join(args.before_dir, cmp_anim, f"{cmp_anim}_*.png")))
            aft_list = loaded.get(cmp_anim, [])
            if not bef_files or len(bef_files) != len(aft_list):
                continue
            fps = next(spec[2] for spec in anim_specs if spec[0] == cmp_anim)
            pair_frames: list[Image.Image] = []
            for idx, (bf, (_, aft_im)) in enumerate(zip(bef_files, aft_list)):
                bef_im = Image.open(bf).convert("RGBA")
                t_bef = render_tile(bef_im, 4, label=f"BEFORE (raw): {cmp_anim}_{idx:02d}", sublabel="Raw SDXL (pre-Head-Lock)", baseline_y=args.baseline_y)
                t_aft = render_tile(aft_im, 4, label=f"AFTER (Head-Lock): {cmp_anim}_{idx:02d}", sublabel="Stabilized + Cleanup", baseline_y=args.baseline_y)
                pair = Image.new("RGB", (512 * 2 + 12, 512 + 8), (16, 18, 24))
                pair.paste(t_bef, (4, 4))
                pair.paste(t_aft, (520, 4))
                pair_frames.append(pair)
            cmp_gif = os.path.join(out_dir, f"{cid}_{cmp_anim}_before_after_4x.gif")
            save_loop_gif(pair_frames, cmp_gif, fps=fps)
            print(f"[preview] Saved Before/After GIF: {cmp_gif} ({os.path.getsize(cmp_gif)/1024.0:.1f} KB)")

        rows_data = []
        for cmp_anim in ("idle", "walk"):
            bef_files = sorted(glob.glob(os.path.join(args.before_dir, cmp_anim, f"{cmp_anim}_*.png")))
            aft_list = loaded.get(cmp_anim, [])
            if bef_files and len(bef_files) == len(aft_list):
                rows_data.append((f"{cmp_anim} BEFORE (raw)", [Image.open(bf).convert("RGBA") for bf in bef_files]))
                rows_data.append((f"{cmp_anim} AFTER (Head-Lock)", [im for _, im in aft_list]))

        if rows_data:
            sc = 2
            cp = 128 * sc
            cw = 160 + 6 * (cp + 8) + 8
            ch = 48 + len(rows_data) * (cp + 8) + 8
            ba_cmp = Image.new("RGB", (cw, ch), (18, 20, 28))
            dr = ImageDraw.Draw(ba_cmp)
            dr.text((14, 10), f"Fronteris '{cid}' Head-Lock Stabilization Before / After (2x Nearest)", fill=(248, 224, 152), font=f_title)
            for ri, (rtitle, rims) in enumerate(rows_data):
                ry = 48 + ri * (cp + 8)
                dr.rectangle([(8, ry), (152, ry + cp)], fill=(26, 30, 42), outline=(80, 92, 120))
                dr.text((14, ry + 18), rtitle.replace(" ", "\n"), fill=(240, 224, 175), font=load_font(14))
                for ci, im in enumerate(rims[:6]):
                    opaque, sh, sw, ymax = measure_frame(im)
                    tile = render_tile(im, sc, label=f"f{ci:02d}", sublabel=f"h={sh} px={opaque}", baseline_y=args.baseline_y)
                    ba_cmp.paste(tile, (160 + ci * (cp + 8), ry))
            ba_cmp_path = os.path.join(out_dir, f"{cid}_idle_walk_before_after_sheet.png")
            ba_cmp.save(ba_cmp_path)
            print(f"[preview] Saved Head-Lock Before/After sheet: {ba_cmp_path} ({ba_cmp.size[0]}x{ba_cmp.size[1]})")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
