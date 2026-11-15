import os
import math
import numpy as np
from PIL import Image


def patch_joint_caps(crow_dir):
    outline = np.array([1, 1, 13, 255], dtype=np.uint8)
    leg_dark = np.array([15, 17, 30, 255], dtype=np.uint8)
    leg_mid = np.array([32, 36, 47, 255], dtype=np.uint8)
    arm_mid = np.array([33, 37, 49, 255], dtype=np.uint8)
    arm_dark = np.array([18, 18, 30, 255], dtype=np.uint8)

    # 1. RightLeg.png: add 2px rounded pelvic cap at y=35..36 (x=23..29)
    rleg_path = os.path.join(crow_dir, "RightLeg.png")
    rleg = np.array(Image.open(rleg_path).convert("RGBA"))
    rleg[36, 23] = np.array([0, 0, 13, 255], dtype=np.uint8)
    rleg[36, 24] = leg_dark
    rleg[36, 25] = leg_mid
    rleg[36, 26] = leg_mid
    rleg[36, 27] = leg_dark
    rleg[36, 28] = leg_dark
    rleg[36, 29] = np.array([14, 16, 29, 255], dtype=np.uint8)
    rleg[35, 24] = outline
    rleg[35, 25] = leg_dark
    rleg[35, 26] = leg_dark
    rleg[35, 27] = leg_dark
    rleg[35, 28] = outline
    Image.fromarray(rleg, "RGBA").save(rleg_path)
    print(f"Patched 2px pelvic cap: {rleg_path}")

    # 2. LeftLeg.png: add 2px rounded pelvic cap at y=35..36 (x=30..35)
    lleg_path = os.path.join(crow_dir, "LeftLeg.png")
    lleg = np.array(Image.open(lleg_path).convert("RGBA"))
    lleg[36, 30] = outline
    lleg[36, 31] = leg_dark
    lleg[36, 32] = leg_mid
    lleg[36, 33] = leg_mid
    lleg[36, 34] = leg_dark
    lleg[36, 35] = outline
    lleg[35, 31] = outline
    lleg[35, 32] = leg_dark
    lleg[35, 33] = leg_dark
    lleg[35, 34] = outline
    Image.fromarray(lleg, "RGBA").save(lleg_path)
    print(f"Patched 2px pelvic cap: {lleg_path}")

    # 3. LeftArm_Combat.png: add 2px rounded shoulder cap at y=21..24 (x=35..38)
    larm_path = os.path.join(crow_dir, "LeftArm_Combat.png")
    larm = np.array(Image.open(larm_path).convert("RGBA"))
    larm[24, 35] = outline
    larm[24, 36] = arm_mid
    larm[24, 37] = arm_mid
    larm[24, 38] = outline
    larm[23, 35] = outline
    larm[23, 36] = arm_mid
    larm[23, 37] = arm_dark
    larm[23, 38] = outline
    larm[22, 35] = outline
    larm[22, 36] = arm_dark
    larm[22, 37] = outline
    larm[21, 35] = outline
    larm[21, 36] = outline
    Image.fromarray(larm, "RGBA").save(larm_path)
    print(f"Patched 2px shoulder cap: {larm_path}")


def draw_slash_crescent(frame_idx):
    """
    Generate one 64x64 pixel-art cyan crescent slash frame (no anti-aliasing).
    frame_idx: 0 (strong impact arc), 1 (thinning afterimage), 2 (dissipating fragments)
    """
    canvas = np.zeros((64, 64, 4), dtype=np.uint8)

    # Colors matching CROW's cyan visor/blade palette
    c_white = np.array([235, 253, 255, 255], dtype=np.uint8)
    c_cyan = np.array([35, 243, 255, 255], dtype=np.uint8)
    c_teal = np.array([15, 165, 200, 255], dtype=np.uint8)
    c_deep = np.array([6, 78, 108, 255], dtype=np.uint8)

    # Outer & inner crescent circles to form a razor-sharp sickle/crescent arc
    # Arc faces right (+X), centered around (cx=22, cy=32)
    if frame_idx == 0:
        cx_out, cy_out, r_out = 25.0, 32.0, 29.0
        cx_in, cy_in, r_in = 20.0, 32.0, 27.0
        angle_limit = 1.25  # radians (~72 deg half-angle)
        for y in range(64):
            for x in range(64):
                dx_o, dy_o = x - cx_out, y - cy_out
                dx_i, dy_i = x - cx_in, y - cy_in
                d_out = math.hypot(dx_o, dy_o)
                d_in = math.hypot(dx_i, dy_i)
                ang = math.atan2(dy_o, dx_o)
                if d_out <= r_out and d_in >= r_in and abs(ang) <= angle_limit:
                    # Normalized thickness position across crescent (0 = trailing inner edge, 1 = leading outer edge)
                    t = (d_in - r_in) / max(1.0, (r_out - d_out) + (d_in - r_in))
                    # Tip taper factor
                    tip = 1.0 - (abs(ang) / angle_limit) ** 2
                    if t > 0.65 and tip > 0.25:
                        canvas[y, x] = c_white
                    elif t > 0.32 and tip > 0.10:
                        canvas[y, x] = c_cyan
                    elif t > 0.12:
                        canvas[y, x] = c_teal
                    else:
                        canvas[y, x] = c_deep
        # Add crisp speed-line sparks near outer edge
        for sx, sy in [(55, 26), (56, 27), (57, 32), (56, 37), (54, 39), (46, 15), (47, 49)]:
            if 0 <= sx < 64 and 0 <= sy < 64:
                canvas[sy, sx] = c_cyan

    elif frame_idx == 1:
        cx_out, cy_out, r_out = 28.0, 32.0, 30.0
        cx_in, cy_in, r_in = 24.5, 32.0, 29.5
        angle_limit = 1.15
        for y in range(64):
            for x in range(64):
                dx_o, dy_o = x - cx_out, y - cy_out
                dx_i, dy_i = x - cx_in, y - cy_in
                d_out = math.hypot(dx_o, dy_o)
                d_in = math.hypot(dx_i, dy_i)
                ang = math.atan2(dy_o, dx_o)
                if d_out <= r_out and d_in >= r_in and abs(ang) <= angle_limit and x >= 34:
                    # Pixel-art dither gaps near ends for dynamic motion feel
                    tip = 1.0 - (abs(ang) / angle_limit)
                    if tip < 0.22 and (x + y) % 2 == 0:
                        continue
                    if d_out > r_out - 1.3 and tip > 0.45:
                        canvas[y, x] = c_white
                    elif tip > 0.3:
                        canvas[y, x] = c_cyan
                    elif tip > 0.12:
                        canvas[y, x] = c_teal
                    else:
                        canvas[y, x] = c_deep
        for sx, sy in [(52, 22), (55, 29), (56, 35), (50, 44), (44, 16), (44, 48)]:
            canvas[sy, sx] = c_teal

    else:
        # Dissipating sparse shards along the arc
        cx_out, cy_out, r_out = 29.0, 32.0, 30.5
        cx_in, cy_in, r_in = 27.2, 32.0, 30.0
        angle_limit = 1.0
        for y in range(64):
            for x in range(64):
                dx_o, dy_o = x - cx_out, y - cy_out
                dx_i, dy_i = x - cx_in, y - cy_in
                d_out = math.hypot(dx_o, dy_o)
                d_in = math.hypot(dx_i, dy_i)
                ang = math.atan2(dy_o, dx_o)
                if d_out <= r_out and d_in >= r_in and abs(ang) <= angle_limit and x >= 38:
                    # Broken shard pattern
                    if (y % 4 in (0, 1)) and ((x + y) % 3 != 0):
                        canvas[y, x] = c_cyan if abs(ang) < 0.45 else c_teal
                    elif (y % 7 == 0) and (x % 2 == 0):
                        canvas[y, x] = c_deep

    return canvas


def generate_slash_vfx_sheet(sheets_dir):
    os.makedirs(sheets_dir, exist_ok=True)
    sheet = np.zeros((64, 192, 4), dtype=np.uint8)
    for i in range(3):
        sheet[:, i * 64:(i + 1) * 64] = draw_slash_crescent(i)
    out_path = os.path.join(sheets_dir, "CROW_Slash_VFX.png")
    Image.fromarray(sheet, "RGBA").save(out_path)
    print(f"Saved VFX sheet: {out_path}")


def main():
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    sheets_dir = os.path.join(crow_dir, "Sheets")
    patch_joint_caps(crow_dir)
    generate_slash_vfx_sheet(sheets_dir)


if __name__ == "__main__":
    main()
