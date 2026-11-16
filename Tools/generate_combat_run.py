import os
import math
import numpy as np
from PIL import Image, ImageDraw

from generate_natural_run import (
    OUTLINE,
    SUIT_DARK,
    SUIT_BACK,
    SUIT_SHADOW,
    GUNMETAL_DARK,
    GUNMETAL_MID,
    GLOVE_LIGHT,
    SHIRT_WHITE,
    CYAN_BRIGHT,
    CYAN_MID,
    extract_lower_body_palette,
    retexture_leg_parts_from_crow_clean,
    draw_segment_fill,
    composite_with_1px_outline,
    draw_leg_3joint,
    stamp_sheared_torso_and_head,
    draw_arm_2stage_welded,
    quantize_to_exact_crow_palette,
)


def reinforce_left_combat_arm_caps(crow_dir):
    """
    Ensure LeftUpperArm_Combat.png and LeftForearm_Combat.png have 2px rounded joint caps
    and align with crow_clean_64.png's left shoulder pixel coordinate (35.5, 20.5)
    and left elbow coordinate (38.0, 26.5).
    """
    upper_path = os.path.join(crow_dir, "LeftUpperArm_Combat.png")
    fore_path = os.path.join(crow_dir, "LeftForearm_Combat.png")
    upper_rgba = np.array(Image.open(upper_path).convert("RGBA"))
    fore_rgba = np.array(Image.open(fore_path).convert("RGBA"))

    left_sh_xy = (35.5, 20.5)
    left_el_xy = (38.0, 26.5)

    # Reinforce LeftUpperArm_Combat top shoulder cap (+2px rounded cap at y=19..21) and bottom elbow cap
    cap_buf = np.zeros_like(upper_rgba)
    for y in range(64):
        for x in range(64):
            if upper_rgba[y, x, 3] > 0:
                r, g, b, _ = upper_rgba[y, x]
                if r > 5 or g > 5 or b > 18:
                    cap_buf[y, x] = upper_rgba[y, x]

    sx, sy = left_sh_xy
    for py in range(18, 24):
        for px in range(33, 39):
            if math.hypot(px - sx, py - (sy - 0.5)) <= 2.2:
                if cap_buf[py, px, 3] == 0:
                    cap_buf[py, px] = SUIT_DARK

    ex, ey = left_el_xy
    for py in range(24, 30):
        for px in range(35, 41):
            if math.hypot(px - ex, py - ey) <= 2.1:
                if cap_buf[py, px, 3] == 0:
                    cap_buf[py, px] = SUIT_DARK

    reinforced_u = np.zeros_like(upper_rgba)
    composite_with_1px_outline(reinforced_u, cap_buf)
    Image.fromarray(reinforced_u, "RGBA").save(upper_path)

    # Ensure LeftForearm_Combat has a clean 2px rounded elbow cap around LeftElbow_XY (38.0, 26.5)
    f_buf = np.zeros_like(fore_rgba)
    for y in range(64):
        for x in range(64):
            if fore_rgba[y, x, 3] > 0:
                r, g, b, _ = fore_rgba[y, x]
                if r > 5 or g > 5 or b > 18:
                    f_buf[y, x] = fore_rgba[y, x]
    for py in range(24, 29):
        for px in range(36, 41):
            if math.hypot(px - ex, py - ey) <= 2.0:
                if f_buf[py, px, 3] == 0:
                    f_buf[py, px] = SUIT_DARK
    reinforced_f = np.zeros_like(fore_rgba)
    composite_with_1px_outline(reinforced_f, f_buf)
    Image.fromarray(reinforced_f, "RGBA").save(fore_path)

    print(
        f"Welded LeftShoulder_XY={left_sh_xy}, LeftElbow_XY={left_el_xy} (64x64 top-left) "
        f"& reinforced 2px rounded joint caps on LeftUpperArm_Combat.png & LeftForearm_Combat.png."
    )
    return left_sh_xy, left_el_xy


def rebuild_katana_drawn_asset(crow_dir):
    """
    Upgrade Katana_Drawn.png (64x64 transparent PNG):
    - 7px Tsuka (hilt, x=14..20) with glowing cyan Kashira pommel dot, bright slate-grey 2px Tsuka-maki knot highlights,
      and continuous 1px dark outline so the handle stays visible over the black suit.
    - Cyan Tsuba handguard (x=21) separating the 7px Tsuka from the blade.
    - Extended +3px full-length Katana Blade (x=22..44 -> 23px blade, 31px total interior length matching scabbard)
      with tip curving gently UPWARD toward the spine (-Y in PIL / +Y in Unity).
    """
    kat_path = os.path.join(crow_dir, "Katana_Drawn.png")
    buf = np.zeros((64, 64, 4), dtype=np.uint8)

    y0 = 32
    # 7px Tsuka from x=14..20 (7px interior pixels)
    buf[y0, 14] = CYAN_BRIGHT       # Kashira glowing cyan pommel dot
    buf[y0, 15] = SUIT_DARK
    buf[y0, 16] = GLOVE_LIGHT       # Tsuka-maki slate-grey wrap highlight #1
    buf[y0, 17] = SUIT_DARK
    buf[y0, 18] = GLOVE_LIGHT       # Tsuka-maki slate-grey wrap highlight #2
    buf[y0, 19] = SUIT_DARK
    buf[y0, 20] = SUIT_DARK         # Grip upper 1/3 right behind Tsuba (pivot around x=19.5)

    # Tsuba handguard at x=21 (4px vertical cyan guard)
    for ty in (y0 - 2, y0 - 1, y0, y0 + 1):
        buf[ty, 21] = CYAN_BRIGHT if ty in (y0 - 1, y0) else CYAN_MID

    # Extended 23px Blade from x=22..44 (total interior 31px) with gentle upward spine curve
    for x in range(22, 45):
        frac = (x - 22) / 22.0
        dy = int(round(-1.5 * (frac * frac)))  # gentle upward curve toward spine (-Y in PIL, +Y in Unity)
        by = y0 + dy
        if frac < 0.86:
            buf[by - 1, x] = CYAN_MID if frac < 0.45 else CYAN_BRIGHT
            buf[by, x] = SHIRT_WHITE
        else:
            buf[by - 1, x] = SHIRT_WHITE

    kat_out = np.zeros((64, 64, 4), dtype=np.uint8)
    composite_with_1px_outline(kat_out, buf)
    Image.fromarray(kat_out, "RGBA").save(kat_path)
    print("Updated Katana_Drawn.png: 7px Tsuka + 23px extended blade (31px total interior length).")


def draw_left_arm_2stage_welded(layer, sh_x, sh_y, upper_deg, elbow_bend_deg):
    """
    Draw far-side Left Arm (LeftUpperArm -> LeftForearm) welded to LeftShoulder_XY behind the torso
    (Sorting Order 0) swinging freely in balance opposition without holding the scabbard hilt.
    """
    upper_len = 8.0
    fore_len = 6.8

    u_rad = math.radians(upper_deg)
    f_rad = math.radians(upper_deg + elbow_bend_deg)

    el_x = sh_x + upper_len * math.sin(u_rad)
    el_y = sh_y + upper_len * math.cos(u_rad)

    wr_x = el_x + fore_len * math.sin(f_rad)
    wr_y = el_y + fore_len * math.cos(f_rad)

    sleeve_buf = np.zeros_like(layer)
    # 2px shoulder & elbow joint continuity in darker far-side suit tone
    draw_segment_fill(sleeve_buf, sh_x, sh_y, el_x, el_y, 2.1, 1.85, SUIT_BACK, rim_col=SUIT_DARK)
    draw_segment_fill(sleeve_buf, el_x, el_y, wr_x, wr_y, 1.85, 1.55, SUIT_BACK, rim_col=SUIT_DARK)

    c0_x = el_x - 1.5 * math.sin(u_rad)
    c0_y = el_y - 1.5 * math.cos(u_rad)
    c1_x = el_x + 1.5 * math.sin(f_rad)
    c1_y = el_y + 1.5 * math.cos(f_rad)
    draw_segment_fill(sleeve_buf, c0_x, c0_y, c1_x, c1_y, 1.8, 1.75, SUIT_BACK, rim_col=SUIT_DARK)

    composite_with_1px_outline(layer, sleeve_buf)

    fist_buf = np.zeros_like(layer)
    fist_x = wr_x + 1.2 * math.sin(f_rad)
    fist_y = wr_y + 1.2 * math.cos(f_rad)
    draw_segment_fill(fist_buf, wr_x, wr_y, fist_x, fist_y, 1.6, 1.5, GUNMETAL_DARK, rim_col=GUNMETAL_MID)
    composite_with_1px_outline(layer, fist_buf)


def draw_right_arm_and_katana_standard(layer, sh_x, sh_y, upper_deg, elbow_bend_deg, up_above_neg_x_deg):
    """
    Draw camera-side RightUpperArm + RightForearm welded to Shoulder_XY at waist/abdomen height
    (RightUpperArm -16°~-22°, RightForearm +62°~+68°), and attach Katana_Drawn (Sorting Order 6)
    in Katana ZERO STANDARD GRIP (정수):
    - Pivot placed at upper 1/3 of the 7px Tsuka right behind the Tsuba so ~5px of hilt + bright
      2px slate-grey Tsuka-maki highlights + glowing cyan Kashira pommel protrude cleanly forward-down
      in front of the right fist against the black suit.
    - Blade extends upward-back behind CROW (+18°~+26° above -X) with upward spine-side curve
      and >= 2px left margin, completely separated from the downward ~25° empty scabbard.
    """
    upper_len = 8.0
    fore_len = 6.8

    u_rad = math.radians(upper_deg)
    f_rad = math.radians(upper_deg + elbow_bend_deg)

    el_x = sh_x + upper_len * math.sin(u_rad)
    el_y = sh_y + upper_len * math.cos(u_rad)

    wr_x = el_x + fore_len * math.sin(f_rad)
    wr_y = el_y + fore_len * math.cos(f_rad)

    # 1. Right arm sleeve welded to torso shoulder (identical shoulder weld & 3px deltoid cap as CROW_Run v6)
    sleeve_buf = np.zeros_like(layer)
    cap_top_x = sh_x - 0.5 * math.sin(u_rad)
    cap_top_y = sh_y - 1.2 * math.cos(u_rad)
    draw_segment_fill(sleeve_buf, cap_top_x, cap_top_y, sh_x, sh_y, 2.5, 2.6, SUIT_DARK, rim_col=GUNMETAL_MID)
    draw_segment_fill(sleeve_buf, sh_x, sh_y, el_x, el_y, 2.4, 2.0, SUIT_DARK, rim_col=GUNMETAL_MID)
    draw_segment_fill(sleeve_buf, el_x, el_y, wr_x, wr_y, 2.0, 1.7, SUIT_DARK, rim_col=GUNMETAL_MID)

    c0_x = el_x - 1.8 * math.sin(u_rad)
    c0_y = el_y - 1.8 * math.cos(u_rad)
    c1_x = el_x + 1.8 * math.sin(f_rad)
    c1_y = el_y + 1.8 * math.cos(f_rad)
    draw_segment_fill(sleeve_buf, c0_x, c0_y, c1_x, c1_y, 2.0, 1.9, SUIT_DARK, rim_col=GUNMETAL_MID)

    h, w, _ = layer.shape
    alpha = sleeve_buf[:, :, 3] > 0
    outlined = sleeve_buf.copy()
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if not alpha[y, x]:
                if alpha[y - 1, x] or alpha[y + 1, x] or alpha[y, x - 1] or alpha[y, x + 1]:
                    if y <= int(round(sh_y)) + 2 and x >= int(round(sh_x)) and layer[y, x, 3] > 0:
                        continue
                    outlined[y, x] = OUTLINE

    for y in range(h):
        for x in range(w):
            if outlined[y, x, 3] > 0:
                if layer[y, x, 3] > 0 and layer[y, x, 0] > 110 and y <= int(round(sh_y)) + 9:
                    continue
                layer[y, x] = outlined[y, x]

    for y in range(int(round(sh_y)), min(h - 1, int(round(sh_y)) + 12)):
        for x in range(1, w - 1):
            if layer[y, x, 3] == 0 and outlined[y, x - 1, 3] > 0 and layer[y, x + 1, 3] > 0:
                layer[y, x] = SUIT_DARK

    # Wrist / fist grip center at waist/abdomen side (snap katana origin to integer pixel so shape stays 100% invariant)
    fist_x = wr_x + 1.0 * math.sin(f_rad)
    fist_y = wr_y + 1.0 * math.cos(f_rad)
    kf_x = float(int(round(fist_x)))
    kf_y = float(int(round(fist_y)))

    # 2. Katana_Drawn locked to single fixed +20° world angle across ALL 6 frames (zero pixel-length distortion!):
    rad = math.radians(up_above_neg_x_deg)
    ux = -math.cos(rad)
    uy = -math.sin(rad)
    nx = -uy
    ny = ux

    # Extended +3px full katana length: 7px Tsuka + 1px Tsuba + ~23px Blade (s = 2.8..24.8, >= 5px left frame margin)
    blade_end = 24.2

    kat_buf = np.zeros_like(layer)

    # 7px+ Tsuka (hilt) pivoted at upper 1/3 right behind Tsuba (s = +2.0 is Tsuba)
    hilt_pts = [
        (-6.2, CYAN_BRIGHT),   # Kashira glowing cyan pommel dot sticking out down-right in front of fist
        (-5.2, SUIT_DARK),
        (-4.2, GLOVE_LIGHT),   # Bright slate-grey Tsuka-maki knot highlight #1
        (-3.2, SUIT_DARK),
        (-2.3, GLOVE_LIGHT),   # Bright slate-grey Tsuka-maki knot highlight #2
        (-1.4, SUIT_DARK),
        (-0.4, SUIT_DARK),     # Hand grip section inside fist
        (+0.8, SUIT_DARK),     # Upper 1/3 right behind Tsuba
    ]
    for s, col in hilt_pts:
        px = int(round(kf_x + s * ux))
        py = int(round(kf_y + s * uy))
        if 1 <= px < w - 1 and 1 <= py < h - 1:
            kat_buf[py, px] = col
            px2 = int(round(kf_x + s * ux - 0.45 * nx))
            py2 = int(round(kf_y + s * uy - 0.45 * ny))
            if 1 <= px2 < w - 1 and 1 <= py2 < h - 1 and kat_buf[py2, px2, 3] == 0:
                kat_buf[py2, px2] = col

    # Cyan Tsuba handguard (+1.9 .. +2.4) right behind the fist
    ts_s = 2.0
    for dn in (-1.35, 0.0, +1.35):
        px = int(round(kf_x + ts_s * ux + dn * nx))
        py = int(round(kf_y + ts_s * uy + dn * ny))
        if 1 <= px < w - 1 and 1 <= py < h - 1:
            kat_buf[py, px] = CYAN_BRIGHT if abs(dn) > 0.5 else CYAN_MID

    # Extended 23px Gleaming Katana Blade (+2.8 .. 24.2) curving gently UPWARD toward spine (+n)
    steps_blade = 64
    for i in range(steps_blade + 1):
        frac = i / steps_blade
        s = 2.8 + (blade_end - 2.8) * frac
        sori = 1.2 * (frac * frac)
        bx = kf_x + s * ux + sori * nx
        by = kf_y + s * uy + sori * ny

        if frac < 0.85:
            sp_x, sp_y = int(round(bx + 0.55 * nx)), int(round(by + 0.55 * ny))
            ed_x, ed_y = int(round(bx - 0.45 * nx)), int(round(by - 0.45 * ny))
            if 1 <= sp_x < w - 1 and 1 <= sp_y < h - 1:
                kat_buf[sp_y, sp_x] = CYAN_MID if frac < 0.48 else CYAN_BRIGHT
            if 1 <= ed_x < w - 1 and 1 <= ed_y < h - 1:
                kat_buf[ed_y, ed_x] = SHIRT_WHITE
        else:
            tp_x, tp_y = int(round(bx + 0.25 * nx)), int(round(by + 0.25 * ny))
            if 1 <= tp_x < w - 1 and 1 <= tp_y < h - 1:
                kat_buf[tp_y, tp_x] = SHIRT_WHITE

    # 3. Gloved fist wrapping ONLY the upper grip (s ~ 0), leaving the ~5px rear hilt + cyan Kashira + Tsuba visible!
    fist_buf = np.zeros_like(layer)
    draw_segment_fill(fist_buf, wr_x, wr_y, fist_x, fist_y, 1.75, 1.65, GUNMETAL_MID, rim_col=GLOVE_LIGHT)

    composite_with_1px_outline(layer, kat_buf)

    fist_outlined = np.zeros_like(layer)
    composite_with_1px_outline(fist_outlined, fist_buf)
    f_mask = fist_outlined[:, :, 3] > 0
    layer[f_mask] = fist_outlined[f_mask]

    # Re-stamp the protruding 5px Tsuka (-6.2..-2.1) + 2px slate-grey Tsuka-maki + cyan Kashira pommel in front of fist
    protrude_buf = np.zeros_like(layer)
    for s, col in hilt_pts[:5]:
        px = int(round(kf_x + s * ux))
        py = int(round(kf_y + s * uy))
        if 1 <= px < w - 1 and 1 <= py < h - 1:
            protrude_buf[py, px] = col
            px2 = int(round(kf_x + s * ux - 0.45 * nx))
            py2 = int(round(kf_y + s * uy - 0.45 * ny))
            if 1 <= px2 < w - 1 and 1 <= py2 < h - 1 and protrude_buf[py2, px2, 3] == 0:
                protrude_buf[py2, px2] = col
    composite_with_1px_outline(layer, protrude_buf)


def build_combat_run_frames(crow_dir):
    reinforce_left_combat_arm_caps(crow_dir)
    rebuild_katana_drawn_asset(crow_dir)
    pal = extract_lower_body_palette(os.path.join(crow_dir, "crow_clean_64.png"))
    retexture_leg_parts_from_crow_clean(crow_dir, pal)

    torso_empty_img = np.array(Image.open(os.path.join(crow_dir, "Torso_EmptyScabbard.png")).convert("RGBA"))
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))

    base_hip_x = 29.5
    base_hip_y = 36.0

    # Exact preview_run_combat_v4 specifications:
    # Pose/grip/ground contact identical to v3, with Katana_Drawn locked to single fixed +20° world angle across ALL 6 frames!
    specs = [
        # (pelvis_dy, r_thigh, r_knee, r_foot_deg, l_thigh, l_knee, l_foot_deg, torso_deg, head_deg,
        #  r_sh_deg, r_el_deg, katana_up_deg, l_sh_deg, l_el_deg, l_sh_dx)
        # F1 (R-Strike, 착지)
        ( 0.0,  +35.0, -12.0, -18.0,   -28.0, -65.0, +65.0,   16.0, -12.0,   -19.0, +65.0, 20.0,    +2.0, +48.0, +0.5),
        # F2 (R-Pass, 침강)
        (+1.0,   +6.0, -22.0,   0.0,   +42.0, -85.0, +45.0,   19.0, -14.0,   -16.0, +68.0, 20.0,   -14.0, +40.0, -1.0),
        # F3 (R-Push, 도약)
        (-1.0,  -40.0, -12.0, +42.0,   +50.0, -58.0, +20.0,   13.0, -10.0,   -22.0, +62.0, 20.0,   -64.0, +14.0, -6.0),
        # F4 (L-Strike, 착지)
        ( 0.0,  -28.0, -65.0, +65.0,   +35.0, -12.0, -18.0,   16.0, -12.0,   -19.0, +65.0, 20.0,   -60.0, +18.0, -5.5),
        # F5 (L-Pass, 침강)
        (+1.0,  +42.0, -85.0, +45.0,    +6.0, -22.0,   0.0,   19.0, -14.0,   -16.0, +68.0, 20.0,   -10.0, +44.0, -0.8),
        # F6 (L-Push, 도약)
        (-1.0,  +50.0, -58.0, +20.0,   -40.0, -12.0, +42.0,   13.0, -10.0,   -22.0, +62.0, 20.0,    +4.0, +50.0, +0.5),
    ]

    frames = []
    for idx, (p_dy, rt, rk, rf_deg, lt, lk, lf_deg, torso_deg, head_deg, r_sh, r_el, kat_deg, l_sh, l_el, l_sh_dx) in enumerate(specs):
        canvas = np.zeros((64, 64, 4), dtype=np.uint8)

        hip_x = base_hip_x
        hip_y = base_hip_y + p_dy

        # 0. Far-side Left Arm (Sorting Order 0, welded to LeftShoulder_XY with thoracic axial rotation offset)
        shear_k = math.sin(math.radians(torso_deg)) * 0.65
        welded_lsh_x = 35.5 + (37.0 - 20.5) * shear_k + l_sh_dx
        welded_lsh_y = 20.5 + p_dy
        draw_left_arm_2stage_welded(canvas, welded_lsh_x, welded_lsh_y, l_sh, l_el)

        # 1. Far-side Left Leg (Sorting Order 1)
        r_hx = hip_x - 0.5 + (1.5 if rt > 25 else (-1.0 if rt < -15 else 0.0))
        l_hx = hip_x + 0.5 + (1.5 if lt > 25 else (-1.0 if lt < -15 else 0.0))
        r_hy = hip_y + (2.0 if abs(rf_deg) > 10 and rt > 20 else 0.0)
        l_hy = hip_y + (2.0 if abs(lf_deg) > 10 and lt > 20 else 0.0)
        draw_leg_3joint(canvas, l_hx, l_hy, lt, lk, lf_deg, is_front_leg=False, pal=pal)

        # 2. Sheared Torso_EmptyScabbard + Spine-Aligned Head (Sorting Order 2 & 3)
        welded_sh_x, welded_sh_y = stamp_sheared_torso_and_head(
            canvas, torso_empty_img, head_img, dx_pelvis=0.0, dy_pelvis=p_dy, torso_deg=torso_deg, head_deg=head_deg
        )

        # 3. Camera-side Right Leg (Sorting Order 4)
        draw_leg_3joint(canvas, r_hx, r_hy, rt, rk, rf_deg, is_front_leg=True, pal=pal)

        # 4. Camera-side Right Arm + Katana_Drawn (Sorting Order 5 & 6) in Katana ZERO STANDARD GRIP (+18°~+26° up-back)
        draw_right_arm_and_katana_standard(canvas, welded_sh_x, welded_sh_y, r_sh, r_el, kat_deg)

        # 5. Keep F1 (idx==0) and F4 (idx==3) +1px downward ground contact
        if idx in (0, 3):
            shifted = np.zeros_like(canvas)
            shifted[1:, :, :] = canvas[:-1, :, :]
            canvas = shifted

        frames.append(canvas)

    return frames


def generate_preview_combat_run(crow_dir):
    sheet_path = os.path.join(crow_dir, "Sheets", "CROW_Run_Combat.png")
    im = Image.open(sheet_path).convert("RGBA")
    w, h = im.size
    assert w == 384 and h == 64, f"Expected 384x64, got {w}x{h}"

    scale = 4
    out_w, out_h = w * scale, h * scale  # 1536 x 256

    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            cx = x // 16
            cy = y // 16
            bg[y, x] = [38, 42, 52, 255] if (cx + cy) % 2 == 0 else [48, 53, 66, 255]

    canvas = Image.fromarray(bg, "RGBA")

    arr = np.array(im)
    frame_bounds = []
    max_ground_y = 0
    for f in range(6):
        sub = arr[:, f * 64:(f + 1) * 64, 3]
        ys, xs = np.where(sub > 0)
        y_min, y_max = int(ys.min()), int(ys.max())
        x_min, x_max = int(xs.min()), int(xs.max())
        frame_bounds.append((x_min, x_max, y_min, y_max))
        if f in (1, 4):
            max_ground_y = max(max_ground_y, y_max)

    ground_line_y = min(out_h - 2, (max_ground_y + 1) * scale - 1)
    draw_bg = ImageDraw.Draw(canvas)
    if ground_line_y + 1 <= out_h - 1:
        draw_bg.rectangle([(0, ground_line_y + 1), (out_w - 1, out_h - 1)], fill=(24, 28, 36, 255))
    draw_bg.line([(0, ground_line_y), (out_w - 1, ground_line_y)], fill=(0, 230, 180, 255), width=2)

    upscaled = im.resize((out_w, out_h), Image.NEAREST)
    canvas.alpha_composite(upscaled, (0, 0))

    draw = ImageDraw.Draw(canvas)
    labels = [
        ("F1 (R-Strike)", "R-19/+65 K+20 (Fixed)"),
        ("F2 (R-Pass)",   "R-16/+68 K+20 (Fixed)"),
        ("F3 (R-Push)",   "R-22/+62 K+20 (Fixed)"),
        ("F4 (L-Strike)", "R-19/+65 K+20 (Fixed)"),
        ("F5 (L-Pass)",   "R-16/+68 K+20 (Fixed)"),
        ("F6 (L-Push)",   "R-22/+62 K+20 (Fixed)"),
    ]

    for f in range(6):
        fx = f * 256
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(110, 125, 150, 255), width=2)

        draw.rectangle([(fx + 3, 4), (fx + 144, 36)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
        title, spec = labels[f]
        draw.text((fx + 6, 6), title, fill=(80, 245, 255, 255))
        draw.text((fx + 6, 20), spec, fill=(210, 225, 245, 255))

        x_min, x_max, y_min, y_max = frame_bounds[f]
        clearance_px = max_ground_y - y_max
        foot_status = "CONTACT (0px)" if clearance_px == 0 else f"+{clearance_px}px AIR"
        badge_col = (0, 230, 180, 255) if clearance_px <= 1 else (255, 205, 95, 255)
        draw.rectangle([(fx + 4, ground_line_y - 18), (fx + 96, ground_line_y - 3)], fill=(16, 20, 28, 200))
        draw.text((fx + 8, ground_line_y - 16), foot_status, fill=badge_col)
        print(
            f"Combat F{f+1}: x[{x_min}..{x_max}] (left margin {x_min}px) y[{y_min}..{y_max}] "
            f"(clearance from ground y={max_ground_y}: {clearance_px}px)"
        )

    out_path = os.path.join(crow_dir, "preview_run_combat_v4.png")
    canvas.save(out_path)
    print(f"Saved 4x combat run v4 inspection sheet: {out_path} ({out_w}x{out_h})")


def main():
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    sheets_dir = os.path.join(crow_dir, "Sheets")
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")

    frames = build_combat_run_frames(crow_dir)
    combat_sheet = np.zeros((64, 384, 4), dtype=np.uint8)
    for i, f in enumerate(frames):
        combat_sheet[:, i * 64:(i + 1) * 64, :] = f

    combat_sheet = quantize_to_exact_crow_palette(combat_sheet, crow_clean_path)
    out_sheet_path = os.path.join(sheets_dir, "CROW_Run_Combat.png")
    Image.fromarray(combat_sheet, "RGBA").save(out_sheet_path)
    print(f"Saved CROW_Run_Combat.png: {out_sheet_path}")

    generate_preview_combat_run(crow_dir)


if __name__ == "__main__":
    main()
