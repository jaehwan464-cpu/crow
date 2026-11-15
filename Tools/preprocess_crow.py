import importlib
import os
import subprocess
import sys
from collections import deque


def ensure_packages():
    for pkg, mod in [("pillow", "PIL"), ("numpy", "numpy")]:
        try:
            importlib.import_module(mod)
        except ImportError:
            subprocess.check_call([sys.executable, "-m", "pip", "install", pkg])


ensure_packages()

import numpy as np
from PIL import Image, ImageDraw


def fit_grid(edge_energy, step_range=(31.5, 33.5)):
    best = (0.0, 0.0, 32.0)
    length = len(edge_energy)
    for step in np.linspace(step_range[0], step_range[1], 401):
        for off in np.linspace(0.0, step, 100):
            idx = np.round(np.arange(off, length, step)).astype(int)
            idx = idx[(idx >= 0) & (idx < length)]
            score = float(edge_energy[idx].mean())
            if score > best[0]:
                best = (score, float(off), float(step))
    return best[1], best[2]


def extract_64x64_nearest(src_arr):
    """Snap the high-res pixel-art image onto a 64x64 grid using center point sampling (Nearest-Neighbor)."""
    h, w, _ = src_arr.shape
    gray = src_arr[:, :, :3].mean(axis=2)
    dx = np.abs(np.diff(gray, axis=1)).sum(axis=0)
    dy = np.abs(np.diff(gray, axis=0)).sum(axis=1)

    off_x, step_x = fit_grid(dx)
    off_y, step_y = fit_grid(dy)

    cx = [int(round(off_x + (k + 0.5) * step_x)) for k in range(64) if 0 <= round(off_x + (k + 0.5) * step_x) < w]
    cy = [int(round(off_y + (k + 0.5) * step_y)) for k in range(64) if 0 <= round(off_y + (k + 0.5) * step_y) < h]

    grid = np.zeros((64, 64, 4), dtype=np.uint8)
    grid[:, :] = src_arr[0, 0]

    # Offset by +1, +1 so the sprite sits cleanly framed at x=10..50, y=2..60
    max_y = min(len(cy), 63)
    max_x = min(len(cx), 63)
    for j in range(max_y):
        for i in range(max_x):
            grid[j + 1, i + 1] = src_arr[cy[j], cx[i]]
    return grid


def remove_background_and_watermark(grid):
    """Remove light-gray background, enclosed neutral pockets, and bottom-right watermark (Alpha = 0)."""
    out = grid.copy()
    rgb = out[:, :, :3].astype(np.int16)
    ch_max = rgb.max(axis=2)
    ch_min = rgb.min(axis=2)

    # Neutral light gray / off-white (background ~237-239, watermark ~247)
    # Bluish-white shirt pixels have ch_max - ch_min >= 15 (e.g. 216,227,236), so they are preserved.
    is_neutral_light = (ch_min >= 220) & ((ch_max - ch_min) <= 12)

    # 1. Flood fill from all borders for background + watermark
    visited = np.zeros((64, 64), dtype=bool)
    q = deque()
    for x in range(64):
        for y in (0, 63):
            if is_neutral_light[y, x] and not visited[y, x]:
                visited[y, x] = True
                q.append((x, y))
    for y in range(64):
        for x in (0, 63):
            if is_neutral_light[y, x] and not visited[y, x]:
                visited[y, x] = True
                q.append((x, y))

    while q:
        x, y = q.popleft()
        for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)):
            if 0 <= nx < 64 and 0 <= ny < 64 and not visited[ny, nx] and is_neutral_light[ny, nx]:
                visited[ny, nx] = True
                q.append((nx, ny))

    # 2. Also remove enclosed neutral light-gray background pockets (e.g. between arm and torso)
    bg_mask = visited | is_neutral_light

    # 3. Explicitly clear bottom-right watermark corner safety box
    bg_mask[52:, 52:] = True

    out[bg_mask] = [0, 0, 0, 0]
    return out


def split_and_inpaint_parts(clean):
    h, w, _ = clean.shape
    opaque = clean[:, :, 3] > 0

    def empty_canvas():
        return np.zeros((h, w, 4), dtype=np.uint8)

    # 1. Head: Exo head above the collar (y <= 11) + bottom chin/neck edge at (28..31, 12)
    head_mask = np.zeros((h, w), dtype=bool)
    head_mask[:12, :] = True
    head_mask[12, 28:32] = True
    head = empty_canvas()
    head[head_mask & opaque] = clean[head_mask & opaque]

    # 2. RightArm: camera-side right arm + white cuff + grey gloved hand
    rarm_mask = np.zeros((h, w), dtype=bool)
    rarm_ranges = {
        14: (20, 24),
        15: (19, 24),
        16: (18, 23),
        17: (18, 23),
        18: (18, 24),
        19: (18, 24),
        20: (17, 23),
        21: (17, 23),
        22: (17, 23),
        23: (16, 23),
        24: (16, 23),
        25: (16, 22),
        26: (16, 22),
        27: (16, 22),
        28: (16, 22),
        29: (16, 23),
        30: (16, 23),
        31: (16, 23),
        32: (16, 23),
        33: (16, 23),
        34: (17, 24),
        35: (17, 24),
        36: (18, 23),
        37: (21, 23),
    }
    for y, (x0, x1) in rarm_ranges.items():
        rarm_mask[y, x0:x1] = True
    right_arm = empty_canvas()
    right_arm[rarm_mask & opaque] = clean[rarm_mask & opaque]

    # 3. RightLeg: camera-side leg (left side in sprite)
    rleg_mask = np.zeros((h, w), dtype=bool)
    rleg_mask[37, 23:30] = True
    rleg_mask[38:40, 22:30] = True
    rleg_mask[40:, 18:29] = True
    right_leg = empty_canvas()
    right_leg[rleg_mask & opaque] = clean[rleg_mask & opaque]

    # 4. LeftLeg: far-side leg (right side in sprite)
    lleg_mask = np.zeros((h, w), dtype=bool)
    lleg_mask[37, 30:37] = True
    lleg_mask[38:, 29:44] = True
    left_leg = empty_canvas()
    left_leg[lleg_mask & opaque] = clean[lleg_mask & opaque]

    # 5. Torso_Katana: upper suit + left hip scabbard + front hilt + left hand + back scabbard
    torso_mask = opaque & (~(head_mask | rarm_mask | rleg_mask | lleg_mask))
    # Preserve the shirt collar / torso top row at y=12 (except chin/neck center or keep full collar socket)
    torso_mask[12, 25:35] = opaque[12, 25:35]

    torso = empty_canvas()
    torso[torso_mask] = clean[torso_mask]

    # Inpaint holes left on Torso_Katana after RightArm & RightLeg separation:
    # (a) Suit left shoulder/flank outline & fill (y=14..19, x=23)
    suit_outline = np.array([1, 1, 13, 255], dtype=np.uint8)
    suit_dark = np.array([15, 17, 30, 255], dtype=np.uint8)
    suit_mid = np.array([31, 35, 46, 255], dtype=np.uint8)

    torso[14, 23] = suit_outline
    torso[15, 23] = suit_outline
    torso[16, 23] = suit_dark
    torso[17, 23] = suit_dark
    torso[18, 23] = suit_dark
    torso[19, 23] = suit_dark

    # (b) Suit flank behind right gloved hand (y=35, x=23..24)
    torso[35, 23] = np.array([1, 0, 14, 255], dtype=np.uint8)
    torso[35, 24] = suit_mid

    # (c) Back katana scabbard behind right hand (2-3px gap at y=36..37, x=20..22)
    scabbard_outline = np.array([1, 0, 6, 255], dtype=np.uint8)
    scabbard_body_a = np.array([39, 43, 54, 255], dtype=np.uint8)
    scabbard_body_b = np.array([38, 42, 53, 255], dtype=np.uint8)

    torso[36, 20] = scabbard_outline
    torso[36, 21] = scabbard_outline
    torso[36, 22] = scabbard_outline
    torso[37, 20] = scabbard_body_a
    torso[37, 21] = scabbard_body_a
    torso[37, 22] = scabbard_body_b
    torso[37, 23] = np.array([1, 0, 13, 255], dtype=np.uint8)

    return {
        "Head.png": head,
        "Torso_Katana.png": torso,
        "RightArm.png": right_arm,
        "RightLeg.png": right_leg,
        "LeftLeg.png": left_leg,
    }


def make_preview(parts):
    """Render all 5 parts horizontally at 2x Nearest-Neighbor on a subtle checkerboard for easy inspection."""
    names = ["Head.png", "Torso_Katana.png", "RightArm.png", "RightLeg.png", "LeftLeg.png"]
    scale = 2
    tile = 64 * scale  # 128
    header = 24
    w = tile * len(names)
    h = tile + header

    # Subtle checkerboard background (dark/mid gray so both dark outlines & light cyan/shirt are clear)
    bg = np.zeros((h, w, 4), dtype=np.uint8)
    for y in range(h):
        for x in range(w):
            if y < header:
                bg[y, x] = [30, 34, 42, 255]
            else:
                cy = (y - header) // 8
                cx = x // 8
                if (cx + cy) % 2 == 0:
                    bg[y, x] = [52, 56, 66, 255]
                else:
                    bg[y, x] = [66, 71, 84, 255]

    canvas = Image.fromarray(bg, "RGBA")
    draw = ImageDraw.Draw(canvas)

    for idx, fname in enumerate(names):
        x_off = idx * tile
        part_img = Image.fromarray(parts[fname], "RGBA").resize((tile, tile), Image.NEAREST)
        canvas.alpha_composite(part_img, (x_off, header))
        label = fname.replace(".png", "")
        draw.text((x_off + 6, 5), label, fill=(220, 235, 255, 255))
        if idx > 0:
            draw.line([(x_off, 0), (x_off, h - 1)], fill=(110, 120, 140, 255), width=1)

    return canvas


def main():
    base_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    src_path = os.path.join(base_dir, "crow_base.png")
    if not os.path.exists(src_path):
        raise FileNotFoundError(f"Source sprite not found: {src_path}")

    src_im = Image.open(src_path).convert("RGBA")
    src_arr = np.array(src_im)

    grid = extract_64x64_nearest(src_arr)
    clean = remove_background_and_watermark(grid)

    clean_path = os.path.join(base_dir, "crow_clean_64.png")
    Image.fromarray(clean, "RGBA").save(clean_path)
    print(f"Saved: {clean_path}")

    parts = split_and_inpaint_parts(clean)
    for fname, arr in parts.items():
        out_path = os.path.join(base_dir, fname)
        Image.fromarray(arr, "RGBA").save(out_path)
        non_empty = int((arr[:, :, 3] > 0).sum())
        print(f"Saved: {out_path} ({non_empty} opaque pixels)")

    preview = make_preview(parts)
    preview_path = os.path.join(base_dir, "preview_parts_check.png")
    preview.save(preview_path)
    print(f"Saved: {preview_path}")


if __name__ == "__main__":
    main()
