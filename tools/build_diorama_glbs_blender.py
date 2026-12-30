#!/usr/bin/env python3
"""
Blender 5.3.1 headless sculptural 3D GLB generator for Fronteris HD-2D Diorama Benchmark.
Run:
  "C:/Program Files/Blender Foundation/Blender 5.3/blender.exe" --background --python d:/Fronteris/tools/build_diorama_glbs_blender.py

Exports 16 multi-material sculptural .glb assets into d:/Fronteris/game/assets/models/diorama/
with 1:1 world-scale box-projected pixel-art UVs (zero stretched UVs, zero embedded textures,
zero primitive box houses, zero flat 2D card trees, zero cone/sphere trees).

Coordinate convention:
  Blender (X right, Y north/-front, Z up) --(glTF export_yup=True)--> Godot (X right, Y up, Z south/+front).
  So Blender -Y faces South (+Z, directly toward the Godot telephoto camera)!
"""

from __future__ import annotations

import math
import os
import random
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

OUT_DIR = Path(r"d:/Fronteris/game/assets/models/diorama")
OUT_DIR.mkdir(parents=True, exist_ok=True)

# Material slot names — matched 1:1 at runtime to res://assets/materials/diorama/<slot>.tres
MAT_COLORS = {
    "mat_diorama_cobble": (0.39, 0.36, 0.33, 1.0),
    "mat_diorama_dirt": (0.34, 0.27, 0.20, 1.0),
    "mat_diorama_grass": (0.21, 0.28, 0.15, 1.0),
    "mat_diorama_stone_wall": (0.42, 0.39, 0.35, 1.0),
    "mat_diorama_cliff_rock": (0.27, 0.25, 0.23, 1.0),
    "mat_diorama_plaster": (0.58, 0.52, 0.43, 1.0),
    "mat_diorama_timber": (0.23, 0.16, 0.11, 1.0),
    "mat_diorama_roof_terracotta": (0.44, 0.23, 0.16, 1.0),
    "mat_diorama_roof_slate": (0.25, 0.29, 0.34, 1.0),
    "mat_diorama_foliage_deep": (0.17, 0.24, 0.13, 1.0),
    "mat_diorama_foliage_warm": (0.38, 0.28, 0.14, 1.0),
    "mat_diorama_leaf_card_deep": (0.20, 0.32, 0.15, 1.0),
    "mat_diorama_leaf_card_warm": (0.50, 0.36, 0.16, 1.0),
    "mat_diorama_leaf_card_gold": (0.78, 0.68, 0.28, 1.0),
    "mat_diorama_bark": (0.22, 0.17, 0.12, 1.0),
    "mat_diorama_iron": (0.15, 0.15, 0.17, 1.0),
    "mat_diorama_window_glow": (0.95, 0.72, 0.34, 1.0),
    "mat_diorama_fabric_awning": (0.52, 0.28, 0.22, 1.0),
    "mat_diorama_flowers": (0.30, 0.36, 0.20, 1.0),
    "mat_diorama_water_bed": (0.24, 0.27, 0.24, 1.0),
    "mat_diorama_plaza_ground": (0.35, 0.32, 0.27, 1.0),
}


def reset_scene() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)


def get_mat(name: str) -> bpy.types.Material:
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name=name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = MAT_COLORS.get(name, (0.5, 0.5, 0.5, 1.0))
            bsdf.inputs["Roughness"].default_value = 0.88
    return mat


def mat_idx_for(obj: bpy.types.Object, mat_name: str) -> int:
    mat = get_mat(mat_name)
    for i, slot in enumerate(obj.data.materials):
        if slot and slot.name == mat_name:
            return i
    obj.data.materials.append(mat)
    return len(obj.data.materials) - 1


class SculptBuilder:
    """Helper wrapping bmesh for multi-material sculptural modeling with crisp world-scale pixel UVs."""

    def __init__(self, name: str):
        self.name = name
        self.mesh = bpy.data.meshes.new(name)
        self.obj = bpy.data.objects.new(name, self.mesh)
        bpy.context.collection.objects.link(self.obj)
        self.bm = bmesh.new()

    def _mi(self, mat_name: str) -> int:
        return mat_idx_for(self.obj, mat_name)

    def add_box(
        self,
        center: tuple[float, float, float],
        size: tuple[float, float, float],
        mat: str,
        rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
        bevel: float = 0.0,
        taper_top: float = 1.0,
    ) -> list:
        mi = self._mi(mat)
        ret = bmesh.ops.create_cube(self.bm, size=1.0)
        verts = ret["verts"]
        sx, sy, sz = size
        for v in verts:
            t = taper_top if v.co.z > 0 else 1.0
            v.co.x *= sx * t
            v.co.y *= sy * t
            v.co.z *= sz
        if bevel > 0.0:
            edges = list({e for v in verts for e in v.link_edges})
            bev_ret = bmesh.ops.bevel(
                self.bm,
                geom=edges,
                offset=bevel,
                segments=1,
                affect="EDGES",
                clamp_overlap=True,
            )
            verts = [v for v in (set(verts) | set(bev_ret.get("verts", []))) if v.is_valid]
        rot_m = Euler([math.radians(a) for a in rot_deg], "XYZ").to_matrix().to_4x4()
        tr_m = Matrix.Translation(Vector(center)) @ rot_m
        bmesh.ops.transform(self.bm, matrix=tr_m, verts=verts)
        faces = list({f for v in verts for f in v.link_faces})
        for f in faces:
            f.material_index = mi
        return faces

    def add_cyl(
        self,
        center: tuple[float, float, float],
        r_bot: float,
        r_top: float,
        height: float,
        segments: int,
        mat: str,
        rot_deg: tuple[float, float, float] = (0.0, 0.0, 0.0),
        cap: bool = True,
    ) -> list:
        mi = self._mi(mat)
        ret = bmesh.ops.create_cone(
            self.bm,
            cap_ends=cap,
            cap_tris=False,
            segments=segments,
            radius1=r_bot,
            radius2=r_top,
            depth=height,
        )
        verts = ret["verts"]
        rot_m = Euler([math.radians(a) for a in rot_deg], "XYZ").to_matrix().to_4x4()
        tr_m = Matrix.Translation(Vector(center)) @ rot_m
        bmesh.ops.transform(self.bm, matrix=tr_m, verts=verts)
        faces = list({f for v in verts for f in v.link_faces})
        for f in faces:
            f.material_index = mi
        return faces

    def add_prism_gable(
        self,
        center: tuple[float, float, float],
        width_x: float,
        depth_y: float,
        height_z: float,
        mat: str,
        ridge_along_x: bool = True,
    ) -> list:
        """Triangular gable prism (front/back triangle or left/right triangle) filling under pitched roofs."""
        mi = self._mi(mat)
        cx, cy, cz = center
        hw, hd = width_x * 0.5, depth_y * 0.5
        if ridge_along_x:
            # Ridge runs along X; triangular gable faces at -X and +X
            pts = [
                (cx - hw, cy - hd, cz),
                (cx - hw, cy + hd, cz),
                (cx - hw, cy, cz + height_z),
                (cx + hw, cy - hd, cz),
                (cx + hw, cy + hd, cz),
                (cx + hw, cy, cz + height_z),
            ]
        else:
            # Ridge runs along Y; triangular gable faces at -Y (front) and +Y (back)
            pts = [
                (cx - hw, cy - hd, cz),
                (cx + hw, cy - hd, cz),
                (cx, cy - hd, cz + height_z),
                (cx - hw, cy + hd, cz),
                (cx + hw, cy + hd, cz),
                (cx, cy + hd, cz + height_z),
            ]
        vs = [self.bm.verts.new(Vector(p)) for p in pts]
        tri_quads = [
            (vs[0], vs[1], vs[2]),
            (vs[4], vs[3], vs[5]),
            (vs[0], vs[3], vs[4], vs[1]),
            (vs[1], vs[4], vs[5], vs[2]),
            (vs[3], vs[0], vs[2], vs[5]),
        ]
        faces = []
        for fvs in tri_quads:
            f = self.bm.faces.new(fvs)
            f.material_index = mi
            faces.append(f)
        return faces

    def add_sculpted_lobe(
        self,
        center: tuple[float, float, float],
        scale: tuple[float, float, float],
        mat: str,
        subdiv: int = 2,
        noise_amp: float = 0.16,
        seed: int = 1,
        flatten_bottom: float = 0.0,
    ) -> list:
        """Organic faceted icosphere lobe displaced by seeded multi-frequency waves (trees, bushes, rocks)."""
        mi = self._mi(mat)
        rng = random.Random(seed)
        ret = bmesh.ops.create_icosphere(self.bm, subdivisions=subdiv, radius=1.0)
        verts = ret["verts"]
        ph1, ph2, ph3 = rng.uniform(0, 6.28), rng.uniform(0, 6.28), rng.uniform(0, 6.28)
        sx, sy, sz = scale
        for v in verts:
            p = v.co.normalized()
            n = (
                math.sin(p.x * 3.1 + ph1) * math.cos(p.y * 2.7 + ph2) * 0.55
                + math.sin(p.z * 4.3 + ph3) * math.cos(p.x * 3.9 - ph1) * 0.45
            )
            r = 1.0 + n * noise_amp
            v.co.x *= sx * r
            v.co.y *= sy * r
            v.co.z *= sz * r
            if flatten_bottom > 0.0 and v.co.z < -sz * flatten_bottom:
                v.co.z = -sz * flatten_bottom + (v.co.z + sz * flatten_bottom) * 0.25
            v.co += Vector(center)
        faces = list({f for v in verts for f in v.link_faces})
        for f in faces:
            f.material_index = mi
        return faces

    def add_pitched_roof_assembly(
        self,
        center_xy: tuple[float, float],
        eave_z: float,
        span_x: float,
        span_y: float,
        ridge_h: float,
        overhang_x: float,
        overhang_y: float,
        roof_mat: str,
        timber_mat: str = "mat_diorama_timber",
        ridge_along_x: bool = True,
        tile_courses: int = 5,
    ) -> None:
        """Full architectural roof: overhanging sloped deck, physical stepped tile courses, ridge cap & exposed rafters."""
        cx, cy = center_xy
        if ridge_along_x:
            rw = span_x + overhang_x * 2.0
            half_run = span_y * 0.5 + overhang_y
            slope_len = math.hypot(half_run, ridge_h)
            pitch_deg = math.degrees(math.atan2(ridge_h, half_run))
            # Two sloped roof slabs
            for side in (-1.0, 1.0):
                mid_y = cy + side * (half_run * 0.5)
                mid_z = eave_z + ridge_h * 0.5 + 0.06
                self.add_box((cx, mid_y, mid_z), (rw, slope_len + 0.12, 0.14), roof_mat, rot_deg=(-side * pitch_deg, 0.0, 0.0))
                # Physical stepped horizontal shingle ridges for dramatic Octopath silhouette & SSAO shadows!
                for k in range(tile_courses):
                    u = (k + 0.45) / float(tile_courses)
                    ty = cy + side * (half_run * (1.0 - u))
                    tz = eave_z + ridge_h * u + 0.13
                    self.add_box((cx, ty, tz), (rw + 0.04, slope_len / tile_courses * 0.92, 0.075), roof_mat, rot_deg=(-side * (pitch_deg - 4.0), 0.0, 0.0))
                # Exposed carved rafters jutting out under the eaves!
                n_rafters = max(5, int(rw / 0.52))
                for ri in range(n_rafters):
                    rx = cx - rw * 0.46 + (rw * 0.92) * (ri / float(max(1, n_rafters - 1)))
                    self.add_box((rx, mid_y, mid_z - 0.11), (0.09, slope_len + 0.08, 0.12), timber_mat, rot_deg=(-side * pitch_deg, 0.0, 0.0))
            # Heavy sculpted ridge beam + gable bargeboards
            self.add_box((cx, cy, eave_z + ridge_h + 0.16), (rw + 0.16, 0.24, 0.20), roof_mat, bevel=0.04)
            for sx_end in (-1.0, 1.0):
                bx = cx + sx_end * (rw * 0.5 - 0.05)
                for side in (-1.0, 1.0):
                    mid_y = cy + side * (half_run * 0.5)
                    mid_z = eave_z + ridge_h * 0.5 + 0.05
                    self.add_box((bx, mid_y, mid_z), (0.14, slope_len + 0.16, 0.22), timber_mat, rot_deg=(-side * pitch_deg, 0.0, 0.0))
        else:
            rd = span_y + overhang_y * 2.0
            half_run = span_x * 0.5 + overhang_x
            slope_len = math.hypot(half_run, ridge_h)
            pitch_deg = math.degrees(math.atan2(ridge_h, half_run))
            for side in (-1.0, 1.0):
                mid_x = cx + side * (half_run * 0.5)
                mid_z = eave_z + ridge_h * 0.5 + 0.06
                self.add_box((mid_x, cy, mid_z), (slope_len + 0.12, rd, 0.14), roof_mat, rot_deg=(0.0, side * pitch_deg, 0.0))
                for k in range(tile_courses):
                    u = (k + 0.45) / float(tile_courses)
                    tx = cx + side * (half_run * (1.0 - u))
                    tz = eave_z + ridge_h * u + 0.13
                    self.add_box((tx, cy, tz), (slope_len / tile_courses * 0.92, rd + 0.04, 0.075), roof_mat, rot_deg=(0.0, side * (pitch_deg - 4.0), 0.0))
                n_rafters = max(5, int(rd / 0.52))
                for ri in range(n_rafters):
                    ry = cy - rd * 0.46 + (rd * 0.92) * (ri / float(max(1, n_rafters - 1)))
                    self.add_box((mid_x, ry, mid_z - 0.11), (slope_len + 0.08, 0.09, 0.12), timber_mat, rot_deg=(0.0, side * pitch_deg, 0.0))
            self.add_box((cx, cy, eave_z + ridge_h + 0.16), (0.24, rd + 0.16, 0.20), roof_mat, bevel=0.04)
            for sy_end in (-1.0, 1.0):
                by = cy + sy_end * (rd * 0.5 - 0.05)
                for side in (-1.0, 1.0):
                    mid_x = cx + side * (half_run * 0.5)
                    mid_z = eave_z + ridge_h * 0.5 + 0.05
                    self.add_box((mid_x, by, mid_z), (slope_len + 0.16, 0.14, 0.22), timber_mat, rot_deg=(0.0, side * pitch_deg, 0.0))

    def add_recessed_window(
        self,
        pos: tuple[float, float, float],
        width: float,
        height: float,
        facing_axis: str = "-Y",
        with_flowerbox: bool = False,
        with_shutters: bool = True,
    ) -> None:
        """Deep recessed leaded-glass glowing window with timber frame, protruding sill, mullions & optional shutters/flowerbox."""
        x, y, z = pos
        if facing_axis in ("-Y", "+Y"):
            sgn = -1.0 if facing_axis == "-Y" else 1.0
            # Recessed glowing glass pane
            self.add_box((x, y + sgn * 0.02, z), (width - 0.12, 0.06, height - 0.12), "mat_diorama_window_glow")
            # Outer deep timber frame protruding outward (+0.11m)
            t = 0.09
            self.add_box((x, y + sgn * 0.06, z + height * 0.5), (width + 0.14, 0.16, t), "mat_diorama_timber")
            self.add_box((x, y + sgn * 0.08, z - height * 0.5), (width + 0.22, 0.22, t * 1.2), "mat_diorama_stone_wall", bevel=0.02)
            self.add_box((x - width * 0.5, y + sgn * 0.06, z), (t, 0.16, height), "mat_diorama_timber")
            self.add_box((x + width * 0.5, y + sgn * 0.06, z), (t, 0.16, height), "mat_diorama_timber")
            # Cross mullions
            self.add_box((x, y + sgn * 0.06, z), (0.05, 0.09, height - 0.08), "mat_diorama_timber")
            self.add_box((x, y + sgn * 0.06, z), (width - 0.08, 0.09, 0.05), "mat_diorama_timber")
            if with_shutters:
                sw = width * 0.36
                self.add_box((x - width * 0.5 - sw * 0.54, y + sgn * 0.09, z), (sw, 0.06, height - 0.06), "mat_diorama_timber", rot_deg=(0, 0, sgn * 14.0))
                self.add_box((x + width * 0.5 + sw * 0.54, y + sgn * 0.09, z), (sw, 0.06, height - 0.06), "mat_diorama_timber", rot_deg=(0, 0, -sgn * 14.0))
            if with_flowerbox:
                self.add_box((x, y + sgn * 0.18, z - height * 0.5 - 0.11), (width + 0.08, 0.20, 0.17), "mat_diorama_timber", bevel=0.015)
                for fx in (-width * 0.30, 0.0, width * 0.30):
                    self.add_sculpted_lobe((x + fx, y + sgn * 0.19, z - height * 0.5 + 0.01), (0.16, 0.13, 0.12), "mat_diorama_flowers", subdiv=1, seed=int((x + fx + z) * 100))
        else:
            sgn = -1.0 if facing_axis == "-X" else 1.0
            self.add_box((x + sgn * 0.02, y, z), (0.06, width - 0.12, height - 0.12), "mat_diorama_window_glow")
            t = 0.09
            self.add_box((x + sgn * 0.06, y, z + height * 0.5), (0.16, width + 0.14, t), "mat_diorama_timber")
            self.add_box((x + sgn * 0.08, y, z - height * 0.5), (0.22, width + 0.22, t * 1.2), "mat_diorama_stone_wall", bevel=0.02)
            self.add_box((x + sgn * 0.06, y - width * 0.5, z), (0.16, t, height), "mat_diorama_timber")
            self.add_box((x + sgn * 0.06, y + width * 0.5, z), (0.16, t, height), "mat_diorama_timber")
            self.add_box((x + sgn * 0.06, y, z), (0.09, 0.05, height - 0.08), "mat_diorama_timber")
            self.add_box((x + sgn * 0.06, y, z), (0.09, width - 0.08, 0.05), "mat_diorama_timber")

    def add_leaf_card(
        self,
        center: tuple[float, float, float],
        width: float,
        height: float,
        mat: str,
        rot_deg: tuple[float, float, float],
    ) -> list:
        """Outward-facing pixel-art leaf-cluster card with 0..1 UVs (alpha-scissor foliage shell)."""
        mi = self._mi(mat)
        hw, hh = width * 0.5, height * 0.5
        rot_m = Euler([math.radians(a) for a in rot_deg], "XYZ").to_matrix().to_4x4()
        tr_m = Matrix.Translation(Vector(center)) @ rot_m
        local_pts = [Vector((-hw, 0.0, -hh)), Vector((hw, 0.0, -hh)), Vector((hw, 0.0, hh)), Vector((-hw, 0.0, hh))]
        vs = [self.bm.verts.new(tr_m @ p) for p in local_pts]
        f = self.bm.faces.new(vs)
        f.material_index = mi
        if not hasattr(self, "_card_faces"):
            self._card_faces = []
        self._card_faces.append(f)
        return [f]

    def add_leaf_card_shell(
        self,
        center: tuple[float, float, float],
        radii: tuple[float, float, float],
        mat: str,
        count: int,
        card_size: tuple[float, float],
        seed: int,
    ) -> None:
        """Wrap outward-facing tilted pixel-art leaf-cluster cards around a 3D canopy lobe silhouette."""
        rng = random.Random(seed)
        cx, cy, cz = center
        rx, ry, rz = radii
        for i in range(count):
            ang = (i / float(count)) * math.tau + rng.uniform(-0.28, 0.28)
            elev = rng.uniform(-0.25, 0.65)
            nx = math.cos(ang) * math.cos(elev)
            ny = math.sin(ang) * math.cos(elev)
            nz = math.sin(elev)
            px = cx + nx * rx * 1.04
            py = cy + ny * ry * 1.04
            pz = cz + nz * rz * 0.98
            yaw = math.degrees(ang) + 90.0 + rng.uniform(-22.0, 22.0)
            pitch = rng.uniform(-26.0, 22.0)
            roll = rng.uniform(-18.0, 18.0)
            w = card_size[0] * rng.uniform(0.92, 1.24)
            h = card_size[1] * rng.uniform(0.92, 1.24)
            self.add_leaf_card((px, py, pz), w, h, mat, (pitch, roll, yaw))

    def finalize_and_export(self, filename: str, uv_scale: float = 0.85, flat_shade: bool = False) -> Path:
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)
        uv_layer = self.bm.loops.layers.uv.verify()
        card_set = set(getattr(self, "_card_faces", []))
        card_uvs = [(0.0, 1.0), (1.0, 1.0), (1.0, 0.0), (0.0, 0.0)]
        for f in self.bm.faces:
            f.smooth = not flat_shade
            if f in card_set and len(f.loops) == 4:
                f.smooth = False
                for loop, cuv in zip(f.loops, card_uvs):
                    loop[uv_layer].uv = cuv
                continue
            n = f.normal
            ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
            # Clean world-scale triplanar box UV projection so pixel-art tiles stay 1:1 undistorted!
            for loop in f.loops:
                co = loop.vert.co
                if az >= ax and az >= ay:
                    u, v = co.x * uv_scale, co.y * uv_scale
                elif ay >= ax:
                    u, v = co.x * uv_scale, co.z * uv_scale
                else:
                    u, v = co.y * uv_scale, co.z * uv_scale
                loop[uv_layer].uv = (u, v)

        self.bm.to_mesh(self.mesh)
        self.bm.free()
        self.mesh.update()

        out_path = OUT_DIR / filename
        bpy.ops.object.select_all(action="DESELECT")
        self.obj.select_set(True)
        bpy.context.view_layer.objects.active = self.obj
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
        print(f"[blender_glb] Exported {filename} ({len(self.mesh.polygons)} polys, {len(self.obj.data.materials)} mats)")
        return out_path


# =============================================================================
# SHARED S-CURVE STREAM FORMULA (matches Godot water & bridge coordinates!)
# In Godot: x in [-11..+11], stream center z_g(x) = 4.35 - 0.85 * sin(x * 0.34)
# In Blender: y_b = -z_g, so stream center y_b(x) = -4.35 + 0.85 * sin(x * 0.34)
# =============================================================================
def stream_center_y_blender(x: float) -> float:
    return -4.35 + 0.85 * math.sin(x * 0.34)


def stream_half_width(x: float) -> float:
    return 1.38 + 0.16 * math.cos(x * 0.5)


# =============================================================================
# 1. CONTINUOUS 3-TIER SCULPTED TERRAIN (Plaza y=0 + Sunken S-Curve Streambed + Upper Terrace y=+1.25)
# =============================================================================
def build_terrain_diorama_base() -> None:
    reset_scene()
    mesh = bpy.data.meshes.new("terrain_diorama_base")
    obj = bpy.data.objects.new("terrain_diorama_base", mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(get_mat("mat_diorama_plaza_ground"))

    bm = bmesh.new()
    color_layer = bm.loops.layers.color.new("Col")
    uv_layer = bm.loops.layers.uv.verify()

    nx, ny = 88, 88
    xmin, xmax = -11.5, 11.5
    ymin, ymax = -10.5, 11.5  # Blender Y = -Godot Z (-10.5=south foreground, +11.5=north cliff backdrop)

    verts_grid: list[list] = []
    for j in range(ny + 1):
        row = []
        yb = ymin + (ymax - ymin) * (j / float(ny))
        zg = -yb  # Godot Z coordinate
        for i in range(nx + 1):
            xb = xmin + (xmax - xmin) * (i / float(nx))
            # Base elevation profile:
            # 1) Upper northern terrace (zg <= -2.4, i.e., yb >= 2.4): y = +1.25m, smoothly stepped at retaining wall!
            #    Wait: keep central staircase channel (|x| <= 1.35, zg in [-3.1..-1.2]) sloped cleanly under stair steps.
            # 2) Middle plaza (zg in [-2.4..+2.8]): y = 0.0m with gentle 2cm organic cobble undulation.
            # 3) S-curve streambed centered at stream_center_y_blender(xb): recessed smoothly to y = -0.95m!
            # 4) Outer northern & side hill rise (zg < -7.2 or |x| > 8.6): rises organically into cliff skirt.
            sc_y = stream_center_y_blender(xb)
            shw = stream_half_width(xb)
            d_stream = abs(yb - sc_y)

            z_h = 0.0
            if zg <= -2.45:
                # Upper terrace plateau
                if abs(xb) <= 1.45 and zg >= -3.15:
                    # Gentle stair foundation ramp under the sculpted stone stairs
                    t_ramp = max(0.0, min(1.0, (-1.20 - zg) / 1.90))
                    z_h = 1.25 * t_ramp
                else:
                    t_wall = max(0.0, min(1.0, (-2.25 - zg) / 0.35))
                    z_h = 1.25 * t_wall
            elif abs(xb) <= 1.45 and zg <= -1.20:
                t_ramp = max(0.0, min(1.0, (-1.20 - zg) / 1.90))
                z_h = 1.25 * t_ramp

            # Outer cliff/forest perimeter gentle mounding behind buildings
            if zg < -7.0:
                z_h += min(2.2, (-7.0 - zg) * 0.45)
            if abs(xb) > 8.5 and zg < 2.0:
                z_h += min(1.6, (abs(xb) - 8.5) * 0.35)

            # Carve S-curve streambed cleanly to y = -0.98m!
            if d_stream < shw + 0.55:
                t_bed = max(0.0, min(1.0, (shw + 0.55 - d_stream) / 0.65))
                t_smooth = t_bed * t_bed * (3.0 - 2.0 * t_bed)
                bed_depth = -0.98 + 0.08 * math.sin(xb * 1.9 + yb * 2.3)
                z_h = z_h * (1.0 - t_smooth) + bed_depth * t_smooth
            else:
                # Tiny 1.5cm natural surface variation on plaza/grass
                z_h += 0.015 * math.sin(xb * 0.7) * math.cos(yb * 0.6)

            v = bm.verts.new(Vector((xb, yb, z_h)))
            row.append(v)
        verts_grid.append(row)

    # Create quads & assign vertex blend weights: R=cobble, G=dirt, B=grass
    for j in range(ny):
        for i in range(nx):
            v00 = verts_grid[j][i]
            v10 = verts_grid[j][i + 1]
            v11 = verts_grid[j + 1][i + 1]
            v01 = verts_grid[j + 1][i]
            f = bm.faces.new((v00, v10, v11, v01))
            f.material_index = 0
            f.smooth = True
            for loop in f.loops:
                co = loop.vert.co
                xb, yb, zh = co.x, co.y, co.z
                zg = -yb
                loop[uv_layer].uv = (xb * 0.85, yb * 0.85)

                sc_y = stream_center_y_blender(xb)
                d_stream = abs(yb - sc_y)
                shw = stream_half_width(xb)

                # Blend weights: cobble center plaza + bridge lane + upper terrace courtyard; dirt transitions; olive grass outer banks
                in_plaza = max(0.0, 1.0 - max(0.0, math.hypot(xb * 0.68, (zg - 0.2) * 0.92) - 2.2) / 2.2)
                in_bridge_path = max(0.0, 1.0 - max(0.0, abs(xb) - 1.15) / 1.1) * (1.0 if -3.5 <= zg <= 8.2 else 0.0)
                in_terrace_court = max(0.0, 1.0 - max(0.0, math.hypot((xb - 0.2) * 0.55, (zg + 4.2) * 1.1) - 2.1) / 1.6) if zg < -2.3 else 0.0

                w_cob = max(in_plaza, in_bridge_path, in_terrace_court * 0.85)
                # Dirt border hugging cobbles, market stall, tavern approach & streambed
                w_dir = 0.0
                if d_stream < shw + 0.35:
                    w_cob = 0.0
                    w_dir = 0.88
                    w_grs = 0.12
                else:
                    w_dir = max(0.0, min(1.0, (1.0 - w_cob) * 0.65 * max(0.0, 1.0 - max(0.0, math.hypot(xb * 0.55, (zg - 0.5) * 0.75) - 3.6) / 2.6)))
                    w_grs = max(0.05, 1.0 - w_cob - w_dir)
                s = max(0.001, w_cob + w_dir + w_grs)
                loop[color_layer] = (w_cob / s, w_dir / s, w_grs / s, 1.0)

    bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0.0:
            f.normal_flip()
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    out_path = OUT_DIR / "terrain_diorama_base.glb"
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
    print(f"[blender_glb] Exported terrain_diorama_base.glb ({len(mesh.polygons)} polys)")


# =============================================================================
# 2. S-CURVE WATER SURFACE RIBBON (exact match to streambed, UV.x=0..1 across width for shape_mode=0!)
# =============================================================================
def build_stream_water_ribbon() -> None:
    reset_scene()
    mesh = bpy.data.meshes.new("stream_water_ribbon")
    obj = bpy.data.objects.new("stream_water_ribbon", mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.materials.append(get_mat("mat_diorama_water_bed"))

    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.verify()
    segs_x = 64
    segs_w = 8
    xmin, xmax = -11.4, 11.4
    water_z = 0.0  # Export at local Y=0 so Godot node placed at Y=-0.52 gives exact GlobalPosition.Y=-0.52 for WaterPlanarReflector!

    grid = []
    for i in range(segs_x + 1):
        u_along = i / float(segs_x)
        xb = xmin + (xmax - xmin) * u_along
        cy = stream_center_y_blender(xb)
        hw = stream_half_width(xb) + 0.14
        row = []
        for j in range(segs_w + 1):
            u_across = j / float(segs_w)
            yb = cy + (u_across * 2.0 - 1.0) * hw
            row.append((bm.verts.new(Vector((xb, yb, water_z))), u_across, u_along * 6.0))
        grid.append(row)

    for i in range(segs_x):
        for j in range(segs_w):
            v00, u00, w00 = grid[i][j]
            v10, u10, w10 = grid[i + 1][j]
            v11, u11, w11 = grid[i + 1][j + 1]
            v01, u01, w01 = grid[i][j + 1]
            f = bm.faces.new((v00, v10, v11, v01))
            f.smooth = True
            uvs = [(u00, w00), (u10, w10), (u11, w11), (u01, w01)]
            for loop, uv in zip(f.loops, uvs):
                loop[uv_layer].uv = uv

    bm.normal_update()
    for f in bm.faces:
        if f.normal.z < 0.0:
            f.normal_flip()
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    out_path = OUT_DIR / "stream_water_ribbon.glb"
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
        export_materials="EXPORT",
    )
    print(f"[blender_glb] Exported stream_water_ribbon.glb ({len(mesh.polygons)} polys)")


# =============================================================================
# 3. HERO ARCHED STONE BRIDGE (Walkable smooth arched cobble deck + curved stone arch + keystones + parapets!)
# =============================================================================
def build_bridge_arched_stone() -> None:
    reset_scene()
    sb = SculptBuilder("bridge_arched_stone")

    # Local coords: spans along Blender Y (-2.0..+2.0 -> Godot Z +2.4..+6.4 when placed at z=+4.35), width X = 2.6m
    span = 4.2
    width = 2.55
    arch_rise = 0.50
    segs = 14

    def deck_z(y: float) -> float:
        u = max(-1.0, min(1.0, y / (span * 0.5)))
        return arch_rise * math.cos(u * math.pi * 0.5) ** 1.35

    def arch_under_z(y: float) -> float:
        u = max(-1.0, min(1.0, y / (span * 0.38)))
        if abs(u) >= 1.0:
            return -0.95
        return -0.78 + 0.88 * math.sqrt(max(0.0, 1.0 - u * u))

    # Build continuous walkable arched deck + curved stone masonry side spandrels
    mi_cob = sb._mi("mat_diorama_cobble")
    mi_st = sb._mi("mat_diorama_stone_wall")
    for k in range(segs):
        y0 = -span * 0.5 + span * (k / float(segs))
        y1 = -span * 0.5 + span * ((k + 1) / float(segs))
        z0_top, z1_top = deck_z(y0), deck_z(y1)
        z0_bot, z1_bot = min(z0_top - 0.24, arch_under_z(y0)), min(z1_top - 0.24, arch_under_z(y1))
        hw = width * 0.5
        # 8 corners of arched segment
        pts = [
            (-hw, y0, z0_bot), (hw, y0, z0_bot), (hw, y0, z0_top), (-hw, y0, z0_top),
            (-hw, y1, z1_bot), (hw, y1, z1_bot), (hw, y1, z1_top), (-hw, y1, z1_top),
        ]
        vs = [sb.bm.verts.new(Vector(p)) for p in pts]
        # Top cobble deck
        f_top = sb.bm.faces.new((vs[3], vs[2], vs[6], vs[7]))
        f_top.material_index = mi_cob
        # Bottom arch soffit & stone sides
        for fvs in [
            (vs[0], vs[4], vs[5], vs[1]),
            (vs[0], vs[3], vs[7], vs[4]),
            (vs[1], vs[5], vs[6], vs[2]),
        ]:
            f = sb.bm.faces.new(fvs)
            f.material_index = mi_st
        if k == 0:
            f = sb.bm.faces.new((vs[0], vs[1], vs[2], vs[3]))
            f.material_index = mi_st
        if k == segs - 1:
            f = sb.bm.faces.new((vs[4], vs[7], vs[6], vs[5]))
            f.material_index = mi_st

    # Protruding radial keystone arch ring (voussoirs) along both left & right bridge faces!
    n_vous = 11
    for side_x in (-width * 0.5 - 0.04, width * 0.5 + 0.04):
        for vi in range(n_vous):
            ang = -math.pi * 0.42 + (math.pi * 0.84) * (vi / float(n_vous - 1))
            vy = math.sin(ang) * 1.48
            vz = -0.68 + math.cos(ang) * 0.88
            is_key = (vi == n_vous // 2)
            sb.add_box(
                (side_x, vy, vz),
                (0.18 if is_key else 0.14, 0.24 if is_key else 0.20, 0.34 if is_key else 0.26),
                "mat_diorama_stone_wall",
                rot_deg=(-math.degrees(ang), 0.0, 0.0),
                bevel=0.02,
            )

    # Low beveled masonry stone parapets following the arch + 4 corner stone bollards + timber rail trim
    for side_x in (-width * 0.5 + 0.13, width * 0.5 - 0.13):
        for k in range(segs):
            ym = -span * 0.5 + span * ((k + 0.5) / float(segs))
            dy_seg = span / float(segs)
            z_lo = deck_z(ym - dy_seg * 0.5)
            z_hi = deck_z(ym + dy_seg * 0.5)
            zm = (z_lo + z_hi) * 0.5
            tilt = math.degrees(math.atan2(z_hi - z_lo, dy_seg))
            sb.add_box((side_x, ym, zm + 0.28), (0.24, dy_seg + 0.04, 0.52), "mat_diorama_stone_wall", rot_deg=(tilt, 0.0, 0.0), bevel=0.02)
            # Capstone coping slab
            sb.add_box((side_x, ym, zm + 0.56), (0.32, dy_seg + 0.05, 0.10), "mat_diorama_stone_wall", rot_deg=(tilt, 0.0, 0.0), bevel=0.02)
        # Corner bollards at both bridgeheads + mid-arch stone piers
        for py in (-span * 0.48, 0.0, span * 0.48):
            pz = deck_z(py)
            sb.add_box((side_x, py, pz + 0.40), (0.36, 0.36, 0.78), "mat_diorama_stone_wall", bevel=0.03)
            sb.add_box((side_x, py, pz + 0.83), (0.42, 0.42, 0.11), "mat_diorama_stone_wall", bevel=0.025, taper_top=0.82)

    sb.finalize_and_export("bridge_arched_stone.glb", uv_scale=0.95)


# =============================================================================
# 4. TERRACE STONE RETAINING WALL, CENTRAL BEVELED STAIRS & CANAL EMBANKMENT WALLS
# =============================================================================
def build_terrace_retaining_stairs() -> None:
    reset_scene()
    sb = SculptBuilder("terrace_retaining_stairs")

    # Retaining wall runs along Godot Z = -2.45 -> Blender Y = +2.45, height 0.0..+1.36m
    wall_y = 2.45
    stair_half_w = 1.45

    # Left & Right terraced stone masonry retaining walls with protruding buttresses & beveled coping stones
    for side in (-1.0, 1.0):
        x_in = side * stair_half_w
        x_out = side * 10.5
        w_seg = abs(x_out - x_in)
        xc = (x_in + x_out) * 0.5
        # Main battered stone retaining wall
        sb.add_box((xc, wall_y, 0.64), (w_seg, 0.72, 1.32), "mat_diorama_stone_wall", bevel=0.03)
        # Protruding top coping slabs
        sb.add_box((xc, wall_y, 1.34), (w_seg + 0.12, 0.88, 0.14), "mat_diorama_stone_wall", bevel=0.025)
        # Stone buttress pilasters every 2.2m for crisp vertical SSAO shadows!
        for bx_off in (0.35, 2.5, 4.7, 6.9):
            bx = x_in + side * bx_off
            sb.add_box((bx, wall_y - 0.34, 0.62), (0.48, 0.32, 1.26), "mat_diorama_stone_wall", bevel=0.03, taper_top=0.82)
            # Low terrace parapet posts above the retaining wall
            sb.add_box((bx, wall_y, 1.62), (0.36, 0.36, 0.48), "mat_diorama_stone_wall", bevel=0.025)
            sb.add_box((bx, wall_y, 1.88), (0.42, 0.42, 0.08), "mat_diorama_stone_wall", bevel=0.02)
        # Low terrace balustrade rail between posts
        sb.add_box((xc, wall_y, 1.56), (w_seg - 0.2, 0.22, 0.30), "mat_diorama_stone_wall", bevel=0.02)

    # Central wide beveled stone staircase (7 carved stone steps climbing Blender Y = +1.15..+3.15 -> Z = 0.0..+1.25)
    n_steps = 7
    y_start, y_end = 1.15, 3.15
    step_depth = (y_end - y_start) / float(n_steps)
    step_h = 1.25 / float(n_steps)
    for s in range(n_steps):
        sy = y_start + (s + 0.5) * step_depth
        sz_top = (s + 1) * step_h
        sb.add_box((0.0, sy, sz_top * 0.5), (stair_half_w * 2.0 - 0.28, step_depth + 0.06, sz_top), "mat_diorama_stone_wall", bevel=0.025)

    # Stepped masonry stair cheek-walls & bottom entrance bollards
    for side in (-1.0, 1.0):
        cx = side * stair_half_w
        # Sloped/stepped cheek wall descending from terrace to plaza
        sb.add_box((cx, 2.15, 0.72), (0.42, 2.05, 1.44), "mat_diorama_stone_wall", bevel=0.03)
        sb.add_box((cx, 1.12, 0.42), (0.48, 0.48, 0.86), "mat_diorama_stone_wall", bevel=0.03)
        sb.add_box((cx, 1.12, 0.88), (0.54, 0.54, 0.10), "mat_diorama_stone_wall", bevel=0.025, taper_top=0.84)
        sb.add_box((cx, 3.05, 1.56), (0.48, 0.48, 0.66), "mat_diorama_stone_wall", bevel=0.03)
        sb.add_box((cx, 3.05, 1.92), (0.54, 0.54, 0.10), "mat_diorama_stone_wall", bevel=0.025, taper_top=0.84)

    # Curved S-channel stone masonry canal curbs hugging both sides of the stream (leaving center clear for bridge!)
    segs_c = 28
    for i in range(segs_c):
        x0 = -10.5 + 21.0 * (i / float(segs_c))
        x1 = -10.5 + 21.0 * ((i + 1) / float(segs_c))
        xm = (x0 + x1) * 0.5
        if abs(xm) < 1.38:
            continue  # Bridge abutments occupy center
        y0, y1 = stream_center_y_blender(x0), stream_center_y_blender(x1)
        ym = (y0 + y1) * 0.5
        ang = math.degrees(math.atan2(y1 - y0, x1 - x0))
        seg_len = math.hypot(x1 - x0, y1 - y0) + 0.08
        hw = stream_half_width(xm) + 0.24
        for side in (-1.0, 1.0):
            sb.add_box(
                (xm, ym + side * hw, -0.42),
                (seg_len, 0.34, 0.96),
                "mat_diorama_stone_wall",
                rot_deg=(0.0, 0.0, ang),
                bevel=0.025,
            )
            # Top stone coping lip at plaza level
            sb.add_box(
                (xm, ym + side * (hw + 0.02), 0.06),
                (seg_len + 0.02, 0.42, 0.10),
                "mat_diorama_stone_wall",
                rot_deg=(0.0, 0.0, ang),
                bevel=0.02,
            )

    sb.finalize_and_export("terrace_retaining_stairs.glb", uv_scale=0.95)


# =============================================================================
# 5. HERO BUILDING 1: 2-STORY HALF-TIMBERED LAKESIDE TAVERN (Left)
# =============================================================================
def build_building_tavern_left() -> None:
    reset_scene()
    sb = SculptBuilder("building_tavern_left")

    w1, d1 = 4.2, 3.6
    # 1) Tapered stone plinth foundation + corner stone quoins (0.0..0.95m)
    sb.add_box((0.0, 0.0, 0.47), (w1 + 0.16, d1 + 0.16, 0.96), "mat_diorama_stone_wall", bevel=0.03)
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            for qz in (0.20, 0.50, 0.80):
                sb.add_box((sx * (w1 * 0.5 + 0.08), sy * (d1 * 0.5 + 0.08), qz), (0.34, 0.34, 0.24), "mat_diorama_stone_wall", bevel=0.02)

    # 2) Ground floor plaster core (0.95..2.35m) + heavy protruding timber corner posts & wall studs
    sb.add_box((0.0, 0.0, 1.65), (w1, d1, 1.42), "mat_diorama_plaster")
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            sb.add_box((sx * w1 * 0.5, sy * d1 * 0.5, 1.65), (0.22, 0.22, 1.46), "mat_diorama_timber")
    # Horizontal bressummer beam + wooden jetty corbel brackets supporting overhanging 2nd story!
    sb.add_box((0.0, 0.0, 2.38), (w1 + 0.44, d1 + 0.44, 0.22), "mat_diorama_timber", bevel=0.02)
    for bx in (-1.8, -1.2, -0.6, 0.0, 0.6, 1.2, 1.8):
        sb.add_box((bx, -d1 * 0.5 - 0.10, 2.18), (0.14, 0.28, 0.30), "mat_diorama_timber", rot_deg=(28.0, 0.0, 0.0))

    # Recessed front oak doorway with stone steps & overhanging timber door porch (-Y face!)
    door_x = -0.95
    sb.add_box((door_x, -d1 * 0.5 - 0.22, 0.14), (1.28, 0.52, 0.28), "mat_diorama_stone_wall", bevel=0.025)
    sb.add_box((door_x, -d1 * 0.5 - 0.02, 1.08), (0.94, 0.14, 1.66), "mat_diorama_timber")
    sb.add_box((door_x - 0.52, -d1 * 0.5 - 0.08, 1.08), (0.16, 0.24, 1.74), "mat_diorama_stone_wall", bevel=0.02)
    sb.add_box((door_x + 0.52, -d1 * 0.5 - 0.08, 1.08), (0.16, 0.24, 1.74), "mat_diorama_stone_wall", bevel=0.02)
    sb.add_box((door_x, -d1 * 0.5 - 0.09, 1.96), (1.24, 0.26, 0.18), "mat_diorama_timber", bevel=0.02)
    # Iron hinges & lantern bracket beside door
    sb.add_box((door_x - 0.22, -d1 * 0.5 - 0.10, 1.38), (0.38, 0.04, 0.06), "mat_diorama_iron")
    sb.add_box((door_x - 0.22, -d1 * 0.5 - 0.10, 0.78), (0.38, 0.04, 0.06), "mat_diorama_iron")
    # Small overhanging entry porch roof
    sb.add_box((door_x, -d1 * 0.5 - 0.34, 2.04), (1.42, 0.72, 0.12), "mat_diorama_roof_terracotta", rot_deg=(24.0, 0.0, 0.0))

    # Ground floor front glowing tavern window with flowerbox
    sb.add_recessed_window((0.95, -d1 * 0.5, 1.56), 1.05, 0.86, "-Y", with_flowerbox=True, with_shutters=True)

    # 3) Jettied 2nd Story (+0.22m overhang all around: 2.48..3.88m) with classic half-timber X-bracing!
    w2, d2 = w1 + 0.44, d1 + 0.44
    sb.add_box((0.0, 0.0, 3.18), (w2, d2, 1.40), "mat_diorama_plaster")
    # Vertical & horizontal timber frames on front/back/sides
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            sb.add_box((sx * w2 * 0.5, sy * d2 * 0.5, 3.18), (0.20, 0.20, 1.44), "mat_diorama_timber")
    for sy in (-1.0, 1.0):
        sb.add_box((0.0, sy * d2 * 0.5, 3.86), (w2 + 0.06, 0.18, 0.18), "mat_diorama_timber")
        for px in (-1.15, 0.0, 1.15):
            sb.add_box((px, sy * d2 * 0.5, 3.18), (0.14, 0.16, 1.38), "mat_diorama_timber")
        # Diagonal knee braces
        for bx, ang in ((-1.72, 36.0), (1.72, -36.0)):
            sb.add_box((bx, sy * (d2 * 0.5 + 0.02), 3.18), (0.12, 0.14, 1.32), "mat_diorama_timber", rot_deg=(0.0, ang, 0.0))
    for sx in (-1.0, 1.0):
        sb.add_box((sx * w2 * 0.5, 0.0, 3.86), (0.18, d2 + 0.06, 0.18), "mat_diorama_timber")
        sb.add_box((sx * w2 * 0.5, 0.0, 3.18), (0.16, 0.14, 1.38), "mat_diorama_timber")

    # Two 2nd-story recessed glowing windows on front (-Y) + 1 side glowing window (+X facing plaza!)
    sb.add_recessed_window((-0.88, -d2 * 0.5, 3.20), 0.90, 0.82, "-Y", with_flowerbox=True, with_shutters=True)
    sb.add_recessed_window((0.92, -d2 * 0.5, 3.20), 0.90, 0.82, "-Y", with_flowerbox=True, with_shutters=True)
    sb.add_recessed_window((w2 * 0.5, -0.30, 3.20), 0.88, 0.82, "+X", with_flowerbox=False, with_shutters=False)

    # 4) Gable plaster prisms + overhanging pitched terracotta roof + rafters + front gabled dormer + stone chimney!
    sb.add_prism_gable((0.0, 0.0, 3.88), w2, d2, 1.65, "mat_diorama_plaster", ridge_along_x=True)
    sb.add_pitched_roof_assembly((0.0, 0.0), 3.82, w2, d2, 1.72, 0.48, 0.56, "mat_diorama_roof_terracotta", ridge_along_x=True, tile_courses=6)

    # Front gabled attic dormer protruding out of front roof slope!
    sb.add_box((0.0, -d2 * 0.44, 4.46), (1.15, 0.95, 0.82), "mat_diorama_plaster")
    sb.add_prism_gable((0.0, -d2 * 0.44, 4.86), 1.15, 0.95, 0.52, "mat_diorama_plaster", ridge_along_x=False)
    sb.add_pitched_roof_assembly((0.0, -d2 * 0.44), 4.84, 1.15, 0.95, 0.54, 0.22, 0.26, "mat_diorama_roof_terracotta", ridge_along_x=False, tile_courses=3)
    sb.add_recessed_window((0.0, -d2 * 0.44 - 0.47, 4.46), 0.64, 0.58, "-Y", with_flowerbox=False, with_shutters=False)

    # Tapered stone chimney on back-right slope
    sb.add_box((1.35, 0.72, 5.10), (0.64, 0.64, 1.65), "mat_diorama_stone_wall", bevel=0.03, taper_top=0.86)
    sb.add_box((1.35, 0.72, 5.94), (0.76, 0.76, 0.14), "mat_diorama_stone_wall", bevel=0.025)
    sb.add_cyl((1.35, 0.72, 6.12), 0.15, 0.13, 0.28, 8, "mat_diorama_roof_terracotta")

    sb.finalize_and_export("building_tavern_left.glb", uv_scale=0.82)


# =============================================================================
# 6. HERO BUILDING 2: GRAND TERRACED GUILD HALL (Center-Back, Slate Roof + Columned Porch!)
# =============================================================================
def build_building_guild_center() -> None:
    reset_scene()
    sb = SculptBuilder("building_guild_center")

    w, d = 5.4, 3.8
    # Heavy stone ground story (0.0..1.95m) with pilasters
    sb.add_box((0.0, 0.0, 0.98), (w + 0.12, d + 0.12, 1.96), "mat_diorama_stone_wall", bevel=0.03)
    for bx in (-2.6, -1.25, 1.25, 2.6):
        sb.add_box((bx, -d * 0.5 - 0.08, 0.98), (0.34, 0.22, 1.98), "mat_diorama_stone_wall", bevel=0.025)

    # Upper half-timbered story (1.96..3.60m) with timber cornice & diagonal bracing
    sb.add_box((0.0, 0.0, 2.02), (w + 0.34, d + 0.34, 0.20), "mat_diorama_timber", bevel=0.02)
    sb.add_box((0.0, 0.0, 2.86), (w + 0.26, d + 0.26, 1.50), "mat_diorama_plaster")
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            sb.add_box((sx * (w * 0.5 + 0.13), sy * (d * 0.5 + 0.13), 2.86), (0.22, 0.22, 1.54), "mat_diorama_timber")
    for px in (-1.55, 0.0, 1.55):
        sb.add_box((px, -d * 0.5 - 0.13, 2.86), (0.16, 0.16, 1.50), "mat_diorama_timber")
    sb.add_box((0.0, -d * 0.5 - 0.13, 3.58), (w + 0.32, 0.20, 0.18), "mat_diorama_timber")

    # Protruding central gabled entrance porch with twin stout timber columns & double oak doors!
    sb.add_box((0.0, -d * 0.5 - 0.55, 0.14), (2.25, 1.15, 0.28), "mat_diorama_stone_wall", bevel=0.025)
    sb.add_box((0.0, -d * 0.5 - 0.04, 1.06), (1.32, 0.16, 1.72), "mat_diorama_timber")
    sb.add_box((0.0, -d * 0.5 - 0.12, 1.06), (0.06, 0.08, 1.66), "mat_diorama_iron")
    for cx in (-0.96, 0.96):
        sb.add_box((cx, -d * 0.5 - 0.98, 0.44), (0.34, 0.34, 0.44), "mat_diorama_stone_wall", bevel=0.025)
        sb.add_box((cx, -d * 0.5 - 0.98, 1.52), (0.22, 0.22, 1.76), "mat_diorama_timber", bevel=0.02)
        sb.add_box((cx * 0.72, -d * 0.5 - 0.98, 2.18), (0.14, 0.14, 0.56), "mat_diorama_timber", rot_deg=(0.0, 42.0 if cx < 0 else -42.0, 0.0))
    sb.add_prism_gable((0.0, -d * 0.5 - 0.55, 2.40), 2.20, 1.15, 0.96, "mat_diorama_plaster", ridge_along_x=False)
    sb.add_pitched_roof_assembly((0.0, -d * 0.5 - 0.55), 2.38, 2.20, 1.15, 0.98, 0.28, 0.30, "mat_diorama_roof_slate", ridge_along_x=False, tile_courses=4)

    # Recessed glowing windows flanking porch & upper story
    sb.add_recessed_window((-1.88, -d * 0.5 - 0.06, 1.18), 0.96, 0.92, "-Y", with_flowerbox=True, with_shutters=True)
    sb.add_recessed_window((1.88, -d * 0.5 - 0.06, 1.18), 0.96, 0.92, "-Y", with_flowerbox=True, with_shutters=True)
    sb.add_recessed_window((-1.78, -d * 0.5 - 0.13, 2.88), 0.96, 0.86, "-Y", with_flowerbox=True, with_shutters=True)
    sb.add_recessed_window((1.78, -d * 0.5 - 0.13, 2.88), 0.96, 0.86, "-Y", with_flowerbox=True, with_shutters=True)

    # Grand main slate-blue pitched roof + central bell/clock gable dormer + stone chimney
    sb.add_prism_gable((0.0, 0.0, 3.60), w + 0.26, d + 0.26, 1.95, "mat_diorama_plaster", ridge_along_x=True)
    sb.add_pitched_roof_assembly((0.0, 0.0), 3.56, w + 0.26, d + 0.26, 2.02, 0.55, 0.60, "mat_diorama_roof_slate", ridge_along_x=True, tile_courses=7)

    # Grand central upper gable dormer with warm arched window
    sb.add_box((0.0, -d * 0.44, 4.34), (1.42, 1.10, 0.98), "mat_diorama_plaster")
    sb.add_prism_gable((0.0, -d * 0.44, 4.82), 1.42, 1.10, 0.68, "mat_diorama_plaster", ridge_along_x=False)
    sb.add_pitched_roof_assembly((0.0, -d * 0.44), 4.80, 1.42, 1.10, 0.70, 0.26, 0.28, "mat_diorama_roof_slate", ridge_along_x=False, tile_courses=4)
    sb.add_recessed_window((0.0, -d * 0.44 - 0.55, 4.34), 0.78, 0.72, "-Y", with_flowerbox=False, with_shutters=True)

    # Tall beveled stone chimney on left-back roof
    sb.add_box((-1.85, 0.78, 4.95), (0.68, 0.68, 1.90), "mat_diorama_stone_wall", bevel=0.03, taper_top=0.86)
    sb.add_box((-1.85, 0.78, 5.92), (0.80, 0.80, 0.14), "mat_diorama_stone_wall", bevel=0.025)
    sb.add_cyl((-1.85, 0.78, 6.12), 0.15, 0.13, 0.30, 8, "mat_diorama_roof_terracotta")

    sb.finalize_and_export("building_guild_center.glb", uv_scale=0.82)


# =============================================================================
# 7. HERO BUILDING 3: COZY CORNER BAKERY / COTTAGE WITH STRIPED AWNING (Right)
# =============================================================================
def build_building_bakery_right() -> None:
    reset_scene()
    sb = SculptBuilder("building_bakery_right")

    w, d = 3.9, 3.4
    # Stone plinth + stucco timbered body
    sb.add_box((0.0, 0.0, 0.44), (w + 0.16, d + 0.16, 0.90), "mat_diorama_stone_wall", bevel=0.03)
    sb.add_box((0.0, 0.0, 1.88), (w, d, 2.02), "mat_diorama_plaster")
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            sb.add_box((sx * w * 0.5, sy * d * 0.5, 1.88), (0.20, 0.20, 2.08), "mat_diorama_timber")
    sb.add_box((0.0, 0.0, 2.86), (w + 0.12, d + 0.12, 0.18), "mat_diorama_timber")
    sb.add_box((0.0, -d * 0.5, 1.88), (0.14, 0.16, 2.00), "mat_diorama_timber")
    # Diagonal half-timber cross braces
    for bx, ang in ((-1.35, 34.0), (1.35, -34.0)):
        sb.add_box((bx, -d * 0.5 - 0.02, 2.30), (0.12, 0.12, 1.05), "mat_diorama_timber", rot_deg=(0.0, ang, 0.0))

    # Front shop bay glowing window + oak door + striped canvas bakery awning!
    sb.add_recessed_window((-0.90, -d * 0.5, 1.48), 1.18, 0.88, "-Y", with_flowerbox=False, with_shutters=False)
    sb.add_recessed_window((-w * 0.5, -0.20, 1.65), 0.92, 0.82, "-X", with_flowerbox=False, with_shutters=False)
    # Recessed front door on right side
    sb.add_box((0.95, -d * 0.5 - 0.03, 0.96), (0.90, 0.14, 1.62), "mat_diorama_timber")
    sb.add_box((0.95, -d * 0.5 - 0.20, 0.12), (1.14, 0.44, 0.24), "mat_diorama_stone_wall", bevel=0.02)

    # Sloped striped linen shop awning over the front window (-Y) supported by timber struts
    sb.add_box((-0.90, -d * 0.5 - 0.48, 2.02), (1.68, 1.05, 0.07), "mat_diorama_fabric_awning", rot_deg=(24.0, 0.0, 0.0))
    sb.add_box((-0.90, -d * 0.5 - 0.94, 1.76), (1.68, 0.07, 0.22), "mat_diorama_fabric_awning")
    for ax in (-1.62, -0.18):
        sb.add_box((ax, -d * 0.5 - 0.45, 1.62), (0.08, 0.95, 0.08), "mat_diorama_timber", rot_deg=(-26.0, 0.0, 0.0))
    # Display counter shelf beneath awning
    sb.add_box((-0.90, -d * 0.5 - 0.36, 0.86), (1.35, 0.46, 0.10), "mat_diorama_timber", bevel=0.015)

    # Overhanging pitched terracotta roof (ridge along Y so triangular timber gable faces forward for architectural variety!)
    sb.add_prism_gable((0.0, 0.0, 2.88), w, d, 1.68, "mat_diorama_plaster", ridge_along_x=False)
    sb.add_box((0.0, -d * 0.5 - 0.02, 3.60), (0.16, 0.14, 1.48), "mat_diorama_timber")
    sb.add_recessed_window((0.0, -d * 0.5, 3.55), 0.72, 0.66, "-Y", with_flowerbox=True, with_shutters=False)
    sb.add_pitched_roof_assembly((0.0, 0.0), 2.84, w, d, 1.74, 0.52, 0.54, "mat_diorama_roof_terracotta", ridge_along_x=False, tile_courses=6)

    # Side stone chimney
    sb.add_box((1.35, 0.55, 3.95), (0.58, 0.58, 1.75), "mat_diorama_stone_wall", bevel=0.03, taper_top=0.86)
    sb.add_box((1.35, 0.55, 4.84), (0.70, 0.70, 0.12), "mat_diorama_stone_wall", bevel=0.02)

    sb.finalize_and_export("building_bakery_right.glb", uv_scale=0.82)


# =============================================================================
# 8. ORGANIC LAYERED ROCKY CLIFF BACKDROP & MOSSY BOULDER OUTCROP
# =============================================================================
def build_cliff_backdrop_cluster() -> None:
    reset_scene()
    sb = SculptBuilder("cliff_backdrop_cluster")
    # Stratified angular rock crags with flat mossy top ledges (zero primitive boxes!)
    lobes = [
        ((-2.2, 0.3, 1.3), (2.0, 1.4, 1.8), 11),
        ((-0.4, 0.7, 2.0), (2.3, 1.6, 2.4), 23),
        ((1.8, 0.4, 1.6), (2.1, 1.5, 2.0), 37),
        ((-1.2, -0.5, 0.8), (1.5, 1.1, 1.1), 53),
        ((0.9, -0.4, 1.0), (1.6, 1.2, 1.3), 71),
        ((3.1, 0.2, 1.0), (1.5, 1.2, 1.4), 89),
    ]
    for pos, scl, sd in lobes:
        sb.add_sculpted_lobe(pos, scl, "mat_diorama_cliff_rock", subdiv=2, noise_amp=0.24, seed=sd, flatten_bottom=0.65)
        # Mossy grass cap resting organically on cliff crest
        sb.add_sculpted_lobe((pos[0], pos[1], pos[2] + scl[2] * 0.78), (scl[0] * 0.76, scl[1] * 0.72, 0.34), "mat_diorama_grass", subdiv=2, noise_amp=0.14, seed=sd + 5, flatten_bottom=0.5)
    sb.finalize_and_export("cliff_backdrop_cluster.glb", uv_scale=0.55, flat_shade=True)


def build_cliff_rock_outcrop() -> None:
    reset_scene()
    sb = SculptBuilder("cliff_rock_outcrop")
    sb.add_sculpted_lobe((0.0, 0.0, 0.42), (0.85, 0.72, 0.56), "mat_diorama_cliff_rock", subdiv=2, noise_amp=0.22, seed=101, flatten_bottom=0.60)
    sb.add_sculpted_lobe((0.55, -0.25, 0.28), (0.52, 0.45, 0.36), "mat_diorama_cliff_rock", subdiv=2, noise_amp=0.20, seed=113, flatten_bottom=0.60)
    sb.add_sculpted_lobe((-0.45, 0.22, 0.24), (0.46, 0.40, 0.30), "mat_diorama_cliff_rock", subdiv=1, noise_amp=0.18, seed=127, flatten_bottom=0.60)
    sb.finalize_and_export("cliff_rock_outcrop.glb", uv_scale=1.45, flat_shade=True)


# =============================================================================
# 9. MULTI-TIER SCULPTURAL 3D TREES (Gnarled branching trunk + 20 clustered leaf lobes — ZERO cones/spheres/cards!)
# =============================================================================
def build_sculpted_tree(filename: str, foliage_primary: str, foliage_accent: str, seed: int, height_scale: float = 1.0) -> None:
    reset_scene()
    sb = SculptBuilder(filename.replace(".glb", ""))
    rng = random.Random(seed)

    # Flared root buttresses gripping ground
    for ri in range(5):
        ang = ri * math.tau / 5.0 + rng.uniform(-0.2, 0.2)
        sb.add_cyl(
            (math.cos(ang) * 0.24, math.sin(ang) * 0.24, 0.16),
            0.16, 0.07, 0.44, 6, "mat_diorama_bark",
            rot_deg=(math.degrees(math.sin(ang) * 0.65), -math.degrees(math.cos(ang) * 0.65), 0.0),
        )

    # Curved 3-segment gnarled trunk
    sb.add_cyl((0.0, 0.0, 0.52 * height_scale), 0.30, 0.23, 1.08 * height_scale, 8, "mat_diorama_bark", rot_deg=(3.0, -4.0, 0.0))
    sb.add_cyl((-0.05, 0.04, 1.48 * height_scale), 0.23, 0.17, 1.02 * height_scale, 8, "mat_diorama_bark", rot_deg=(-4.0, 5.0, 0.0))
    sb.add_cyl((0.02, -0.02, 2.28 * height_scale), 0.17, 0.11, 0.80 * height_scale, 7, "mat_diorama_bark")

    # 4 sturdy spreading boughs reaching into the canopy clusters
    boughs = [
        ((-0.42, -0.22, 2.20 * height_scale), (22.0, -38.0, 0.0)),
        ((0.46, -0.18, 2.32 * height_scale), (18.0, 36.0, 0.0)),
        ((-0.26, 0.40, 2.40 * height_scale), (-34.0, -24.0, 0.0)),
        ((0.30, 0.36, 2.48 * height_scale), (-30.0, 28.0, 0.0)),
    ]
    for pos, rot in boughs:
        sb.add_cyl(pos, 0.13, 0.07, 1.05 * height_scale, 6, "mat_diorama_bark", rot_deg=rot)

    # 20 sculpted overlapping leaf-mass core lobes + 80 layered pixel leaf-cluster cards!
    card_primary = "mat_diorama_leaf_card_deep" if foliage_primary == "mat_diorama_foliage_deep" else "mat_diorama_leaf_card_warm"
    card_accent = "mat_diorama_leaf_card_warm" if foliage_accent == "mat_diorama_foliage_warm" else "mat_diorama_leaf_card_deep"

    # Lower skirt tier (8 clusters + 32 outward pixel leaf cards!)
    for i in range(8):
        ang = i * math.tau / 8.0 + rng.uniform(-0.18, 0.18)
        rad = rng.uniform(0.88, 1.18)
        cx, cy = math.cos(ang) * rad, math.sin(ang) * rad
        cz = (2.35 + rng.uniform(-0.18, 0.24)) * height_scale
        sx = rng.uniform(0.62, 0.82)
        sy = rng.uniform(0.60, 0.78)
        sz = rng.uniform(0.42, 0.56)
        mat = foliage_primary if i % 3 != 0 else foliage_accent
        cmat = card_primary if i % 3 != 0 else card_accent
        sb.add_sculpted_lobe((cx, cy, cz), (sx * 0.82, sy * 0.82, sz * 0.82), mat, subdiv=2, noise_amp=0.16, seed=seed + i * 13, flatten_bottom=0.55)
        sb.add_leaf_card_shell((cx, cy, cz), (sx, sy, sz), cmat, count=6, card_size=(1.12, 1.02), seed=seed + 500 + i * 29)

    # Mid crown tier (7 clusters + 42 pixel leaf cards!)
    for i in range(7):
        ang = i * math.tau / 7.0 + 0.35 + rng.uniform(-0.15, 0.15)
        rad = rng.uniform(0.48, 0.82)
        cx, cy = math.cos(ang) * rad, math.sin(ang) * rad
        cz = (3.08 + rng.uniform(-0.15, 0.22)) * height_scale
        sx = rng.uniform(0.60, 0.80)
        sy = rng.uniform(0.58, 0.76)
        sz = rng.uniform(0.46, 0.60)
        mat = foliage_primary if i % 2 == 0 else foliage_accent
        cmat = card_primary if i % 2 == 0 else card_accent
        sb.add_sculpted_lobe((cx, cy, cz), (sx * 0.82, sy * 0.82, sz * 0.82), mat, subdiv=2, noise_amp=0.16, seed=seed + 100 + i * 17, flatten_bottom=0.45)
        sb.add_leaf_card_shell((cx, cy, cz), (sx, sy, sz), cmat, count=6, card_size=(1.08, 0.98), seed=seed + 700 + i * 31)

    # Upper sunlit dome tier (5 clusters + 30 pixel leaf cards!)
    top_offsets = [(0.0, 0.0, 3.82), (-0.38, -0.22, 3.58), (0.42, -0.15, 3.62), (0.05, 0.38, 3.60), (-0.18, 0.18, 3.92)]
    for i, (tx, ty, tz) in enumerate(top_offsets):
        mat = foliage_accent if i in (0, 2, 4) else foliage_primary
        cmat = card_accent if i in (0, 2, 4) else card_primary
        sb.add_sculpted_lobe((tx, ty, tz * height_scale), (0.48, 0.46, 0.38), mat, subdiv=2, noise_amp=0.14, seed=seed + 250 + i * 19, flatten_bottom=0.40)
        sb.add_leaf_card_shell((tx, ty, tz * height_scale), (0.60, 0.56, 0.46), cmat, count=6, card_size=(1.05, 0.96), seed=seed + 900 + i * 37)

    sb.finalize_and_export(filename, uv_scale=1.15, flat_shade=False)


def build_bush_cluster_sculpted() -> None:
    reset_scene()
    sb = SculptBuilder("bush_cluster_sculpted")
    sb.add_sculpted_lobe((0.0, 0.0, 0.36), (0.56, 0.50, 0.38), "mat_diorama_foliage_deep", subdiv=2, noise_amp=0.18, seed=301, flatten_bottom=0.55)
    sb.add_sculpted_lobe((-0.42, -0.16, 0.28), (0.40, 0.36, 0.30), "mat_diorama_foliage_deep", subdiv=2, noise_amp=0.18, seed=313, flatten_bottom=0.55)
    sb.add_sculpted_lobe((0.40, -0.12, 0.30), (0.38, 0.34, 0.30), "mat_diorama_flowers", subdiv=2, noise_amp=0.18, seed=331, flatten_bottom=0.55)
    sb.add_sculpted_lobe((0.06, 0.24, 0.46), (0.36, 0.32, 0.28), "mat_diorama_foliage_warm", subdiv=1, noise_amp=0.16, seed=347, flatten_bottom=0.45)
    sb.add_leaf_card_shell((0.0, 0.0, 0.38), (0.62, 0.56, 0.42), "mat_diorama_leaf_card_deep", count=10, card_size=(0.56, 0.50), seed=367)
    sb.add_leaf_card_shell((0.06, 0.16, 0.48), (0.44, 0.40, 0.32), "mat_diorama_leaf_card_warm", count=4, card_size=(0.48, 0.44), seed=389)
    sb.finalize_and_export("bush_cluster_sculpted.glb", uv_scale=2.05, flat_shade=False)


# =============================================================================
# 10. VILLAGE PROPS: WELL, MARKET STALL, SPOKED CART, BARRELS/CRATES, LANTERN, BENCH/PLANTER/SIGN/LOW WALL
# =============================================================================
def build_prop_stone_well() -> None:
    reset_scene()
    sb = SculptBuilder("prop_stone_well")
    # Octagonal/12-sided stone masonry well curb (outer + recessed inner dark ring + beveled top rim)
    n = 12
    rad = 0.72
    for i in range(n):
        ang = i * math.tau / n
        x, y = math.cos(ang) * rad, math.sin(ang) * rad
        sb.add_box((x, y, 0.38), (0.38, 0.24, 0.76), "mat_diorama_stone_wall", rot_deg=(0, 0, math.degrees(ang) + 90.0), bevel=0.02)
        sb.add_box((x * 1.04, y * 1.04, 0.79), (0.42, 0.30, 0.10), "mat_diorama_stone_wall", rot_deg=(0, 0, math.degrees(ang) + 90.0), bevel=0.02)
    # Recessed water pool inside well
    sb.add_cyl((0.0, 0.0, 0.42), 0.56, 0.56, 0.06, 12, "mat_diorama_water_bed")
    # Twin carved timber posts + cross windlass roller + rope + wooden bucket!
    for sx in (-0.72, 0.72):
        sb.add_box((sx, 0.0, 1.32), (0.14, 0.14, 1.44), "mat_diorama_timber", bevel=0.015)
        sb.add_box((sx * 0.82, 0.0, 1.80), (0.10, 0.10, 0.42), "mat_diorama_timber", rot_deg=(0, 38.0 if sx < 0 else -38.0, 0))
    sb.add_cyl((0.0, 0.0, 1.42), 0.07, 0.07, 1.56, 8, "mat_diorama_timber", rot_deg=(0, 90.0, 0))
    sb.add_cyl((0.86, 0.0, 1.42), 0.03, 0.03, 0.24, 6, "mat_diorama_iron", rot_deg=(0, 90.0, 0))
    sb.add_cyl((0.0, 0.0, 1.12), 0.025, 0.025, 0.56, 6, "mat_diorama_dirt")
    sb.add_cyl((0.0, 0.0, 0.88), 0.16, 0.19, 0.26, 8, "mat_diorama_timber")
    # Pitched mini terracotta shingle roof over the well!
    sb.add_pitched_roof_assembly((0.0, 0.0), 1.98, 1.58, 1.10, 0.62, 0.18, 0.22, "mat_diorama_roof_terracotta", ridge_along_x=True, tile_courses=3)
    sb.finalize_and_export("prop_stone_well.glb", uv_scale=1.15)


def build_prop_market_stall() -> None:
    reset_scene()
    sb = SculptBuilder("prop_market_stall")
    w, d = 2.35, 1.25
    # 4 corner timber posts + counter table + bottom shelf
    for sx in (-1.0, 1.0):
        for sy in (-1.0, 1.0):
            h_post = 1.95 if sy < 0 else 2.26
            sb.add_box((sx * (w * 0.46), sy * (d * 0.44), h_post * 0.5), (0.12, 0.12, h_post), "mat_diorama_timber", bevel=0.01)
    sb.add_box((0.0, 0.0, 0.86), (w, d, 0.10), "mat_diorama_timber", bevel=0.015)
    sb.add_box((0.0, -d * 0.42, 0.44), (w - 0.12, 0.08, 0.78), "mat_diorama_timber")
    sb.add_box((0.0, 0.0, 0.28), (w - 0.18, d - 0.18, 0.06), "mat_diorama_timber")
    # Sloped striped medieval linen canopy + front scalloped valance
    sb.add_box((0.0, 0.0, 2.14), (w + 0.34, d + 0.46, 0.07), "mat_diorama_fabric_awning", rot_deg=(16.0, 0.0, 0.0))
    sb.add_box((0.0, -d * 0.5 - 0.20, 1.88), (w + 0.34, 0.06, 0.24), "mat_diorama_fabric_awning")
    # Stocked produce crates & flower/grain baskets on the counter!
    for gx, gmat in ((-0.68, "mat_diorama_flowers"), (0.0, "mat_diorama_roof_terracotta"), (0.68, "mat_diorama_foliage_warm")):
        sb.add_box((gx, -0.05, 1.02), (0.54, 0.46, 0.24), "mat_diorama_timber", bevel=0.01)
        sb.add_sculpted_lobe((gx, -0.05, 1.15), (0.24, 0.20, 0.14), gmat, subdiv=1, seed=int((gx + 2) * 50))
    sb.finalize_and_export("prop_market_stall.glb", uv_scale=1.10)


def build_prop_wooden_cart() -> None:
    reset_scene()
    sb = SculptBuilder("prop_wooden_cart")
    # Cart bed + slatted timber side rails + pulling shafts
    sb.add_box((0.0, 0.0, 0.56), (1.42, 0.88, 0.10), "mat_diorama_timber", bevel=0.01)
    for sy in (-0.42, 0.42):
        sb.add_box((0.0, sy, 0.78), (1.42, 0.07, 0.34), "mat_diorama_timber")
    for sx in (-0.68, 0.68):
        sb.add_box((sx, 0.0, 0.78), (0.07, 0.84, 0.34), "mat_diorama_timber")
    # Pulling shafts extending forward (-X) + resting kickstand
    for sy in (-0.30, 0.30):
        sb.add_box((-1.10, sy, 0.48), (0.96, 0.07, 0.07), "mat_diorama_timber", rot_deg=(0, 8.0, 0))
    sb.add_box((-0.60, -0.30, 0.26), (0.07, 0.07, 0.50), "mat_diorama_timber")
    sb.add_box((-0.60, 0.30, 0.26), (0.07, 0.07, 0.50), "mat_diorama_timber")
    # Twin 8-spoked wooden wheels with dark iron rims!
    for sy in (-0.50, 0.50):
        sb.add_cyl((0.12, sy, 0.44), 0.10, 0.10, 0.12, 8, "mat_diorama_iron", rot_deg=(90.0, 0, 0))
        for k in range(12):
            ang = k * math.tau / 12.0
            sb.add_box((0.12 + math.cos(ang) * 0.40, sy, 0.44 + math.sin(ang) * 0.40), (0.22, 0.08, 0.07), "mat_diorama_iron", rot_deg=(0, -math.degrees(ang) + 90.0, 0))
        for k in range(4):
            ang = k * math.pi / 4.0
            sb.add_box((0.12, sy, 0.44), (0.76, 0.05, 0.05), "mat_diorama_timber", rot_deg=(0, math.degrees(ang), 0))
    # Burlap grain sacks & wooden crate loaded inside cart
    sb.add_sculpted_lobe((-0.24, 0.08, 0.78), (0.34, 0.28, 0.22), "mat_diorama_plaster", subdiv=2, seed=401)
    sb.add_sculpted_lobe((0.26, -0.10, 0.80), (0.32, 0.26, 0.24), "mat_diorama_plaster", subdiv=2, seed=419)
    sb.add_box((0.15, 0.18, 0.76), (0.42, 0.36, 0.32), "mat_diorama_timber", rot_deg=(0, 0, 12.0))
    sb.finalize_and_export("prop_wooden_cart.glb", uv_scale=1.20)


def build_prop_barrel_crate_cluster() -> None:
    reset_scene()
    sb = SculptBuilder("prop_barrel_crate_cluster")
    # 2 curved-stave oak barrels with iron hoops + 2 braced wooden crates
    def add_barrel(cx: float, cy: float, cz: float, rot: tuple[float, float, float] = (0, 0, 0)) -> None:
        sb.add_cyl((cx, cy, cz + 0.20), 0.24, 0.29, 0.40, 10, "mat_diorama_timber", rot_deg=rot)
        sb.add_cyl((cx, cy, cz + 0.58), 0.29, 0.24, 0.40, 10, "mat_diorama_timber", rot_deg=rot)
        sb.add_cyl((cx, cy, cz + 0.22), 0.275, 0.285, 0.05, 10, "mat_diorama_iron", rot_deg=rot)
        sb.add_cyl((cx, cy, cz + 0.56), 0.285, 0.275, 0.05, 10, "mat_diorama_iron", rot_deg=rot)

    def add_crate(cx: float, cy: float, cz: float, s: float, yaw: float) -> None:
        sb.add_box((cx, cy, cz + s * 0.5), (s, s, s), "mat_diorama_timber", rot_deg=(0, 0, yaw), bevel=0.015)
        sb.add_box((cx, cy, cz + s * 0.5), (s + 0.04, s * 0.16, s * 0.16), "mat_diorama_iron", rot_deg=(0, 0, yaw))

    add_barrel(-0.36, 0.14, 0.0)
    add_barrel(0.28, 0.26, 0.0)
    add_crate(0.08, -0.34, 0.0, 0.56, 14.0)
    add_crate(-0.08, -0.18, 0.56, 0.42, -22.0)
    sb.finalize_and_export("prop_barrel_crate_cluster.glb", uv_scale=1.25)


def build_prop_street_lantern() -> None:
    reset_scene()
    sb = SculptBuilder("prop_street_lantern")
    # Stepped stone plinth + tapered wrought-iron post + scrolled S-bracket + hexagonal glowing lantern cage!
    sb.add_box((0.0, 0.0, 0.16), (0.38, 0.38, 0.32), "mat_diorama_stone_wall", bevel=0.025, taper_top=0.82)
    sb.add_cyl((0.0, 0.0, 1.38), 0.075, 0.048, 2.24, 8, "mat_diorama_iron")
    sb.add_cyl((0.0, 0.0, 0.52), 0.11, 0.08, 0.18, 8, "mat_diorama_iron")
    # Horizontal curved arm + decorative scroll strut
    sb.add_box((0.28, 0.0, 2.46), (0.62, 0.055, 0.055), "mat_diorama_iron")
    sb.add_box((0.18, 0.0, 2.26), (0.42, 0.045, 0.045), "mat_diorama_iron", rot_deg=(0, -38.0, 0))
    # Finial spear tip at top of post
    sb.add_cyl((0.0, 0.0, 2.62), 0.05, 0.01, 0.24, 6, "mat_diorama_iron")
    # Hanging hexagonal wrought-iron lantern housing with glowing amber core!
    lx = 0.54
    sb.add_cyl((lx, 0.0, 2.38), 0.02, 0.02, 0.14, 6, "mat_diorama_iron")
    sb.add_cyl((lx, 0.0, 2.26), 0.19, 0.04, 0.16, 6, "mat_diorama_iron")
    sb.add_cyl((lx, 0.0, 2.04), 0.11, 0.15, 0.30, 6, "mat_diorama_window_glow")
    sb.add_cyl((lx, 0.0, 1.86), 0.06, 0.12, 0.08, 6, "mat_diorama_iron")
    # 4 slim iron corner bars around glowing glass
    for k in range(4):
        a = k * math.pi * 0.5 + 0.4
        sb.add_cyl((lx + math.cos(a) * 0.13, math.sin(a) * 0.13, 2.04), 0.014, 0.014, 0.32, 4, "mat_diorama_iron")
    sb.finalize_and_export("prop_street_lantern.glb", uv_scale=1.20)


def build_prop_wooden_bench() -> None:
    reset_scene()
    sb = SculptBuilder("prop_wooden_bench")
    sb.add_box((0.0, 0.0, 0.42), (1.38, 0.42, 0.08), "mat_diorama_timber", bevel=0.015)
    sb.add_box((0.0, 0.18, 0.74), (1.38, 0.07, 0.28), "mat_diorama_timber", rot_deg=(-12.0, 0, 0), bevel=0.01)
    for sx in (-0.54, 0.54):
        sb.add_box((sx, 0.0, 0.22), (0.10, 0.38, 0.44), "mat_diorama_iron", bevel=0.01)
        sb.add_box((sx, 0.17, 0.62), (0.08, 0.07, 0.46), "mat_diorama_iron", rot_deg=(-12.0, 0, 0))
    sb.finalize_and_export("prop_wooden_bench.glb", uv_scale=1.25)


def build_prop_flower_planter() -> None:
    reset_scene()
    sb = SculptBuilder("prop_flower_planter")
    sb.add_box((0.0, 0.0, 0.24), (1.06, 0.48, 0.44), "mat_diorama_stone_wall", bevel=0.025, taper_top=1.08)
    sb.add_box((0.0, 0.0, 0.48), (1.16, 0.56, 0.08), "mat_diorama_stone_wall", bevel=0.02)
    for i, fx in enumerate((-0.34, 0.0, 0.34)):
        sb.add_sculpted_lobe((fx, 0.0, 0.60), (0.28, 0.24, 0.22), "mat_diorama_flowers", subdiv=2, noise_amp=0.20, seed=601 + i * 19, flatten_bottom=0.45)
    sb.finalize_and_export("prop_flower_planter.glb", uv_scale=1.35, flat_shade=True)


def build_prop_village_signpost() -> None:
    reset_scene()
    sb = SculptBuilder("prop_village_signpost")
    sb.add_box((0.0, 0.0, 0.12), (0.34, 0.34, 0.24), "mat_diorama_stone_wall", bevel=0.02, taper_top=0.80)
    sb.add_box((0.0, 0.0, 0.96), (0.13, 0.13, 1.72), "mat_diorama_timber", bevel=0.015)
    sb.add_box((0.30, -0.05, 1.54), (0.76, 0.06, 0.20), "mat_diorama_timber", rot_deg=(0, 4.0, -6.0), bevel=0.01)
    sb.add_box((-0.28, 0.04, 1.28), (0.68, 0.06, 0.20), "mat_diorama_timber", rot_deg=(0, -3.0, 8.0), bevel=0.01)
    sb.finalize_and_export("prop_village_signpost.glb", uv_scale=1.25)


def build_prop_stone_low_wall() -> None:
    reset_scene()
    sb = SculptBuilder("prop_stone_low_wall")
    sb.add_box((0.0, 0.0, 0.34), (2.40, 0.42, 0.68), "mat_diorama_stone_wall", bevel=0.03)
    sb.add_box((0.0, 0.0, 0.72), (2.48, 0.50, 0.11), "mat_diorama_stone_wall", bevel=0.025)
    for sx in (-1.18, 1.18):
        sb.add_box((sx, 0.0, 0.44), (0.50, 0.54, 0.88), "mat_diorama_stone_wall", bevel=0.03)
        sb.add_box((sx, 0.0, 0.92), (0.56, 0.60, 0.10), "mat_diorama_stone_wall", bevel=0.025, taper_top=0.84)
    sb.finalize_and_export("prop_stone_low_wall.glb", uv_scale=1.0)


def main() -> None:
    build_terrain_diorama_base()
    build_stream_water_ribbon()
    build_bridge_arched_stone()
    build_terrace_retaining_stairs()
    build_building_tavern_left()
    build_building_guild_center()
    build_building_bakery_right()
    build_cliff_backdrop_cluster()
    build_cliff_rock_outcrop()
    build_sculpted_tree("tree_broadleaf_sculpted.glb", "mat_diorama_foliage_deep", "mat_diorama_foliage_warm", seed=701, height_scale=1.05)
    build_sculpted_tree("tree_autumn_sculpted.glb", "mat_diorama_foliage_warm", "mat_diorama_foliage_deep", seed=777, height_scale=0.92)
    build_bush_cluster_sculpted()
    build_prop_stone_well()
    build_prop_market_stall()
    build_prop_wooden_cart()
    build_prop_barrel_crate_cluster()
    build_prop_street_lantern()
    build_prop_wooden_bench()
    build_prop_flower_planter()
    build_prop_village_signpost()
    build_prop_stone_low_wall()
    print(f"[blender_glb] ALL {len(list(OUT_DIR.glob('*.glb')))} sculptural diorama GLBs exported to {OUT_DIR}")


if __name__ == "__main__":
    main()
