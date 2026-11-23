import os
import math
import tempfile
import numpy as np
from PIL import Image

from generate_natural_run import (
    extract_lower_body_palette,
    draw_leg_3joint,
    quantize_to_exact_crow_palette,
)
from generate_slash_1 import (
    stamp_torso_and_head_96,
    draw_left_combat_arm_96,
    draw_right_arm_96,
    draw_diagonal_2_1_katana,
    draw_sheath_glint_vfx,
    ground_frame_to_row,
)


def render_body_slash_sequence_from_idle(crow_dir, idle_f0_ref_path, sheet_name, specs):
    pal = extract_lower_body_palette(idle_f0_ref_path)

    torso_katana = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    torso_empty = np.array(Image.open(os.path.join(crow_dir, "Torso_EmptyScabbard.png")).convert("RGBA"))
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))
    left_arm_img = np.array(Image.open(os.path.join(crow_dir, "LeftArm_Combat.png")).convert("RGBA"))

    pelvis_x = 32.0
    base_hip_y = 36.0

    CYAN = (0, 240, 255, 255)
    WHITE = (255, 255, 255, 255)

    frames = []
    for idx, (label, is_sheathed, p_dx, p_dy, t_deg, h_deg, r_sh, r_el, rt, rk, rf, lt, lk, lf, l_arm, kat_mode, kat_steps, vfx) in enumerate(specs):
        canvas = np.zeros((64, 96, 4), dtype=np.uint8)
        hip_x = pelvis_x + p_dx
        hip_y = base_hip_y + p_dy
        torso_src = torso_katana if is_sheathed else torso_empty

        if l_arm is not None:
            draw_left_combat_arm_96(canvas, left_arm_img, pelvis_x, p_dx, p_dy, t_deg, l_arm)

        l_hx = hip_x - 1.0 + (-2.0 if lt < -30 else 0.0)
        l_hy = hip_y + (0.5 if lt < -35 else 0.0)
        draw_leg_3joint(canvas, l_hx, l_hy, lt, lk, lf, is_front_leg=False, pal=pal, thigh_len=11.5, calf_len=11.5)

        welded_sh_x, welded_sh_y = stamp_torso_and_head_96(
            canvas, torso_src, head_img, pelvis_x, p_dx, p_dy, t_deg, h_deg
        )

        r_hx = hip_x + 1.5 + (1.5 if rt > 45 else 0.0)
        r_hy = hip_y + (1.0 if rt > 50 else 0.0)
        draw_leg_3joint(canvas, r_hx, r_hy, rt, rk, rf, is_front_leg=True, pal=pal, thigh_len=11.5, calf_len=11.5)

        reach_u = 10.4 if r_sh > 60 else 9.6
        reach_f = 9.6 if r_sh > 60 else 8.8
        fist_x, fist_y = draw_right_arm_96(canvas, welded_sh_x, welded_sh_y, r_sh, r_el, upper_len=reach_u, fore_len=reach_f)

        canvas = quantize_to_exact_crow_palette(canvas, idle_f0_ref_path)

        tip_xy = (fist_x, fist_y)
        if not is_sheathed and kat_mode is not None:
            tip_xy, _ = draw_diagonal_2_1_katana(
                canvas,
                fist_x,
                fist_y,
                mode=kat_mode,
                blade_steps=kat_steps,
                handle_steps=2,
                bright_glove=(kat_mode == "sheath_2_1"),
            )

        ys_char = np.where(canvas[:, :, 3] > 0)[0]
        delta_y = 62 - int(ys_char.max())
        canvas = ground_frame_to_row(canvas, target_row=62)

        tx = int(round(tip_xy[0]))
        ty = int(round(tip_xy[1] + delta_y))

        if vfx == "glint":
            draw_sheath_glint_vfx(canvas, pelvis_x + 7.5, hip_y + delta_y - 4.0)
        elif vfx == "tip_spark":
            for ox, oy, col in [(2, -1, CYAN), (3, 1, WHITE), (1, 0, WHITE)]:
                px, py = tx + ox, ty + oy
                if 2 <= px <= 92 and 2 <= py <= 58:
                    canvas[py, px] = col

        ys_f, xs_f = np.where(canvas[:, :, 3] > 0)
        print(f"{sheet_name} F{idx+1}: x[{xs_f.min()}..{xs_f.max()}] y[{ys_f.min()}..{ys_f.max()}]")
        frames.append(canvas)

    sheet = np.zeros((64, 480, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * 96:(i + 1) * 96, :] = fr

    out_path = os.path.join(crow_dir, "Sheets", f"{sheet_name}.png")
    Image.fromarray(sheet, "RGBA").save(out_path)
    print(f"Saved {out_path} (480x64)")


def _make_vfx_helpers(W, H):
    # Matches CROW_Slash_VFX.png exact 5-tone chroma-preserving palette so CrowVisorAccent shader recolors cleanly
    WHITE = (255, 255, 255, 255)
    ICE_CYAN = (140, 248, 255, 255)
    NEON_CYAN = (0, 196, 214, 255)
    DEEP_CYAN = (0, 122, 145, 255)
    INDIGO = (4, 64, 82, 240)

    def put(buf, x, y, col, keep_brighter=True):
        if 1 <= x < W - 1 and 1 <= y < H - 1:
            if keep_brighter and buf[y, x, 3] > 0:
                if tuple(buf[y, x]) == WHITE:
                    return
                if tuple(buf[y, x]) == ICE_CYAN and col not in (WHITE, ICE_CYAN):
                    return
                if tuple(buf[y, x]) == NEON_CYAN and col in (DEEP_CYAN, INDIGO):
                    return
            buf[y, x] = col

    def draw_starburst(buf, cx, cy, arm_x, arm_y, col_core=WHITE, col_tip=NEON_CYAN):
        put(buf, cx, cy, col_core, False)
        for dx in range(-arm_x, arm_x + 1):
            c = col_core if abs(dx) <= arm_x // 2 else col_tip
            put(buf, cx + dx, cy, c, False)
        for dy in range(-arm_y, arm_y + 1):
            c = col_core if abs(dy) <= arm_y // 2 else col_tip
            put(buf, cx, cy + dy, c, False)
        for d in (-1, 1):
            put(buf, cx + d, cy + d, col_tip, True)
            put(buf, cx + d, cy - d, col_tip, True)

    def draw_line_thick(buf, x0, y0, x1, y1, half_h, col_core, col_edge):
        steps = max(2, int(math.ceil(math.hypot(x1 - x0, y1 - y0) * 1.5)))
        for i in range(steps + 1):
            t = i / steps
            px = int(round(x0 + (x1 - x0) * t))
            py = int(round(y0 + (y1 - y0) * t))
            r_h = half_h * (1.0 - 0.65 * (t ** 1.4))
            ih = int(math.ceil(r_h))
            for oy in range(-ih, ih + 1):
                c = col_core if abs(oy) <= r_h * 0.45 else col_edge
                put(buf, px, py + oy, c, True)

    return WHITE, ICE_CYAN, NEON_CYAN, DEEP_CYAN, INDIGO, put, draw_starburst, draw_line_thick


def build_thrust_vfx_sheet(crow_dir):
    """
    Build 640x96 (5 frames of 128x96) linear piercing thrust VFX (CROW_Thrust_VFX.png),
    same pivot (0.25, 0.50) and PPU=32 as CROW_Slash_VFX.png.
    """
    W, H = 128, 96
    WHITE, ICE_CYAN, NEON_CYAN, DEEP_CYAN, INDIGO, put, draw_starburst, draw_line_thick = _make_vfx_helpers(W, H)
    cy = 48
    frames = []

    # F1: High-velocity razor lance + twin Mach shockwave cones + tip flare
    f1 = np.zeros((H, W, 4), dtype=np.uint8)
    for x in range(28, 126):
        t = (x - 28) / 97.0
        half_w = int(round(4.6 * math.sin(min(1.0, t * 1.15) * math.pi * 0.85) + 0.6))
        if x > 110:
            half_w = max(0, int(round(half_w * (126 - x) / 16.0)))
        for oy in range(-half_w, half_w + 1):
            dist = abs(oy)
            if dist <= max(0, half_w * 0.42) or (abs(oy) <= 1 and x >= 36):
                put(f1, x, cy + oy, WHITE, False)
            elif dist <= max(1, half_w * 0.68):
                put(f1, x, cy + oy, ICE_CYAN, True)
            elif dist <= max(2, half_w * 0.88):
                put(f1, x, cy + oy, NEON_CYAN, True)
            else:
                put(f1, x, cy + oy, DEEP_CYAN, True)
    # Swept-back supersonic Mach shockwave cones from tip
    draw_line_thick(f1, 114, cy, 34, cy - 26, 2.2, ICE_CYAN, DEEP_CYAN)
    draw_line_thick(f1, 114, cy, 34, cy + 26, 2.2, ICE_CYAN, DEEP_CYAN)
    draw_line_thick(f1, 86, cy, 24, cy - 16, 1.4, NEON_CYAN, INDIGO)
    draw_line_thick(f1, 86, cy, 24, cy + 16, 1.4, NEON_CYAN, INDIGO)
    draw_starburst(f1, 114, cy, 9, 8, WHITE, ICE_CYAN)
    draw_starburst(f1, 44, cy, 4, 4, ICE_CYAN, NEON_CYAN)
    frames.append(f1)

    # F2: Expanding shockwave wings + bright pierce aftershock
    f2 = np.zeros((H, W, 4), dtype=np.uint8)
    for x in range(44, 124):
        t = (x - 44) / 79.0
        col = WHITE if t > 0.35 and t < 0.85 else ICE_CYAN
        put(f2, x, cy, col, False)
        put(f2, x, cy - 1, ICE_CYAN if t > 0.4 else NEON_CYAN, True)
        put(f2, x, cy + 1, ICE_CYAN if t > 0.4 else NEON_CYAN, True)
    draw_line_thick(f2, 118, cy, 28, cy - 32, 1.6, NEON_CYAN, INDIGO)
    draw_line_thick(f2, 118, cy, 28, cy + 32, 1.6, NEON_CYAN, INDIGO)
    draw_starburst(f2, 118, cy, 7, 5, WHITE, NEON_CYAN)
    frames.append(f2)

    # F3: Fragmenting pierce streaks
    f3 = np.zeros((H, W, 4), dtype=np.uint8)
    for sy, sx, ln, c in [(cy, 58, 62, WHITE), (cy - 10, 42, 42, NEON_CYAN), (cy + 10, 42, 42, NEON_CYAN), (cy - 22, 32, 24, DEEP_CYAN), (cy + 22, 32, 24, DEEP_CYAN)]:
        for i in range(ln):
            put(f3, sx + i, sy, c if i > ln * 0.3 else INDIGO, False)
    draw_starburst(f3, 120, cy, 4, 3, ICE_CYAN, DEEP_CYAN)
    frames.append(f3)

    # F4: Trailing speed needle wisps
    f4 = np.zeros((H, W, 4), dtype=np.uint8)
    for sy, sx, ln, c in [(cy, 78, 40, ICE_CYAN), (cy - 6, 62, 24, DEEP_CYAN), (cy + 6, 62, 24, DEEP_CYAN)]:
        for i in range(ln):
            put(f4, sx + i, sy, c if i > ln // 2 else INDIGO, False)
    draw_starburst(f4, 118, cy, 2, 2, WHITE, NEON_CYAN)
    frames.append(f4)

    # F5: Residual sparks
    f5 = np.zeros((H, W, 4), dtype=np.uint8)
    for sx, sy, c in [(96, cy, NEON_CYAN), (110, cy - 3, ICE_CYAN), (118, cy, WHITE), (108, cy + 4, DEEP_CYAN), (86, cy - 12, INDIGO), (88, cy + 12, INDIGO)]:
        put(f5, sx, sy, c, False)
    frames.append(f5)

    sheet = np.zeros((H, 5 * W, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * W:(i + 1) * W, :] = fr
    out_path = os.path.join(crow_dir, "Sheets", "CROW_Thrust_VFX.png")
    Image.fromarray(sheet, "RGBA").save(out_path)
    print(f"Saved {out_path} ({5*W}x{H})")


def build_horiz_slash_vfx_sheet(crow_dir):
    """
    Build 640x96 (5 frames of 128x96) sleek razor horizontal cross-sweep VFX (CROW_HorizSlash_VFX.png).
    """
    W, H = 128, 96
    WHITE, ICE_CYAN, NEON_CYAN, DEEP_CYAN, INDIGO, put, draw_starburst, draw_line_thick = _make_vfx_helpers(W, H)
    cy = 48
    frames = []

    def draw_bezier_ribbon(buf, p0, p1, p2, p3, max_w, core_w, ice_w):
        samples = 320
        pts = []
        for i in range(samples):
            u = i / (samples - 1)
            m = 1.0 - u
            px = (m ** 3) * p0[0] + 3 * (m ** 2) * u * p1[0] + 3 * m * (u ** 2) * p2[0] + (u ** 3) * p3[0]
            py = (m ** 3) * p0[1] + 3 * (m ** 2) * u * p1[1] + 3 * m * (u ** 2) * p2[1] + (u ** 3) * p3[1]
            pts.append((px, py))

        for i in range(samples):
            u = i / (samples - 1)
            px, py = pts[i]
            i0, i1 = max(0, i - 3), min(samples - 1, i + 3)
            tx, ty = pts[i1][0] - pts[i0][0], pts[i1][1] - pts[i0][1]
            tl = max(1e-5, math.hypot(tx, ty))
            nx, ny = ty / tl, -tx / tl
            env = math.sin(u * math.pi) ** 0.72
            thick = max(0.7, max_w * env)
            steps = max(4, int(math.ceil(thick * 2.4)))
            for k in range(steps + 1):
                d = -thick * 0.45 + (thick * 1.45) * (k / steps)
                qx, qy = int(round(px + nx * d)), int(round(py + ny * d))
                dist_front = thick - d
                if dist_front <= core_w * env and 0.08 <= u <= 0.92:
                    put(buf, qx, qy, WHITE, False)
                elif dist_front <= ice_w * env and 0.05 <= u <= 0.95:
                    put(buf, qx, qy, ICE_CYAN, True)
                elif d >= 0:
                    put(buf, qx, qy, NEON_CYAN, True)
                elif d >= -thick * 0.28:
                    put(buf, qx, qy, DEEP_CYAN, True)
                else:
                    put(buf, qx, qy, INDIGO, True)

    # F1: Twin interlocking razor horizontal-diagonal cross sweeps + long central slash line
    f1 = np.zeros((H, W, 4), dtype=np.uint8)
    draw_bezier_ribbon(f1, (18.0, 26.0), (62.0, 28.0), (96.0, 42.0), (122.0, 56.0), max_w=4.4, core_w=1.8, ice_w=3.0)
    draw_bezier_ribbon(f1, (18.0, 70.0), (62.0, 68.0), (96.0, 54.0), (122.0, 40.0), max_w=4.4, core_w=1.8, ice_w=3.0)
    for x in range(28, 126):
        t = (x - 28) / 97.0
        col = WHITE if t > 0.20 and t < 0.88 else ICE_CYAN
        put(f1, x, cy, col, False)
        if 0.28 < t < 0.85:
            put(f1, x, cy - 1, ICE_CYAN, True)
            put(f1, x, cy + 1, ICE_CYAN, True)
    draw_starburst(f1, 108, cy, 8, 6, WHITE, ICE_CYAN)
    frames.append(f1)

    # F2: Expanding crisp wind-shear arcs + central afterimage
    f2 = np.zeros((H, W, 4), dtype=np.uint8)
    draw_bezier_ribbon(f2, (28.0, 22.0), (74.0, 24.0), (104.0, 38.0), (124.0, 52.0), max_w=2.4, core_w=1.0, ice_w=1.7)
    draw_bezier_ribbon(f2, (28.0, 74.0), (74.0, 72.0), (104.0, 58.0), (124.0, 44.0), max_w=2.4, core_w=1.0, ice_w=1.7)
    for x in range(48, 125):
        put(f2, x, cy, WHITE if x > 82 else NEON_CYAN, False)
    draw_starburst(f2, 114, cy, 6, 4, WHITE, NEON_CYAN)
    frames.append(f2)

    # F3: Shattering horizontal blades
    f3 = np.zeros((H, W, 4), dtype=np.uint8)
    for sy, sx, ln, c in [(cy - 8, 52, 44, NEON_CYAN), (cy, 62, 56, WHITE), (cy + 8, 50, 44, NEON_CYAN), (cy - 18, 40, 22, INDIGO), (cy + 18, 40, 22, INDIGO)]:
        for i in range(ln):
            put(f3, sx + i, sy, c if i > ln * 0.35 else DEEP_CYAN, False)
    frames.append(f3)

    # F4: Trailing ember ribbons
    f4 = np.zeros((H, W, 4), dtype=np.uint8)
    for sy, sx, ln, c in [(cy - 4, 82, 24, NEON_CYAN), (cy + 4, 82, 24, NEON_CYAN), (cy, 92, 28, ICE_CYAN)]:
        for i in range(ln):
            put(f4, sx + i, sy, c if i > ln // 2 else INDIGO, False)
    frames.append(f4)

    # F5: Spark fade
    f5 = np.zeros((H, W, 4), dtype=np.uint8)
    for sx, sy, c in [(104, cy - 6, DEEP_CYAN), (118, cy, ICE_CYAN), (112, cy + 6, DEEP_CYAN), (94, cy, INDIGO)]:
        put(f5, sx, sy, c, False)
    frames.append(f5)

    sheet = np.zeros((H, 5 * W, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * W:(i + 1) * W, :] = fr
    out_path = os.path.join(crow_dir, "Sheets", "CROW_HorizSlash_VFX.png")
    Image.fromarray(sheet, "RGBA").save(out_path)
    print(f"Saved {out_path} ({5*W}x{H})")


def main():
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    idle_sheet_path = os.path.join(crow_dir, "Sheets", "CROW_Idle.png")
    idle_sheet = Image.open(idle_sheet_path).convert("RGBA")
    idle_f0 = idle_sheet.crop((0, 0, 64, 64))

    with tempfile.NamedTemporaryFile(suffix=".png", delete=False) as tmp:
        tmp_ref_path = tmp.name
    idle_f0.save(tmp_ref_path)

    try:
        # CROW_Slash_2: Rising upward diagonal cleave (low crouch -> high slash -> zanshin -> sheath)
        specs_slash_2 = [
            ("F1 Rising Slash", False, +3.0, +4.0, 18.0, -24.0, +94.0, +16.0, +62.0, -80.0, 0.0, -48.0, -10.0, +40.0, -56.0, "up_1_1",     13, "tip_spark"),
            ("F2 Up Follow",    False, +3.0, +3.0, 14.0, -20.0, +82.0, +18.0, +58.0, -74.0, 0.0, -44.0, -12.0, +36.0, -48.0, "up_2_1",     11, "none"),
            ("F3 High Zanshin", False, +1.5, +1.0, 12.0, -12.0, +48.0, +24.0, +42.0, -52.0, 0.0, -32.0, -18.0, +20.0, -14.0, "horiz_0",    10, "none"),
            ("F4 Sheath Align", False, +1.0,  0.0, 10.0,  -8.0, +42.0, +46.0, +28.0, -32.0, 0.0, -20.0, -18.0, +10.0,  -6.0, "sheath_2_1",  8, "none"),
            ("F5 Snap Sheath",  True,   0.0,  0.0,  4.0,  -2.0, +14.0, +28.0, +18.0, -14.0, 0.0, -14.0, -16.0,   0.0,  None, None,          0, "glint"),
        ]
        render_body_slash_sequence_from_idle(crow_dir, tmp_ref_path, "CROW_Slash_2", specs_slash_2)

        # CROW_Slash_3: Deep forward lunge piercing thrust (low horizontal thrust -> hold -> withdraw -> sheath)
        specs_slash_3 = [
            ("F1 Lunge Thrust", False, +6.0, +4.0, 40.0, -28.0, +88.0,  +2.0, +66.0, -84.0, 0.0, -56.0,  -4.0, +46.0, -68.0, "horiz_0",    12, "tip_spark"),
            ("F2 Thrust Hold",  False, +5.0, +3.5, 36.0, -24.0, +84.0,  +6.0, +62.0, -78.0, 0.0, -52.0,  -6.0, +44.0, -62.0, "horiz_0",    12, "none"),
            ("F3 Withdraw",     False, +2.0, +1.5, 22.0, -14.0, +40.0, +38.0, +42.0, -52.0, 0.0, -32.0, -16.0, +20.0, -18.0, "horiz_0",    10, "none"),
            ("F4 Sheath Align", False, +1.0,  0.0, 10.0,  -8.0, +42.0, +46.0, +28.0, -32.0, 0.0, -20.0, -18.0, +10.0,  -6.0, "sheath_2_1",  8, "none"),
            ("F5 Snap Sheath",  True,   0.0,  0.0,  4.0,  -2.0, +14.0, +28.0, +18.0, -14.0, 0.0, -14.0, -16.0,   0.0,  None, None,          0, "glint"),
        ]
        render_body_slash_sequence_from_idle(crow_dir, tmp_ref_path, "CROW_Slash_3", specs_slash_3)

        # CROW_Slash_4: High-shoulder upright cross-slash (distinct upright high silhouette vs low lunge/downward cleave)
        specs_slash_4 = [
            ("F1 High Cross",   False, +1.0,  0.0,  8.0,  -6.0, +104.0, +16.0, +46.0, -56.0, 0.0, -34.0, -16.0, +24.0, -76.0, "down_2_1_cut_down", 12, "tip_spark"),
            ("F2 Cross Hold",   False, +1.5,  0.5, 10.0,  -8.0,  +86.0, +22.0, +42.0, -52.0, 0.0, -32.0, -16.0, +22.0, -60.0, "horiz_0",           11, "none"),
            ("F3 High Guard",   False, +1.0,  0.5, 10.0,  -8.0,  +56.0, +34.0, +34.0, -42.0, 0.0, -26.0, -18.0, +14.0, -22.0, "up_2_1",            10, "none"),
            ("F4 Sheath Align", False, +1.0,  0.0, 10.0,  -8.0,  +42.0, +46.0, +28.0, -32.0, 0.0, -20.0, -18.0, +10.0,  -6.0, "sheath_2_1",         8, "none"),
            ("F5 Snap Sheath",  True,   0.0,  0.0,  4.0,  -2.0,  +14.0, +28.0, +18.0, -14.0, 0.0, -14.0, -16.0,   0.0,  None, None,                 0, "glint"),
        ]
        render_body_slash_sequence_from_idle(crow_dir, tmp_ref_path, "CROW_Slash_4", specs_slash_4)

        build_thrust_vfx_sheet(crow_dir)
        build_horiz_slash_vfx_sheet(crow_dir)
    finally:
        if os.path.exists(tmp_ref_path):
            os.remove(tmp_ref_path)


if __name__ == "__main__":
    main()
