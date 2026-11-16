import os
import math
import numpy as np
from PIL import Image, ImageDraw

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

# High-chroma cyan ramp matching CrowVisorAccentSprite.shader (_ChromaThreshold = 0.11)
# Every non-white color maintains min(G-R, B-R)/255 >= 0.22 so Dash/Combo color shifts work uniformly.
WHITE     = (255, 255, 255, 255)
ICE_CYAN  = (130, 248, 255, 255)
NEON_CYAN = (0,   225, 255, 255)
MID_CYAN  = (0,   168, 206, 255)
DEEP_CYAN = (0,   112, 146, 255)
INDIGO_C  = (4,   64,  86,  245)


def _put_vfx(layer, x, y, col, char_mask=None, only_empty=False, keep_brighter=True):
    h, w, _ = layer.shape
    if not (1 <= x <= w - 3 and 2 <= y <= h - 6):  # keeps y <= 58 (no ground sparks), x <= 93
        return
    if only_empty and char_mask is not None and char_mask[y, x]:
        return
    if keep_brighter and layer[y, x, 3] > 0:
        cur = tuple(layer[y, x])
        if cur == WHITE:
            return
        if cur == ICE_CYAN and col not in (WHITE, ICE_CYAN):
            return
        if cur == NEON_CYAN and col in (MID_CYAN, DEEP_CYAN, INDIGO_C):
            return
        if cur == MID_CYAN and col in (DEEP_CYAN, INDIGO_C):
            return
    layer[y, x] = col


def _draw_starburst(layer, cx, cy, arm_x, arm_y, col_core=WHITE, col_tip=NEON_CYAN, char_mask=None, only_empty=False):
    _put_vfx(layer, cx, cy, col_core, char_mask, only_empty, keep_brighter=False)
    for dx in range(-arm_x, arm_x + 1):
        c = col_core if abs(dx) <= arm_x // 2 else col_tip
        _put_vfx(layer, cx + dx, cy, c, char_mask, only_empty, keep_brighter=False)
    for dy in range(-arm_y, arm_y + 1):
        c = col_core if abs(dy) <= arm_y // 2 else col_tip
        _put_vfx(layer, cx, cy + dy, c, char_mask, only_empty, keep_brighter=False)
    for ox, oy in [(-1, -1), (1, -1), (-1, 1), (1, 1)]:
        _put_vfx(layer, cx + ox, cy + oy, col_tip, char_mask, only_empty, keep_brighter=True)


def _draw_shred_spike(layer, sx, sy, length, dir_x=-1, tilt_y=0.0, char_mask=None, only_empty=True):
    for i in range(length):
        t = i / max(1, length - 1)
        px = int(round(sx + dir_x * i))
        py = int(round(sy + tilt_y * i))
        c = ICE_CYAN if t < 0.18 else (NEON_CYAN if t < 0.42 else (MID_CYAN if t < 0.72 else DEEP_CYAN))
        _put_vfx(layer, px, py, c, char_mask, only_empty, keep_brighter=True)
        if t < 0.32 and i % 2 == 0:
            _put_vfx(layer, px, py - 1 if sy < 30 else py + 1, DEEP_CYAN, char_mask, only_empty, keep_brighter=True)


def _sweep_katana_crescent(
    layer, p0, p1, p2, p3,
    max_out_w=7.5, core_w=2.8, ice_w=4.6,
    shred_specs=None, u_min=0.0, u_max=1.0,
    char_mask=None, only_empty=False, outward_sign=1
):
    samples = 380
    pts = []
    for i in range(samples):
        u = i / (samples - 1)
        m = 1.0 - u
        px = (m ** 3) * p0[0] + 3 * (m ** 2) * u * p1[0] + 3 * m * (u ** 2) * p2[0] + (u ** 3) * p3[0]
        py = (m ** 3) * p0[1] + 3 * (m ** 2) * u * p1[1] + 3 * m * (u ** 2) * p2[1] + (u ** 3) * p3[1]
        pts.append((px, py))

    for i in range(samples):
        u = i / (samples - 1)
        if u < u_min or u > u_max:
            continue
        px, py = pts[i]
        i0 = max(0, i - 3)
        i1 = min(samples - 1, i + 3)
        tx = pts[i1][0] - pts[i0][0]
        ty = pts[i1][1] - pts[i0][1]
        tlen = max(1e-5, math.hypot(tx, ty))
        tx /= tlen
        ty /= tlen
        out_x = outward_sign * ty
        out_y = outward_sign * (-tx)

        local_u = (u - u_min) / max(1e-5, u_max - u_min)
        env = (math.sin(local_u * math.pi) ** 0.78) * (0.42 + 0.82 * math.sin(local_u * math.pi * 0.85))
        jag = 1.0 + 0.34 * math.sin(u * 44.0) * math.cos(u * 17.0)
        out_thick = max(0.7, max_out_w * env)
        in_trail = max(0.5, max_out_w * 0.48 * env * jag)

        steps_r = max(4, int(math.ceil((out_thick + in_trail) * 2.2)))
        for k in range(steps_r + 1):
            d = -in_trail + (out_thick + in_trail) * (k / steps_r)
            qx = int(round(px + out_x * d))
            qy = int(round(py + out_y * d))
            dist_from_front = out_thick - d
            if dist_from_front <= core_w * env and local_u >= 0.08:
                _put_vfx(layer, qx, qy, WHITE, char_mask, only_empty, keep_brighter=False)
            elif dist_from_front <= ice_w * env and local_u >= 0.05:
                _put_vfx(layer, qx, qy, ICE_CYAN, char_mask, only_empty, keep_brighter=True)
            elif d >= -in_trail * 0.42:
                _put_vfx(layer, qx, qy, NEON_CYAN, char_mask, only_empty, keep_brighter=True)
            elif d >= -in_trail * 0.78:
                _put_vfx(layer, qx, qy, MID_CYAN, char_mask, only_empty, keep_brighter=True)
            else:
                _put_vfx(layer, qx, qy, DEEP_CYAN, char_mask, only_empty, keep_brighter=True)

    if shred_specs:
        for u_pos, ln, dy_t in shred_specs:
            idx = int(round(u_pos * (samples - 1)))
            sx, sy = pts[idx]
            _draw_shred_spike(layer, sx - 1, sy, ln, dir_x=-1, tilt_y=dy_t, char_mask=char_mask, only_empty=True)


def apply_afterimage_and_speed_lines(layer, char_snapshot):
    """
    F1 Dragon Issen Echoes & Speed Lines (drawn strictly behind CROW silhouette):
    - Primary ghost at -8px (48% alpha Neon Cyan) + faint secondary ghost at -15px (24% alpha Deep Cyan)
    - 5 sharp multi-tier horizontal speed streaks behind CROW
    """
    h, w, _ = layer.shape
    for shift_x, rgb_a in [(-8, (0, 225, 255, 122)), (-15, (0, 128, 165, 62))]:
        for y in range(h):
            for x in range(1, w):
                sx = x - shift_x
                if 0 <= sx < w and char_snapshot[y, sx, 3] > 0 and layer[y, x, 3] == 0:
                    layer[y, x] = rgb_a

    streaks = [
        (14, 4, 28, MID_CYAN),
        (22, 2, 31, NEON_CYAN),
        (31, 1, 29, ICE_CYAN),
        (40, 3, 25, MID_CYAN),
        (50, 2, 27, NEON_CYAN),
    ]
    for sy, x0, x1, col in streaks:
        for x in range(x0, x1 + 1):
            if 1 <= x < w - 2 and char_snapshot[sy, x, 3] == 0:
                layer[sy, x] = col


def draw_issen_flashy_slash_vfx(layer, body_only_snap, fist_x, y_line=31):
    """
    F1 Ultra-Flashy Dragon Issen Slash VFX:
    1) Bold Katana ZERO curved tapered crescent wave sweeping cleanly overhead -> far forward -> lower cusp
       (tapers to needle tips inside canvas margins without flat top border clipping)
    2) Jagged horizontal wind-shear shred spikes whipping back from the crescent
    3) Subtle forward cyan aftershock ripple nestled inside the main crescent belly (clean of CROW's visor/chin)
    4) Blazing horizontal Issen pierce lance extending seamlessly from the white blade edge through x=93
    5) Impact starburst flare & sharp neon rim sparks (staying above y=58, zero ground sparks)
    """
    char_mask = body_only_snap[:, :, 3] > 0

    # 1. Secondary inner cyan shockwave ripple cleanly inside the front arc (clear of helmet/chin)
    _sweep_katana_crescent(
        layer,
        (46.0, 12.0), (80.0, 14.0), (81.0, 44.0), (54.0, 47.0),
        max_out_w=1.9, core_w=0.5, ice_w=1.1,
        u_min=0.14, u_max=0.86,
        char_mask=char_mask, only_empty=True, outward_sign=1,
    )

    # 2. Mega forward-sweeping Katana ZERO crescent slash + wind-shear shred spikes
    # p0=(18, 9), p1=(88, 6) keeps upper razor edge curving inside y>=3 without clipping at y=2
    shreds_f1 = [
        (0.19, 11, -0.04), (0.26, 16, -0.02), (0.34, 21, -0.01),
        (0.42, 25,  0.00), (0.50, 27,  0.00), (0.58, 24,  0.01),
        (0.66, 19,  0.03), (0.74, 14,  0.04), (0.82, 10,  0.05),
    ]
    _sweep_katana_crescent(
        layer,
        (18.0, 9.0), (88.0, 6.0), (96.0, 48.0), (49.0, 54.0),
        max_out_w=6.8, core_w=2.4, ice_w=4.1,
        shred_specs=shreds_f1,
        char_mask=char_mask, only_empty=False, outward_sign=1,
    )

    # 3. Sleek overhead whip ribbon feeding cleanly from back-left (x=8) into upper crescent curve
    for i in range(120):
        u = i / 119.0
        px = int(round(8 + u * 34))
        py = int(round(12 - 4.5 * math.sin(u * math.pi * 0.65)))
        col = WHITE if u > 0.78 else (ICE_CYAN if u > 0.45 else NEON_CYAN)
        _put_vfx(layer, px, py, col, char_mask=char_mask, only_empty=True, keep_brighter=True)

    # 4. Blazing horizontal Issen pierce lance aligned strictly to blade WHITE edge (y_line + 1) -> x=93
    fx_i = int(round(fist_x))
    blade_edge_y = y_line + 1
    for x in range(4, 94):
        if x < fx_i - 2:
            if not char_mask[blade_edge_y, x]:
                _put_vfx(layer, x, blade_edge_y, NEON_CYAN if x >= 14 else MID_CYAN, char_mask, True, True)
        elif x <= 90:
            _put_vfx(layer, x, blade_edge_y, WHITE, keep_brighter=False)
            if x >= fx_i + 15:
                _put_vfx(layer, x, blade_edge_y - 1, ICE_CYAN, keep_brighter=True)
                _put_vfx(layer, x, blade_edge_y + 1, ICE_CYAN, keep_brighter=True)
        else:
            _put_vfx(layer, x, blade_edge_y, ICE_CYAN if x <= 92 else NEON_CYAN, keep_brighter=False)

    # 5. High-contrast impact starburst bursting at front crescent crest + rim sparks
    _draw_starburst(layer, 87, blade_edge_y, arm_x=6, arm_y=6, col_core=WHITE, col_tip=NEON_CYAN)
    for sx, sy, col in [
        (56, 6, NEON_CYAN), (74, 11, WHITE), (90, 19, ICE_CYAN),
        (92, blade_edge_y - 5, WHITE), (91, blade_edge_y + 5, NEON_CYAN),
        (78, 46, ICE_CYAN), (62, 52, NEON_CYAN), (44, 55, MID_CYAN),
    ]:
        _put_vfx(layer, sx, sy, col, keep_brighter=False)


def draw_dash_flashy_sweep_follow_vfx(layer, body_only_snap, y_line=31):
    """
    F2 Explosive Shatter Shockwave & Sonic Tear Ribbons (after CROW whips blade behind waist):
    - Expanding fractured crescent shards sweeping forward (no floor contact, y <= 55)
    - Long multi-tone horizontal sonic cut streaks drawn cleanly behind/ahead of CROW (never stabbing chest)
    - Secondary starburst + crisp 3x3 cross sparks & ember shards
    """
    char_mask = body_only_snap[:, :, 3] > 0

    # 1. Fractured outer shockwave arc shards expanding forward toward x=92
    for u0, u1 in [(0.06, 0.27), (0.35, 0.65), (0.73, 0.92)]:
        _sweep_katana_crescent(
            layer,
            (38.0, 7.0), (95.0, 9.0), (96.0, 49.0), (54.0, 55.0),
            max_out_w=3.2, core_w=1.1, ice_w=2.0,
            u_min=u0, u_max=u1,
            char_mask=char_mask, only_empty=True, outward_sign=1,
        )

    # 2. Fast sonic wind-shear tear streaks cleanly separated from torso/chest pixels
    for sy, x0, x1, col in [
        (14, 12, 34, DEEP_CYAN),
        (16, 56, 84, NEON_CYAN),
        (22, 18, 42, MID_CYAN),
        (23, 52, 89, ICE_CYAN),
        (y_line, 6, 30, NEON_CYAN),
        (y_line, 52, 92, WHITE),
        (y_line + 7, 14, 38, MID_CYAN),
        (y_line + 8, 54, 86, NEON_CYAN),
        (46, 22, 46, DEEP_CYAN),
        (47, 58, 79, MID_CYAN),
    ]:
        for x in range(x0, x1 + 1):
            is_tail = (x - x0) < max(3, (x1 - x0) // 4)
            c = DEEP_CYAN if is_tail and col != WHITE else (ICE_CYAN if is_tail and col == WHITE else col)
            _put_vfx(layer, x, sy, c, char_mask=char_mask, only_empty=True, keep_brighter=True)

    # 3. Secondary starburst & flying diamond/cross sparks
    _draw_starburst(layer, 89, y_line, arm_x=4, arm_y=3, col_core=WHITE, col_tip=NEON_CYAN)
    for sx, sy, col in [(73, 11, ICE_CYAN), (84, 18, WHITE), (83, 41, WHITE), (70, 51, NEON_CYAN)]:
        _draw_starburst(layer, sx, sy, arm_x=1, arm_y=1, col_core=col, col_tip=MID_CYAN)

    for sx, sy, col in [(62, 7, MID_CYAN), (92, 24, NEON_CYAN), (92, 36, ICE_CYAN), (54, 54, DEEP_CYAN)]:
        _put_vfx(layer, sx, sy, col, keep_brighter=False)


def draw_f3_residual_embers(layer):
    """F3 Compact Align: subtle dissipating cyan air embers on far right while sheathing."""
    for sx, sy, col in [
        (72, 14, DEEP_CYAN), (84, 21, MID_CYAN),
        (88, 29, ICE_CYAN), (89, 29, NEON_CYAN),
        (81, 38, MID_CYAN), (69, 46, DEEP_CYAN),
    ]:
        _put_vfx(layer, sx, sy, col, keep_brighter=False)


def build_dash_slash_sheet(crow_dir):
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)

    torso_katana = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    torso_empty = np.array(Image.open(os.path.join(crow_dir, "Torso_EmptyScabbard.png")).convert("RGBA"))
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))
    left_arm_img = np.array(Image.open(os.path.join(crow_dir, "LeftArm_Combat.png")).convert("RGBA"))

    pelvis_x = 32.0
    base_hip_y = 36.0

    # Universal Ground + Air 4-frame Dragon Issen SLASH sequence:
    # F1: Forward Issen Cut + Mega Katana ZERO Crescent + Wind Shreds + Pierce Lance + Double Afterimage
    # F2: Whipped-back Finish + Fractured Crescent Shockwave + Sonic Tear Ribbons + Star Sparks
    # F3: Compact Knee-Bent 180° Sheath Align + Fading Air Embers
    # F4: Ready Snap Sheath + 3x3 Tsuba Glint
    specs = [
        ("F1 Issen Cut",     False, +3.0, +4.0, 42.0, -30.0,  +86.0,  +4.0,  +60.0, -82.0,  +5.0,  -56.0, -10.0, +35.0, -58.0, "horiz_0",               11, False, "issen"),
        ("F2 Sweep Finish",  False, +3.0, +3.0, 30.0, -22.0,  -54.0, +16.0,  +58.0, -78.0,  +5.0,  -52.0, -12.0, +32.0, +16.0, "back_horiz_0_cut_down",  9, True,  "streaks"),
        ("F3 Compact Align", False, +1.0, +2.0, 18.0, -14.0,  +42.0, +46.0,  +34.0, -44.0,   0.0,  -24.0, -22.0, +12.0,  -6.0, "sheath_2_1",             8, True,  "embers"),
        ("F4 Snap Sheath",   True,   0.0, +1.0, 10.0,  -8.0,  +16.0, +30.0,  +28.0, -36.0,   0.0,  -20.0, -20.0, +10.0,  None,  None,                     0, False, "glint"),
    ]

    frames = []
    for idx, (label, is_sheathed, p_dx, p_dy, t_deg, h_deg, r_sh, r_el, rt, rk, rf, lt, lk, lf, l_arm, kat_mode, kat_steps, bright_glv, vfx) in enumerate(specs):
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

        reach_u = 10.6 if r_sh > 60 else (10.0 if r_sh < -30 else 9.6)
        reach_f = 10.0 if r_sh > 60 else (9.2 if r_sh < -30 else 8.8)
        fist_x, fist_y = draw_right_arm_96(canvas, welded_sh_x, welded_sh_y, r_sh, r_el, upper_len=reach_u, fore_len=reach_f)

        canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

        if not is_sheathed and kat_mode is not None:
            draw_diagonal_2_1_katana(
                canvas,
                fist_x,
                fist_y,
                mode=kat_mode,
                blade_steps=kat_steps,
                handle_steps=2,
                bright_glove=bright_glv,
            )

        ys_char = np.where(canvas[:, :, 3] > 0)[0]
        delta_y = 62 - int(ys_char.max())
        canvas = ground_frame_to_row(canvas, target_row=62)

        if vfx == "issen":
            body_snap = canvas.copy()
            apply_afterimage_and_speed_lines(canvas, body_snap)
            draw_issen_flashy_slash_vfx(canvas, body_snap, fist_x, y_line=int(round(fist_y + delta_y)))
            # Keep outstretched horizontal sword & gloved fist razor-crisp on top of inner arc glow
            draw_diagonal_2_1_katana(
                canvas,
                fist_x,
                fist_y + delta_y,
                mode=kat_mode,
                blade_steps=kat_steps,
                handle_steps=2,
                bright_glove=bright_glv,
            )
        elif vfx == "streaks":
            body_snap = canvas.copy()
            draw_dash_flashy_sweep_follow_vfx(canvas, body_snap, y_line=int(round(welded_sh_y + delta_y + 2)))
        elif vfx == "embers":
            draw_f3_residual_embers(canvas)
        elif vfx == "glint":
            draw_sheath_glint_vfx(canvas, pelvis_x + 7.5, hip_y + delta_y - 4.0)

        frames.append(canvas)

    # Assemble 384x64 sheet (4 frames of 96x64)
    sheet_w = 4 * 96
    sheet = np.zeros((64, sheet_w, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * 96:(i + 1) * 96, :] = fr

    out_sheet = os.path.join(crow_dir, "Sheets", "CROW_DashSlash.png")
    Image.fromarray(sheet, "RGBA").save(out_sheet)
    print(f"Saved {out_sheet} ({sheet_w}x64, 4 frames of 96x64)")

    # Build 4x Nearest-Neighbor preview (1536x256)
    scale = 4
    out_w, out_h = sheet_w * scale, 64 * scale
    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            bg[y, x] = [34, 38, 48, 255] if ((x // 16) + (y // 16)) % 2 == 0 else [44, 49, 62, 255]
    prev = Image.fromarray(bg, "RGBA")

    ground_base = 62
    ground_line_y = (ground_base + 1) * scale - 1  # 251
    d_bg = ImageDraw.Draw(prev)
    d_bg.rectangle([(0, ground_line_y + 1), (out_w - 1, out_h - 1)], fill=(22, 26, 34, 255))
    d_bg.line([(0, ground_line_y), (out_w - 1, ground_line_y)], fill=(0, 230, 180, 255), width=2)

    prev.alpha_composite(Image.fromarray(sheet, "RGBA").resize((out_w, out_h), Image.NEAREST), (0, 0))
    draw = ImageDraw.Draw(prev)

    badge_specs = [
        ("F1 Issen Cut",     "Crescent + Shreds",    "Starburst + 2x Ghost"),
        ("F2 Sweep Finish",  "Shatter Arc + Tears",  "Back 0° | Star Sparks"),
        ("F3 Compact Align", "2:1 180° | T+18 H-14", "Knee+34/-44 | Embers"),
        ("F4 Snap Sheath",   "Sheathed | T+10 H-8",  "Agile Knees | 3x3 Glint"),
    ]

    for f in range(4):
        fx = f * (96 * scale)
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(110, 125, 150, 255), width=2)
        px_line = fx + 32 * scale
        draw.line([(px_line, 0), (px_line, ground_line_y)], fill=(90, 140, 190, 90), width=1)

        ys, xs = np.where(frames[f][:, :, 3] > 0)
        print(f"DashSlash F{f+1}: x[{xs.min()}..{xs.max()}] y[{ys.min()}..{ys.max()}]")

        title, s1, s2 = badge_specs[f]
        draw.rectangle([(fx + 3, 3), (fx + 132, 42)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
        draw.text((fx + 5, 5), title, fill=(80, 245, 255, 255))
        draw.text((fx + 5, 17), s1, fill=(210, 225, 245, 255))
        draw.text((fx + 5, 29), s2, fill=(185, 205, 230, 255))

        draw.rectangle([(fx + 4, ground_line_y - 18), (fx + 114, ground_line_y - 3)], fill=(16, 20, 28, 210))
        draw.text((fx + 8, ground_line_y - 16), "ALIGNED (0px)", fill=(0, 230, 180, 255))

    out_prev = os.path.join(crow_dir, "preview_dash_slash_v1.png")
    prev.save(out_prev)
    print(f"Saved 4x preview: {out_prev} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_dash_slash_sheet(crow_dir)
