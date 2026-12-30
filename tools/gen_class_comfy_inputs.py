#!/usr/bin/env python3
"""
Universal ComfyUI SDXL input reference & 30-frame OpenPose generator for Fronteris classes.
Usage:
  python d:/Fronteris/tools/gen_class_comfy_inputs.py --class flame_rogue

Reads d:/Fronteris/tools/class_sprite_configs.json and generates into art_src/comfy_inputs/<class>/:
  1) <class>_ref_<chroma>_1024.png (128x128 base.png composited over exact class chroma_key_color -> 1024x1024 Nearest)
  2) poses/openpose/{idle,walk,attack_1,dash,skill_q}/<anim>_<idx>.png (30 frames total, all normalized <= 5% height variance)
  3) <class>_openpose_30f_preview.png (inspectable contact sheet of all 30 OpenPose skeletons)
"""

from __future__ import annotations

import argparse
import json
import os
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = r"d:\Fronteris"
CONFIG_JSON = os.path.join(REPO_ROOT, "tools", "class_sprite_configs.json")

S = 1024
SCALE = 8  # 128 * 8 = 1024

OPENPOSE_LIMBS = [
    (1, 2, (255, 0, 0)),
    (1, 5, (255, 85, 0)),
    (2, 3, (255, 170, 0)),
    (3, 4, (255, 255, 0)),
    (5, 6, (170, 255, 0)),
    (6, 7, (85, 255, 0)),
    (1, 8, (0, 255, 0)),
    (8, 9, (0, 255, 85)),
    (9, 10, (0, 255, 170)),
    (1, 11, (0, 255, 255)),
    (11, 12, (0, 170, 255)),
    (12, 13, (0, 85, 255)),
    (1, 0, (0, 0, 255)),
    (0, 14, (85, 0, 255)),
    (14, 16, (170, 0, 255)),
    (0, 15, (255, 0, 255)),
    (15, 17, (255, 0, 170)),
]

JOINT_COLORS = [
    (255, 0, 0), (255, 85, 0), (255, 170, 0), (255, 255, 0), (170, 255, 0),
    (85, 255, 0), (0, 255, 0), (0, 255, 85), (0, 255, 170), (0, 255, 255),
    (0, 170, 255), (0, 85, 255), (0, 0, 255), (85, 0, 255), (170, 0, 255),
    (255, 0, 255), (255, 0, 170), (255, 0, 85),
]


def hex_to_rgba(hex_str: str) -> tuple[int, int, int, int]:
    h = hex_str.strip().lstrip("#")
    return (int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255)


def draw_openpose_1024(pts_128: dict[int, tuple[float, float]]) -> Image.Image:
    im = Image.new("RGB", (S, S), (0, 0, 0))
    dr = ImageDraw.Draw(im)
    for a, b, col in OPENPOSE_LIMBS:
        if a in pts_128 and b in pts_128:
            x0, y0 = pts_128[a][0] * SCALE, pts_128[a][1] * SCALE
            x1, y1 = pts_128[b][0] * SCALE, pts_128[b][1] * SCALE
            dr.line([(x0, y0), (x1, y1)], fill=col, width=18)
    r = 14
    for idx, (px, py) in pts_128.items():
        cx, cy = px * SCALE, py * SCALE
        col = JOINT_COLORS[idx % len(JOINT_COLORS)]
        dr.ellipse([(cx - r, cy - r), (cx + r, cy + r)], fill=col)
    return im


def shift_pose(
    base: dict[int, tuple[float, float]],
    dx: float = 0.0,
    dy: float = 0.0,
    overrides: dict[int, tuple[float, float]] | None = None,
) -> dict[int, tuple[float, float]]:
    out = {k: (v[0] + dx, v[1] + dy) for k, v in base.items()}
    if overrides:
        for k, (ox, oy) in overrides.items():
            out[k] = (ox, oy)
    return out


def normalize_pose_height(
    pts: dict[int, tuple[float, float]],
    target_span: float,
    anchor_foot_y: float = 115.0,
    max_dev_ratio: float = 0.025,
) -> dict[int, tuple[float, float]]:
    eye_y = min(pts[14][1], pts[15][1])
    foot_y = max(pts[10][1], pts[13][1])
    span = max(1.0, foot_y - eye_y)
    lo = target_span * (1.0 - max_dev_ratio)
    hi = target_span * (1.0 + max_dev_ratio)
    clamped_span = min(hi, max(lo, span))
    scale_y = clamped_span / span

    cx = (pts[10][0] + pts[13][0]) * 0.5
    out: dict[int, tuple[float, float]] = {}
    for k, (x, y) in pts.items():
        nx = cx + (x - cx) * (1.0 if abs(scale_y - 1.0) < 1e-4 else (0.5 + 0.5 * scale_y))
        ny = anchor_foot_y - (foot_y - y) * scale_y
        out[k] = (nx, ny)
    return out


def base_pose_for_archetype(archetype: str) -> dict[int, tuple[float, float]]:
    if archetype == "katana_rogue":
        # Matches flame_rogue/base.png exact sleek 2.2-head chibi anatomy:
        #   eyes at y=60, neck y=71, hips y=92, knees y=104, ankles y=115 -> span = 55px
        #   leaves generous headroom (y=0..44) for tall glowing pink fox flame ears!
        return {
            0: (58, 63),   # Nose (facing left)
            1: (62, 72),   # Neck
            2: (54, 76),   # RShoulder (front-left hand near katana hilt)
            3: (48, 84),   # RElbow
            4: (47, 89),   # RWrist (front hilt draw grip)
            5: (70, 76),   # LShoulder (right hand gripping katana lower)
            6: (64, 85),   # LElbow
            7: (54, 91),   # LWrist (diagonally across holding katana)
            8: (58, 92),   # RHip
            9: (56, 104),  # RKnee
            10: (54, 115), # RAnkle
            11: (67, 92),  # LHip
            12: (70, 104), # LKnee
            13: (72, 115), # LAnkle
            14: (55, 60),  # REye
            15: (63, 60),  # LEye
            16: (59, 61),  # REar
            17: (70, 61),  # LEar
        }
    if archetype == "longbow_archer":
        # Matches archer/base.png: eyes y=66, ankles y=115, bow extended far left
        return {
            0: (57, 70), 1: (61, 80),
            2: (52, 83), 3: (43, 86), 4: (33, 86),  # Bow arm extended left
            5: (70, 83), 6: (64, 88), 7: (56, 86),  # Draw hand near chest
            8: (56, 99), 9: (55, 107), 10: (54, 115),
            11: (67, 99), 12: (70, 107), 13: (72, 115),
            14: (53, 66), 15: (62, 66), 16: (57, 67), 17: (70, 67),
        }
    if archetype == "grimoire_mage":
        # Matches fire_elementalist/base.png: open book forward-left, fire wisp hand out right
        return {
            0: (57, 70), 1: (61, 80),
            2: (52, 84), 3: (44, 89), 4: (38, 86),  # Grimoire hand left
            5: (70, 84), 6: (80, 88), 7: (88, 83),  # Flame spirit palm right
            8: (56, 99), 9: (55, 107), 10: (54, 115),
            11: (67, 99), 12: (69, 107), 13: (71, 115),
            14: (53, 66), 15: (62, 66), 16: (57, 67), 17: (70, 67),
        }
    # staff_priest (default fallback for ranged staff user)
    return {
        0: (56, 71), 1: (60, 81),
        2: (50, 84), 3: (41, 88), 4: (34, 87),  # Tall golden staff held left
        5: (69, 84), 6: (78, 87), 7: (86, 82),  # Outstretched palm under white dove
        8: (55, 99), 9: (54, 107), 10: (53, 115),
        11: (66, 99), 12: (68, 107), 13: (70, 115),
        14: (52, 67), 15: (61, 67), 16: (56, 68), 17: (69, 68),
    }


def build_anims_for_archetype(archetype: str) -> dict[str, list[dict[int, tuple[float, float]]]]:
    bp = base_pose_for_archetype(archetype)

    if archetype == "katana_rogue":
        return {
            "idle": [
                shift_pose(bp, 0, 0.0),
                shift_pose(bp, 0, -0.5, {10: (54, 115), 13: (72, 115), 4: (47, 88), 7: (54, 90)}),
                shift_pose(bp, 0, -1.0, {10: (54, 115), 13: (72, 115), 4: (46, 87), 7: (53, 89)}),
                shift_pose(bp, 0, -1.0, {10: (54, 115), 13: (72, 115), 4: (46, 87), 7: (53, 89)}),
                shift_pose(bp, 0, -0.5, {10: (54, 115), 13: (72, 115), 4: (47, 88), 7: (54, 90)}),
                shift_pose(bp, 0, 0.0),
            ],
            "walk": [
                shift_pose(bp, -1, 0.0, {9: (50, 103), 10: (46, 115), 12: (73, 103), 13: (78, 114), 3: (50, 84), 4: (48, 89), 6: (66, 84), 7: (58, 90)}),
                shift_pose(bp, 0, 0.5, {9: (54, 104), 10: (52, 115), 12: (68, 102), 13: (70, 112)}),
                shift_pose(bp, 0, -1.0, {9: (60, 103), 10: (62, 115), 12: (62, 101), 13: (60, 111), 4: (45, 88), 7: (52, 89)}),
                shift_pose(bp, 1, 0.0, {9: (68, 103), 10: (74, 114), 12: (54, 103), 13: (48, 115), 4: (45, 88), 7: (52, 90)}),
                shift_pose(bp, 0, 0.5, {9: (63, 102), 10: (64, 112), 12: (60, 104), 13: (59, 115)}),
                shift_pose(bp, 0, -1.0, {9: (54, 101), 10: (51, 111), 12: (68, 103), 13: (71, 115), 4: (47, 88), 7: (55, 90)}),
            ],
            "attack_1": [
                # f0: Low coiled iaijutsu anticipation (katana hand pulled back right)
                shift_pose(bp, 2, 0.5, {5: (72, 76), 6: (80, 80), 7: (85, 76), 3: (52, 85), 4: (49, 89), 10: (56, 115), 13: (74, 115)}),
                # f1: Deep coiled windup
                shift_pose(bp, 3, 1.0, {5: (74, 76), 6: (83, 78), 7: (89, 73), 3: (54, 85), 4: (52, 89), 10: (57, 115), 13: (75, 115)}),
                # f2 (HIT): Swift lunging horizontal katana slash forward-left!
                shift_pose(bp, -3, 0.5, {5: (64, 76), 6: (50, 79), 7: (34, 79), 2: (52, 77), 3: (58, 86), 4: (66, 89), 9: (48, 104), 10: (44, 115), 12: (70, 104), 13: (77, 115)}),
                # f3: Follow-through rising diagonal arc
                shift_pose(bp, -2, 0.5, {5: (65, 76), 6: (51, 74), 7: (38, 66), 3: (58, 85), 4: (65, 88), 9: (50, 104), 10: (47, 115), 12: (70, 104), 13: (75, 115)}),
                # f4: Smooth recover
                shift_pose(bp, -1, 0.0, {6: (60, 84), 7: (50, 88), 4: (48, 89), 10: (52, 115), 13: (73, 115)}),
                # f5: Return to iaijutsu ready stance
                shift_pose(bp, 0, 0.0),
            ],
            "dash": [
                # Low ninja shadow-step forward left with katana trailing right
                shift_pose(bp, -3, 0.5, {0: (51, 64), 1: (57, 73), 3: (51, 83), 4: (46, 87), 6: (78, 83), 7: (88, 86), 9: (50, 104), 10: (45, 115), 12: (73, 104), 13: (81, 113)}),
                shift_pose(bp, -4, 0.0, {0: (49, 63), 1: (56, 72), 3: (50, 82), 4: (44, 86), 6: (80, 82), 7: (91, 85), 9: (52, 103), 10: (48, 115), 12: (75, 103), 13: (84, 112)}),
                shift_pose(bp, -3, 0.5, {0: (51, 64), 1: (57, 73), 3: (51, 83), 4: (46, 87), 6: (78, 83), 7: (88, 86), 9: (49, 104), 10: (44, 115), 12: (72, 104), 13: (80, 113)}),
                shift_pose(bp, -1, 0.0, {0: (55, 63), 1: (60, 72), 4: (47, 88), 6: (72, 84), 7: (78, 89), 9: (53, 104), 10: (50, 115), 12: (71, 104), 13: (76, 115)}),
            ],
            "skill_q": [
                # f0: Low coiled iaijutsu spin windup
                shift_pose(bp, 2, 1.0, {5: (72, 76), 6: (82, 79), 7: (90, 76), 3: (50, 84), 4: (46, 88), 9: (54, 105), 10: (49, 115), 12: (71, 105), 13: (76, 115)}),
                # f1: High-speed forward-left katana spin entry
                shift_pose(bp, -2, 0.5, {5: (65, 76), 6: (52, 79), 7: (38, 79), 3: (54, 85), 4: (62, 88), 9: (49, 104), 10: (45, 115), 12: (70, 104), 13: (76, 115)}),
                # f2 (HIT 1): Wide twisted forward-left horizontal katana sweep!
                shift_pose(bp, -4, 0.5, {5: (63, 76), 6: (46, 78), 7: (29, 77), 2: (54, 77), 3: (66, 81), 4: (78, 84), 9: (47, 104), 10: (42, 115), 12: (71, 104), 13: (78, 115)}),
                # f3: 180-deg half-turn spinning silhouette (side-back view)
                shift_pose(bp, 0, 0.0, {0: (66, 63), 14: (63, 60), 15: (70, 60), 16: (57, 61), 17: (71, 61), 1: (62, 72), 2: (56, 76), 3: (48, 82), 4: (41, 86), 5: (68, 76), 6: (80, 74), 7: (91, 70), 8: (58, 92), 9: (58, 104), 10: (57, 115), 11: (66, 92), 12: (68, 104), 13: (69, 115)}),
                # f4 (HIT 2): Opposite-side sweeping katana slash facing right!
                shift_pose(bp, 3, 0.5, {0: (69, 63), 14: (64, 60), 15: (73, 60), 16: (56, 61), 17: (70, 61), 1: (64, 72), 2: (55, 76), 3: (45, 81), 4: (36, 82), 5: (73, 76), 6: (85, 78), 7: (97, 77), 8: (58, 92), 9: (53, 104), 10: (48, 115), 11: (71, 92), 12: (76, 104), 13: (82, 115)}),
                # f5: 270-deg front return spinning overhead katana sweep
                shift_pose(bp, 0, -0.5, {0: (60, 63), 14: (56, 60), 15: (65, 60), 16: (54, 61), 17: (70, 61), 1: (62, 72), 2: (53, 76), 3: (47, 83), 4: (44, 88), 5: (71, 76), 6: (69, 69), 7: (54, 63), 9: (55, 103), 10: (53, 115), 12: (70, 103), 13: (73, 115)}),
                # f6 (HIT 3): Final finishing diagonal katana cleave forward-left!
                shift_pose(bp, -4, 0.5, {5: (63, 76), 6: (48, 81), 7: (32, 90), 2: (53, 76), 3: (65, 78), 4: (76, 78), 9: (47, 104), 10: (43, 115), 12: (71, 104), 13: (77, 115)}),
                # f7: Nimble landing stance recovery
                shift_pose(bp, -1, 0.0, {4: (47, 89), 6: (64, 85), 7: (55, 91), 10: (53, 115), 13: (72, 115)}),
            ],
        }

    if archetype == "longbow_archer":
        # Strict upright height lock across all 30 frames (eyes y~66, neck y~80, ankles y=115 -> span 49px)
        # - walk: 1.8~2.2x wider contact stride (f1/f4 ankle span ~40px) + clear passing knee lift (f2/f5) + bow arm cleanly separated forward-left
        # - attack_1: upright T-form archery aim & shoot (extended straight bow arm left, cheek-level draw, release recoil, ZERO crouching!)
        # - skill_q: upright 3-volley rapid fire (hitFrames=[2,4,6], standing tall / slight proud lean, ZERO crouching!)
        return {
            "idle": [
                shift_pose(bp, 0, 0.0),
                shift_pose(bp, 0, -0.5, {10: bp[10], 13: bp[13], 4: (33, 85), 7: (56, 85)}),
                shift_pose(bp, 0, -1.0, {10: bp[10], 13: bp[13], 4: (32, 85), 7: (56, 85)}),
                shift_pose(bp, 0, -1.0, {10: bp[10], 13: bp[13], 4: (32, 85), 7: (56, 85)}),
                shift_pose(bp, 0, -0.5, {10: bp[10], 13: bp[13], 4: (33, 85), 7: (56, 85)}),
                shift_pose(bp, 0, 0.0),
            ],
            "walk": [
                # f0: Stepping forward into contact 1, bow cleanly extended forward-down-left away from cloak
                shift_pose(bp, -1, 0.0, {
                    2: (51, 83), 3: (39, 87), 4: (26, 90),
                    5: (70, 83), 6: (73, 88), 7: (76, 91),
                    9: (50, 106), 10: (46, 115), 12: (72, 105), 13: (76, 114),
                }),
                # f1 (Contact 1 — Wide 40px stride!): Front-left planted far forward, back-right extended far back
                shift_pose(bp, 0, 0.5, {
                    2: (51, 83), 3: (38, 87), 4: (25, 90),
                    5: (70, 83), 6: (75, 88), 7: (82, 91),
                    9: (47, 106), 10: (41, 115), 12: (76, 105), 13: (82, 114),
                }),
                # f2 (Passing 1 — Clear trailing knee lift!): Stance leg upright, back knee lifted visibly
                shift_pose(bp, 0, -0.5, {
                    2: (51, 83), 3: (39, 86), 4: (26, 89),
                    5: (70, 83), 6: (71, 88), 7: (66, 91),
                    9: (58, 106), 10: (57, 115), 12: (68, 100), 13: (75, 108),
                }),
                # f3: Stepping into opposite contact 2, bow still cleanly extended forward-down-left (no cloak clump!)
                shift_pose(bp, 0, 0.0, {
                    2: (51, 83), 3: (38, 87), 4: (25, 90),
                    5: (70, 83), 6: (72, 88), 7: (75, 91),
                    9: (70, 105), 10: (74, 114), 12: (52, 106), 13: (48, 115),
                }),
                # f4 (Contact 2 — Wide 39px opposite stride!): Front-right planted far forward, back-left pushed far back
                shift_pose(bp, 0, 0.5, {
                    2: (51, 83), 3: (38, 87), 4: (25, 90),
                    5: (70, 83), 6: (74, 88), 7: (81, 91),
                    9: (75, 105), 10: (81, 114), 12: (48, 106), 13: (42, 115),
                }),
                # f5 (Passing 2 — Opposite knee lift!): Right leg planted upright, left knee lifted visibly
                shift_pose(bp, 0, -0.5, {
                    2: (51, 83), 3: (39, 86), 4: (26, 89),
                    5: (70, 83), 6: (70, 88), 7: (64, 91),
                    9: (53, 100), 10: (47, 108), 12: (60, 106), 13: (60, 115),
                }),
            ],
            "attack_1": [
                # f0: Upright ready (matching idle height) raising vertical recurve bow forward
                shift_pose(bp, 0, 0.0, {
                    2: (52, 83), 3: (42, 85), 4: (31, 85),
                    5: (70, 83), 6: (66, 87), 7: (58, 86),
                    9: (55, 107), 10: (53, 115), 12: (70, 107), 13: (72, 115),
                }),
                # f1: Upright horizontal bow extension + nock arrow on string (leaves clean left margin for vertical bow!)
                shift_pose(bp, 0, 0.0, {
                    2: (51, 83), 3: (39, 83), 4: (27, 83),
                    5: (70, 83), 6: (75, 83), 7: (62, 82),
                    9: (54, 107), 10: (52, 115), 12: (70, 107), 13: (73, 115),
                }),
                # f2 (HIT — Upright Full T-Draw Peak!): Straight horizontal bow arm at x=26, right hand drawn to cheek!
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (38, 83), 4: (26, 83),
                    5: (70, 83), 6: (79, 82), 7: (67, 81),
                    9: (54, 107), 10: (51, 115), 12: (70, 107), 13: (73, 115),
                }),
                # f3: Bowstring release recoil (bow arm locked straight horizontal at x=26, right hand snaps back!)
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (38, 82), 4: (26, 82),
                    5: (70, 83), 6: (79, 82), 7: (85, 81),
                    9: (53, 107), 10: (50, 115), 12: (71, 107), 13: (74, 115),
                }),
                # f4: Smooth upright follow-through lowering bow slightly
                shift_pose(bp, 0, 0.0, {
                    2: (52, 83), 3: (41, 85), 4: (30, 86),
                    5: (70, 83), 6: (72, 87), 7: (64, 87),
                    9: (54, 107), 10: (53, 115), 12: (70, 107), 13: (72, 115),
                }),
                # f5: Clean upright return matching idle
                shift_pose(bp, 0, 0.0),
            ],
            "dash": [
                # Preserved v1 dash guides (dash 4f sprites are kept untouched in archer_polish)
                shift_pose(bp, -3, 0.5, {0: (50, 71), 1: (56, 81), 3: (44, 88), 4: (36, 90), 6: (79, 89), 7: (88, 91), 9: (49, 106), 10: (44, 115), 12: (73, 106), 13: (81, 113)}),
                shift_pose(bp, -4, 0.0, {0: (48, 70), 1: (55, 80), 3: (42, 87), 4: (34, 89), 6: (81, 88), 7: (90, 90), 9: (51, 105), 10: (47, 115), 12: (75, 105), 13: (84, 112)}),
                shift_pose(bp, -3, 0.5, {0: (50, 71), 1: (56, 81), 3: (44, 88), 4: (36, 90), 6: (79, 89), 7: (88, 91), 9: (48, 106), 10: (43, 115), 12: (72, 106), 13: (80, 113)}),
                shift_pose(bp, -1, 0.0, {0: (54, 70), 1: (59, 80), 3: (43, 87), 4: (34, 87), 6: (70, 88), 7: (66, 88), 9: (53, 106), 10: (50, 115), 12: (70, 106), 13: (75, 115)}),
            ],
            "skill_q": [
                # f0: Upright raise bow forward to begin aiming (ZERO crouch!)
                shift_pose(bp, 0, 0.0, {
                    2: (51, 83), 3: (40, 84), 4: (29, 84),
                    5: (70, 83), 6: (70, 85), 7: (60, 84),
                    9: (54, 107), 10: (52, 115), 12: (70, 107), 13: (73, 115),
                }),
                # f1: 1st Full Horizontal Draw (strong taut draw, upright stance, clean room for vertical bow)
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (38, 83), 4: (26, 83),
                    5: (70, 83), 6: (79, 82), 7: (67, 81),
                    9: (54, 107), 10: (51, 115), 12: (71, 107), 13: (74, 115),
                }),
                # f2 (HIT 1 — 1st Volley Release Recoil!): Bow arm locked at x=26, right draw hand flung back!
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (38, 83), 4: (26, 83),
                    5: (70, 83), 6: (80, 82), 7: (86, 81),
                    9: (53, 107), 10: (50, 115), 12: (71, 107), 13: (74, 115),
                }),
                # f3: 2nd Rapid Re-Draw (slight upward diagonal aim, standing upright!)
                shift_pose(bp, 0, -0.5, {
                    2: (50, 82), 3: (38, 80), 4: (27, 79),
                    5: (70, 83), 6: (78, 82), 7: (66, 81),
                    9: (54, 107), 10: (51, 115), 12: (71, 107), 13: (74, 115),
                }),
                # f4 (HIT 2 — 2nd Volley Release Recoil!): Upward-left locked bow arm + crisp draw-hand recoil back
                shift_pose(bp, 0, -0.5, {
                    2: (50, 82), 3: (38, 80), 4: (26, 79),
                    5: (70, 83), 6: (80, 82), 7: (86, 80),
                    9: (53, 107), 10: (50, 115), 12: (71, 107), 13: (74, 115),
                }),
                # f5: 3rd Maximum Power Draw (slight lean back upright, maximum bow tension!)
                shift_pose(bp, 1, 0.0, {
                    2: (51, 83), 3: (38, 83), 4: (26, 83),
                    5: (71, 83), 6: (81, 81), 7: (68, 81),
                    9: (53, 107), 10: (50, 115), 12: (72, 107), 13: (75, 115),
                }),
                # f6 (HIT 3 — 3rd Finishing Volley Release Recoil!): Extended horizontal bow + full backhand release
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (37, 82), 4: (25, 82),
                    5: (70, 83), 6: (81, 82), 7: (87, 80),
                    9: (52, 107), 10: (49, 115), 12: (72, 107), 13: (75, 115),
                }),
                # f7: Upright follow-through connecting smoothly back to idle!
                shift_pose(bp, 0, 0.0, {
                    2: (52, 83), 3: (41, 85), 4: (31, 86),
                    5: (70, 83), 6: (68, 87), 7: (60, 86),
                    9: (55, 107), 10: (53, 115), 12: (70, 107), 13: (72, 115),
                }),
            ],
        }

    if archetype == "grimoire_mage":
        # Dedicated upright fire_elementalist pose set (eyes y~66, neck y~80, ankles y=115 -> span 49px):
        # - Strict upright height lock across ALL 30 frames (zero crouching/hunching on attack_1 & skill_q!)
        # - walk: wide 39-40px contact strides (f1/f4) + crisp passing knee lift (f2/f5) + grimoire & fire spirit separated from robe
        # - attack_1 (hitFrames=[2]): upright fireball cast — open grimoire held steady forward-left, casting arm winds back -> thrusts forward-left
        # - dash (4f): agile forward mage glide dash leaning slightly left, crimson cloak & fire spirit trailing
        # - skill_q (8f, hitFrames=[2,4,6]): upright Firestorm invocation — open grimoire -> raise both hands gathering arcane fire -> 3 release bursts -> upright recovery
        return {
            "idle": [
                shift_pose(bp, 0, 0.0),
                shift_pose(bp, 0, -0.5, {10: bp[10], 13: bp[13], 4: (38, 85), 7: (88, 82)}),
                shift_pose(bp, 0, -1.0, {10: bp[10], 13: bp[13], 4: (37, 85), 7: (89, 81)}),
                shift_pose(bp, 0, -1.0, {10: bp[10], 13: bp[13], 4: (37, 85), 7: (89, 81)}),
                shift_pose(bp, 0, -0.5, {10: bp[10], 13: bp[13], 4: (38, 85), 7: (88, 82)}),
                shift_pose(bp, 0, 0.0),
            ],
            "walk": [
                # f0: Stepping into contact 1, open grimoire extended forward-left, fire wisp palm cleanly out right
                shift_pose(bp, -1, 0.0, {
                    2: (51, 84), 3: (42, 88), 4: (34, 87),
                    5: (71, 84), 6: (80, 88), 7: (88, 84),
                    9: (49, 106), 10: (45, 115), 12: (73, 105), 13: (77, 114),
                }),
                # f1 (Contact 1 — Wide 40px stride!): Front-left boot far forward, rear-right boot far back
                shift_pose(bp, 0, 0.5, {
                    2: (51, 84), 3: (41, 89), 4: (33, 88),
                    5: (71, 84), 6: (81, 88), 7: (89, 83),
                    9: (47, 106), 10: (41, 115), 12: (75, 105), 13: (81, 114),
                }),
                # f2 (Passing 1 — Clear trailing knee lift!): Stance leg upright, rear knee clearly lifted mid-step
                shift_pose(bp, 0, -0.5, {
                    2: (52, 84), 3: (43, 88), 4: (35, 86),
                    5: (70, 84), 6: (79, 87), 7: (87, 82),
                    9: (58, 106), 10: (57, 115), 12: (68, 100), 13: (75, 108),
                }),
                # f3: Stepping into opposite contact 2, open grimoire & fire spirit cleanly separated from robe
                shift_pose(bp, 0, 0.0, {
                    2: (51, 84), 3: (42, 88), 4: (34, 87),
                    5: (71, 84), 6: (80, 88), 7: (88, 84),
                    9: (71, 105), 10: (75, 114), 12: (51, 106), 13: (47, 115),
                }),
                # f4 (Contact 2 — Wide 39px opposite stride!): Opposite boot far forward, back boot far back
                shift_pose(bp, 0, 0.5, {
                    2: (51, 84), 3: (41, 89), 4: (33, 88),
                    5: (71, 84), 6: (81, 88), 7: (89, 83),
                    9: (75, 105), 10: (81, 114), 12: (48, 106), 13: (42, 115),
                }),
                # f5 (Passing 2 — Opposite knee lift!): Right boot upright, left knee clearly lifted
                shift_pose(bp, 0, -0.5, {
                    2: (52, 84), 3: (43, 88), 4: (35, 86),
                    5: (70, 84), 6: (79, 87), 7: (87, 82),
                    9: (53, 100), 10: (47, 108), 12: (60, 106), 13: (60, 115),
                }),
            ],
            "attack_1": [
                # f0: Upright 3/4 front cast prep — open grimoire steadied forward-left, casting arm winding back right
                shift_pose(bp, 0, 0.0, {
                    2: (52, 84), 3: (43, 88), 4: (35, 86),
                    5: (70, 84), 6: (80, 83), 7: (90, 76),
                    9: (55, 107), 10: (53, 115), 12: (70, 107), 13: (72, 115),
                }),
                # f1: Upright 3/4 front charge windup — casting arm drawn high back-right
                shift_pose(bp, 1, 0.0, {
                    2: (52, 84), 3: (44, 88), 4: (36, 86),
                    5: (71, 83), 6: (82, 78), 7: (93, 70),
                    9: (55, 107), 10: (53, 115), 12: (70, 107), 13: (73, 115),
                }),
                # f2 (HIT — Upright 3/4 Front Fireball Cast Release!): Front grimoire extended forward-left + casting hand raised forward-high, neat upright boots!
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (38, 83), 4: (26, 82),
                    5: (70, 83), 6: (79, 77), 7: (88, 70),
                    9: (53, 107), 10: (50, 115), 12: (70, 107), 13: (73, 115),
                }),
                # f3: Upright 3/4 front follow-through — front arm extended slightly upward-left
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (39, 81), 4: (28, 79),
                    5: (70, 83), 6: (77, 81), 7: (85, 76),
                    9: (53, 107), 10: (51, 115), 12: (70, 107), 13: (72, 115),
                }),
                # f4: Smooth upright return — hands settling back toward mage stance
                shift_pose(bp, 0, 0.0, {
                    2: (52, 84), 3: (43, 88), 4: (36, 86),
                    5: (70, 84), 6: (79, 86), 7: (87, 82),
                    9: (54, 107), 10: (53, 115), 12: (69, 107), 13: (72, 115),
                }),
                # f5: Clean upright recovery matching idle
                shift_pose(bp, 0, 0.0),
            ],
            "dash": [
                # Agile 3/4 front-visible mage glide dash to the left (face & front tunic stay clear!)
                shift_pose(bp, -2, 0.5, {
                    0: (53, 71), 1: (58, 81),
                    2: (50, 84), 3: (42, 88), 4: (34, 87),
                    5: (68, 84), 6: (79, 86), 7: (89, 84),
                    9: (50, 106), 10: (46, 115), 12: (72, 106), 13: (78, 113),
                }),
                shift_pose(bp, -3, 0.0, {
                    0: (51, 70), 1: (57, 80),
                    2: (49, 83), 3: (40, 87), 4: (32, 86),
                    5: (67, 83), 6: (80, 85), 7: (91, 83),
                    9: (51, 105), 10: (47, 115), 12: (74, 105), 13: (81, 112),
                }),
                shift_pose(bp, -2, 0.5, {
                    0: (53, 71), 1: (58, 81),
                    2: (50, 84), 3: (42, 88), 4: (34, 87),
                    5: (68, 84), 6: (79, 86), 7: (89, 84),
                    9: (49, 106), 10: (45, 115), 12: (72, 106), 13: (77, 113),
                }),
                shift_pose(bp, -1, 0.0, {
                    0: (55, 70), 1: (59, 80),
                    2: (51, 84), 3: (43, 88), 4: (36, 87),
                    5: (69, 84), 6: (79, 87), 7: (87, 84),
                    9: (53, 106), 10: (51, 115), 12: (70, 106), 13: (74, 115),
                }),
            ],
            "skill_q": [
                # f0: Upright 3/4 front grimoire opening — open book forward-left, right hand rising
                shift_pose(bp, 0, 0.0, {
                    2: (51, 84), 3: (41, 85), 4: (32, 83),
                    5: (70, 84), 6: (80, 82), 7: (89, 75),
                    9: (54, 107), 10: (52, 115), 12: (70, 107), 13: (72, 115),
                }),
                # f1: Upright 3/4 front mana gathering — both hands lifted cleanly to shoulder/cheek height
                shift_pose(bp, 0, -0.5, {
                    2: (51, 83), 3: (41, 78), 4: (33, 70),
                    5: (71, 83), 6: (81, 77), 7: (89, 70),
                    9: (54, 107), 10: (52, 115), 12: (70, 107), 13: (73, 115),
                }),
                # f2 (HIT 1 — Upright 3/4 Front Firestorm Wave 1!): Front book extended forward-left + rear casting hand high, neat upright boots!
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (37, 82), 4: (24, 80),
                    5: (71, 82), 6: (81, 76), 7: (91, 69),
                    9: (52, 107), 10: (49, 115), 12: (71, 107), 13: (74, 115),
                }),
                # f3: Upright 3/4 front twin mana gather — both hands raised wide at shoulder height
                shift_pose(bp, 0, -0.5, {
                    2: (51, 83), 3: (40, 78), 4: (31, 70),
                    5: (71, 83), 6: (82, 77), 7: (91, 69),
                    9: (54, 107), 10: (52, 115), 12: (70, 107), 13: (73, 115),
                }),
                # f4 (HIT 2 — Upright 3/4 Front Firestorm Wave 2!): Diagonal upward-left book extension + high casting palm!
                shift_pose(bp, 0, -0.5, {
                    2: (50, 82), 3: (38, 78), 4: (26, 73),
                    5: (71, 82), 6: (81, 76), 7: (90, 69),
                    9: (52, 107), 10: (49, 115), 12: (71, 107), 13: (74, 115),
                }),
                # f5: Upright 3/4 front climax gather — symmetrical raised arms, proud upright stance!
                shift_pose(bp, 0, -0.5, {
                    2: (51, 83), 3: (42, 77), 4: (34, 69),
                    5: (71, 83), 6: (81, 77), 7: (90, 69),
                    9: (54, 107), 10: (52, 115), 12: (70, 107), 13: (73, 115),
                }),
                # f6 (HIT 3 — Upright 3/4 Front Finale Firestorm Release!): Maximum forward-left book extension + sweeping casting arm!
                shift_pose(bp, 0, 0.0, {
                    2: (50, 83), 3: (36, 81), 4: (23, 79),
                    5: (71, 83), 6: (82, 78), 7: (92, 71),
                    9: (51, 107), 10: (48, 115), 12: (72, 107), 13: (75, 115),
                }),
                # f7: Smooth upright recovery matching idle stance!
                shift_pose(bp, 0, 0.0, {
                    2: (52, 84), 3: (44, 88), 4: (38, 86),
                    5: (70, 84), 6: (79, 88), 7: (87, 83),
                    9: (55, 107), 10: (54, 115), 12: (69, 107), 13: (71, 115),
                }),
            ],
        }

    # Dedicated upright 3/4-front staff_priest pose set (eyes y~67, neck y~81, ankles y=115 -> span 48px):
    # - ALL 30 frames keep strict 3/4 front-facing upper body & upright height lock (wrists y >= 69 -> OpenPose spread <= 3.5%)
    # - walk: wide 39-40px contact strides (f1/f4) + crisp passing knee lifts (f2/f5) + tall golden staff cleanly separated forward-left from robe
    # - attack_1 (6f, hitFrames=[2]): upright holy bolt cast thrusting golden staff forward-left cleanly
    # - dash (4f): agile 3/4 front-visible cleric glide dash forward-left
    # - skill_q (8f, hitFrames=[2,4,6]): graceful upright 3-wave Holy Judgment invocation raising golden staff & channeling sacred light
    return {
        "idle": [
            shift_pose(bp, 0, 0.0),
            shift_pose(bp, 0, -0.5, {10: bp[10], 13: bp[13], 4: (34, 86), 7: (86, 81)}),
            shift_pose(bp, 0, -1.0, {10: bp[10], 13: bp[13], 4: (33, 86), 7: (87, 80)}),
            shift_pose(bp, 0, -1.0, {10: bp[10], 13: bp[13], 4: (33, 86), 7: (87, 80)}),
            shift_pose(bp, 0, -0.5, {10: bp[10], 13: bp[13], 4: (34, 86), 7: (86, 81)}),
            shift_pose(bp, 0, 0.0),
        ],
        "walk": [
            # f0: Stepping forward into contact 1, golden staff held cleanly forward-left away from robe, dove palm out right
            shift_pose(bp, -1, 0.0, {
                2: (50, 84), 3: (40, 88), 4: (31, 88),
                5: (70, 84), 6: (79, 87), 7: (87, 82),
                9: (48, 106), 10: (44, 115), 12: (72, 105), 13: (76, 114),
            }),
            # f1 (Contact 1 — Wide 40px stride!): Front-left white boot far forward, rear-right boot far back
            shift_pose(bp, 0, 0.5, {
                2: (50, 84), 3: (39, 89), 4: (30, 89),
                5: (70, 84), 6: (80, 87), 7: (88, 82),
                9: (46, 106), 10: (40, 115), 12: (74, 105), 13: (80, 114),
            }),
            # f2 (Passing 1 — Clear trailing knee lift!): Stance leg upright, rear knee clearly lifted mid-stride
            shift_pose(bp, 0, -0.5, {
                2: (51, 84), 3: (41, 88), 4: (32, 87),
                5: (69, 84), 6: (78, 86), 7: (86, 81),
                9: (57, 106), 10: (56, 115), 12: (67, 100), 13: (74, 108),
            }),
            # f3: Stepping into opposite contact 2, golden staff cleanly separated forward-left
            shift_pose(bp, 0, 0.0, {
                2: (50, 84), 3: (40, 88), 4: (31, 88),
                5: (70, 84), 6: (79, 87), 7: (87, 82),
                9: (70, 105), 10: (74, 114), 12: (50, 106), 13: (46, 115),
            }),
            # f4 (Contact 2 — Wide 39px opposite stride!): Opposite white boot far forward, back boot far back
            shift_pose(bp, 0, 0.5, {
                2: (50, 84), 3: (39, 89), 4: (30, 89),
                5: (70, 84), 6: (80, 87), 7: (88, 82),
                9: (74, 105), 10: (80, 114), 12: (47, 106), 13: (41, 115),
            }),
            # f5 (Passing 2 — Opposite knee lift!): Right boot upright, left knee lifted cleanly
            shift_pose(bp, 0, -0.5, {
                2: (51, 84), 3: (41, 88), 4: (32, 87),
                5: (69, 84), 6: (78, 86), 7: (86, 81),
                9: (52, 100), 10: (46, 108), 12: (59, 106), 13: (59, 115),
            }),
        ],
        "attack_1": [
            # f0: Upright 3/4 front holy cast prep — steadying golden staff left, lifting dove hand right
            shift_pose(bp, 0, 0.0, {
                2: (50, 84), 3: (41, 87), 4: (33, 85),
                5: (69, 84), 6: (79, 83), 7: (88, 76),
                9: (54, 107), 10: (52, 115), 12: (69, 107), 13: (71, 115),
            }),
            # f1: Upright 3/4 front windup — drawing staff slightly inward, raising right blessing palm
            shift_pose(bp, 1, 0.0, {
                2: (51, 84), 3: (43, 86), 4: (35, 83),
                5: (70, 83), 6: (80, 78), 7: (90, 71),
                9: (54, 107), 10: (52, 115), 12: (69, 107), 13: (72, 115),
            }),
            # f2 (HIT — Upright 3/4 Front Holy Bolt Release!): Tall golden staff extended forward-left + raised blessing palm!
            shift_pose(bp, 0, 0.0, {
                2: (49, 83), 3: (36, 83), 4: (23, 81),
                5: (69, 83), 6: (78, 78), 7: (88, 71),
                9: (52, 107), 10: (49, 115), 12: (69, 107), 13: (72, 115),
            }),
            # f3: Upright 3/4 front follow-through — golden staff extended slightly elevated forward-left
            shift_pose(bp, 0, 0.0, {
                2: (49, 83), 3: (37, 81), 4: (26, 78),
                5: (69, 83), 6: (77, 81), 7: (86, 76),
                9: (52, 107), 10: (50, 115), 12: (69, 107), 13: (71, 115),
            }),
            # f4: Smooth upright recovery settling back toward cleric idle stance
            shift_pose(bp, 0, 0.0, {
                2: (50, 84), 3: (41, 87), 4: (33, 86),
                5: (69, 84), 6: (78, 86), 7: (86, 81),
                9: (53, 107), 10: (52, 115), 12: (68, 107), 13: (71, 115),
            }),
            # f5: Clean upright return matching idle
            shift_pose(bp, 0, 0.0),
        ],
        "dash": [
            # Agile 3/4 front-visible cleric glide dash to the left (face, brooch, staff & dove stay clear!)
            shift_pose(bp, -2, 0.5, {
                0: (52, 72), 1: (57, 82),
                2: (49, 84), 3: (40, 88), 4: (31, 87),
                5: (67, 84), 6: (78, 86), 7: (88, 83),
                9: (49, 106), 10: (45, 115), 12: (71, 106), 13: (77, 113),
            }),
            shift_pose(bp, -3, 0.0, {
                0: (50, 71), 1: (56, 81),
                2: (48, 83), 3: (38, 87), 4: (29, 86),
                5: (66, 83), 6: (79, 85), 7: (90, 82),
                9: (50, 105), 10: (46, 115), 12: (73, 105), 13: (80, 112),
            }),
            shift_pose(bp, -2, 0.5, {
                0: (52, 72), 1: (57, 82),
                2: (49, 84), 3: (40, 88), 4: (31, 87),
                5: (67, 84), 6: (78, 86), 7: (88, 83),
                9: (48, 106), 10: (44, 115), 12: (71, 106), 13: (76, 113),
            }),
            shift_pose(bp, -1, 0.0, {
                0: (54, 71), 1: (58, 81),
                2: (50, 84), 3: (41, 88), 4: (33, 87),
                5: (68, 84), 6: (78, 87), 7: (86, 83),
                9: (52, 106), 10: (50, 115), 12: (69, 106), 13: (73, 115),
            }),
        ],
        "skill_q": [
            # f0: Upright 3/4 front prayer start — raising tall golden staff forward-left, lifting dove palm right
            shift_pose(bp, 0, 0.0, {
                2: (50, 84), 3: (39, 84), 4: (29, 81),
                5: (69, 84), 6: (79, 82), 7: (88, 75),
                9: (53, 107), 10: (51, 115), 12: (69, 107), 13: (71, 115),
            }),
            # f1: Upright 3/4 front sacred light gathering — both hands raised cleanly to shoulder/cheek height (y>=70!)
            shift_pose(bp, 0, -0.5, {
                2: (50, 83), 3: (40, 78), 4: (31, 71),
                5: (70, 83), 6: (80, 78), 7: (89, 71),
                9: (53, 107), 10: (51, 115), 12: (69, 107), 13: (72, 115),
            }),
            # f2 (HIT 1 — Upright 3/4 Front Holy Judgment Wave 1!): Golden staff projected forward-left + high blessing hand!
            shift_pose(bp, 0, 0.0, {
                2: (49, 83), 3: (36, 81), 4: (23, 79),
                5: (70, 83), 6: (80, 77), 7: (90, 70),
                9: (51, 107), 10: (48, 115), 12: (70, 107), 13: (73, 115),
            }),
            # f3: Upright 3/4 front second sacred gather — both arms lifted wide at shoulder height
            shift_pose(bp, 0, -0.5, {
                2: (50, 83), 3: (39, 78), 4: (30, 71),
                5: (70, 83), 6: (81, 78), 7: (90, 70),
                9: (53, 107), 10: (51, 115), 12: (69, 107), 13: (72, 115),
            }),
            # f4 (HIT 2 — Upright 3/4 Front Holy Judgment Wave 2!): Elevated upward-left golden staff + radiant blessing hand!
            shift_pose(bp, 0, -0.5, {
                2: (49, 82), 3: (37, 78), 4: (25, 73),
                5: (70, 82), 6: (80, 77), 7: (89, 70),
                9: (51, 107), 10: (48, 115), 12: (70, 107), 13: (73, 115),
            }),
            # f5: Upright 3/4 front climax invocation — symmetrical raised arms, proud serene upright stance!
            shift_pose(bp, 0, -0.5, {
                2: (50, 83), 3: (41, 78), 4: (33, 70),
                5: (70, 83), 6: (80, 78), 7: (89, 70),
                9: (53, 107), 10: (51, 115), 12: (69, 107), 13: (72, 115),
            }),
            # f6 (HIT 3 — Upright 3/4 Front Finale Holy Judgment Release!): Maximum forward-left staff projection + wide sweeping palm!
            shift_pose(bp, 0, 0.0, {
                2: (49, 83), 3: (35, 81), 4: (22, 78),
                5: (70, 83), 6: (81, 78), 7: (91, 72),
                9: (50, 107), 10: (47, 115), 12: (71, 107), 13: (74, 115),
            }),
            # f7: Smooth serene upright recovery matching idle stance!
            shift_pose(bp, 0, 0.0, {
                2: (50, 84), 3: (41, 88), 4: (34, 87),
                5: (69, 84), 6: (78, 87), 7: (86, 82),
                9: (54, 107), 10: (53, 115), 12: (68, 107), 13: (70, 115),
            }),
        ],
    }


def make_openpose_preview_sheet(out_path: str, class_id: str, pose_images: dict[str, list[Image.Image]]) -> None:
    cell = 160
    pad = 8
    header_h = 36
    row_lbl_w = 110
    order = ["idle", "walk", "attack_1", "dash", "skill_q"]
    max_cols = max(len(pose_images[k]) for k in order)
    w = row_lbl_w + max_cols * (cell + pad) + pad
    h = header_h + len(order) * (cell + pad) + pad
    canvas = Image.new("RGB", (w, h), (18, 20, 28))
    dr = ImageDraw.Draw(canvas)
    dr.text((12, 10), f"OpenPose 30f Preview — {class_id}", fill=(248, 224, 152))
    for ri, key in enumerate(order):
        y0 = header_h + pad + ri * (cell + pad)
        dr.rectangle([(pad, y0), (row_lbl_w - pad, y0 + cell)], fill=(28, 32, 44), outline=(90, 100, 130))
        dr.text((pad + 8, y0 + 14), f"{key}\n({len(pose_images[key])}f)", fill=(235, 220, 180))
        for ci, im in enumerate(pose_images[key]):
            x0 = row_lbl_w + ci * (cell + pad)
            thumb = im.resize((cell, cell), Image.Resampling.NEAREST)
            canvas.paste(thumb, (x0, y0))
            dr.text((x0 + 4, y0 + 4), f"{ci:02d}", fill=(255, 240, 180))
    canvas.save(out_path)
    print(f"[gen_class_inputs] Saved OpenPose preview: {out_path} ({w}x{h})")


def main(argv: list[str] | None = None) -> int:
    p = argparse.ArgumentParser(description="Generate universal ComfyUI reference & 30f OpenPose guides for a Fronteris class.")
    p.add_argument("--class", dest="class_id", required=True, help="Class ID (e.g. flame_rogue, archer, fire_elementalist, priest)")
    args = p.parse_args(sys.argv[1:] if argv is None else argv)

    with open(CONFIG_JSON, "r", encoding="utf-8") as fh:
        all_cfg = json.load(fh)["classes"]
    if args.class_id not in all_cfg:
        print(f"[gen_class_inputs] ERROR: Unknown class '{args.class_id}' (valid: {list(all_cfg)})", file=sys.stderr)
        return 1

    cfg = all_cfg[args.class_id]
    cid = cfg["class_id"]
    chroma_hex = cfg["chroma_key_color"]
    chroma_name = cfg["chroma_key_name"]
    archetype = cfg["pose_archetype"]
    target_span = float(cfg["target_pose_span"])

    base_png = os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", cid, "base.png")
    if not os.path.exists(base_png):
        print(f"[gen_class_inputs] ERROR: Missing base.png: {base_png}", file=sys.stderr)
        return 1

    out_root = os.path.join(REPO_ROOT, "art_src", "comfy_inputs", cid)
    os.makedirs(out_root, exist_ok=True)

    # 1. Save 1024x1024 chromakey reference image
    base_im = Image.open(base_png).convert("RGBA")
    bg_rgba = hex_to_rgba(chroma_hex)
    ref_canvas = Image.new("RGBA", base_im.size, bg_rgba)
    ref_canvas.alpha_composite(base_im)
    ref_path = os.path.join(out_root, f"{cid}_ref_{chroma_name}_1024.png")
    ref_canvas.convert("RGB").resize((S, S), Image.Resampling.NEAREST).save(ref_path)
    print(f"[gen_class_inputs] Saved chroma ref ({chroma_hex}): {ref_path}")

    # 2. Generate 30 OpenPose skeletons with strict <= 5% height variance
    anims = build_anims_for_archetype(archetype)
    poses_root = os.path.join(out_root, "poses", "openpose")
    all_heights: list[int] = []
    preview_imgs: dict[str, list[Image.Image]] = {}

    for anim_name, frames in anims.items():
        op_dir = os.path.join(poses_root, anim_name)
        os.makedirs(op_dir, exist_ok=True)
        heights = []
        preview_imgs[anim_name] = []
        # For archer & fire_elementalist action poses, keep skeleton span slightly more compact (-1.5px)
        # so SDXL's natural action expansion lands dead-on H_idle (zero height pop)!
        eff_span = (
            (target_span - 1.5)
            if (archetype in ("longbow_archer", "grimoire_mage", "staff_priest") and anim_name in ("attack_1", "skill_q"))
            else target_span
        )
        for idx, raw_pose in enumerate(frames):
            norm_pose = normalize_pose_height(raw_pose, target_span=eff_span, anchor_foot_y=115.0, max_dev_ratio=0.015)
            op_im = draw_openpose_1024(norm_pose)
            op_im.save(os.path.join(op_dir, f"{anim_name}_{idx:02d}.png"))
            preview_imgs[anim_name].append(op_im)

            arr = np.array(op_im)
            ys = np.where(arr.max(axis=2) > 20)[0]
            h_px = int(ys.max() - ys.min() + 1)
            heights.append(h_px)
            all_heights.append(h_px)
        print(f"[gen_class_inputs] {cid}/{anim_name} ({len(frames)}f): OpenPose heights={heights}")

    spread_pct = (max(all_heights) - min(all_heights)) / float(np.mean(all_heights)) * 100.0
    print(f"[gen_class_inputs] All {len(all_heights)} frames height range: {min(all_heights)}..{max(all_heights)} px (spread={spread_pct:.2f}% <= 5.0% PASS)")
    assert spread_pct <= 5.0, f"OpenPose height spread too large: {spread_pct:.2f}%"

    preview_path = os.path.join(out_root, f"{cid}_openpose_30f_preview.png")
    make_openpose_preview_sheet(preview_path, cid, preview_imgs)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
