# -*- coding: utf-8 -*-
"""128 PPU Factory Upper (Military Vehicle Assembly & Bunker Command) Sprite Generator."""
import os
import math
import time
import numpy as np
from slum_px import (
    P, noise, m_poly, m_rect, m_rrect, m_ell, m_line, disk,
    add_mask, rivet_row, Cv, mat, rust_mask
)
from sc_fac_env import save_fac
from sc_fac_machinery import hazard_bar


def build_hanging_apc():
    # 896 x 448 (7.0m x 3.5m) Bottom-Center pivot: 8-wheeled BTR/APC on suspended chain girder beam
    W, H = 896, 448
    cv = Cv(W, H)

    # 3 vertical hoist chains from top (y=0..410) + bottom steel cradle beam (y=404..434)
    chains = np.zeros((H, W), dtype=bool)
    for cx in [148, 448, 748]:
        for cy in range(8, 404, 18):
            chains |= m_rrect(W, H, cx - 7, cy, cx + 7, cy + 13, 3) & ~m_rect(W, H, cx - 3, cy + 4, cx + 3, cy + 9)
        chains |= m_rect(W, H, cx - 14, 0, cx + 14, 18) | m_rect(W, H, cx - 14, 394, cx + 14, 410)
    mat(cv, chains, "iron", 8101, rust=0.45, cell=18, base=0.38, gain=1.7, bevel=2, outline=0.8)

    beam = m_rect(W, H, 88, 408, W - 88, 434)
    mat(cv, beam, "fac_steel", 8102, rust=0.38, cell=28, base=0.46, gain=1.8, bevel=2, outline=0.85)
    hazard_bar(cv, 112, 414, W - 112, 428, 8103, period=24)

    # 8-wheeled APC hull (y=210..374) + turret (y=164..214)
    hull_pts = [
        (110, 340), (130, 248), (220, 224), (660, 224),
        (788, 266), (806, 304), (764, 356), (134, 356)
    ]
    hull = m_poly(W, H, hull_pts)
    turret = m_poly(W, H, [(340, 224), (372, 174), (496, 174), (536, 224)])
    barrel = m_rect(W, H, 528, 188, 668, 200) | m_rect(W, H, 652, 185, 676, 203)

    Hh = noise(H, W, 26, 8104, octs=2) * 2.2
    Hh += cv.groove_y(278, 1.8, 3.0) * hull
    for gx in [240, 380, 520, 650]:
        Hh += cv.groove_x(gx, 1.5, 2.6) * hull

    mat(cv, barrel, "iron", 8105, rust=0.25, cell=16, base=0.38, gain=1.7, bevel=2, outline=0.8)
    mat(cv, turret, "olive", 8106, H=Hh, rust=0.22, alt="fac_steel", cell=24, base=0.46, gain=1.8, bevel=3, outline=0.8)
    mat(cv, hull, "olive", 8107, H=Hh, rust=0.25, alt="fac_steel", cell=28, base=0.48, gain=1.85, bevel=3, outline=0.85)

    # Armored viewports & side hatch
    ports = m_rect(W, H, 260, 246, 316, 270) | m_rect(W, H, 350, 246, 406, 270) | m_rect(W, H, 674, 248, 722, 272)
    hatch = m_rrect(W, H, 438, 254, 528, 326, 6)
    mat(cv, hatch, "olive", 8108, rust=0.28, cell=20, base=0.42, gain=1.7, bevel=2, outline=0.75)
    mat(cv, ports, "glass", 8109, base=0.36, gain=1.6, bevel=2, outline=0.75)

    # 4 massive armored tires (y center = 362, r = 46)
    for wx in [216, 344, 496, 624]:
        tire = m_ell(W, H, wx, 362, 46, 46)
        rim = m_ell(W, H, wx, 362, 26, 26)
        hub = m_ell(W, H, wx, 362, 11, 11)
        mat(cv, tire, "rubber", 8110 + wx, rust=0.15, cell=18, base=0.32, gain=1.5, bevel=3, outline=0.85)
        mat(cv, rim, "fac_steel", 8111 + wx, rust=0.3, cell=16, base=0.44, gain=1.7, bevel=2, outline=0.75)
        mat(cv, hub, "iron", 8112 + wx, rust=0.4, cell=12, base=0.38, gain=1.6, bevel=2, outline=0.7)

    save_fac(cv, "FacUp_Hanging_APC")


def build_hanging_turret_suv():
    # 640 x 384 (5.0m x 3.0m) Bottom-Center pivot: suspended tactical Humvee/SUV with roof minigun turret
    W, H = 640, 384
    cv = Cv(W, H)

    chains = np.zeros((H, W), dtype=bool)
    for cx in [164, 476]:
        for cy in range(6, 250, 18):
            chains |= m_rrect(W, H, cx - 6, cy, cx + 6, cy + 13, 3) & ~m_rect(W, H, cx - 2, cy + 4, cx + 2, cy + 9)
        chains |= m_rect(W, H, cx - 12, 0, cx + 12, 16)
    mat(cv, chains, "iron", 8201, rust=0.45, cell=16, base=0.38, gain=1.7, bevel=2, outline=0.8)

    # Roof minigun mount (y=118..182)
    mount = m_poly(W, H, [(268, 184), (284, 134), (356, 134), (372, 184)])
    gun_body = m_rrect(W, H, 296, 116, 384, 146, 4)
    barrels = m_rect(W, H, 384, 120, 488, 126) | m_rect(W, H, 384, 130, 488, 136) | m_rect(W, H, 464, 118, 474, 138)
    mat(cv, barrels | gun_body, "iron", 8202, rust=0.25, cell=16, base=0.40, gain=1.8, bevel=2, outline=0.8)
    mat(cv, mount, "fac_steel", 8203, rust=0.30, cell=18, base=0.46, gain=1.75, bevel=2, outline=0.8)

    # Tactical SUV body (y=182..324)
    body = m_poly(W, H, [
        (76, 314), (84, 244), (144, 240), (192, 184),
        (436, 184), (476, 238), (558, 246), (566, 314)
    ])
    win1 = m_poly(W, H, [(204, 236), (236, 196), (312, 196), (312, 236)])
    win2 = m_poly(W, H, [(328, 236), (328, 196), (420, 196), (452, 236)])
    Hb = noise(H, W, 24, 8204, octs=2) * 2.0 + cv.groove_x(320, 1.6, 2.8) * body
    mat(cv, body, "fac_steel", 8205, H=Hb, rust=0.26, alt="olive", cell=26, base=0.45, gain=1.85, bevel=3, outline=0.85)
    mat(cv, win1 | win2, "glass", 8206, base=0.34, gain=1.6, bevel=2, outline=0.75)

    for wx in [168, 472]:
        tire = m_ell(W, H, wx, 322, 44, 44)
        rim = m_ell(W, H, wx, 322, 24, 24)
        mat(cv, tire, "rubber", 8207 + wx, base=0.30, gain=1.5, bevel=3, outline=0.85)
        mat(cv, rim, "fac_steel", 8208 + wx, rust=0.3, base=0.44, gain=1.7, bevel=2, outline=0.75)

    save_fac(cv, "FacUp_Hanging_TurretSUV")


def build_riot_shield_rack():
    # 384 x 288 (3.0m x 2.25m) Bottom-Center pivot: 3 ballistic riot shields + military crate (Solid_Ground Knockback Pillar)
    W, H = 384, 288
    cv = Cv(W, H)

    # Back military crate stack (y=36..284)
    crate = m_rrect(W, H, 28, 56, 248, 284, 8)
    Hc = noise(H, W, 22, 8301, octs=2) * 2.0 + cv.groove_y(168, 2.0, 3.0) + cv.groove_x(138, 1.8, 2.8)
    mat(cv, crate, "olive", 8302, H=Hc, rust=0.28, cell=24, base=0.44, gain=1.75, bevel=3, outline=0.8)

    # 3 leaning riot shields in front (x=96..356, y=72..286)
    for i, sx in enumerate([132, 214, 296]):
        sh = m_rrect(W, H, sx - 38, 76, sx + 38, 284, 10)
        rim = sh & ~m_rrect(W, H, sx - 28, 88, sx + 28, 272, 6)
        visor = m_rrect(W, H, sx - 22, 106, sx + 22, 132, 4)
        stripe = m_rect(W, H, sx - 22, 152, sx + 22, 164)
        mat(cv, sh, "fac_steel", 8310 + i, rust=0.22, cell=20, base=0.42, gain=1.8, bevel=3, outline=0.85)
        mat(cv, rim, "iron", 8320 + i, rust=0.30, cell=16, base=0.36, gain=1.7, bevel=2, outline=0.8)
        mat(cv, visor, "glass", 8330 + i, base=0.52, gain=1.8, bevel=2, outline=0.75)
        mat(cv, stripe, "cream", 8340 + i, base=0.60, gain=1.6, bevel=1, outline=0.5)

    save_fac(cv, "FacUp_RiotShield_Rack")


def build_military_supply_container():
    # 512 x 320 (4.0m x 2.5m) Bottom-Center pivot: olive supply container + exposed artillery ammo box (Solid_Ground Knockback Pillar)
    W, H = 512, 320
    cv = Cv(W, H)

    # Main heavy ribbed military supply container (x=24..348, y=44..316)
    cont = m_rrect(W, H, 24, 44, 348, 316, 12)
    Hc = np.sin(cv.X * (2.0 * math.pi / 32.0)) * 2.4 + noise(H, W, 24, 8401, octs=2) * 2.0
    Hc += cv.groove_y(118, 2.2, 3.2) + cv.groove_y(240, 2.0, 3.0)
    mat(cv, cont, "olive", 8402, H=Hc, rust=0.25, cell=28, base=0.48, gain=1.85, bevel=3, outline=0.85)

    straps = m_rect(W, H, 84, 44, 104, 316) | m_rect(W, H, 268, 44, 288, 316)
    mat(cv, straps & cont, "iron", 8403, rust=0.35, cell=18, base=0.38, gain=1.7, bevel=2, outline=0.75)

    # Open ammo box on right with brass artillery shells peeking out (x=316..488, y=176..316)
    abox = m_rrect(W, H, 316, 178, 488, 316, 6)
    shells = np.zeros((H, W), dtype=bool)
    for sx in [356, 384, 412, 440]:
        shells |= m_rrect(W, H, sx - 8, 124, sx + 8, 182, 6)
    mat(cv, shells, "fac_hazard", 8404, rust=0.2, cell=14, base=0.58, gain=1.8, bevel=2, outline=0.75)
    mat(cv, abox, "olive", 8405, rust=0.3, cell=20, base=0.44, gain=1.75, bevel=2, outline=0.8)
    hazard_bar(cv, 332, 224, 472, 240, 8406, period=18)

    save_fac(cv, "FacUp_Military_SupplyContainer")


def build_turret_car_conveyor():
    # 1024 x 288 (8.0m x 2.25m) Bottom-Center pivot: conveyor belt carrying 2 armored turret sedans
    W, H = 1024, 288
    cv = Cv(W, H)

    # Conveyor bed (y=212..284)
    bed = m_rrect(W, H, 8, 212, W - 8, 284, 12)
    mat(cv, bed, "fac_steel", 8501, rust=0.40, cell=28, base=0.44, gain=1.8, bevel=3, outline=0.85)
    hazard_bar(cv, 24, 222, W - 24, 236, 8502, period=24)

    for rx in range(52, W - 40, 76):
        roller = m_ell(W, H, rx, 256, 18, 18)
        hub = m_ell(W, H, rx, 256, 7, 7)
        mat(cv, roller, "iron", 8503 + rx, rust=0.35, base=0.40, gain=1.7, bevel=2, outline=0.75)
        mat(cv, hub, "fac_hazard", 8504 + rx, base=0.52, gain=1.6, bevel=1, outline=0.6)

    # 2 Armored Turret Sedans on the belt (cx = 264, 760)
    for cx in [264, 760]:
        car = m_poly(W, H, [
            (cx - 178, 208), (cx - 172, 152), (cx - 112, 144), (cx - 68, 96),
            (cx + 58, 96), (cx + 104, 144), (cx + 174, 152), (cx + 180, 208)
        ])
        win = m_poly(W, H, [(cx - 94, 142), (cx - 58, 108), (cx + 48, 108), (cx + 84, 142)])
        tur = m_poly(W, H, [(cx - 42, 96), (cx - 28, 60), (cx + 28, 60), (cx + 42, 96)])
        gun = m_rect(W, H, cx + 28, 68, cx + 118, 78)
        well1 = m_ell(W, H, cx - 108, 208, 30, 30)
        well2 = m_ell(W, H, cx + 108, 208, 30, 30)

        mat(cv, gun, "iron", 8510 + cx, rust=0.25, base=0.40, gain=1.7, bevel=2, outline=0.8)
        mat(cv, tur, "fac_steel", 8511 + cx, rust=0.30, base=0.48, gain=1.8, bevel=2, outline=0.8)
        mat(cv, car & ~(well1 | well2), "fac_steel", 8512 + cx, rust=0.28, cell=26, base=0.50, gain=1.85, bevel=3, outline=0.85)
        mat(cv, win, "glass", 8513 + cx, base=0.34, gain=1.6, bevel=2, outline=0.75)

    save_fac(cv, "FacUp_TurretCar_Conveyor")


def build_server_radar_bank():
    # 512 x 384 (4.0m x 3.0m) Bottom-Center pivot: 3 tall military server racks + radar command console
    W, H = 512, 384
    cv = Cv(W, H)

    # 3 Server Racks on left (x=18..318, y=28..380)
    for i, sx in enumerate([24, 122, 220]):
        rack = m_rrect(W, H, sx, 28, sx + 90, 380, 6)
        inner = m_rect(W, H, sx + 10, 44, sx + 80, 364)
        slots = inner & ((cv.Y % 28) < 18)
        leds_g = slots & (cv.X >= sx + 16) & (cv.X <= sx + 26) & (((cv.Y // 28) + i) % 3 != 0)
        leds_r = slots & (cv.X >= sx + 32) & (cv.X <= sx + 40) & (((cv.Y // 28) + i) % 3 == 0)

        mat(cv, rack, "fac_steel", 8601 + i, rust=0.22, cell=22, base=0.44, gain=1.8, bevel=3, outline=0.85)
        mat(cv, inner, "interior", 8605 + i, base=0.20, gain=1.4, bevel=2, outline=0.7)
        mat(cv, slots, "iron", 8610 + i, rust=0.2, cell=16, base=0.36, gain=1.6, bevel=1, outline=0.5)
        cv.part(leds_g, None, P["olive"], base=0.85, outline=0.0)
        cv.part(leds_r, None, P["fac_hazard"], base=0.85, outline=0.0)

    # Radar Command Desk on right (x=328..496, y=132..380)
    desk = m_poly(W, H, [(328, 380), (328, 140), (476, 140), (496, 236), (496, 380)])
    screen = m_rrect(W, H, 344, 156, 462, 224, 4)
    grid_line = screen & (((cv.X % 18) == 0) | ((cv.Y % 18) == 0) | (np.abs((cv.X - 344) - (224 - cv.Y) * 1.6) <= 2.2))
    mat(cv, desk, "fac_steel", 8620, rust=0.25, cell=24, base=0.46, gain=1.8, bevel=3, outline=0.85)
    mat(cv, screen, "interior", 8621, base=0.18, gain=1.3, bevel=2, outline=0.75)
    cv.part(grid_line, None, P["olive"], base=0.88, outline=0.0)

    save_fac(cv, "FacUp_ServerRadar_Bank")


def build_overhang_control_booth():
    # 640 x 448 (5.0m x 3.5m) Bottom-Center pivot: overhanging broken-glass control booth with beacon & CCTV cluster
    W, H = 640, 448
    cv = Cv(W, H)

    # Main booth cabin (x=48..576, y=56..436)
    cabin = m_rrect(W, H, 48, 56, 576, 396, 8)
    under_brace = m_poly(W, H, [(88, 396), (540, 396), (480, 444), (144, 444)])
    roof_cap = m_rect(W, H, 36, 44, 588, 68)
    mat(cv, under_brace, "iron", 8701, rust=0.4, cell=22, base=0.38, gain=1.7, bevel=2, outline=0.8)
    mat(cv, cabin, "fac_steel", 8702, rust=0.32, cell=28, base=0.48, gain=1.85, bevel=3, outline=0.85)
    mat(cv, roof_cap, "iron", 8703, rust=0.35, cell=24, base=0.42, gain=1.8, bevel=2, outline=0.85)

    # Broken glass windows (3 large bays)
    for i, wx in enumerate([84, 240, 396]):
        wbox = m_rect(W, H, wx, 96, wx + 136, 268)
        mat(cv, wbox, "interior", 8710 + i, base=0.18, gain=1.3, bevel=2, outline=0.75)
        # Jagged remaining glass shards around edges
        shards = wbox & (
            (cv.Y <= 124 + np.sin(cv.X / 9.0) * 18.0) |
            (cv.Y >= 242 - np.cos(cv.X / 8.0) * 18.0) |
            (cv.X <= wx + 22 + np.sin(cv.Y / 11.0) * 12.0) |
            (cv.X >= wx + 114 - np.cos(cv.Y / 10.0) * 12.0)
        )
        mat(cv, shards, "glass", 8720 + i, base=0.52, gain=1.85, bevel=2, outline=0.7)

    # Orange beacon on roof + 3 CCTV cameras mounted on right exterior wall
    beacon_base = m_rect(W, H, 124, 28, 164, 44)
    beacon_dome = m_rrect(W, H, 130, 8, 158, 30, 8)
    mat(cv, beacon_base, "iron", 8730, base=0.4, gain=1.6, bevel=2, outline=0.75)
    mat(cv, beacon_dome, "fac_hazard", 8731, base=0.78, gain=1.9, bevel=2, outline=0.75)

    for cy in [104, 156, 208]:
        arm = m_rect(W, H, 576, cy + 8, 598, cy + 16)
        cam_body = m_poly(W, H, [(592, cy - 6), (632, cy + 4), (626, cy + 24), (588, cy + 14)])
        mat(cv, arm | cam_body, "fac_steel", 8740 + cy, rust=0.25, base=0.52, gain=1.8, bevel=2, outline=0.8)

    save_fac(cv, "FacUp_Overhang_ControlBooth")


def build_ladder_backdrop():
    # 128 x 768 (1.0m x 6.0m) Center pivot: tiled vertical industrial steel ladder (background decor only)
    W, H = 128, 768
    cv = Cv(W, H)
    rails = ((cv.X >= 28) & (cv.X <= 40)) | ((cv.X >= 88) & (cv.X <= 100))
    rungs = (cv.X >= 36) & (cv.X <= 92) & ((cv.Y % 48) >= 18) & ((cv.Y % 48) <= 28)
    brackets = ((cv.X >= 14) & (cv.X <= 28) | (cv.X >= 100) & (cv.X <= 114)) & ((cv.Y % 192) < 16)
    mat(cv, brackets | rungs, "iron", 8801, rust=0.45, cell=18, base=0.38, gain=1.7, bevel=2, outline=0.75)
    mat(cv, rails, "fac_steel", 8802, rust=0.38, cell=22, base=0.44, gain=1.8, bevel=2, outline=0.8)
    save_fac(cv, "FacUp_Ladder_Backdrop")


def build_blast_door_panel():
    # 192 x 384 (1.5m x 3.0m) Bottom-Center pivot: hydraulic lockdown blast door bulkhead
    W, H = 192, 384
    cv = Cv(W, H)
    door = m_rrect(W, H, 12, 4, W - 12, H - 2, 8)
    Hd = np.sin(cv.Y * (2.0 * math.pi / 48.0)) * 2.2 + noise(H, W, 24, 8901, octs=2) * 2.0
    Hd += cv.groove_x(44, 2.0, 3.0) + cv.groove_x(W - 44, 2.0, 3.0)
    mat(cv, door, "fac_steel", 8902, H=Hd, rust=0.35, cell=26, base=0.46, gain=1.85, bevel=3, outline=0.85)
    hazard_bar(cv, 24, 168, W - 24, 212, 8903, period=20)
    hazard_bar(cv, 24, 336, W - 24, 368, 8904, period=20)
    save_fac(cv, "FacUp_BlastDoor_Panel")


def build_lockdown_console(unlocked=False):
    # 192 x 256 (1.5m x 2.0m) Bottom-Center pivot: interactive [E] lockdown control terminal
    W, H = 192, 256
    cv = Cv(W, H)
    pedestal = m_rrect(W, H, 36, 96, W - 36, H - 2, 6)
    head = m_rrect(W, H, 20, 16, W - 20, 112, 8)
    screen = m_rrect(W, H, 36, 30, W - 36, 86, 4)
    mat(cv, pedestal | head, "fac_steel", 8950, rust=0.28, cell=22, base=0.46, gain=1.8, bevel=3, outline=0.85)
    mat(cv, screen, "interior", 8951, base=0.16, gain=1.3, bevel=2, outline=0.75)

    bar_mask = screen & ((cv.Y % 14) < 8) & (cv.X >= 48) & (cv.X <= W - 48)
    if not unlocked:
        cv.part(bar_mask, None, P["red"], base=0.82, outline=0.0)
        save_fac(cv, "FacUp_Lockdown_Console_Locked")
    else:
        cv.part(bar_mask, None, P["olive"], base=0.88, outline=0.0)
        save_fac(cv, "FacUp_Lockdown_Console_Unlocked")


if __name__ == "__main__":
    t0 = time.time()
    build_hanging_apc()
    build_hanging_turret_suv()
    build_riot_shield_rack()
    build_military_supply_container()
    build_turret_car_conveyor()
    build_server_radar_bank()
    build_overhang_control_booth()
    build_ladder_backdrop()
    build_blast_door_panel()
    build_lockdown_console(unlocked=False)
    build_lockdown_console(unlocked=True)
    print(f"Generated 11 Factory Upper 128 PPU sprites in {time.time() - t0:.2f}s")
