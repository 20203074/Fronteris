#!/usr/bin/env python3
"""
Procedural 2.5D Pixel-Art Regional World Boss Sprite Generator (ZERO ComfyUI/SDXL).
Generates crisp 192x192 (rendered on a native 96x96 pixel grid -> Nearest 2x for sharp 2.5D texel density)
transparent PNG sprites with 1px native dark outlines (#17131e), rich multi-tone shading, and matching
sprite_meta.json + tangent-space base_normal.png (via generate_sprite_normals.py):
  1. game/assets/sprites/bosses/east_tusk_sovereign/base.png  (대지 뿔멧돼지 군주)
  2. game/assets/sprites/bosses/north_moss_warden/base.png    (고대 이끼 룬 수호자)

Users can hot-swap any boss simply by replacing base.png or dropping anims/anims.json in these folders.
"""

from __future__ import annotations

import json
import math
from pathlib import Path

import numpy as np
from PIL import Image

OUT_BASE = Path("d:/Fronteris/game/assets/sprites/bosses")
OUTLINE = (23, 19, 30, 255)


def put(buf: np.ndarray, x: int, y: int, col: tuple[int, int, int, int]) -> None:
    h, w, _ = buf.shape
    if 0 <= x < w and 0 <= y < h:
        buf[y, x] = col


def fill_ellipse(
    buf: np.ndarray,
    cx: float,
    cy: float,
    rx: float,
    ry: float,
    col_hi: tuple[int, int, int, int],
    col_mid: tuple[int, int, int, int],
    col_sh: tuple[int, int, int, int],
    dither_noise: float = 0.0,
) -> None:
    h, w, _ = buf.shape
    x0 = max(0, int(cx - rx - 1))
    x1 = min(w - 1, int(cx + rx + 1))
    y0 = max(0, int(cy - ry - 1))
    y1 = min(h - 1, int(cy + ry + 1))
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            nx = (x - cx) / max(0.5, rx)
            ny = (y - cy) / max(0.5, ry)
            d2 = nx * nx + ny * ny
            if d2 <= 1.0:
                # Top-left directional HD-2D light ramp
                lit = -nx * 0.45 - ny * 0.72
                if dither_noise > 0.0 and ((x + y) & 1) == 0:
                    lit += dither_noise
                if lit > 0.28:
                    buf[y, x] = col_hi
                elif lit < -0.22:
                    buf[y, x] = col_sh
                else:
                    buf[y, x] = col_mid


def fill_poly(buf: np.ndarray, pts: list[tuple[float, float]], col: tuple[int, int, int, int]) -> None:
    h, w, _ = buf.shape
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    x0 = max(0, int(min(xs)) - 1)
    x1 = min(w - 1, int(max(xs)) + 1)
    y0 = max(0, int(min(ys)) - 1)
    y1 = min(h - 1, int(max(ys)) + 1)
    n = len(pts)
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            inside = False
            j = n - 1
            for i in range(n):
                xi, yi = pts[i]
                xj, yj = pts[j]
                if ((yi > y) != (yj > y)) and (x < (xj - xi) * (y - yi) / ((yj - yi) + 1e-9) + xi):
                    inside = not inside
                j = i
            if inside:
                buf[y, x] = col


def add_pixel_outline(buf: np.ndarray, outline_col: tuple[int, int, int, int] = OUTLINE) -> np.ndarray:
    h, w, _ = buf.shape
    out = buf.copy()
    opaque = buf[:, :, 3] > 0
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if opaque[y, x]:
                continue
            if opaque[y - 1, x] or opaque[y + 1, x] or opaque[y, x - 1] or opaque[y, x + 1]:
                out[y, x] = outline_col
    return out


def draw_east_tusk_sovereign() -> Image.Image:
    """
    96x96 native pixel art -> 192x192 Nearest:
    Massive rock-armored East Frontier Boar Sovereign facing LEFT with mossy stone spine mane,
    gleaming golden-ivory curved tusks, glowing amber eyes & rugged hooves grounded at y=88 (-> 176).
    """
    buf = np.zeros((96, 96, 4), dtype=np.uint8)

    # Palette: rich earth-brown fur, mossy crag plates, gleaming gold tusks, glowing amber eyes
    fur_hi = (146, 96, 62, 255)
    fur_mid = (108, 66, 42, 255)
    fur_sh = (68, 41, 28, 255)
    fur_dk = (44, 27, 20, 255)

    rock_hi = (138, 134, 122, 255)
    rock_mid = (98, 95, 86, 255)
    rock_sh = (62, 60, 56, 255)

    moss_hi = (120, 174, 82, 255)
    moss_mid = (78, 126, 56, 255)
    moss_sh = (48, 82, 38, 255)

    tusk_hi = (255, 236, 158, 255)
    tusk_mid = (232, 186, 86, 255)
    tusk_sh = (168, 118, 42, 255)
    hoof_col = (40, 34, 38, 255)

    # Back legs (darker silhouette behind torso, grounded y=87)
    fill_ellipse(buf, 68, 76, 8.5, 11.5, fur_sh, fur_dk, fur_dk)
    fill_ellipse(buf, 34, 77, 7.5, 10.5, fur_sh, fur_dk, fur_dk)
    fill_poly(buf, [(62, 83), (74, 83), (75, 88), (61, 88)], hoof_col)
    fill_poly(buf, [(28, 84), (39, 84), (40, 88), (27, 88)], hoof_col)

    # Curled tufted tail on right rump
    fill_poly(buf, [(79, 54), (86, 48), (88, 52), (82, 58)], fur_mid)
    fill_ellipse(buf, 87, 47, 3.5, 3.2, moss_hi, moss_mid, moss_sh)

    # Hulking massive boar torso & humped shoulders
    fill_ellipse(buf, 54, 56, 28.0, 20.5, fur_hi, fur_mid, fur_sh, dither_noise=0.08)
    fill_ellipse(buf, 41, 49, 20.5, 19.0, fur_hi, fur_mid, fur_sh, dither_noise=0.06)

    # Craggy rocky earth-armor shoulder plates & mossy ridge along back/spine!
    rock_plates = [
        (36, 33, 9.5, 7.5),
        (48, 30, 11.5, 8.5),
        (60, 34, 10.5, 7.5),
        (70, 41, 8.0, 6.5),
        (45, 44, 10.5, 7.0),
        (62, 47, 9.0, 6.5),
    ]
    for rx, ry, rw, rh in rock_plates:
        fill_ellipse(buf, rx, ry, rw, rh, rock_hi, rock_mid, rock_sh, dither_noise=0.10)

    # Spiky jagged crag-mane peaks + lush emerald moss tufts on top of spine
    spikes = [
        [(30, 34), (35, 21), (42, 32)],
        [(41, 30), (48, 16), (56, 29)],
        [(54, 33), (62, 21), (68, 35)],
        [(65, 39), (73, 30), (77, 43)],
    ]
    for sp in spikes:
        fill_poly(buf, sp, rock_hi)
    moss_patches = [
        (36, 28, 5.5, 3.5),
        (49, 25, 7.0, 4.2),
        (61, 30, 6.0, 3.5),
        (43, 39, 6.0, 3.2),
        (59, 42, 5.5, 3.0),
    ]
    for mx, my, mw, mh in moss_patches:
        fill_ellipse(buf, mx, my, mw, mh, moss_hi, moss_mid, moss_sh, dither_noise=0.08)

    # Strong foreground legs with stone knee-guards (grounded cleanly at y=88)
    fill_ellipse(buf, 39, 75, 8.5, 11.5, fur_hi, fur_mid, fur_sh)
    fill_ellipse(buf, 62, 75, 8.5, 11.5, fur_hi, fur_mid, fur_sh)
    fill_ellipse(buf, 38, 71, 5.5, 4.0, rock_hi, rock_mid, rock_sh)
    fill_ellipse(buf, 61, 71, 5.5, 4.0, rock_hi, rock_mid, rock_sh)
    fill_poly(buf, [(31, 82), (45, 82), (46, 88), (30, 88)], hoof_col)
    fill_poly(buf, [(55, 82), (68, 82), (69, 88), (54, 88)], hoof_col)

    # Heavy charging boar head & snout facing LEFT
    fill_ellipse(buf, 27, 56, 15.0, 13.5, fur_hi, fur_mid, fur_sh)
    # Brow stone crest plate & notched ears
    fill_ellipse(buf, 31, 45, 10.5, 5.5, rock_hi, rock_mid, rock_sh)
    fill_poly(buf, [(32, 41), (38, 32), (41, 42)], fur_mid)
    # Flat rugged pig snout on left
    fill_ellipse(buf, 14, 61, 5.2, 6.2, (162, 108, 92, 255), (126, 78, 68, 255), (84, 50, 46, 255))
    put(buf, 12, 60, OUTLINE); put(buf, 12, 61, OUTLINE)
    put(buf, 15, 60, OUTLINE); put(buf, 15, 61, OUTLINE)

    # Fierce glowing golden-amber eye under heavy stone brow
    for dy in range(-2, 2):
        for dx in range(-3, 2):
            put(buf, 25 + dx, 52 + dy, OUTLINE)
    put(buf, 23, 52, (255, 160, 32, 255))
    put(buf, 24, 52, (255, 238, 128, 255))
    put(buf, 25, 52, (255, 192, 48, 255))
    put(buf, 24, 51, (255, 250, 200, 255))

    # Huge sweeping GLEAMING GOLDEN TUSKS (signature iconic boss silhouette!)
    # Far tusk (slightly behind snout)
    fill_poly(buf, [(15, 64), (7, 56), (6, 46), (10, 44), (13, 54), (19, 61)], tusk_sh)
    fill_poly(buf, [(14, 62), (8, 54), (7, 46), (10, 45), (12, 54), (17, 60)], tusk_mid)
    # Near main hero curved golden tusk sweeping forward & upward!
    fill_poly(buf, [(23, 66), (12, 63), (6, 54), (7, 41), (12, 37), (12, 48), (18, 57), (26, 60)], tusk_sh)
    fill_poly(buf, [(23, 64), (13, 61), (8, 53), (8, 42), (11, 39), (11, 49), (17, 57), (25, 60)], tusk_mid)
    fill_poly(buf, [(21, 62), (13, 59), (9, 52), (9, 43), (11, 40), (11, 48), (16, 56)], tusk_hi)
    # Secondary small cheek horn
    fill_poly(buf, [(29, 63), (24, 70), (28, 69), (33, 64)], tusk_mid)

    # Gold crown rune studs embedded into shoulder stone plates
    for gx, gy in [(48, 30), (36, 34), (60, 35)]:
        put(buf, gx, gy, tusk_hi)
        put(buf, gx + 1, gy, tusk_mid)
        put(buf, gx, gy + 1, tusk_mid)

    outlined = add_pixel_outline(buf, OUTLINE)
    img_96 = Image.fromarray(outlined, mode="RGBA")
    return img_96.resize((192, 192), Image.Resampling.NEAREST)


def draw_north_moss_warden() -> Image.Image:
    """
    96x96 native pixel art -> 192x192 Nearest:
    Monumental Ancient Moss Rune Warden (고대 이끼 룬 수호자):
    Weathered granite sentinel golem draped in emerald moss, floating rune shoulder shards,
    radiant cyan-jade chest rune heart, heavy ancient gauntlets & pillar legs grounded at y=88 (-> 176).
    """
    buf = np.zeros((96, 96, 4), dtype=np.uint8)

    stone_hi = (150, 158, 162, 255)
    stone_mid = (106, 114, 120, 255)
    stone_sh = (66, 72, 80, 255)
    stone_dk = (42, 46, 54, 255)

    moss_hi = (116, 178, 92, 255)
    moss_mid = (72, 128, 64, 255)
    moss_sh = (44, 82, 44, 255)

    rune_core = (212, 254, 255, 255)
    rune_hi = (104, 236, 255, 255)
    rune_mid = (46, 184, 224, 255)
    rune_sh = (24, 108, 148, 255)
    gold_trim = (214, 176, 86, 255)

    # Massive stone pillar legs planted firmly at y=88
    fill_poly(buf, [(32, 62), (44, 62), (43, 88), (29, 88)], stone_mid)
    fill_poly(buf, [(32, 62), (37, 62), (36, 88), (29, 88)], stone_hi)
    fill_poly(buf, [(41, 64), (44, 64), (43, 88), (40, 88)], stone_sh)

    fill_poly(buf, [(52, 62), (64, 62), (67, 88), (53, 88)], stone_mid)
    fill_poly(buf, [(52, 62), (57, 62), (58, 88), (53, 88)], stone_hi)
    fill_poly(buf, [(61, 64), (64, 64), (67, 88), (62, 88)], stone_sh)

    # Carved stone knee caps + cyan rune seams on shins
    fill_ellipse(buf, 37, 73, 6.2, 4.2, stone_hi, stone_mid, stone_sh)
    fill_ellipse(buf, 59, 73, 6.2, 4.2, stone_hi, stone_mid, stone_sh)
    for y in range(77, 85):
        put(buf, 36, y, rune_hi); put(buf, 37, y, rune_mid)
        put(buf, 59, y, rune_hi); put(buf, 60, y, rune_mid)

    # Waist keystone & carved loin slab
    fill_poly(buf, [(36, 54), (60, 54), (56, 67), (40, 67)], stone_sh)
    fill_poly(buf, [(43, 56), (53, 56), (51, 69), (45, 69)], stone_mid)
    for y in range(58, 67):
        put(buf, 48, y, rune_hi)

    # Broad monumental granite torso & chest armor plates
    fill_poly(buf, [(26, 30), (70, 30), (63, 57), (33, 57)], stone_mid)
    fill_poly(buf, [(26, 30), (46, 30), (44, 56), (33, 56)], stone_hi)
    fill_poly(buf, [(54, 30), (70, 30), (63, 57), (53, 57)], stone_sh)
    # Dark inner stone cavity housing the radiant cyan rune heart!
    fill_poly(buf, [(40, 35), (56, 35), (54, 50), (42, 50)], stone_dk)
    fill_ellipse(buf, 48, 42, 6.5, 6.8, rune_core, rune_hi, rune_mid)
    fill_ellipse(buf, 48, 42, 3.2, 3.6, rune_core, rune_core, rune_hi)
    # Carved golden-stone rib brackets framing the core
    fill_poly(buf, [(38, 37), (42, 37), (42, 48), (38, 46)], gold_trim)
    fill_poly(buf, [(54, 37), (58, 37), (58, 46), (54, 48)], gold_trim)

    # Towering massive monolithic pauldrons (shoulders) + emerald moss draping
    fill_ellipse(buf, 25, 34, 11.5, 9.5, stone_hi, stone_mid, stone_sh, dither_noise=0.06)
    fill_ellipse(buf, 71, 34, 11.5, 9.5, stone_mid, stone_sh, stone_dk, dither_noise=0.06)
    fill_ellipse(buf, 24, 29, 9.5, 4.8, moss_hi, moss_mid, moss_sh, dither_noise=0.08)
    fill_ellipse(buf, 71, 29, 9.0, 4.6, moss_hi, moss_mid, moss_sh, dither_noise=0.08)
    # Hanging moss vines cascading from shoulders
    for vx, vy, vl in [(17, 34, 10), (22, 36, 8), (28, 35, 7), (68, 35, 9), (75, 34, 11)]:
        for dy in range(vl):
            put(buf, vx, vy + dy, moss_hi if dy < 3 else (moss_mid if dy < vl - 2 else moss_sh))
            put(buf, vx + 1, vy + dy, moss_mid if dy < vl - 2 else moss_sh)

    # Heavy floating-joint granite forearms & giant stone fists
    fill_poly(buf, [(13, 45), (26, 45), (24, 71), (10, 69)], stone_mid)
    fill_poly(buf, [(13, 45), (19, 45), (17, 70), (10, 69)], stone_hi)
    fill_poly(buf, [(70, 45), (83, 45), (86, 69), (72, 71)], stone_mid)
    fill_poly(buf, [(77, 45), (83, 45), (86, 69), (80, 70)], stone_sh)
    # Cyan rune rings etched around massive stone gauntlets
    for x in range(13, 25):
        put(buf, x, 58, rune_hi); put(buf, x, 59, rune_mid)
    for x in range(72, 84):
        put(buf, x, 58, rune_hi); put(buf, x, 59, rune_mid)

    # Monolithic horned stone sentinel head + glowing cyan cyclops visor slit
    fill_poly(buf, [(39, 14), (57, 14), (59, 32), (37, 32)], stone_mid)
    fill_poly(buf, [(39, 14), (47, 14), (46, 32), (37, 32)], stone_hi)
    # Ancient temple crown horns & mossy forehead cap
    fill_poly(buf, [(36, 17), (33, 8), (41, 14)], stone_hi)
    fill_poly(buf, [(60, 17), (63, 8), (55, 14)], stone_sh)
    fill_ellipse(buf, 48, 15, 7.5, 3.2, moss_hi, moss_mid, moss_sh)
    # Visor dark slot & brilliant glowing cyan eyes
    for x in range(41, 56):
        put(buf, x, 22, OUTLINE); put(buf, x, 23, OUTLINE); put(buf, x, 24, OUTLINE)
    for x in range(42, 55):
        put(buf, x, 23, rune_hi if 44 <= x <= 52 else rune_mid)
    put(buf, 47, 23, rune_core); put(buf, 48, 23, rune_core); put(buf, 49, 23, rune_core)

    # Twin levitating ancient rune-stone shards orbiting above the shoulders!
    fill_poly(buf, [(12, 22), (16, 14), (20, 22), (16, 28)], stone_hi)
    put(buf, 16, 20, rune_core); put(buf, 16, 21, rune_hi); put(buf, 16, 22, rune_mid)
    fill_poly(buf, [(76, 22), (80, 14), (84, 22), (80, 28)], stone_mid)
    put(buf, 80, 20, rune_core); put(buf, 80, 21, rune_hi); put(buf, 80, 22, rune_mid)

    # Cracked rune veins across chest stone
    for cx, cy in [(36, 33), (37, 34), (38, 35), (60, 33), (59, 34), (58, 35)]:
        put(buf, cx, cy, rune_sh)

    outlined = add_pixel_outline(buf, OUTLINE)
    img_96 = Image.fromarray(outlined, mode="RGBA")
    return img_96.resize((192, 192), Image.Resampling.NEAREST)


def save_boss(boss_id: str, img: Image.Image, pixel_size: float, scale_y: float = 1.15) -> None:
    bdir = OUT_BASE / boss_id
    bdir.mkdir(parents=True, exist_ok=True)
    out_png = bdir / "base.png"
    img.save(out_png)
    meta = {
        "frameWidth": 192,
        "frameHeight": 192,
        "baselineY": 176,
        "pixelSize": pixel_size,
        "scaleY": scale_y,
        "defaultFacingRight": False,
    }
    (bdir / "sprite_meta.json").write_text(json.dumps(meta, indent=2), encoding="utf-8")
    print(f"[boss_sprite] Saved {out_png} (192x192, baselineY=176, pixelSize={pixel_size})")


def main() -> int:
    save_boss("east_tusk_sovereign", draw_east_tusk_sovereign(), pixel_size=0.0155)
    save_boss("north_moss_warden", draw_north_moss_warden(), pixel_size=0.0165)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
