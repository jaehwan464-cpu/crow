# -*- coding: utf-8 -*-
"""128 PPU Slum Expansion Terrain & Gimmick Sprite Generator (matches SlumShowcase palette)."""
import os
import math
import time
import numpy as np
from PIL import Image

from slum_px import Cv, P, mat, paint_sand, noise, OUT


def save_cv(cv, name, finish_amt=0.30, outline=True):
    cv.finish(finish_amt, outline=outline)
    rgba = np.dstack([
        np.clip(cv.rgb, 0, 255).astype(np.uint8),
        (cv.a.astype(np.uint8) * 255)
    ])
    out_path = os.path.join(OUT, f"{name}.png")
    img = Image.fromarray(rgba, "RGBA")
    img.save(out_path)
    print(f"Saved {name}.png {img.size}")


def build_catwalk_deck():
    W, H = 1024, 192
    cv = Cv(W, H)
    # Top wood plank deck (y: 0..26)
    planks = (cv.Y >= 2) & (cv.Y <= 26) & (cv.X >= 4) & (cv.X <= W - 5)
    Hp = noise(H, W, (6, 48), 7101, octs=2) * 2.2
    for gx in range(32, W - 16, 64):
        Hp += cv.groove_x(gx, 1.5, 3.0)
    mat(cv, planks, "wood", 7102, H=Hp, rust=0.22, cell=28, base=0.50, gain=1.8, bevel=2, outline=0.7)

    # Steel I-beam upper & lower chords
    beam_top = (cv.Y >= 26) & (cv.Y <= 44) & (cv.X >= 8) & (cv.X <= W - 9)
    beam_bot = (cv.Y >= 122) & (cv.Y <= 140) & (cv.X >= 24) & (cv.X <= W - 25)
    truss = np.zeros((H, W), dtype=bool)
    for sx in range(32, W - 96, 128):
        # Vertical posts
        truss |= (np.abs(cv.X - sx) <= 7) & (cv.Y >= 44) & (cv.Y <= 122)
        truss |= (np.abs(cv.X - (sx + 64)) <= 6) & (cv.Y >= 44) & (cv.Y <= 122)
        # Diagonal X braces
        u = (cv.X - sx) / 64.0
        diag1 = (cv.X >= sx) & (cv.X <= sx + 64) & (np.abs(cv.Y - (44 + u * 78)) <= 5.5)
        diag2 = (cv.X >= sx + 64) & (cv.X <= sx + 128) & (np.abs(cv.Y - (122 - ((cv.X - (sx + 64)) / 64.0) * 78)) <= 5.5)
        truss |= diag1 | diag2

    mat(cv, truss, "iron", 7103, rust=0.45, cell=24, base=0.38, gain=1.7, bevel=2, outline=0.75)
    mat(cv, beam_top | beam_bot, "iron", 7104, rust=0.38, cell=28, base=0.46, gain=1.85, bevel=2, outline=0.8)
    save_cv(cv, "Slum_Catwalk_Deck")


def build_catwalk_pillar():
    W, H = 128, 768
    cv = Cv(W, H)
    left_col = (cv.X >= 22) & (cv.X <= 42) & (cv.Y >= 4) & (cv.Y <= H - 4)
    right_col = (cv.X >= 86) & (cv.X <= 106) & (cv.Y >= 4) & (cv.Y <= H - 4)
    braces = np.zeros((H, W), dtype=bool)
    for sy in range(16, H - 96, 96):
        braces |= (cv.Y >= sy) & (cv.Y <= sy + 12) & (cv.X >= 36) & (cv.X <= 92)
        u = (cv.Y - sy) / 96.0
        braces |= (cv.Y >= sy) & (cv.Y <= sy + 96) & (np.abs(cv.X - (36 + u * 54)) <= 5.0)
    mat(cv, braces, "iron", 7111, rust=0.50, cell=22, base=0.36, gain=1.6, bevel=2, outline=0.7)
    mat(cv, left_col | right_col, "iron", 7112, rust=0.42, cell=26, base=0.45, gain=1.8, bevel=2, outline=0.8)
    save_cv(cv, "Slum_Catwalk_Pillar")


def build_overpass_broken_deck():
    W, H = 768, 320
    cv = Cv(W, H)
    rng = np.random.default_rng(7201)
    # Jagged broken left and right concrete profile
    ys = np.arange(H, dtype=np.float32)
    jagged_l = 42.0 + np.sin(ys / 16.0) * 14.0 + np.cos(ys / 7.0) * 8.0
    jagged_r = (W - 42.0) - np.sin(ys / 15.0 + 1.2) * 14.0 - np.cos(ys / 6.5) * 8.0
    bot_profile = 148.0 + np.sin(np.arange(W) / 28.0) * 12.0 + np.cos(np.arange(W) / 11.0) * 6.0

    slab = (cv.Y >= 4) & (cv.Y <= bot_profile[None, :]) & (cv.X >= jagged_l[:, None]) & (cv.X <= jagged_r[:, None])
    top_asphalt = slab & (cv.Y <= 28)

    # Protruding bent rebar rods from broken left & right faces
    rebar = np.zeros((H, W), dtype=bool)
    for ry in [36, 68, 102, 128]:
        rebar |= (np.abs(cv.Y - ry) <= 3) & (cv.X >= 6) & (cv.X <= 64)
        rebar |= (np.abs(cv.Y - (ry + 6)) <= 3) & (cv.X >= W - 64) & (cv.X <= W - 6)
    mat(cv, rebar, "iron", 7202, rust=0.65, cell=16, base=0.42, gain=1.7, bevel=1, outline=0.8)

    Hc = noise(H, W, 24, 7203, octs=3) * 2.8
    for gx in range(96, W - 96, 112):
        Hc += cv.groove_x(gx, 1.8, 3.2) * slab
    mat(cv, slab, "concrete", 7204, H=Hc, rust=0.32, cell=32, base=0.52, gain=1.85, bevel=3, outline=0.75)
    mat(cv, top_asphalt, "rubber", 7205, rust=0.15, cell=24, base=0.44, gain=1.6, bevel=2, outline=0.6)

    # Caution stripe along girder side
    stripe_band = slab & (cv.Y >= 44) & (cv.Y <= 68) & (cv.X >= 84) & (cv.X <= W - 84)
    diag_yellow = (((cv.X + cv.Y) // 18) % 2 == 0) & stripe_band
    mat(cv, stripe_band, "rubber", 7206, base=0.32, gain=1.4, bevel=1, outline=0.4)
    mat(cv, diag_yellow, "cream", 7207, rust=0.35, base=0.56, gain=1.7, bevel=1, outline=0.4)
    save_cv(cv, "Slum_Overpass_BrokenDeck")


def build_overpass_pillar():
    W, H = 256, 896
    cv = Cv(W, H)
    cap = (cv.Y >= 4) & (cv.Y <= 76) & (cv.X >= 16) & (cv.X <= W - 17)
    shaft = (cv.Y >= 76) & (cv.Y <= H - 4) & (cv.X >= 44) & (cv.X <= W - 45)
    Hc = noise(H, W, 28, 7211, octs=3) * 2.6
    Hc += cv.groove_x(76, 2.0, 3.0) + cv.groove_x(W - 76, 2.0, 3.0)
    for gy in range(120, H - 60, 140):
        Hc += cv.groove_y(gy, 1.8, 3.0)
    mat(cv, cap | shaft, "concrete", 7212, H=Hc, rust=0.35, cell=32, base=0.48, gain=1.8, bevel=3, outline=0.75)
    save_cv(cv, "Slum_Overpass_Pillar")


def build_crumble_bridge(broken=False):
    W, H = 512, 160
    cv = Cv(W, H)
    if not broken:
        sheet = (cv.Y >= 6) & (cv.Y <= 34) & (cv.X >= 6) & (cv.X <= W - 7)
        # Corrugated tin ripples + heavy rust cracks
        Ht = np.sin(cv.X * (2.0 * math.pi / 24.0)) * 2.4 + noise(H, W, 16, 7301, octs=2) * 2.2
        mat(cv, sheet, "rust", 7302, H=Ht, rust=0.75, alt="iron", cell=20, base=0.46, gain=1.85, bevel=2, outline=0.75)
        # Supporting fragile wood battens underneath
        batten = (cv.Y >= 34) & (cv.Y <= 52) & ((np.abs(cv.X - 64) <= 24) | (np.abs(cv.X - (W - 64)) <= 24) | (np.abs(cv.X - W // 2) <= 18))
        mat(cv, batten, "wood", 7303, rust=0.4, cell=18, base=0.42, gain=1.6, bevel=2, outline=0.7)
        save_cv(cv, "Slum_Crumble_Intact")
    else:
        # Left & right collapsed tin flaps hanging downward, center open!
        flap_l = (cv.X >= 6) & (cv.X <= 124) & (cv.Y >= 8 + (cv.X - 6) * 0.55) & (cv.Y <= 34 + (cv.X - 6) * 0.65)
        flap_r = (cv.X >= W - 124) & (cv.X <= W - 7) & (cv.Y >= 8 + ((W - 7) - cv.X) * 0.55) & (cv.Y <= 34 + ((W - 7) - cv.X) * 0.65)
        Ht = noise(H, W, 16, 7305, octs=2) * 2.2
        mat(cv, flap_l | flap_r, "rust", 7306, H=Ht, rust=0.8, alt="iron", cell=18, base=0.44, gain=1.8, bevel=2, outline=0.75)
        save_cv(cv, "Slum_Crumble_Broken")


def build_breakable_floor(broken=False):
    W, H = 512, 160
    cv = Cv(W, H)
    frame_l = (cv.X >= 4) & (cv.X <= 48) & (cv.Y >= 4) & (cv.Y <= 44)
    frame_r = (cv.X >= W - 49) & (cv.X <= W - 5) & (cv.Y >= 4) & (cv.Y <= 44)
    mat(cv, frame_l | frame_r, "iron", 7401, rust=0.35, cell=18, base=0.46, gain=1.8, bevel=2, outline=0.8)

    if not broken:
        glass_hatch = (cv.X >= 48) & (cv.X <= W - 49) & (cv.Y >= 8) & (cv.Y <= 36)
        wood_bars = glass_hatch & (((cv.X // 48) % 2 == 0) | (cv.Y >= 26))
        mat(cv, glass_hatch, "glass", 7402, rust=0.2, cell=20, base=0.58, gain=1.9, bevel=2, outline=0.7)
        mat(cv, wood_bars, "wood", 7403, rust=0.3, cell=22, base=0.52, gain=1.8, bevel=2, outline=0.75)
        # Yellow caution chevrons on top rim so player knows to slash it
        caution = (cv.X >= 56) & (cv.X <= W - 57) & (cv.Y >= 4) & (cv.Y <= 12) & (((cv.X + cv.Y) // 14) % 2 == 0)
        mat(cv, caution, "cream", 7404, rust=0.2, base=0.62, gain=1.8, bevel=1, outline=0.5)
        save_cv(cv, "Slum_BreakFloor_Intact")
    else:
        shard_l = (cv.X >= 48) & (cv.X <= 112) & (cv.Y >= 10) & (cv.Y <= 38 + (cv.X - 48) * 0.4)
        shard_r = (cv.X >= W - 112) & (cv.X <= W - 49) & (cv.Y >= 10) & (cv.Y <= 38 + ((W - 49) - cv.X) * 0.4)
        mat(cv, shard_l | shard_r, "wood", 7405, rust=0.35, cell=18, base=0.48, gain=1.7, bevel=2, outline=0.75)
        save_cv(cv, "Slum_BreakFloor_Broken")


def build_buried_ruins():
    # 8.0m x 4.0m (1024 x 512) Bottom-Center pivot: sand-buried tilted slum structure with sand overflowing across roof
    W, H = 1024, 512
    cv = Cv(W, H)
    xs = np.arange(W, dtype=np.float32)
    u = xs / float(W)
    # Walkable sand-overflow contour from bottom-left (H-8) up over roof plateau (H-300 = +2.34m) and down to bottom-right (H-8)
    ys_top = np.zeros(W, dtype=np.float32)
    for i, x in enumerate(xs):
        if x < 256:
            t = x / 256.0
            ys_top[i] = (H - 12.0) - 288.0 * (0.5 - 0.5 * math.cos(math.pi * t))
        elif x <= 768:
            t = (x - 256.0) / 512.0
            ys_top[i] = (H - 300.0) - 24.0 * math.sin(math.pi * t)
        else:
            t = (x - 768.0) / 256.0
            ys_top[i] = (H - 300.0) + 288.0 * (0.5 - 0.5 * math.cos(math.pi * t))

    surf_grid = ys_top[None, :]
    mound = (cv.Y >= surf_grid) & (cv.Y <= H - 1)

    # Exposed buried shack walls & boarded window peeking through the middle under the sand crest
    shack_box = (cv.X >= 230) & (cv.X <= 794) & (cv.Y >= surf_grid + 28.0) & (cv.Y <= H - 18)
    Hw = np.sin((cv.X + cv.Y * 0.12) * (2.0 * math.pi / 22.0)) * 2.2 + noise(H, W, 20, 7501, octs=2) * 2.0
    mat(cv, mound, "sand_dark", 7502, rust=0.0, alt="sand", cell=36, base=0.46, gain=1.75, bevel=2, outline=0.0)
    mat(cv, shack_box, "rust", 7503, H=Hw, rust=0.65, alt="iron", cell=24, base=0.44, gain=1.85, bevel=2, outline=0.75)

    # Boarded broken window & steel lintel peeking out of sand
    win = (cv.X >= 360) & (cv.X <= 490) & (cv.Y >= H - 230) & (cv.Y <= H - 115) & shack_box
    door_top = (cv.X >= 560) & (cv.X <= 690) & (cv.Y >= H - 240) & (cv.Y <= H - 80) & shack_box
    mat(cv, win | door_top, "interior", 7504, base=0.22, gain=1.4, bevel=2, outline=0.7)
    planks = ((cv.Y >= H - 205) & (cv.Y <= H - 185) | (cv.Y >= H - 160) & (cv.Y <= H - 140)) & (win | door_top)
    mat(cv, planks, "wood", 7505, rust=0.35, cell=20, base=0.48, gain=1.7, bevel=2, outline=0.7)

    # Thick desert sand drift overflowing across the roof and burying the lower walls
    sand_drift = mound & ((cv.Y <= surf_grid + 44.0) | (cv.X < 260) | (cv.X > 764) | (cv.Y >= H - 58 + np.sin(cv.X / 35.0) * 18.0))
    paint_sand(cv, sand_drift, 7506, y_of_x=ys_top)
    save_cv(cv, "Slum_Buried_Ruins", outline=False)


def build_shaft_wall():
    W, H = 256, 1024
    cv = Cv(W, H)
    body = (cv.X >= 4) & (cv.X <= W - 5) & (cv.Y >= 0) & (cv.Y <= H - 1)
    Hc = noise(H, W, 28, 7601, octs=3) * 2.5
    for gy in range(64, H, 128):
        Hc += cv.groove_y(gy, 2.0, 3.2)
    mat(cv, body, "concrete", 7602, H=Hc, rust=0.38, cell=32, base=0.44, gain=1.8, bevel=2, outline=0.7)

    # Vertical steel wall-jump grip plates on both left and right edges
    grip = ((cv.X >= 6) & (cv.X <= 36)) | ((cv.X >= W - 37) & (cv.X <= W - 7))
    rungs = grip & ((cv.Y % 32) < 18)
    mat(cv, grip, "iron", 7603, rust=0.45, cell=20, base=0.42, gain=1.75, bevel=2, outline=0.75)
    mat(cv, rungs, "cream", 7604, rust=0.40, cell=16, base=0.52, gain=1.7, bevel=1, outline=0.5)
    save_cv(cv, "Slum_Shaft_Wall", outline=False)


if __name__ == "__main__":
    t0 = time.time()
    build_catwalk_deck()
    build_catwalk_pillar()
    build_overpass_broken_deck()
    build_overpass_pillar()
    build_crumble_bridge(broken=False)
    build_crumble_bridge(broken=True)
    build_breakable_floor(broken=False)
    build_breakable_floor(broken=True)
    build_buried_ruins()
    build_shaft_wall()
    print(f"Generated all 10 Slum expansion sprites in {time.time() - t0:.2f}s")
