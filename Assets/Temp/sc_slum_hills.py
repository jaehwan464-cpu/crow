# -*- coding: utf-8 -*-
"""128 PPU Undulating Slum Hill & Valley Terrain Generator (matches Ground_Sand.png style)."""
import os
import math
import time
import numpy as np
from PIL import Image

from slum_px import Cv, P, mat, paint_sand, noise, OUT


def build_hill_curve(W, H, y_func, seed, preview_name):
    cv = Cv(W, H)
    xs = np.arange(W, dtype=np.float32)
    ys_surf = np.array([y_func(x / W) for x in xs], dtype=np.float32)  # pixel Y from top

    surf_grid = ys_surf[None, :]
    earth = cv.Y >= surf_grid
    He = noise(H, W, 24, seed, octs=3) * 3.2 + noise(H, W, 8, seed + 1, octs=2) * 1.4
    dist_below = cv.Y - surf_grid
    curb = (dist_below >= 18.0) & (dist_below <= 54.0)
    top_sand = (dist_below >= 0.0) & (dist_below < 18.0)

    # Underground earth matching Ground_Sand
    mat(cv, earth, "sand_dark", seed, H=He, rust=0.0, alt="sand", cell=44,
        base=0.40, gain=1.8, bevel=0, outline=0.0)

    # Embedded rocks / pebbles
    rng = np.random.default_rng(seed + 7)
    pebble_mask = np.zeros((H, W), dtype=bool)
    for _ in range(int(W * H / 2600)):
        px = int(rng.integers(14, W - 14))
        py_top = int(ys_surf[px]) + 66
        if py_top >= H - 20:
            continue
        py = int(rng.integers(py_top, H - 14))
        rx = float(rng.uniform(7, 15))
        ry = float(rng.uniform(5, 9))
        pebble_mask |= (((cv.X - px) / rx) ** 2 + ((cv.Y - py) / ry) ** 2) <= 1.0
    mat(cv, pebble_mask & earth, "iron", seed + 11, rust=0.18, cell=18,
        base=0.40, gain=1.6, bevel=2, bevel_amp=1.8, outline=0.55, shadow=(1, 2, 0.35))

    # Top desert sand crust strip above stone curb
    paint_sand(cv, top_sand, seed + 21, y_of_x=ys_surf)

    # Cracked concrete curb slabs following the hill slope!
    Hc = noise(H, W, 18, seed + 31, octs=2) * 2.0
    for gx in range(32, W - 16, 64):
        Hc += cv.groove_x(gx, 1.4, 2.8) * curb
    Hc += np.exp(-((dist_below - 18.0) / 1.8) ** 2) * 3.0
    Hc -= np.exp(-((dist_below - 54.0) / 2.0) ** 2) * 3.0
    mat(cv, curb, "concrete", seed + 33, H=Hc, rust=0.28, cell=28,
        base=0.52, gain=1.85, bevel=2, bevel_amp=2.2, outline=0.65, shadow=(2, 3, 0.45))

    # Crisp outline pixel right along top walkable contour
    edge_px = (dist_below >= 0.0) & (dist_below < 2.2)
    cv.part(edge_px, None, P["sand_dark"], base=0.14, outline=0.0)

    cv.finish(0.30, outline=False)

    rgba = np.dstack([
        np.clip(cv.rgb, 0, 255).astype(np.uint8),
        (cv.a.astype(np.uint8) * 255)
    ])
    out_path = os.path.join(OUT, f"{preview_name}.png")
    img = Image.fromarray(rgba, "RGBA")
    img.save(out_path)
    return img


if __name__ == "__main__":
    t0 = time.time()
    specs = [
        ("Slum_Hill_Up2m", 1024, 768, lambda u: 320.0 - 256.0 * (0.5 - 0.5 * math.cos(math.pi * u)), 6101),
        ("Slum_Hill_Down2m", 1024, 768, lambda u: 64.0 + 256.0 * (0.5 - 0.5 * math.cos(math.pi * u)), 6201),
        ("Slum_Hill_Crest", 1536, 768, lambda u: 384.0 - 307.2 * (0.5 - 0.5 * math.cos(2.0 * math.pi * u)), 6301),
        ("Slum_Hill_Valley", 1536, 768, lambda u: 128.0 + 230.4 * (0.5 - 0.5 * math.cos(2.0 * math.pi * u)), 6401),
    ]
    for name, w, h, fn, seed in specs:
        t1 = time.time()
        img = build_hill_curve(w, h, fn, seed, name)
        print(f"{name} {img.size} {time.time() - t1:.2f}s")
    print(f"Total slum hills: {time.time() - t0:.2f}s")
