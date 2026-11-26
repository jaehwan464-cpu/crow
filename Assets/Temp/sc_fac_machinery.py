"""
sc_fac_machinery.py - 128 PPU Factory Lower hero machinery, assembly props & breakables:
  1. Fac_HydraulicPress (448x560)
  2. Fac_Conveyor_Shells (1024x240)
  3. Fac_WeldingRobot (384x384)
  4. Fac_CarChassis_Hanging (640x320)
  5. Fac_ControlRoom (544x448)
  6. Fac_Boiler_Tank (384x576)
  7. Fac_Duct_Steam (768x256)
  8. Fac_BrickBreak_Intact & Fac_BrickBreak_Debris (384x320)
  9. Fac_Workbench_Engine (448x256)
"""
import os
import math
import numpy as np
from scipy import ndimage as ndi
from slum_px import (
    P, noise, smooth, tri, shift,
    m_poly, m_rect, m_rrect, m_ell, m_line, disk,
    add_blob, add_mask, rivet_row, Cv, mat, rust_mask, micro, blotch, corrugation
)
from sc_fac_env import save_fac, preview_fac
from sc_props import drum_height


def hazard_bar(cv, x0, y0, x1, y1, seed, period=26):
    m = m_rect(cv.w, cv.h, x0, y0, x1, y1)
    Hm = cv.zeros()
    add_mask(Hm, m, 3.0)
    stripe = (((cv.X + cv.Y) // period) % 2) == 0
    cv.part(m & stripe, Hm, P["fac_hazard"], alt=P["rust"], altmask=rust_mask(cv, seed, 0.3, 0.3, 24),
            base=0.52, gain=1.65, bevel=2, bevel_amp=1.5, outline=0.65)
    cv.part(m & ~stripe, Hm, P["rubber"], base=0.30, gain=1.4, bevel=2, bevel_amp=1.5, outline=0.65)


def gauge_dial(cv, cx, cy, r, seed, needle_ang=-0.6):
    rim = m_ell(cv.w, cv.h, cx, cy, r, r)
    face = m_ell(cv.w, cv.h, cx, cy, r - 4, r - 4)
    mat(cv, rim, "fac_steel", seed, rust=0.3, cell=12, base=0.52, bevel=2, bevel_amp=2.0, outline=0.7)
    cv.part(face, None, P["cream"], base=0.72, outline=0.5)
    nd = m_line(cv.w, cv.h, [(cx, cy), (cx + math.cos(needle_ang) * (r - 6), cy + math.sin(needle_ang) * (r - 6))], 2)
    cv.part(nd & face, None, P["red"], base=0.55, outline=0.0)


def car_shell_mask(W, H, cx, cy, scale=1.0):
    pts = [
        (cx - 190 * scale, cy + 48 * scale),
        (cx - 186 * scale, cy - 6 * scale),
        (cx - 154 * scale, cy - 14 * scale),
        (cx - 108 * scale, cy - 68 * scale),
        (cx + 22 * scale, cy - 70 * scale),
        (cx + 88 * scale, cy - 12 * scale),
        (cx + 184 * scale, cy - 2 * scale),
        (cx + 188 * scale, cy + 48 * scale),
        (cx + 150 * scale, cy + 56 * scale),
        (cx - 160 * scale, cy + 56 * scale),
    ]
    body = m_poly(W, H, pts)
    # Cut empty wheel wells & hollow cabin windows
    w1 = m_ell(W, H, cx - 118 * scale, cy + 52 * scale, 40 * scale, 38 * scale)
    w2 = m_ell(W, H, cx + 116 * scale, cy + 52 * scale, 40 * scale, 38 * scale)
    win_l = m_poly(W, H, [
        (cx - 134 * scale, cy - 12 * scale), (cx - 100 * scale, cy - 54 * scale),
        (cx - 48 * scale, cy - 54 * scale), (cx - 48 * scale, cy - 12 * scale)
    ])
    win_r = m_poly(W, H, [
        (cx - 32 * scale, cy - 54 * scale), (cx + 18 * scale, cy - 54 * scale),
        (cx + 68 * scale, cy - 12 * scale), (cx - 32 * scale, cy - 12 * scale)
    ])
    return body & ~(w1 | w2 | win_l | win_r), (win_l | win_r)


# ============================================================ 1. Hydraulic Stamping Press
def make_press(seed=801):
    W, H = 448, 560
    cv = Cv(W, H)

    # Thick base bed + concrete plinth
    base = m_rrect(W, H, 28, H - 96, W - 28, H - 8, 6)
    Hb = cv.zeros()
    add_mask(Hb, base, 6.0)
    Hb += cv.groove_y(H - 64, 1.4, 3.2)
    mat(cv, base, "fac_steel", seed, H=Hb, rust=0.38, cell=48, base=0.44, gain=1.9, bevel=4, bevel_amp=3.0, outline=0.7, shadow=(4, 4, 0.5))

    # Left & Right heavy columns + top crown header
    frame = (
        m_rect(W, H, 46, 56, 114, H - 94)
        | m_rect(W, H, W - 114, 56, W - 46, H - 94)
        | m_rrect(W, H, 32, 34, W - 32, 146, 8)
    )
    Hf = cv.zeros()
    add_mask(Hf, frame, 7.0, 1.8)
    for ry in range(160, H - 100, 68):
        add_blob(Hf, 68, ry, 2.5, 2.8)
        add_blob(Hf, W - 68, ry, 2.5, 2.8)
    mat(cv, frame, "fac_steel", seed + 1, H=Hf, rust=0.36, streak=0.8, cell=52,
        base=0.46, gain=1.9, bevel=5, bevel_amp=3.4, outline=0.7, shadow=(4, 5, 0.5))

    # Top cylinder dome
    dome = m_rrect(W, H, 152, 8, 296, 46, 10)
    mat(cv, dome, "fac_dark", seed + 2, rust=0.3, cell=28, base=0.48, bevel=4, bevel_amp=3.0, outline=0.7)

    # Interior press cavity backing + side guide rails + upper telescoping piston shaft + bottom stationary anvil die (no baked upper die!)
    cav = m_rect(W, H, 114, 146, W - 114, H - 96)
    cv.part(cav, cv.zeros(), P["interior"], base=0.18, outline=0.0)
    rails = m_rect(W, H, 118, 148, 130, H - 150) | m_rect(W, H, W - 130, 148, W - 118, H - 150)
    mat(cv, rails, "iron", seed + 3, rust=0.25, cell=20, base=0.34, gain=1.6, bevel=2, outline=0.6)

    upper_shaft = m_rect(W, H, 196, 146, 252, 282)
    Hs = drum_height(cv, 196, 252, 146, 282)
    mat(cv, upper_shaft, "fac_steel", seed + 4, H=Hs, rust=0.10, cell=20, base=0.60, gain=1.95, bevel=0, outline=0.7)

    die_bot = m_rrect(W, H, 128, H - 152, W - 128, H - 96, 4)
    dy_t = H - 152
    for tx in range(140, W - 140, 22):
        die_bot |= m_rect(W, H, tx, dy_t - 18, tx + 12, dy_t)
    mat(cv, die_bot, "fac_dark", seed + dy_t, rust=0.45, cell=30, base=0.46, bevel=3, bevel_amp=2.4, outline=0.7)

    # Hazard stripe band on top crown header ONLY
    hazard_bar(cv, 44, 108, W - 44, 134, seed + 10, period=22)

    # Side hydraulic hoses & control console on right
    for ox in (24, 34):
        hose = m_line(W, H, [(ox, 90), (ox - 10, 240), (ox - 6, 410), (46, 450)], 6)
        mat(cv, hose, "rubber", seed + ox, rust=0, bevel=2, bevel_amp=2.0, outline=0.65, base=0.42)
    con = m_rrect(W, H, W - 66, 290, W - 6, 430, 5)
    mat(cv, con, "fac_steel", seed + 20, rust=0.3, cell=24, base=0.5, bevel=3, bevel_amp=2.5, outline=0.7, shadow=(3, 4, 0.45))
    cv.part(m_rect(W, H, W - 54, 306, W - 18, 344), None, P["fac_amber"], base=0.65, outline=0.6)
    cv.finish(0.30)
    return cv


# ============================================================ 2. Conveyor Belt with Car Shells
def make_conveyor(seed=811):
    W, H = 1024, 240
    cv = Cv(W, H)

    # Steel support legs every 256px
    for lx in (64, 320, 576, 832, 950):
        leg = m_rect(W, H, lx, 168, lx + 18, H - 4)
        mat(cv, leg, "fac_dark", seed + lx, rust=0.4, cell=20, base=0.44, bevel=2, bevel_amp=2.0, outline=0.65)
    # Main roller bed rail
    rail = m_rect(W, H, 16, 132, W - 16, 174)
    Hr = cv.zeros()
    add_mask(Hr, rail, 4.0)
    for rx in range(36, W - 36, 36):
        add_blob(Hr, rx, 153, 8.0, 3.0)
    mat(cv, rail, "fac_steel", seed + 1, H=Hr, rust=0.42, cell=48, base=0.48, gain=1.9, bevel=3, bevel_amp=2.5, outline=0.7, shadow=(0, 4, 0.5))

    # Three stripped car chassis shells riding along belt (smooth stamped auto body)
    for i, cx in enumerate((192, 512, 832)):
        shell, wins = car_shell_mask(W, H, cx, 78, scale=0.82)
        Hs = cv.zeros()
        Hs += cv.groove_y(84, 1.0, 2.0)
        add_mask(Hs, shell, 5.0, 2.0)
        pal = ("concrete", "iron_blue", "teal")[i % 3]
        mat(cv, shell, pal, seed + 20 + i, H=Hs, rust=0.28, streak=0.5, cell=40,
            base=0.48, gain=1.85, bevel=5, bevel_amp=3.2, outline=0.7, shadow=(3, 4, 0.45))
        cv.part(wins, None, P["interior"], base=0.18, outline=0.0)
    cv.finish(0.30)
    return cv


# ============================================================ 3. Yellow Welding Robot Arm
def make_welding_robot(seed=821):
    W, H = 384, 384
    cv = Cv(W, H)

    # Bolted base pedestal
    ped = m_rrect(W, H, 136, 304, 248, 376, 8)
    mat(cv, ped, "fac_dark", seed, rust=0.35, cell=24, base=0.45, bevel=4, bevel_amp=3.0, outline=0.7)

    # Lower arm + upper arm articulated segments in industrial hazard yellow
    arm1 = m_line(W, H, [(192, 312), (244, 198)], 42)
    arm2 = m_line(W, H, [(244, 198), (112, 132)], 30)
    wrist = m_line(W, H, [(112, 132), (62, 174)], 16)
    for seg_m, s_off in ((arm1, 1), (arm2, 2)):
        Hs = cv.zeros()
        add_mask(Hs, seg_m, 5.5, 2.0)
        mat(cv, seg_m, "fac_hazard", seed + s_off, H=Hs, rust=0.32, streak=0.5, cell=28,
            base=0.55, gain=1.85, bevel=4, bevel_amp=3.0, outline=0.7, shadow=(3, 4, 0.45))
    mat(cv, wrist, "fac_steel", seed + 3, rust=0.25, cell=18, base=0.52, bevel=3, bevel_amp=2.2, outline=0.7)

    # Pivot joint drums
    for jx, jy, jr in ((192, 312, 24), (244, 198, 28), (112, 132, 18)):
        jm = m_ell(W, H, jx, jy, jr, jr)
        Hj = np.clip(1.0 - np.sqrt((cv.X - jx) ** 2 + (cv.Y - jy) ** 2) / jr, 0.0, 1.0) * 6.0
        mat(cv, jm, "fac_steel", seed + jx, H=Hj, rust=0.35, cell=16, base=0.48, bevel=0, outline=0.75)

    # Hydraulic cable loop along base & arm
    cab = m_line(W, H, [(150, 356), (92, 368), (52, 344), (170, 260), (226, 200)], 5)
    cv.part(cab, None, P["rubber"], base=0.35, outline=0.6)

    # Small localized amber weld spark burst at torch tip (62, 174)
    tip = m_ell(W, H, 56, 178, 10, 10)
    cv.part(tip, None, P["fac_amber"], base=0.95, outline=0.0)
    for a in (0.3, 1.1, 2.0, 2.8, 3.7, 4.9):
        sp = m_line(W, H, [(56, 178), (56 + math.cos(a) * 26, 178 + math.sin(a) * 26)], 2)
        cv.part(sp, None, P["fac_amber"], base=0.88, outline=0.0)
    cv.finish(0.30)
    return cv


# ============================================================ 4. Overhead Hanging Car Chassis
def make_hanging_chassis(seed=831):
    W, H = 640, 320
    cv = Cv(W, H)

    # Top trolley bar + twin hoist chains
    bar = m_rect(W, H, 100, 12, 540, 34)
    mat(cv, bar, "fac_steel", seed, rust=0.45, cell=40, base=0.48, bevel=3, bevel_amp=2.4, outline=0.7)
    for cx in (200, 440):
        clamp = m_rrect(W, H, cx - 18, 28, cx + 18, 56, 4)
        mat(cv, clamp, "rust", seed + cx, rust=0.4, cell=14, base=0.48, bevel=2, bevel_amp=2.0, outline=0.65)
        for ky in range(54, 152, 20):
            lk = (m_ell(W, H, cx, ky + 10, 6, 11) & ~m_ell(W, H, cx, ky + 10, 2, 6)) if (ky // 20) % 2 == 0 else m_rect(W, H, cx - 3, ky, cx + 3, ky + 18)
            cv.part(lk, cv.zeros() + 1.0, P["fac_steel"], base=0.46, outline=0.6)

    # Hanging car shell
    shell, _ = car_shell_mask(W, H, 320, 210, scale=1.22)
    Hs = cv.zeros()
    add_mask(Hs, shell, 5.5, 2.0)
    Hs += cv.groove_y(212, 1.2, 2.6)
    mat(cv, shell, "fac_conc", seed + 10, H=Hs, rust=0.35, streak=0.7, cell=48,
        base=0.48, gain=1.9, bevel=5, bevel_amp=3.2, outline=0.7, shadow=(4, 5, 0.5))
    cv.finish(0.30)
    return cv


# ============================================================ 5. Shattered Glass Control Booth
def make_control_room(seed=841):
    W, H = 544, 448
    cv = Cv(W, H)

    # Under-cabin structural corbel & louver vent
    corb = m_poly(W, H, [(48, 348), (W - 48, 348), (W - 96, 424), (96, 424)])
    mat(cv, corb, "fac_steel", seed, rust=0.45, cell=44, base=0.40, bevel=4, bevel_amp=3.0, outline=0.7, shadow=(3, 5, 0.5))
    cv.part(m_rect(W, H, 220, 368, 324, 404), None, P["interior"], base=0.30, outline=0.6)

    # Main rusted cabin body + sloped roof
    cab = m_rect(W, H, 32, 92, W - 32, 352)
    Hc = corrugation(cv, 32, 16, 1.5)
    add_mask(Hc, cab, 4.0)
    mat(cv, cab, "fac_steel", seed + 1, H=Hc, rust=0.48, streak=0.95, cell=52,
        base=0.48, gain=1.9, bevel=4, bevel_amp=3.0, outline=0.7, shadow=(4, 5, 0.5))

    roof = m_poly(W, H, [(18, 92), (48, 66), (W - 48, 66), (W - 18, 92), (W - 18, 108), (18, 108)])
    mat(cv, roof, "fac_dark", seed + 2, rust=0.45, cell=36, base=0.46, bevel=3, bevel_amp=2.6, outline=0.7)

    # Shattered dark panoramic glass windows across front (asymmetric jagged shards + dark interior beam)
    win = m_rect(W, H, 54, 120, W - 54, 272)
    cv.part(win, None, P["interior"], base=0.16, outline=0.75)
    cv.part(m_rect(W, H, 84, 188, W - 84, 206) & win, None, P["fac_dark"], base=0.22, outline=0.0)
    rng_w = np.random.default_rng(seed + 99)
    for k, (sx0, sx1) in enumerate(((54, 164), (176, 304), (316, 424), (436, W - 54))):
        w_span = sx1 - sx0
        pts_top = [(sx0, 120), (sx1, 120), (sx1, 120 + rng_w.uniform(18, 52))]
        for frac in (0.76, 0.52, 0.28):
            pts_top.append((sx0 + w_span * frac, 120 + rng_w.uniform(10, 56)))
        pts_top.append((sx0, 120 + rng_w.uniform(22, 62)))
        pts_bot = [(sx0, 272), (sx0, 272 - rng_w.uniform(16, 48))]
        for frac in (0.25, 0.54, 0.78):
            pts_bot.append((sx0 + w_span * frac, 272 - rng_w.uniform(6, 46)))
        pts_bot.append((sx1, 272 - rng_w.uniform(18, 54)))
        pts_bot.append((sx1, 272))
        cv.part((m_poly(W, H, pts_top) | m_poly(W, H, pts_bot)) & win, None, P["glass"], base=0.66, outline=0.55)
    for mx in (164, 304, 424):
        cv.part(m_rect(W, H, mx, 120, mx + 12, 272), None, P["fac_steel"], base=0.45, outline=0.6)

    # Roof amber warning beacon + small exhaust vent pipe
    beac = m_rrect(W, H, 74, 28, 98, 66, 6)
    cv.part(beac, None, P["fac_amber"], base=0.88, outline=0.65)
    pipe = m_rect(W, H, 154, 18, 184, 66)
    mat(cv, pipe, "fac_steel", seed + 5, H=drum_height(cv, 154, 184, 18, 66), rust=0.5, cell=14, base=0.48, outline=0.65)
    cv.finish(0.30)
    return cv


# ============================================================ 6. High-Pressure Boiler Tank
def make_boiler_tank(seed=851):
    W, H = 384, 576
    cv = Cv(W, H)

    # Structural cradle legs
    for lx in (82, 274):
        leg = m_rect(W, H, lx, 444, lx + 28, H - 10)
        mat(cv, leg, "fac_dark", seed + lx, rust=0.45, cell=24, base=0.42, bevel=3, bevel_amp=2.4, outline=0.7)

    # Tall cylindrical pressure vessel
    x0, x1 = 68, 316
    tank = m_rect(W, H, x0, 128, x1, 456) | m_ell(W, H, 192, 128, 124, 58) | m_ell(W, H, 192, 456, 124, 34)
    Ht = drum_height(cv, x0, x1, 128, 456)
    for gy in (180, 290, 396):
        Ht += cv.groove_y(gy, 1.5, 3.2)
        rivet_row(Ht, range(x0 + 18, x1 - 14, 24), gy + 10, 2.0, 2.2)
    mat(cv, tank, "fac_steel", seed, H=Ht, rust=0.45, streak=0.9, alt="rust", cell=48,
        base=0.48, gain=1.9, bevel=0, outline=0.7, shadow=(4, 5, 0.5))

    # Top steam manifold dome & right pipe elbow
    pipe = m_rect(W, H, 168, 28, 216, 92) | m_rect(W, H, 216, 46, 368, 78)
    mat(cv, pipe, "iron", seed + 2, rust=0.5, cell=28, base=0.48, bevel=3, bevel_amp=2.6, outline=0.7)

    # Pressure dial gauge + twin red handwheels
    gauge_dial(cv, 266, 206, 22, seed + 10, needle_ang=-0.4)
    for wy in (284, 344):
        wh = m_ell(W, H, 152, wy, 22, 22) & ~m_ell(W, H, 152, wy, 13, 13)
        wh |= m_rect(W, H, 132, wy - 3, 172, wy + 3) | m_rect(W, H, 149, wy - 20, 155, wy + 20)
        mat(cv, wh, "red", seed + wy, rust=0.2, cell=12, base=0.52, bevel=2, bevel_amp=2.0, outline=0.7)
    cv.finish(0.30)
    return cv


# ============================================================ 7. Ruptured Overhead Vent Duct
def make_duct_steam(seed=861):
    W, H = 768, 256
    cv = Cv(W, H)

    duct = m_rect(W, H, 16, 48, W - 16, 176)
    Hd = cv.zeros()
    add_mask(Hd, duct, 5.0)
    for fx in (128, 384, 640):
        Hd += cv.groove_x(fx, 1.4, 3.2)
        rivet_row(Hd, [fx - 10, fx + 10], 70, 1.8, 2.0)
        rivet_row(Hd, [fx - 10, fx + 10], 154, 1.8, 2.0)
    mat(cv, duct, "fac_steel", seed, H=Hd, rust=0.40, streak=0.95, cell=52,
        base=0.48, gain=1.9, bevel=4, bevel_amp=3.0, outline=0.7)

    # Louver grill panel + jagged ruptured hole leaking soot streak
    grill = m_rect(W, H, 470, 74, 598, 150)
    mat(cv, grill, "fac_dark", seed + 1, rust=0.3, cell=20, base=0.42, bevel=2, bevel_amp=2.0, outline=0.65)
    for gy in range(84, 146, 10):
        cv.part(m_rect(W, H, 478, gy, 590, gy + 4), None, P["interior"], base=0.20, outline=0.0)

    hole = m_poly(W, H, [(220, 88), (266, 74), (312, 92), (304, 140), (258, 156), (212, 134)])
    soot = m_poly(W, H, [(220, 134), (296, 138), (288, 224), (262, 198), (236, 240)])
    cv.part(soot, None, P["interior"], base=0.14, outline=0.0)
    cv.part(hole, None, P["interior"], base=0.06, outline=0.75)
    cv.finish(0.30)
    return cv


# ============================================================ 8. Breakable Brick & Hazard Partition Wall
def make_brick_breakable(seed=871, broken=False):
    W, H = 384, 320
    cv = Cv(W, H)
    rng = np.random.default_rng(seed)

    if not broken:
        # Brick masonry wall left + steel wire mesh right + hazard sawhorse
        wall = m_poly(W, H, [(28, 312), (28, 44), (176, 44), (206, 98), (184, 160), (222, 232), (240, 312)])
        Hb = cv.zeros()
        bh = 24
        for row, y in enumerate(range(48, 308, bh)):
            Hb += cv.groove_y(y, 1.3, 3.0)
            off = 28 if (row % 2) else 0
            for x in range(28 + off, 240, 56):
                Hb += cv.groove_x(x, 1.1, 2.6) * ((cv.Y >= y) & (cv.Y < y + bh))
        mat(cv, wall, "fac_brick", seed, H=Hb, rust=0.18, alt="concrete", cell=28,
            base=0.50, gain=1.8, bevel=3, bevel_amp=2.2, outline=0.7, shadow=(3, 4, 0.45))

        # Chain-link wire mesh frame extension (right half)
        fr = (
            m_rect(W, H, 226, 78, 356, 92)
            | m_rect(W, H, 342, 78, 356, 312)
            | m_rect(W, H, 226, 78, 240, 312)
        )
        mesh = m_rect(W, H, 240, 92, 342, 308) & ((np.sin((cv.X + cv.Y) / 4.2) > 0.25) | (np.sin((cv.X - cv.Y) / 4.2) > 0.25))
        cv.part(mesh, None, P["fac_steel"], base=0.45, outline=0.0)
        mat(cv, fr, "fac_steel", seed + 1, rust=0.4, cell=24, base=0.5, bevel=2, bevel_amp=2.0, outline=0.65)
        hazard_bar(cv, 150, 212, 364, 244, seed + 2, period=20)
    else:
        # Shattered brick rubble & bent hazard sawhorse bar on floor
        for i in range(14):
            bx = 36 + i * 24 + rng.uniform(-6, 6)
            by = 288 + rng.uniform(-12, 18)
            bm = m_rrect(W, H, bx, by, bx + 28, by + 16, 3)
            mat(cv, bm, "fac_brick", seed + 10 + i, rust=0, bevel=2, bevel_amp=1.8, outline=0.65, base=0.48)
        bar = m_poly(W, H, [(120, 294), (340, 272), (344, 298), (124, 316)])
        mat(cv, bar, "fac_hazard", seed + 50, rust=0.3, cell=24, base=0.48, bevel=2, bevel_amp=2.0, outline=0.7)
    cv.finish(0.30)
    return cv


# ============================================================ 9. Engine Block, Tool Cabinet & Crate Cluster
def make_workbench_engine(seed=881):
    W, H = 448, 256
    cv = Cv(W, H)

    # Heavy wooden crate base
    cr = m_rect(W, H, 130, 128, 270, 246)
    Hc = cv.zeros()
    for gx in range(148, 260, 28):
        Hc += cv.groove_x(gx, 1.0, 2.2)
    add_mask(Hc, cr, 3.0)
    mat(cv, cr, "wood", seed, H=Hc, rust=0, bevel=3, bevel_amp=2.4, outline=0.7, base=0.50, shadow=(3, 4, 0.45))

    # V-block automotive engine sitting on crate + exhaust headers
    eng = m_rrect(W, H, 146, 36, 254, 130, 10) | m_rect(W, H, 124, 62, 276, 114)
    He = cv.zeros()
    for gx in (164, 188, 212, 236):
        He += cv.groove_x(gx, 1.4, 3.0)
    add_mask(He, eng, 5.0, 1.5)
    mat(cv, eng, "fac_steel", seed + 1, H=He, rust=0.32, cell=22, base=0.54, gain=1.9, bevel=3, bevel_amp=2.6, outline=0.7, shadow=(3, 4, 0.5))

    # Steel oil drum (left) & mechanic tool cabinet (right)
    drum = m_rect(W, H, 28, 96, 114, 246)
    Hd = drum_height(cv, 28, 114, 96, 246) + cv.groove_y(144, 1.4, 2.8) + cv.groove_y(196, 1.4, 2.8)
    mat(cv, drum, "iron_blue", seed + 2, H=Hd, rust=0.45, cell=24, base=0.48, outline=0.7, shadow=(2, 3, 0.4))

    cab = m_rrect(W, H, 294, 104, 412, 246, 4)
    Hcab = cv.zeros()
    for gy in (128, 152, 176, 200, 224):
        Hcab += cv.groove_y(gy, 1.1, 2.6)
    add_mask(Hcab, cab, 4.0)
    mat(cv, cab, "red", seed + 3, H=Hcab, rust=0.22, cell=24, base=0.52, gain=1.85, bevel=3, bevel_amp=2.4, outline=0.7, shadow=(3, 4, 0.45))
    cv.finish(0.30)
    return cv


# ============================================================ 10. Industrial Steel Bulkhead Access Door (EnemyStairDoor)
def make_steel_door(seed=891):
    W, H = 192, 288
    cv = Cv(W, H)

    # Outer heavy riveted steel frame
    frame = (
        m_rect(W, H, 8, 22, 26, 288)
        | m_rect(W, H, 166, 22, 184, 288)
        | m_rect(W, H, 8, 6, 184, 34)
    )
    Hf = cv.zeros()
    add_mask(Hf, frame, 4.0)
    rivet_row(Hf, [17, 175], 44, 1.8, 2.0)
    rivet_row(Hf, [17, 175], 272, 1.8, 2.0)
    mat(cv, frame, "fac_dark", seed, H=Hf, rust=0.42, cell=24, base=0.44, gain=1.8, bevel=3, bevel_amp=2.4, outline=0.75)

    # Inner heavy steel door slab with recessed panel grooves
    leaf = m_rect(W, H, 26, 34, 166, 288)
    Hl = cv.zeros()
    add_mask(Hl, leaf, 3.0)
    for gx in (58, 96, 134):
        Hl += cv.groove_x(gx, 1.1, 2.2)
    Hl += cv.groove_y(168, 1.3, 2.6)
    Hl += cv.groove_y(238, 1.2, 2.2)
    rivet_row(Hl, [34, 158], 52, 1.6, 1.8)
    rivet_row(Hl, [34, 158], 274, 1.6, 1.8)
    mat(cv, leaf, "fac_steel", seed + 1, H=Hl, rust=0.46, streak=0.7, cell=28,
        base=0.45, gain=1.75, bevel=3, bevel_amp=2.2, outline=0.7)

    # Hazard caution header stripe bar
    hazard_bar(cv, 22, 14, 170, 32, seed + 2, period=18)

    # Recessed wire-mesh observation slit window
    w_outer = m_rrect(W, H, 52, 62, 140, 128, 6)
    mat(cv, w_outer, "fac_dark", seed + 3, rust=0.3, bevel=2, bevel_amp=2.0, outline=0.65, base=0.40)
    w_glass = m_rrect(W, H, 60, 70, 132, 120, 4)
    cv.part(w_glass, None, P["interior"], base=0.14, outline=0.0)
    mesh = w_glass & ((np.sin((cv.X + cv.Y) / 3.2) > 0.35) | (np.sin((cv.X - cv.Y) / 3.2) > 0.35))
    cv.part(mesh, None, P["fac_steel"], base=0.42, outline=0.0)

    # Heavy steel latch lever & door hinges
    latch = m_rrect(W, H, 132, 176, 158, 198, 3) | m_rrect(W, H, 118, 184, 148, 192, 2)
    mat(cv, latch, "fac_hazard", seed + 4, rust=0.25, bevel=2, bevel_amp=2.0, outline=0.7, base=0.52)
    for hy in (74, 214):
        hg = m_rrect(W, H, 20, hy, 34, hy + 22, 2)
        mat(cv, hg, "fac_dark", seed + 5 + hy, bevel=2, bevel_amp=2.0, outline=0.65, base=0.44)

    cv.finish(0.30)
    return cv


# ============================================================ 11. Hydraulic Press Moving Ram Head & Floor Scrap Cluster
def make_press_ram(seed=901):
    W, H = 224, 136
    cv = Cv(W, H)

    # Telescoping lower piston rod (y=0..52, x=84..140 matches upper_shaft x=196..252 in 448px press frame!)
    piston = m_rect(W, H, 84, 0, 140, 52)
    Hp = drum_height(cv, 84, 140, 0, 52)
    mat(cv, piston, "fac_steel", seed, H=Hp, rust=0.10, cell=20, base=0.60, gain=1.95, outline=0.7)

    # Heavy ram block (y=48..110) + hazard stripe band + stamping teeth (y=108..132)
    ram = m_rrect(W, H, 16, 48, 208, 110, 5)
    Hr = cv.zeros()
    add_mask(Hr, ram, 4.0)
    rivet_row(Hr, [28, 64, 160, 196], 62, 1.8, 2.0)
    mat(cv, ram, "fac_dark", seed + 1, H=Hr, rust=0.42, cell=24, base=0.46, gain=1.8, bevel=3, bevel_amp=2.4, outline=0.75)
    hazard_bar(cv, 22, 72, 202, 100, seed + 2, period=20)

    teeth = np.zeros((H, W), dtype=bool)
    for tx in range(26, 194, 24):
        teeth |= m_rect(W, H, tx, 108, tx + 14, 132)
    mat(cv, teeth, "fac_steel", seed + 3, rust=0.48, cell=16, base=0.44, bevel=2, bevel_amp=2.0, outline=0.7)
    cv.finish(0.30)
    return cv


def make_scrap_cluster(seed=911):
    W, H = 288, 112
    cv = Cv(W, H)

    # Leaning rusted car door panel (center-left)
    door_outer = m_poly(W, H, [(34, 106), (44, 22), (118, 18), (154, 54), (158, 106)])
    door_win = m_poly(W, H, [(54, 30), (112, 27), (140, 54), (50, 56)])
    door = door_outer & (~door_win)
    Hd = cv.zeros()
    add_mask(Hd, door, 3.5)
    Hd += cv.groove_y(76, 1.2, 2.4)
    mat(cv, door, "fac_steel", seed, H=Hd, rust=0.48, alt="rust", cell=24, base=0.52, gain=1.85, bevel=3, bevel_amp=2.2, outline=0.75, shadow=(2, 3, 0.4))

    # Stacked worn rubber tires (right) with rim detail (warm slate-gray, never pitch black)
    t1 = m_rrect(W, H, 166, 76, 254, 106, 10)
    t2 = m_rrect(W, H, 174, 48, 260, 78, 10)
    Ht = cv.groove_y(62, 1.2, 2.5) + cv.groove_y(90, 1.2, 2.5)
    for gx in range(180, 250, 12):
        Ht += cv.groove_x(gx, 0.9, 1.8)
    mat(cv, t1 | t2, "fac_dark", seed + 1, H=Ht, rust=0.22, cell=18, base=0.44, gain=1.75, bevel=3, bevel_amp=2.2, outline=0.7, shadow=(2, 3, 0.4))

    # Small cog / toolbox accent (left)
    box = m_rrect(W, H, 14, 72, 66, 106, 3)
    mat(cv, box, "red", seed + 2, rust=0.30, bevel=2, bevel_amp=2.0, outline=0.7, base=0.50)
    cv.finish(0.30)
    return cv


if __name__ == "__main__":
    import time
    t0 = time.time()
    for name, fn in [
        ("Fac_HydraulicPress", make_press),
        ("Fac_PressRam", make_press_ram),
        ("Fac_ScrapCluster", make_scrap_cluster),
    ]:
        t1 = time.time()
        img = save_fac(fn(), name)
        preview_fac(img, name)
        print(name, img.size, round(time.time() - t1, 1), "s")
    print("Total fac machinery:", round(time.time() - t0, 1), "s")
