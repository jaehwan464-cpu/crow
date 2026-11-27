# -*- coding: utf-8 -*-
"""
sc_boss_hangar.py - Katana ZERO Neo-Noir 128 PPU Boss Hangar & Cyberpunk Penthouse Command Office Generator.
Replaces the bright rusty brown palette with Katana ZERO's signature high-contrast chiaroscuro aesthetic:
  * Section A & B (Boss Hangar): Deep obsidian-indigo & gunmetal-slate bunker architecture (#06080E .. #283448),
    razor-sharp specular steel rim lighting, neon-cyan & crimson reactor conduits, and volumetric spotlight cones.
  * Section C (Factory Owner's Penthouse Office): Panoramic night-skyline window overlooking a neon cyberpunk city
    (magenta, cyan, and gold skyscraper lights + diagonal window-mullion light shafts), sleek dark mahogany & obsidian
    wainscoting, glowing noir desk spotlight, and CRT surveillance terminal wall.
"""
import os
import math
import numpy as np
from PIL import Image
from scipy import ndimage as ndi

from slum_px import (
    P, ramp, noise, smooth, tri, bayer, shift,
    m_poly, m_rect, m_rrect, m_ell, m_line, disk,
    add_blob, add_mask, rivet_row, Cv, mat, rust_mask, micro, blotch, corrugation
)

OUT_DIR = r"G:\project_crow\crow\Assets\Sprites\BossHangar"
os.makedirs(OUT_DIR, exist_ok=True)

# Katana ZERO Neo-Noir Palettes (Deep obsidian shadows, cold gunmetal steel, electric cyan, neon magenta/crimson, brushed gold)
P["kz_obsidian"] = ramp(["#040508", "#080b11", "#0e131d", "#151c2a", "#1e2738", "#29354a", "#384660"], 14)
P["kz_gunmetal"] = ramp(["#07090e", "#10151f", "#1b2332", "#283347", "#394860", "#4e607c", "#687e9c", "#8aa2c0"], 16)
P["kz_steel_hi"] = ramp(["#0c1017", "#18202e", "#283448", "#3c4c66", "#546888", "#7288aa", "#96aecf", "#bfd4f0"], 16)
P["kz_concrete"] = ramp(["#06070a", "#0d1016", "#161a23", "#212733", "#2e3646", "#3e485c", "#525e74", "#6a7890"], 16)
P["kz_hazard"]   = ramp(["#181004", "#362408", "#5e400e", "#8c6216", "#be8820", "#eab234", "#ffd25a", "#fff098"], 14)
P["kz_cyan"]     = ramp(["#03121a", "#072838", "#0d4862", "#157296", "#20a4d0", "#42d4ff", "#8ce8ff", "#d8f8ff"], 14)
P["kz_crimson"]  = ramp(["#140206", "#2e050e", "#520919", "#7e0e26", "#b01436", "#e41c48", "#ff4a6e", "#ffb0c0"], 14)
P["kz_magenta"]  = ramp(["#120316", "#280730", "#460d52", "#6c147c", "#981cad", "#c828e0", "#f058ff", "#ffb8ff"], 14)
P["kz_gold"]     = ramp(["#161004", "#302209", "#523a10", "#7a5818", "#a67a24", "#d29e34", "#f4c452", "#ffea94"], 14)
P["kz_mahogany"] = ramp(["#080405", "#14090b", "#241014", "#38181e", "#4e222a", "#682e38", "#843c48", "#a24e5c"], 14)
P["kz_carpet"]   = ramp(["#0c0205", "#1c050c", "#320915", "#4c0e20", "#6a142d", "#8c1c3c", "#b0284e", "#d43a64"], 14)
P["kz_nightsky"] = ramp(["#030408", "#070912", "#0c1020", "#131830", "#1c2244", "#282e5a", "#363c72"], 14)
P["kz_emerald"]  = ramp(["#03120c", "#07281a", "#0e4830", "#16704a", "#22a06c", "#38d494", "#78f4be", "#c8ffe4"], 14)

# Override legacy factory keys so any shared helper uses clean neo-noir tones instead of muddy brown rust
P["fac_steel"]  = P["kz_gunmetal"]
P["fac_dark"]   = P["kz_obsidian"]
P["fac_conc"]   = P["kz_concrete"]
P["fac_hazard"] = P["kz_hazard"]
P["fac_amber"]  = P["kz_gold"]
P["rust"]       = P["kz_obsidian"]


def save_cv(cv, name):
    path = os.path.join(OUT_DIR, name)
    img = Image.fromarray(cv.to_rgba(), "RGBA")
    img.save(path, "PNG")
    print(f"Saved: {name} ({img.width}x{img.height})")
    return img


def kz_hazard_bar(cv, x0, y0, x1, y1, period=24):
    m = m_rect(cv.w, cv.h, x0, y0, x1, y1)
    Hm = cv.zeros()
    add_mask(Hm, m, 3.0)
    stripe = (((cv.X + cv.Y) // period) % 2) == 0
    cv.part(m & stripe, Hm, P["kz_hazard"], base=0.58, gain=1.7, bevel=2, bevel_amp=1.6, outline=0.7)
    cv.part(m & ~stripe, Hm, P["kz_obsidian"], base=0.22, gain=1.4, bevel=2, bevel_amp=1.6, outline=0.7)


# ============================================================ 1. BossHangar_Bg_Wall (1024x1024 @ 128 PPU — Katana ZERO Bunker Wall)
def build_hangar_bg_wall(seed=9101):
    W, H = 1024, 1024
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y

    # Deep noir obsidian-indigo ribbed bunker wall (dark enough that Player_CROW and Boss pop with 100% contrast!)
    base_m = m_rect(W, H, 0, 0, W, H)
    rib = 0.5 + 0.5 * np.sin(2.0 * math.pi * X / 32.0)
    H_wall = rib * 1.2 + (noise(H, W, 64, seed, octs=3) - 0.5) * 1.8
    for sy in range(0, H, 256):
        H_wall += cv.groove_y(sy, 2.0, 4.0)
    for sx in range(0, W, 256):
        H_wall += cv.groove_x(sx, 1.8, 3.5)
    cv.part(base_m, H_wall, P["kz_obsidian"], base=0.26, gain=1.45, dither=0.65, outline=0.0)

    # Recessed diagonal structural X-braces inside dark bays
    lattice = np.zeros((H, W), bool)
    for bx in (0, 512):
        for by in (0, 512):
            lattice |= m_line(W, H, [(bx + 56, by + 56), (bx + 456, by + 456)], 16)
            lattice |= m_line(W, H, [(bx + 456, by + 56), (bx + 56, by + 456)], 16)
    Hl = cv.zeros()
    add_mask(Hl, lattice, 3.0)
    cv.part(lattice, Hl, P["kz_obsidian"], base=0.36, gain=1.6, bevel=3, bevel_amp=2.0, outline=0.6, shadow=(4, 4, 0.5))

    # Horizontal dark gunmetal girders at y=0, 512 with subtle neon-cyan & crimson conduit lines
    for gy in (0, 512):
        gir = m_rect(W, H, 0, gy, W, gy + 48)
        Hg = cv.zeros()
        add_mask(Hg, gir, 4.0)
        Hg += cv.groove_y(gy + 14, 1.4, 2.8) + cv.groove_y(gy + 34, 1.4, 2.8)
        rivet_row(Hg, range(24, W, 48), gy + 8, 2.0, 2.0)
        rivet_row(Hg, range(24, W, 48), gy + 40, 2.0, 2.0)
        cv.part(gir, Hg, P["kz_gunmetal"], base=0.38, gain=1.75, bevel=3, bevel_amp=2.4, outline=0.7, shadow=(0, 6, 0.6))
        # Neon cyan data strip embedded in girder
        strip = m_rect(W, H, 0, gy + 22, W, gy + 26)
        cv.part(strip, None, P["kz_cyan"], base=0.62, outline=0.0)

    # Vertical riveted gunmetal columns at x=0, 512
    for cx in (0, 512):
        col = m_rect(W, H, cx, 0, cx + 60, H)
        Hc = cv.zeros()
        add_mask(Hc, col, 4.5)
        Hc += cv.groove_x(cx + 14, 1.4, 2.8) + cv.groove_x(cx + 46, 1.4, 2.8)
        for ry in range(32, H, 64):
            add_blob(Hc, cx + 8, ry, 2.0, 2.2)
            add_blob(Hc, cx + 52, ry, 2.0, 2.2)
        cv.part(col, Hc, P["kz_gunmetal"], base=0.40, gain=1.8, bevel=3, bevel_amp=2.6, outline=0.75, shadow=(6, 4, 0.6))

    save_cv(cv, "BossHangar_Bg_Wall.png")


# ============================================================ 2. BossHangar_Floor_Deck (1024x512 @ 128 PPU — High-Contrast Noir Floor)
def build_hangar_floor_deck(seed=9201):
    W, H = 1024, 512
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    fbm = noise(H, W, 96, seed, octs=4)
    fine = noise(H, W, 16, seed + 1, octs=3)

    # Deep obsidian foundation under-slab (y=64..H)
    sub_h = (fbm - 0.5) * 3.2 + (fine - 0.5) * 1.6
    for gx in range(128, W, 256):
        sub_h += cv.groove_x(gx, 1.5, 3.0)
    for gy in (160, 288, 416):
        sub_h += cv.groove_y(gy, 1.4, 2.8)
    cv.part(m_rect(W, H, 0, 0, W, H), sub_h, P["kz_obsidian"], base=0.28, gain=1.5, dither=0.65)

    # Top walkable heavy armored gunmetal deck plate (y=0..36) with bright top rim highlight for instant gameplay readability!
    deck = m_rect(W, H, 0, 0, W, 36)
    Hd = np.clip((8.0 - Y) * 0.6, 0.0, 4.0) + (fine - 0.5) * 1.4
    for jx in range(64, W, 128):
        Hd += cv.groove_x(jx, 1.4, 3.4)
    rivet_row(Hd, range(16, W, 32), 10, 1.8, 2.0)
    rivet_row(Hd, range(16, W, 32), 26, 1.8, 2.0)
    cv.part(deck, Hd, P["kz_steel_hi"], base=0.52, gain=1.9, bevel=3, bevel_amp=2.4, outline=0.75, shadow=(0, 6, 0.65))

    # Crisp neon-cyan & hazard stripe trim below walkable plate (y=36..54)
    kz_hazard_bar(cv, 0, 38, W, 52, period=28)

    # Recessed glass-covered neon power conduit trench (y=56..86)
    trench = m_rect(W, H, 0, 56, W, 86)
    cv.part(trench, None, P["kz_obsidian"], base=0.14, outline=0.7)
    cv.part(m_rect(W, H, 0, 64, W, 70), None, P["kz_cyan"], base=0.82, outline=0.0)
    cv.part(m_rect(W, H, 0, 74, W, 78), None, P["kz_crimson"], base=0.72, outline=0.0)
    ribs = np.zeros((H, W), bool)
    for gx in range(0, W, 48):
        ribs |= m_rect(W, H, gx, 56, gx + 10, 86)
    cv.part(ribs, None, P["kz_gunmetal"], base=0.45, bevel=2, outline=0.7)

    save_cv(cv, "BossHangar_Floor_Deck.png")


# ============================================================ 3. BossHangar_Catwalk_Deck & Gantry_CraneDeck (Clean Noir Steel)
def build_hangar_catwalks(seed=9301):
    W, H = 512, 192
    cv = Cv(W, H)
    DECK_Y = 92

    # Sleek dark gunmetal handrail posts & twin rails (no muddy brown rust!)
    for rx in range(0, W, 128):
        post = m_rect(W, H, rx, 12, rx + 10, DECK_Y)
        cv.part(post, None, P["kz_gunmetal"], base=0.42, bevel=2, outline=0.7)
    for ry in (12, 50):
        rail = m_rect(W, H, 0, ry, W, ry + 8)
        Hr = cv.zeros(); add_mask(Hr, rail, 2.5)
        cv.part(rail, Hr, P["kz_steel_hi"], base=0.52, bevel=2, outline=0.7, shadow=(0, 3, 0.45))

    # Under-deck dark steel cross-brace truss
    truss = m_rect(W, H, 0, DECK_Y + 26, W, DECK_Y + 36) | m_rect(W, H, 0, DECK_Y + 80, W, DECK_Y + 90)
    for x in range(0, W, 128):
        truss |= m_line(W, H, [(x, DECK_Y + 26), (x + 64, DECK_Y + 84)], 7)
        truss |= m_line(W, H, [(x + 64, DECK_Y + 84), (x + 128, DECK_Y + 26)], 7)
    cv.part(truss, None, P["kz_obsidian"], base=0.38, bevel=2, outline=0.7)

    # Walkable high-contrast top grating deck + neon cyan/hazard strip
    deck = m_rect(W, H, 0, DECK_Y, W, DECK_Y + 26)
    Hd = cv.zeros(); add_mask(Hd, deck, 4.0)
    for gx in range(8, W, 16):
        Hd += cv.groove_x(gx, 0.8, 1.8) * (cv.Y < DECK_Y + 12)
    cv.part(deck, Hd, P["kz_steel_hi"], base=0.58, gain=1.9, bevel=3, bevel_amp=2.5, outline=0.8, shadow=(0, 4, 0.55))
    kz_hazard_bar(cv, 0, DECK_Y + 14, W, DECK_Y + 24, period=24)
    cv.finish(0.25, outline=False)
    save_cv(cv, "BossHangar_Catwalk_Deck.png")

    # 2) 4F Gantry Shuttle Crane Deck (512x192 @ 128 PPU)
    cr = Cv(W, H)
    CDECK_Y = 76
    chains = np.zeros((H, W), bool)
    for cx in (96, 256, 416):
        for cy in range(0, CDECK_Y, 18):
            chains |= m_rrect(W, H, cx - 6, cy, cx + 6, cy + 14, 3) & ~m_rect(W, H, cx - 2, cy + 4, cx + 2, cy + 10)
    cr.part(chains, None, P["kz_gunmetal"], base=0.46, bevel=2, outline=0.75)

    cdeck = m_rect(W, H, 0, CDECK_Y, W, CDECK_Y + 22)
    Hcd = cr.zeros(); add_mask(Hcd, cdeck, 4.0)
    cr.part(cdeck, Hcd, P["kz_steel_hi"], base=0.60, gain=1.9, bevel=3, outline=0.8)

    cbody = m_rrect(W, H, 6, CDECK_Y + 22, W - 6, CDECK_Y + 60, 6)
    cr.part(cbody, None, P["kz_obsidian"], base=0.36, bevel=3, outline=0.8)
    kz_hazard_bar(cr, 16, CDECK_Y + 28, W - 16, CDECK_Y + 52, period=24)
    cr.part(m_rect(W, H, 20, CDECK_Y + 54, W - 20, CDECK_Y + 58), None, P["kz_cyan"], base=0.85, outline=0.0)

    for wx in (96, 256, 416):
        wheel = m_ell(W, H, wx, CDECK_Y + 80, 22, 22)
        hub = m_ell(W, H, wx, CDECK_Y + 80, 8, 8)
        cr.part(wheel, None, P["kz_gunmetal"], base=0.48, bevel=3, outline=0.8)
        cr.part(hub, None, P["kz_cyan"], base=0.82, outline=0.6)

    cr.finish(0.25, outline=False)
    save_cv(cr, "BossHangar_Gantry_CraneDeck.png")


# ============================================================ 4. Unfinished Mech Pod & Red Eye Overlay (Sleek Gunmetal & Neon)
def build_unfinished_mech_pod(seed=9401):
    W, H = 384, 512
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    cx = W // 2

    chains = np.zeros((H, W), bool)
    for chx in (cx - 44, cx + 44):
        for cy in range(0, 104, 18):
            chains |= m_rrect(W, H, chx - 6, cy, chx + 6, cy + 14, 3) & ~m_rect(W, H, chx - 2, cy + 4, chx + 2, cy + 10)
    cv.part(chains, None, P["kz_gunmetal"], base=0.44, bevel=2, outline=0.75)

    spreader = m_rrect(W, H, cx - 72, 92, cx + 72, 126, 6)
    cv.part(spreader, None, P["kz_gunmetal"], base=0.48, bevel=3, outline=0.8)
    kz_hazard_bar(cv, cx - 58, 100, cx + 58, 118, period=20)

    shoulders = m_rrect(W, H, cx - 154, 184, cx - 98, 296, 8) | m_rrect(W, H, cx + 98, 184, cx + 154, 296, 8)
    Hsh = cv.zeros(); add_mask(Hsh, shoulders, 5.0)
    cv.part(shoulders, Hsh, P["kz_obsidian"], base=0.38, gain=1.8, bevel=4, outline=0.8)

    cy = 246
    r = 122.0
    sphere = m_ell(W, H, cx, cy, r, r)
    dist_sq = ((X - cx) / r) ** 2 + ((Y - cy) / r) ** 2
    Hs = np.sqrt(np.maximum(0.0, 1.0 - dist_sq)) * 14.0
    Hs += cv.groove_x(cx, 1.8, 3.8) * sphere
    Hs += cv.groove_y(cy - 42, 1.6, 3.4) * sphere
    Hs += cv.groove_y(cy + 44, 1.6, 3.4) * sphere
    rivet_row(Hs, range(cx - 88, cx + 92, 22), cy - 52, 2.0, 2.2)
    rivet_row(Hs, range(cx - 88, cx + 92, 22), cy + 54, 2.0, 2.2)
    cv.part(sphere, Hs, P["kz_gunmetal"], base=0.46, gain=1.95, bevel=4, bevel_amp=3.0, outline=0.85, shadow=(4, 5, 0.55))

    cavity = m_rrect(W, H, cx - 78, 292, cx + 78, 396, 8)
    cv.part(cavity, None, P["kz_obsidian"], base=0.14, bevel=2, outline=0.8)
    ribs = np.zeros((H, W), bool)
    for rx in range(cx - 60, cx + 68, 24):
        ribs |= m_rect(W, H, rx - 5, 298, rx + 5, 388)
    cv.part(ribs, None, P["kz_steel_hi"], base=0.48, gain=1.85, bevel=2, outline=0.75)

    for hx, dx, pal in ((cx - 52, -18, "kz_obsidian"), (cx - 18, -6, "kz_crimson"), (cx + 18, 8, "kz_cyan"), (cx + 52, 20, "kz_obsidian")):
        hose = m_line(W, H, [(hx, 394), (hx + dx // 2, 444), (hx + dx, 488)], 6)
        cv.part(hose, None, P[pal], base=0.44, bevel=2, outline=0.75)

    visor_frame = m_rrect(W, H, cx - 78, 202, cx + 78, 256, 6)
    visor_slit = m_rrect(W, H, cx - 68, 210, cx + 68, 248, 4)
    cv.part(visor_frame, None, P["kz_obsidian"], base=0.32, bevel=3, outline=0.8)
    cv.part(visor_slit, None, P["kz_obsidian"], base=0.08, outline=0.6)
    lens_off = m_ell(W, H, cx, 229, 18, 16)
    cv.part(lens_off, None, P["kz_gunmetal"], base=0.26, bevel=2, outline=0.65)

    cv.finish(0.25)
    save_cv(cv, "BossHangar_UnfinishedPod.png")

    # Separate Red Visor Eye Overlay
    eye = Cv(W, H)
    ey_cy = 229.0
    dist = np.sqrt(((X - cx) * 0.72) ** 2 + (Y - ey_cy) ** 2)
    halo = np.clip(1.0 - dist / 76.0, 0.0, 1.0) ** 1.6
    halo_m = (halo > 0.04) & (eye.bay < halo * 0.85)
    eye.rgb[halo_m] = P["kz_crimson"][9]
    eye.a |= halo_m

    slit_glow = m_rrect(W, H, cx - 64, 220, cx + 64, 238, 3)
    eye.part(slit_glow, None, P["kz_crimson"], base=0.82, outline=0.0)
    eye.part(m_ell(W, H, cx, ey_cy, 22, 18), None, P["kz_crimson"], base=0.90, outline=0.0)
    eye.part(m_ell(W, H, cx, ey_cy, 11, 9), None, P["kz_crimson"], base=0.99, outline=0.0)
    save_cv(eye, "BossHangar_PodEye_Red.png")


# ============================================================ 5. Ceiling Robotic Arm & Central Dock & Observation Booth (Noir Gunmetal)
def build_hangar_machinery(seed=9501):
    # 1) Ceiling Robotic Arm (384x384 @ 128 PPU)
    W, H = 384, 384
    cv = Cv(W, H)
    cx = W // 2
    ped = m_rrect(W, H, cx - 58, 0, cx + 58, 62, 8)
    cv.part(ped, None, P["kz_obsidian"], base=0.40, bevel=4, outline=0.8)
    kz_hazard_bar(cv, cx - 48, 34, cx + 48, 52, period=18)

    arm1 = m_line(W, H, [(cx, 56), (cx + 46, 184)], 38)
    arm2 = m_line(W, H, [(cx + 46, 184), (cx - 24, 304)], 26)
    wrist = m_line(W, H, [(cx - 24, 304), (cx - 18, 356)], 15)
    for seg_m in (arm1, arm2):
        Hs = cv.zeros(); add_mask(Hs, seg_m, 5.5, 2.0)
        cv.part(seg_m, Hs, P["kz_hazard"], base=0.58, gain=1.85, bevel=4, outline=0.8)
    cv.part(wrist, None, P["kz_steel_hi"], base=0.52, bevel=3, outline=0.8)

    for jx, jy, jr in ((cx, 58, 24), (cx + 46, 184, 26), (cx - 24, 304, 18)):
        jm = m_ell(W, H, jx, jy, jr, jr)
        Hj = np.clip(1.0 - np.sqrt((cv.X - jx) ** 2 + (cv.Y - jy) ** 2) / jr, 0.0, 1.0) * 6.5
        cv.part(jm, Hj, P["kz_gunmetal"], base=0.48, outline=0.8)

    cv.part(m_ell(W, H, cx - 18, 366, 10, 10), None, P["kz_cyan"], base=0.95, outline=0.0)
    cv.finish(0.25)
    save_cv(cv, "BossHangar_RoboticArm.png")

    # 2) Central Prototype Release Dock (768x640 @ 128 PPU)
    dw, dh = 768, 640
    dcv = Cv(dw, dh)
    dcx = dw // 2
    arch = (
        m_rect(dw, dh, 56, 72, 144, dh - 56)
        | m_rect(dw, dh, dw - 144, 72, dw - 56, dh - 56)
        | m_rrect(dw, dh, 36, 20, dw - 36, 112, 10)
    )
    Ha = dcv.zeros(); add_mask(Ha, arch, 7.0, 1.8)
    dcv.part(arch, Ha, P["kz_gunmetal"], base=0.42, gain=1.9, bevel=5, outline=0.85, shadow=(5, 5, 0.6))
    kz_hazard_bar(dcv, 52, 82, dw - 52, 104, period=26)

    cy = 340
    ring_out = m_ell(dw, dh, dcx, cy, 210, 210)
    ring_mid = m_ell(dw, dh, dcx, cy, 168, 168)
    ring_in = m_ell(dw, dh, dcx, cy, 136, 136)
    Hr = dcv.zeros(); add_mask(Hr, ring_out & ~ring_mid, 6.0)
    dcv.part(ring_out & ~ring_mid, Hr, P["kz_obsidian"], base=0.38, gain=1.85, bevel=4, outline=0.8)
    dcv.part(ring_mid & ~ring_in, None, P["kz_cyan"], base=0.68, outline=0.65)
    dcv.part(ring_in, None, P["kz_obsidian"], base=0.10, outline=0.65)

    spokes = np.zeros((dh, dw), bool)
    for ang in np.linspace(0, 2 * math.pi, 9)[:-1]:
        spokes |= m_line(dw, dh, [(dcx, cy), (dcx + math.cos(ang) * 165, cy + math.sin(ang) * 165)], 10)
    dcv.part(spokes & ring_mid, None, P["kz_gunmetal"], base=0.40, bevel=2, outline=0.7)

    ped2 = m_rrect(dw, dh, 20, dh - 64, dw - 20, dh - 4, 8)
    Hp2 = dcv.zeros(); add_mask(Hp2, ped2, 6.0)
    dcv.part(ped2, Hp2, P["kz_gunmetal"], base=0.46, gain=1.9, bevel=4, outline=0.85)
    kz_hazard_bar(dcv, 36, dh - 44, dw - 36, dh - 22, period=28)
    dcv.finish(0.25)
    save_cv(dcv, "BossHangar_CentralDock.png")

    # 3) Hydraulic Release Clamp (192x384 @ 128 PPU)
    cw, ch = 192, 384
    ccv = Cv(cw, ch)
    spine = m_rrect(cw, ch, 12, 16, 92, ch - 16, 8)
    Hsp = ccv.zeros(); add_mask(Hsp, spine, 5.5)
    ccv.part(spine, Hsp, P["kz_gunmetal"], base=0.44, gain=1.85, bevel=4, outline=0.8)
    for jy in (44, 166, 288):
        jaw = m_rrect(cw, ch, 78, jy, cw - 12, jy + 54, 6)
        Hj = ccv.zeros(); add_mask(Hj, jaw, 4.5)
        ccv.part(jaw, Hj, P["kz_hazard"], base=0.58, gain=1.85, bevel=3, outline=0.8)
        ccv.part(m_rect(cw, ch, cw - 30, jy + 10, cw - 14, jy + 44), None, P["kz_cyan"], base=0.88, outline=0.65)
    ccv.finish(0.25)
    save_cv(ccv, "BossHangar_DockClamp.png")

    # 4) Upper Command Observation Booth (640x448 @ 128 PPU — Sleek Dark Bunker Window)
    ow, oh = 640, 448
    for cracked in (False, True):
        ocv = Cv(ow, oh)
        under_brace = m_poly(ow, oh, [(88, 388), (552, 388), (488, 442), (152, 442)])
        cabin = m_rrect(ow, oh, 44, 56, 596, 392, 8)
        roof_cap = m_rect(ow, oh, 30, 38, 610, 64)
        Hc = corrugation(ocv, 28, 14, 1.2); add_mask(Hc, cabin, 5.0)
        ocv.part(under_brace, None, P["kz_obsidian"], base=0.34, bevel=3, outline=0.8)
        ocv.part(cabin, Hc, P["kz_gunmetal"], base=0.42, gain=1.85, bevel=4, outline=0.85, shadow=(4, 5, 0.55))
        ocv.part(roof_cap, None, P["kz_obsidian"], base=0.38, bevel=3, outline=0.85)
        kz_hazard_bar(ocv, 60, 362, 580, 380, period=24)

        for i, wx in enumerate((76, 248, 420)):
            frame = m_rrect(ow, oh, wx - 6, 88, wx + 150, 294, 4)
            wbox = m_rect(ow, oh, wx, 94, wx + 138, 288)
            ocv.part(frame, None, P["kz_obsidian"], base=0.32, bevel=2, outline=0.8)
            ocv.part(wbox, None, P["kz_obsidian"], base=0.10, bevel=2, outline=0.75)

            mon = m_rrect(ow, oh, wx + 14, 106, wx + 124, 152, 3)
            pal_m = P["kz_crimson"] if cracked else P["kz_cyan"]
            ocv.part(mon, None, pal_m, base=0.58, outline=0.5)
            trace = mon & ((ocv.Y == 128 + (np.sin(ocv.X / 7.0) * 10.0).astype(int)) | ((ocv.X % 22) == 0))
            ocv.part(trace, None, pal_m, base=0.92, outline=0.0)

            if not cracked:
                refl = wbox & (
                    (np.abs((ocv.X - wx) + (ocv.Y - 120) * 0.65 - 70) < 10)
                    | (np.abs((ocv.X - wx) + (ocv.Y - 120) * 0.65 - 92) < 5)
                )
                ocv.part(refl, None, P["kz_cyan"], base=0.65, outline=0.0)
            else:
                shards = wbox & (
                    (ocv.Y <= 126 + np.sin(ocv.X / 8.0) * 20.0)
                    | (ocv.Y >= 256 - np.cos(ocv.X / 7.5) * 22.0)
                    | (ocv.X <= wx + 24 + np.sin(ocv.Y / 9.0) * 14.0)
                    | (ocv.X >= wx + 114 - np.cos(ocv.Y / 8.5) * 14.0)
                )
                ocv.part(shards, None, P["kz_steel_hi"], base=0.58, bevel=2, outline=0.8)
                ccx, ccy = wx + 69, 196
                cracks = np.zeros((oh, ow), bool)
                for ang in (0.2, 0.85, 1.5, 2.2, 2.9, 3.6, 4.3, 5.1, 5.8):
                    cracks |= m_line(ow, oh, [(ccx, ccy), (ccx + math.cos(ang) * 68, ccy + math.sin(ang) * 68)], 2)
                ocv.part(cracks & wbox, None, P["kz_cyan"], base=0.90, outline=0.0)

        ocv.finish(0.25)
        save_cv(ocv, "BossHangar_ObsBooth_Cracked.png" if cracked else "BossHangar_ObsBooth_Intact.png")


# ============================================================ 6. Section C — Katana ZERO Neo-Noir Penthouse Office (128 PPU)
def build_katana_zero_penthouse_office(seed=9801):
    """
    Rebuilds the Factory Owner's office into a Katana ZERO Neo-Noir Syndicate Penthouse (inspired by Al-Qasim's office & Leon's bunker):
      * Floor-to-ceiling panoramic night window overlooking a rainy neon cyberpunk city skyline (glowing magenta, cyan, and gold towers)
      * Tall dark architectural window mullions casting diagonal moonlight/neon light beams across the room
      * Sleek dark obsidian & deep mahogany lower wainscoting with neon magenta/gold trim lines
      * Dramatic overhead noir spotlight cone pooling onto the executive desk & kneeling Factory Owner
    """
    W, H = 1024, 1152
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y

    win_top = 84
    win_bot = H - 248  # Panoramic window spans y = 84 .. 904 (6.4m tall floor-to-ceiling glass!)

    # 1. Night Sky & Cyberpunk City Skyline inside Window Area
    t_sky = np.clip((Y - win_top) / float(win_bot - win_top), 0.0, 1.0)
    n_smog = noise(H, W, 128, seed, octs=3)
    sky_v = np.clip(0.18 + 0.55 * t_sky + (n_smog - 0.5) * 0.18, 0.05, 0.92)
    idx_sky = np.clip(np.floor(sky_v * (len(P["kz_nightsky"]) - 1) + (cv.bay - 0.5) * 0.75 + 0.5), 0, len(P["kz_nightsky"]) - 1).astype(int)
    cv.rgb = P["kz_nightsky"][idx_sky]
    cv.a[:] = True

    # Distant Neon Horizon Smog Glow (Magenta & Cyan cyberpunk city haze near y = win_bot - 160)
    haze_m = np.exp(-((Y - (win_bot - 140.0)) / 180.0) ** 2)
    magenta_haze = np.array([148, 28, 112], np.float32)
    cyan_haze = np.array([24, 118, 164], np.float32)
    mix_x = 0.5 + 0.5 * np.sin(2.0 * math.pi * X / float(W))
    city_haze = magenta_haze[None, None, :] * mix_x[..., None] + cyan_haze[None, None, :] * (1.0 - mix_x[..., None])
    cv.rgb = cv.rgb * (1.0 - 0.38 * haze_m[..., None]) + city_haze * (0.38 * haze_m[..., None])

    # Cyberpunk Skyscraper Silhouettes + Illuminated Window Grids + Neon Roof Signs
    towers = [
        (36, 132, 260, "kz_cyan"),
        (156, 248, 340, "kz_magenta"),
        (238, 356, 210, "kz_gold"),
        (348, 468, 310, "kz_cyan"),
        (482, 604, 240, "kz_magenta"),
        (596, 718, 360, "kz_cyan"),
        (710, 846, 195, "kz_crimson"),
        (838, 988, 290, "kz_gold"),
    ]
    for tx0, tx1, ty0, neon_pal in towers:
        t_mask = m_rect(W, H, tx0, ty0, tx1, win_bot)
        cv.part(t_mask, None, P["kz_obsidian"], base=0.14, outline=0.0)
        # Rim light along building edges
        cv.part(m_rect(W, H, tx0, ty0, tx0 + 3, win_bot), None, P[neon_pal], base=0.55, outline=0.0)
        cv.part(m_rect(W, H, tx0, ty0, tx1, ty0 + 4), None, P[neon_pal], base=0.72, outline=0.0)

        # Lit skyscraper office window grid (dithered pixel clusters)
        rng = np.random.default_rng(seed + tx0)
        for wy in range(ty0 + 20, win_bot - 24, 18):
            for wx in range(tx0 + 10, tx1 - 12, 14):
                if rng.random() < 0.42:
                    w_col = P[neon_pal][10] if rng.random() < 0.65 else P["kz_gold"][10]
                    w_m = m_rect(W, H, wx, wy, wx + 7, wy + 9)
                    cv.rgb[w_m] = w_col

    # Diagonal Rain Streaks on the exterior glass
    rain = (((X + Y * 2) % 37) == 0) & (noise(H, W, 12, seed + 55) > 0.72) & (Y > win_top) & (Y < win_bot)
    cv.rgb[rain] = np.minimum(255.0, cv.rgb[rain] + 42.0)

    # 2. Diagonal Volumetric Window Light Shafts (Katana ZERO signature noir window blinds / mullion rays!)
    ray_field = np.zeros((H, W), np.float32)
    for wx_center in (128, 384, 640, 896):
        cx_ray = wx_center + (Y - win_top) * 0.32
        ray = (
            np.clip(1.0 - np.abs(X - cx_ray) / 96.0, 0.0, 1.0)
            * np.clip((Y - win_top) / 140.0, 0.0, 1.0)
            * np.clip(1.0 - (Y - win_top) / 980.0, 0.0, 1.0)
        )
        # Venetian blind horizontal shadow bars across the upper window rays
        blinds = 0.65 + 0.35 * ((Y // 16) % 2)
        ray_field = np.maximum(ray_field, ray * blinds)

    ray_col = np.array([110, 165, 220], np.float32)
    ray_alpha = np.clip(ray_field * 0.22, 0.0, 0.25)
    cv.rgb = cv.rgb * (1.0 - ray_alpha[..., None]) + ray_col * ray_alpha[..., None]

    # 3. Tall Dark Architectural Window Mullions & Top Penthouse Soffit Header
    soffit = m_rect(W, H, 0, 0, W, win_top)
    Hs = cv.zeros(); add_mask(Hs, soffit, 5.0)
    cv.part(soffit, Hs, P["kz_obsidian"], base=0.28, gain=1.6, bevel=3, outline=0.8)
    # Recessed neon magenta/crimson cove light strip under ceiling soffit!
    cv.part(m_rect(W, H, 0, win_top - 8, W, win_top - 2), None, P["kz_crimson"], base=0.82, outline=0.0)

    # Vertical & Horizontal Window Mullion Frames (every 256px)
    mullions = m_rect(W, H, 0, 360, W, 376) | m_rect(W, H, 0, 640, W, 656)
    for mx in range(0, W, 256):
        mullions |= m_rect(W, H, mx, win_top, mx + 28, win_bot)
        if mx > 0:
            mullions |= m_rect(W, H, mx - 14, win_top, mx + 14, win_bot)
    Hm = cv.zeros(); add_mask(Hm, mullions, 4.5)
    cv.part(mullions, Hm, P["kz_obsidian"], base=0.30, gain=1.7, bevel=3, outline=0.85, shadow=(6, 4, 0.6))

    # 4. Lower Sleek Neo-Noir Mahogany & Obsidian Wainscoting (y = win_bot .. H)
    wain = m_rect(W, H, 0, win_bot, W, H)
    Hw = cv.zeros(); add_mask(Hw, wain, 4.5)
    cv.part(wain, Hw, P["kz_obsidian"], base=0.24, gain=1.6, bevel=3, outline=0.8)

    # Brushed Gold & Neon Crimson Chair Rail along y = win_bot
    rail = m_rect(W, H, 0, win_bot, W, win_bot + 18)
    cv.part(rail, None, P["kz_gold"], base=0.62, bevel=2, outline=0.8, shadow=(0, 5, 0.6))
    cv.part(m_rect(W, H, 0, win_bot + 18, W, win_bot + 22), None, P["kz_crimson"], base=0.78, outline=0.0)

    # Recessed Dark Mahogany Acoustic Panels in lower wall
    for bx in range(20, W, 128):
        pan = m_rrect(W, H, bx, win_bot + 34, bx + 88, H - 24, 4)
        Hp = cv.zeros(); add_mask(Hp, pan, -3.0)
        cv.part(pan, Hp, P["kz_mahogany"], base=0.38, gain=1.8, bevel=3, outline=0.75)
        trim = pan & ~m_rrect(W, H, bx + 2, win_bot + 36, bx + 86, H - 26, 3)
        cv.part(trim, None, P["kz_gold"], base=0.52, outline=0.0)

    save_cv(cv, "BossOffice_Bg_Luxury.png")

    # 5. BossOffice_Floor_Carpet.png (1024x512 @ 128 PPU — Obsidian Marble & Deep Crimson Runner Carpet)
    fw, fh = 1024, 512
    fcv = Cv(fw, fh)
    fbm = noise(fh, fw, 96, seed + 100, octs=4)
    fine = noise(fh, fw, 18, seed + 101, octs=3)

    sub_h = (fbm - 0.5) * 3.0 + (fine - 0.5) * 1.5
    for gx in range(128, fw, 256):
        sub_h += fcv.groove_x(gx, 1.5, 3.0)
    for gy in (128, 256, 384):
        sub_h += fcv.groove_y(gy, 1.4, 2.8)
    fcv.part(m_rect(fw, fh, 0, 0, fw, fh), sub_h, P["kz_obsidian"], base=0.24, gain=1.5, dither=0.65)

    carpet = m_rect(fw, fh, 0, 0, fw, 22)
    Hc = (noise(fh, fw, 8, seed + 102, octs=2) - 0.5) * 1.8; add_mask(Hc, carpet, 3.5)
    fcv.part(carpet, Hc, P["kz_carpet"], base=0.56, gain=1.85, bevel=2, outline=0.8)

    gold_lip = m_rect(fw, fh, 0, 22, fw, 30)
    fcv.part(gold_lip, None, P["kz_gold"], base=0.68, bevel=2, outline=0.8, shadow=(0, 5, 0.65))

    plinth = m_rect(fw, fh, 0, 30, fw, 64)
    Hpl = (fine - 0.5) * 1.5
    for jx in range(64, fw, 128):
        Hpl += fcv.groove_x(jx, 1.4, 3.2)
    fcv.part(plinth, Hpl, P["kz_gunmetal"], base=0.40, gain=1.75, bevel=3, outline=0.8)
    save_cv(fcv, "BossOffice_Floor_Carpet.png")

    # 6. BossOffice_MonitorWall.png (640x384 @ 128 PPU — Katana ZERO Holographic/CRT Surveillance Array)
    mw, mh = 640, 384
    mcv = Cv(mw, mh)
    outer = m_rrect(mw, mh, 12, 12, mw - 12, mh - 12, 8)
    Ho = mcv.zeros(); add_mask(Ho, outer, 5.5)
    mcv.part(outer, Ho, P["kz_obsidian"], base=0.32, gain=1.75, bevel=4, outline=0.85, shadow=(5, 5, 0.6))
    btrim = outer & ~m_rrect(mw, mh, 18, 18, mw - 18, mh - 18, 6)
    mcv.part(btrim, None, P["kz_crimson"], base=0.72, outline=0.0)

    for r in range(2):
        for c in range(3):
            sx = 32 + c * 194
            sy = 34 + r * 156
            scr = m_rrect(mw, mh, sx + 6, sy + 6, sx + 174, sy + 134, 4)
            mcv.part(scr, None, P["kz_obsidian"], base=0.08, bevel=2, outline=0.75)
            # CRT scanlines inside screen
            scan = scr & ((mcv.Y % 4) == 0)
            mcv.part(scan, None, P["kz_obsidian"], base=0.18, outline=0.0)

            if r == 0 and c == 1:
                # Center monitor: Red Target Lock Reticle
                ring1 = m_ell(mw, mh, sx + 90, sy + 70, 44, 44) & ~m_ell(mw, mh, sx + 90, sy + 70, 40, 40)
                ring2 = m_ell(mw, mh, sx + 90, sy + 70, 20, 20) & ~m_ell(mw, mh, sx + 90, sy + 70, 16, 16)
                cross = m_rect(mw, mh, sx + 36, sy + 69, sx + 144, sy + 71) | m_rect(mw, mh, sx + 89, sy + 20, sx + 91, sy + 120)
                mcv.part((ring1 | ring2 | cross) & scr, None, P["kz_crimson"], base=0.92, outline=0.0)
            else:
                wave_y = (sy + 86 + np.sin((mcv.X - sx) / 13.0 + c * 1.5 + r * 2.1) * 22.0).astype(int)
                wave = scr & (np.abs(mcv.Y - wave_y) <= 2)
                mcv.part(wave, None, P["kz_cyan"] if (c + r) % 2 == 0 else P["kz_magenta"], base=0.92, outline=0.0)
                mcv.part(m_rect(mw, mh, sx + 16, sy + 16, sx + 84, sy + 24), None, P["kz_crimson"], base=0.86, outline=0.0)

    mcv.finish(0.25)
    save_cv(mcv, "BossOffice_MonitorWall.png")

    # 7. BossOffice_ExecDesk.png (512x256 @ 128 PPU — Sleek Noir Executive Desk, Tufted Chair & Emerald Lamp)
    dw, dh = 512, 256
    dcv = Cv(dw, dh)
    dcx = dw // 2

    chair_back = m_rrect(dw, dh, dcx - 58, 16, dcx + 58, 142, 12)
    Hch = (np.sin(dcv.X * (2 * math.pi / 22.0)) + np.sin(dcv.Y * (2 * math.pi / 22.0))) * 1.8
    add_mask(Hch, chair_back, 6.0)
    dcv.part(chair_back, Hch, P["kz_carpet"], base=0.42, gain=1.85, bevel=4, outline=0.85)
    chair_trim = chair_back & ~m_rrect(dw, dh, dcx - 50, 24, dcx + 50, 136, 8)
    dcv.part(chair_trim, None, P["kz_gold"], base=0.62, bevel=2, outline=0.75)

    lx, ly = 116, 86
    dist_l = np.sqrt((dcv.X - lx) ** 2 + (dcv.Y - ly) ** 2)
    l_halo = np.clip(1.0 - dist_l / 68.0, 0.0, 1.0) ** 1.7
    l_hm = (l_halo > 0.05) & (dcv.bay < l_halo * 0.78)
    dcv.rgb[l_hm] = P["kz_emerald"][9]
    dcv.a |= l_hm

    l_stand = m_rect(dw, dh, lx - 5, 92, lx + 5, 132) | m_rrect(dw, dh, lx - 18, 124, lx + 18, 134, 3)
    l_shade = m_poly(dw, dh, [(lx - 32, 94), (lx + 32, 94), (lx + 20, 70), (lx - 20, 70)])
    dcv.part(l_stand, None, P["kz_gold"], base=0.72, bevel=2, outline=0.8)
    dcv.part(l_shade, None, P["kz_emerald"], base=0.84, gain=1.8, bevel=3, outline=0.8)

    bullion = m_rrect(dw, dh, 344, 114, 396, 134, 3) | m_rrect(dw, dh, 354, 98, 388, 115, 3)
    dcv.part(bullion, None, P["kz_gold"], base=0.78, gain=1.9, bevel=3, outline=0.8)

    d_top = m_rrect(dw, dh, 20, 130, dw - 20, 152, 4)
    d_body = m_rect(dw, dh, 36, 152, dw - 36, dh - 4)
    Hdt = dcv.zeros(); add_mask(Hdt, d_top, 5.0)
    dcv.part(d_top, Hdt, P["kz_mahogany"], base=0.52, gain=1.9, bevel=3, outline=0.85, shadow=(0, 6, 0.65))

    Hdb = dcv.zeros(); add_mask(Hdb, d_body, 6.0)
    Hdb += dcv.groove_x(164, 1.8, 3.6) + dcv.groove_x(dw - 164, 1.8, 3.6)
    dcv.part(d_body, Hdb, P["kz_obsidian"], base=0.30, gain=1.8, bevel=4, outline=0.85)

    for px0, px1 in ((54, 148), (182, dw - 182), (dw - 148, dw - 54)):
        pan = m_rrect(dw, dh, px0, 168, px1, dh - 20, 4)
        Hp = dcv.zeros(); add_mask(Hp, pan, -3.0)
        dcv.part(pan, Hp, P["kz_mahogany"], base=0.38, gain=1.8, bevel=3, outline=0.75)
        ptrim = pan & ~m_rrect(dw, dh, px0 + 2, 170, px1 - 2, dh - 22, 3)
        dcv.part(ptrim, None, P["kz_gold"], base=0.64, outline=0.0)

    crest = m_ell(dw, dh, dcx, 204, 22, 22)
    Hcr = np.clip(1.0 - np.sqrt((dcv.X - dcx) ** 2 + (dcv.Y - 204) ** 2) / 22.0, 0.0, 1.0) * 6.0
    dcv.part(crest, Hcr, P["kz_gold"], base=0.74, gain=1.9, bevel=2, outline=0.8)

    dcv.finish(0.25)
    save_cv(dcv, "BossOffice_ExecDesk.png")


if __name__ == "__main__":
    build_hangar_bg_wall()
    build_hangar_floor_deck()
    build_hangar_catwalks()
    build_unfinished_mech_pod()
    build_hangar_machinery()
    build_katana_zero_penthouse_office()
    print("All Katana ZERO Neo-Noir 128 PPU Hangar & Penthouse sprites generated successfully.")
