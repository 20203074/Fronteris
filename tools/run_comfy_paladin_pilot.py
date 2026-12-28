#!/usr/bin/env python3
"""
Serial (batch_size=1) ComfyUI HTTP API runner for the Fronteris Paladin SDXL pilot:
- Monitors RTX 3060 12GB VRAM & temperature via nvidia-smi before/after EVERY single frame (aborts immediately on anomaly)
- Uploads character neutral-gray ref + OpenPose (and optional Canny) guide PNGs to local ComfyUI
- Generates 1024x1024 #00FF00 chromakey frames serially (fixed seed, batch_size=1)
- Runs postprocess_sdxl_frame.py (--max-snap-dist 120 for attack_1 gold slash smear; 0 for idle/walk/dash)
  saving individual 128x128 frames to d:/Fronteris/art_src/wip/paladin/<anim>/
- Runs pack_anim_strip.py to write horizontal strips + anims.json into d:/Fronteris/game/assets/sprites/classes/paladin/anims/
"""

from __future__ import annotations

import argparse
import copy
import glob
import json
import mimetypes
import os
import subprocess
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

REPO_ROOT = r"d:\Fronteris"
TOOLS_DIR = os.path.join(REPO_ROOT, "tools")
WORKFLOW_API_JSON = os.path.join(TOOLS_DIR, "comfy_workflows", "fronteris_sdxl_sprite_api.json")
POSTPROCESS_PY = os.path.join(TOOLS_DIR, "postprocess_sdxl_frame.py")
PACK_STRIP_PY = os.path.join(TOOLS_DIR, "pack_anim_strip.py")

INPUTS_DIR = os.path.join(REPO_ROOT, "art_src", "comfy_inputs", "paladin")
REF_IMAGE_PATH = os.path.join(INPUTS_DIR, "paladin_ref_green_1024.png")
WIP_DIR = os.path.join(REPO_ROOT, "art_src", "wip", "paladin")
PALADIN_BASE_PNG = os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", "paladin", "base.png")
PALADIN_ANIMS_DIR = os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", "paladin", "anims")

COMMON_POSITIVE_TAGS = (
    "1girl, solo, chibi, 2-head-tall, pixel art, sprite, blonde hair, (large voluminous side ponytail:1.25), "
    "single ahoge, gold flower hair ornament, blue and white hair ribbon, blue eyes, "
    "navy blue white gold paladin armor, cross heater shield, visible sword in hand, holding one-handed sword, "
    "facing left, full body, simple background, (green background:1.35), flat color, "
    "crisp dark outlines, game asset"
)

COMMON_NEGATIVE_TAGS = (
    "shadow, ground shadow, drop shadow, floor, platform, tile, gradient background, "
    "grey background, purple background, sparkle, floating object, magic particles, "
    "blurry, anti-aliasing, realistic, 3d, cropped, multiple views, text, watermark"
)

ANIM_CONFIGS = {
    "idle": {
        "fps": 7,
        "loop": True,
        "hit_frames": "",
        "next_anim": None,
        "allow_move": True,
        "max_snap_dist": 0,
        "ipadapter_weight": 0.72,
        "ipadapter_end_at": 0.80,
        "openpose_strength": 0.78,
        "prompt_suffix": "standing combat stance, breathing idle, sword held visibly in right hand",
    },
    "walk": {
        "fps": 10,
        "loop": True,
        "hit_frames": "",
        "next_anim": None,
        "allow_move": True,
        "max_snap_dist": 0,
        "ipadapter_weight": 0.68,
        "ipadapter_end_at": 0.80,
        "openpose_strength": 0.86,
        "prompt_suffix": "walking cycle stride forward to the left, dynamic stepping boots, flowing ponytail",
    },
    "attack_1": {
        "fps": 13,
        "loop": False,
        "hit_frames": "2",
        "next_anim": "idle",
        "allow_move": False,
        "max_snap_dist": 0,
        "ipadapter_weight": 0.68,
        "ipadapter_end_at": 0.80,
        "openpose_strength": 0.86,
        "prompt_suffix": "dynamic sword slash pose, wide forward horizontal sword swing, action pose",
    },
    "dash": {
        "fps": 14,
        "loop": False,
        "hit_frames": "",
        "next_anim": "idle",
        "allow_move": False,
        "max_snap_dist": 0,
        "ipadapter_weight": 0.68,
        "ipadapter_end_at": 0.80,
        "openpose_strength": 0.86,
        "prompt_suffix": "low forward dash sprint to the left, leaning forward, streaming ponytail, action pose",
    },
    "skill_q": {
        "fps": 14,
        "loop": False,
        "hit_frames": "2,4,6",
        "next_anim": "idle",
        "allow_move": False,
        "max_snap_dist": 0,
        "ipadapter_weight": 0.67,
        "ipadapter_end_at": 0.78,
        "openpose_strength": 0.86,
        "prompt_suffix": "dynamic 360 degree spinning sword slash, whirling combat motion, flowing cape and ponytail, action pose",
        "frame_overrides": {
            0: ("facing left", "low crouched spinning windup, sword coiled back, dynamic 360 degree spinning sword slash, whirling combat motion, flowing cape and ponytail, action pose"),
            1: ("facing left", "fast horizontal sword slash swing forward, dynamic 360 degree spinning sword slash, whirling combat motion, flowing cape and ponytail, action pose"),
            2: ("facing left", "wide twisted forward horizontal sword slash peak, dynamic 360 degree spinning sword slash, whirling combat motion, flowing cape and ponytail, action pose"),
            3: ("side-back spinning view", "180 degree half-turn spinning sword whirl, back and side view mid-rotation, dynamic 360 degree spinning sword slash, whirling combat motion, flowing cape and ponytail, action pose"),
            4: ("facing right", "sweeping sword slash to the right mid-spin, dynamic 360 degree spinning sword slash, whirling combat motion, flowing cape and ponytail, action pose"),
            5: ("front spinning return view", "270 degree spinning return slash, sword raised sweeping around, dynamic 360 degree spinning sword slash, whirling combat motion, flowing cape and ponytail, action pose"),
            6: ("facing left", "powerful finishing diagonal sword cleave forward, dynamic 360 degree spinning sword slash, whirling combat motion, flowing cape and ponytail, action pose"),
            7: ("facing left", "landing stance recovery after spin slash, sword held steady, shield ready, combat stance"),
        },
    },
}


def check_gpu_health(max_vram_mib: int = 11600, max_temp_c: float = 78.0) -> tuple[int, int, float]:
    """Query nvidia-smi for VRAM & temp. Raises RuntimeError if GPU reports error or unsafe threshold."""
    try:
        res = subprocess.run(
            ["nvidia-smi", "--query-gpu=memory.used,memory.total,temperature.gpu", "--format=csv,noheader,nounits"],
            capture_output=True,
            text=True,
            timeout=10,
            check=True,
        )
    except Exception as ex:
        raise RuntimeError(f"nvidia-smi health check failed: {ex}") from ex

    line = res.stdout.strip().splitlines()[0]
    parts = [p.strip() for p in line.split(",")]
    used = int(float(parts[0]))
    total = int(float(parts[1]))
    temp = float(parts[2])

    if used >= max_vram_mib:
        raise RuntimeError(f"GPU VRAM safety guard tripped: {used} MiB used >= {max_vram_mib} MiB (total {total} MiB)")
    if temp >= max_temp_c:
        raise RuntimeError(f"GPU thermal safety guard tripped: {temp:.1f} C >= {max_temp_c:.1f} C")
    return used, total, temp


def measure_clean_frame(clean_png: str) -> dict[str, object]:
    from PIL import Image
    import numpy as np

    im = Image.open(clean_png).convert("RGBA")
    arr = np.array(im, dtype=np.uint8)
    a = arr[:, :, 3] >= 128
    ys, xs = np.where(a)
    opaque_px = int(a.sum())
    if opaque_px == 0:
        return {
            "width": im.size[0],
            "height": im.size[1],
            "opaque_px": 0,
            "bbox": None,
            "sprite_w": 0,
            "sprite_h": 0,
            "foot_cx": None,
            "y_max": None,
            "palette_colors": 0,
        }
    x0, y0, x1, y1 = int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())
    foot_band = max(2, int(round((y1 - y0 + 1) * 0.08)))
    foot_cols = np.where(a[max(0, y1 - foot_band + 1) : y1 + 1, :].any(axis=0))[0]
    foot_cx = int(round((int(foot_cols.min()) + int(foot_cols.max())) * 0.5)) if len(foot_cols) > 0 else int(round((x0 + x1) * 0.5))
    uniq_rgb = np.unique(arr[a][:, :3], axis=0)
    return {
        "width": im.size[0],
        "height": im.size[1],
        "opaque_px": opaque_px,
        "bbox": [x0, y0, x1, y1],
        "sprite_w": x1 - x0 + 1,
        "sprite_h": y1 - y0 + 1,
        "foot_cx": foot_cx,
        "y_max": y1,
        "palette_colors": int(len(uniq_rgb)),
    }


def is_valid_existing_clean_frame(clean_png: str) -> bool:
    if not os.path.exists(clean_png):
        return False
    try:
        m = measure_clean_frame(clean_png)
        return m["width"] == 128 and m["height"] == 128 and int(m["opaque_px"]) >= 200
    except Exception:
        return False


def upload_image(server_url: str, filepath: str, subfolder: str = "fronteris_paladin") -> str:
    boundary = f"----FronterisBoundary{uuid.uuid4().hex}"
    filename = os.path.basename(filepath)
    ctype = mimetypes.guess_type(filename)[0] or "image/png"
    with open(filepath, "rb") as fh:
        file_bytes = fh.read()

    body = bytearray()
    for name, val in [("subfolder", subfolder), ("type", "input"), ("overwrite", "true")]:
        body.extend(f"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"\r\n\r\n{val}\r\n".encode("utf-8"))
    body.extend(
        f"--{boundary}\r\nContent-Disposition: form-data; name=\"image\"; filename=\"{filename}\"\r\nContent-Type: {ctype}\r\n\r\n".encode("utf-8")
    )
    body.extend(file_bytes)
    body.extend(f"\r\n--{boundary}--\r\n".encode("utf-8"))

    req = urllib.request.Request(
        f"{server_url.rstrip('/')}/upload/image",
        data=bytes(body),
        headers={"Content-Type": f"multipart/form-data; boundary={boundary}"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=30) as resp:
        data = json.loads(resp.read().decode("utf-8"))
    name_out = data.get("name", filename)
    sub_out = data.get("subfolder", "")
    return f"{sub_out}/{name_out}" if sub_out else name_out


def queue_and_wait(server_url: str, prompt_graph: dict, poll_sec: float = 1.5, timeout_sec: float = 240.0) -> dict:
    payload = json.dumps({"prompt": prompt_graph, "client_id": f"fronteris-{uuid.uuid4().hex[:8]}"}).encode("utf-8")
    req = urllib.request.Request(
        f"{server_url.rstrip('/')}/prompt",
        data=payload,
        headers={"Content-Type": "application/json"},
        method="POST",
    )
    with urllib.request.urlopen(req, timeout=30) as resp:
        queued = json.loads(resp.read().decode("utf-8"))

    if "error" in queued and queued["error"]:
        raise RuntimeError(f"ComfyUI rejected prompt: {queued['error']}")
    prompt_id = queued["prompt_id"]

    deadline = time.time() + timeout_sec
    while time.time() < deadline:
        time.sleep(poll_sec)
        with urllib.request.urlopen(f"{server_url.rstrip('/')}/history/{prompt_id}", timeout=30) as resp:
            hist = json.loads(resp.read().decode("utf-8"))
        if prompt_id in hist:
            entry = hist[prompt_id]
            status = entry.get("status", {})
            if status.get("status_str") == "error":
                raise RuntimeError(f"ComfyUI execution error on {prompt_id}: {status}")
            return entry

    raise TimeoutError(f"Timed out waiting for ComfyUI prompt {prompt_id}")


def download_output_image(server_url: str, hist_entry: dict, save_path: str) -> None:
    outputs = hist_entry.get("outputs", {})
    for node_out in outputs.values():
        images = node_out.get("images", [])
        if images:
            info = images[0]
            qs = urllib.parse.urlencode({
                "filename": info["filename"],
                "subfolder": info.get("subfolder", ""),
                "type": info.get("type", "output"),
            })
            with urllib.request.urlopen(f"{server_url.rstrip('/')}/view?{qs}", timeout=30) as resp:
                raw = resp.read()
            os.makedirs(os.path.dirname(save_path), exist_ok=True)
            with open(save_path, "wb") as fh:
                fh.write(raw)
            return
    raise RuntimeError("No output image found in ComfyUI history entry.")


def build_frame_graph(
    base_graph: dict,
    ckpt_name: str,
    lora_name: str,
    openpose_cn: str,
    ref_remote: str,
    pose_remote: str,
    anim_name: str,
    frame_idx: int,
    seed: int,
    use_canny: bool,
    canny_cn: str,
    canny_remote: str | None,
) -> dict:
    g = copy.deepcopy(base_graph)
    cfg = ANIM_CONFIGS[anim_name]
    g["1"]["inputs"]["ckpt_name"] = ckpt_name
    g["2"]["inputs"]["lora_name"] = lora_name
    g["4"]["inputs"]["image"] = ref_remote
    g["6"]["inputs"]["weight"] = cfg["ipadapter_weight"]
    g["6"]["inputs"]["end_at"] = cfg["ipadapter_end_at"]
    g["9"]["inputs"]["control_net_name"] = openpose_cn
    g["10"]["inputs"]["image"] = pose_remote
    g["11"]["inputs"]["strength"] = cfg["openpose_strength"]
    g["12"]["inputs"]["batch_size"] = 1  # Strictly serial for RTX 3060 12GB safety!
    g["13"]["inputs"]["seed"] = seed
    g["15"]["inputs"]["filename_prefix"] = f"fronteris_paladin_{anim_name}_{frame_idx:02d}"

    suffix = cfg["prompt_suffix"]
    pos_tags = COMMON_POSITIVE_TAGS
    frame_ov = cfg.get("frame_overrides", {})
    if frame_idx in frame_ov:
        facing_phrase, suffix = frame_ov[frame_idx]
        pos_tags = pos_tags.replace("facing left", facing_phrase)
    g["7"]["inputs"]["text"] = f"{pos_tags}, {suffix}"
    g["8"]["inputs"]["text"] = COMMON_NEGATIVE_TAGS

    if use_canny and canny_remote:
        g["16"] = {"class_type": "ControlNetLoader", "inputs": {"control_net_name": canny_cn}}
        g["17"] = {"class_type": "LoadImage", "inputs": {"image": canny_remote}}
        g["18"] = {
            "class_type": "ControlNetApplyAdvanced",
            "inputs": {
                "positive": ["11", 0],
                "negative": ["11", 1],
                "control_net": ["16", 0],
                "image": ["17", 0],
                "strength": 0.35,
                "start_percent": 0.0,
                "end_percent": 0.65,
                "vae": ["1", 2],
            },
        }
        g["13"]["inputs"]["positive"] = ["18", 0]
        g["13"]["inputs"]["negative"] = ["18", 1]

    return g


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Run serial SDXL Paladin pilot via local ComfyUI API.")
    p.add_argument("--server", default="http://127.0.0.1:8188", help="Local ComfyUI server URL")
    p.add_argument("--anims", default="idle,walk,attack_1,dash", help="Comma-separated animations to generate")
    p.add_argument("--single-test", action="store_true", help="Run ONLY idle frame 0 first for GPU/quality smoke test")
    p.add_argument("--frames", default=None, help="Run specific frames only, e.g. 'idle:0,attack_1:2' (skips packing into game/)")
    p.add_argument("--key-color", default="auto", help="Postprocess key color mode ('auto', 'green', 'magenta', '#RRGGBB'; default: auto)")
    p.add_argument("--checkpoint", default="animagine-xl-3.1.safetensors")
    p.add_argument("--lora", default="pixel-art-xl.safetensors")
    p.add_argument("--openpose-cn", default="xinsir-controlnet-openpose-sdxl-1.0.safetensors")
    p.add_argument("--canny-cn", default="diffusers_xl_canny_mid.safetensors")
    p.add_argument("--use-canny", action="store_true", help="Enable optional secondary Canny ControlNet")
    p.add_argument("--seed", type=int, default=420128, help="Fixed KSampler seed across all frames")
    p.add_argument("--seed-override", default="", help="Per-frame seed overrides e.g. 'idle:2=420999,walk:4=421111'")
    p.add_argument("--resume", action="store_true", help="Skip frames whose valid 128x128 postprocessed PNG already exists")
    p.add_argument("--cooldown-every", type=int, default=6, help="Pause GPU cooldown every N generated frames (default: 6)")
    p.add_argument("--cooldown-sec", type=float, default=5.0, help="Cooldown sleep seconds (default: 5.0)")
    p.add_argument("--max-temp", type=float, default=78.0, help="Abort safely if GPU temperature >= threshold C (default: 78.0)")
    p.add_argument("--metrics-out", default=None, help="Optional JSON path to save per-frame & GPU metrics")
    p.add_argument("--skip-pack", action="store_true", help="Only postprocess to art_src/wip/paladin/, skip packing into game/")
    p.add_argument("--dry-run", action="store_true", help="Validate inputs, GPU health, and workflow JSON without calling ComfyUI")
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)

    if not os.path.exists(WORKFLOW_API_JSON):
        print(f"[pilot] ERROR: Missing workflow JSON: {WORKFLOW_API_JSON}", file=sys.stderr)
        return 1
    if not os.path.exists(REF_IMAGE_PATH):
        print(f"[pilot] ERROR: Missing neutral gray ref image: {REF_IMAGE_PATH}", file=sys.stderr)
        return 1

    with open(WORKFLOW_API_JSON, "r", encoding="utf-8") as fh:
        base_graph = json.load(fh)

    used, total, temp = check_gpu_health(max_temp_c=args.max_temp)
    print(f"[pilot] GPU OK: VRAM {used}/{total} MiB, Temp {temp:.1f} C (limit < {args.max_temp:.1f} C)")

    seed_overrides: dict[str, int] = {}
    if args.seed_override.strip():
        for pair in args.seed_override.split(","):
            pair = pair.strip()
            if not pair:
                continue
            k, v = pair.split("=", 1)
            seed_overrides[k.strip()] = int(v.strip())

    explicit_frames: dict[str, list[int]] | None = None
    if args.frames:
        explicit_frames = {}
        for token in args.frames.split(","):
            token = token.strip()
            if not token:
                continue
            if ":" not in token:
                print(f"[pilot] ERROR: --frames item '{token}' must be '<anim>:<idx>'", file=sys.stderr)
                return 1
            a_name, idx_str = token.split(":", 1)
            a_name = a_name.strip()
            idx_val = int(idx_str.strip())
            explicit_frames.setdefault(a_name, []).append(idx_val)
        target_anims = list(explicit_frames.keys())
    else:
        target_anims = ["idle"] if args.single_test else [a.strip() for a in args.anims.split(",") if a.strip()]

    for a in target_anims:
        if a not in ANIM_CONFIGS:
            print(f"[pilot] ERROR: Unknown animation '{a}' (valid: {list(ANIM_CONFIGS)})", file=sys.stderr)
            return 1

    if args.dry_run:
        total_frames = 0
        for a in target_anims:
            op_files = sorted(glob.glob(os.path.join(INPUTS_DIR, "poses", "openpose", a, "*.png")))
            if explicit_frames is not None:
                selected = [(i, op_files[i]) for i in explicit_frames[a]]
            elif args.single_test:
                selected = [(0, op_files[0])]
            else:
                selected = list(enumerate(op_files))
            total_frames += len(selected)
            sample = build_frame_graph(
                base_graph, args.checkpoint, args.lora, args.openpose_cn,
                "paladin_ref_green_1024.png", os.path.basename(selected[0][1]), a, selected[0][0], args.seed,
                args.use_canny, args.canny_cn, "canny_sample.png" if args.use_canny else None,
            )
            assert sample["12"]["inputs"]["batch_size"] == 1
            print(
                f"[pilot][dry-run] {a}: {len(selected)} frames (indices={[i for i, _ in selected]}), "
                f"ip_w={ANIM_CONFIGS[a]['ipadapter_weight']}, op_str={ANIM_CONFIGS[a]['openpose_strength']}, "
                f"max_snap_dist={ANIM_CONFIGS[a]['max_snap_dist']}"
            )
        print(f"[pilot][dry-run] Validation passed ({total_frames} total serial frames, batch_size=1).")
        return 0

    # Verify ComfyUI server is reachable
    try:
        with urllib.request.urlopen(f"{args.server.rstrip('/')}/system_stats", timeout=10) as resp:
            stats = json.loads(resp.read().decode("utf-8"))
            print(f"[pilot] Connected to ComfyUI: {stats.get('system', {}).get('comfyui_version', 'unknown')}")
    except Exception as ex:
        print(f"[pilot] ERROR: Cannot reach ComfyUI at {args.server}: {ex}", file=sys.stderr)
        return 2

    ref_remote = upload_image(args.server, REF_IMAGE_PATH)
    print(f"[pilot] Uploaded ref -> {ref_remote}")

    manifest_path = os.path.join(PALADIN_ANIMS_DIR, "anims.json")
    batch_t0 = time.perf_counter()
    peak_vram_seen = used
    peak_temp_seen = temp
    generated_count = 0
    frame_metrics: list[dict[str, object]] = []

    for anim_name in target_anims:
        cfg = ANIM_CONFIGS[anim_name]
        op_files = sorted(glob.glob(os.path.join(INPUTS_DIR, "poses", "openpose", anim_name, "*.png")))
        if explicit_frames is not None:
            indexed_files = [(i, op_files[i]) for i in explicit_frames[anim_name]]
        elif args.single_test:
            indexed_files = [(0, op_files[0])]
        else:
            indexed_files = list(enumerate(op_files))

        raw_dir = os.path.join(WIP_DIR, "raw_1024", anim_name)
        clean_dir = os.path.join(WIP_DIR, anim_name)
        os.makedirs(raw_dir, exist_ok=True)
        os.makedirs(clean_dir, exist_ok=True)

        clean_frames: list[str] = []
        for pos_num, (idx, op_path) in enumerate(indexed_files, start=1):
            raw_out = os.path.join(raw_dir, f"{anim_name}_{idx:02d}_raw.png")
            clean_out = os.path.join(clean_dir, f"{anim_name}_{idx:02d}.png")
            frame_key = f"{anim_name}:{idx}"
            frame_seed = seed_overrides.get(frame_key, args.seed)

            if args.resume and is_valid_existing_clean_frame(clean_out):
                m = measure_clean_frame(clean_out)
                print(f"[pilot] [{anim_name}_{idx:02d}] --resume SKIP (valid existing {clean_out}, h={m['sprite_h']}px)", flush=True)
                frame_metrics.append({
                    "anim": anim_name,
                    "index": idx,
                    "frame_id": f"{anim_name}_{idx:02d}",
                    "skipped_resume": True,
                    "seed": frame_seed,
                    "gen_sec": 0.0,
                    "raw_path": raw_out,
                    "clean_path": clean_out,
                    **m,
                })
                clean_frames.append(clean_out)
                continue

            used_pre, total_pre, temp_pre = check_gpu_health(max_temp_c=args.max_temp)
            peak_vram_seen = max(peak_vram_seen, used_pre)
            peak_temp_seen = max(peak_temp_seen, temp_pre)
            print(
                f"[pilot] [{anim_name}_{idx:02d} ({pos_num}/{len(indexed_files)})] "
                f"seed={frame_seed} ip_w={cfg['ipadapter_weight']} end_at={cfg['ipadapter_end_at']} op_str={cfg['openpose_strength']} | "
                f"Pre-frame GPU: {used_pre}/{total_pre} MiB, {temp_pre:.1f} C",
                flush=True,
            )

            pose_remote = upload_image(args.server, op_path)
            canny_remote = None
            if args.use_canny:
                cn_path = os.path.join(INPUTS_DIR, "poses", "canny", anim_name, os.path.basename(op_path))
                if os.path.exists(cn_path):
                    canny_remote = upload_image(args.server, cn_path)

            graph = build_frame_graph(
                base_graph, args.checkpoint, args.lora, args.openpose_cn,
                ref_remote, pose_remote, anim_name, idx, frame_seed,
                args.use_canny, args.canny_cn, canny_remote,
            )

            t_frame = time.perf_counter()
            hist = queue_and_wait(args.server, graph)
            frame_sec = time.perf_counter() - t_frame
            download_output_image(args.server, hist, raw_out)

            used2, total2, temp2 = check_gpu_health(max_temp_c=args.max_temp)
            peak_vram_seen = max(peak_vram_seen, used2)
            peak_temp_seen = max(peak_temp_seen, temp2)
            print(
                f"[pilot] [{anim_name}_{idx:02d} ({pos_num}/{len(indexed_files)})] "
                f"Generated in {frame_sec:.2f}s | Post-frame GPU: {used2}/{total2} MiB, {temp2:.1f} C",
                flush=True,
            )

            subprocess.run(
                [
                    sys.executable, POSTPROCESS_PY,
                    raw_out, clean_out,
                    "--key-color", args.key_color,
                    "--palette-ref", PALADIN_BASE_PNG,
                    "--max-snap-dist", str(cfg["max_snap_dist"]),
                ],
                check=True,
            )
            m = measure_clean_frame(clean_out)
            frame_metrics.append({
                "anim": anim_name,
                "index": idx,
                "frame_id": f"{anim_name}_{idx:02d}",
                "skipped_resume": False,
                "seed": frame_seed,
                "ipadapter_weight": cfg["ipadapter_weight"],
                "ipadapter_end_at": cfg["ipadapter_end_at"],
                "openpose_strength": cfg["openpose_strength"],
                "max_snap_dist": cfg["max_snap_dist"],
                "gen_sec": round(frame_sec, 2),
                "vram_pre_mib": used_pre,
                "vram_post_mib": used2,
                "temp_pre_c": round(temp_pre, 1),
                "temp_post_c": round(temp2, 1),
                "raw_path": raw_out,
                "clean_path": clean_out,
                **m,
            })
            clean_frames.append(clean_out)

            generated_count += 1
            if args.cooldown_every > 0 and generated_count % args.cooldown_every == 0:
                print(f"[pilot] GPU cooldown: sleeping {args.cooldown_sec:.1f}s after {generated_count} generated frames...", flush=True)
                time.sleep(args.cooldown_sec)

        if not args.skip_pack and not args.single_test and explicit_frames is None:
            pack_cmd = [
                sys.executable, PACK_STRIP_PY,
                "--frames", *clean_frames,
                "--output", os.path.join(PALADIN_ANIMS_DIR, f"{anim_name}.png"),
                "--manifest", manifest_path,
                "--anim-name", anim_name,
                "--fps", str(cfg["fps"]),
                "--loop" if cfg["loop"] else "--no-loop",
                "--allow-move" if cfg["allow_move"] else "--no-allow-move",
            ]
            if cfg["hit_frames"]:
                pack_cmd.extend(["--hit-frames", cfg["hit_frames"]])
            if cfg["next_anim"]:
                pack_cmd.extend(["--next-anim", cfg["next_anim"]])
            subprocess.run(pack_cmd, check=True)

    total_sec = time.perf_counter() - batch_t0
    if args.metrics_out:
        os.makedirs(os.path.dirname(os.path.abspath(args.metrics_out)), exist_ok=True)
        summary = {
            "total_elapsed_sec": round(total_sec, 2),
            "generated_frames": generated_count,
            "total_frames_recorded": len(frame_metrics),
            "peak_vram_mib_post_sample": peak_vram_seen,
            "peak_temp_c_post_sample": round(peak_temp_seen, 1),
            "max_temp_guard_c": args.max_temp,
            "cooldown_every": args.cooldown_every,
            "cooldown_sec": args.cooldown_sec,
            "frames": frame_metrics,
        }
        with open(args.metrics_out, "w", encoding="utf-8") as fh:
            json.dump(summary, fh, indent=2, ensure_ascii=False)
            fh.write("\n")
        print(f"[pilot] Saved metrics JSON -> {args.metrics_out}", flush=True)

    print(f"[pilot] Done in {total_sec:.2f}s ({generated_count} generated).")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
