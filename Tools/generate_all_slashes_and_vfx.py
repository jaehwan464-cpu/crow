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
    draw_tapered_crescent_bezier,
)


def render_body_slash_sequence(crow_dir, sheet_name, specs, preview_badges):
    """
    Build a 5-frame (480x64, 96x64/frame) body-only slash sprite sheet without baked crescent VFX waves
    (so rotating CROW_Slash_VFX handles exact 360° mouse-aim arcs cleanly).
    Retains crisp sword poses, optional subtle 1px blade-tip glint/sparks, Zanshin, Sheath Align,
    and Snap Sheath 3x3 Tsuba glint.
    """
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)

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

        canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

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
            # Subtle 1px blade-tip flash without competing against rotating CROW_Slash_VFX
            for ox, oy, col in [(2, -1, CYAN), (3, 1, WHITE)]:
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
    return sheet, preview_badges


def build_slash_vfx_sheet(crow_dir):
    """
    Build mega-flashy Katana ZERO-style CROW_Slash_VFX.png (640x96, 5 frames of 128x96):
    Pivot at (32, 48) -> norm (0.25, 0.50), PPU=32 (4.0m wide x 3.0m tall) so the huge asymmetrical
    crescent wraps across CROW's shoulder/torso & blasts forward ~2.5m with jagged wind shreds,
    5-tone neon contrast (#FFFFFF -> #96FCFF -> #00F0FF -> #0082DB -> #122E8C + tiny #D838FF rim sparks),
    impact star-flare, secondary ripple arcs, and fracturing shards.
    """
    W, H = 128, 96
    # Every non-white color maintains sRGB min(G-R, B-R) >= 0.22 (> shader _ChromaThreshold 0.11)
    # with staggered value levels (origVal ~0.32 -> 1.0) so DashSlash shader preserves multi-tier shading
    # across all 4 charge states (Neon Cyan -> Violet -> Orange -> Blood Red)!
    WHITE = (255, 255, 255, 255)
    ICE_CYAN = (140, 248, 255, 255)
    NEON_CYAN = (0, 196, 214, 255)
    DEEP_CYAN = (0, 122, 145, 255)
    INDIGO = (4, 64, 82, 240)
    MAG_SPARK = (0, 165, 190, 245)

    def put(buf, x, y, col, keep_brighter=True):
        if 1 <= x < W - 1 and 1 <= y < H - 1:
            if keep_brighter and buf[y, x, 3] > 0:
                # Never overwrite pure WHITE core with darker glow layers
                if tuple(buf[y, x]) == WHITE:
                    return
                if tuple(buf[y, x]) == ICE_CYAN and col not in (WHITE, ICE_CYAN):
                    return
                if tuple(buf[y, x]) == NEON_CYAN and col in (DEEP_CYAN, INDIGO, MAG_SPARK):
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

    def draw_shred_spike(buf, sx, sy, length, dir_x=-1, tilt_y=0.0, col_base=NEON_CYAN, col_tip=INDIGO):
        for i in range(length):
            t = i / max(1, length - 1)
            px = int(round(sx + dir_x * i))
            py = int(round(sy + tilt_y * i))
            c = col_base if t < 0.35 else (DEEP_CYAN if t < 0.72 else col_tip)
            put(buf, px, py, c, True)
            if t < 0.40 and i % 2 == 0:
                put(buf, px, py - 1 if sy < 48 else py + 1, DEEP_CYAN, True)

    def sweep_mega_crescent(
        buf, p0, p1, p2, p3,
        max_out_w=13.0, core_w=4.2, ice_w=6.8,
        shred_specs=None, u_min=0.0, u_max=1.0
    ):
        samples = 420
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
            # Clockwise top->right->bottom -> outward normal is (+ty, -tx)
            out_x, out_y = ty, -tx

            # Asymmetric sharp Katana ZERO thickness profile: needle top/bottom, huge forward impact crest around u~0.42..0.68
            local_u = (u - u_min) / max(1e-5, u_max - u_min)
            env = (math.sin(local_u * math.pi) ** 0.78) * (0.40 + 0.85 * math.sin(local_u * math.pi * 0.85))
            # Sharp ragged flutter on the inner trailing side
            jag = 1.0 + 0.35 * math.sin(u * 48.0) * math.cos(u * 19.0)
            out_thick = max(0.8, max_out_w * env)
            in_trail = max(0.5, max_out_w * 0.42 * env * jag)

            # Paint from trailing edge (-in_trail) to outer razor edge (+out_thick)
            steps_r = max(4, int(math.ceil((out_thick + in_trail) * 2.2)))
            for k in range(steps_r + 1):
                d = -in_trail + (out_thick + in_trail) * (k / steps_r)
                qx = int(round(px + out_x * d))
                qy = int(round(py + out_y * d))
                dist_from_front = out_thick - d
                if dist_from_front <= core_w * env and local_u >= 0.08:
                    put(buf, qx, qy, WHITE, False)
                elif dist_from_front <= ice_w * env and local_u >= 0.05:
                    put(buf, qx, qy, ICE_CYAN, True)
                elif d >= -in_trail * 0.45:
                    put(buf, qx, qy, NEON_CYAN, True)
                elif d >= -in_trail * 0.80:
                    put(buf, qx, qy, DEEP_CYAN, True)
                else:
                    put(buf, qx, qy, INDIGO, True)

        if shred_specs:
            for u_pos, ln, dy_t in shred_specs:
                idx = int(round(u_pos * (samples - 1)))
                sx, sy = pts[idx]
                draw_shred_spike(buf, sx - 2, sy, ln, dir_x=-1, tilt_y=dy_t, col_base=NEON_CYAN, col_tip=INDIGO)

    vfx_frames = []

    # ── F1: EXPLOSIVE MEGA CRESCENT + JAGGED WIND SHREDS + INNER RIPPLE + PIERCE STREAK + STARBURST ──
    f1 = np.zeros((H, W, 4), dtype=np.uint8)
    # Huge asymmetrical sweep wrapping shoulder (x=14) out to forward pierce zone (x=108)
    shreds_f1 = [
        (0.18, 13, -0.06), (0.25, 19, -0.04), (0.32, 24, -0.02), (0.39, 28, 0.0),
        (0.46, 32, 0.0),   (0.53, 30, 0.0),   (0.60, 26, 0.02),  (0.68, 21, 0.04),
        (0.75, 16, 0.05),  (0.83, 11, 0.08),
    ]
    sweep_mega_crescent(
        f1,
        (16.0, 9.0), (112.0, 4.0), (118.0, 88.0), (20.0, 87.0),
        max_out_w=11.5, core_w=5.0, ice_w=7.8, shred_specs=shreds_f1
    )
    # Secondary razor inner shockwave arc trailing 15px behind
    sweep_mega_crescent(
        f1,
        (24.0, 20.0), (80.0, 22.0), (84.0, 74.0), (26.0, 76.0),
        max_out_w=2.4, core_w=0.9, ice_w=1.5, u_min=0.08, u_max=0.92
    )
    # Blinding horizontal impact pierce lance shooting right past crest tip to x=125!
    for x in range(74, 126):
        t = (x - 74) / 51.0
        col = WHITE if t < 0.55 else (ICE_CYAN if t < 0.80 else NEON_CYAN)
        put(f1, x, 48, col, False)
        if t < 0.45:
            put(f1, x, 47, ICE_CYAN, True)
            put(f1, x, 49, ICE_CYAN, True)
    # Impact star-flare right on the outer crest belly & chromatic aberration edge sparks
    draw_starburst(f1, 102, 48, 8, 7, WHITE, ICE_CYAN)
    for mx, my in [(62, 22), (76, 34), (72, 62), (54, 73), (38, 14), (42, 82)]:
        put(f1, mx, my, MAG_SPARK, False)
    vfx_frames.append(f1)

    # ── F2: EXPANDING SHOCKWAVE & LONG WIND RIBBONS ──
    f2 = np.zeros((H, W, 4), dtype=np.uint8)
    shreds_f2 = [
        (0.20, 20, -0.04), (0.30, 28, -0.02), (0.42, 35, 0.0),
        (0.50, 38, 0.0),   (0.58, 34, 0.0),   (0.70, 25, 0.03), (0.80, 17, 0.05),
    ]
    sweep_mega_crescent(
        f2,
        (26.0, 10.0), (120.0, 10.0), (122.0, 84.0), (28.0, 86.0),
        max_out_w=6.2, core_w=2.1, ice_w=3.8, shred_specs=shreds_f2
    )
    # Outer razor split shockwave ring ahead of main arc
    sweep_mega_crescent(
        f2,
        (46.0, 14.0), (124.0, 22.0), (124.0, 74.0), (46.0, 82.0),
        max_out_w=1.8, core_w=0.9, ice_w=1.3, u_min=0.15, u_max=0.85
    )
    draw_starburst(f2, 111, 48, 6, 4, WHITE, NEON_CYAN)
    for sx, sy, col in [(88, 17, MAG_SPARK), (118, 36, WHITE), (121, 48, NEON_CYAN), (117, 61, WHITE), (86, 78, MAG_SPARK)]:
        put(f2, sx, sy, col, False)
    vfx_frames.append(f2)

    # ── F3: SHATTERING CRESCENT SHARDS & LONG HORIZONTAL STREAKS ──
    f3 = np.zeros((H, W, 4), dtype=np.uint8)
    for u0, u1 in [(0.08, 0.28), (0.34, 0.64), (0.72, 0.91)]:
        sweep_mega_crescent(
            f3,
            (36.0, 12.0), (122.0, 16.0), (122.0, 80.0), (38.0, 84.0),
            max_out_w=3.2, core_w=1.0, ice_w=1.9, u_min=u0, u_max=u1
        )
    # Fast horizontal speed streaks tearing across the whole strike lane
    for sy, sx, ln, col in [
        (24, 58, 28, DEEP_CYAN), (34, 68, 32, NEON_CYAN),
        (48, 72, 46, WHITE),     (62, 66, 30, NEON_CYAN),
        (72, 56, 26, DEEP_CYAN),
    ]:
        for i in range(ln):
            t = i / ln
            c = col if t > 0.45 else INDIGO
            put(f3, sx + i, sy, c, False)
    for sx, sy, col in [(94, 16, NEON_CYAN), (116, 28, WHITE), (123, 48, WHITE), (115, 67, NEON_CYAN), (92, 79, MAG_SPARK)]:
        draw_starburst(f3, sx, sy, 2, 2, col, DEEP_CYAN)
    vfx_frames.append(f3)

    # ── F4: HIGH-SPEED GHOST WISPS & SPARK BURST ──
    f4 = np.zeros((H, W, 4), dtype=np.uint8)
    for u0, u1 in [(0.16, 0.27), (0.43, 0.56), (0.74, 0.84)]:
        sweep_mega_crescent(
            f4,
            (46.0, 14.0), (123.0, 20.0), (123.0, 76.0), (46.0, 82.0),
            max_out_w=1.7, core_w=0.6, ice_w=1.0, u_min=u0, u_max=u1
        )
    for sy, sx, ln in [(31, 84, 16), (48, 92, 24), (65, 82, 16)]:
        for i in range(ln):
            put(f4, sx + i, sy, NEON_CYAN if i > ln // 2 else INDIGO, False)
    for sx, sy, col in [
        (82, 15, NEON_CYAN), (105, 22, ICE_CYAN), (118, 34, WHITE),
        (124, 48, WHITE), (117, 63, ICE_CYAN), (103, 74, NEON_CYAN),
        (78, 80, MAG_SPARK), (64, 48, DEEP_CYAN),
    ]:
        put(f4, sx, sy, col, False)
    draw_starburst(f4, 114, 48, 3, 2, WHITE, NEON_CYAN)
    vfx_frames.append(f4)

    # ── F5: RESIDUAL EMBERS & SPARK DUST ──
    f5 = np.zeros((H, W, 4), dtype=np.uint8)
    for sx, sy, col in [
        (92, 20, INDIGO), (112, 29, DEEP_CYAN), (121, 41, NEON_CYAN),
        (124, 48, ICE_CYAN), (119, 57, DEEP_CYAN), (108, 69, INDIGO),
        (88, 76, MAG_SPARK), (98, 48, DEEP_CYAN),
    ]:
        put(f5, sx, sy, col, False)
    put(f5, 114, 48, NEON_CYAN, False)
    vfx_frames.append(f5)

    sheet_w = 5 * W  # 640
    vfx_sheet = np.zeros((H, sheet_w, 4), dtype=np.uint8)
    for i, vf in enumerate(vfx_frames):
        vfx_sheet[:, i * W:(i + 1) * W, :] = vf

    out_vfx = os.path.join(crow_dir, "Sheets", "CROW_Slash_VFX.png")
    Image.fromarray(vfx_sheet, "RGBA").save(out_vfx)
    print(f"Saved {out_vfx} ({sheet_w}x{H}, 5 frames of {W}x{H})")

    # 4x Preview (2560x384)
    scale = 4
    w4, h4 = sheet_w * scale, H * scale
    bg = np.zeros((h4, w4, 4), dtype=np.uint8)
    for y in range(h4):
        for x in range(w4):
            bg[y, x] = [26, 30, 40, 255] if ((x // 16) + (y // 16)) % 2 == 0 else [34, 39, 52, 255]
    prev = Image.fromarray(bg, "RGBA")
    prev.alpha_composite(Image.fromarray(vfx_sheet, "RGBA").resize((w4, h4), Image.NEAREST), (0, 0))
    d = ImageDraw.Draw(prev)
    labels = ["F1: Mega Crescent+Shreds", "F2: Shockwave+Tear", "F3: Shatter Shards", "F4: Ghost Trails", "F5: Ember Fade"]
    for i in range(5):
        fx = i * (W * scale)
        if i > 0:
            d.line([(fx, 0), (fx, h4 - 1)], fill=(95, 110, 135, 255), width=2)
        px_c, py_c = fx + 32 * scale, 48 * scale
        d.line([(px_c - 12, py_c), (px_c + 12, py_c)], fill=(255, 90, 90, 180), width=1)
        d.line([(px_c, py_c - 12), (px_c, py_c + 12)], fill=(255, 90, 90, 180), width=1)
        d.rectangle([(fx + 6, 6), (fx + 174, 26)], fill=(14, 18, 24, 215), outline=(60, 85, 115, 255))
        d.text((fx + 10, 10), labels[i], fill=(80, 245, 255, 255))

    out_prev = os.path.join(crow_dir, "preview_slash_vfx_v2.png")
    prev.save(out_prev)
    print(f"Saved {out_prev} ({w4}x{h4})")
    return vfx_sheet


def build_combined_3dir_preview(crow_dir, rows):
    scale = 4
    row_w, row_h = 480 * scale, 64 * scale  # 1920 x 256
    total_h = row_h * len(rows)
    canvas = Image.new("RGBA", (row_w, total_h), (0, 0, 0, 255))

    for r_idx, (title_prefix, sheet, badges) in enumerate(rows):
        bg = np.zeros((row_h, row_w, 4), dtype=np.uint8)
        for y in range(row_h):
            for x in range(row_w):
                bg[y, x] = [38, 42, 52, 255] if ((x // 16) + (y // 16)) % 2 == 0 else [48, 53, 66, 255]
        row_img = Image.fromarray(bg, "RGBA")
        ground_line_y = 63 * scale - 1  # 251
        d_bg = ImageDraw.Draw(row_img)
        d_bg.rectangle([(0, ground_line_y + 1), (row_w - 1, row_h - 1)], fill=(24, 28, 36, 255))
        d_bg.line([(0, ground_line_y), (row_w - 1, ground_line_y)], fill=(0, 230, 180, 255), width=2)
        row_img.alpha_composite(Image.fromarray(sheet, "RGBA").resize((row_w, row_h), Image.NEAREST), (0, 0))
        d = ImageDraw.Draw(row_img)

        for f in range(5):
            fx = f * (96 * scale)
            if f > 0:
                d.line([(fx, 0), (fx, row_h - 1)], fill=(110, 125, 150, 255), width=2)
            px_line = fx + 32 * scale
            d.line([(px_line, 0), (px_line, ground_line_y)], fill=(90, 140, 190, 90), width=1)
            t, s1, s2 = badges[f]
            d.rectangle([(fx + 3, 3), (fx + 124, 42)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
            d.text((fx + 5, 5), f"{title_prefix} {t}", fill=(80, 245, 255, 255))
            d.text((fx + 5, 17), s1, fill=(210, 225, 245, 255))
            d.text((fx + 5, 29), s2, fill=(185, 205, 230, 255))
            d.rectangle([(fx + 4, ground_line_y - 18), (fx + 96, ground_line_y - 3)], fill=(16, 20, 28, 210))
            d.text((fx + 8, ground_line_y - 16), "CONTACT (0px)", fill=(0, 230, 180, 255))

        canvas.paste(row_img, (0, r_idx * row_h))
        if r_idx > 0:
            dc = ImageDraw.Draw(canvas)
            dc.line([(0, r_idx * row_h), (row_w - 1, r_idx * row_h)], fill=(0, 240, 255, 255), width=2)

    out_path = os.path.join(crow_dir, "preview_slash_3dir_v1.png")
    canvas.save(out_path)
    print(f"Saved combined 3-dir preview: {out_path} ({row_w}x{total_h})")


def main():
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))

    # 1. CROW_Slash_1 (Body-only horizontal / downward cleave -35..+35 deg)
    specs_h = [
        ("F1 Down Slash",   False, +4.0, +3.0, 34.0, -24.0,  +54.0, +14.0,  +60.0, -76.0,   0.0,  -50.0,  -6.0, +42.0, -62.0, "down_2_1_cut_down", 11, "tip_spark"),
        ("F2 Follow-Thru",  False, +4.0, +3.0, 32.0, -22.0,  +52.0, +16.0,  +58.0, -74.0,   0.0,  -48.0,  -8.0, +40.0, -58.0, "down_2_1_cut_down", 11, "none"),
        ("F3 Low Zanshin",  False, +2.0, +1.0, 20.0, -15.0,  +38.0, +26.0,  +44.0, -56.0,   0.0,  -34.0, -18.0, +20.0, -15.0, "down_2_1_cut_down", 11, "none"),
        ("F4 Sheath Align", False, +1.0,  0.0, 10.0,  -8.0,  +42.0, +46.0,  +28.0, -32.0,   0.0,  -20.0, -18.0, +10.0,  -6.0, "sheath_2_1",         8, "none"),
        ("F5 Snap Sheath",  True,   0.0,  0.0,  4.0,  -2.0,  +14.0, +28.0,  +18.0, -14.0,   0.0,  -14.0, -16.0,   0.0,  None, None,                 0, "glint"),
    ]
    badges_h = [
        ("F1 Slash",   "2:1 -26.5 | T+34", "Body-Only | 0px"),
        ("F2 Follow",  "2:1 -26.5 | T+32", "Arm+52/+16"),
        ("F3 Zanshin", "2:1 -26.5 | T+20", "Low Guard"),
        ("F4 Sheath",  "2:1 180 | T+10",   "Grip Hilt"),
        ("F5 Snap",    "Sheathed | T+4",   "3x3 Glint"),
    ]
    sh_h, b_h = render_body_slash_sequence(crow_dir, "CROW_Slash_1", specs_h, badges_h)

    # 2. CROW_Slash_Up (Body-only upward aim > +35 deg: deep crouch + upward visor gaze + high 1:1/+26.5 blade)
    specs_u = [
        ("F1 Up Slash",     False, +3.0, +5.0, 14.0, -34.0, +116.0, +12.0,  +64.0, -82.0,   0.0,  -46.0, -12.0, +42.0, -58.0, "up_1_1",     13, "tip_spark"),
        ("F2 Up Follow",    False, +3.0, +4.0, 12.0, -28.0, +108.0, +14.0,  +60.0, -76.0,   0.0,  -42.0, -14.0, +38.0, -52.0, "up_2_1",      9, "none"),
        ("F3 Mid Zanshin",  False, +2.0, +1.0, 14.0, -16.0,  +52.0, +22.0,  +44.0, -56.0,   0.0,  -34.0, -18.0, +20.0, -15.0, "horiz_0",    10, "none"),
        ("F4 Sheath Align", False, +1.0,  0.0, 10.0,  -8.0,  +42.0, +46.0,  +28.0, -32.0,   0.0,  -20.0, -18.0, +10.0,  -6.0, "sheath_2_1",  8, "none"),
        ("F5 Snap Sheath",  True,   0.0,  0.0,  4.0,  -2.0,  +14.0, +28.0,  +18.0, -14.0,   0.0,  -14.0, -16.0,   0.0,  None, None,          0, "glint"),
    ]
    badges_u = [
        ("F1 Up",      "1:1 +45 | H-34 Up", "Body-Only | High"),
        ("F2 Follow",  "2:1 +26.5 | H-28",  "Arm+108/+14"),
        ("F3 Zanshin", "Horiz 0 | T+14",    "Recover"),
        ("F4 Sheath",  "2:1 180 | T+10",    "Grip Hilt"),
        ("F5 Snap",    "Sheathed | T+4",    "3x3 Glint"),
    ]
    sh_u, b_u = render_body_slash_sequence(crow_dir, "CROW_Slash_Up", specs_u, badges_u)

    # 3. CROW_Slash_Down (Body-only airborne downward plunge aim < -35 deg: steep -45 deg cleave + downward gaze + air legs)
    specs_d = [
        ("F1 Air Plunge",   False, +2.0, -2.0, 36.0, +12.0,  +32.0, +10.0,  +58.0, -82.0, +15.0,  -22.0,  -6.0, +35.0, -64.0, "down_1_1_cut_down", 15, "tip_spark"),
        ("F2 Air Follow",   False, +2.0, -2.0, 32.0,  +8.0,  +28.0, +14.0,  +54.0, -76.0, +15.0,  -20.0,  -8.0, +32.0, -56.0, "down_2_1_cut_down",  9, "none"),
        ("F3 Air Zanshin",  False, +1.0, -1.0, 18.0,  +2.0,  +38.0, +24.0,  +48.0, -68.0, +10.0,  -16.0, -12.0, +20.0, -20.0, "down_2_1_cut_down",  9, "none"),
        ("F4 Air Sheath",   False, +1.0,  0.0, 10.0,  -4.0,  +42.0, +46.0,  +44.0, -62.0, +10.0,  -12.0, -12.0, +15.0,  -6.0, "sheath_2_1",         8, "none"),
        ("F5 Air Snap",     True,   0.0,  0.0,  4.0,  -2.0,  +14.0, +28.0,  +48.0, -68.0, +10.0,  -10.0,  -8.0, +12.0,  None, None,                 0, "glint"),
    ]
    badges_d = [
        ("F1 Down",    "1:1 -45 | T+36 H+12", "Body-Only | Air"),
        ("F2 Follow",  "2:1 -26.5 | T+32",    "Arm+28/+14"),
        ("F3 Zanshin", "2:1 -26.5 | T+18",    "Air Guard"),
        ("F4 Sheath",  "2:1 180 | T+10",      "Grip Hilt"),
        ("F5 Snap",    "Sheathed | T+4",      "3x3 Glint"),
    ]
    sh_d, b_d = render_body_slash_sequence(crow_dir, "CROW_Slash_Down", specs_d, badges_d)

    # 4. CROW_Slash_VFX (4 frames of 64x64 rotatable pixel VFX)
    build_slash_vfx_sheet(crow_dir)

    # 5. Combined 3-direction inspection preview
    build_combined_3dir_preview(crow_dir, [
        ("[MID]", sh_h, b_h),
        ("[UP]",  sh_u, b_u),
        ("[DN]",  sh_d, b_d),
    ])


if __name__ == "__main__":
    main()
