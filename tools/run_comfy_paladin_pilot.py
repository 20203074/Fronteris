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
REF_IMAGE_PATH = os.path.join(INPUTS_DIR, "paladin_ref_gray_1024.png")
WIP_DIR = os.path.join(REPO_ROOT, "art_src", "wip", "paladin")
PALADIN_BASE_PNG = os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", "paladin", "base.png")
PALADIN_ANIMS_DIR = os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", "paladin", "anims")

ANIM_CONFIGS = {
    "idle": {
        "fps": 6,
        "loop": True,
        "hit_frames": "",
        "next_anim": None,
        "allow_move": True,
        "max_snap_dist": 0,
        "prompt_suffix": "calm combat idle stance, breathing gently, sword held diagonally down, golden cross shield ready",
    },
    "walk": {
        "fps": 10,
        "loop": True,
        "hit_frames": "",
        "next_anim": None,
        "allow_move": True,
        "max_snap_dist": 0,
        "prompt_suffix": "walking cycle stride forward to the left, dynamic stepping boots, flowing blonde ponytail and blue cape",
    },
    "attack_1": {
        "fps": 12,
        "loop": False,
        "hit_frames": "2",
        "next_anim": "idle",
        "allow_move": False,
        "max_snap_dist": 120,
        "prompt_suffix": "dynamic one-handed sword slash swing forward to the left, bright golden pixel slash smear arc, heroic action pose",
    },
    "dash": {
        "fps": 12,
        "loop": True,
        "hit_frames": "",
        "next_anim": None,
        "allow_move": True,
        "max_snap_dist": 0,
        "prompt_suffix": "low forward dash sprint to the left, body leaning forward, cape and ponytail streaming behind",
    },
}


def check_gpu_health(max_vram_mib: int = 11600, max_temp_c: int = 85) -> tuple[int, int, float]:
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
        raise RuntimeError(f"GPU thermal safety guard tripped: {temp:.1f} C >= {max_temp_c} C")
    return used, total, temp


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
    g["1"]["inputs"]["ckpt_name"] = ckpt_name
    g["2"]["inputs"]["lora_name"] = lora_name
    g["4"]["inputs"]["image"] = ref_remote
    g["9"]["inputs"]["control_net_name"] = openpose_cn
    g["10"]["inputs"]["image"] = pose_remote
    g["12"]["inputs"]["batch_size"] = 1  # Strictly serial for RTX 3060 12GB safety!
    g["13"]["inputs"]["seed"] = seed
    g["15"]["inputs"]["filename_prefix"] = f"fronteris_paladin_{anim_name}_{frame_idx:02d}"

    suffix = ANIM_CONFIGS[anim_name]["prompt_suffix"]
    g["7"]["inputs"]["text"] = (
        f"pixel art sprite, 2D JRPG chibi holy knight paladin girl, blonde ponytail with golden flower ribbon, "
        f"blue and white silver armor, holding golden cross shield and one-handed steel sword, facing left, "
        f"{suffix}, full body visible including boots, crisp dark pixel outline, "
        f"flat solid bright green chroma key background #00FF00, no ground shadow"
    )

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
    p.add_argument("--checkpoint", default="animagine-xl-3.1.safetensors")
    p.add_argument("--lora", default="pixel-art-xl-v1.1.safetensors")
    p.add_argument("--openpose-cn", default="thibaud_xl_openpose.safetensors")
    p.add_argument("--canny-cn", default="diffusers_xl_canny_mid.safetensors")
    p.add_argument("--use-canny", action="store_true", help="Enable optional secondary Canny ControlNet")
    p.add_argument("--seed", type=int, default=420128, help="Fixed KSampler seed across all frames")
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

    used, total, temp = check_gpu_health()
    print(f"[pilot] GPU OK: VRAM {used}/{total} MiB, Temp {temp:.1f} C")

    target_anims = ["idle"] if args.single_test else [a.strip() for a in args.anims.split(",") if a.strip()]
    for a in target_anims:
        if a not in ANIM_CONFIGS:
            print(f"[pilot] ERROR: Unknown animation '{a}' (valid: {list(ANIM_CONFIGS)})", file=sys.stderr)
            return 1

    if args.dry_run:
        total_frames = 0
        for a in target_anims:
            op_files = sorted(glob.glob(os.path.join(INPUTS_DIR, "poses", "openpose", a, "*.png")))
            if args.single_test:
                op_files = op_files[:1]
            total_frames += len(op_files)
            sample = build_frame_graph(
                base_graph, args.checkpoint, args.lora, args.openpose_cn,
                "paladin_ref_gray_1024.png", os.path.basename(op_files[0]), a, 0, args.seed,
                args.use_canny, args.canny_cn, "canny_sample.png" if args.use_canny else None,
            )
            assert sample["12"]["inputs"]["batch_size"] == 1
            print(f"[pilot][dry-run] {a}: {len(op_files)} frames ready, max_snap_dist={ANIM_CONFIGS[a]['max_snap_dist']}")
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

    for anim_name in target_anims:
        cfg = ANIM_CONFIGS[anim_name]
        op_files = sorted(glob.glob(os.path.join(INPUTS_DIR, "poses", "openpose", anim_name, "*.png")))
        if args.single_test:
            op_files = op_files[:1]

        raw_dir = os.path.join(WIP_DIR, "raw_1024", anim_name)
        clean_dir = os.path.join(WIP_DIR, anim_name)
        os.makedirs(raw_dir, exist_ok=True)
        os.makedirs(clean_dir, exist_ok=True)

        clean_frames: list[str] = []
        for idx, op_path in enumerate(op_files):
            used, total, temp = check_gpu_health()
            print(f"[pilot] [{anim_name} {idx + 1}/{len(op_files)}] Pre-frame GPU: {used}/{total} MiB, {temp:.1f} C")

            pose_remote = upload_image(args.server, op_path)
            canny_remote = None
            if args.use_canny:
                cn_path = os.path.join(INPUTS_DIR, "poses", "canny", anim_name, os.path.basename(op_path))
                if os.path.exists(cn_path):
                    canny_remote = upload_image(args.server, cn_path)

            graph = build_frame_graph(
                base_graph, args.checkpoint, args.lora, args.openpose_cn,
                ref_remote, pose_remote, anim_name, idx, args.seed,
                args.use_canny, args.canny_cn, canny_remote,
            )

            hist = queue_and_wait(args.server, graph)
            raw_out = os.path.join(raw_dir, f"{anim_name}_{idx:02d}_raw.png")
            download_output_image(args.server, hist, raw_out)

            # Post-frame GPU health check immediately after generation
            used2, total2, temp2 = check_gpu_health()
            print(f"[pilot] [{anim_name} {idx + 1}/{len(op_files)}] Post-frame GPU: {used2}/{total2} MiB, {temp2:.1f} C")

            clean_out = os.path.join(clean_dir, f"{anim_name}_{idx:02d}.png")
            subprocess.run(
                [
                    sys.executable, POSTPROCESS_PY,
                    raw_out, clean_out,
                    "--chroma", "green",
                    "--palette-ref", PALADIN_BASE_PNG,
                    "--max-snap-dist", str(cfg["max_snap_dist"]),
                ],
                check=True,
            )
            clean_frames.append(clean_out)

        if not args.skip_pack and not args.single_test:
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

    print("[pilot] Done.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
