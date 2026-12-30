#!/usr/bin/env python3
"""
Generate Octopath Traveler 0 / Elliot HD-2D muted earthy pixel-art PBR textures (128x128 seamless)
and external StandardMaterial3D (.tres) files for hd2d_diorama_benchmark.tscn.

All textures go to:   d:/Fronteris/game/assets/textures/diorama/
All materials go to:  d:/Fronteris/game/assets/materials/diorama/
Zero inline textures/materials in .tscn — 100% external PNG hot-swap compliant!
"""

from __future__ import annotations

import math
from pathlib import Path
import numpy as np
from PIL import Image

REPO_ROOT = Path(r"d:/Fronteris")
TEX_DIR = REPO_ROOT / "game" / "assets" / "textures" / "diorama"
MAT_DIR = REPO_ROOT / "game" / "assets" / "materials" / "diorama"
SHADER_DIR = REPO_ROOT / "game" / "assets" / "shaders"
S = 128


def hash2(ix: np.ndarray, iy: np.ndarray, seed: int) -> np.ndarray:
    n = (ix * 374761393 + iy * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    n = (n ^ (n >> 13)) * 1274126177 & 0xFFFFFFFF
    return ((n ^ (n >> 16)) & 0xFFFFFF) / float(0x1000000)


def tile_value_noise(size: int, freq: int, seed: int) -> np.ndarray:
    u = np.arange(size, dtype=np.float32) * (freq / float(size))
    v = np.arange(size, dtype=np.float32) * (freq / float(size))
    gx, gy = np.meshgrid(u, v)
    x0 = np.floor(gx).astype(np.int64) % freq
    y0 = np.floor(gy).astype(np.int64) % freq
    x1 = (x0 + 1) % freq
    y1 = (y0 + 1) % freq
    fx = gx - np.floor(gx)
    fy = gy - np.floor(gy)
    sx = fx * fx * (3.0 - 2.0 * fx)
    sy = fy * fy * (3.0 - 2.0 * fy)
    n00 = hash2(x0, y0, seed)
    n10 = hash2(x1, y0, seed)
    n01 = hash2(x0, y1, seed)
    n11 = hash2(x1, y1, seed)
    nx0 = n00 * (1.0 - sx) + n10 * sx
    nx1 = n01 * (1.0 - sx) + n11 * sx
    return (nx0 * (1.0 - sy) + nx1 * sy).astype(np.float32)


def fbm_tile(size: int, base_freq: int, octaves: int, seed: int) -> np.ndarray:
    acc = np.zeros((size, size), dtype=np.float32)
    amp = 1.0
    norm = 0.0
    for i in range(octaves):
        acc += tile_value_noise(size, base_freq * (2 ** i), seed + i * 31) * amp
        norm += amp
        amp *= 0.5
    return acc / norm


def quantize_pixel(arr: np.ndarray, block: int = 2) -> np.ndarray:
    if block <= 1:
        return arr
    h, w = arr.shape[:2]
    if arr.ndim == 2:
        small = arr.reshape(h // block, block, w // block, block).mean(axis=(1, 3))
        return np.repeat(np.repeat(small, block, axis=0), block, axis=1)
    small = arr.reshape(h // block, block, w // block, block, arr.shape[2]).mean(axis=(1, 3))
    return np.repeat(np.repeat(small, block, axis=0), block, axis=1)


def height_to_normal(height: np.ndarray, strength: float = 2.6) -> np.ndarray:
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nx = -gx
    ny = -gy
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    rgb = np.stack([(nx * inv * 0.5 + 0.5), (ny * inv * 0.5 + 0.5), (nz * inv * 0.5 + 0.5)], axis=2)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def save_pbr_set(name: str, albedo: np.ndarray, height: np.ndarray, rough: np.ndarray, normal_strength: float = 2.6, emission: np.ndarray | None = None) -> None:
    TEX_DIR.mkdir(parents=True, exist_ok=True)
    alb_u8 = np.clip(albedo * 255.0, 0, 255).astype(np.uint8)
    nrm_u8 = height_to_normal(height, strength=normal_strength)
    rgh_u8 = np.clip(rough * 255.0, 0, 255).astype(np.uint8)
    Image.fromarray(alb_u8, "RGB").save(TEX_DIR / f"{name}_albedo.png")
    Image.fromarray(nrm_u8, "RGB").save(TEX_DIR / f"{name}_normal.png")
    Image.fromarray(rgh_u8, "L").save(TEX_DIR / f"{name}_roughness.png")
    if emission is not None:
        em_u8 = np.clip(emission * 255.0, 0, 255).astype(np.uint8)
        Image.fromarray(em_u8, "RGB").save(TEX_DIR / f"{name}_emission.png")


def write_tres_material(
    mat_name: str,
    tex_name: str,
    roughness: float = 0.92,
    metallic: float = 0.0,
    normal_scale: float = 1.05,
    uv_scale: tuple[float, float, float] = (1.0, 1.0, 1.0),
    has_emission: bool = False,
    emission_energy: float = 2.4,
    cull_disabled: bool = False,
) -> None:
    MAT_DIR.mkdir(parents=True, exist_ok=True)
    ext_lines = [
        f'[ext_resource type="Texture2D" path="res://assets/textures/diorama/{tex_name}_albedo.png" id="1_alb"]',
        f'[ext_resource type="Texture2D" path="res://assets/textures/diorama/{tex_name}_normal.png" id="2_nrm"]',
        f'[ext_resource type="Texture2D" path="res://assets/textures/diorama/{tex_name}_roughness.png" id="3_rgh"]',
    ]
    if has_emission:
        ext_lines.append(f'[ext_resource type="Texture2D" path="res://assets/textures/diorama/{tex_name}_emission.png" id="4_em"]')

    body = [
        f'[gd_resource type="StandardMaterial3D" format=3]',
        "",
        *ext_lines,
        "",
        "[resource]",
        "albedo_texture = ExtResource(\"1_alb\")",
        f"metallic = {metallic:.3f}",
        f"roughness = {roughness:.3f}",
        "roughness_texture = ExtResource(\"3_rgh\")",
        "normal_enabled = true",
        f"normal_scale = {normal_scale:.3f}",
        "normal_texture = ExtResource(\"2_nrm\")",
        "texture_filter = 0",
    ]
    if cull_disabled:
        body.append("cull_mode = 2")
    if uv_scale != (1.0, 1.0, 1.0):
        body.append(f"uv1_scale = Vector3({uv_scale[0]:.3f}, {uv_scale[1]:.3f}, {uv_scale[2]:.3f})")
    if has_emission:
        body.extend([
            "emission_enabled = true",
            "emission_texture = ExtResource(\"4_em\")",
            f"emission_energy_multiplier = {emission_energy:.3f}",
        ])
    (MAT_DIR / f"{mat_name}.tres").write_text("\n".join(body) + "\n", encoding="utf-8")


def gen_cobble() -> None:
    # Muted warm slate-taupe European village cobbles with mossy earthen crevices (25-35% calmer chroma!)
    n1 = fbm_tile(S, 8, 3, 101)
    n2 = fbm_tile(S, 16, 2, 107)
    alb = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.zeros((S, S), dtype=np.float32)
    rgh = np.zeros((S, S), dtype=np.float32)

    rows = 8
    rh = S // rows
    for r in range(rows):
        y0, y1 = r * rh, (r + 1) * rh
        cols = 6 if r % 2 == 0 else 7
        offset = (r * 11) % S
        cw = S / float(cols)
        for c in range(cols):
            seed_val = hash2(np.array([c]), np.array([r]), 313)[0]
            # Warm muted taupe-grey / soft ochre-slate stone tone
            base = np.array([0.39, 0.36, 0.33], dtype=np.float32) + np.array([
                (seed_val - 0.5) * 0.11,
                (seed_val - 0.5) * 0.09,
                (0.5 - seed_val) * 0.07,
            ], dtype=np.float32)
            for y in range(y0, y1):
                vy = (y - y0 + 0.5) / rh
                for dx in range(int(math.ceil(cw))):
                    x = int((offset + int(c * cw) + dx) % S)
                    vx = (dx + 0.5) / cw
                    edge = min(vx, 1.0 - vx, vy, 1.0 - vy)
                    wobble = (n2[y, x] - 0.5) * 0.08
                    e = edge + wobble
                    if e < 0.085:
                        # Deep earthen/moss mortar gap
                        moss = max(0.0, n1[y, x] - 0.52) * 1.4
                        alb[y, x] = np.array([0.16, 0.155, 0.14]) * (1.0 - moss * 0.55) + np.array([0.18, 0.23, 0.13]) * (moss * 0.55)
                        hgt[y, x] = 0.12
                        rgh[y, x] = 0.96
                    else:
                        bevel = min(1.0, (e - 0.085) / 0.14)
                        speck = (n1[y, x] - 0.5) * 0.10 + (n2[y, x] - 0.5) * 0.06
                        alb[y, x] = np.clip(base * (0.82 + 0.22 * bevel) + speck, 0.08, 0.72)
                        hgt[y, x] = 0.42 + 0.48 * bevel + (n2[y, x] - 0.5) * 0.08
                        rgh[y, x] = 0.86 - 0.24 * bevel + (n1[y, x] - 0.5) * 0.10

    alb = quantize_pixel(alb, 2)
    hgt = quantize_pixel(hgt, 2)
    rgh = quantize_pixel(rgh, 2)
    save_pbr_set("cobble", alb, hgt, rgh, normal_strength=3.0)
    write_tres_material("mat_diorama_cobble", "cobble", roughness=0.88, normal_scale=1.15)


def gen_dirt() -> None:
    # Warm compacted umber-ochre village lane soil with scattered tiny pebbles
    n1 = fbm_tile(S, 8, 3, 201)
    n2 = fbm_tile(S, 16, 3, 211)
    peb = tile_value_noise(S, 32, 223)
    base_lo = np.array([0.27, 0.21, 0.16], dtype=np.float32)
    base_hi = np.array([0.41, 0.33, 0.24], dtype=np.float32)
    t = np.clip(n1 * 0.7 + n2 * 0.3, 0.0, 1.0)[..., None]
    alb = base_lo * (1.0 - t) + base_hi * t
    peb_mask = peb > 0.86
    alb[peb_mask] = np.array([0.46, 0.42, 0.37], dtype=np.float32)
    hgt = n1 * 0.55 + n2 * 0.30 + peb_mask.astype(np.float32) * 0.25
    rgh = np.clip(0.95 - peb_mask.astype(np.float32) * 0.18 + (n2 - 0.5) * 0.08, 0.68, 0.98)
    save_pbr_set("dirt", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.2)
    write_tres_material("mat_diorama_dirt", "dirt", roughness=0.95, normal_scale=0.95)


def gen_grass() -> None:
    # Deep calm Octopath olive-forest grass (30% muted vs bright neon green so chibi characters pop!)
    n1 = fbm_tile(S, 8, 3, 301)
    n2 = fbm_tile(S, 16, 3, 313)
    blades = tile_value_noise(S, 32, 331)
    c_deep = np.array([0.16, 0.23, 0.13], dtype=np.float32)
    c_mid = np.array([0.24, 0.31, 0.16], dtype=np.float32)
    c_dry = np.array([0.33, 0.34, 0.19], dtype=np.float32)
    t = np.clip(n1 * 0.65 + n2 * 0.35, 0.0, 1.0)[..., None]
    alb = c_deep * (1.0 - t) + c_mid * t
    tuft = (blades > 0.68)[..., None]
    alb = np.where(tuft, alb * 0.62 + c_dry * 0.38, alb)
    hgt = n1 * 0.45 + blades * 0.55
    rgh = np.clip(0.92 - blades * 0.10, 0.78, 0.98)
    save_pbr_set("grass", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.2)
    write_tres_material("mat_diorama_grass", "grass", roughness=0.94, normal_scale=0.95)


def gen_stone_wall() -> None:
    # Dressed medieval limestone ashlar blocks for retaining wall, bridge, stairs, foundations & well
    n1 = fbm_tile(S, 8, 3, 401)
    n2 = fbm_tile(S, 16, 2, 409)
    alb = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.zeros((S, S), dtype=np.float32)
    rgh = np.zeros((S, S), dtype=np.float32)
    rows = 6
    rh = S // rows
    for r in range(rows):
        y0, y1 = r * rh, (r + 1) * rh if r < rows - 1 else S
        cols = 4
        cw = S // cols
        off = (r % 2) * (cw // 2)
        for c in range(cols):
            sv = hash2(np.array([c]), np.array([r]), 419)[0]
            col = np.array([0.43, 0.40, 0.36], dtype=np.float32) + np.array([(sv - 0.5) * 0.10, (sv - 0.5) * 0.09, (0.5 - sv) * 0.06])
            for y in range(y0, y1):
                vy = (y - y0 + 0.5) / float(y1 - y0)
                for dx in range(cw):
                    x = (off + c * cw + dx) % S
                    vx = (dx + 0.5) / float(cw)
                    edge = min(vx, 1.0 - vx, vy, 1.0 - vy) + (n2[y, x] - 0.5) * 0.04
                    if edge < 0.07:
                        alb[y, x] = np.array([0.17, 0.16, 0.145], dtype=np.float32)
                        hgt[y, x] = 0.10
                        rgh[y, x] = 0.96
                    else:
                        bev = min(1.0, (edge - 0.07) / 0.12)
                        moss = max(0.0, n1[y, x] - 0.64) * 1.4
                        c_px = col * (0.86 + 0.18 * bev) + (n2[y, x] - 0.5) * 0.07
                        c_px = c_px * (1.0 - moss * 0.45) + np.array([0.19, 0.24, 0.14]) * (moss * 0.45)
                        alb[y, x] = np.clip(c_px, 0.10, 0.72)
                        hgt[y, x] = 0.48 + 0.45 * bev + (n2[y, x] - 0.5) * 0.06
                        rgh[y, x] = 0.88 - 0.14 * bev
    save_pbr_set("stone_wall", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=3.1)
    write_tres_material("mat_diorama_stone_wall", "stone_wall", roughness=0.90, normal_scale=1.20)


def gen_cliff_rock() -> None:
    # Stratified mossy mountain cliff rock — heavy cool-warm slate brown with horizontal strata & moss fissures
    n_h = fbm_tile(S, 4, 4, 501)
    n_s = fbm_tile(S, 8, 3, 509)
    yy = np.linspace(0, 1, S, endpoint=False)[:, None]
    strata = 0.5 + 0.5 * np.sin((yy * 6.0 + n_h * 1.4) * math.tau)
    c_dark = np.array([0.21, 0.20, 0.19], dtype=np.float32)
    c_mid = np.array([0.33, 0.30, 0.27], dtype=np.float32)
    c_moss = np.array([0.18, 0.24, 0.14], dtype=np.float32)
    t = np.clip(strata * 0.55 + n_s * 0.45, 0.0, 1.0)[..., None]
    alb = c_dark * (1.0 - t) + c_mid * t
    moss_m = np.clip((n_h - 0.56) * 3.0, 0.0, 0.60)[..., None]
    alb = alb * (1.0 - moss_m) + c_moss * moss_m
    hgt = np.clip(strata * 0.55 + n_s * 0.45, 0.0, 1.0)
    rgh = np.clip(0.94 - strata * 0.10, 0.78, 0.98)
    save_pbr_set("cliff_rock", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=3.4)
    write_tres_material("mat_diorama_cliff_rock", "cliff_rock", roughness=0.94, normal_scale=1.25)


def gen_plaster() -> None:
    # Warm aged cream-parchment half-timber cottage stucco with subtle trowel texture & warm patina
    n1 = fbm_tile(S, 8, 3, 601)
    n2 = fbm_tile(S, 16, 3, 607)
    base = np.array([0.62, 0.56, 0.47], dtype=np.float32)
    shade = np.array([0.50, 0.44, 0.36], dtype=np.float32)
    t = np.clip(n1 * 0.65 + n2 * 0.35, 0.0, 1.0)[..., None]
    alb = shade * (1.0 - t) + base * t
    hgt = 0.5 + (n2 - 0.5) * 0.35
    rgh = np.clip(0.90 + (n1 - 0.5) * 0.10, 0.80, 0.97)
    save_pbr_set("plaster", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=1.5)
    write_tres_material("mat_diorama_plaster", "plaster", roughness=0.92, normal_scale=0.80)


def gen_timber() -> None:
    # Rich dark espresso-walnut medieval timber beams, rafters, doors, bridge decking & barrel staves
    n_grain = fbm_tile(S, 16, 3, 701)
    n_knot = fbm_tile(S, 6, 2, 709)
    xx = np.linspace(0, 1, S, endpoint=False)[None, :]
    grain = 0.5 + 0.5 * np.sin((xx * 18.0 + n_knot * 2.2) * math.tau)
    c_dark = np.array([0.17, 0.12, 0.085], dtype=np.float32)
    c_mid = np.array([0.29, 0.21, 0.145], dtype=np.float32)
    t = np.clip(grain * 0.55 + n_grain * 0.45, 0.0, 1.0)[..., None]
    alb = c_dark * (1.0 - t) + c_mid * t
    # Plank seams every 32px
    for x in (0, 1, 32, 33, 64, 65, 96, 97):
        alb[:, x] *= 0.52
    hgt = np.clip(grain * 0.5 + n_grain * 0.5, 0.0, 1.0)
    for x in (0, 1, 32, 33, 64, 65, 96, 97):
        hgt[:, x] = 0.12
    rgh = np.clip(0.84 - grain * 0.12, 0.68, 0.94)
    save_pbr_set("timber", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.5)
    write_tres_material("mat_diorama_timber", "timber", roughness=0.84, normal_scale=1.10)


def gen_roof_tiles(name: str, mat_name: str, c_lo: tuple[float, float, float], c_hi: tuple[float, float, float], seed: int) -> None:
    # Weathered overlapping Mediterranean / Octopath roof shingles with rich drip shadows & stepped ridges
    n1 = fbm_tile(S, 8, 3, seed)
    alb = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.zeros((S, S), dtype=np.float32)
    rgh = np.zeros((S, S), dtype=np.float32)
    rows = 8
    cols = 8
    rh = S // rows
    cw = S // cols
    clo = np.array(c_lo, dtype=np.float32)
    chi = np.array(c_hi, dtype=np.float32)
    for r in range(rows):
        y0, y1 = r * rh, (r + 1) * rh
        off = (r % 2) * (cw // 2)
        for c in range(cols):
            sv = hash2(np.array([c]), np.array([r]), seed + 17)[0]
            tcol = clo * (1.0 - sv) + chi * sv
            for y in range(y0, y1):
                vy = (y - y0) / float(rh)  # 0=top tucked under, 1=bottom lip
                for dx in range(cw):
                    x = (off + c * cw + dx) % S
                    vx = (dx + 0.5) / float(cw)
                    curve = math.sin(vx * math.pi)
                    if vy < 0.14 or dx == 0:
                        alb[y, x] = tcol * 0.42
                        hgt[y, x] = 0.15
                        rgh[y, x] = 0.94
                    else:
                        shade = 0.72 + 0.28 * curve * (0.75 + 0.25 * vy)
                        alb[y, x] = np.clip(tcol * shade + (n1[y, x] - 0.5) * 0.06, 0.06, 0.72)
                        hgt[y, x] = 0.30 + 0.50 * curve + 0.20 * vy
                        rgh[y, x] = 0.78 - 0.18 * curve
    save_pbr_set(name, quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=3.2)
    write_tres_material(mat_name, name, roughness=0.78, normal_scale=1.20)


def gen_foliage(name: str, mat_name: str, c_shadow: tuple[float, float, float], c_mid: tuple[float, float, float], c_hi: tuple[float, float, float], seed: int) -> None:
    # Painterly dense pixel leaf-cluster texture for 3D sculptural multi-tier canopies (zero plastic smoothness!)
    n1 = fbm_tile(S, 8, 3, seed)
    n2 = tile_value_noise(S, 24, seed + 19)
    n3 = tile_value_noise(S, 32, seed + 41)
    cs = np.array(c_shadow, dtype=np.float32)
    cm = np.array(c_mid, dtype=np.float32)
    ch = np.array(c_hi, dtype=np.float32)
    val = np.clip(n1 * 0.45 + n2 * 0.35 + n3 * 0.20, 0.0, 1.0)
    alb = np.zeros((S, S, 3), dtype=np.float32)
    for y in range(S):
        for x in range(S):
            v = val[y, x]
            if v < 0.36:
                alb[y, x] = cs
            elif v < 0.68:
                alb[y, x] = cm
            else:
                alb[y, x] = ch
    hgt = val
    rgh = np.clip(0.90 - val * 0.12, 0.74, 0.96)
    save_pbr_set(name, quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.8)
    write_tres_material(mat_name, name, roughness=0.88, normal_scale=1.15)


def gen_bark() -> None:
    n1 = fbm_tile(S, 12, 3, 901)
    xx = np.linspace(0, 1, S, endpoint=False)[None, :]
    ridges = 0.5 + 0.5 * np.sin((xx * 14.0 + n1 * 1.8) * math.tau)
    c_lo = np.array([0.16, 0.12, 0.09], dtype=np.float32)
    c_hi = np.array([0.29, 0.23, 0.17], dtype=np.float32)
    t = np.clip(ridges * 0.65 + n1 * 0.35, 0.0, 1.0)[..., None]
    alb = c_lo * (1.0 - t) + c_hi * t
    hgt = np.clip(ridges * 0.7 + n1 * 0.3, 0.0, 1.0)
    rgh = np.full((S, S), 0.94, dtype=np.float32)
    save_pbr_set("bark", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=3.0)
    write_tres_material("mat_diorama_bark", "bark", roughness=0.94, normal_scale=1.20)


def gen_iron() -> None:
    n1 = fbm_tile(S, 16, 2, 1001)
    alb = np.clip(np.array([0.14, 0.145, 0.16])[None, None, :] + (n1[..., None] - 0.5) * 0.06, 0.06, 0.28)
    hgt = 0.5 + (n1 - 0.5) * 0.2
    rgh = np.clip(0.46 + (n1 - 0.5) * 0.16, 0.32, 0.62)
    save_pbr_set("iron", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=1.4)
    write_tres_material("mat_diorama_iron", "iron", roughness=0.48, metallic=0.72, normal_scale=0.80)


def gen_window_glow() -> None:
    # Warm leaded-glass mullion cottage window with cozy golden-amber interior glow
    n1 = fbm_tile(S, 8, 2, 1101)
    alb = np.zeros((S, S, 3), dtype=np.float32)
    em = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.full((S, S), 0.35, dtype=np.float32)
    rgh = np.full((S, S), 0.28, dtype=np.float32)
    for y in range(S):
        for x in range(S):
            is_frame = (x < 8 or x >= S - 8 or y < 8 or y >= S - 8 or abs(x - S // 2) < 4 or abs(y - S // 2) < 4)
            is_lead = (abs(x - S // 4) < 2 or abs(x - 3 * S // 4) < 2 or abs(y - S // 4) < 2 or abs(y - 3 * S // 4) < 2)
            if is_frame:
                alb[y, x] = np.array([0.16, 0.11, 0.08], dtype=np.float32)
                em[y, x] = np.zeros(3, dtype=np.float32)
                hgt[y, x] = 0.85
                rgh[y, x] = 0.86
            elif is_lead:
                alb[y, x] = np.array([0.22, 0.17, 0.13], dtype=np.float32)
                em[y, x] = np.array([0.18, 0.11, 0.04], dtype=np.float32)
                hgt[y, x] = 0.65
                rgh[y, x] = 0.65
            else:
                v = 0.78 + 0.22 * (1.0 - y / float(S)) + (n1[y, x] - 0.5) * 0.12
                c = np.clip(np.array([0.96, 0.70, 0.32]) * v, 0.0, 1.0)
                alb[y, x] = c * 0.85
                em[y, x] = c
    save_pbr_set("window_glow", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.0, emission=quantize_pixel(em, 2))
    write_tres_material("mat_diorama_window_glow", "window_glow", roughness=0.30, normal_scale=0.80, has_emission=True, emission_energy=2.2)


def gen_fabric_awning() -> None:
    # Muted medieval striped linen market canopy (faded burgundy-rust & warm unbleached oat linen)
    n1 = fbm_tile(S, 16, 2, 1201)
    alb = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.zeros((S, S), dtype=np.float32)
    c_rust = np.array([0.46, 0.21, 0.17], dtype=np.float32)
    c_oat = np.array([0.62, 0.56, 0.45], dtype=np.float32)
    for y in range(S):
        for x in range(S):
            stripe = (x // 16) % 2 == 0
            weave = 0.94 + 0.12 * (((x // 2) + (y // 2)) % 2)
            base = c_rust if stripe else c_oat
            alb[y, x] = np.clip(base * weave + (n1[y, x] - 0.5) * 0.05, 0.06, 0.78)
            hgt[y, x] = 0.5 + 0.15 * math.sin((x / 16.0) * math.pi)
    rgh = np.full((S, S), 0.92, dtype=np.float32)
    save_pbr_set("fabric_awning", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=1.6)
    write_tres_material("mat_diorama_fabric_awning", "fabric_awning", roughness=0.92, normal_scale=0.85, cull_disabled=True)


def gen_flowers() -> None:
    # Muted cottage planter greenery dotted with warm marigold, pale lavender & cream blossoms
    n1 = fbm_tile(S, 12, 2, 1301)
    bl = tile_value_noise(S, 32, 1307)
    alb = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.zeros((S, S), dtype=np.float32)
    c_leaf = np.array([0.18, 0.26, 0.13], dtype=np.float32)
    c_leaf_hi = np.array([0.25, 0.34, 0.17], dtype=np.float32)
    for y in range(S):
        for x in range(S):
            v = bl[y, x]
            if v > 0.88:
                alb[y, x] = np.array([0.74, 0.54, 0.24])  # muted marigold
                hgt[y, x] = 0.92
            elif v > 0.81:
                alb[y, x] = np.array([0.66, 0.58, 0.50])  # warm cream blossom
                hgt[y, x] = 0.88
            elif v > 0.76:
                alb[y, x] = np.array([0.52, 0.42, 0.58])  # dusty lavender
                hgt[y, x] = 0.86
            else:
                t = n1[y, x]
                alb[y, x] = c_leaf * (1.0 - t) + c_leaf_hi * t
                hgt[y, x] = 0.4 + 0.3 * t
    rgh = np.full((S, S), 0.88, dtype=np.float32)
    save_pbr_set("flowers", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.2)
    write_tres_material("mat_diorama_flowers", "flowers", roughness=0.88, normal_scale=1.0)


def gen_water_bed() -> None:
    # Submerged wet mossy river pebbles under the translucent S-curve stream
    n1 = fbm_tile(S, 12, 3, 1401)
    n2 = tile_value_noise(S, 24, 1409)
    c_sand = np.array([0.22, 0.24, 0.22], dtype=np.float32)
    c_peb = np.array([0.36, 0.38, 0.34], dtype=np.float32)
    c_moss = np.array([0.15, 0.24, 0.19], dtype=np.float32)
    t = np.clip(n1 * 0.5 + n2 * 0.5, 0.0, 1.0)[..., None]
    alb = c_sand * (1.0 - t) + c_peb * t
    mm = (n1 > 0.62)[..., None]
    alb = np.where(mm, alb * 0.55 + c_moss * 0.45, alb)
    hgt = t[:, :, 0]
    rgh = np.full((S, S), 0.65, dtype=np.float32)
    save_pbr_set("water_bed", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.8)
    write_tres_material("mat_diorama_water_bed", "water_bed", roughness=0.65, normal_scale=1.10)


def write_diorama_ground_shader_and_mat() -> None:
    SHADER_DIR.mkdir(parents=True, exist_ok=True)
    shader_code = """shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

// Fronteris HD-2D Diorama 3-Layer Ground Blend Shader (Cobble / Dirt / Muted Grass)
// References 100% external textures under res://assets/textures/diorama/ for instant hot-swap.
// Vertex Color channels: R = cobblestone plaza/path, G = warm compacted dirt lane, B = muted olive grass.

uniform sampler2D cobble_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D cobble_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D cobble_rough : filter_nearest, repeat_enable;

uniform sampler2D dirt_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D dirt_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D dirt_rough : filter_nearest, repeat_enable;

uniform sampler2D grass_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D grass_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D grass_rough : filter_nearest, repeat_enable;

uniform float tile_per_meter = 1.0;
uniform float normal_depth : hint_range(0.0, 2.0) = 1.10;

varying vec3 v_world_pos;

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 34.5);
	return fract(p.x * p.y);
}

void vertex() {
	v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 uv = v_world_pos.xz * tile_per_meter;
	// Subtle stepped pixel noise breaks up linear transitions between cobble, dirt, and grass
	vec2 qcell = floor(v_world_pos.xz * 12.0);
	float dither = (hash21(qcell) - 0.5) * 0.22;

	float w_c = max(0.0, COLOR.r + dither);
	float w_d = max(0.0, COLOR.g + dither * 0.7);
	float w_g = max(0.0, COLOR.b - dither * 0.8);
	float sum_w = max(0.001, w_c + w_d + w_g);
	w_c /= sum_w; w_d /= sum_w; w_g /= sum_w;

	vec3 c_alb = texture(cobble_albedo, uv).rgb;
	vec3 d_alb = texture(dirt_albedo, uv).rgb;
	vec3 g_alb = texture(grass_albedo, uv).rgb;

	vec3 c_nrm = texture(cobble_normal, uv).rgb;
	vec3 d_nrm = texture(dirt_normal, uv).rgb;
	vec3 g_nrm = texture(grass_normal, uv).rgb;

	float c_rgh = texture(cobble_rough, uv).r;
	float d_rgh = texture(dirt_rough, uv).r;
	float g_rgh = texture(grass_rough, uv).r;

	// Subtle macro-scale ambient variation so 20m ground never looks repetitively tiled
	float macro = 0.91 + 0.14 * sin(v_world_pos.x * 0.42 + cos(v_world_pos.z * 0.37));

	ALBEDO = (c_alb * w_c + d_alb * w_d + g_alb * w_g) * macro;
	NORMAL_MAP = normalize(c_nrm * w_c + d_nrm * w_d + g_nrm * w_g);
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = clamp(c_rgh * w_c + d_rgh * w_d + g_rgh * w_g, 0.55, 0.98);
	METALLIC = 0.0;
}
"""
    (SHADER_DIR / "hd2d_diorama_ground.gdshader").write_text(shader_code, encoding="utf-8")

    mat_code = """[gd_resource type="ShaderMaterial" format=3]

[ext_resource type="Shader" path="res://assets/shaders/hd2d_diorama_ground.gdshader" id="1_sh"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cobble_albedo.png" id="2_ca"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cobble_normal.png" id="3_cn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cobble_roughness.png" id="4_cr"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/dirt_albedo.png" id="5_da"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/dirt_normal.png" id="6_dn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/dirt_roughness.png" id="7_dr"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/grass_albedo.png" id="8_ga"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/grass_normal.png" id="9_gn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/grass_roughness.png" id="10_gr"]

[resource]
shader = ExtResource("1_sh")
shader_parameter/cobble_albedo = ExtResource("2_ca")
shader_parameter/cobble_normal = ExtResource("3_cn")
shader_parameter/cobble_rough = ExtResource("4_cr")
shader_parameter/dirt_albedo = ExtResource("5_da")
shader_parameter/dirt_normal = ExtResource("6_dn")
shader_parameter/dirt_rough = ExtResource("7_dr")
shader_parameter/grass_albedo = ExtResource("8_ga")
shader_parameter/grass_normal = ExtResource("9_gn")
shader_parameter/grass_rough = ExtResource("10_gr")
shader_parameter/tile_per_meter = 0.85
shader_parameter/normal_depth = 1.15
"""
    (MAT_DIR / "mat_diorama_plaza_ground.tres").write_text(mat_code, encoding="utf-8")


def main() -> int:
    gen_cobble()
    gen_dirt()
    gen_grass()
    gen_stone_wall()
    gen_cliff_rock()
    gen_plaster()
    gen_timber()
    gen_roof_tiles("roof_terracotta", "mat_diorama_roof_terracotta", (0.36, 0.19, 0.14), (0.50, 0.27, 0.19), seed=801)
    gen_roof_tiles("roof_slate", "mat_diorama_roof_slate", (0.20, 0.23, 0.27), (0.30, 0.34, 0.39), seed=821)
    gen_foliage("foliage_deep", "mat_diorama_foliage_deep", (0.11, 0.17, 0.10), (0.18, 0.26, 0.13), (0.26, 0.34, 0.17), seed=851)
    gen_foliage("foliage_warm", "mat_diorama_foliage_warm", (0.24, 0.18, 0.10), (0.39, 0.29, 0.14), (0.52, 0.39, 0.18), seed=871)
    gen_bark()
    gen_iron()
    gen_window_glow()
    gen_fabric_awning()
    gen_flowers()
    gen_water_bed()
    write_diorama_ground_shader_and_mat()

    tex_cnt = len(list(TEX_DIR.glob("*.png")))
    mat_cnt = len(list(MAT_DIR.glob("*.tres")))
    print(f"[diorama_pbr] Generated {tex_cnt} pixel PBR textures -> {TEX_DIR}")
    print(f"[diorama_pbr] Generated {mat_cnt} external .tres materials -> {MAT_DIR}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
