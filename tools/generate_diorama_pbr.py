#!/usr/bin/env python3
"""
Generate Octopath Traveler 0 / Elliot HD-2D muted earthy pixel-art PBR textures (128x128 seamless)
and external StandardMaterial3D / ShaderMaterial (.tres) files for both hd2d_diorama_benchmark.tscn
and the 3 concentric Fronteris vertical-slice maps (Ring 0 Capital, Ring 1 East Frontier, Ring 2 North Uncharted).

Visual Polish Included:
  1. Stone cobblestone & wall grout contrast softened by ~32% so 2.5D chibi pixel characters pop like jewels.
  2. Pixel-art alpha-scissor leaf-cluster card textures (deep, warm, world-tree gold) + 8fps wind shader
     layered onto 3D sculpted tree cores to eliminate angular low-poly silhouettes.
  3. Specialized world-space ground blend shaders for benchmark diorama and concentric 3-ring maps.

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


def height_to_normal(height: np.ndarray, strength: float = 2.4) -> np.ndarray:
    gx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    gy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nx = -gx
    ny = -gy
    nz = np.ones_like(height)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    rgb = np.stack([(nx * inv * 0.5 + 0.5), (ny * inv * 0.5 + 0.5), (nz * inv * 0.5 + 0.5)], axis=2)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def save_pbr_set(
    name: str,
    albedo: np.ndarray,
    height: np.ndarray,
    rough: np.ndarray,
    normal_strength: float = 2.4,
    emission: np.ndarray | None = None,
) -> None:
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
    normal_scale: float = 1.0,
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
        '[gd_resource type="StandardMaterial3D" format=3]',
        "",
        *ext_lines,
        "",
        "[resource]",
        'albedo_texture = ExtResource("1_alb")',
        f"metallic = {metallic:.3f}",
        f"roughness = {roughness:.3f}",
        'roughness_texture = ExtResource("3_rgh")',
        "normal_enabled = true",
        f"normal_scale = {normal_scale:.3f}",
        'normal_texture = ExtResource("2_nrm")',
        "texture_filter = 0",
    ]
    if cull_disabled:
        body.append("cull_mode = 2")
    if uv_scale != (1.0, 1.0, 1.0):
        body.append(f"uv1_scale = Vector3({uv_scale[0]:.3f}, {uv_scale[1]:.3f}, {uv_scale[2]:.3f})")
    if has_emission:
        body.extend([
            "emission_enabled = true",
            'emission_texture = ExtResource("4_em")',
            f"emission_energy_multiplier = {emission_energy:.3f}",
        ])
    (MAT_DIR / f"{mat_name}.tres").write_text("\n".join(body) + "\n", encoding="utf-8")


# =============================================================================
# 1. SOFTENED STONE COBBLE (-32% GROUT CONTRAST!) & GROUND PBRs
# =============================================================================
def gen_cobble() -> None:
    # Phase 1 Visual Fix #1: ~32% softer mortar vs stone-face contrast so chibi sprites pop like jewels!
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
            # Calm warm taupe-limestone with gentle tile-to-tile variation
            base = np.array([0.385, 0.360, 0.330], dtype=np.float32) + np.array([
                (seed_val - 0.5) * 0.068,
                (seed_val - 0.5) * 0.058,
                (0.5 - seed_val) * 0.044,
            ], dtype=np.float32)
            for y in range(y0, y1):
                vy = (y - y0 + 0.5) / rh
                for dx in range(int(math.ceil(cw))):
                    x = int((offset + int(c * cw) + dx) % S)
                    vx = (dx + 0.5) / cw
                    edge = min(vx, 1.0 - vx, vy, 1.0 - vy)
                    wobble = (n2[y, x] - 0.5) * 0.06
                    e = edge + wobble
                    if e < 0.078:
                        # Lifted warm dusty-earthen grout (0.25 vs old 0.16 -> ~32% softer contrast!)
                        moss = max(0.0, n1[y, x] - 0.58) * 1.1
                        alb[y, x] = np.array([0.248, 0.236, 0.214]) * (1.0 - moss * 0.40) + np.array([0.22, 0.26, 0.17]) * (moss * 0.40)
                        hgt[y, x] = 0.28
                        rgh[y, x] = 0.95
                    else:
                        bevel = min(1.0, (e - 0.078) / 0.15)
                        speck = (n1[y, x] - 0.5) * 0.055 + (n2[y, x] - 0.5) * 0.035
                        alb[y, x] = np.clip(base * (0.90 + 0.11 * bevel) + speck, 0.18, 0.62)
                        hgt[y, x] = 0.52 + 0.34 * bevel + (n2[y, x] - 0.5) * 0.06
                        rgh[y, x] = 0.87 - 0.18 * bevel + (n1[y, x] - 0.5) * 0.08

    save_pbr_set("cobble", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.05)
    write_tres_material("mat_diorama_cobble", "cobble", roughness=0.89, normal_scale=0.80)


def gen_dirt() -> None:
    n1 = fbm_tile(S, 8, 3, 201)
    n2 = fbm_tile(S, 16, 3, 211)
    peb = tile_value_noise(S, 32, 223)
    base_lo = np.array([0.29, 0.23, 0.175], dtype=np.float32)
    base_hi = np.array([0.41, 0.335, 0.25], dtype=np.float32)
    t = np.clip(n1 * 0.7 + n2 * 0.3, 0.0, 1.0)[..., None]
    alb = base_lo * (1.0 - t) + base_hi * t
    peb_mask = peb > 0.87
    alb[peb_mask] = np.array([0.45, 0.41, 0.36], dtype=np.float32)
    hgt = n1 * 0.50 + n2 * 0.30 + peb_mask.astype(np.float32) * 0.20
    rgh = np.clip(0.95 - peb_mask.astype(np.float32) * 0.15 + (n2 - 0.5) * 0.06, 0.72, 0.98)
    save_pbr_set("dirt", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=1.9)
    write_tres_material("mat_diorama_dirt", "dirt", roughness=0.95, normal_scale=0.85)


def gen_grass() -> None:
    n1 = fbm_tile(S, 8, 3, 301)
    n2 = fbm_tile(S, 16, 3, 313)
    blades = tile_value_noise(S, 32, 331)
    c_deep = np.array([0.165, 0.235, 0.135], dtype=np.float32)
    c_mid = np.array([0.245, 0.315, 0.165], dtype=np.float32)
    c_dry = np.array([0.335, 0.345, 0.195], dtype=np.float32)
    t = np.clip(n1 * 0.65 + n2 * 0.35, 0.0, 1.0)[..., None]
    alb = c_deep * (1.0 - t) + c_mid * t
    tuft = (blades > 0.70)[..., None]
    alb = np.where(tuft, alb * 0.65 + c_dry * 0.35, alb)
    hgt = n1 * 0.45 + blades * 0.50
    rgh = np.clip(0.92 - blades * 0.10, 0.78, 0.98)
    save_pbr_set("grass", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.0)
    write_tres_material("mat_diorama_grass", "grass", roughness=0.94, normal_scale=0.90)


def gen_stone_wall() -> None:
    # Slightly softened ashlar limestone blocks (coherent with softened cobble!)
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
            col = np.array([0.425, 0.395, 0.355], dtype=np.float32) + np.array([(sv - 0.5) * 0.08, (sv - 0.5) * 0.07, (0.5 - sv) * 0.05])
            for y in range(y0, y1):
                vy = (y - y0 + 0.5) / float(y1 - y0)
                for dx in range(cw):
                    x = (off + c * cw + dx) % S
                    vx = (dx + 0.5) / float(cw)
                    edge = min(vx, 1.0 - vx, vy, 1.0 - vy) + (n2[y, x] - 0.5) * 0.035
                    if edge < 0.065:
                        alb[y, x] = np.array([0.225, 0.215, 0.195], dtype=np.float32)
                        hgt[y, x] = 0.22
                        rgh[y, x] = 0.95
                    else:
                        bev = min(1.0, (edge - 0.065) / 0.13)
                        moss = max(0.0, n1[y, x] - 0.65) * 1.3
                        c_px = col * (0.90 + 0.12 * bev) + (n2[y, x] - 0.5) * 0.055
                        c_px = c_px * (1.0 - moss * 0.42) + np.array([0.20, 0.25, 0.15]) * (moss * 0.42)
                        alb[y, x] = np.clip(c_px, 0.14, 0.68)
                        hgt[y, x] = 0.52 + 0.38 * bev + (n2[y, x] - 0.5) * 0.05
                        rgh[y, x] = 0.88 - 0.14 * bev
    save_pbr_set("stone_wall", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.45)
    write_tres_material("mat_diorama_stone_wall", "stone_wall", roughness=0.90, normal_scale=0.98)


def gen_cliff_rock() -> None:
    n_h = fbm_tile(S, 4, 4, 501)
    n_s = fbm_tile(S, 8, 3, 509)
    yy = np.linspace(0, 1, S, endpoint=False)[:, None]
    strata = 0.5 + 0.5 * np.sin((yy * 6.0 + n_h * 1.4) * math.tau)
    c_dark = np.array([0.20, 0.195, 0.19], dtype=np.float32)
    c_mid = np.array([0.32, 0.295, 0.265], dtype=np.float32)
    c_moss = np.array([0.18, 0.24, 0.14], dtype=np.float32)
    t = np.clip(strata * 0.55 + n_s * 0.45, 0.0, 1.0)[..., None]
    alb = c_dark * (1.0 - t) + c_mid * t
    moss_m = np.clip((n_h - 0.56) * 3.0, 0.0, 0.58)[..., None]
    alb = alb * (1.0 - moss_m) + c_moss * moss_m
    hgt = np.clip(strata * 0.55 + n_s * 0.45, 0.0, 1.0)
    rgh = np.clip(0.94 - strata * 0.10, 0.78, 0.98)
    save_pbr_set("cliff_rock", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=3.2)
    write_tres_material("mat_diorama_cliff_rock", "cliff_rock", roughness=0.94, normal_scale=1.20)


def gen_plaster() -> None:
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
    n_grain = fbm_tile(S, 16, 3, 701)
    n_knot = fbm_tile(S, 6, 2, 709)
    xx = np.linspace(0, 1, S, endpoint=False)[None, :]
    grain = 0.5 + 0.5 * np.sin((xx * 18.0 + n_knot * 2.2) * math.tau)
    c_dark = np.array([0.17, 0.12, 0.085], dtype=np.float32)
    c_mid = np.array([0.29, 0.21, 0.145], dtype=np.float32)
    t = np.clip(grain * 0.55 + n_grain * 0.45, 0.0, 1.0)[..., None]
    alb = c_dark * (1.0 - t) + c_mid * t
    for x in (0, 1, 32, 33, 64, 65, 96, 97):
        alb[:, x] *= 0.55
    hgt = np.clip(grain * 0.5 + n_grain * 0.5, 0.0, 1.0)
    for x in (0, 1, 32, 33, 64, 65, 96, 97):
        hgt[:, x] = 0.14
    rgh = np.clip(0.84 - grain * 0.12, 0.68, 0.94)
    save_pbr_set("timber", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.5)
    write_tres_material("mat_diorama_timber", "timber", roughness=0.84, normal_scale=1.10)


def gen_weathered_wood() -> None:
    # Sun-bleached splintered timber for ruined camps, broken signposts & frontier bridges
    n_grain = fbm_tile(S, 14, 3, 733)
    xx = np.linspace(0, 1, S, endpoint=False)[None, :]
    grain = 0.5 + 0.5 * np.sin((xx * 16.0 + n_grain * 2.4) * math.tau)
    c_lo = np.array([0.26, 0.22, 0.18], dtype=np.float32)
    c_hi = np.array([0.42, 0.36, 0.29], dtype=np.float32)
    t = np.clip(grain * 0.5 + n_grain * 0.5, 0.0, 1.0)[..., None]
    alb = c_lo * (1.0 - t) + c_hi * t
    for x in (0, 1, 42, 43, 84, 85):
        alb[:, x] *= 0.60
    hgt = np.clip(grain * 0.55 + n_grain * 0.45, 0.0, 1.0)
    rgh = np.full((S, S), 0.93, dtype=np.float32)
    save_pbr_set("weathered_wood", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.6)
    write_tres_material("mat_diorama_weathered_wood", "weathered_wood", roughness=0.93, normal_scale=1.05)


def gen_roof_tiles(name: str, mat_name: str, c_lo: tuple[float, float, float], c_hi: tuple[float, float, float], seed: int) -> None:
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
                vy = (y - y0) / float(rh)
                for dx in range(cw):
                    x = (off + c * cw + dx) % S
                    vx = (dx + 0.5) / float(cw)
                    curve = math.sin(vx * math.pi)
                    if vy < 0.14 or dx == 0:
                        alb[y, x] = tcol * 0.45
                        hgt[y, x] = 0.15
                        rgh[y, x] = 0.94
                    else:
                        shade = 0.74 + 0.26 * curve * (0.75 + 0.25 * vy)
                        alb[y, x] = np.clip(tcol * shade + (n1[y, x] - 0.5) * 0.06, 0.06, 0.72)
                        hgt[y, x] = 0.30 + 0.50 * curve + 0.20 * vy
                        rgh[y, x] = 0.78 - 0.18 * curve
    save_pbr_set(name, quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=3.0)
    write_tres_material(mat_name, name, roughness=0.78, normal_scale=1.15)


def gen_foliage(name: str, mat_name: str, c_shadow: tuple[float, float, float], c_mid: tuple[float, float, float], c_hi: tuple[float, float, float], seed: int) -> None:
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
    save_pbr_set(name, quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.6)
    write_tres_material(mat_name, name, roughness=0.88, normal_scale=1.10)


# =============================================================================
# 2. PHASE 1 VISUAL FIX #3: PIXEL-ART LEAF CLUSTER ALPHA-SCISSOR CARDS & WIND SHADER!
# =============================================================================
def write_pixel_leaf_card_shader() -> None:
    SHADER_DIR.mkdir(parents=True, exist_ok=True)
    code = """shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_disabled;

// Fronteris HD-2D Layered Pixel Leaf-Cluster Card Shader (Phase 1 Visual Fix #3)
// Wraps around 3D sculpted tree cores to replace angular low-poly edges with soft painterly pixel foliage.

uniform sampler2D leaf_albedo : source_color, filter_nearest, repeat_disable;
uniform sampler2D leaf_normal : hint_normal, filter_nearest, repeat_disable;
uniform float sway_amp : hint_range(0.0, 0.15) = 0.045;
uniform float sway_fps : hint_range(4.0, 16.0) = 8.0;
uniform vec4 tip_emission : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform float tip_emission_energy : hint_range(0.0, 2.0) = 0.0;

void vertex() {
	float t = floor(TIME * sway_fps) / sway_fps;
	vec3 wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float wave = sin(t * 2.1 + wp.x * 0.95 + wp.z * 0.85 + wp.y * 0.40);
	float tip = 1.0 - UV.y;
	VERTEX.x += wave * sway_amp * tip;
	VERTEX.z += cos(t * 1.7 + wp.z * 0.9) * sway_amp * 0.65 * tip;
}

void fragment() {
	vec4 tex = texture(leaf_albedo, UV);
	if (tex.a < 0.5) {
		discard;
	}
	ALBEDO = tex.rgb;
	NORMAL_MAP = texture(leaf_normal, UV).rgb;
	NORMAL_MAP_DEPTH = 0.75;
	ROUGHNESS = 0.88;
	METALLIC = 0.0;
	BACKLIGHT = tex.rgb * 0.28;
	if (tip_emission_energy > 0.001) {
		float luma = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
		EMISSION = tip_emission.rgb * tip_emission_energy * smoothstep(0.36, 0.68, luma);
	}
}
"""
    (SHADER_DIR / "hd2d_pixel_leaf_card.gdshader").write_text(code, encoding="utf-8")


def gen_leaf_cluster_card(
    name: str,
    mat_name: str,
    c_dark: tuple[float, float, float],
    c_mid: tuple[float, float, float],
    c_hi: tuple[float, float, float],
    c_tip: tuple[float, float, float],
    seed: int,
    tip_emission: tuple[float, float, float] = (0.0, 0.0, 0.0),
    tip_emission_energy: float = 0.0,
) -> None:
    """Paint an organic 64x64 logical (128x128 2x pixel) bunch of scalloped pixel leaves with crisp alpha cutout!"""
    TEX_DIR.mkdir(parents=True, exist_ok=True)
    MAT_DIR.mkdir(parents=True, exist_ok=True)
    rng = np.random.default_rng(seed)
    gs = 64
    rgb = np.zeros((gs, gs, 3), dtype=np.float32)
    alpha = np.zeros((gs, gs), dtype=np.float32)
    hgt = np.zeros((gs, gs), dtype=np.float32)

    cd = np.array(c_dark, dtype=np.float32)
    cm = np.array(c_mid, dtype=np.float32)
    ch = np.array(c_hi, dtype=np.float32)
    ct = np.array(c_tip, dtype=np.float32)

    # Stamp 38 overlapping organic pixel leaf sub-tufts inside an irregular scalloped silhouette
    tufts = []
    for i in range(38):
        ang = rng.uniform(0.0, math.tau)
        dist = (rng.uniform(0.0, 1.0) ** 0.62) * 20.0
        cx = 32.0 + math.cos(ang) * dist
        cy = 32.0 + math.sin(ang) * dist * 0.92
        rx = rng.uniform(5.2, 10.5)
        ry = rng.uniform(4.5, 9.2)
        depth = 1.0 - (cy / 64.0) * 0.65 + rng.uniform(-0.18, 0.18)
        tufts.append((depth, cx, cy, rx, ry))
    # Sort back-to-front so sunlit upper tufts layer crisply over lower shadow tufts
    tufts.sort(key=lambda t: t[0])

    yy, xx = np.mgrid[0:gs, 0:gs].astype(np.float32)
    for depth, cx, cy, rx, ry in tufts:
        dx = (xx - cx) / rx
        dy = (yy - cy) / ry
        r2 = dx * dx + dy * dy
        # Slightly notched pixel leaf shape
        mask = r2 <= 1.0
        if not np.any(mask):
            continue
        alpha[mask] = 1.0
        # 4-tone pixel shading within each leaf tuft
        lit = np.clip(depth * 0.72 - dy * 0.34 - dx * 0.12 + 0.12, 0.0, 1.0)
        # Rim pixel edge slightly darker for crisp pixel readability
        rim = (r2 > 0.72) & mask
        col = np.where(
            lit[..., None] < 0.32,
            cd,
            np.where(lit[..., None] < 0.62, cm, np.where(lit[..., None] < 0.85, ch, ct)),
        )
        rgb[mask] = col[mask]
        rgb[rim] = (rgb[rim] * 0.78 + cd * 0.22)
        hgt[mask] = np.clip(0.35 + (1.0 - r2[mask]) * 0.55 + depth * 0.10, 0.0, 1.0)

    # Upscale 2x Nearest -> 128x128 crisp pixel-art RGBA + tangent normal!
    rgb_128 = np.repeat(np.repeat(rgb, 2, axis=0), 2, axis=1)
    a_128 = np.repeat(np.repeat(alpha, 2, axis=0), 2, axis=1)
    h_128 = np.repeat(np.repeat(hgt, 2, axis=0), 2, axis=1)

    rgba_u8 = np.zeros((S, S, 4), dtype=np.uint8)
    rgba_u8[:, :, :3] = np.clip(rgb_128 * 255.0, 0, 255).astype(np.uint8)
    rgba_u8[:, :, 3] = np.where(a_128 > 0.5, 255, 0).astype(np.uint8)
    Image.fromarray(rgba_u8, "RGBA").save(TEX_DIR / f"{name}_albedo.png")
    Image.fromarray(height_to_normal(h_128, strength=2.2), "RGB").save(TEX_DIR / f"{name}_normal.png")

    mat_code = f"""[gd_resource type="ShaderMaterial" format=3]

[ext_resource type="Shader" path="res://assets/shaders/hd2d_pixel_leaf_card.gdshader" id="1_sh"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/{name}_albedo.png" id="2_alb"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/{name}_normal.png" id="3_nrm"]

[resource]
shader = ExtResource("1_sh")
shader_parameter/leaf_albedo = ExtResource("2_alb")
shader_parameter/leaf_normal = ExtResource("3_nrm")
shader_parameter/sway_amp = 0.042
shader_parameter/sway_fps = 8.0
shader_parameter/tip_emission = Color({tip_emission[0]:.3f}, {tip_emission[1]:.3f}, {tip_emission[2]:.3f}, 1.0)
shader_parameter/tip_emission_energy = {tip_emission_energy:.3f}
"""
    (MAT_DIR / f"{mat_name}.tres").write_text(mat_code, encoding="utf-8")


# =============================================================================
# 3. EXISTING ARCHITECTURE + NEW WORLD TREE / WAYSTONE / FORGE / TRANSPORT PBRs
# =============================================================================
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
    save_pbr_set("bark", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.9)
    write_tres_material("mat_diorama_bark", "bark", roughness=0.94, normal_scale=1.18)


def gen_world_tree_bark() -> None:
    # Monumental ancient silver-amber World Tree bark with glowing golden sap veins & mossy hollows
    n1 = fbm_tile(S, 10, 3, 941)
    n2 = fbm_tile(S, 20, 2, 953)
    xx = np.linspace(0, 1, S, endpoint=False)[None, :]
    ridges = 0.5 + 0.5 * np.sin((xx * 12.0 + n1 * 2.1) * math.tau)
    c_lo = np.array([0.21, 0.17, 0.13], dtype=np.float32)
    c_hi = np.array([0.39, 0.33, 0.25], dtype=np.float32)
    c_moss = np.array([0.18, 0.26, 0.14], dtype=np.float32)
    t = np.clip(ridges * 0.60 + n1 * 0.40, 0.0, 1.0)[..., None]
    alb = c_lo * (1.0 - t) + c_hi * t
    moss_m = np.clip((n2 - 0.64) * 2.6, 0.0, 0.45)[..., None]
    alb = alb * (1.0 - moss_m) + c_moss * moss_m
    # Subtle golden sap vein glow along deepest bark fissures
    vein = np.clip((0.18 - ridges) * 6.5, 0.0, 1.0) * (n1 > 0.56).astype(np.float32)
    em = vein[..., None] * np.array([0.95, 0.74, 0.26], dtype=np.float32)
    alb = np.clip(alb + em * 0.35, 0.0, 1.0)
    hgt = np.clip(ridges * 0.75 + n1 * 0.25, 0.0, 1.0)
    rgh = np.full((S, S), 0.90, dtype=np.float32)
    save_pbr_set("world_tree_bark", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=3.1, emission=quantize_pixel(em, 2))
    write_tres_material("mat_diorama_world_tree_bark", "world_tree_bark", roughness=0.90, normal_scale=1.20, has_emission=True, emission_energy=1.35)


def gen_world_tree_rune() -> None:
    # Carved ancient limestone inlaid with warm golden World Tree rune rings
    n1 = fbm_tile(S, 12, 2, 977)
    alb = np.full((S, S, 3), [0.34, 0.31, 0.27], dtype=np.float32) + (n1[..., None] - 0.5) * 0.08
    em = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.full((S, S), 0.65, dtype=np.float32)
    yy, xx = np.mgrid[0:S, 0:S]
    # Horizontal rune bands + geometric diamond glyphs
    band = ((yy % 32) >= 11) & ((yy % 32) <= 20)
    diamond = (np.abs((xx % 32) - 16) + np.abs((yy % 32) - 16)) <= 7
    inner = (np.abs((xx % 32) - 16) + np.abs((yy % 32) - 16)) <= 3
    glyph = (diamond & ~inner) | (band & ((xx % 16) < 3))
    gold = np.array([1.0, 0.80, 0.32], dtype=np.float32)
    alb[glyph] = gold * 0.92
    em[glyph] = gold
    hgt[glyph] = 0.22
    rgh = np.where(glyph, 0.32, 0.88).astype(np.float32)
    save_pbr_set("world_tree_rune", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.5, emission=quantize_pixel(em, 2))
    write_tres_material("mat_diorama_world_tree_rune", "world_tree_rune", roughness=0.84, normal_scale=1.05, has_emission=True, emission_energy=2.5)


def gen_waystone_crystal() -> None:
    # Active Blue Waystone: deep sapphire-cyan crystal facets with bright sky-azure rune core!
    n1 = fbm_tile(S, 8, 3, 1511)
    n2 = fbm_tile(S, 16, 2, 1523)
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32) / float(S)
    facet = np.abs(np.sin((xx * 4.0 + yy * 2.0 + n1 * 0.6) * math.pi))
    c_deep = np.array([0.08, 0.42, 0.82], dtype=np.float32)
    c_bright = np.array([0.48, 0.88, 1.00], dtype=np.float32)
    t = np.clip(facet * 0.65 + n2 * 0.35, 0.0, 1.0)[..., None]
    alb = c_deep * (1.0 - t) + c_bright * t
    # Vertical carved rune vein down crystal center
    rune = (np.abs(((xx * 2.0) % 1.0) - 0.5) < 0.07) | ((np.abs(((yy * 4.0) % 1.0) - 0.5) < 0.06) & (facet > 0.45))
    em = alb * 0.72
    em[rune] = np.array([0.72, 0.96, 1.00], dtype=np.float32)
    alb[rune] = np.array([0.78, 0.97, 1.00], dtype=np.float32)
    hgt = np.clip(facet * 0.7 + n2 * 0.3, 0.0, 1.0)
    rgh = np.full((S, S), 0.18, dtype=np.float32)
    save_pbr_set("waystone_crystal", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.2, emission=quantize_pixel(em, 2))
    write_tres_material("mat_diorama_waystone_crystal", "waystone_crystal", roughness=0.22, metallic=0.15, normal_scale=0.95, has_emission=True, emission_energy=2.8)


def gen_waystone_dormant() -> None:
    # Unactivated Waystone Socket Altar: mossy ancient blue-slate stone with faint beckoning cyan seams
    n1 = fbm_tile(S, 8, 3, 1553)
    yy, xx = np.mgrid[0:S, 0:S]
    alb = np.full((S, S, 3), [0.24, 0.27, 0.31], dtype=np.float32) + (n1[..., None] - 0.5) * 0.09
    seam = ((xx % 32) == 15) | ((xx % 32) == 16) | ((yy % 32) == 15) | ((yy % 32) == 16)
    em = np.zeros((S, S, 3), dtype=np.float32)
    em[seam] = np.array([0.32, 0.72, 0.95], dtype=np.float32)
    alb[seam] = np.array([0.30, 0.58, 0.74], dtype=np.float32)
    hgt = np.where(seam, 0.25, 0.65 + (n1 - 0.5) * 0.25).astype(np.float32)
    rgh = np.full((S, S), 0.88, dtype=np.float32)
    save_pbr_set("waystone_dormant", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.4, emission=quantize_pixel(em, 2))
    write_tres_material("mat_diorama_waystone_dormant", "waystone_dormant", roughness=0.88, normal_scale=1.05, has_emission=True, emission_energy=0.85)


def gen_forge_embers() -> None:
    # Glowing blacksmith forge coal bed (charcoal chunks + fierce orange-amber fire cracks!)
    n1 = fbm_tile(S, 12, 3, 1601)
    n2 = tile_value_noise(S, 24, 1613)
    heat = np.clip((n1 * 0.6 + n2 * 0.4 - 0.38) * 2.4, 0.0, 1.0)
    c_coal = np.array([0.10, 0.09, 0.09], dtype=np.float32)
    c_red = np.array([0.88, 0.24, 0.06], dtype=np.float32)
    c_hot = np.array([1.00, 0.76, 0.22], dtype=np.float32)
    alb = np.where(
        heat[..., None] < 0.35,
        c_coal * (1.0 - heat[..., None]) + c_red * heat[..., None],
        c_red * (1.0 - (heat[..., None] - 0.35) / 0.65) + c_hot * ((heat[..., None] - 0.35) / 0.65),
    )
    em = np.where(heat[..., None] > 0.25, alb, np.zeros_like(alb))
    hgt = 1.0 - heat * 0.65
    rgh = np.full((S, S), 0.85, dtype=np.float32)
    save_pbr_set("forge_embers", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.4, emission=quantize_pixel(em, 2))
    write_tres_material("mat_diorama_forge_embers", "forge_embers", roughness=0.85, normal_scale=1.0, has_emission=True, emission_energy=3.0)


def gen_canvas_sail() -> None:
    # Warm unbleached cream linen for stagecoach roof canopy, windmill sails & traveler tents
    n1 = fbm_tile(S, 12, 2, 1657)
    yy, xx = np.mgrid[0:S, 0:S]
    weave = 0.95 + 0.08 * (((xx // 2) + (yy // 2)) % 2)
    seam = ((xx % 32) == 0) | ((yy % 32) == 0)
    alb = np.full((S, S, 3), [0.68, 0.62, 0.50], dtype=np.float32) * weave[..., None] + (n1[..., None] - 0.5) * 0.08
    alb[seam] *= 0.78
    alb = np.clip(alb, 0.12, 0.84)
    hgt = np.where(seam, 0.32, 0.62 + (n1 - 0.5) * 0.16).astype(np.float32)
    rgh = np.full((S, S), 0.92, dtype=np.float32)
    save_pbr_set("canvas_sail", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=1.5)
    write_tres_material("mat_diorama_canvas_sail", "canvas_sail", roughness=0.92, normal_scale=0.80, cull_disabled=True)


def gen_potion_shelf() -> None:
    # Muted pixel-art travel wares & apothecary flasks (red HP, blue mana, amber oil, leather pouches)
    alb = np.full((S, S, 3), [0.22, 0.16, 0.12], dtype=np.float32)
    em = np.zeros((S, S, 3), dtype=np.float32)
    hgt = np.full((S, S), 0.35, dtype=np.float32)
    colors = [
        (0.76, 0.24, 0.22),
        (0.24, 0.52, 0.82),
        (0.84, 0.62, 0.24),
        (0.26, 0.64, 0.40),
        (0.66, 0.38, 0.74),
    ]
    for row in range(2):
        y_base = 12 + row * 60
        alb[y_base + 42 : y_base + 50, :] = [0.28, 0.20, 0.13]
        hgt[y_base + 42 : y_base + 50, :] = 0.75
        for col_i in range(5):
            x0 = 6 + col_i * 24
            c = np.array(colors[(col_i + row * 2) % len(colors)], dtype=np.float32)
            # Bottle body + neck + cork
            alb[y_base + 14 : y_base + 42, x0 + 3 : x0 + 18] = c
            em[y_base + 18 : y_base + 38, x0 + 6 : x0 + 14] = c * 0.55
            alb[y_base + 6 : y_base + 14, x0 + 7 : x0 + 14] = [0.58, 0.52, 0.42]
            hgt[y_base + 10 : y_base + 42, x0 + 3 : x0 + 18] = 0.85
    rgh = np.full((S, S), 0.42, dtype=np.float32)
    save_pbr_set("potion_shelf", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.0, emission=quantize_pixel(em, 2))
    write_tres_material("mat_diorama_potion_shelf", "potion_shelf", roughness=0.45, normal_scale=0.90, has_emission=True, emission_energy=0.75)


def gen_iron() -> None:
    n1 = fbm_tile(S, 16, 2, 1001)
    alb = np.clip(np.array([0.15, 0.155, 0.175])[None, None, :] + (n1[..., None] - 0.5) * 0.06, 0.06, 0.30)
    hgt = 0.5 + (n1 - 0.5) * 0.2
    rgh = np.clip(0.46 + (n1 - 0.5) * 0.16, 0.32, 0.62)
    save_pbr_set("iron", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=1.4)
    write_tres_material("mat_diorama_iron", "iron", roughness=0.48, metallic=0.72, normal_scale=0.80)


def gen_window_glow() -> None:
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
                alb[y, x] = np.array([0.74, 0.54, 0.24])
                hgt[y, x] = 0.92
            elif v > 0.81:
                alb[y, x] = np.array([0.66, 0.58, 0.50])
                hgt[y, x] = 0.88
            elif v > 0.76:
                alb[y, x] = np.array([0.52, 0.42, 0.58])
                hgt[y, x] = 0.86
            else:
                t = n1[y, x]
                alb[y, x] = c_leaf * (1.0 - t) + c_leaf_hi * t
                hgt[y, x] = 0.4 + 0.3 * t
    rgh = np.full((S, S), 0.88, dtype=np.float32)
    save_pbr_set("flowers", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.2)
    write_tres_material("mat_diorama_flowers", "flowers", roughness=0.88, normal_scale=1.0)


def gen_water_bed() -> None:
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
    save_pbr_set("water_bed", quantize_pixel(alb, 2), quantize_pixel(hgt, 2), quantize_pixel(rgh, 2), normal_strength=2.6)
    write_tres_material("mat_diorama_water_bed", "water_bed", roughness=0.65, normal_scale=1.05)


# =============================================================================
# 4. WORLD-SPACE GROUND BLEND SHADERS (BENCHMARK + CONCENTRIC 3-RING FRONTIER)
# =============================================================================
def write_ground_shaders_and_mats() -> None:
    SHADER_DIR.mkdir(parents=True, exist_ok=True)
    MAT_DIR.mkdir(parents=True, exist_ok=True)

    # A) Benchmark Diorama 4-layer ground shader (with softened normal_depth=0.82!)
    bench_shader = """shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

// Fronteris HD-2D Diorama 4-Layer World-Space Pixel Ground Shader
// Softened cobble grout contrast + gentle normal relief so 2.5D characters pop cleanly!

uniform sampler2D cobble_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D cobble_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D cobble_rough : filter_nearest, repeat_enable;

uniform sampler2D dirt_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D dirt_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D dirt_rough : filter_nearest, repeat_enable;

uniform sampler2D grass_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D grass_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D grass_rough : filter_nearest, repeat_enable;

uniform sampler2D bed_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D bed_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D bed_rough : filter_nearest, repeat_enable;

uniform float tile_per_meter = 0.85;
uniform float normal_depth : hint_range(0.0, 2.0) = 0.82;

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
	vec2 wp = v_world_pos.xz;
	vec2 uv = wp * tile_per_meter;

	vec2 qcell = floor(wp * 14.0);
	float dither = (hash21(qcell) - 0.5) * 0.22;

	float sc_z = 4.35 - 0.85 * sin(wp.x * 0.34);
	float shw = 1.38 + 0.16 * cos(wp.x * 0.50);
	float d_stream = abs(wp.y - sc_z);

	float bed_w = smoothstep(shw + 0.35, shw - 0.15, d_stream) * smoothstep(-0.15, -0.45, v_world_pos.y);

	float plaza_d = length(vec2(wp.x * 0.62, (wp.y - 0.35) * 0.88));
	float w_plaza = clamp(1.0 - max(0.0, plaza_d - 2.35) / 1.55, 0.0, 1.0);
	float w_bridge_lane = clamp(1.0 - max(0.0, abs(wp.x) - 1.18) / 0.85, 0.0, 1.0)
		* step(-3.6, wp.y) * step(wp.y, 8.2);
	float terrace_d = length(vec2((wp.x - 0.1) * 0.52, (wp.y + 4.1) * 0.95));
	float w_terrace = clamp(1.0 - max(0.0, terrace_d - 2.2) / 1.4, 0.0, 1.0) * step(wp.y, -2.3);
	float cob_w = max(max(w_plaza, w_bridge_lane), w_terrace * 0.92);

	float dirt_ring = clamp(1.0 - max(0.0, plaza_d - 3.6) / 1.9, 0.0, 1.0) * (1.0 - cob_w);
	float dirt_w = clamp(dirt_ring * 0.85 + smoothstep(shw + 0.75, shw + 0.10, d_stream) * 0.45, 0.0, 1.0);
	float grass_w = max(0.02, 1.0 - clamp(cob_w + dirt_w, 0.0, 1.0));

	cob_w = max(0.0, cob_w + dither) * (1.0 - bed_w);
	dirt_w = max(0.0, dirt_w + dither * 0.6) * (1.0 - bed_w);
	grass_w = max(0.0, grass_w - dither * 0.8) * (1.0 - bed_w);
	float total_w = max(0.001, cob_w + dirt_w + grass_w + bed_w);
	cob_w /= total_w; dirt_w /= total_w; grass_w /= total_w; bed_w /= total_w;

	vec3 c_alb = texture(cobble_albedo, uv).rgb;
	vec3 d_alb = texture(dirt_albedo, uv).rgb;
	vec3 g_alb = texture(grass_albedo, uv).rgb;
	vec3 b_alb = texture(bed_albedo, uv * 1.15).rgb;

	vec3 c_nrm = texture(cobble_normal, uv).rgb;
	vec3 d_nrm = texture(dirt_normal, uv).rgb;
	vec3 g_nrm = texture(grass_normal, uv).rgb;
	vec3 b_nrm = texture(bed_normal, uv * 1.15).rgb;

	float c_rgh = texture(cobble_rough, uv).r;
	float d_rgh = texture(dirt_rough, uv).r;
	float g_rgh = texture(grass_rough, uv).r;
	float b_rgh = texture(bed_rough, uv * 1.15).r;

	float macro = 0.92 + 0.11 * sin(wp.x * 0.44 + cos(wp.y * 0.39));

	ALBEDO = (c_alb * cob_w + d_alb * dirt_w + g_alb * grass_w + b_alb * bed_w) * macro;
	NORMAL_MAP = c_nrm * cob_w + d_nrm * dirt_w + g_nrm * grass_w + b_nrm * bed_w;
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = clamp(c_rgh * cob_w + d_rgh * dirt_w + g_rgh * grass_w + b_rgh * bed_w, 0.56, 0.97);
	METALLIC = 0.0;
}
"""
    (SHADER_DIR / "hd2d_diorama_ground.gdshader").write_text(bench_shader, encoding="utf-8")

    bench_mat = """[gd_resource type="ShaderMaterial" format=3]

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
[ext_resource type="Texture2D" path="res://assets/textures/diorama/water_bed_albedo.png" id="11_ba"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/water_bed_normal.png" id="12_bn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/water_bed_roughness.png" id="13_br"]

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
shader_parameter/bed_albedo = ExtResource("11_ba")
shader_parameter/bed_normal = ExtResource("12_bn")
shader_parameter/bed_rough = ExtResource("13_br")
shader_parameter/tile_per_meter = 0.85
shader_parameter/normal_depth = 0.82
"""
    (MAT_DIR / "mat_diorama_plaza_ground.tres").write_text(bench_mat, encoding="utf-8")

    # B) Concentric 3-Ring Large Map Ground Shader (mode 0=Ring0 Capital, 1=Ring1 East Frontier, 2=Ring2 North Uncharted)
    frontier_shader = """shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

// Fronteris Concentric 3-Ring World Ground Shader (Ring 0 Capital -> Ring 1 East -> Ring 2 North Uncharted)
// Visualizes the Traveler Trace Gradient: 100% paved stone in Capital -> fading road in East -> 0% artificial road in North Canyon!

uniform int region_mode = 0; // 0=Capital, 1=East Frontier, 2=North Uncharted Canyon
uniform sampler2D cobble_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D cobble_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D cobble_rough : filter_nearest, repeat_enable;

uniform sampler2D dirt_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D dirt_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D dirt_rough : filter_nearest, repeat_enable;

uniform sampler2D grass_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D grass_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D grass_rough : filter_nearest, repeat_enable;

uniform sampler2D rock_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D rock_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D rock_rough : filter_nearest, repeat_enable;

uniform sampler2D bed_albedo : source_color, filter_nearest, repeat_enable;
uniform sampler2D bed_normal : hint_normal, filter_nearest, repeat_enable;
uniform sampler2D bed_rough : filter_nearest, repeat_enable;

uniform float tile_per_meter = 0.80;
uniform float normal_depth : hint_range(0.0, 2.0) = 0.82;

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
	vec2 wp = v_world_pos.xz;
	vec2 uv = wp * tile_per_meter;
	float dither = (hash21(floor(wp * 12.0)) - 0.5) * 0.22;

	float cob_w = 0.0;
	float dirt_w = 0.0;
	float grass_w = 0.0;
	float rock_w = 0.0;
	float bed_w = 0.0;

	if (region_mode == 0) {
		// RING 0: World Tree Capital (100% refined paved grand circular plaza + 4 cardinal boulevards + south canal + World Tree sanctuary)
		float r_center = length(wp - vec2(0.0, 0.5));
		float plaza = smoothstep(10.5, 7.2, r_center);
		float axis_ew = smoothstep(3.4, 2.0, abs(wp.y - 0.5)) * step(-25.0, wp.x) * step(wp.x, 25.0);
		float axis_ns = smoothstep(3.6, 2.2, abs(wp.x)) * step(-18.0, wp.y) * step(wp.y, 18.0);
		float north_terrace = smoothstep(10.5, 6.5, length(vec2(wp.x * 0.72, wp.y + 10.2))) * step(wp.y, -5.5);
		float canal_z = 11.4 - 0.7 * sin(wp.x * 0.20);
		float d_canal = abs(wp.y - canal_z);
		bed_w = smoothstep(2.4, 1.7, d_canal) * smoothstep(-0.18, -0.45, v_world_pos.y);

		cob_w = clamp(max(max(plaza, max(axis_ew, axis_ns)), north_terrace), 0.0, 1.0);
		dirt_w = clamp((smoothstep(14.5, 9.5, r_center) - cob_w) * 0.65, 0.0, 1.0);
		rock_w = smoothstep(16.5, 22.0, abs(wp.x)) * 0.35 + smoothstep(-13.5, -18.0, wp.y) * 0.55;
		grass_w = max(0.04, 1.0 - clamp(cob_w + dirt_w + rock_w, 0.0, 1.0));
	} else if (region_mode == 1) {
		// RING 1: East Frontier (Traveler trace fades West->East: paved road at coach stop x<-10 -> dirt trail x=-10..+8 -> wild grass & mist cliff x>+12!)
		float road_y = 0.6 + 1.4 * sin(wp.x * 0.16);
		float d_road = abs(wp.y - road_y);
		float west_trace = smoothstep(-2.0, -14.0, wp.x);
		float mid_trace = smoothstep(12.5, 2.0, wp.x);
		cob_w = smoothstep(2.6, 1.4, d_road) * west_trace;
		// Stone pad around existing Blue Waystone at (4.0, -3.5)
		cob_w = max(cob_w, smoothstep(3.2, 2.0, length(wp - vec2(4.0, -3.5))) * 0.92);
		dirt_w = smoothstep(2.9, 1.5, d_road) * mid_trace * (1.0 - cob_w * 0.75);
		// Winding north-south stream crossing near x = -2.5
		float sx = -2.5 + 1.4 * sin(wp.y * 0.24);
		bed_w = smoothstep(2.1, 1.4, abs(wp.x - sx)) * smoothstep(-0.15, -0.45, v_world_pos.y);
		// Rocky World Boundary escarpment at far East (x > 16) and north rim
		rock_w = smoothstep(14.5, 21.0, wp.x) * 0.72 + smoothstep(-11.0, -16.0, wp.y) * 0.55;
		grass_w = max(0.05, 1.0 - clamp(cob_w + dirt_w + rock_w, 0.0, 1.0));
	} else {
		// RING 2: North Uncharted Canyon (ZERO artificial cobble road! Only worn dirt right at cable-car landing z>9, then pure wild rock, moss & ancient altar dais!)
		float south_trace = smoothstep(6.5, 12.0, wp.y) * smoothstep(5.2, 2.2, abs(wp.x));
		float altar_ring = smoothstep(4.2, 2.8, length(wp - vec2(0.0, -13.2))) * 0.85;
		cob_w = altar_ring; // Ancient weathered sanctuary stone ONLY on northern altar dais
		dirt_w = clamp(south_trace * 0.75 + smoothstep(3.4, 1.2, abs(wp.x + 1.8 * sin(wp.y * 0.22))) * 0.28, 0.0, 0.75);
		float gorge_w = smoothstep(6.0, 15.0, abs(wp.x));
		float slope_r = smoothstep(0.6, 2.1, v_world_pos.y) * 0.55;
		rock_w = clamp(gorge_w * 0.82 + slope_r + 0.18, 0.0, 0.92);
		grass_w = max(0.05, 1.0 - clamp(cob_w + dirt_w + rock_w, 0.0, 1.0));
		bed_w = smoothstep(-0.20, -0.55, v_world_pos.y) * 0.75;
	}

	cob_w = max(0.0, cob_w + dither) * (1.0 - bed_w);
	dirt_w = max(0.0, dirt_w + dither * 0.65) * (1.0 - bed_w);
	grass_w = max(0.0, grass_w - dither * 0.65) * (1.0 - bed_w);
	rock_w = max(0.0, rock_w + dither * 0.5) * (1.0 - bed_w);
	float s = max(0.001, cob_w + dirt_w + grass_w + rock_w + bed_w);
	cob_w /= s; dirt_w /= s; grass_w /= s; rock_w /= s; bed_w /= s;

	vec3 alb = texture(cobble_albedo, uv).rgb * cob_w
		+ texture(dirt_albedo, uv).rgb * dirt_w
		+ texture(grass_albedo, uv).rgb * grass_w
		+ texture(rock_albedo, uv * 0.75).rgb * rock_w
		+ texture(bed_albedo, uv * 1.15).rgb * bed_w;

	vec3 nrm = texture(cobble_normal, uv).rgb * cob_w
		+ texture(dirt_normal, uv).rgb * dirt_w
		+ texture(grass_normal, uv).rgb * grass_w
		+ texture(rock_normal, uv * 0.75).rgb * rock_w
		+ texture(bed_normal, uv * 1.15).rgb * bed_w;

	float rgh = texture(cobble_rough, uv).r * cob_w
		+ texture(dirt_rough, uv).r * dirt_w
		+ texture(grass_rough, uv).r * grass_w
		+ texture(rock_rough, uv * 0.75).r * rock_w
		+ texture(bed_rough, uv * 1.15).r * bed_w;

	float macro = 0.92 + 0.10 * sin(wp.x * 0.24 + cos(wp.y * 0.21));
	ALBEDO = alb * macro;
	NORMAL_MAP = nrm;
	NORMAL_MAP_DEPTH = normal_depth;
	ROUGHNESS = clamp(rgh, 0.58, 0.97);
	METALLIC = 0.0;
}
"""
    (SHADER_DIR / "hd2d_frontier_ground.gdshader").write_text(frontier_shader, encoding="utf-8")

    for mat_name, mode in [
        ("mat_frontier_ground_capital", 0),
        ("mat_frontier_ground_east", 1),
        ("mat_frontier_ground_north", 2),
    ]:
        fmat = f"""[gd_resource type="ShaderMaterial" format=3]

[ext_resource type="Shader" path="res://assets/shaders/hd2d_frontier_ground.gdshader" id="1_sh"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cobble_albedo.png" id="2_ca"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cobble_normal.png" id="3_cn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cobble_roughness.png" id="4_cr"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/dirt_albedo.png" id="5_da"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/dirt_normal.png" id="6_dn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/dirt_roughness.png" id="7_dr"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/grass_albedo.png" id="8_ga"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/grass_normal.png" id="9_gn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/grass_roughness.png" id="10_gr"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cliff_rock_albedo.png" id="11_ra"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cliff_rock_normal.png" id="12_rn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/cliff_rock_roughness.png" id="13_rr"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/water_bed_albedo.png" id="14_ba"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/water_bed_normal.png" id="15_bn"]
[ext_resource type="Texture2D" path="res://assets/textures/diorama/water_bed_roughness.png" id="16_br"]

[resource]
shader = ExtResource("1_sh")
shader_parameter/region_mode = {mode}
shader_parameter/cobble_albedo = ExtResource("2_ca")
shader_parameter/cobble_normal = ExtResource("3_cn")
shader_parameter/cobble_rough = ExtResource("4_cr")
shader_parameter/dirt_albedo = ExtResource("5_da")
shader_parameter/dirt_normal = ExtResource("6_dn")
shader_parameter/dirt_rough = ExtResource("7_dr")
shader_parameter/grass_albedo = ExtResource("8_ga")
shader_parameter/grass_normal = ExtResource("9_gn")
shader_parameter/grass_rough = ExtResource("10_gr")
shader_parameter/rock_albedo = ExtResource("11_ra")
shader_parameter/rock_normal = ExtResource("12_rn")
shader_parameter/rock_rough = ExtResource("13_rr")
shader_parameter/bed_albedo = ExtResource("14_ba")
shader_parameter/bed_normal = ExtResource("15_bn")
shader_parameter/bed_rough = ExtResource("16_br")
shader_parameter/tile_per_meter = 0.80
shader_parameter/normal_depth = 0.82
"""
        (MAT_DIR / f"{mat_name}.tres").write_text(fmat, encoding="utf-8")


def main() -> int:
    gen_cobble()
    gen_dirt()
    gen_grass()
    gen_stone_wall()
    gen_cliff_rock()
    gen_plaster()
    gen_timber()
    gen_weathered_wood()
    gen_roof_tiles("roof_terracotta", "mat_diorama_roof_terracotta", (0.36, 0.19, 0.14), (0.50, 0.27, 0.19), seed=801)
    gen_roof_tiles("roof_slate", "mat_diorama_roof_slate", (0.20, 0.23, 0.27), (0.30, 0.34, 0.39), seed=821)
    gen_foliage("foliage_deep", "mat_diorama_foliage_deep", (0.11, 0.17, 0.10), (0.18, 0.26, 0.13), (0.26, 0.34, 0.17), seed=851)
    gen_foliage("foliage_warm", "mat_diorama_foliage_warm", (0.24, 0.18, 0.10), (0.39, 0.29, 0.14), (0.52, 0.39, 0.18), seed=871)

    write_pixel_leaf_card_shader()
    gen_leaf_cluster_card(
        "leaf_card_deep", "mat_diorama_leaf_card_deep",
        (0.10, 0.16, 0.09), (0.17, 0.26, 0.13), (0.25, 0.36, 0.17), (0.36, 0.44, 0.21),
        seed=881,
    )
    gen_leaf_cluster_card(
        "leaf_card_warm", "mat_diorama_leaf_card_warm",
        (0.24, 0.16, 0.08), (0.42, 0.28, 0.13), (0.58, 0.40, 0.17), (0.72, 0.54, 0.24),
        seed=887,
    )
    gen_leaf_cluster_card(
        "leaf_card_gold", "mat_diorama_leaf_card_gold",
        (0.18, 0.28, 0.14), (0.34, 0.46, 0.20), (0.64, 0.58, 0.22), (0.94, 0.82, 0.36),
        seed=893, tip_emission=(0.98, 0.82, 0.32), tip_emission_energy=0.55,
    )

    gen_bark()
    gen_world_tree_bark()
    gen_world_tree_rune()
    gen_waystone_crystal()
    gen_waystone_dormant()
    gen_forge_embers()
    gen_canvas_sail()
    gen_potion_shelf()
    gen_iron()
    gen_window_glow()
    gen_fabric_awning()
    gen_flowers()
    gen_water_bed()
    write_ground_shaders_and_mats()

    tex_cnt = len(list(TEX_DIR.glob("*.png")))
    mat_cnt = len(list(MAT_DIR.glob("*.tres")))
    print(f"[diorama_pbr] Generated {tex_cnt} pixel PBR textures -> {TEX_DIR}")
    print(f"[diorama_pbr] Generated {mat_cnt} external .tres materials -> {MAT_DIR}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
