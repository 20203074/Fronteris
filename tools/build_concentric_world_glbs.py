#!/usr/bin/env python3
"""
Blender 5.3.1 headless generator for Fronteris Concentric 3-Ring World Assets:
  - Monumental World Tree (landmark_world_tree.glb) with golden roots, runes & layered pixel leaf cards
  - Active Blue Waystone, Floating Rune Ring & Unactivated Socket Altar
  - Capital Diegetic Facilities: Blacksmith Forge & Anvil, Merchant Apothecary Stall, Stone Fountain
  - 4 Joyful 3D Rideable Transports & Stations:
      * Stagecoach + independent Wheel + City Stone Arch Gate
      * Cliff Cable Car Gondola + Pulley Tower
      * Lantern Ferryboat + Timber Canal Dock
      * Ancient Floating Rune Lift + Twin Rune Shrine Pillars
  - Traveler Trace Gradient Props (Windmill + Sails, Traveler Tent, Wooden Bridge, Boundary Stele,
    Broken Signpost, Ruined Camp, Ruined Ancient Stone Arch)
  - 3 Large Continuous 3-Ring Terrains (58x42 Capital, 54x36 East Frontier, 54x38 North Uncharted Canyon)
    + matched Water Ribbons (strictly upward +Y normals guaranteed!).

Run:
  "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --python d:/Fronteris/tools/build_concentric_world_glbs.py
"""

from __future__ import annotations

import math
import random
import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_diorama_glbs_blender as base

OUT_DIR = base.OUT_DIR
OUT_DIR.mkdir(parents=True, exist_ok=True)

# Extend base material color table with new Phase 2 slots
base.MAT_COLORS.update({
    "mat_diorama_world_tree_bark": (0.31, 0.25, 0.18, 1.0),
    "mat_diorama_world_tree_rune": (0.85, 0.68, 0.28, 1.0),
    "mat_diorama_waystone_crystal": (0.28, 0.78, 0.98, 1.0),
    "mat_diorama_waystone_dormant": (0.28, 0.34, 0.40, 1.0),
    "mat_diorama_forge_embers": (0.95, 0.42, 0.10, 1.0),
    "mat_diorama_canvas_sail": (0.68, 0.62, 0.50, 1.0),
    "mat_diorama_weathered_wood": (0.34, 0.29, 0.23, 1.0),
    "mat_diorama_potion_shelf": (0.52, 0.38, 0.42, 1.0),
    "mat_diorama_leaf_card_deep": (0.20, 0.32, 0.15, 1.0),
    "mat_diorama_leaf_card_warm": (0.50, 0.36, 0.16, 1.0),
    "mat_diorama_leaf_card_gold": (0.78, 0.68, 0.28, 1.0),
    "mat_diorama_fountain_water": (0.24, 0.72, 0.88, 1.0),
    "mat_frontier_ground_capital": (0.36, 0.34, 0.30, 1.0),
    "mat_frontier_ground_east": (0.26, 0.31, 0.18, 1.0),
    "mat_frontier_ground_north": (0.25, 0.24, 0.23, 1.0),
})


def reset_scene() -> None:
    base.reset_scene()


def ensure_upward_normals(bm: bmesh.types.BMesh) -> None:
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0.0:
            f.normal_flip()
    bm.normal_update()


def export_raw_mesh(obj: bpy.types.Object, filename: str) -> Path:
    out_path = OUT_DIR / filename
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.gltf(
        filepath=str(out_path),
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_texcoords=True,
        export_normals=True,
        export_attributes=True,
        export_materials="EXPORT",
    )
    print(f"[concentric_glb] Exported {filename} ({len(obj.data.polygons)} polys)")
    return out_path


# =============================================================================
# 1. MONUMENTAL WORLD TREE (landmark_world_tree.glb)
# =============================================================================
def build_landmark_world_tree() -> None:
    reset_scene()
    sb = base.SculptBuilder("landmark_world_tree")
    rng = random.Random(2026)

    # Sacred carved golden-rune stone dais framing the World Tree root sanctuary
    sb.add_cyl((0.0, 0.0, 0.22), 4.6, 4.3, 0.44, 16, "mat_diorama_stone_wall")
    sb.add_cyl((0.0, 0.0, 0.48), 4.0, 3.85, 0.16, 16, "mat_diorama_world_tree_rune")
    # 8 carved golden rune standing pillars ringing the roots
    for i in range(8):
        ang = i * math.tau / 8.0 + 0.39
        rx, ry = math.cos(ang) * 4.15, math.sin(ang) * 4.15
        sb.add_box((rx, ry, 0.95), (0.42, 0.42, 1.35), "mat_diorama_stone_wall", rot_deg=(0, 0, math.degrees(ang)), bevel=0.03)
        sb.add_box((rx, ry, 1.66), (0.48, 0.48, 0.22), "mat_diorama_world_tree_rune", rot_deg=(0, 0, math.degrees(ang)), bevel=0.02)

    # 7 monumental arching root buttresses gripping the stone sanctuary!
    for i in range(7):
        ang = i * math.tau / 7.0 + rng.uniform(-0.12, 0.12)
        cx, cy = math.cos(ang), math.sin(ang)
        # Upper root arch springing out of trunk
        sb.add_cyl(
            (cx * 1.55, cy * 1.55, 1.55), 0.62, 0.42, 2.8, 8, "mat_diorama_world_tree_bark",
            rot_deg=(math.degrees(cy * 0.72), -math.degrees(cx * 0.72), 0.0),
        )
        # Outer root knuckle plunging down into terrace earth
        sb.add_cyl(
            (cx * 2.85, cy * 2.85, 0.62), 0.46, 0.22, 1.75, 7, "mat_diorama_world_tree_bark",
            rot_deg=(math.degrees(cy * 0.95), -math.degrees(cx * 0.95), 0.0),
        )

    # Towering twisting ancient World Tree trunk (height ~5.8m to crown start so lush golden-emerald canopy shines in telephoto V1 framing!)
    sb.add_cyl((0.0, 0.0, 1.8), 1.72, 1.32, 3.1, 12, "mat_diorama_world_tree_bark", rot_deg=(2.0, -3.0, 0.0))
    sb.add_cyl((-0.10, 0.06, 4.1), 1.35, 1.02, 2.6, 12, "mat_diorama_world_tree_bark", rot_deg=(-3.0, 4.0, 0.0))
    sb.add_cyl((0.05, -0.04, 5.7), 1.05, 0.72, 2.2, 10, "mat_diorama_world_tree_bark")

    # 6 sweeping cathedral boughs fanning wide across the skyline
    boughs = [
        ((-2.6, -0.8, 5.6), (16.0, -48.0, 0.0), 3.4),
        ((2.7, -0.7, 5.8), (14.0, 46.0, 0.0), 3.5),
        ((-2.2, 2.1, 6.1), (-36.0, -38.0, 0.0), 3.4),
        ((2.3, 2.0, 6.2), (-34.0, 38.0, 0.0), 3.4),
        ((0.0, -2.0, 6.3), (42.0, 0.0, 0.0), 2.9),
        ((0.2, 2.3, 6.6), (-44.0, 8.0, 0.0), 3.2),
    ]
    for pos, rot, ln in boughs:
        sb.add_cyl(pos, 0.50, 0.24, ln, 8, "mat_diorama_world_tree_bark", rot_deg=rot)

    # Grand 3-tier golden-emerald canopy sculpted cores + 180 proud pixel leaf-cluster cards!
    for i in range(10):
        ang = i * math.tau / 10.0 + rng.uniform(-0.14, 0.14)
        rad = rng.uniform(3.4, 4.6)
        cx, cy = math.cos(ang) * rad, math.sin(ang) * rad
        cz = 5.9 + rng.uniform(-0.3, 0.5)
        sx, sy, sz = rng.uniform(1.8, 2.3), rng.uniform(1.7, 2.2), rng.uniform(1.1, 1.45)
        core_mat = "mat_diorama_foliage_deep" if i % 3 != 0 else "mat_diorama_foliage_warm"
        card_mat = "mat_diorama_leaf_card_gold" if i % 2 == 0 else "mat_diorama_leaf_card_deep"
        sb.add_sculpted_lobe((cx, cy, cz), (sx * 0.80, sy * 0.80, sz * 0.80), core_mat, subdiv=2, noise_amp=0.16, seed=2100 + i * 17, flatten_bottom=0.55)
        sb.add_leaf_card_shell((cx, cy, cz), (sx, sy, sz), card_mat, count=8, card_size=(2.5, 2.2), seed=2300 + i * 29)

    for i in range(8):
        ang = i * math.tau / 8.0 + 0.32 + rng.uniform(-0.12, 0.12)
        rad = rng.uniform(2.0, 3.1)
        cx, cy = math.cos(ang) * rad, math.sin(ang) * rad
        cz = 7.6 + rng.uniform(-0.3, 0.5)
        sx, sy, sz = rng.uniform(1.7, 2.2), rng.uniform(1.6, 2.1), rng.uniform(1.2, 1.50)
        core_mat = "mat_diorama_foliage_warm" if i % 2 == 0 else "mat_diorama_foliage_deep"
        card_mat = "mat_diorama_leaf_card_gold" if i % 3 != 0 else "mat_diorama_leaf_card_deep"
        sb.add_sculpted_lobe((cx, cy, cz), (sx * 0.80, sy * 0.80, sz * 0.80), core_mat, subdiv=2, noise_amp=0.16, seed=2500 + i * 19, flatten_bottom=0.45)
        sb.add_leaf_card_shell((cx, cy, cz), (sx, sy, sz), card_mat, count=8, card_size=(2.4, 2.1), seed=2700 + i * 31)

    for i, (tx, ty, tz) in enumerate([(0.0, 0.0, 9.2), (-1.4, -0.8, 8.6), (1.5, -0.7, 8.7), (0.0, 1.3, 8.8), (-0.4, 0.5, 9.5)]):
        sb.add_sculpted_lobe((tx, ty, tz), (1.45, 1.40, 1.05), "mat_diorama_foliage_warm", subdiv=2, noise_amp=0.14, seed=2900 + i * 23, flatten_bottom=0.40)
        sb.add_leaf_card_shell((tx, ty, tz), (1.85, 1.75, 1.30), "mat_diorama_leaf_card_gold", count=8, card_size=(2.3, 2.0), seed=3100 + i * 37)

    sb.finalize_and_export("landmark_world_tree.glb", uv_scale=0.65, flat_shade=False)


# =============================================================================
# 2. WAYSTONE SYSTEM: ACTIVE CRYSTAL, FLOATING RUNE RING & DORMANT SOCKET ALTAR
# =============================================================================
def build_prop_waystone_active() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_waystone_active")
    # 2-tier octagonal carved pedestal
    sb.add_cyl((0.0, 0.0, 0.16), 1.32, 1.20, 0.32, 8, "mat_diorama_stone_wall")
    sb.add_cyl((0.0, 0.0, 0.42), 0.96, 0.84, 0.24, 8, "mat_diorama_waystone_dormant")
    # 4 corner stone anchor claws cradling the crystal
    for i in range(4):
        ang = i * math.tau / 4.0 + math.pi * 0.25
        cx, cy = math.cos(ang) * 0.62, math.sin(ang) * 0.62
        sb.add_box((cx, cy, 0.84), (0.24, 0.24, 0.72), "mat_diorama_stone_wall", rot_deg=(math.degrees(cy * 0.22), -math.degrees(cx * 0.22), math.degrees(ang)), bevel=0.025)
    # Sculpted faceted azure-cyan crystal obelisk (slightly levitating above pedestal!)
    sb.add_cyl((0.0, 0.0, 1.28), 0.26, 0.46, 0.85, 6, "mat_diorama_waystone_crystal")
    sb.add_cyl((0.0, 0.0, 2.28), 0.46, 0.36, 1.20, 6, "mat_diorama_waystone_crystal")
    sb.add_cyl((0.0, 0.0, 3.22), 0.36, 0.03, 0.72, 6, "mat_diorama_waystone_crystal")
    # 2 satellite floating crystal shards flanking the obelisk
    sb.add_cyl((-0.66, 0.08, 1.85), 0.04, 0.12, 0.52, 5, "mat_diorama_waystone_crystal", rot_deg=(0, 12, 0))
    sb.add_cyl((0.64, -0.10, 2.15), 0.04, 0.11, 0.48, 5, "mat_diorama_waystone_crystal", rot_deg=(0, -14, 0))
    sb.finalize_and_export("prop_waystone_active.glb", uv_scale=1.10, flat_shade=True)


def build_prop_waystone_ring() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_waystone_ring")
    # Floating segmented octagonal carved rune ring (rotated smoothly in C#!)
    n = 12
    rad = 0.88
    for i in range(n):
        ang = i * math.tau / n
        x, y = math.cos(ang) * rad, math.sin(ang) * rad
        mat = "mat_diorama_waystone_crystal" if i % 2 == 0 else "mat_diorama_world_tree_rune"
        sb.add_box((x, y, 0.0), (0.38, 0.10, 0.14), mat, rot_deg=(0, 0, math.degrees(ang) + 90.0), bevel=0.015)
    sb.finalize_and_export("prop_waystone_ring.glb", uv_scale=1.4)


def build_prop_waystone_socket() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_waystone_socket")
    # Ancient mossy empty octagonal Waystone socket altar at northern canyon apex!
    sb.add_cyl((0.0, 0.0, 0.20), 1.65, 1.48, 0.40, 8, "mat_diorama_stone_wall")
    sb.add_cyl((0.0, 0.0, 0.54), 1.18, 1.02, 0.30, 8, "mat_diorama_waystone_dormant")
    # Empty recessed stone cradle + 4 broken weathered rune pillars waiting for the crystal!
    for i in range(4):
        ang = i * math.tau / 4.0 + math.pi * 0.25
        cx, cy = math.cos(ang) * 0.78, math.sin(ang) * 0.78
        sb.add_box((cx, cy, 0.92), (0.28, 0.28, 0.68), "mat_diorama_waystone_dormant", rot_deg=(math.degrees(cy * 0.18), -math.degrees(cx * 0.18), math.degrees(ang)), bevel=0.025)
    sb.add_cyl((0.0, 0.0, 0.72), 0.46, 0.42, 0.10, 6, "mat_diorama_cliff_rock")
    sb.finalize_and_export("prop_waystone_socket.glb", uv_scale=1.0)


# =============================================================================
# 3. CHAPTER 01 CAPITAL DIEGETIC FACILITIES (BLACKSMITH FORGE, MERCHANT STALL, FOUNTAIN, BOUNDARY STELE)
# =============================================================================
def build_prop_blacksmith_forge() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_blacksmith_forge")
    # Heavy stone forge hearth & tapered chimney hood (-X back)
    sb.add_box((-0.75, 0.25, 0.52), (1.45, 1.15, 1.04), "mat_diorama_stone_wall", bevel=0.03)
    sb.add_box((-0.75, 0.25, 1.04), (1.02, 0.78, 0.14), "mat_diorama_forge_embers")
    # Stone chimney columns + tapered smoke hood
    sb.add_box((-1.32, 0.25, 1.65), (0.28, 1.05, 1.25), "mat_diorama_stone_wall", bevel=0.02)
    sb.add_box((-0.18, 0.58, 1.65), (0.28, 0.42, 1.25), "mat_diorama_stone_wall", bevel=0.02)
    sb.add_box((-0.75, 0.25, 2.52), (1.35, 1.08, 0.65), "mat_diorama_stone_wall", bevel=0.03, taper_top=0.58)
    sb.add_box((-0.75, 0.35, 3.25), (0.68, 0.62, 0.95), "mat_diorama_stone_wall", bevel=0.025, taper_top=0.85)
    # Timber lean-to roof shelter over blacksmith workspace
    sb.add_box((1.35, -0.45, 1.25), (0.16, 0.16, 2.50), "mat_diorama_timber")
    sb.add_box((1.35, 0.78, 1.38), (0.16, 0.16, 2.75), "mat_diorama_timber")
    sb.add_box((0.25, 0.18, 2.66), (3.15, 1.75, 0.14), "mat_diorama_roof_slate", rot_deg=(12.0, 0.0, 0.0))
    # Heavy horned iron anvil resting on stout oak stump (right-front, unmistakable silhouette!)
    sb.add_cyl((0.55, -0.25, 0.30), 0.30, 0.28, 0.60, 10, "mat_diorama_bark")
    sb.add_box((0.55, -0.25, 0.66), (0.42, 0.24, 0.14), "mat_diorama_iron", bevel=0.015)
    sb.add_box((0.55, -0.25, 0.80), (0.22, 0.16, 0.18), "mat_diorama_iron")
    sb.add_box((0.58, -0.25, 0.94), (0.62, 0.26, 0.16), "mat_diorama_iron", bevel=0.02)
    sb.add_cyl((0.98, -0.25, 0.94), 0.11, 0.02, 0.34, 6, "mat_diorama_iron", rot_deg=(0, 90, 0))
    # Water quenching trough + timber weapon display rack with forged blades!
    sb.add_box((1.22, 0.32, 0.32), (0.65, 0.45, 0.56), "mat_diorama_timber", bevel=0.02)
    sb.add_box((1.22, 0.32, 0.56), (0.52, 0.34, 0.06), "mat_diorama_water_bed")
    sb.add_box((0.15, 0.68, 0.72), (0.92, 0.22, 1.32), "mat_diorama_timber")
    for sx in (-0.15, 0.15, 0.42):
        sb.add_box((sx, 0.56, 0.92), (0.07, 0.04, 0.86), "mat_diorama_iron")
        sb.add_box((sx, 0.55, 0.58), (0.22, 0.06, 0.06), "mat_diorama_world_tree_rune")
    sb.finalize_and_export("prop_blacksmith_forge.glb", uv_scale=1.10)


def build_prop_merchant_stall() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_merchant_stall")
    w, d = 2.85, 1.45
    # Timber corner posts + counter + lower crate bay
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            h = 2.05 if sy < 0 else 2.42
            sb.add_box((sx * (w * 0.46), sy * (d * 0.44), h * 0.5), (0.13, 0.13, h), "mat_diorama_timber", bevel=0.01)
    sb.add_box((0.0, -0.10, 0.88), (w, d * 0.88, 0.12), "mat_diorama_timber", bevel=0.015)
    sb.add_box((0.0, -d * 0.44, 0.44), (w - 0.12, 0.10, 0.84), "mat_diorama_timber")
    # Back apothecary potion & gear display shelf (colorful pixel potion_shelf texture!)
    sb.add_box((0.0, d * 0.36, 1.42), (w - 0.36, 0.24, 1.10), "mat_diorama_potion_shelf", bevel=0.015)
    # Counter wares: travel chest + potion crate + cloth rolls
    sb.add_box((-0.78, -0.15, 1.06), (0.56, 0.38, 0.28), "mat_diorama_timber", bevel=0.02)
    sb.add_box((-0.78, -0.15, 1.08), (0.58, 0.08, 0.26), "mat_diorama_world_tree_rune")
    sb.add_box((0.55, -0.15, 1.05), (0.62, 0.40, 0.24), "mat_diorama_potion_shelf", bevel=0.015)
    # Sloped striped awning canopy + front scalloped valance + hanging glowing lantern!
    sb.add_box((0.0, 0.0, 2.28), (w + 0.36, d + 0.45, 0.08), "mat_diorama_fabric_awning", rot_deg=(16.0, 0.0, 0.0))
    sb.add_box((0.0, -d * 0.5 - 0.18, 1.98), (w + 0.36, 0.06, 0.26), "mat_diorama_fabric_awning")
    sb.add_box((1.36, -d * 0.44, 1.72), (0.20, 0.20, 0.28), "mat_diorama_window_glow", bevel=0.01)
    sb.finalize_and_export("prop_merchant_stall.glb", uv_scale=1.10)


def build_prop_stone_fountain() -> None:
    """Hollow 2-tier sculpted medieval stone fountain with recessed upper & lower turquoise water basins!"""
    reset_scene()
    sb = base.SculptBuilder("prop_stone_fountain")

    # 1) Stepped octagonal/12-sided stone footing & hollow lower basin floor (z = 0.0 .. 0.22)
    sb.add_cyl((0.0, 0.0, 0.11), 1.68, 1.62, 0.22, 12, "mat_diorama_stone_wall")
    # Dark wet stone pool bottom (visible if viewed steeply)
    sb.add_cyl((0.0, 0.0, 0.24), 1.32, 1.32, 0.06, 12, "mat_diorama_water_bed")

    # 12-segment HOLLOW carved stone outer basin rim walls (z = 0.22 .. 0.70) + beveled coping cap!
    segs = 12
    rim_r = 1.46
    seg_w = 2.0 * rim_r * math.tan(math.pi / segs) + 0.06
    for i in range(segs):
        ang = i * math.tau / segs
        rx, ry = math.cos(ang) * rim_r, math.sin(ang) * rim_r
        deg = math.degrees(ang) + 90.0
        sb.add_box((rx, ry, 0.46), (seg_w, 0.26, 0.48), "mat_diorama_stone_wall", rot_deg=(0.0, 0.0, deg), bevel=0.025)
        sb.add_box((rx, ry, 0.73), (seg_w + 0.05, 0.34, 0.09), "mat_diorama_stone_wall", rot_deg=(0.0, 0.0, deg), bevel=0.02)

    # Lower basin water surface disk (sits cleanly inside hollow wall at z = 0.61, bound to mat_diorama_fountain_water!)
    sb.add_cyl((0.0, 0.0, 0.61), 1.34, 1.34, 0.05, 16, "mat_diorama_fountain_water")

    # 2) Fluted central carved stone pedestal rising cleanly out of lower pool (z = 0.24 .. 1.48)
    sb.add_cyl((0.0, 0.0, 0.44), 0.56, 0.46, 0.40, 10, "mat_diorama_stone_wall")
    sb.add_cyl((0.0, 0.0, 1.06), 0.36, 0.28, 0.86, 10, "mat_diorama_stone_wall")
    sb.add_cyl((0.0, 0.0, 1.48), 0.52, 0.78, 0.20, 12, "mat_diorama_stone_wall")

    # 12-segment HOLLOW carved stone UPPER basin rim walls (z = 1.56 .. 1.82)!
    u_r = 0.80
    u_w = 2.0 * u_r * math.tan(math.pi / segs) + 0.05
    for i in range(segs):
        ang = i * math.tau / segs
        rx, ry = math.cos(ang) * u_r, math.sin(ang) * u_r
        deg = math.degrees(ang) + 90.0
        sb.add_box((rx, ry, 1.69), (u_w, 0.16, 0.26), "mat_diorama_stone_wall", rot_deg=(0.0, 0.0, deg), bevel=0.02)

    # Upper basin water surface disk (z = 1.75, bound to mat_diorama_fountain_water!)
    sb.add_cyl((0.0, 0.0, 1.75), 0.72, 0.72, 0.04, 14, "mat_diorama_fountain_water")

    # 3) Carved golden-rune water finial spire + 4 bronze spout lips at top (z = 1.76 .. 2.38)
    sb.add_cyl((0.0, 0.0, 1.98), 0.24, 0.16, 0.44, 8, "mat_diorama_stone_wall")
    sb.add_cyl((0.0, 0.0, 2.28), 0.16, 0.06, 0.26, 8, "mat_diorama_world_tree_rune")
    for i in range(4):
        ang = i * math.tau / 4.0 + 0.785
        sx, sy = math.cos(ang) * 0.22, math.sin(ang) * 0.22
        sb.add_box((sx, sy, 2.16), (0.18, 0.07, 0.07), "mat_diorama_iron", rot_deg=(0.0, 0.0, math.degrees(ang)), bevel=0.01)

    sb.finalize_and_export("prop_stone_fountain.glb", uv_scale=1.10)


def build_prop_frontier_boundary_stele() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_frontier_boundary_stele")
    # Ancient weathered stone monolith at the Eastern World Boundary
    sb.add_box((0.0, 0.0, 0.20), (1.75, 1.35, 0.40), "mat_diorama_stone_wall", bevel=0.04)
    sb.add_box((0.0, 0.0, 1.38), (0.98, 0.42, 2.05), "mat_diorama_waystone_dormant", rot_deg=(0.0, -4.0, 0.0), bevel=0.04, taper_top=0.82)
    sb.add_box((0.0, -0.18, 1.48), (0.48, 0.08, 1.15), "mat_diorama_world_tree_rune", rot_deg=(0.0, -4.0, 0.0))
    # Tilted trail cairn beside the stele
    sb.add_sculpted_lobe((-0.92, -0.22, 0.28), (0.42, 0.36, 0.30), "mat_diorama_cliff_rock", subdiv=2, noise_amp=0.20, seed=401, flatten_bottom=0.55)
    sb.add_sculpted_lobe((-0.90, -0.20, 0.56), (0.28, 0.24, 0.20), "mat_diorama_cliff_rock", subdiv=1, noise_amp=0.18, seed=409, flatten_bottom=0.50)
    sb.finalize_and_export("prop_frontier_boundary_stele.glb", uv_scale=1.05)


# =============================================================================
# 4. 4 RIDEABLE TRANSPORTS & LANDMARK STATIONS (STAGECOACH, CABLE CAR, FERRYBOAT, RUNE LIFT)
# =============================================================================
def build_transport_stagecoach() -> None:
    reset_scene()
    sb = base.SculptBuilder("transport_stagecoach")
    # Local +X = forward direction (eastbound out of city gate!)
    # Undercarriage frame & axles
    sb.add_box((0.0, 0.0, 0.62), (2.75, 1.42, 0.14), "mat_diorama_timber", bevel=0.015)
    for ax in (-0.98, 0.98):
        sb.add_cyl((ax, 0.0, 0.52), 0.07, 0.07, 1.72, 8, "mat_diorama_iron", rot_deg=(90, 0, 0))
    # Coach cabin body (tapered medieval carriage walls with recessed glowing cabin windows!)
    sb.add_box((-0.18, 0.0, 1.28), (1.92, 1.38, 1.18), "mat_diorama_timber", bevel=0.03)
    sb.add_box((-0.18, 0.0, 1.56), (1.96, 1.42, 0.10), "mat_diorama_world_tree_rune")
    # Glowing side carriage windows
    for sy in (-0.70, 0.70):
        sb.add_box((-0.18, sy, 1.42), (0.72, 0.06, 0.50), "mat_diorama_window_glow")
        sb.add_box((-0.78, sy, 1.42), (0.34, 0.06, 0.44), "mat_diorama_window_glow")
    # Arched canvas prairie/stagecoach roof canopy over timber ribs!
    for i in range(5):
        ang = -52.0 + i * 26.0
        rad = math.radians(ang)
        py = math.sin(rad) * 0.78
        pz = 1.88 + math.cos(rad) * 0.44
        sb.add_box((-0.18, py, pz), (2.16, 0.42, 0.08), "mat_diorama_canvas_sail", rot_deg=(-ang, 0, 0))
    # Front driver bench & hitch shafts (+X) + Rear luggage trunk (-X)
    sb.add_box((1.05, 0.0, 1.22), (0.52, 1.28, 0.34), "mat_diorama_timber", bevel=0.02)
    sb.add_box((1.28, 0.0, 0.92), (0.28, 1.22, 0.48), "mat_diorama_timber")
    for sy in (-0.42, 0.42):
        sb.add_box((1.95, sy, 0.74), (1.25, 0.09, 0.09), "mat_diorama_timber")
    sb.add_box((-1.32, 0.0, 1.12), (0.48, 1.05, 0.56), "mat_diorama_timber", bevel=0.025)
    # Twin signature glowing stagecoach street-lanterns flanking the driver box!
    for sy in (-0.76, 0.76):
        sb.add_box((0.92, sy, 1.62), (0.12, 0.16, 0.08), "mat_diorama_iron")
        sb.add_box((0.92, sy * 1.08, 1.78), (0.22, 0.22, 0.30), "mat_diorama_window_glow", bevel=0.015)
        sb.add_box((0.92, sy * 1.08, 1.96), (0.28, 0.28, 0.07), "mat_diorama_iron")
    sb.finalize_and_export("transport_stagecoach.glb", uv_scale=1.15)


def build_transport_coach_wheel() -> None:
    reset_scene()
    sb = base.SculptBuilder("transport_coach_wheel")
    # Independent spoked carriage wheel in XZ plane (rotates cleanly around local Y/Z in Godot!)
    rad = 0.52
    n = 12
    for i in range(n):
        a = i * math.tau / n
        sb.add_box((math.cos(a) * rad, 0.0, math.sin(a) * rad), (0.29, 0.11, 0.09), "mat_diorama_iron", rot_deg=(0, -math.degrees(a) + 90.0, 0))
    for i in range(8):
        a = i * math.tau / 8.0
        sb.add_box((math.cos(a) * rad * 0.5, 0.0, math.sin(a) * rad * 0.5), (rad * 0.92, 0.06, 0.06), "mat_diorama_timber", rot_deg=(0, -math.degrees(a), 0))
    sb.add_cyl((0.0, 0.0, 0.0), 0.13, 0.13, 0.18, 8, "mat_diorama_iron", rot_deg=(90, 0, 0))
    sb.finalize_and_export("transport_coach_wheel.glb", uv_scale=1.6)


def build_landmark_stone_arch_gate() -> None:
    reset_scene()
    sb = base.SculptBuilder("landmark_stone_arch_gate")
    # Monumental fortified stone arch gatehouse (opening along X, towers flanking Y = ±2.45m!)
    for sy in (-2.45, 2.45):
        sb.add_box((0.0, sy, 2.40), (1.95, 1.55, 4.80), "mat_diorama_stone_wall", bevel=0.04)
        sb.add_box((0.0, sy, 4.92), (2.22, 1.82, 0.28), "mat_diorama_stone_wall", bevel=0.03)
        # Battlement merlons atop gate towers
        for bx in (-0.82, 0.0, 0.82):
            for by in (-0.68, 0.68):
                sb.add_box((bx, sy + by, 5.26), (0.44, 0.34, 0.42), "mat_diorama_stone_wall", bevel=0.02)
        # Hanging warm gatehouse lantern
        sb.add_box((1.05, sy * 0.72, 2.65), (0.28, 0.28, 0.42), "mat_diorama_window_glow")
    # Upper bridgehouse lintel spanning over the archway (clear passage height ~3.6m!)
    sb.add_box((0.0, 0.0, 4.25), (1.72, 3.60, 1.25), "mat_diorama_stone_wall", bevel=0.03)
    sb.add_box((0.0, 0.0, 3.55), (1.55, 3.20, 0.26), "mat_diorama_timber")
    # Carved stone arch voussoirs curving underneath lintel
    for i in range(7):
        t = (i / 6.0) * math.pi
        ay = math.cos(t) * 1.62
        az = 2.65 + math.sin(t) * 1.05
        sb.add_box((0.0, ay, az), (1.82, 0.46, 0.38), "mat_diorama_stone_wall", rot_deg=(math.degrees(t - math.pi * 0.5), 0, 0), bevel=0.02)
    # Pitched slate gatehouse roof cresting the bridge
    sb.add_pitched_roof_assembly((0.0, 0.0), 4.82, 1.80, 3.80, 1.25, 0.35, 0.32, "mat_diorama_roof_slate", ridge_along_x=False, tile_courses=4)
    sb.finalize_and_export("landmark_stone_arch_gate.glb", uv_scale=0.82)


def build_transport_cable_car() -> None:
    reset_scene()
    sb = base.SculptBuilder("transport_cable_car")
    # Open-air wooden alpine cliff gondola hanging from local Z = +2.45 (rope grip!) down to floor Z = 0.0!
    # Floor deck & lower timber hull
    sb.add_box((0.0, 0.0, 0.10), (1.72, 1.95, 0.16), "mat_diorama_timber", bevel=0.02)
    # Waist-high timber balustrades on 4 sides (open front/back gap for stepping aboard!)
    for sx in (-0.80, 0.80):
        sb.add_box((sx, 0.0, 0.55), (0.12, 1.88, 0.78), "mat_diorama_timber", bevel=0.015)
        sb.add_box((sx, 0.0, 0.96), (0.18, 1.94, 0.09), "mat_diorama_world_tree_rune")
    for sy in (-0.92, 0.92):
        sb.add_box((-0.54, sy, 0.55), (0.58, 0.12, 0.78), "mat_diorama_timber", bevel=0.015)
        sb.add_box((0.54, sy, 0.55), (0.58, 0.12, 0.78), "mat_diorama_timber", bevel=0.015)
    # 4 corner iron suspension struts rising to roof frame + wrought-iron yoke & rope pulley carriage!
    for sx in (-0.76, 0.76):
        for sy in (-0.86, 0.86):
            sb.add_box((sx, sy, 1.12), (0.09, 0.09, 1.95), "mat_diorama_iron")
    sb.add_box((0.0, 0.0, 2.08), (1.88, 2.08, 0.12), "mat_diorama_roof_slate", bevel=0.02)
    # Upper suspension hanger bar + twin pulley wheels gripping the overhead cable at Z = 2.65
    sb.add_box((0.0, 0.0, 2.38), (0.18, 1.10, 0.52), "mat_diorama_iron")
    for py in (-0.42, 0.42):
        sb.add_cyl((0.0, py, 2.68), 0.18, 0.18, 0.14, 10, "mat_diorama_iron", rot_deg=(0, 90, 0))
    # Warm cabin lantern dangling inside roof
    sb.add_box((0.0, -0.78, 1.76), (0.22, 0.22, 0.30), "mat_diorama_window_glow")
    sb.finalize_and_export("transport_cable_car.glb", uv_scale=1.20)


def build_prop_cable_tower() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_cable_tower")
    # Heavy stone footing + braced A-frame timber pulley tower (height 4.4m)
    sb.add_box((0.0, 0.0, 0.45), (3.40, 1.45, 0.90), "mat_diorama_stone_wall", bevel=0.04)
    for sx in (-1.28, 1.28):
        sb.add_box((sx, -0.32, 2.55), (0.28, 0.28, 3.85), "mat_diorama_timber", rot_deg=(6.0, 0.0, 0.0))
        sb.add_box((sx, 0.32, 2.55), (0.28, 0.28, 3.85), "mat_diorama_timber", rot_deg=(-6.0, 0.0, 0.0))
    sb.add_box((0.0, 0.0, 4.35), (3.30, 0.72, 0.32), "mat_diorama_timber", bevel=0.02)
    sb.add_box((0.0, 0.0, 3.35), (2.55, 0.22, 0.22), "mat_diorama_timber")
    # Twin overhead iron pulley bull-wheels & lantern
    sb.add_cyl((0.0, 0.0, 4.02), 0.56, 0.56, 0.16, 14, "mat_diorama_iron", rot_deg=(0, 90, 0))
    sb.add_box((1.42, -0.45, 2.65), (0.24, 0.24, 0.34), "mat_diorama_window_glow")
    sb.finalize_and_export("prop_cable_tower.glb", uv_scale=1.0)


def build_transport_ferry_boat() -> None:
    reset_scene()
    sb = base.SculptBuilder("transport_ferry_boat")
    # Classic curved plank wooden canal ferryboat (spans along X = 3.6m, width Y = 1.48m)
    sb.add_box((0.0, 0.0, 0.12), (2.65, 1.32, 0.16), "mat_diorama_timber", bevel=0.02)
    for sy in (-0.64, 0.64):
        sb.add_box((0.0, sy, 0.40), (2.75, 0.14, 0.52), "mat_diorama_timber", rot_deg=(14.0 if sy > 0 else -14.0, 0, 0), bevel=0.02)
    # Tapered prow (+X) and stern (-X)
    for sx in (-1.0, 1.0):
        sb.add_box((sx * 1.56, 0.0, 0.38), (0.78, 0.92, 0.54), "mat_diorama_timber", rot_deg=(0, -18.0 * sx, 0), bevel=0.04, taper_top=0.72)
    # Passenger cross-thwarts
    for bx in (-0.75, 0.0, 0.75):
        sb.add_box((bx, 0.0, 0.36), (0.36, 1.24, 0.08), "mat_diorama_weathered_wood")
    # Glowing lantern pole at the prow (+X) & arched reed canopy over stern!
    sb.add_box((1.55, 0.0, 1.02), (0.10, 0.10, 1.15), "mat_diorama_timber")
    sb.add_box((1.72, 0.0, 1.45), (0.24, 0.24, 0.32), "mat_diorama_window_glow")
    sb.add_box((-0.65, 0.0, 1.25), (1.35, 1.42, 0.10), "mat_diorama_canvas_sail", bevel=0.02)
    sb.finalize_and_export("transport_ferry_boat.glb", uv_scale=1.2)


def build_prop_ferry_dock() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_ferry_dock")
    # Timber canal pier platform + stout driven pilings + mooring bollards + lantern post
    sb.add_box((0.0, 0.0, 0.12), (4.20, 2.80, 0.18), "mat_diorama_timber", bevel=0.02)
    for px in (-1.85, -0.62, 0.62, 1.85):
        for py in (-1.18, 1.18):
            sb.add_cyl((px, py, -0.35), 0.16, 0.14, 1.45, 8, "mat_diorama_bark")
    sb.add_box((-1.85, -1.18, 1.25), (0.14, 0.14, 2.25), "mat_diorama_timber")
    sb.add_box((-1.58, -1.18, 2.15), (0.24, 0.24, 0.34), "mat_diorama_window_glow")
    sb.finalize_and_export("prop_ferry_dock.glb", uv_scale=1.05)


def build_transport_rune_lift() -> None:
    reset_scene()
    sb = base.SculptBuilder("transport_rune_lift")
    # Floating carved circular ancient rune stone platform with azure crystal underside core
    sb.add_cyl((0.0, 0.0, 0.22), 1.65, 1.75, 0.28, 12, "mat_diorama_stone_wall")
    sb.add_cyl((0.0, 0.0, 0.38), 1.38, 1.35, 0.08, 12, "mat_diorama_world_tree_rune")
    sb.add_cyl((0.0, 0.0, -0.14), 0.24, 0.85, 0.48, 8, "mat_diorama_waystone_crystal")
    sb.finalize_and_export("transport_rune_lift.glb", uv_scale=1.15)


def build_prop_rune_shrine() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_rune_shrine")
    # Twin carved monolith pillars flanking the western floating lift
    for sy in (-2.25, 2.25):
        sb.add_box((0.0, sy, 0.25), (1.15, 1.15, 0.50), "mat_diorama_stone_wall", bevel=0.03)
        sb.add_box((0.0, sy, 2.15), (0.76, 0.76, 3.40), "mat_diorama_waystone_dormant", bevel=0.04, taper_top=0.76)
        sb.add_box((0.0, sy, 2.25), (0.82, 0.32, 1.85), "mat_diorama_world_tree_rune")
        sb.add_cyl((0.0, sy, 4.18), 0.28, 0.04, 0.58, 6, "mat_diorama_waystone_crystal")
    sb.finalize_and_export("prop_rune_shrine.glb", uv_scale=1.0)


# =============================================================================
# 5. TRAVELER TRACE GRADIENT PROPS (WINDMILL, TENT, WOODEN BRIDGE, BROKEN SIGN, RUINED CAMP, RUINED ARCH)
# =============================================================================
def build_landmark_windmill() -> None:
    reset_scene()
    sb = base.SculptBuilder("landmark_windmill")
    # Tapered medieval limestone base + plaster upper tower + conical slate cap!
    sb.add_cyl((0.0, 0.0, 1.15), 2.15, 1.88, 2.30, 12, "mat_diorama_stone_wall")
    sb.add_cyl((0.0, 0.0, 3.65), 1.86, 1.48, 2.80, 12, "mat_diorama_plaster")
    sb.add_cyl((0.0, 0.0, 2.34), 1.96, 1.96, 0.18, 12, "mat_diorama_timber")
    sb.add_cyl((0.0, 0.0, 5.10), 1.62, 1.62, 0.18, 12, "mat_diorama_timber")
    sb.add_cyl((0.0, 0.0, 6.05), 1.72, 0.16, 1.85, 12, "mat_diorama_roof_slate")
    # Recessed door & glowing windows facing front (-Y)
    sb.add_box((0.0, -1.96, 0.92), (0.95, 0.24, 1.72), "mat_diorama_timber", bevel=0.02)
    sb.add_recessed_window((0.0, -1.68, 3.35), 0.78, 0.76, "-Y", with_flowerbox=False, with_shutters=True)
    # Hub axle boss protruding out front (-Y at Z=4.65)
    sb.add_cyl((0.0, -1.85, 4.65), 0.26, 0.22, 0.72, 8, "mat_diorama_timber", rot_deg=(90, 0, 0))
    sb.finalize_and_export("landmark_windmill.glb", uv_scale=0.85)


def build_prop_windmill_sails() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_windmill_sails")
    # 4 lattice timber blades + cream canvas sails centered at (0,0,0) in XZ plane (spins around Y/Z!)
    sb.add_cyl((0.0, 0.0, 0.0), 0.28, 0.28, 0.34, 8, "mat_diorama_iron", rot_deg=(90, 0, 0))
    for i in range(4):
        ang = i * 90.0
        rad = math.radians(ang)
        cx, cz = math.cos(rad), math.sin(rad)
        # Main spar
        sb.add_box((cx * 1.65, 0.0, cz * 1.65), (3.15, 0.10, 0.12), "mat_diorama_timber", rot_deg=(0, -ang, 0))
        # Canvas sail sheet offset slightly off spar
        px, pz = -cz * 0.32, cx * 0.32
        sb.add_box((cx * 1.85 + px, -0.06, cz * 1.85 + pz), (2.45, 0.04, 0.62), "mat_diorama_canvas_sail", rot_deg=(12.0, -ang, 0))
    sb.finalize_and_export("prop_windmill_sails.glb", uv_scale=1.10)


def build_prop_traveler_tent() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_traveler_tent")
    # Cozy A-frame canvas traveler tent with timber ridgepole & stakes
    sb.add_box((0.0, 0.0, 1.56), (0.10, 2.55, 0.10), "mat_diorama_timber")
    for sy in (-1.22, 1.22):
        sb.add_box((0.0, sy, 0.80), (0.10, 0.10, 1.65), "mat_diorama_timber")
    for sx in (-1.0, 1.0):
        sb.add_box((sx * 0.56, 0.0, 0.82), (1.72, 2.38, 0.07), "mat_diorama_canvas_sail", rot_deg=(0.0, sx * 54.0, 0.0))
    # Rolled pack & wooden crate by tent opening
    sb.add_box((0.42, -0.95, 0.24), (0.48, 0.44, 0.44), "mat_diorama_timber", bevel=0.02)
    sb.finalize_and_export("prop_traveler_tent.glb", uv_scale=1.15)


def build_prop_wooden_bridge() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_wooden_bridge")
    # Walkable rustic arched frontier timber bridge spanning X (-2.8..+2.8m, width Y=2.4m)!
    span = 5.6
    width = 2.45
    rise = 0.42
    segs = 14
    for k in range(segs):
        xm = -span * 0.5 + span * ((k + 0.5) / float(segs))
        dx = span / float(segs)
        u0 = max(-1.0, min(1.0, (xm - dx * 0.5) / (span * 0.5)))
        u1 = max(-1.0, min(1.0, (xm + dx * 0.5) / (span * 0.5)))
        z0 = rise * math.cos(u0 * math.pi * 0.5) ** 1.3
        z1 = rise * math.cos(u1 * math.pi * 0.5) ** 1.3
        zm = (z0 + z1) * 0.5
        tilt = math.degrees(math.atan2(z1 - z0, dx))
        sb.add_box((xm, 0.0, zm - 0.08), (dx + 0.04, width, 0.16), "mat_diorama_timber", rot_deg=(0, -tilt, 0), bevel=0.015)
        for sy in (-width * 0.48, width * 0.48):
            sb.add_box((xm, sy, zm + 0.58), (dx + 0.06, 0.10, 0.10), "mat_diorama_weathered_wood", rot_deg=(0, -tilt, 0))
    for px in (-2.5, -1.25, 0.0, 1.25, 2.5):
        u = max(-1.0, min(1.0, px / (span * 0.5)))
        pz = rise * math.cos(u * math.pi * 0.5) ** 1.3
        for sy in (-width * 0.48, width * 0.48):
            sb.add_box((px, sy, pz + 0.34), (0.14, 0.14, 0.82), "mat_diorama_timber")
            sb.add_cyl((px, sy, pz - 0.55), 0.14, 0.12, 1.15, 6, "mat_diorama_bark")
    sb.finalize_and_export("prop_wooden_bridge.glb", uv_scale=1.05)


def build_prop_broken_signpost() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_broken_signpost")
    # Snapped leaning weathered signpost at the World Boundary / Uncharted entry
    sb.add_box((0.0, 0.0, 0.62), (0.15, 0.15, 1.32), "mat_diorama_weathered_wood", rot_deg=(8.0, 16.0, 0.0), bevel=0.015)
    sb.add_box((0.28, -0.06, 1.04), (0.76, 0.07, 0.24), "mat_diorama_weathered_wood", rot_deg=(12.0, -24.0, 8.0), bevel=0.01)
    # Fallen splintered second arrow plank lying half-buried in dirt
    sb.add_box((-0.42, 0.28, 0.06), (0.82, 0.24, 0.07), "mat_diorama_weathered_wood", rot_deg=(4.0, 8.0, 32.0), bevel=0.01)
    sb.finalize_and_export("prop_broken_signpost.glb", uv_scale=1.4)


def build_prop_ruined_camp() -> None:
    reset_scene()
    sb = base.SculptBuilder("prop_ruined_camp")
    # Collapsed old traveler tent + broken poles + overturned crate + cold dead stone hearth
    sb.add_box((-0.35, 0.15, 0.34), (1.75, 1.55, 0.08), "mat_diorama_canvas_sail", rot_deg=(18.0, -26.0, 12.0))
    sb.add_box((-0.55, -0.35, 0.52), (0.09, 1.95, 0.09), "mat_diorama_weathered_wood", rot_deg=(28.0, 12.0, 24.0))
    sb.add_box((0.25, 0.38, 0.44), (0.09, 1.65, 0.09), "mat_diorama_weathered_wood", rot_deg=(-22.0, -18.0, -14.0))
    sb.add_box((1.05, -0.25, 0.22), (0.56, 0.48, 0.42), "mat_diorama_weathered_wood", rot_deg=(14.0, 28.0, -22.0), bevel=0.02)
    # Cold abandoned fire-ring stones
    for i in range(6):
        a = i * math.tau / 6.0
        sb.add_box((0.95 + math.cos(a) * 0.42, 0.65 + math.sin(a) * 0.42, 0.10), (0.24, 0.18, 0.18), "mat_diorama_cliff_rock", rot_deg=(0, 0, math.degrees(a)), bevel=0.02)
    sb.finalize_and_export("prop_ruined_camp.glb", uv_scale=1.2)


def build_landmark_ruined_arch() -> None:
    reset_scene()
    sb = base.SculptBuilder("landmark_ruined_arch")
    # Crumbling moss-covered ancient stone archway in North Uncharted Canyon
    sb.add_box((-2.15, 0.0, 1.85), (1.15, 1.10, 3.70), "mat_diorama_stone_wall", rot_deg=(0, -3.0, 0), bevel=0.04)
    sb.add_box((2.15, 0.0, 1.45), (1.15, 1.10, 2.90), "mat_diorama_stone_wall", rot_deg=(0, 4.0, 0), bevel=0.04)
    # Broken upper arch cantilevers (gap in center!)
    sb.add_box((-1.35, 0.0, 3.65), (1.65, 0.96, 0.68), "mat_diorama_stone_wall", rot_deg=(0, 16.0, 0), bevel=0.03)
    sb.add_box((1.55, 0.0, 2.95), (1.10, 0.92, 0.62), "mat_diorama_stone_wall", rot_deg=(0, -22.0, 0), bevel=0.03)
    # Fallen ancient carved keystone block on canyon floor
    sb.add_box((0.45, -0.55, 0.34), (1.15, 0.78, 0.56), "mat_diorama_waystone_dormant", rot_deg=(8.0, -12.0, 26.0), bevel=0.04)
    sb.finalize_and_export("landmark_ruined_arch.glb", uv_scale=0.85)


# =============================================================================
# 6. THREE LARGE CONTINUOUS SCULPTED TERRAINS (58x42, 54x36, 54x38) + WATER RIBBONS
#    (ALL STRICTLY UPWARD +Z/+Y NORMALS GUARANTEED — ZERO BACKFACE CULLING!)
# =============================================================================
def build_heightfield_terrain(
    filename: str,
    mat_name: str,
    w_x: float,
    d_z: float,
    nx: int,
    nz: int,
    height_fn,
) -> None:
    reset_scene()
    mesh = bpy.data.meshes.new(filename.replace(".glb", ""))
    obj = bpy.data.objects.new(filename.replace(".glb", ""), mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(base.get_mat(mat_name))

    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    xmin, xmax = -w_x * 0.5, w_x * 0.5
    ymin, ymax = -d_z * 0.5, d_z * 0.5

    grid = []
    for j in range(nz + 1):
        yb = ymin + (ymax - ymin) * (j / float(nz))
        zg = -yb  # Godot Z!
        row = []
        for i in range(nx + 1):
            xb = xmin + (xmax - xmin) * (i / float(nx))
            zh = float(height_fn(xb, zg))
            row.append(bm.verts.new(Vector((xb, yb, zh))))
        grid.append(row)

    for j in range(nz):
        for i in range(nx):
            f = bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
            f.material_index = 0
            f.smooth = True
            for loop in f.loops:
                co = loop.vert.co
                loop[uv_layer].uv = (co.x * 0.8, co.y * 0.8)

    ensure_upward_normals(bm)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    export_raw_mesh(obj, filename)


def build_water_ribbon(filename: str, along_x: bool, span_min: float, span_max: float, center_fn, half_width: float) -> None:
    reset_scene()
    mesh = bpy.data.meshes.new(filename.replace(".glb", ""))
    obj = bpy.data.objects.new(filename.replace(".glb", ""), mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(base.get_mat("mat_diorama_water_bed"))

    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    segs_l = 64
    segs_w = 8
    grid = []
    for i in range(segs_l + 1):
        u_l = i / float(segs_l)
        s = span_min + (span_max - span_min) * u_l
        c = float(center_fn(s))
        row = []
        for j in range(segs_w + 1):
            u_w = j / float(segs_w)
            off = (u_w * 2.0 - 1.0) * half_width
            if along_x:
                xb = s
                yb = -(c + off)  # convert Godot Z to Blender Y
            else:
                xb = c + off
                yb = -s          # s is Godot Z -> Blender Y = -s
            row.append((bm.verts.new(Vector((xb, yb, 0.0))), u_w, u_l * 10.0))
        grid.append(row)

    for i in range(segs_l):
        for j in range(segs_w):
            v00, u00, w00 = grid[i][j]
            v10, u10, w10 = grid[i + 1][j]
            v11, u11, w11 = grid[i + 1][j + 1]
            v01, u01, w01 = grid[i][j + 1]
            f = bm.faces.new((v00, v10, v11, v01))
            f.smooth = True
            for loop, uv in zip(f.loops, [(u00, w00), (u10, w10), (u11, w11), (u01, w01)]):
                loop[uv_layer].uv = uv

    ensure_upward_normals(bm)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    export_raw_mesh(obj, filename)


def build_all_frontier_terrains() -> None:
    # 1) Ring 0: World Tree Capital (58m x 42m)
    def capital_h(x: float, z: float) -> float:
        h = 0.0
        # Northern World Tree sanctuary terrace (z <= -6.8 -> y = +1.80m, smooth walkable central grand stair ramp at |x|<=3.8!)
        if z <= -4.4:
            if abs(x) <= 4.0 and z >= -8.0:
                t = max(0.0, min(1.0, (-4.4 - z) / 3.4))
                h = 1.80 * t
            elif z <= -6.2:
                t = max(0.0, min(1.0, (-6.2 - z) / 1.0))
                h = 1.80 * t
        # North-East cliff cable-car overlook (x in [5..16], z <= -10.5 -> rises smoothly from +1.8 to +2.3m)
        if z <= -11.0 and abs(x) <= 18.0:
            t_hi = max(0.0, min(1.0, (-11.0 - z) / 2.6))
            h = max(h, 1.80 + 0.50 * t_hi)
        # Southern canal channel (z_canal = 11.4 - 0.7 * sin(x * 0.20), recessed cleanly to y = -1.08m!)
        cz = 11.4 - 0.7 * math.sin(x * 0.20)
        dc = abs(z - cz)
        if dc < 2.55:
            tb = max(0.0, min(1.0, (2.55 - dc) / 0.85))
            ts = tb * tb * (3.0 - 2.0 * tb)
            h = h * (1.0 - ts) + (-1.08) * ts
        # Gentle outer city rim hills beyond playable perimeter — carve flat East Coach Road corridor (x>21, |z-0.5|<4.6)!
        if z < -17.5:
            h += min(3.2, (-17.5 - z) * 0.7)
        if abs(x) > 24.5:
            if x > 21.0 and abs(z - 0.5) < 4.6:
                edge_t = max(0.0, min(1.0, (abs(z - 0.5) - 2.6) / 2.0))
                h += min(2.4, (abs(x) - 24.5) * 0.55) * edge_t
            else:
                h += min(2.4, (abs(x) - 24.5) * 0.55)
        return h

    build_heightfield_terrain("terrain_capital_58x42.glb", "mat_frontier_ground_capital", 58.0, 42.0, 116, 84, capital_h)
    build_water_ribbon("water_capital_canal.glb", True, -29.0, 29.0, lambda x: 11.4 - 0.7 * math.sin(x * 0.20), 2.15)

    # 2) Ring 1: East Frontier (54m x 36m)
    def east_h(x: float, z: float) -> float:
        # Gentle rolling frontier meadow (subtle 0.25m meadow undulation away from road)
        h = 0.14 * math.sin(x * 0.20) * math.cos(z * 0.22)
        # Flatten western coach stop & central blue waystone plaza
        if x < -12.0:
            h *= 0.20
        if math.hypot(x - 4.0, z + 3.5) < 4.5:
            h *= 0.15
        # Winding north-south stream crossing near x = -2.5 + 1.4 * sin(z * 0.24)
        sx = -2.5 + 1.4 * math.sin(z * 0.24)
        ds = abs(x - sx)
        if ds < 2.25:
            tb = max(0.0, min(1.0, (2.25 - ds) / 0.75))
            ts = tb * tb * (3.0 - 2.0 * tb)
            h = h * (1.0 - ts) + (-1.02) * ts
        # Rising eastern rocky World Boundary ridge (x > 18.5) & northern hillside (z < -12.5)
        if x > 18.5:
            h += min(3.8, (x - 18.5) * 0.45)
        if z < -12.5:
            h += min(3.2, (-12.5 - z) * 0.55)
        return h

    build_heightfield_terrain("terrain_east_frontier_54x36.glb", "mat_frontier_ground_east", 54.0, 36.0, 108, 72, east_h)
    build_water_ribbon("water_east_stream.glb", False, -18.0, 18.0, lambda z: -2.5 + 1.4 * math.sin(z * 0.24), 1.85)

    # 3) Ring 2: North Uncharted Canyon (54m x 38m)
    def north_h(x: float, z: float) -> float:
        h = 0.0
        # Southern cable-car overlook plateau (z >= +9.5 -> y = +2.40m, smooth walkable descent ramp z = +5.2..+9.6!)
        if z >= 5.2:
            t_s = max(0.0, min(1.0, (z - 5.2) / 4.4))
            h = 2.40 * (t_s * t_s * (3.0 - 2.0 * t_s))
        # Northernmost Ancient Waystone Altar sanctuary dais (z <= -8.8 -> y = +2.60m, smooth walkable stair ramp z = -8.6..-11.8!)
        if z <= -8.2:
            t_n = max(0.0, min(1.0, (-8.2 - z) / 3.8))
            h = max(h, 2.60 * (t_n * t_n * (3.0 - 2.0 * t_n)))
        # Dramatic flanking gorge cliff walls rising sharply outside canyon corridor (|x| > 10.5)
        corridor_x = -1.6 * math.sin(z * 0.20)
        dx = abs(x - corridor_x)
        if dx > 9.5:
            h += min(5.4, (dx - 9.5) * 0.52)
        else:
            # Wild rocky micro-undulation on canyon floor
            h += 0.12 * math.sin(x * 0.42 + z * 0.35)
        # Subtle recessed misty creek trough in canyon west-floor
        if abs(z) < 6.0 and abs(x + 6.5) < 2.2:
            tb = max(0.0, min(1.0, (2.2 - abs(x + 6.5)) / 0.9))
            h -= 0.55 * tb
        return h

    build_heightfield_terrain("terrain_north_uncharted_54x38.glb", "mat_frontier_ground_north", 54.0, 38.0, 108, 76, north_h)


def main() -> int:
    build_landmark_world_tree()
    build_prop_waystone_active()
    build_prop_waystone_ring()
    build_prop_waystone_socket()
    build_prop_blacksmith_forge()
    build_prop_merchant_stall()
    build_prop_stone_fountain()
    build_prop_frontier_boundary_stele()
    build_transport_stagecoach()
    build_transport_coach_wheel()
    build_landmark_stone_arch_gate()
    build_transport_cable_car()
    build_prop_cable_tower()
    build_transport_ferry_boat()
    build_prop_ferry_dock()
    build_transport_rune_lift()
    build_prop_rune_shrine()
    build_landmark_windmill()
    build_prop_windmill_sails()
    build_prop_traveler_tent()
    build_prop_wooden_bridge()
    build_prop_broken_signpost()
    build_prop_ruined_camp()
    build_landmark_ruined_arch()
    build_all_frontier_terrains()
    print("[concentric_glb] ALL 29 concentric world GLBs exported successfully!")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
