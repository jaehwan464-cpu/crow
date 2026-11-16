import os
import math
import numpy as np
from PIL import Image, ImageDraw

from generate_natural_run import (
    OUTLINE,
    SUIT_DARK,
    SUIT_BACK_BASE,
    GUNMETAL_MID,
    GLOVE_LIGHT,
    extract_lower_body_palette,
    draw_segment_fill,
    composite_with_1px_outline,
    draw_leg_3joint,
    quantize_to_exact_crow_palette,
)


def stamp_torso_and_head_96(layer, torso_img, head_img, pelvis_x, dx_pelvis, dy_pelvis, torso_deg, head_deg):
    """
    Stamp 64x64 Torso & Head onto a 96x64 frame canvas with pelvis centered at x = pelvis_x (32px from left).
    Uses integer pelvis offsets so lower-waist & empty scabbard rows (y>=36) copy 1:1 without dropped rows.
    Returns exact welded Shoulder_XY in 96x64 coordinates.
    """
    h, w, _ = layer.shape  # 64 x 96
    src_offset_x = pelvis_x - 30.0  # center torso pelvis (~x=30 in 64x64) onto pelvis_x=32
    dx_int = int(round(dx_pelvis))
    dy_int = int(round(dy_pelvis))

    pelvis_y_orig = 37.0
    rad = math.radians(torso_deg)
    shear_k = math.sin(rad) * 0.65
    drop_k = (1.0 - math.cos(rad)) * 0.35
    scale_y = max(0.75, 1.0 - drop_k)

    for ny in range(h):
        local_y = ny - dy_int
        if local_y < pelvis_y_orig:
            sy_float = pelvis_y_orig + (local_y - pelvis_y_orig) / scale_y
            sy = int(round(sy_float))
        else:
            sy = int(local_y)
        if sy < 0 or sy >= 64:
            continue
        eff_y = min(sy, 35)
        span = max(0.0, pelvis_y_orig - eff_y)
        lean_shift = span * shear_k
        for nx in range(w):
            sx = int(round(nx - src_offset_x - dx_int - lean_shift))
            if 0 <= sx < 64 and torso_img[sy, sx, 3] > 0:
                layer[ny, nx] = torso_img[sy, sx]

    # Head locked to shifted collar top (y_orig=15)
    collar_span = pelvis_y_orig - 15.0
    collar_shift = collar_span * shear_k
    collar_drop = collar_span * (1.0 - scale_y)
    head_net_deg = torso_deg + head_deg
    head_rot = np.array(
        Image.fromarray(head_img, "RGBA").rotate(-head_net_deg, resample=Image.NEAREST, center=(29.0, 15.0))
    )

    head_dx = int(round(src_offset_x + dx_int + collar_shift - 1.0))
    head_dy = int(round(dy_int + collar_drop + 1.0))
    for y in range(64):
        for x in range(64):
            if head_rot[y, x, 3] > 0:
                nx = x + head_dx
                ny = y + head_dy
                if 0 <= nx < w and 0 <= ny < h:
                    layer[ny, nx] = head_rot[y, x]

    sh_span = pelvis_y_orig - 16.5
    sh_lean = sh_span * shear_k
    sh_drop = sh_span * (1.0 - scale_y)
    welded_sh_x = 24.5 + src_offset_x + dx_int + sh_lean
    welded_sh_y = 16.5 + dy_int + sh_drop
    return welded_sh_x, welded_sh_y


def draw_left_combat_arm_96(layer, left_arm_img, pelvis_x, dx_pelvis, dy_pelvis, torso_deg, left_arm_deg):
    """
    Draw LeftArm_Combat.png behind Torso rotated around LeftShoulder_XY (~(35.5, 20.5) in 64x64).
    """
    h, w, _ = layer.shape
    src_offset_x = pelvis_x - 30.0
    pelvis_y_orig = 37.0
    rad_t = math.radians(torso_deg)
    shear_k = math.sin(rad_t) * 0.65
    drop_k = (1.0 - math.cos(rad_t)) * 0.35
    scale_y = max(0.75, 1.0 - drop_k)

    sh_span = pelvis_y_orig - 20.5
    sh_x = 35.5 + src_offset_x + dx_pelvis + sh_span * shear_k
    sh_y = 20.5 + dy_pelvis + sh_span * (1.0 - scale_y)

    # LeftArm_Combat rest angle is roughly +28 deg forward-down; rotate relative to rest (+28 deg)
    rot_deg = left_arm_deg - 28.0
    # Rotate around (35.5, 20.5) with nearest neighbor
    arm_pil = Image.fromarray(left_arm_img, "RGBA")
    arm_rot = np.array(arm_pil.rotate(rot_deg, resample=Image.NEAREST, center=(35.5, 20.5)))

    dx = int(round(sh_x - 35.5))
    dy = int(round(sh_y - 20.5))
    for y in range(64):
        for x in range(64):
            if arm_rot[y, x, 3] > 0:
                nx = x + dx
                ny = y + dy
                if 0 <= nx < w and 0 <= ny < h:
                    layer[ny, nx] = arm_rot[y, x]


def draw_right_arm_96(layer, sh_x, sh_y, upper_deg, elbow_bend_deg, upper_len=10.2, fore_len=9.6):
    """
    Draw 2-stage right arm on 96x64 canvas with 3px Deltoid Cap and gloved fist.
    Returns exact fist center (fist_x, fist_y) and forearm direction angle (deg from straight down, +90=+X).
    """
    u_rad = math.radians(upper_deg)
    f_rad = math.radians(upper_deg + elbow_bend_deg)

    el_x = sh_x + upper_len * math.sin(u_rad)
    el_y = sh_y + upper_len * math.cos(u_rad)

    wr_x = el_x + fore_len * math.sin(f_rad)
    wr_y = el_y + fore_len * math.cos(f_rad)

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
                # Protect bright shirt pixels only when arm doesn't cross in front of chest (e.g. Anticipation/Sheath)
                if upper_deg < 20.0 and layer[y, x, 3] > 0 and layer[y, x, 0] > 110 and y <= int(round(sh_y)) + 9:
                    continue
                layer[y, x] = outlined[y, x]

    for y in range(int(round(sh_y)), min(h - 1, int(round(sh_y)) + 12)):
        for x in range(1, w - 1):
            if layer[y, x, 3] == 0 and outlined[y, x - 1, 3] > 0 and layer[y, x + 1, 3] > 0:
                layer[y, x] = SUIT_DARK

    fist_buf = np.zeros_like(layer)
    fist_x = wr_x + 1.5 * math.sin(f_rad)
    fist_y = wr_y + 1.5 * math.cos(f_rad)
    draw_segment_fill(fist_buf, wr_x, wr_y, fist_x, fist_y, 1.85, 1.75, GUNMETAL_MID, rim_col=GLOVE_LIGHT)
    composite_with_1px_outline(layer, fist_buf)
    return fist_x, fist_y


def draw_bright_gloved_fist_96(layer, fist_x, fist_y):
    """Stamp crisp light-silver/white gloved knuckles wrapping over the katana Tsuka."""
    h, w, _ = layer.shape
    DARK = (1, 0, 6, 255)
    GLOVE_MID = (104, 118, 144, 255)
    GLOVE_HI = (195, 213, 227, 255)
    cx, cy = int(round(fist_x)), int(round(fist_y))
    for oy in range(-2, 3):
        for ox in range(-2, 3):
            px, py = cx + ox, cy + oy
            if not (0 <= px < w and 0 <= py < h):
                continue
            d = math.hypot(ox, oy)
            if d <= 1.15:
                layer[py, px] = GLOVE_HI if oy <= 0 else GLOVE_MID
            elif d <= 2.15 and (layer[py, px, 3] == 0 or layer[py, px, 0] < 40):
                layer[py, px] = DARK


def draw_diagonal_2_1_katana(
    layer,
    fist_x,
    fist_y,
    mode="up_2_1",
    blade_steps=11,
    handle_steps=2,
    bright_glove=False,
):
    """
    Draw a zero-distortion integer 2:1 (+-26.5 deg) pixel-art katana in Standard Grip:
    - mode="up_2_1"      : (+2px X, -1px Y) per step (+26.5 deg upward-right)
    - mode="down_2_1"    : (+2px X, +1px Y) per step (-26.5 deg downward-right)
    - mode="sheath_2_1"  : (-2px X, +1px Y) blade toward scabbard mouth, handle (+2px X, -1px Y) up-right
    All blades keep crisp 1px #FFFFFF cutting edge on TOP, 1px #00F0FF glowing cyan spine,
    and 1px #010006 dark outline below.
    Returns exact tip_xy (x, y) and list of blade pixels.
    """
    h, w, _ = layer.shape
    WHITE = (255, 255, 255, 255)
    CYAN = (0, 240, 255, 255)
    DARK = (1, 0, 6, 255)
    TSUKA = (24, 28, 40, 255)
    TSUBA = (135, 160, 190, 255)

    fx, fy = int(round(fist_x)), int(round(fist_y))

    if mode == "up_2_1":
        sx_dir, sy_dir = 2, -1
    elif mode in ("down_2_1", "down_2_1_cut_down"):
        sx_dir, sy_dir = 2, 1
    elif mode == "up_1_1":
        sx_dir, sy_dir = 1, -1
    elif mode == "down_1_1_cut_down":
        sx_dir, sy_dir = 1, 1
    elif mode == "horiz_0":
        sx_dir, sy_dir = 2, 0
    elif mode == "back_horiz_0_cut_down":
        sx_dir, sy_dir = -2, 0
    elif mode == "sheath_2_1":
        sx_dir, sy_dir = -2, 1
    else:
        raise ValueError(f"Unknown mode: {mode}")

    is_1_1 = mode in ("up_1_1", "down_1_1_cut_down")
    x_sign = 1 if sx_dir > 0 else -1

    def put_raw(px, py, col, over_fist=False):
        if 0 <= px < w and 0 <= py < h:
            if not over_fist and math.hypot(px - fist_x, py - fist_y) <= 1.55:
                return
            layer[py, px] = col

    def step_pair_x(step_idx):
        bx = fx + step_idx * sx_dir
        by = fy + step_idx * sy_dir
        xs = (bx,) if is_1_1 else (bx, bx + x_sign)
        return xs, by

    # 1. Handle (Tsuka + Kashira pommel) behind fist: s = -handle_steps .. 0
    h_steps = handle_steps * 2 if is_1_1 else handle_steps
    for s in range(-h_steps, 1):
        xs, by = step_pair_x(s)
        for px in xs:
            put_raw(px, by - 1, DARK)
            put_raw(px, by + 1, DARK)
            if s == -h_steps and px == xs[0]:
                put_raw(px - x_sign, by, DARK)
        for idx_p, px in enumerate(xs):
            col = CYAN if (s == -h_steps and idx_p == 0) else TSUKA
            put_raw(px, by, col)

    # 2. Tsuba guard at s = +1 (first 1px column of s=1)
    xs_t, by_t = step_pair_x(1)
    gx = xs_t[0]
    for oy in (-2, -1, 0, 1, 2):
        put_raw(gx - x_sign, by_t + oy, DARK)
        put_raw(gx + x_sign, by_t + oy, DARK)
    put_raw(gx, by_t - 2, DARK)
    put_raw(gx, by_t + 2, DARK)
    put_raw(gx, by_t - 1, TSUBA)
    put_raw(gx, by_t, CYAN)
    put_raw(gx, by_t + 1, TSUBA)

    # 3. Crisp diagonal/horizontal blade segments
    blade_pts = []
    if is_1_1:
        b_start = 2
        tip_xy = (gx + x_sign, by_t)
        for s in range(b_start, blade_steps + 1):
            xs, by = step_pair_x(s)
            px = xs[0]
            if mode == "down_1_1_cut_down":
                put_raw(px, by - 1, DARK)
                put_raw(px, by, CYAN)
                put_raw(px, by + 1, WHITE)
                tip_xy = (px, by + 1)
                blade_pts.extend([(px, by), (px, by + 1)])
                if s == blade_steps:
                    put_raw(px + x_sign, by + 1, DARK)
            else:
                put_raw(px, by - 1, WHITE)
                put_raw(px, by, CYAN)
                put_raw(px, by + 1, DARK)
                tip_xy = (px, by - 1)
                blade_pts.extend([(px, by - 1), (px, by)])
                if s == blade_steps:
                    put_raw(px + x_sign, by - 1, DARK)
        if bright_glove:
            draw_bright_gloved_fist_96(layer, fist_x, fist_y)
        return tip_xy, blade_pts

    bx0, by0 = xs_t[1], by_t
    if mode in ("down_2_1_cut_down", "back_horiz_0_cut_down"):
        # Downward slash cutting edge: bottom = #FFFFFF white edge, mid-top = #00F0FF cyan spine, top = #010006 1px dark outline
        put_raw(bx0, by0 - 2, DARK)
        put_raw(bx0, by0 - 1, CYAN)
        put_raw(bx0, by0, WHITE)
        blade_pts.extend([(bx0, by0 - 1), (bx0, by0)])
        tip_xy = (bx0, by0)
        for s in range(2, blade_steps + 1):
            xs, by = step_pair_x(s)
            is_last = (s == blade_steps)
            for idx_p, px in enumerate(xs):
                if is_last and idx_p == 1:
                    put_raw(px, by - 1, DARK)
                    put_raw(px, by, WHITE)
                    put_raw(px + x_sign, by, DARK)
                    tip_xy = (px, by)
                    blade_pts.append((px, by))
                else:
                    put_raw(px, by - 2, DARK)
                    put_raw(px, by - 1, CYAN)
                    put_raw(px, by, WHITE)
                    blade_pts.extend([(px, by - 1), (px, by)])
                    if is_last:
                        tip_xy = (px, by)
    else:
        put_raw(bx0, by0 - 1, WHITE)
        put_raw(bx0, by0, CYAN)
        put_raw(bx0, by0 + 1, DARK)
        blade_pts.extend([(bx0, by0 - 1), (bx0, by0)])

        tip_xy = (bx0, by0 - 1)
        for s in range(2, blade_steps + 1):
            xs, by = step_pair_x(s)
            is_last = (s == blade_steps)
            for idx_p, px in enumerate(xs):
                if is_last and idx_p == 1:
                    lift = (mode in ("up_2_1", "horiz_0"))
                    ky = by - 1 if lift else by
                    put_raw(px, ky, WHITE)
                    put_raw(px, ky + 1, WHITE if lift else CYAN)
                    if lift:
                        put_raw(px, ky + 2, DARK)
                    else:
                        put_raw(px + x_sign, ky, DARK)
                        put_raw(px, ky + 2, DARK)
                    put_raw(px + x_sign, ky - 1 if lift else ky, DARK)
                    tip_xy = (px, ky)
                    blade_pts.append((px, ky))
                else:
                    put_raw(px, by - 1, WHITE)
                    put_raw(px, by, CYAN)
                    put_raw(px, by + 1, DARK)
                    blade_pts.extend([(px, by - 1), (px, by)])
                    if is_last:
                        tip_xy = (px, by - 1)

    if bright_glove:
        draw_bright_gloved_fist_96(layer, fist_x, fist_y)

    return tip_xy, blade_pts


def draw_tapered_crescent_bezier(layer, p0, p1, p2, p3, max_width=5.4, white_width=1.8, max_x=92, outward_sign=1):
    """
    Draw a razor-tapered crescent wave along cubic Bezier (p0 -> p3):
    - Inner leading side: pure #FFFFFF core
    - Outer trailing side: glowing #00F0FF smear tapering to sharp needles at both ends
    - outward_sign=+1 -> clockwise downward arc (+ty, -tx); -1 -> counter-clockwise upward arc (-ty, +tx)
    """
    CYAN = (0, 240, 255, 255)
    WHITE = (255, 255, 255, 255)

    samples = 300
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
        i0 = max(0, i - 2)
        i1 = min(samples - 1, i + 2)
        tx = pts[i1][0] - pts[i0][0]
        ty = pts[i1][1] - pts[i0][1]
        tlen = max(1e-5, math.hypot(tx, ty))
        tx /= tlen
        ty /= tlen
        out_x = outward_sign * ty
        out_y = outward_sign * (-tx)

        env = (math.sin(u * math.pi) ** 0.90) * (0.45 + 0.72 * math.sin(u * math.pi * 0.80))
        total_w = max_width * env
        white_w = white_width * env

        steps_n = max(2, int(math.ceil(total_w * 2)))
        for k in range(steps_n + 1):
            d = (k / steps_n) * total_w
            qx = int(round(px + out_x * d))
            qy = int(round(py + out_y * d))
            if 2 <= qx <= max_x and 2 <= qy <= 58:
                if d <= white_w and u >= 0.12:
                    layer[qy, qx] = WHITE
                elif layer[qy, qx, 3] == 0 or tuple(layer[qy, qx]) != WHITE:
                    layer[qy, qx] = CYAN


def draw_downward_slash_arc_vfx(layer, head_x, head_y, tip_xy):
    """
    F1 (Instant Downward Slash Impact):
    Starts needle-thin overhead above helmet, sweeps boldly forward/downward through empty front air,
    and tapers cleanly to a sharp downward needle cusp latching onto the -26.5 deg lower blade tip.
    Inner edge = #FFFFFF core, outer trailing edge = #00F0FF glow, max_x <= 92 (>=3px border margin).
    """
    tx, ty = tip_xy
    p0 = (head_x, max(4.0, head_y))
    p1 = (min(82.0, head_x + 42.0), max(5.0, head_y + 1.0))
    p2 = (min(91.5, tx + 15.0), 25.0)
    p3 = (float(tx) + 1.0, float(ty))
    draw_tapered_crescent_bezier(layer, p0, p1, p2, p3, max_width=5.8, white_width=2.0, max_x=92, outward_sign=1)


def draw_downward_follow_streaks_vfx(layer, tip_xy):
    """
    F2 (Downward Follow-Thru & Sparks):
    3 crisp -26.5 deg (2:1) diagonal cyan/white afterimage streaks around lower blade tip
    + 3 1px cyan/white spark particles.
    """
    h, w, _ = layer.shape
    CYAN = (0, 240, 255, 255)
    CYAN_DIM = (20, 195, 225, 220)
    WHITE = (255, 255, 255, 255)

    tx, ty = int(round(tip_xy[0])), int(round(tip_xy[1]))
    # 3 downward 2:1 diagonal afterimage streaks (+2px X, +1px Y per step)
    streaks = [
        (tx - 6, ty - 7, 6, CYAN_DIM),
        (tx + 2, ty - 2, 6, WHITE),
        (tx - 2, ty + 3, 5, CYAN),
    ]
    for sx, sy, n_steps, col in streaks:
        for s in range(n_steps):
            for ox in (0, 1):
                px = sx + s * 2 + ox
                py = sy + s
                if 2 <= px <= 92 and 2 <= py <= 58:
                    layer[py, px] = col if s < n_steps - 1 else CYAN_DIM

    sparks = [
        (tx - 4, ty - 9, CYAN),
        (tx + 8, ty - 4, WHITE),
        (tx + 4, ty + 6, CYAN),
    ]
    for px, py, col in sparks:
        if 2 <= px <= 92 and 2 <= py <= 58:
            layer[py, px] = col


def draw_sheath_glint_vfx(layer, gx, gy):
    """
    F5 Snap Sheath: crisp 3x3px cross sparkle (#FFFFFF center + #00F0FF 4 cardinal tips)
    placed strictly over the waist Tsuba without covering CROW's gloved hand.
    """
    WHITE = (255, 255, 255, 255)
    CYAN = (0, 240, 255, 255)
    cx, cy = int(round(gx)), int(round(gy))
    if 0 <= cx < 96 and 0 <= cy < 64:
        layer[cy, cx] = WHITE
    for ox, oy in [(-1, 0), (1, 0), (0, -1), (0, 1)]:
        px, py = cx + ox, cy + oy
        if 0 <= px < 96 and 0 <= py < 64:
            layer[py, px] = CYAN


def ground_frame_to_row(canvas, target_row=62):
    """Shift frame vertically so the lowest opaque character pixel rests strictly on target_row (0px CONTACT)."""
    ys = np.where(canvas[:, :, 3] > 0)[0]
    if len(ys) == 0:
        return canvas
    cur_max = int(ys.max())
    delta = target_row - cur_max
    if delta == 0:
        return canvas
    out = np.zeros_like(canvas)
    if delta > 0:
        out[delta:, :, :] = canvas[:-delta, :, :]
    else:
        out[:delta, :, :] = canvas[-delta:, :, :]
    return out


def build_slash_1_sheet(crow_dir):
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)

    torso_katana = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    torso_empty = np.array(Image.open(os.path.join(crow_dir, "Torso_EmptyScabbard.png")).convert("RGBA"))
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))
    katana_img = np.array(Image.open(os.path.join(crow_dir, "Katana_Drawn.png")).convert("RGBA"))
    left_arm_img = np.array(Image.open(os.path.join(crow_dir, "LeftArm_Combat.png")).convert("RGBA"))

    pelvis_x = 32.0  # Aligned with slice pivot (32 / 96 = 0.3333333)
    base_hip_y = 36.0

    # 5-frame Katana ZERO Instant Downward Cleave sequence (위 -> 앞 -> 아래 즉발 내려베기):
    # F1 instant overhead-to-low slash (-26.5°) -> F2 follow-thru+sparks -> F3 low zanshin -> F4/F5 fixed v4 sheath align & glint
    specs = [
        ("F1 Down Slash",   False, +4.0, +3.0, 34.0, -24.0,  +54.0, +14.0,  +60.0, -76.0,   0.0,  -50.0,  -6.0, +42.0, -62.0, "down_2_1_cut_down", 11, "arc_down"),
        ("F2 Follow-Thru",  False, +4.0, +3.0, 32.0, -22.0,  +52.0, +16.0,  +58.0, -74.0,   0.0,  -48.0,  -8.0, +40.0, -58.0, "down_2_1_cut_down", 11, "streak_down"),
        ("F3 Low Zanshin",  False, +2.0, +1.0, 20.0, -15.0,  +38.0, +26.0,  +44.0, -56.0,   0.0,  -34.0, -18.0, +20.0, -15.0, "down_2_1_cut_down", 11, "none"),
        ("F4 Sheath Align", False, +1.0,  0.0, 10.0,  -8.0,  +42.0, +46.0,  +28.0, -32.0,   0.0,  -20.0, -18.0, +10.0,  -6.0, "sheath_2_1",         8, "none"),
        ("F5 Snap Sheath",  True,   0.0,  0.0,  4.0,  -2.0,  +14.0, +28.0,  +18.0, -14.0,   0.0,  -14.0, -16.0,   0.0,  None, None,                 0, "glint"),
    ]

    frames = []
    for idx, (label, is_sheathed, p_dx, p_dy, t_deg, h_deg, r_sh, r_el, rt, rk, rf, lt, lk, lf, l_arm, kat_mode, kat_steps, vfx) in enumerate(specs):
        canvas = np.zeros((64, 96, 4), dtype=np.uint8)
        hip_x = pelvis_x + p_dx
        hip_y = base_hip_y + p_dy

        torso_src = torso_katana if is_sheathed else torso_empty

        # 1. Left combat arm behind torso (when unsheathed)
        if l_arm is not None:
            draw_left_combat_arm_96(canvas, left_arm_img, pelvis_x, p_dx, p_dy, t_deg, l_arm)

        # 2. Far-side Left Leg (back push/support leg)
        l_hx = hip_x - 1.0 + (-2.0 if lt < -30 else 0.0)
        l_hy = hip_y + (0.5 if lt < -35 else 0.0)
        draw_leg_3joint(canvas, l_hx, l_hy, lt, lk, lf, is_front_leg=False, pal=pal, thigh_len=11.5, calf_len=11.5)

        # 3. Torso + Head
        welded_sh_x, welded_sh_y = stamp_torso_and_head_96(
            canvas, torso_src, head_img, pelvis_x, p_dx, p_dy, t_deg, h_deg
        )

        # 4. Camera-side Right Leg (front lunge/knee-bent leg)
        r_hx = hip_x + 1.5 + (1.5 if rt > 45 else 0.0)
        r_hy = hip_y + (1.0 if rt > 50 else 0.0)
        draw_leg_3joint(canvas, r_hx, r_hy, rt, rk, rf, is_front_leg=True, pal=pal, thigh_len=11.5, calf_len=11.5)

        # 5. Right 2-stage Arm + fist
        reach_u = 10.6 if r_sh > 60 else 9.6
        reach_f = 10.0 if r_sh > 60 else 8.8
        fist_x, fist_y = draw_right_arm_96(canvas, welded_sh_x, welded_sh_y, r_sh, r_el, upper_len=reach_u, fore_len=reach_f)

        # 6. Quantize character to authentic crow_clean_64 palette BEFORE overlaying crisp 2:1 Katana + VFX
        canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

        # 7. Draw zero-distortion integer 2:1 katana
        tip_xy = (fist_x, fist_y)
        blade_pts = []
        if not is_sheathed and kat_mode is not None:
            tip_xy, blade_pts = draw_diagonal_2_1_katana(
                canvas,
                fist_x,
                fist_y,
                mode=kat_mode,
                blade_steps=kat_steps,
                handle_steps=2,
                bright_glove=(kat_mode == "sheath_2_1"),
            )

        # 8. Ground character strictly to row y=62 (0px CONTACT) BEFORE adding VFX
        ys_char = np.where(canvas[:, :, 3] > 0)[0]
        delta_y = 62 - int(ys_char.max())
        canvas = ground_frame_to_row(canvas, target_row=62)

        adj_tip_xy = (tip_xy[0], tip_xy[1] + delta_y)
        adj_blade_pts = [(bx, by + delta_y) for (bx, by) in blade_pts]

        # 9. Overlay Instant Downward Crescent VFX / Follow Streaks+Sparks / 3x3 Cross Glint
        if vfx == "arc_down":
            draw_downward_slash_arc_vfx(canvas, 34.0, 5.0, adj_tip_xy)
        elif vfx == "streak_down":
            draw_downward_follow_streaks_vfx(canvas, adj_tip_xy)
        elif vfx == "glint":
            draw_sheath_glint_vfx(canvas, pelvis_x + 7.5, hip_y + delta_y - 4.0)

        frames.append(canvas)

    # Assemble 480x64 sheet (5 frames of 96x64)
    sheet_w = 5 * 96  # 480
    sheet = np.zeros((64, sheet_w, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * 96:(i + 1) * 96, :] = fr

    out_sheet = os.path.join(crow_dir, "Sheets", "CROW_Slash_1.png")
    Image.fromarray(sheet, "RGBA").save(out_sheet)
    print(f"Saved {out_sheet} ({sheet_w}x64, 5 frames of 96x64)")

    # Build 4x Nearest-Neighbor inspection sheet (1920x256)
    scale = 4
    out_w, out_h = sheet_w * scale, 64 * scale  # 1920 x 256
    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            bg[y, x] = [38, 42, 52, 255] if ((x // 16) + (y // 16)) % 2 == 0 else [48, 53, 66, 255]
    prev = Image.fromarray(bg, "RGBA")

    ground_row = 62
    ground_line_y = (ground_row + 1) * scale - 1  # 251
    d_bg = ImageDraw.Draw(prev)
    d_bg.rectangle([(0, ground_line_y + 1), (out_w - 1, out_h - 1)], fill=(24, 28, 36, 255))
    d_bg.line([(0, ground_line_y), (out_w - 1, ground_line_y)], fill=(0, 230, 180, 255), width=2)

    prev.alpha_composite(Image.fromarray(sheet, "RGBA").resize((out_w, out_h), Image.NEAREST), (0, 0))
    draw = ImageDraw.Draw(prev)

    badge_specs = [
        ("F1 Down Slash",   "2:1 -26.5 | T+34 H-24", "Arm+54/+14 | Down Arc"),
        ("F2 Follow-Thru",  "2:1 -26.5 | T+32 H-22", "Arm+52/+16 | Sparks"),
        ("F3 Low Zanshin",  "2:1 -26.5 | T+20 H-15", "Arm+38/+26 | Low Guard"),
        ("F4 Sheath Align", "2:1 180° | T+10 H-8",   "Arm+42/+88 | Grip Hilt"),
        ("F5 Snap Sheath",  "Sheathed | T+4 H-2",    "Arm+14/+28 | 3x3 Glint"),
    ]

    for f in range(5):
        fx = f * (96 * scale)  # f * 384
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(110, 125, 150, 255), width=2)

        # Vertical pelvis center line (32px * 4 = 128px from frame left)
        px_line = fx + 32 * scale
        draw.line([(px_line, 0), (px_line, ground_line_y)], fill=(90, 140, 190, 90), width=1)

        ys, xs = np.where(frames[f][:, :, 3] > 0)
        print(f"Slash F{f+1}: x[{xs.min()}..{xs.max()}] y[{ys.min()}..{ys.max()}]")

        title, s1, s2 = badge_specs[f]
        draw.rectangle([(fx + 3, 3), (fx + 106, 42)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
        draw.text((fx + 5, 5), title, fill=(80, 245, 255, 255))
        draw.text((fx + 5, 17), s1, fill=(210, 225, 245, 255))
        draw.text((fx + 5, 29), s2, fill=(185, 205, 230, 255))

        draw.rectangle([(fx + 4, ground_line_y - 18), (fx + 96, ground_line_y - 3)], fill=(16, 20, 28, 210))
        draw.text((fx + 8, ground_line_y - 16), "CONTACT (0px)", fill=(0, 230, 180, 255))

    out_prev = os.path.join(crow_dir, "preview_slash_1_v5.png")
    prev.save(out_prev)
    print(f"Saved 4x preview: {out_prev} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_slash_1_sheet(crow_dir)
