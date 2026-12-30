#!/usr/bin/env python3
"""
Blender 5.3.1 headless generator for Fronteris Adventurer's Guild, Boss Arena, and East Highway GLBs:
  1. prop_guild_quest_board.glb   — Roofed timber guild request board with parchment flyers, crimson seals, pennant & lantern
  2. prop_guild_emblem_sign.glb   — Ornate Adventurer's Guild Hall archway with gilded sword & compass crest + twin torches
  3. prop_boss_arena_pillar.glb   — Ancient carved boss-territory boundary monolith with glowing rune band
  4. prop_east_road_extension.glb — 18m extended cobblestone highway + stone curbs + grass verge + rustic wood fence rails

All materials use external .tres material slot names mapped by DioramaAssetHelper (zero embedded textures).
Run:
  "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --python d:/Fronteris/tools/build_guild_and_boss_glbs.py
"""

from __future__ import annotations

import math
import sys
from pathlib import Path

import bpy

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_diorama_glbs_blender as base

base.MAT_COLORS.update({
    "mat_diorama_world_tree_bark": (0.31, 0.25, 0.18, 1.0),
    "mat_diorama_world_tree_rune": (0.85, 0.68, 0.28, 1.0),
    "mat_diorama_waystone_crystal": (0.28, 0.78, 0.98, 1.0),
    "mat_diorama_waystone_dormant": (0.28, 0.34, 0.40, 1.0),
    "mat_diorama_forge_embers": (0.95, 0.42, 0.10, 1.0),
    "mat_diorama_canvas_sail": (0.76, 0.69, 0.54, 1.0),
    "mat_diorama_weathered_wood": (0.34, 0.29, 0.23, 1.0),
    "mat_diorama_potion_shelf": (0.52, 0.38, 0.42, 1.0),
})


def build_prop_guild_quest_board() -> None:
    """Roofed Adventurer's Guild quest board with pinned parchment flyers, red wax seals, banner & warm lantern."""
    base.reset_scene()
    sb = base.SculptBuilder("prop_guild_quest_board")

    # Carved stone base footings
    sb.add_box((-1.05, 0.0, 0.14), (0.36, 0.42, 0.28), "mat_diorama_stone_wall", bevel=0.03)
    sb.add_box(( 1.05, 0.0, 0.14), (0.36, 0.42, 0.28), "mat_diorama_stone_wall", bevel=0.03)
    sb.add_box(( 0.00, 0.0, 0.08), (2.40, 0.36, 0.16), "mat_diorama_stone_wall", bevel=0.02)

    # Heavy vertical timber posts + diagonal knee braces
    sb.add_box((-1.05, 0.0, 1.32), (0.18, 0.18, 2.30), "mat_diorama_timber", bevel=0.02)
    sb.add_box(( 1.05, 0.0, 1.32), (0.18, 0.18, 2.30), "mat_diorama_timber", bevel=0.02)
    sb.add_box(( 0.00, 0.0, 2.34), (2.56, 0.22, 0.16), "mat_diorama_timber", bevel=0.02)
    sb.add_box(( 0.00, 0.0, 0.72), (2.10, 0.14, 0.12), "mat_diorama_timber", bevel=0.01)

    # Backing wooden notice board panel
    sb.add_box((0.0, 0.0, 1.48), (1.96, 0.10, 1.38), "mat_diorama_weathered_wood", bevel=0.015)
    # Recessed decorative top header bar with gilded guild emblem trim
    sb.add_box((0.0, 0.0, 2.18), (1.94, 0.14, 0.16), "mat_diorama_timber", bevel=0.01)
    sb.add_box((0.0, -0.09, 2.18), (0.64, 0.04, 0.12), "mat_diorama_world_tree_rune", bevel=0.01)

    # 6 pinned parchment quest flyers on BOTH front (-Y) and back (+Y) sides + crimson wax seals!
    flyers = [
        (-0.62, 1.72, 0.42, 0.50,  4.0),
        (-0.04, 1.74, 0.46, 0.52, -2.5),
        ( 0.58, 1.70, 0.44, 0.48,  3.0),
        (-0.56, 1.14, 0.46, 0.46, -3.5),
        ( 0.06, 1.12, 0.42, 0.48,  2.0),
        ( 0.62, 1.16, 0.40, 0.44, -4.5),
    ]
    for fx, fz, fw, fh, rot in flyers:
        # Front parchment (-Y in Blender = +Z in Godot!)
        sb.add_box((fx, -0.065, fz), (fw, 0.02, fh), "mat_diorama_canvas_sail", rot_deg=(0.0, rot, 0.0), bevel=0.004)
        # Crimson wax seal pin at top of flyer
        sb.add_box((fx, -0.082, fz + fh * 0.36), (0.07, 0.02, 0.07), "mat_diorama_forge_embers", bevel=0.005)
        # Back parchment
        sb.add_box((fx,  0.065, fz), (fw, 0.02, fh), "mat_diorama_canvas_sail", rot_deg=(0.0, -rot, 0.0), bevel=0.004)

    # Pitched terracotta tile roof shelter over the quest board
    sb.add_box((0.0, -0.34, 2.66), (2.78, 0.78, 0.12), "mat_diorama_roof_terracotta", rot_deg=( 28.0, 0.0, 0.0), bevel=0.02)
    sb.add_box((0.0,  0.34, 2.66), (2.78, 0.78, 0.12), "mat_diorama_roof_terracotta", rot_deg=(-28.0, 0.0, 0.0), bevel=0.02)
    sb.add_box((0.0,  0.00, 2.88), (2.82, 0.18, 0.14), "mat_diorama_timber", bevel=0.02)

    # Top gilded flagpole + guild crimson/amber pennant
    sb.add_cyl((0.0, 0.0, 3.22), 0.04, 0.03, 0.62, 8, "mat_diorama_iron")
    sb.add_box((0.28, 0.0, 3.36), (0.54, 0.03, 0.28), "mat_diorama_awning_red", bevel=0.005)
    sb.add_box((0.22, -0.02, 3.36), (0.16, 0.02, 0.14), "mat_diorama_world_tree_rune", bevel=0.004)

    # Warm side iron bracket + glowing lantern on right post
    sb.add_box((1.34, 0.0, 2.18), (0.48, 0.06, 0.06), "mat_diorama_iron")
    sb.add_box((1.52, 0.0, 1.98), (0.20, 0.20, 0.26), "mat_diorama_window_glow", bevel=0.02)
    sb.add_box((1.52, 0.0, 2.13), (0.24, 0.24, 0.06), "mat_diorama_iron", bevel=0.01)
    sb.add_box((1.52, 0.0, 1.83), (0.24, 0.24, 0.06), "mat_diorama_iron", bevel=0.01)

    sb.finalize_and_export("prop_guild_quest_board.glb")


def build_prop_guild_emblem_sign() -> None:
    """Ornamental Adventurer's Guild Hall entrance archway with crossed sword + compass crest & twin torches."""
    base.reset_scene()
    sb = base.SculptBuilder("prop_guild_emblem_sign")

    # Twin carved stone pedestals & heavy timber archway posts
    for sx in (-1.65, 1.65):
        sb.add_box((sx, 0.0, 0.34), (0.58, 0.58, 0.68), "mat_diorama_stone_wall", bevel=0.04)
        sb.add_box((sx, 0.0, 1.88), (0.34, 0.34, 2.52), "mat_diorama_timber", bevel=0.025)
        sb.add_box((sx, 0.0, 3.16), (0.48, 0.48, 0.20), "mat_diorama_stone_wall", bevel=0.03)
        # Flanking iron wall torch sconces facing plaza (-Y)
        sb.add_box((sx, -0.26, 2.10), (0.10, 0.30, 0.10), "mat_diorama_iron")
        sb.add_cyl((sx, -0.38, 2.26), 0.11, 0.06, 0.26, 8, "mat_diorama_iron")
        sb.add_box((sx, -0.38, 2.48), (0.18, 0.18, 0.22), "mat_diorama_forge_embers", bevel=0.04)

    # Grand timber crossbeam + pitched decorative slate mini-roof
    sb.add_box((0.0, 0.0, 3.30), (4.10, 0.38, 0.28), "mat_diorama_timber", bevel=0.03)
    sb.add_box((0.0, -0.28, 3.60), (4.35, 0.62, 0.12), "mat_diorama_roof_slate", rot_deg=( 26.0, 0.0, 0.0), bevel=0.02)
    sb.add_box((0.0,  0.28, 3.60), (4.35, 0.62, 0.12), "mat_diorama_roof_slate", rot_deg=(-26.0, 0.0, 0.0), bevel=0.02)

    # Hanging Adventurer's Guild Medallion Crest (Shield + Crossed Sword + Golden Compass Star)
    sb.add_cyl((0.0, -0.10, 2.72), 0.54, 0.54, 0.14, 12, "mat_diorama_iron", rot_deg=(90.0, 0.0, 0.0))
    sb.add_cyl((0.0, -0.16, 2.72), 0.44, 0.44, 0.10, 12, "mat_diorama_awning_red", rot_deg=(90.0, 0.0, 0.0))
    # Gilded compass 4-point star + vertical sword silhouette
    sb.add_box((0.0, -0.21, 2.72), (0.14, 0.06, 0.78), "mat_diorama_world_tree_rune", bevel=0.01)
    sb.add_box((0.0, -0.21, 2.72), (0.64, 0.06, 0.14), "mat_diorama_world_tree_rune", bevel=0.01)
    sb.add_box((0.0, -0.21, 2.72), (0.44, 0.05, 0.44), "mat_diorama_world_tree_rune", rot_deg=(0.0, 45.0, 0.0), bevel=0.01)

    # Twin side red guild pennants hanging from beam
    for sx in (-1.15, 1.15):
        sb.add_box((sx, -0.06, 2.84), (0.28, 0.04, 0.64), "mat_diorama_awning_red", bevel=0.008)
        sb.add_box((sx, -0.08, 2.54), (0.22, 0.03, 0.10), "mat_diorama_world_tree_rune", bevel=0.005)

    sb.finalize_and_export("prop_guild_emblem_sign.glb")


def build_prop_boss_arena_pillar() -> None:
    """Ancient carved boss-territory boundary monolith with stepped base, glowing rune core & weathered horns."""
    base.reset_scene()
    sb = base.SculptBuilder("prop_boss_arena_pillar")

    # Stepped ancient stone plinth
    sb.add_box((0.0, 0.0, 0.22), (1.38, 1.38, 0.44), "mat_diorama_cliff_rock", bevel=0.06)
    sb.add_box((0.0, 0.0, 0.60), (1.06, 1.06, 0.36), "mat_diorama_stone_wall", bevel=0.05)

    # Tapered weathered monolith shaft (slightly tilted for ancient feel)
    sb.add_box((0.0, 0.0, 1.72), (0.74, 0.72, 2.00), "mat_diorama_cliff_rock", rot_deg=(2.0, -2.5, 0.0), bevel=0.06)
    # Glowing carved rune belt around mid-shaft
    sb.add_box((0.0, 0.0, 1.85), (0.80, 0.78, 0.28), "mat_diorama_waystone_crystal", rot_deg=(2.0, -2.5, 0.0), bevel=0.03)
    sb.add_box((0.0, 0.0, 2.42), (0.84, 0.80, 0.16), "mat_diorama_world_tree_rune", rot_deg=(2.0, -2.5, 0.0), bevel=0.02)

    # Split ancient crown / twin stone horns atop the monolith
    sb.add_box((-0.34, 0.0, 3.06), (0.28, 0.36, 0.86), "mat_diorama_cliff_rock", rot_deg=(0.0, -14.0, 0.0), bevel=0.04)
    sb.add_box(( 0.34, 0.0, 3.06), (0.28, 0.36, 0.86), "mat_diorama_cliff_rock", rot_deg=(0.0,  14.0, 0.0), bevel=0.04)
    # Floating crystal ember core suspended between the twin horns
    sb.add_box((0.0, 0.0, 3.12), (0.24, 0.24, 0.36), "mat_diorama_forge_embers", rot_deg=(0.0, 0.0, 45.0), bevel=0.04)

    # Mossy cap clump resting on plinth edge
    sb.add_box((-0.52, -0.44, 0.48), (0.42, 0.36, 0.22), "mat_diorama_foliage_deep", bevel=0.07)
    sb.add_box(( 0.48,  0.40, 0.46), (0.38, 0.34, 0.20), "mat_diorama_foliage_deep", bevel=0.06)

    sb.finalize_and_export("prop_boss_arena_pillar.glb")


def build_prop_east_road_extension() -> None:
    """18m extended cobblestone highway + stone curbs + grass forest shoulders + rustic wood fence rails outside East Gate."""
    base.reset_scene()
    sb = base.SculptBuilder("prop_east_road_extension")

    # Wide lush forest grass apron extending smoothly eastward (x = 0 .. +18m, y = -9 .. +9m)
    sb.add_box((9.0, 0.0, -0.18), (20.0, 20.0, 0.30), "mat_diorama_grass", bevel=0.02)

    # Slightly raised cobblestone coach road ribbon (width 4.8m along Z -> Y in Blender!)
    sb.add_box((8.8, 0.0, 0.01), (18.4, 4.70, 0.10), "mat_diorama_cobble", bevel=0.02)

    # Low weathered stone curbstones flanking north & south road edges
    for sy in (-2.42, 2.42):
        for i in range(9):
            cx = 0.8 + i * 2.0
            sb.add_box((cx, sy, 0.11), (1.88, 0.24, 0.20), "mat_diorama_stone_wall", bevel=0.03)

    # Rustic wooden roadside fence posts & double rails outside the curbs (y = +/- 2.85)
    for sy in (-2.88, 2.88):
        for i in range(7):
            px = 1.4 + i * 2.55
            sb.add_box((px, sy, 0.46), (0.14, 0.14, 0.92), "mat_diorama_weathered_wood", bevel=0.015)
        for i in range(6):
            rx = 2.67 + i * 2.55
            sb.add_box((rx, sy, 0.72), (2.56, 0.07, 0.09), "mat_diorama_timber", bevel=0.01)
            sb.add_box((rx, sy, 0.40), (2.56, 0.07, 0.09), "mat_diorama_timber", bevel=0.01)

    # Milestone stone marker outside East Gate
    sb.add_box((4.2, -3.35, 0.45), (0.36, 0.28, 0.90), "mat_diorama_stone_wall", bevel=0.05)

    sb.finalize_and_export("prop_east_road_extension.glb")


def main() -> int:
    build_prop_guild_quest_board()
    build_prop_guild_emblem_sign()
    build_prop_boss_arena_pillar()
    build_prop_east_road_extension()
    print("[guild_boss_glb] ALL 4 guild/boss/road GLBs exported successfully!")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
