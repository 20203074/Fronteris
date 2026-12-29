#!/usr/bin/env python3
"""
Universal serial (batch_size=1) ComfyUI SDXL batch runner for any Fronteris character class.
Usage:
  python d:/Fronteris/tools/run_comfy_class_batch.py --class flame_rogue --pilot-only
  python d:/Fronteris/tools/run_comfy_class_batch.py --class flame_rogue --resume
  python d:/Fronteris/tools/run_comfy_class_batch.py --class flame_rogue --frames attack_1:3 --seed-override attack_1:3=520999

Safety rules enforced:
- Reads class prompt, chroma key, and OpenPose settings from d:/Fronteris/tools/class_sprite_configs.json
- Strictly batch_size = 1 serial generation
- Monitors RTX 3060 VRAM & temperature via nvidia-smi before/after EVERY frame; aborts cleanly at >= 78 C
- Sleeps 5s GPU cooldown every 6 generated frames
- Post-processes every frame via postprocess_sdxl_frame.py with class chroma-mode & foot-puddle removal pass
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
import urllib.parse
import urllib.request
import uuid

REPO_ROOT = r"d:\Fronteris"
TOOLS_DIR = os.path.join(REPO_ROOT, "tools")
CONFIG_JSON = os.path.join(TOOLS_DIR, "class_sprite_configs.json")
WORKFLOW_API_JSON = os.path.join(TOOLS_DIR, "comfy_workflows", "fronteris_sdxl_sprite_api.json")
POSTPROCESS_PY = os.path.join(TOOLS_DIR, "postprocess_sdxl_frame.py")


def check_gpu_health(max_vram_mib: int = 11600, max_temp_c: float = 78.0) -> tuple[int, int, float]:
    res = subprocess.run(
        ["nvidia-smi", "--query-gpu=memory.used,memory.total,temperature.gpu", "--format=csv,noheader,nounits"],
        capture_output=True,
        text=True,
        timeout=10,
        check=True,
    )
    line = res.stdout.strip().splitlines()[0]
    parts = [p.strip() for p in line.split(",")]
    used = int(float(parts[0]))
    total = int(float(parts[1]))
    temp = float(parts[2])
    if used >= max_vram_mib:
        raise RuntimeError(f"GPU VRAM safety guard tripped: {used} MiB >= {max_vram_mib} MiB")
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
            "width": im.size[0], "height": im.size[1], "opaque_px": 0,
            "bbox": None, "sprite_w": 0, "sprite_h": 0, "foot_cx": None, "y_max": None, "palette_colors": 0,
        }
    x0, y0, x1, y1 = int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())
    foot_band = max(2, int(round((y1 - y0 + 1) * 0.08)))
    foot_cols = np.where(a[max(0, y1 - foot_band + 1) : y1 + 1, :].any(axis=0))[0]
    foot_cx = int(round((int(foot_cols.min()) + int(foot_cols.max())) * 0.5)) if len(foot_cols) > 0 else int(round((x0 + x1) * 0.5))
    uniq_rgb = np.unique(arr[a][:, :3], axis=0)
    return {
        "width": im.size[0], "height": im.size[1], "opaque_px": opaque_px,
        "bbox": [x0, y0, x1, y1], "sprite_w": x1 - x0 + 1, "sprite_h": y1 - y0 + 1,
        "foot_cx": foot_cx, "y_max": y1, "palette_colors": int(len(uniq_rgb)),
    }


def is_valid_existing_clean_frame(clean_png: str) -> bool:
    if not os.path.exists(clean_png):
        return False
    try:
        m = measure_clean_frame(clean_png)
        return m["width"] == 128 and m["height"] == 128 and int(m["opaque_px"]) >= 250
    except Exception:
        return False


def upload_image(server_url: str, filepath: str, subfolder: str) -> str:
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
    cls_cfg: dict,
    common_neg: str,
    ckpt_name: str,
    lora_name: str,
    openpose_cn: str,
    ref_remote: str,
    pose_remote: str,
    anim_name: str,
    frame_idx: int,
    seed: int,
) -> dict:
    g = copy.deepcopy(base_graph)
    acfg = cls_cfg["anims_meta"][anim_name]
    cid = cls_cfg["class_id"]

    g["1"]["inputs"]["ckpt_name"] = ckpt_name
    g["2"]["inputs"]["lora_name"] = lora_name
    g["4"]["inputs"]["image"] = ref_remote
    g["6"]["inputs"]["weight"] = float(acfg["ipadapter_weight"])
    g["6"]["inputs"]["end_at"] = float(acfg["ipadapter_end_at"])
    g["9"]["inputs"]["control_net_name"] = openpose_cn
    g["10"]["inputs"]["image"] = pose_remote
    g["11"]["inputs"]["strength"] = float(acfg["openpose_strength"])
    g["12"]["inputs"]["batch_size"] = 1
    g["13"]["inputs"]["seed"] = seed
    g["15"]["inputs"]["filename_prefix"] = f"fronteris_{cid}_{anim_name}_{frame_idx:02d}"

    pos_anchor = f"{cls_cfg['positive_anchor']}, {cls_cfg['weapon_tags']}"
    suffix = acfg["prompt_suffix"]
    frame_ov = acfg.get("frame_overrides", {})
    if str(frame_idx) in frame_ov:
        facing_phrase, suffix = frame_ov[str(frame_idx)]
        pos_anchor = pos_anchor.replace("facing left", facing_phrase)

    neg_extra = cls_cfg.get("negative_extra", "").strip()
    full_neg = f"{common_neg}, {neg_extra}" if neg_extra else common_neg

    g["7"]["inputs"]["text"] = f"{pos_anchor}, {suffix}"
    g["8"]["inputs"]["text"] = full_neg
    return g


def parse_args(argv: list[str]) -> argparse.Namespace:
    p = argparse.ArgumentParser(description="Universal serial SDXL batch runner for any Fronteris class.")
    p.add_argument("--class", dest="class_id", required=True, help="Class ID (e.g. flame_rogue, archer, fire_elementalist, priest)")
    p.add_argument("--server", default="http://127.0.0.1:8188")
    p.add_argument("--anims", default="idle,walk,attack_1,dash,skill_q")
    p.add_argument("--pilot-only", action="store_true", help="2-frame pre-gate: generate ONLY idle:0 and skill_q:2")
    p.add_argument("--frames", default=None, help="Explicit frames list e.g. 'attack_1:3,skill_q:4'")
    p.add_argument("--checkpoint", default="animagine-xl-3.1.safetensors")
    p.add_argument("--lora", default="pixel-art-xl.safetensors")
    p.add_argument("--openpose-cn", default="xinsir-controlnet-openpose-sdxl-1.0.safetensors")
    p.add_argument("--seed", type=int, default=None, help="Override base seed (defaults to class default_seed)")
    p.add_argument("--seed-override", default="", help="Per-frame seed overrides e.g. 'attack_1:3=520999'")
    p.add_argument("--resume", action="store_true", help="Skip frames with valid existing 128x128 clean PNG")
    p.add_argument("--cooldown-every", type=int, default=6)
    p.add_argument("--cooldown-sec", type=float, default=5.0)
    p.add_argument("--max-temp", type=float, default=78.0)
    p.add_argument("--metrics-out", default=None)
    p.add_argument("--dry-run", action="store_true")
    return p.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    args = parse_args(sys.argv[1:] if argv is None else argv)

    with open(CONFIG_JSON, "r", encoding="utf-8") as fh:
        cfg_root = json.load(fh)
    common_neg = cfg_root["common_negative_tags"]
    classes = cfg_root["classes"]
    if args.class_id not in classes:
        print(f"[class_batch] ERROR: Unknown class '{args.class_id}' (valid: {list(classes)})", file=sys.stderr)
        return 1

    cls_cfg = classes[args.class_id]
    cid = cls_cfg["class_id"]
    chroma_name = cls_cfg["chroma_key_name"]
    base_seed = args.seed if args.seed is not None else int(cls_cfg.get("default_seed", 420128))

    inputs_dir = os.path.join(REPO_ROOT, "art_src", "comfy_inputs", cid)
    ref_path = os.path.join(inputs_dir, f"{cid}_ref_{chroma_name}_1024.png")
    wip_dir = os.path.join(REPO_ROOT, "art_src", "wip", cid)
    base_png = os.path.join(REPO_ROOT, "game", "assets", "sprites", "classes", cid, "base.png")

    for req_p in (WORKFLOW_API_JSON, ref_path, base_png):
        if not os.path.exists(req_p):
            print(f"[class_batch] ERROR: Missing required file: {req_p}", file=sys.stderr)
            return 1

    with open(WORKFLOW_API_JSON, "r", encoding="utf-8") as fh:
        base_graph = json.load(fh)

    used, total, temp = check_gpu_health(max_temp_c=args.max_temp)
    print(f"[class_batch] Class={cid} chroma={chroma_name} ({cls_cfg['chroma_key_color']}) | GPU OK: {used}/{total} MiB, {temp:.1f} C")

    seed_overrides: dict[str, int] = {}
    if args.seed_override.strip():
        for pair in args.seed_override.split(","):
            pair = pair.strip()
            if pair:
                k, v = pair.split("=", 1)
                seed_overrides[k.strip()] = int(v.strip())

    explicit_frames: dict[str, list[int]] | None = None
    if args.pilot_only:
        explicit_frames = {"idle": [0], "skill_q": [2]}
        target_anims = ["idle", "skill_q"]
    elif args.frames:
        explicit_frames = {}
        for tok in args.frames.split(","):
            tok = tok.strip()
            if not tok:
                continue
            a_name, idx_str = tok.split(":", 1)
            explicit_frames.setdefault(a_name.strip(), []).append(int(idx_str.strip()))
        target_anims = list(explicit_frames.keys())
    else:
        target_anims = [a.strip() for a in args.anims.split(",") if a.strip()]

    if args.dry_run:
        tot = 0
        for a in target_anims:
            op_files = sorted(glob.glob(os.path.join(inputs_dir, "poses", "openpose", a, "*.png")))
            sel = [(i, op_files[i]) for i in explicit_frames[a]] if explicit_frames else list(enumerate(op_files))
            tot += len(sel)
            sample = build_frame_graph(
                base_graph, cls_cfg, common_neg, args.checkpoint, args.lora, args.openpose_cn,
                os.path.basename(ref_path), os.path.basename(sel[0][1]), a, sel[0][0], base_seed,
            )
            assert sample["12"]["inputs"]["batch_size"] == 1
            print(f"[class_batch][dry-run] {cid}/{a}: {len(sel)}f indices={[i for i, _ in sel]}")
        print(f"[class_batch][dry-run] Validated {tot} serial frames (batch_size=1).")
        return 0

    with urllib.request.urlopen(f"{args.server.rstrip('/')}/system_stats", timeout=10) as resp:
        stats = json.loads(resp.read().decode("utf-8"))
        print(f"[class_batch] Connected to ComfyUI {stats.get('system', {}).get('comfyui_version', 'unknown')}")

    subfolder = f"fronteris_{cid}"
    ref_remote = upload_image(args.server, ref_path, subfolder)
    print(f"[class_batch] Uploaded ref -> {ref_remote}")

    t0_batch = time.perf_counter()
    peak_vram = used
    peak_temp = temp
    generated_count = 0
    frame_metrics: list[dict[str, object]] = []

    for anim_name in target_anims:
        acfg = cls_cfg["anims_meta"][anim_name]
        op_files = sorted(glob.glob(os.path.join(inputs_dir, "poses", "openpose", anim_name, "*.png")))
        indexed_files = [(i, op_files[i]) for i in explicit_frames[anim_name]] if explicit_frames else list(enumerate(op_files))

        raw_dir = os.path.join(wip_dir, "raw_1024", anim_name)
        clean_dir = os.path.join(wip_dir, anim_name)
        os.makedirs(raw_dir, exist_ok=True)
        os.makedirs(clean_dir, exist_ok=True)

        for pos_num, (idx, op_path) in enumerate(indexed_files, start=1):
            raw_out = os.path.join(raw_dir, f"{anim_name}_{idx:02d}_raw.png")
            clean_out = os.path.join(clean_dir, f"{anim_name}_{idx:02d}.png")
            frame_key = f"{anim_name}:{idx}"
            frame_seed = seed_overrides.get(frame_key, base_seed)

            if args.resume and is_valid_existing_clean_frame(clean_out):
                m = measure_clean_frame(clean_out)
                print(f"[class_batch] [{cid}/{anim_name}_{idx:02d}] --resume SKIP (h={m['sprite_h']}px)", flush=True)
                frame_metrics.append({
                    "anim": anim_name, "index": idx, "frame_id": f"{anim_name}_{idx:02d}",
                    "skipped_resume": True, "seed": frame_seed, "gen_sec": 0.0,
                    "raw_path": raw_out, "clean_path": clean_out, **m,
                })
                continue

            u_pre, t_tot, tmp_pre = check_gpu_health(max_temp_c=args.max_temp)
            peak_vram = max(peak_vram, u_pre)
            peak_temp = max(peak_temp, tmp_pre)
            print(
                f"[class_batch] [{cid}/{anim_name}_{idx:02d} ({pos_num}/{len(indexed_files)})] "
                f"seed={frame_seed} ip_w={acfg['ipadapter_weight']} op_str={acfg['openpose_strength']} | "
                f"GPU pre: {u_pre}/{t_tot} MiB, {tmp_pre:.1f} C",
                flush=True,
            )

            pose_remote = upload_image(args.server, op_path, subfolder)
            graph = build_frame_graph(
                base_graph, cls_cfg, common_neg, args.checkpoint, args.lora, args.openpose_cn,
                ref_remote, pose_remote, anim_name, idx, frame_seed,
            )

            t_f = time.perf_counter()
            hist = queue_and_wait(args.server, graph)
            f_sec = time.perf_counter() - t_f
            download_output_image(args.server, hist, raw_out)

            u_post, t_tot2, tmp_post = check_gpu_health(max_temp_c=args.max_temp)
            peak_vram = max(peak_vram, u_post)
            peak_temp = max(peak_temp, tmp_post)
            print(
                f"[class_batch] [{cid}/{anim_name}_{idx:02d}] Generated in {f_sec:.2f}s | "
                f"GPU post: {u_post}/{t_tot2} MiB, {tmp_post:.1f} C",
                flush=True,
            )

            subprocess.run(
                [
                    sys.executable, POSTPROCESS_PY,
                    raw_out, clean_out,
                    "--chroma-mode", chroma_name,
                    "--palette-ref", base_png,
                    "--max-snap-dist", str(acfg["max_snap_dist"]),
                ],
                check=True,
            )
            m = measure_clean_frame(clean_out)
            frame_metrics.append({
                "anim": anim_name, "index": idx, "frame_id": f"{anim_name}_{idx:02d}",
                "skipped_resume": False, "seed": frame_seed,
                "ipadapter_weight": acfg["ipadapter_weight"],
                "openpose_strength": acfg["openpose_strength"],
                "gen_sec": round(f_sec, 2),
                "vram_pre_mib": u_pre, "vram_post_mib": u_post,
                "temp_pre_c": round(tmp_pre, 1), "temp_post_c": round(tmp_post, 1),
                "raw_path": raw_out, "clean_path": clean_out, **m,
            })

            generated_count += 1
            if args.cooldown_every > 0 and generated_count % args.cooldown_every == 0:
                print(f"[class_batch] GPU cooldown: sleeping {args.cooldown_sec:.1f}s after {generated_count} frames...", flush=True)
                time.sleep(args.cooldown_sec)

    total_sec = time.perf_counter() - t0_batch
    metrics_out = args.metrics_out or os.path.join(REPO_ROOT, "captures", f"class_{cid}", f"{cid}_generation_metrics.json")
    os.makedirs(os.path.dirname(os.path.abspath(metrics_out)), exist_ok=True)
    summary = {
        "class_id": cid,
        "chroma_key_color": cls_cfg["chroma_key_color"],
        "chroma_key_name": chroma_name,
        "pilot_only": bool(args.pilot_only),
        "total_elapsed_sec": round(total_sec, 2),
        "generated_frames": generated_count,
        "total_frames_recorded": len(frame_metrics),
        "peak_vram_mib": peak_vram,
        "peak_temp_c": round(peak_temp, 1),
        "frames": frame_metrics,
    }
    with open(metrics_out, "w", encoding="utf-8") as fh:
        json.dump(summary, fh, indent=2, ensure_ascii=False)
        fh.write("\n")
    print(f"[class_batch] Done in {total_sec:.2f}s ({generated_count} generated). Metrics -> {metrics_out}", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
