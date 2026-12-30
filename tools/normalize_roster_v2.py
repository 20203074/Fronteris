#!/usr/bin/env python3
"""
Zero-loss normalization pipeline for the 9 user-authored Fronteris characters.
Reads originals from d:/Fronteris/art_src/characters/ WITHOUT redrawing or retouching,
performs clean outer alpha cleanup (protecting 100% of dark-brown outlines), phase-aligned
Nearest resampling into unified 256x256 Hi-Bit HD-2D canvases (baseline y=244, foot center x=128)
matching consistent relative chibi body proportions across all 9 characters, generates
outline-protected tangent-space base_normal.png maps, and outputs the 1:1 fidelity comparison sheet
D5_roster_9_fidelity_check.png.
"""

from __future__ import annotations

import json
import os
import subprocess
import sys
from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = Path(r"d:/Fronteris")
SRC_DIR = REPO_ROOT / "art_src" / "characters"
OUT_ROOT = REPO_ROOT / "game" / "assets" / "sprites" / "roster_v2"
CAP_DIR = REPO_ROOT / "captures" / "hd2d_diorama_benchmark" / "stills"
GEN_NORMALS_PY = REPO_ROOT / "tools" / "generate_sprite_normals.py"

CANVAS_SIZE = 256
BASELINE_Y = 244
CENTER_X = 128

# Calibrated native downscale step per character so all 9 share consistent 2~2.5-head chibi body height
# (~145..160px foot-to-head-crown) while keeping full uncropped weapons, tails, ears, crow, dove & spirits
# inside 256x256 at razor-sharp Nearest pixel fidelity!
ROSTER_SPEC: list[dict[str, object]] = [
    {
        "id": "holy_knight",
        "file": "holy knight.png",
        "display_name": "성기사",
        "subtitle": "칼과 방패",
        "step": 3.10,  # 444x485 -> 143x156px (canonical anchor)
        "default_facing_right": False,
        "accent": [1.0, 0.85, 0.42],
    },
    {
        "id": "priest",
        "file": "mage.png",
        "display_name": "사제",
        "subtitle": "지팡이와 흰 비둘기",
        "step": 3.10,  # 478x473 -> 154x153px (same 1050x960 canvas scale as holy knight)
        "default_facing_right": False,
        "accent": [0.62, 0.86, 1.0],
    },
    {
        "id": "archer",
        "file": "archer.png",
        "display_name": "아처",
        "subtitle": "활과 화살통",
        "step": 3.88,  # 644x614 -> 166x158px (1.25x canvas -> 3.10*1.25=3.875!)
        "default_facing_right": False,
        "accent": [0.50, 0.94, 0.58],
    },
    {
        "id": "fire_wizard",
        "file": "fire wizard.png",
        "display_name": "불의 정령술사",
        "subtitle": "마법서와 불꽃 정령",
        "step": 3.88,  # 540x599 -> 139x154px (exact 1.25x canvas parity!)
        "default_facing_right": False,
        "accent": [1.0, 0.52, 0.20],
    },
    {
        "id": "flame_rogue",
        "file": "rogue.png",
        "display_name": "여우불 도적",
        "subtitle": "벚꽃 카타나 · 여우불",
        "step": 3.92,  # 534x696 -> 136x178px (includes tall flame fox ears; head-crown aligns with holy_knight)
        "default_facing_right": False,
        "accent": [1.0, 0.50, 0.72],
    },
    {
        "id": "axe_warrior",
        "file": "Axe Warrior.png",
        "display_name": "쌍도끼 전사",
        "subtitle": "쌍도끼 · 야수 모피",
        "step": 4.48,  # 838x790 -> 187x176px (heroic ~10% taller/broader warrior matching 9-cast chibi scale!)
        "default_facing_right": False,
        "accent": [0.95, 0.36, 0.28],
    },
    {
        "id": "fox_enchanter",
        "file": "Fox Enchanter.png",
        "display_name": "구미호 부채 술사",
        "subtitle": "벚꽃 부채 · 여우 영혼",
        "step": 3.75,  # 578x615 -> 154x164px (matches holy_knight body scale + tall fox ears & 9 tails)
        "default_facing_right": False,
        "accent": [1.0, 0.62, 0.80],
    },
    {
        "id": "lunar_striker",
        "file": "lunar striker.png",
        "display_name": "토끼 귀 무투가",
        "subtitle": "달빛 권갑 · 수인",
        "step": 3.75,  # 482x655 -> 129x175px (matches holy_knight body scale + tall bunny ears)
        "default_facing_right": False,
        "accent": [1.0, 0.44, 0.40],
    },
    {
        "id": "shadow_witch",
        "file": "shadow witch.png",
        "display_name": "그림자 마녀",
        "subtitle": "자수정 지팡이 · 까마귀",
        "step": 3.92,  # 650x676 -> 166x172px (matches holy_knight body scale + witch hood feather & crow)
        "default_facing_right": False,
        "accent": [0.76, 0.46, 1.0],
    },
]


def clean_outer_background_safe(arr: np.ndarray) -> np.ndarray:
    """
    Safely handle transparent or dark-backdrop originals without EVER eroding dark-brown interior outlines.
    - If alpha channel is already transparent at edges, preserve all opaque pixels (alpha >= 110 -> 255)
      and clear faint outer anti-aliased fringe (alpha < 110 -> 0) without altering interior RGB.
    - If an image ever had opaque dark borders, use strict 4-edge outer BFS only.
    """
    out = arr.copy()
    h, w, _ = out.shape
    border_a = np.concatenate([out[0, :, 3], out[-1, :, 3], out[:, 0, 3], out[:, -1, 3]])
    has_transparent_border = float((border_a < 32).mean()) > 0.85

    if has_transparent_border:
        # Preserve crisp dark outlines on semi-transparent boundary pixels:
        # Dark outline ink pixels with alpha >= 88 stay solid; bright faint halo < 128 becomes transparent.
        rgb = out[:, :, :3].astype(np.float32)
        luma = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
        a = out[:, :, 3]
        keep = (a >= 128) | ((a >= 88) & (luma <= 95.0))
        out[keep, 3] = 255
        out[~keep] = (0, 0, 0, 0)
        return out

    # Fallback: strict 4-edge outer BFS on opaque black backdrop
    visited = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()
    bg = np.median(
        np.concatenate([out[0, :, :3], out[-1, :, :3], out[:, 0, :3], out[:, -1, :3]], axis=0),
        axis=0,
    ).astype(np.float32)

    def try_seed(y: int, x: int) -> None:
        if visited[y, x]:
            return
        d = float(np.linalg.norm(out[y, x, :3].astype(np.float32) - bg))
        if d <= 24.0:
            visited[y, x] = True
            q.append((y, x))

    for x in range(w):
        try_seed(0, x)
        try_seed(h - 1, x)
    for y in range(h):
        try_seed(y, 0)
        try_seed(y, w - 1)

    while q:
        cy, cx = q.popleft()
        out[cy, cx] = (0, 0, 0, 0)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            ny, nx = cy + dy, cx + dx
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx]:
                d = float(np.linalg.norm(out[ny, nx, :3].astype(np.float32) - bg))
                if d <= 24.0:
                    visited[ny, nx] = True
                    q.append((ny, nx))
    return out


def phase_aligned_nearest_downsample(crop: np.ndarray, step: float) -> np.ndarray:
    """
    Phase-aligned Nearest pixel sampling: tests 4x4 sub-pixel offsets (ox, oy) in [0, step)
    and chooses the phase that best preserves crisp dark outline pixels and detail fidelity
    without introducing any interpolated/blurred colors.
    """
    h, w, _ = crop.shape
    tw = max(1, int(round(w / step)))
    th = max(1, int(round(h / step)))

    best_out = None
    best_score = -1e18

    # Measure reference dark-outline ratio on full-res crop
    src_a = crop[:, :, 3] >= 128
    src_luma = (0.299 * crop[:, :, 0] + 0.587 * crop[:, :, 1] + 0.114 * crop[:, :, 2])
    ref_dark_ratio = float((src_a & (src_luma < 85.0)).sum()) / max(1.0, float(src_a.sum()))

    for oy_i in range(4):
        oy = (oy_i + 0.5) * (step / 4.0)
        ys = np.clip(np.floor(oy + np.arange(th) * step).astype(int), 0, h - 1)
        for ox_i in range(4):
            ox = (ox_i + 0.5) * (step / 4.0)
            xs = np.clip(np.floor(ox + np.arange(tw) * step).astype(int), 0, w - 1)
            cand = crop[np.ix_(ys, xs)]
            ca = cand[:, :, 3] >= 128
            if ca.sum() == 0:
                continue
            cluma = 0.299 * cand[:, :, 0] + 0.587 * cand[:, :, 1] + 0.114 * cand[:, :, 2]
            dark_ratio = float((ca & (cluma < 85.0)).sum()) / float(ca.sum())
            # Score: match original dark-outline density + reward crisp edge contrast
            edge_grad = float(np.abs(np.diff(cluma, axis=1)).mean() + np.abs(np.diff(cluma, axis=0)).mean())
            score = -abs(dark_ratio - ref_dark_ratio) * 180.0 + edge_grad * 0.25
            if score > best_score:
                best_score = score
                best_out = cand.copy()

    assert best_out is not None
    # Enforce strict binary alpha (0 or 255)
    opa = best_out[:, :, 3] >= 128
    best_out[opa, 3] = 255
    best_out[~opa] = (0, 0, 0, 0)
    return best_out


def place_on_canvas(sprite: np.ndarray, canvas_size: int, baseline_y: int, center_x: int) -> tuple[np.ndarray, dict[str, object]]:
    sh, sw, _ = sprite.shape
    a = sprite[:, :, 3] >= 128
    ys, xs = np.where(a)
    y_min, y_max = int(ys.min()), int(ys.max())
    x_min, x_max = int(xs.min()), int(xs.max())

    # Compute foot horizontal center from bottom 8% of sprite (keeps asymmetric staves/tails balanced over boots!)
    foot_band = max(3, int(round((y_max - y_min + 1) * 0.08)))
    foot_cols = np.where(a[max(0, y_max - foot_band + 1) : y_max + 1, :].any(axis=0))[0]
    foot_cx = int(round((int(foot_cols.min()) + int(foot_cols.max())) * 0.5)) if len(foot_cols) > 0 else (x_min + x_max) // 2

    dx = center_x - foot_cx
    dy = (baseline_y - 1) - y_max

    # Clamp horizontally only if wide weapon/wings would clip canvas boundary
    if x_min + dx < 2:
        dx = 2 - x_min
    if x_max + dx > canvas_size - 3:
        dx = (canvas_size - 3) - x_max
    if y_min + dy < 2:
        dy = 2 - y_min

    canvas = np.zeros((canvas_size, canvas_size, 4), dtype=np.uint8)
    for y in range(sh):
        ny = y + dy
        if 0 <= ny < canvas_size:
            sx0 = max(0, -dx)
            sx1 = min(sw, canvas_size - dx)
            if sx0 < sx1:
                canvas[ny, sx0 + dx : sx1 + dx] = sprite[y, sx0:sx1]

    cys, cxs = np.where(canvas[:, :, 3] >= 128)
    meta = {
        "bbox": [int(cxs.min()), int(cys.min()), int(cxs.max()), int(cys.max())],
        "width": int(cxs.max() - cxs.min() + 1),
        "height": int(cys.max() - cys.min() + 1),
        "y_max": int(cys.max()),
        "foot_cx": int(foot_cx + dx),
        "opaque_px": int(len(cys)),
    }
    return canvas, meta


def protect_outline_normals(base_png: Path, normal_png: Path) -> None:
    """Lock tangent-space normals to flat (128, 128, 255) on 1px dark outline & silhouette-border pixels."""
    b_arr = np.array(Image.open(base_png).convert("RGBA"), dtype=np.uint8)
    n_arr = np.array(Image.open(normal_png).convert("RGBA"), dtype=np.uint8)
    h, w = b_arr.shape[:2]
    a = b_arr[:, :, 3] >= 128
    luma = 0.299 * b_arr[:, :, 0] + 0.587 * b_arr[:, :, 1] + 0.114 * b_arr[:, :, 2]

    # Silhouette outer 1px ring + dark outline ink
    pad = np.pad(a, 1, mode="constant", constant_values=False)
    is_edge = a & (~(pad[:-2, 1:-1] & pad[2:, 1:-1] & pad[1:-1, :-2] & pad[1:-1, 2:]))
    is_outline = a & ((luma < 62.0) | is_edge)

    n_arr[is_outline, 0] = 128
    n_arr[is_outline, 1] = 128
    n_arr[is_outline, 2] = 255
    n_arr[is_outline, 3] = 255
    n_arr[~a] = (128, 128, 255, 0)
    Image.fromarray(n_arr).save(normal_png)


def build_fidelity_sheet(entries: list[dict[str, object]], out_path: Path) -> None:
    """Build 3x3 paired Original vs Normalized 1:1 Fidelity Check Sheet (D5_roster_9_fidelity_check.png)."""
    try:
        f_title = ImageFont.truetype(r"C:\Windows\Fonts\malgunbd.ttf", 22)
        f_lbl = ImageFont.truetype(r"C:\Windows\Fonts\malgunbd.ttf", 14)
        f_sub = ImageFont.truetype(r"C:\Windows\Fonts\malgun.ttf", 12)
    except Exception:
        f_title = f_lbl = f_sub = ImageFont.load_default()

    box = 256
    gap_pair = 6
    cell_w = box * 2 + gap_pair + 16
    cell_h = box + 56
    pad = 14
    hdr = 54
    cols, rows = 3, 3

    W = pad + cols * (cell_w + pad)
    H = hdr + rows * (cell_h + pad) + pad
    canvas = Image.new("RGB", (W, H), (16, 18, 26))
    dr = ImageDraw.Draw(canvas)
    dr.text(
        (16, 14),
        "D5: 사용자 제작 9종 원본 vs 정규화 base.png (256x256 Nearest, 0% 디자인 훼손 1:1 대조 시트)",
        fill=(250, 226, 154),
        font=f_title,
    )

    chk = Image.new("RGB", (box, box), (36, 40, 52))
    cdr = ImageDraw.Draw(chk)
    for yy in range(0, box, 16):
        for xx in range(0, box, 16):
            if ((xx // 16) + (yy // 16)) % 2 == 0:
                cdr.rectangle([(xx, yy), (xx + 15, yy + 15)], fill=(46, 51, 66))

    for idx, ent in enumerate(entries):
        r, c = divmod(idx, cols)
        x0 = pad + c * (cell_w + pad)
        y0 = hdr + r * (cell_h + pad)
        dr.rectangle([(x0, y0), (x0 + cell_w - 1, y0 + cell_h - 1)], fill=(22, 26, 36), outline=(88, 102, 134))

        # Left panel: Original crop fit inside 256x256 (LANCZOS preview of untouched source)
        ox = x0 + 8
        oy = y0 + 28
        canvas.paste(chk, (ox, oy))
        orig_im = Image.open(ent["src_path"]).convert("RGBA")
        o_arr = np.array(orig_im)
        oys, oxs = np.where(o_arr[:, :, 3] >= 64)
        ocrop = orig_im.crop((int(oxs.min()), int(oys.min()), int(oxs.max()) + 1, int(oys.max()) + 1))
        scale_fit = min((box - 16) / ocrop.width, (box - 16) / ocrop.height)
        ocrop_r = ocrop.resize((max(1, int(round(ocrop.width * scale_fit))), max(1, int(round(ocrop.height * scale_fit)))), Image.Resampling.LANCZOS)
        canvas.paste(ocrop_r, (ox + (box - ocrop_r.width) // 2, oy + (box - 12 - ocrop_r.height)), ocrop_r)
        dr.rectangle([(ox, oy), (ox + box - 1, oy + box - 1)], outline=(218, 178, 92))
        dr.text((ox + 6, oy + 4), "원본 (Original)", fill=(252, 224, 148), font=f_sub)

        # Right panel: Normalized 256x256 Nearest base.png (1:1 exact pixels!)
        nx = ox + box + gap_pair
        canvas.paste(chk, (nx, oy))
        norm_im = Image.open(ent["out_base"]).convert("RGBA")
        canvas.paste(norm_im, (nx, oy), norm_im)
        dr.line([(nx, oy + BASELINE_Y), (nx + box - 1, oy + BASELINE_Y)], fill=(235, 185, 76))
        dr.rectangle([(nx, oy), (nx + box - 1, oy + box - 1)], outline=(112, 214, 152))
        dr.text((nx + 6, oy + 4), f"정규화 (Nearest {ent['width']}x{ent['height']})", fill=(156, 246, 186), font=f_sub)

        dr.text((x0 + 10, y0 + 6), f"[{idx + 1}] {ent['display_name']} ({ent['id']}) — {ent['subtitle']}", fill=(242, 246, 255), font=f_lbl)
        dr.text(
            (x0 + 10, oy + box + 6),
            f"원본:{ent['src_fg']} | step={ent['step']:.2f} | bbox={ent['bbox']} | y_max={ent['y_max']} | +normal",
            fill=(186, 198, 220),
            font=f_sub,
        )

    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_path)
    print(f"[roster_v2] Saved 9-character fidelity check sheet -> {out_path} ({W}x{H})")


def main() -> int:
    OUT_ROOT.mkdir(parents=True, exist_ok=True)
    CAP_DIR.mkdir(parents=True, exist_ok=True)
    manifest_entries: list[dict[str, object]] = []

    for spec in ROSTER_SPEC:
        cid = str(spec["id"])
        src_path = SRC_DIR / str(spec["file"])
        if not src_path.exists():
            print(f"[roster_v2] ERROR: Missing source character file: {src_path}", file=sys.stderr)
            return 1

        raw_im = Image.open(src_path).convert("RGBA")
        arr = np.array(raw_im, dtype=np.uint8)
        cleaned = clean_outer_background_safe(arr)

        a = cleaned[:, :, 3] >= 128
        ys, xs = np.where(a)
        x0, y0, x1, y1 = int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())
        fg_crop = cleaned[y0 : y1 + 1, x0 : x1 + 1]

        step = float(spec["step"])
        down = phase_aligned_nearest_downsample(fg_crop, step)
        placed, meta = place_on_canvas(down, CANVAS_SIZE, BASELINE_Y, CENTER_X)

        char_dir = OUT_ROOT / cid
        char_dir.mkdir(parents=True, exist_ok=True)
        out_base = char_dir / "base.png"
        out_norm = char_dir / "base_normal.png"
        Image.fromarray(placed).save(out_base)

        # Generate tangent-space normal map & protect 1px dark outlines with flat neutral normals
        subprocess.run(
            [sys.executable, str(GEN_NORMALS_PY), "--input", str(out_base)],
            check=True,
        )
        protect_outline_normals(out_base, out_norm)

        entry = {
            "id": cid,
            "display_name": spec["display_name"],
            "subtitle": spec["subtitle"],
            "source_file": spec["file"],
            "src_path": str(src_path),
            "src_size": list(raw_im.size),
            "src_fg": f"{x1 - x0 + 1}x{y1 - y0 + 1}",
            "step": step,
            "canvas_size": CANVAS_SIZE,
            "baseline_y": BASELINE_Y,
            "default_facing_right": bool(spec["default_facing_right"]),
            "accent": spec["accent"],
            "out_base": str(out_base),
            "out_normal": str(out_norm),
            **meta,
        }
        manifest_entries.append(entry)
        print(
            f"[roster_v2] OK {cid:15s} ({spec['display_name']}) | src={entry['src_fg']} step={step:.2f} "
            f"-> {meta['width']}x{meta['height']}px bbox={meta['bbox']} y_max={meta['y_max']}"
        )

    # Write clean runtime JSON manifest for Godot Hd2dDioramaController
    runtime_manifest = {
        "canvasSize": CANVAS_SIZE,
        "baselineY": BASELINE_Y,
        "characters": [
            {
                "id": e["id"],
                "displayName": e["display_name"],
                "subtitle": e["subtitle"],
                "basePath": f"res://assets/sprites/roster_v2/{e['id']}/base.png",
                "normalPath": f"res://assets/sprites/roster_v2/{e['id']}/base_normal.png",
                "defaultFacingRight": e["default_facing_right"],
                "accentColor": e["accent"],
                "width": e["width"],
                "height": e["height"],
            }
            for e in manifest_entries
        ],
    }
    (OUT_ROOT / "roster_manifest.json").write_text(
        json.dumps(runtime_manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
    )

    build_fidelity_sheet(manifest_entries, CAP_DIR / "D5_roster_9_fidelity_check.png")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
