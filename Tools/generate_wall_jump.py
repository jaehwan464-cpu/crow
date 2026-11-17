import os
import math
import numpy as np
from PIL import Image, ImageDraw

from generate_natural_run import (
    OUTLINE,
    SUIT_DARK,
    GUNMETAL_MID,
    extract_lower_body_palette,
    draw_leg_3joint,
    quantize_to_exact_crow_palette,
)
from generate_slash_1 import (
    draw_right_arm_96,
    draw_bright_gloved_fist_96,
)
from generate_slide import (
    extract_clean_slide_torso_core,
    stamp_sheared_torso_and_head_clean_96,
    draw_crow_clean_scabbard_behind,
    draw_back_hand_behind_waist,
)


def draw_wall_pushoff_back_leg_64(canvas, hip_x, hip_y, wall_x=20, pal=None):
    """
    F1 Left Leg (back push-off leg):
    Extends down-back from hip so the dress shoe sole/heel presses flush against X = wall_x (X=20px)
    pushing CROW up-right into his air-dash leap. Zero solid pixels penetrate left of wall_x.
    Returns (ankle_x, ankle_y, contact_y) in 64x64 space.
    """
    knee_x, knee_y = hip_x - 5.2, hip_y + 8.5
    ankle_x, ankle_y = float(wall_x) + 1.8, knee_y + 8.5  # ankle just right of wall_x=20

    buf = np.zeros_like(canvas)
    base_col = pal["base_left"]
    shadow_col = pal["shadow"]
    crease_col = pal["crease_left"]
    ol = pal["outline"]
    shine_mid = pal["shoe_shine_mid"]

    def fill_seg(x0, y0, x1, y1, r0, r1, is_calf=False):
        dx, dy = x1 - x0, y1 - y0
        len_sq = dx * dx + dy * dy
        seg_len = math.hypot(dx, dy)
        nx, ny = dy / seg_len, -dx / seg_len
        max_r = max(r0, r1) + 2.0
        for py in range(max(1, int(min(y0, y1) - max_r)), min(63, int(max(y0, y1) + max_r) + 1)):
            for px in range(max(wall_x, int(min(x0, x1) - max_r)), min(63, int(max(x0, x1) + max_r) + 1)):
                t = max(0.0, min(1.0, ((px - x0) * dx + (py - y0) * dy) / len_sq))
                cx, cy = x0 + t * dx, y0 + t * dy
                r = r0 + t * (r1 - r0)
                if math.hypot(px - cx, py - cy) <= r:
                    proj = (px - cx) * nx + (py - cy) * ny
                    if is_calf and t >= 0.86:
                        buf[py, px] = ol
                    elif abs(proj) <= 0.75:
                        buf[py, px] = crease_col
                    elif proj < -0.30 * r:
                        buf[py, px] = shadow_col
                    else:
                        buf[py, px] = base_col

    fill_seg(hip_x, hip_y, knee_x, knee_y, 2.75, 2.30, is_calf=False)
    fill_seg(knee_x, knee_y, ankle_x, ankle_y, 2.25, 1.75, is_calf=True)

    # Dress shoe flat-braced along X = wall_x + 1 (vertical sole pressing X = wall_x)
    ay = int(round(ankle_y))
    for oy in range(-1, 3):
        py = ay + oy
        if 1 <= py < 63:
            for px in range(wall_x + 1, wall_x + 5):
                if px == wall_x + 1:
                    buf[py, px] = shine_mid if oy <= 0 else base_col
                elif oy <= 1 or px <= wall_x + 3:
                    buf[py, px] = base_col

    # Unified 1px outline with sole/heel edge flush on X = wall_x
    alpha = buf[:, :, 3] > 0
    for y in range(1, 63):
        for x in range(wall_x, 63):
            if not alpha[y, x]:
                if alpha[y - 1, x] or alpha[y + 1, x] or (x - 1 >= 0 and alpha[y, x - 1]) or alpha[y, x + 1]:
                    canvas[y, x] = ol
    canvas[alpha] = buf[alpha]
    return ankle_x, ankle_y, float(ay + 1)


def draw_wall_kickoff_vfx_left(canvas, kick_x=20, kick_y=54):
    """F1 VFX: Sharp semicircular #FFFFFF + #00F0FF shockwave opening RIGHT off X=20px + 3 sparks."""
    WHITE = (255, 255, 255, 255)
    CYAN = (0, 240, 255, 255)
    ICE = (155, 248, 255, 255)

    for deg in range(-76, 77, 4):
        ar = math.radians(deg)
        for r, col_fn in ((5.8, lambda d: WHITE if abs(d) <= 28 else CYAN),
                          (7.0, lambda d: ICE if abs(d) <= 20 else (0, 185, 225, 200))):
            if r > 6.2 and abs(deg) > 42:
                continue
            px = int(round((kick_x + 1) + r * math.cos(ar)))
            py = int(round(kick_y - r * math.sin(ar)))
            if kick_x <= px < 63 and 1 <= py < 63 and canvas[py, px, 3] == 0:
                canvas[py, px] = col_fn(deg)

    for sx, sy, col in (
        (kick_x + 1, kick_y - 7, WHITE),
        (kick_x + 4, kick_y - 9, CYAN),
        (kick_x + 2, kick_y + 6, CYAN),
    ):
        if kick_x <= sx < 63 and 1 <= sy < 63 and canvas[sy, sx, 3] == 0:
            canvas[sy, sx] = col


def draw_diagonal_dash_speed_lines(canvas, char_snap, lines):
    """
    Crisp 1px diagonal/horizontal #00F0FF + #FFFFFF air-dash velocity lines behind CROW
    along upper-right trajectory (empty background pixels only).
    lines: list of (x_end, y_end, dx_len, slope_y, bright_head)
    """
    CYAN = (0, 240, 255, 255)
    CYAN_TAIL = (0, 175, 220, 205)
    WHITE = (255, 255, 255, 255)

    for x_end, y_end, length, slope_y, bright_head in lines:
        for step in range(length):
            t = step / max(1, length - 1)
            px = int(round(x_end - step))
            py = int(round(y_end + step * slope_y))
            if 1 <= px < 63 and 1 <= py < 63 and char_snap[py, px, 3] == 0:
                if bright_head and step <= 1:
                    canvas[py, px] = WHITE if step == 0 else CYAN
                elif t >= 0.72:
                    canvas[py, px] = CYAN_TAIL
                else:
                    canvas[py, px] = CYAN


def build_wall_jump_v1_sheet(crow_dir):
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)

    torso_katana = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    torso_core = extract_clean_slide_torso_core(torso_katana)
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))

    wall_x = 20

    # 4-frame CROW_WallJump (64x64 per frame, total 256x64, ALL facing RIGHT +X):
    # Maintains crisp tailored suit & crow_clean_64.png behind-body 2:1 scabbard (NO tumbling/ball morph).
    # - F1: Wall Kick-Off Launch from X=20px (Torso +26°, Head aiming right-up +2° world, R+66/-74 knee drive,
    #       Left shoe pushing flush against X=20px + semicircular white/cyan shockwave + 3 sparks)
    # - F2: Peak Air-Dash Leap (Torso +30°, Head +2° world, R+70/-84 knee cut, L-38/-24 streamlined extension,
    #       4 diagonal cyan #00F0FF speed lines slashing behind shoulders, back, & trailing shoe)
    # - F3: Aerial Momentum Glide (Torso +18°, Head +4° world, R+48/-58, L-16/-8, 2 short fading speed lines)
    # - F4: CROW_Air Transition Bridge (Torso +8°, Head +2° world, R+56/-80, L-5/+3, clean zero VFX bridging to CROW_Air)
    specs = [
        {
            "label": "F1 Wall Kick-Off",
            "pelvis": (35.0, 35.0),
            "torso_deg": +26.0,
            "head_world_deg": +2.0,
            "r_sh": -40.0,
            "r_el": +14.0,
            "rt": +66.0,
            "rk": -74.0,
            "rf": -12.0,
            "lt": None,  # custom wall push-off leg on X=20px
            "lk": None,
            "lf": None,
            "scab_off": (-0.5, 0.5),
            "scab_rear": -6,          # Kojiri ends cleanly at x=22 (3px clear of X=20 wall!)
            "scab_front": 7,
            "grip_off": (2.5, -0.5),
            "vfx": "kickoff",
        },
        {
            "label": "F2 Peak Air-Dash",
            "pelvis": (32.0, 32.5),
            "torso_deg": +30.0,
            "head_world_deg": +2.0,
            "r_sh": -54.0,
            "r_el": +12.0,
            "rt": +70.0,
            "rk": -84.0,
            "rf": -15.0,
            "lt": -38.0,              # streamlined backward trailing leg
            "lk": -24.0,
            "lf": +22.0,
            "scab_off": (-0.5, 0.5),
            "scab_rear": -8,
            "scab_front": 7,
            "grip_off": (2.5, -0.5),
            "vfx": "dash",
        },
        {
            "label": "F3 Aerial Glide",
            "pelvis": (32.0, 33.5),
            "torso_deg": +18.0,
            "head_world_deg": +4.0,
            "r_sh": -40.0,
            "r_el": +12.0,
            "rt": +48.0,
            "rk": -58.0,
            "rf": -8.0,
            "lt": -16.0,
            "lk": -8.0,
            "lf": +10.0,
            "scab_off": (-0.5, 0.5),
            "scab_rear": -8,
            "scab_front": 8,
            "grip_off": (2.0, -0.5),
            "vfx": "glide",
        },
        {
            "label": "F4 Air Bridge",
            "pelvis": (32.0, 35.5),
            "torso_deg": +8.0,
            "head_world_deg": +2.0,
            "r_sh": -36.0,
            "r_el": +12.0,
            "rt": +56.0,
            "rk": -80.0,
            "rf": -6.0,
            "lt": -5.0,
            "lk": +3.0,
            "lf": +4.0,
            "scab_off": (-0.5, 0.5),
            "scab_rear": -8,
            "scab_front": 8,
            "grip_off": (2.0, -0.5),
            "vfx": "none",
        },
    ]

    frames = []
    for f_idx, sp in enumerate(specs):
        canvas = np.zeros((64, 64, 4), dtype=np.uint8)
        px, py = sp["pelvis"]

        # ── LAYER 1 (VERY BACK): Left Hand Grip + 2:1 Sheathed Katana BEHIND Torso & Legs ──
        gx, gy = sp["grip_off"]
        draw_back_hand_behind_waist(canvas, px + gx, py + gy)
        sx, sy = sp["scab_off"]
        draw_crow_clean_scabbard_behind(
            canvas,
            px + sx,
            py + sy,
            slope_step_x=2,           # exact 2:1 (+26.5°) matching crow_clean_64.png
            rear_steps=sp["scab_rear"],
            front_steps=sp["scab_front"],
        )

        # ── LAYER 2: Back Leg (Left Leg) ──
        kick_y = 54.0
        if sp["lt"] is None:
            _, _, kick_y = draw_wall_pushoff_back_leg_64(canvas, px - 1.5, py + 1.0, wall_x=wall_x, pal=pal)
        else:
            draw_leg_3joint(
                canvas, px - 1.0, py + 0.8,
                sp["lt"], sp["lk"], sp["lf"],
                is_front_leg=False, pal=pal, thigh_len=11.0, calf_len=11.0
            )

        # ── LAYER 3: Sheared Tailored Torso + Right-Facing Head ──
        sh_x, sh_y = stamp_sheared_torso_and_head_clean_96(
            canvas, torso_core, head_img, px, py,
            sp["torso_deg"], sp["head_world_deg"],
        )

        # ── LAYER 4: Front Leg (Right Leg) ──
        draw_leg_3joint(
            canvas, px + 1.0, py + 0.2,
            sp["rt"], sp["rk"], sp["rf"],
            is_front_leg=True, pal=pal, thigh_len=11.0, calf_len=11.0
        )

        # ── LAYER 5 (FOREGROUND): Right Arm trailing backward for launch/glide balance ──
        fx, fy = draw_right_arm_96(canvas, sh_x, sh_y, sp["r_sh"], sp["r_el"], upper_len=9.6, fore_len=8.8)
        draw_bright_gloved_fist_96(canvas, fx, fy)

        canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

        # On F1, ensure no pixel penetrates left of vertical rear wall X=20
        if f_idx == 0:
            canvas[:, :wall_x, :] = 0

        # ── LAYER 6: Wall-Jump / Air-Dash VFX ──
        snap = canvas.copy()
        if sp["vfx"] == "kickoff":
            draw_wall_kickoff_vfx_left(canvas, kick_x=wall_x, kick_y=int(round(kick_y)))
        elif sp["vfx"] == "dash":
            # 4 diagonal cyan speed lines slashing behind shoulders, back, & extended back leg
            draw_diagonal_dash_speed_lines(canvas, snap, [
                (27, 13, 18, 0.36, True),
                (23, 21, 20, 0.36, False),
                (21, 31, 17, 0.36, True),
                (16, 43, 14, 0.36, False),
            ])
        elif sp["vfx"] == "glide":
            # 2 short fading residual speed lines
            draw_diagonal_dash_speed_lines(canvas, snap, [
                (23, 16, 10, 0.32, False),
                (18, 28, 9,  0.32, False),
            ])

        ys, xs = np.where(canvas[:, :, 3] > 0)
        print(f"WallJump F{f_idx+1} ({sp['label']}): x[{xs.min()}..{xs.max()}] y[{ys.min()}..{ys.max()}] (w={xs.max()-xs.min()+1} h={ys.max()-ys.min()+1})")
        frames.append(canvas)

    # Save clean 256x64 sprite sheet (NO guide lines on actual sheet)
    sheet_w = 4 * 64
    sheet = np.zeros((64, sheet_w, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * 64:(i + 1) * 64, :] = fr

    out_sheet = os.path.join(crow_dir, "Sheets", "CROW_WallJump.png")
    Image.fromarray(sheet, "RGBA").save(out_sheet)
    print(f"Saved clean sprite sheet: {out_sheet} ({sheet_w}x64)")

    # Build 4x Nearest-Neighbor inspection preview (1024x256)
    scale = 4
    out_w, out_h = sheet_w * scale, 64 * scale
    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            bg[y, x] = [34, 38, 48, 255] if ((x // 16) + (y // 16)) % 2 == 0 else [44, 49, 62, 255]
    prev = Image.fromarray(bg, "RGBA")
    d_bg = ImageDraw.Draw(prev)

    # F1 rear wall surface shading left of X=20
    wx_f1 = wall_x * scale
    d_bg.rectangle([(0, 0), (wx_f1 - 1, out_h - 1)], fill=(20, 24, 32, 255))

    prev.alpha_composite(Image.fromarray(sheet, "RGBA").resize((out_w, out_h), Image.NEAREST), (0, 0))
    draw = ImageDraw.Draw(prev)

    badge_specs = [
        ("F1 Kick-Off",     "T+26 H-16 | X=20",    "Shockwave + Sparks"),
        ("F2 Peak Dash",    "T+30 H-18 | L-38/-24","4x Diag SpeedLines"),
        ("F3 Aerial Glide", "T+18 H-12 | R+48/-58","2x Short Fade Lines"),
        ("F4 Air Bridge",   "T+8 H-6 | Clean",     "Bridge -> CROW_Air"),
    ]

    for f in range(4):
        fx = f * (64 * scale)
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(120, 135, 165, 255), width=2)
        cx_line = fx + 32 * scale
        draw.line([(cx_line, 0), (cx_line, out_h - 1)], fill=(90, 145, 200, 80), width=1)

        if f == 0:
            draw.line([(wx_f1, 0), (wx_f1, out_h - 1)], fill=(0, 240, 255, 220), width=2)
            draw.text((4, 8), "WALL X=20", fill=(0, 230, 180, 255))

        title, s1, s2 = badge_specs[f]
        # Place badges cleanly away from all helmets/visors:
        # F1 & F4: top-right empty space (x+164..x+254); F2 & F3: top-left empty space (x+4..x+124)
        if f in (1, 2):
            bx0, bx1 = fx + 4, fx + 124
        else:
            bx0, bx1 = fx + 164, fx + 254
        draw.rectangle([(bx0, 4), (bx1, 43)], fill=(14, 18, 26, 220), outline=(70, 95, 130, 255))
        draw.text((bx0 + 3, 6), title, fill=(80, 245, 255, 255))
        draw.text((bx0 + 3, 18), s1, fill=(215, 228, 245, 255))
        draw.text((bx0 + 3, 30), s2, fill=(185, 205, 230, 255))

    out_prev = os.path.join(crow_dir, "preview_wall_jump_v1.png")
    prev.save(out_prev)
    print(f"Saved 4x inspection preview: {out_prev} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_wall_jump_v1_sheet(crow_dir)
