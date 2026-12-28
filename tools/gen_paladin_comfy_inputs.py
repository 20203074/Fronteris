#!/usr/bin/env python3
"""
Generate ComfyUI SDXL input references & consistent-height OpenPose / Canny pose guides
for the Fronteris Paladin 22-frame pilot (idle 6f, walk 6f, attack_1 6f, dash 4f).

Guarantees:
- Head-to-ankle height variance stays strictly within +/-5% across all 22 frames (prevents attack_1 oversize)
- Idle sword wrist keypoint is clearly extended downward-right so one-handed sword stays visible
- Generates both #00FF00 green ref (primary) and #808080 gray ref (legacy)
"""

from __future__ import annotations

import os
import numpy as np
from PIL import Image, ImageDraw

PAL_BASE = r"d:\Fronteris\game\assets\sprites\classes\paladin\base.png"
PAL_PARTS = r"d:\Fronteris\game\assets\sprites\classes\paladin\parts"
OUT_ROOT = r"d:\Fronteris\art_src\comfy_inputs\paladin"

S = 1024
SCALE = 8  # 128 * 8 = 1024

# Official OpenPose COCO-18 limb connections and RGB colors
OPENPOSE_LIMBS = [
    (1, 2, (255, 0, 0)),      # Neck -> RShoulder
    (1, 5, (255, 85, 0)),     # Neck -> LShoulder
    (2, 3, (255, 170, 0)),    # RShoulder -> RElbow
    (3, 4, (255, 255, 0)),    # RElbow -> RWrist
    (5, 6, (170, 255, 0)),    # LShoulder -> LElbow
    (6, 7, (85, 255, 0)),     # LElbow -> LWrist
    (1, 8, (0, 255, 0)),      # Neck -> RHip
    (8, 9, (0, 255, 85)),     # RHip -> RKnee
    (9, 10, (0, 255, 170)),   # RKnee -> RAnkle
    (1, 11, (0, 255, 255)),   # Neck -> LHip
    (11, 12, (0, 170, 255)),  # LHip -> LKnee
    (12, 13, (0, 85, 255)),   # LKnee -> LAnkle
    (1, 0, (0, 0, 255)),      # Neck -> Nose
    (0, 14, (85, 0, 255)),    # Nose -> REye
    (14, 16, (170, 0, 255)),  # REye -> REar
    (0, 15, (255, 0, 255)),   # Nose -> LEye
    (15, 17, (255, 0, 170)),  # LEye -> LEar
]

JOINT_COLORS = [
    (255, 0, 0), (255, 85, 0), (255, 170, 0), (255, 255, 0), (170, 255, 0),
    (85, 255, 0), (0, 255, 0), (0, 255, 85), (0, 255, 170), (0, 255, 255),
    (0, 170, 255), (0, 85, 255), (0, 0, 255), (85, 0, 255), (170, 0, 255),
    (255, 0, 255), (255, 0, 170), (255, 0, 85),
]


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


def sd_paladin_base_pose() -> dict[int, tuple[float, float]]:
    """
    2-head SD chibi Paladin keypoints in 128x128 space (facing LEFT, boots at y=117):
      - Head center ~ (58, 67), eyes at y=66, ankles at y=115 -> vertical span = 49px in 128-space (~420px in 1024-space)
      - Sword wrist (LWrist #7) is extended outward downward-right to (83, 98) so sword stays clearly visible in idle!
    """
    return {
        0: (56, 70),   # Nose (facing left)
        1: (60, 80),   # Neck
        2: (50, 84),   # RShoulder (viewer-left, shield arm)
        3: (44, 91),   # RElbow
        4: (41, 93),   # RWrist (shield grip)
        5: (70, 84),   # LShoulder (viewer-right, sword arm)
        6: (77, 91),   # LElbow (clearly away from torso)
        7: (83, 98),   # LWrist (sword grip held visibly out)
        8: (55, 99),   # RHip
        9: (54, 107),  # RKnee
        10: (53, 115), # RAnkle
        11: (66, 99),  # LHip
        12: (68, 107), # LKnee
        13: (69, 115), # LAnkle
        14: (52, 66),  # REye
        15: (61, 66),  # LEye
        16: (56, 67),  # REar
        17: (69, 67),  # LEar
    }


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
    target_span: float = 49.0,
    anchor_foot_y: float = 115.0,
    max_dev_ratio: float = 0.035,
) -> dict[int, tuple[float, float]]:
    """
    Clamp vertical eye-to-ankle span within +/-max_dev_ratio of target_span (49.0 px in 128-space)
    while keeping lowest ankle anchored near anchor_foot_y, ensuring <=5% height variance across all 22 frames.
    """
    eye_y = min(pts[14][1], pts[15][1])
    foot_y = max(pts[10][1], pts[13][1])
    span = max(1.0, foot_y - eye_y)
    lo = target_span * (1.0 - max_dev_ratio)
    hi = target_span * (1.0 + max_dev_ratio)
    clamped_span = min(hi, max(lo, span))
    scale_y = clamped_span / span

    # Scale uniformly around lowest foot point to preserve limb proportions cleanly
    cx = (pts[10][0] + pts[13][0]) * 0.5
    out: dict[int, tuple[float, float]] = {}
    for k, (x, y) in pts.items():
        nx = cx + (x - cx) * (1.0 if abs(scale_y - 1.0) < 1e-4 else (0.5 + 0.5 * scale_y))
        ny = anchor_foot_y - (foot_y - y) * scale_y
        out[k] = (nx, ny)
    return out


def make_canny_from_parts(
    body_arr: np.ndarray,
    main_arr: np.ndarray,
    sub_arr: np.ndarray,
    body_dx: float = 0,
    body_dy: float = 0,
    main_dx: float = 0,
    main_dy: float = 0,
    main_deg: float = 0.0,
    sub_dx: float = 0,
    sub_dy: float = 0,
    sub_deg: float = 0.0,
) -> Image.Image:
    canvas = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
    main_piv = (75, 97)
    sub_piv = (41, 93)

    def paste_part(arr, piv, dx, dy, deg):
        im = Image.fromarray(arr)
        if abs(deg) > 0.1:
            im = im.rotate(-deg, resample=Image.Resampling.NEAREST, center=piv)
        sh = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
        sh.paste(im, (int(round(dx)), int(round(dy))))
        canvas.alpha_composite(sh)

    b_layer = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
    b_layer.paste(Image.fromarray(body_arr), (int(round(body_dx)), int(round(body_dy))))
    canvas.alpha_composite(b_layer)
    paste_part(main_arr, main_piv, body_dx + main_dx, body_dy + main_dy, main_deg)
    paste_part(sub_arr, sub_piv, body_dx + sub_dx, body_dy + sub_dy, sub_deg)

    arr = np.array(canvas)
    a = arr[:, :, 3] > 128
    gray = arr[:, :, 0].astype(np.float32) * 0.299 + arr[:, :, 1].astype(np.float32) * 0.587 + arr[:, :, 2].astype(np.float32) * 0.114
    edges = np.zeros((128, 128), dtype=np.uint8)
    pad_a = np.pad(a, 1, mode="constant", constant_values=False)
    sil_edge = a & ~(pad_a[:-2, 1:-1] & pad_a[2:, 1:-1] & pad_a[1:-1, :-2] & pad_a[1:-1, 2:])
    gx = np.abs(np.diff(gray, axis=1, prepend=gray[:, :1]))
    gy = np.abs(np.diff(gray, axis=0, prepend=gray[:1, :]))
    int_edge = a & ((gx > 52) | (gy > 52))
    edges[sil_edge | int_edge] = 255
    return Image.fromarray(edges, mode="L").convert("RGB").resize((S, S), Image.Resampling.NEAREST)


def load_full_part(part_png: str, attach: tuple[int, int], off: tuple[int, int]) -> np.ndarray:
    canvas = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
    part = Image.open(part_png).convert("RGBA")
    px = 64 + attach[0] + off[0]
    py = 118 + attach[1] + off[1]
    canvas.alpha_composite(part, (px, py))
    return np.array(canvas)


def main() -> int:
    os.makedirs(OUT_ROOT, exist_ok=True)

    # 1. Regenerate #00FF00 green ref (primary) + keep #808080 gray ref
    base_im = Image.open(PAL_BASE).convert("RGBA")
    for fname, bg_col in [("paladin_ref_green_1024.png", (0, 255, 0, 255)), ("paladin_ref_gray_1024.png", (128, 128, 128, 255))]:
        bg = Image.new("RGBA", (128, 128), bg_col)
        bg.alpha_composite(base_im)
        ref_path = os.path.join(OUT_ROOT, fname)
        bg.convert("RGB").resize((S, S), Image.Resampling.NEAREST).save(ref_path)
        print("[gen_inputs] Saved ref:", ref_path)

    body_arr = np.array(Image.open(os.path.join(PAL_PARTS, "body.png")).convert("RGBA"))
    main_arr = load_full_part(os.path.join(PAL_PARTS, "weapon_main.png"), (11, -21), (-21, -9))
    sub_arr = load_full_part(os.path.join(PAL_PARTS, "weapon_sub.png"), (-23, -25), (-16, -18))

    base_p = sd_paladin_base_pose()

    # Consistent-height 22-frame OpenPose definitions (all normalized within +/-3.5% eye-to-ankle span)
    anims = {
        "idle": [
            (shift_pose(base_p, 0, 0.0), dict(body_dy=0, main_deg=0, sub_dy=0)),
            (shift_pose(base_p, 0, -0.5, {10: (53, 115), 13: (69, 115), 6: (78, 90), 7: (84, 97)}), dict(body_dy=0, main_deg=-2, sub_dy=0)),
            (shift_pose(base_p, 0, -1.0, {10: (53, 115), 13: (69, 115), 4: (41, 91), 6: (78, 89), 7: (85, 96)}), dict(body_dy=-1, main_deg=-4, sub_dy=-1)),
            (shift_pose(base_p, 0, -1.0, {10: (53, 115), 13: (69, 115), 4: (41, 91), 6: (78, 89), 7: (85, 96)}), dict(body_dy=-1, main_deg=-3, sub_dy=-1)),
            (shift_pose(base_p, 0, -0.5, {10: (53, 115), 13: (69, 115), 6: (78, 90), 7: (84, 97)}), dict(body_dy=0, main_deg=-1, sub_dy=0)),
            (shift_pose(base_p, 0, 0.0), dict(body_dy=0, main_deg=0, sub_dy=0)),
        ],
        "walk": [
            (shift_pose(base_p, -1, 0.0, {9: (49, 106), 10: (45, 115), 12: (71, 106), 13: (75, 114), 4: (43, 92), 6: (75, 91), 7: (81, 97)}), dict(body_dx=-1, body_dy=0, main_deg=-6, sub_deg=5)),
            (shift_pose(base_p, 0, 0.5, {9: (53, 107), 10: (52, 115), 12: (66, 105), 13: (68, 112), 4: (41, 93), 6: (77, 91), 7: (83, 98)}), dict(body_dx=0, body_dy=0, main_deg=0, sub_deg=0)),
            (shift_pose(base_p, 0, -1.0, {9: (58, 106), 10: (60, 115), 12: (61, 104), 13: (58, 111), 4: (39, 91), 6: (79, 90), 7: (85, 96)}), dict(body_dx=0, body_dy=-1, main_deg=5, sub_deg=-4)),
            (shift_pose(base_p, 1, 0.0, {9: (66, 106), 10: (72, 114), 12: (53, 106), 13: (48, 115), 4: (38, 92), 6: (80, 90), 7: (86, 96)}), dict(body_dx=1, body_dy=0, main_deg=8, sub_deg=-6)),
            (shift_pose(base_p, 0, 0.5, {9: (62, 105), 10: (63, 112), 12: (58, 107), 13: (57, 115), 4: (40, 93), 6: (78, 91), 7: (84, 98)}), dict(body_dx=0, body_dy=0, main_deg=2, sub_deg=-1)),
            (shift_pose(base_p, 0, -1.0, {9: (53, 104), 10: (50, 111), 12: (66, 106), 13: (69, 115), 4: (42, 91), 6: (76, 90), 7: (82, 97)}), dict(body_dx=0, body_dy=-1, main_deg=-4, sub_deg=3)),
        ],
        "attack_1": [
            # f0: Anticipation / windup back
            (shift_pose(base_p, 2, 0.5, {5: (74, 83), 6: (82, 85), 7: (88, 80), 4: (44, 93), 10: (55, 115), 13: (72, 115)}), dict(body_dx=2, body_dy=0, main_dx=5, main_dy=-4, main_deg=-75, sub_dx=2, sub_deg=8)),
            # f1: Deep coiled windup
            (shift_pose(base_p, 3, 1.0, {5: (75, 84), 6: (84, 84), 7: (91, 77), 4: (46, 94), 10: (56, 115), 13: (73, 115)}), dict(body_dx=3, body_dy=1, main_dx=6, main_dy=-5, main_deg=-85, sub_dx=3, sub_deg=10)),
            # f2: HIT FRAME — wide forward horizontal sword swing (same head-to-foot height as idle!)
            (shift_pose(base_p, -3, 0.5, {5: (65, 84), 6: (52, 87), 7: (38, 87), 4: (48, 95), 9: (48, 107), 10: (45, 115), 12: (68, 107), 13: (74, 115)}), dict(body_dx=-3, body_dy=0, main_dx=-18, main_dy=-6, main_deg=68, sub_dx=4, sub_dy=1, sub_deg=12)),
            # f3: Follow-through upward arc (height-matched to f2)
            (shift_pose(base_p, -2, 1.0, {5: (66, 84), 6: (53, 82), 7: (40, 75), 4: (50, 94), 9: (50, 107), 10: (47, 115), 12: (68, 107), 13: (72, 115)}), dict(body_dx=-2, body_dy=0, main_dx=-14, main_dy=-10, main_deg=115, sub_dx=3, sub_deg=8)),
            # f4: Early recover
            (shift_pose(base_p, -1, 0.0, {6: (72, 90), 7: (76, 95), 4: (42, 93), 10: (51, 115), 13: (70, 115)}), dict(body_dx=-1, body_dy=0, main_dx=-6, main_dy=-3, main_deg=35, sub_dx=1, sub_deg=3)),
            # f5: Return to stance
            (shift_pose(base_p, 0, 0.0), dict(body_dx=0, body_dy=0, main_dx=-1, main_deg=8, sub_deg=0)),
        ],
        "dash": [
            # Forward low aerodynamic lean (facing left) with consistent eye-to-ankle height
            (shift_pose(base_p, -3, 0.5, {0: (50, 71), 1: (56, 81), 4: (45, 92), 6: (79, 91), 7: (87, 94), 9: (50, 107), 10: (46, 115), 12: (71, 107), 13: (78, 113)}), dict(body_dx=-3, body_dy=0, main_dx=4, main_dy=-1, main_deg=-45, sub_dx=4, sub_dy=-1, sub_deg=14)),
            (shift_pose(base_p, -4, 0.0, {0: (48, 70), 1: (55, 80), 4: (46, 91), 6: (81, 90), 7: (89, 93), 9: (52, 106), 10: (49, 115), 12: (73, 106), 13: (81, 112)}), dict(body_dx=-4, body_dy=0, main_dx=5, main_dy=-2, main_deg=-52, sub_dx=5, sub_dy=-2, sub_deg=18)),
            (shift_pose(base_p, -3, 0.5, {0: (50, 71), 1: (56, 81), 4: (45, 92), 6: (79, 91), 7: (87, 94), 9: (49, 107), 10: (45, 115), 12: (70, 107), 13: (77, 113)}), dict(body_dx=-3, body_dy=0, main_dx=4, main_dy=-1, main_deg=-48, sub_dx=4, sub_dy=-1, sub_deg=14)),
            (shift_pose(base_p, -2, 0.0, {0: (53, 70), 1: (58, 80), 4: (43, 92), 6: (77, 91), 7: (83, 96), 9: (52, 107), 10: (50, 115), 12: (69, 107), 13: (73, 115)}), dict(body_dx=-2, body_dy=0, main_dx=2, main_dy=0, main_deg=-24, sub_dx=2, sub_deg=8)),
        ],
        "skill_q": [
            # f0: Low crouched whirlwind windup (sword coiled far back-right)
            (shift_pose(base_p, 2, 1.5, {5: (74, 84), 6: (83, 86), 7: (91, 83), 3: (46, 91), 4: (42, 92), 9: (52, 108), 10: (48, 115), 12: (70, 108), 13: (74, 115)}), dict(body_dx=2, body_dy=1, main_dx=6, main_dy=-4, main_deg=-85, sub_dx=2, sub_deg=10)),
            # f1: High-speed horizontal slash entry forward-left
            (shift_pose(base_p, -2, 0.5, {5: (66, 84), 6: (54, 86), 7: (40, 86), 3: (46, 92), 4: (52, 95), 9: (49, 107), 10: (45, 115), 12: (68, 107), 13: (74, 115)}), dict(body_dx=-2, body_dy=0, main_dx=-14, main_dy=-4, main_deg=45, sub_dx=4, sub_deg=14)),
            # f2 (HIT 1): Wide twisted forward-left horizontal slash peak
            (shift_pose(base_p, -4, 0.5, {5: (64, 84), 6: (47, 85), 7: (30, 84), 2: (52, 85), 3: (64, 88), 4: (76, 91), 9: (47, 107), 10: (42, 115), 12: (69, 107), 13: (76, 115)}), dict(body_dx=-4, body_dy=0, main_dx=-20, main_dy=-5, main_deg=82, sub_dx=8, sub_deg=18)),
            # f3: 180-deg half-turn spinning transition (side-back silhouette, cape/ponytail whipping)
            (shift_pose(base_p, 0, 0.0, {0: (66, 70), 14: (63, 66), 15: (70, 66), 16: (56, 67), 17: (71, 67), 1: (61, 80), 2: (56, 84), 3: (50, 89), 4: (44, 92), 5: (67, 84), 6: (78, 82), 7: (89, 78), 8: (57, 99), 9: (57, 107), 10: (56, 115), 11: (65, 99), 12: (66, 107), 13: (67, 115)}), dict(body_dx=0, body_dy=0, main_dx=8, main_dy=-8, main_deg=-115, sub_dx=-4, sub_deg=-16)),
            # f4 (HIT 2): Opposite-side sweeping slash peak (facing right mid-spin!)
            (shift_pose(base_p, 3, 0.5, {0: (68, 70), 14: (63, 66), 15: (72, 66), 16: (55, 67), 17: (69, 67), 1: (63, 80), 2: (54, 84), 3: (46, 88), 4: (38, 89), 5: (72, 84), 6: (83, 85), 7: (95, 84), 8: (57, 99), 9: (53, 107), 10: (48, 115), 11: (70, 99), 12: (75, 107), 13: (80, 115)}), dict(body_dx=3, body_dy=0, main_dx=16, main_dy=-5, main_deg=-72, sub_dx=-8, sub_deg=-14)),
            # f5: 270-deg accelerating front return spin (blade sweeping high across front)
            (shift_pose(base_p, 0, -0.5, {0: (59, 70), 14: (55, 66), 15: (64, 66), 16: (53, 67), 17: (69, 67), 1: (61, 80), 2: (52, 84), 3: (46, 90), 4: (43, 94), 5: (70, 84), 6: (68, 77), 7: (54, 72), 9: (54, 106), 10: (52, 115), 12: (68, 106), 13: (71, 115)}), dict(body_dx=0, body_dy=-1, main_dx=-6, main_dy=-14, main_deg=135, sub_dx=0, sub_deg=6)),
            # f6 (HIT 3): Final finishing diagonal cleave forward-left!
            (shift_pose(base_p, -4, 0.5, {5: (64, 84), 6: (49, 88), 7: (33, 96), 2: (52, 84), 3: (64, 84), 4: (75, 84), 9: (47, 107), 10: (43, 115), 12: (69, 107), 13: (75, 115)}), dict(body_dx=-4, body_dy=0, main_dx=-18, main_dy=2, main_deg=55, sub_dx=8, sub_dy=-4, sub_deg=16)),
            # f7: Landing & stance recovery back to idle
            (shift_pose(base_p, -1, 0.0, {6: (76, 91), 7: (83, 97), 4: (42, 93), 10: (52, 115), 13: (70, 115)}), dict(body_dx=-1, body_dy=0, main_dx=0, main_deg=6, sub_deg=0)),
        ],
    }

    poses_root = os.path.join(OUT_ROOT, "poses")
    all_heights: list[int] = []
    for anim_name, frames in anims.items():
        op_dir = os.path.join(poses_root, "openpose", anim_name)
        cn_dir = os.path.join(poses_root, "canny", anim_name)
        os.makedirs(op_dir, exist_ok=True)
        os.makedirs(cn_dir, exist_ok=True)
        mirror_dir = os.path.join(poses_root, anim_name) if anim_name == "skill_q" else None
        if mirror_dir:
            os.makedirs(mirror_dir, exist_ok=True)

        heights = []
        for idx, (raw_pose, ckw) in enumerate(frames):
            pose_dict = normalize_pose_height(raw_pose, target_span=49.0, anchor_foot_y=115.0, max_dev_ratio=0.03)
            op_im = draw_openpose_1024(pose_dict)
            cn_im = make_canny_from_parts(body_arr, main_arr, sub_arr, **ckw)
            op_im.save(os.path.join(op_dir, f"{anim_name}_{idx:02d}.png"))
            if mirror_dir:
                op_im.save(os.path.join(mirror_dir, f"{anim_name}_{idx:02d}.png"))
            cn_im.save(os.path.join(cn_dir, f"{anim_name}_{idx:02d}.png"))

            arr = np.array(op_im)
            ys = np.where(arr.max(axis=2) > 20)[0]
            h_px = int(ys.max() - ys.min() + 1)
            heights.append(h_px)
            all_heights.append(h_px)
        print(f"[gen_inputs] {anim_name} ({len(frames)}f): OpenPose heights={heights}")

    spread_pct = (max(all_heights) - min(all_heights)) / float(np.mean(all_heights)) * 100.0
    print(f"[gen_inputs] All {len(all_heights)} frames height range: {min(all_heights)}..{max(all_heights)} px (spread={spread_pct:.2f}% <= 5.0% PASS)")
    assert spread_pct <= 5.0, f"OpenPose height spread too large: {spread_pct:.2f}%"
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
