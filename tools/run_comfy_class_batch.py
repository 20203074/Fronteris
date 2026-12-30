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


def compute_design_match_metrics(base_png: str, cand_png: str, class_id: str = "") -> dict[str, object]:
    """Compare candidate 128x128 sprite vs base.png: color distribution L1/cosine + main-body height diff."""
    from collections import deque
    import numpy as np
    from PIL import Image

    def analyze(path: str) -> tuple[np.ndarray, dict[str, float], int]:
        arr = np.array(Image.open(path).convert("RGBA"), dtype=np.uint8)
        a = arr[:, :, 3] >= 128
        rgb = arr[a, :3].astype(np.float32)
        n = max(1, len(rgb))
        # 8x8x8 quantized RGB histogram (512 bins)
        q = (rgb // 32.0).astype(np.int32)
        idx = q[:, 0] * 64 + q[:, 1] * 8 + q[:, 2]
        hist = np.bincount(idx, minlength=512).astype(np.float64) / float(n)
        # 5 interpretable color-bucket shares
        r, g, b = rgb[:, 0], rgb[:, 1], rgb[:, 2]
        mx = np.maximum(np.maximum(r, g), b)
        mn = np.minimum(np.minimum(r, g), b)
        sat = mx - mn
        if class_id == "priest":
            dark = mx < 65
            wht = (~dark) & (mn >= 165) & (sat <= 45)
            blu = (~dark) & (~wht) & (b > r + 15) & (b >= g - 10)
            gld = (~dark) & (~wht) & (~blu) & (r > b + 25) & (g > b + 10) & (r >= 120)
            oth = ~(dark | wht | blu | gld)
            buckets = {
                "dark_outline": round(float(dark.sum()) / n * 100.0, 1),
                "white_silver": round(float(wht.sum()) / n * 100.0, 1),
                "blue_navy": round(float(blu.sum()) / n * 100.0, 1),
                "gold_warm": round(float(gld.sum()) / n * 100.0, 1),
                "skin_other": round(float(oth.sum()) / n * 100.0, 1),
            }
        else:
            buckets = {
                "black_dark": round(float((mx < 72).sum()) / n * 100.0, 1),
                "dark_brown_burg": round(float(((mx >= 72) & (mx < 145) & (r > b + 8)).sum()) / n * 100.0, 1),
                "bright_red": round(float(((r >= 145) & (r > g + 45) & (r > b + 45)).sum()) / n * 100.0, 1),
                "orange_gold": round(float(((r >= 150) & (g >= 85) & (g < r) & (b < g - 20)).sum()) / n * 100.0, 1),
                "skin_cream": round(float(((r >= 180) & (g >= 150) & (b >= 125)).sum()) / n * 100.0, 1),
            }
        # Main connected body height (ignores detached flame/wisp)
        h_img, w_img = a.shape
        vis = np.zeros_like(a)
        best_h = 0
        best_len = 0
        for y in range(h_img):
            for x in range(w_img):
                if a[y, x] and not vis[y, x]:
                    dq = deque([(y, x)])
                    vis[y, x] = True
                    y_lo, y_hi, cnt = y, y, 0
                    while dq:
                        cy, cx = dq.popleft()
                        cnt += 1
                        if cy < y_lo: y_lo = cy
                        if cy > y_hi: y_hi = cy
                        for dy in (-1, 0, 1):
                            for dx in (-1, 0, 1):
                                ny, nx = cy + dy, cx + dx
                                if 0 <= ny < h_img and 0 <= nx < w_img and a[ny, nx] and not vis[ny, nx]:
                                    vis[ny, nx] = True
                                    dq.append((ny, nx))
                    if cnt > best_len:
                        best_len = cnt
                        best_h = y_hi - y_lo + 1
        return hist, buckets, best_h

    h_base, b_base, bh_base = analyze(base_png)
    h_cand, b_cand, bh_cand = analyze(cand_png)

    hist_l1 = float(np.abs(h_base - h_cand).sum())
    denom = float(np.linalg.norm(h_base) * np.linalg.norm(h_cand))
    hist_cos = float(np.dot(h_base, h_cand) / denom) if denom > 1e-12 else 0.0
    bucket_l1 = sum(abs(b_base[k] - b_cand[k]) for k in b_base) / float(len(b_base))
    h_diff_pct = (bh_cand - bh_base) / float(max(1, bh_base)) * 100.0
    return {
        "hist_cosine": round(hist_cos, 4),
        "hist_l1": round(hist_l1, 4),
        "bucket_mean_abs_diff_pp": round(bucket_l1, 2),
        "base_body_h": bh_base,
        "cand_body_h": bh_cand,
        "body_h_diff_vs_base_pct": round(h_diff_pct, 2),
        "base_buckets": b_base,
        "cand_buckets": b_cand,
    }


def save_design_gate_4panel(base_png: str, gate_entries: list[tuple[str, str, dict[str, object]]], out_path: str, title: str) -> None:
    """Save 4-panel [base.png | idle_00 | attack_1_02 | skill_q_02] visual comparison sheet with metrics."""
    from PIL import Image, ImageDraw

    cell = 256  # 2x Nearest of 128x128
    pad = 12
    header_h = 44
    footer_h = 74
    panels = [("BASE (base.png)", base_png, None)] + [(lbl, p, m) for lbl, p, m in gate_entries]
    w = pad + len(panels) * (cell + pad)
    h = header_h + cell + footer_h + pad

    canvas = Image.new("RGB", (w, h), (18, 20, 28))
    dr = ImageDraw.Draw(canvas)
    dr.text((14, 14), title, fill=(250, 224, 146))

    # Build checker tile
    chk = Image.new("RGB", (cell, cell), (36, 40, 52))
    cdr = ImageDraw.Draw(chk)
    for y in range(0, cell, 16):
        for x in range(0, cell, 16):
            if ((x // 16) + (y // 16)) % 2 == 0:
                cdr.rectangle([(x, y), (x + 15, y + 15)], fill=(46, 51, 66))

    for i, (lbl, pth, met) in enumerate(panels):
        x0 = pad + i * (cell + pad)
        y0 = header_h
        canvas.paste(chk, (x0, y0))
        im = Image.open(pth).convert("RGBA").resize((cell, cell), Image.Resampling.NEAREST)
        canvas.paste(im, (x0, y0), im)
        dr.rectangle([(x0, y0), (x0 + cell - 1, y0 + cell - 1)], outline=(240, 192, 92) if i == 0 else (110, 128, 160))
        # Baseline y=118 guide (2x -> y=236)
        dr.line([(x0, y0 + 236), (x0 + cell - 1, y0 + 236)], fill=(230, 180, 70))
        dr.text((x0 + 6, y0 + 6), lbl, fill=(255, 245, 200))

        ty = y0 + cell + 6
        if met is None:
            if gate_entries and gate_entries[0][2]:
                bb = gate_entries[0][2]["base_buckets"]
                bh = gate_entries[0][2]["base_body_h"]
                dr.text((x0 + 4, ty), f"H={bh}px (Anchor)", fill=(240, 210, 130))
                if "white_silver" in bb:
                    dr.text((x0 + 4, ty + 16), f"Wht:{bb['white_silver']}% Blu:{bb['blue_navy']}%", fill=(210, 218, 232))
                    dr.text((x0 + 4, ty + 32), f"Gld:{bb['gold_warm']}% Drk:{bb['dark_outline']}%", fill=(210, 218, 232))
                else:
                    dr.text((x0 + 4, ty + 16), f"Blk:{bb['black_dark']}% Red:{bb['bright_red']}%", fill=(210, 218, 232))
                    dr.text((x0 + 4, ty + 32), f"Gld:{bb['orange_gold']}% Brn:{bb['dark_brown_burg']}%", fill=(210, 218, 232))
        else:
            cb = met["cand_buckets"]
            dr.text((x0 + 4, ty), f"Cos:{met['hist_cosine']:.3f} L1:{met['hist_l1']:.2f}", fill=(160, 242, 180))
            dr.text((x0 + 4, ty + 16), f"H={met['cand_body_h']}px ({met['body_h_diff_vs_base_pct']:+.1f}%)", fill=(230, 235, 245))
            if "white_silver" in cb:
                dr.text((x0 + 4, ty + 32), f"Wht:{cb['white_silver']}% Blu:{cb['blue_navy']}%", fill=(210, 218, 232))
                dr.text((x0 + 4, ty + 48), f"Gld:{cb['gold_warm']}% dBkt:{met['bucket_mean_abs_diff_pp']:.1f}pp", fill=(210, 218, 232))
            else:
                dr.text((x0 + 4, ty + 32), f"Blk:{cb['black_dark']}% Red:{cb['bright_red']}%", fill=(210, 218, 232))
                dr.text((x0 + 4, ty + 48), f"Gld:{cb['orange_gold']}% dBkt:{met['bucket_mean_abs_diff_pp']:.1f}pp", fill=(210, 218, 232))

    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    canvas.save(out_path)
    print(f"[class_batch] Saved 4-panel design gate sheet -> {out_path}", flush=True)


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

    # Class-level defaults with optional per-anim overrides
    ip_w = float(acfg.get("ipadapter_weight", cls_cfg.get("ipadapter_weight", 0.88)))
    ip_start = float(acfg.get("ipadapter_start_at", cls_cfg.get("ipadapter_start_at", 0.0)))
    ip_end = float(acfg.get("ipadapter_end_at", cls_cfg.get("ipadapter_end_at", 0.92)))
    ip_type = str(acfg.get("ipadapter_weight_type", cls_cfg.get("ipadapter_weight_type", "linear")))
    ip_scale = str(acfg.get("ipadapter_embeds_scaling", cls_cfg.get("ipadapter_embeds_scaling", "K+V")))
    cn_str = float(acfg.get("controlnet_strength", acfg.get("openpose_strength", cls_cfg.get("controlnet_strength", 0.72))))
    cn_end = float(acfg.get("controlnet_end_percent", cls_cfg.get("controlnet_end_percent", 0.78)))
    cfg_val = float(acfg.get("cfg", cls_cfg.get("cfg", 6.2)))

    g["1"]["inputs"]["ckpt_name"] = ckpt_name
    g["2"]["inputs"]["lora_name"] = lora_name
    g["4"]["inputs"]["image"] = ref_remote
    g["6"]["inputs"]["weight"] = ip_w
    g["6"]["inputs"]["start_at"] = ip_start
    g["6"]["inputs"]["end_at"] = ip_end
    g["6"]["inputs"]["weight_type"] = ip_type
    g["6"]["inputs"]["embeds_scaling"] = ip_scale
    g["9"]["inputs"]["control_net_name"] = openpose_cn
    g["10"]["inputs"]["image"] = pose_remote
    g["11"]["inputs"]["strength"] = cn_str
    g["11"]["inputs"]["end_percent"] = cn_end
    g["12"]["inputs"]["batch_size"] = 1
    g["13"]["inputs"]["seed"] = seed
    g["13"]["inputs"]["cfg"] = cfg_val
    g["15"]["inputs"]["filename_prefix"] = f"fronteris_{cid}_{anim_name}_{frame_idx:02d}"

    # Immutable identity anchor (unchanging across all 5 clips!) + minimal per-clip/frame action verb
    identity_anchor = cls_cfg.get("immutable_identity_anchor") or cls_cfg["positive_anchor"]
    weapon_tags = cls_cfg.get("weapon_tags", "").strip()
    pos_anchor = f"{identity_anchor}, {weapon_tags}" if weapon_tags else identity_anchor

    suffix = acfg["prompt_suffix"]
    frame_ov = acfg.get("frame_overrides", {})
    if str(frame_idx) in frame_ov:
        ov_val = frame_ov[str(frame_idx)]
        if isinstance(ov_val, list) and len(ov_val) == 2:
            facing_phrase, suffix = ov_val
            if facing_phrase and "facing left" in pos_anchor and facing_phrase != "facing left":
                pos_anchor = pos_anchor.replace("facing left", facing_phrase)
        elif isinstance(ov_val, str):
            suffix = ov_val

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
    p.add_argument("--pilot-only", action="store_true", help="3-frame base.png 1:1 design gate: idle:0, attack_1:2, skill_q:2")
    p.add_argument("--gate-sheet-out", default=None, help="Output path for 4-panel [base | 3 gate frames] comparison sheet")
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
        explicit_frames = {"idle": [0], "attack_1": [2], "skill_q": [2]}
        target_anims = ["idle", "attack_1", "skill_q"]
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
                dm = compute_design_match_metrics(base_png, clean_out, cid)
                print(f"[class_batch] [{cid}/{anim_name}_{idx:02d}] --resume SKIP (h={m['sprite_h']}px, cos={dm['hist_cosine']:.3f})", flush=True)
                frame_metrics.append({
                    "anim": anim_name, "index": idx, "frame_id": f"{anim_name}_{idx:02d}",
                    "skipped_resume": True, "seed": frame_seed, "gen_sec": 0.0,
                    "raw_path": raw_out, "clean_path": clean_out,
                    "design_match": dm, **m,
                })
                continue

            u_pre, t_tot, tmp_pre = check_gpu_health(max_temp_c=args.max_temp)
            peak_vram = max(peak_vram, u_pre)
            peak_temp = max(peak_temp, tmp_pre)
            ip_w_log = float(acfg.get("ipadapter_weight", cls_cfg.get("ipadapter_weight", 0.88)))
            cn_log = float(acfg.get("controlnet_strength", acfg.get("openpose_strength", cls_cfg.get("controlnet_strength", 0.72))))
            print(
                f"[class_batch] [{cid}/{anim_name}_{idx:02d} ({pos_num}/{len(indexed_files)})] "
                f"seed={frame_seed} ip_w={ip_w_log} cn_str={cn_log} | "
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
            dm = compute_design_match_metrics(base_png, clean_out, cid)
            print(
                f"[class_batch] [{cid}/{anim_name}_{idx:02d}] DesignMatch vs base: "
                f"cos={dm['hist_cosine']:.3f} l1={dm['hist_l1']:.2f} dBkt={dm['bucket_mean_abs_diff_pp']:.1f}pp "
                f"H_body={dm['cand_body_h']}px ({dm['body_h_diff_vs_base_pct']:+.1f}%)",
                flush=True,
            )
            frame_metrics.append({
                "anim": anim_name, "index": idx, "frame_id": f"{anim_name}_{idx:02d}",
                "skipped_resume": False, "seed": frame_seed,
                "ipadapter_weight": float(acfg.get("ipadapter_weight", cls_cfg.get("ipadapter_weight", 0.88))),
                "ipadapter_end_at": float(acfg.get("ipadapter_end_at", cls_cfg.get("ipadapter_end_at", 0.92))),
                "ipadapter_weight_type": str(acfg.get("ipadapter_weight_type", cls_cfg.get("ipadapter_weight_type", "linear"))),
                "ipadapter_embeds_scaling": str(acfg.get("ipadapter_embeds_scaling", cls_cfg.get("ipadapter_embeds_scaling", "K+V"))),
                "openpose_strength": float(acfg.get("controlnet_strength", acfg.get("openpose_strength", cls_cfg.get("controlnet_strength", 0.72)))),
                "gen_sec": round(f_sec, 2),
                "vram_pre_mib": u_pre, "vram_post_mib": u_post,
                "temp_pre_c": round(tmp_pre, 1), "temp_post_c": round(tmp_post, 1),
                "raw_path": raw_out, "clean_path": clean_out,
                "design_match": dm, **m,
            })

            generated_count += 1
            if args.cooldown_every > 0 and generated_count % args.cooldown_every == 0:
                print(f"[class_batch] GPU cooldown: sleeping {args.cooldown_sec:.1f}s after {generated_count} frames...", flush=True)
                time.sleep(args.cooldown_sec)

    total_sec = time.perf_counter() - t0_batch
    metrics_out = args.metrics_out or os.path.join(REPO_ROOT, "captures", f"class_{cid}", f"{cid}_generation_metrics.json")
    os.makedirs(os.path.dirname(os.path.abspath(metrics_out)), exist_ok=True)

    gate_sheet_path = None
    if args.pilot_only and frame_metrics:
        gate_sheet_path = args.gate_sheet_out or os.path.join(os.path.dirname(os.path.abspath(metrics_out)), f"{cid}_design_gate_4panel.png")
        gate_entries = [(str(fm["frame_id"]), str(fm["clean_path"]), fm.get("design_match", {})) for fm in frame_metrics]
        save_design_gate_4panel(
            base_png,
            gate_entries,
            gate_sheet_path,
            f"Fronteris '{cid}' 1:1 Design Match Gate — base.png vs idle_00 / attack_1_02 / skill_q_02 (2x Nearest)",
        )

    summary = {
        "class_id": cid,
        "chroma_key_color": cls_cfg["chroma_key_color"],
        "chroma_key_name": chroma_name,
        "pilot_only": bool(args.pilot_only),
        "gate_sheet_path": gate_sheet_path,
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
