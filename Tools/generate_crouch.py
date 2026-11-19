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
    ground_frame_to_row,
)
from generate_slide import (
    extract_clean_slide_torso_core,
    stamp_sheared_torso_and_head_clean_96,
    draw_crow_clean_scabbard_behind,
    draw_back_hand_behind_waist,
)


def build_crouch_v3_sheet(crow_dir):
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)

    torso_katana = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    torso_core = extract_clean_slide_torso_core(torso_katana)
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))

    pelvis_x = 32.0

    # Reuse exact CROW_WallJump(F4) / crow_clean_64 parts with ZERO visor edits or torso dilation:
    # - F1 (Crouch Transition): H ~ 39px, Torso +10°, Head -8° (world +2°), compact coiled legs, 2:1 scabbard
    # - F2 (Coiled Assassin Crouch): H ~ 32-33px, Torso +15°, Head -12° (world +3°),
    #      RightLeg +72/-84, LeftLeg +16/-98, RightArm +24/+46, compact feet inside X=25..37px, 2:1 Kojiri Y=5..7px
    specs = [
        {
            "label": "F1 Crouch Transition",
            "pelvis_y": 53.0,          # head top y=23 -> exact Y=39px above 0px
            "torso_deg": +10.0,
            "head_world_deg": +2.0,    # Head -8° relative to Torso +10°
            "r_sh": +18.0,
            "r_el": +42.0,             # elbow bent naturally forward
            "arm_lens": (7.8, 7.2),
            "rt": +60.0,
            "rk": -74.0,
            "rf": 0.0,
            "front_lens": (6.6, 6.8),
            "front_hip_off": (-0.5, -2.0),
            "lt": +14.0,
            "lk": -86.0,
            "lf": +40.0,
            "back_lens": (6.2, 6.4),
            "back_hip_off": (-2.5, -2.2),
            "scab_off": (-0.5, -2.0),
            "scab_rear": -5,           # 2:1 (+26.5°) slope -> Kojiri Y~6px above 0px
            "scab_front": 6,
            "grip_off": (+2.0, -2.0),
        },
        {
            "label": "F2 Coiled Assassin Crouch",
            "pelvis_y": 59.0,          # head top y=30 -> exact Y=32px above 0px
            "torso_deg": +15.0,
            "head_world_deg": +3.0,    # Head -12° relative to Torso +15°
            "r_sh": +24.0,
            "r_el": +46.0,             # elbow bent forward -> gloved hand poised by front knee / Tsuka
            "arm_lens": (7.2, 6.6),
            "rt": +72.0,
            "rk": -84.0,
            "rf": 0.0,
            "front_lens": (6.0, 5.2),
            "front_hip_off": (-0.5, -5.2),
            "lt": +16.0,
            "lk": -98.0,
            "lf": +44.0,
            "back_lens": (4.6, 5.6),
            "back_hip_off": (-2.5, -5.4),
            "scab_off": (-0.5, -7.5),
            "scab_rear": -5,           # 2:1 (+26.5°) slope -> Kojiri Y~6px above 0px
            "scab_front": 6,
            "grip_off": (+2.0, -7.0),
        },
    ]

    frames = []
    for f_idx, sp in enumerate(specs):
        canvas = np.zeros((64, 64, 4), dtype=np.uint8)
        px = pelvis_x
        py = sp["pelvis_y"]

        # ── LAYER 1 (VERY BACK): Left Hand Grip + 2:1 Scabbard BEHIND Torso & Legs ──
        gx, gy = sp["grip_off"]
        draw_back_hand_behind_waist(canvas, px + gx, py + gy)
        sx, sy = sp["scab_off"]
        draw_crow_clean_scabbard_behind(
            canvas,
            px + sx,
            py + sy,
            slope_step_x=2,           # exact 2:1 (+26.5°) matching crow_clean_64.png & WallJump
            rear_steps=sp["scab_rear"],
            front_steps=sp["scab_front"],
        )

        # ── LAYER 2: Back Leg (Left Leg coiled under pelvis, heel lifted, toe on 0px) ──
        b_dx, b_dy = sp["back_hip_off"]
        b_tlen, b_clen = sp["back_lens"]
        draw_leg_3joint(
            canvas, px + b_dx, py + b_dy,
            sp["lt"], sp["lk"], sp["lf"],
            is_front_leg=False, pal=pal, thigh_len=b_tlen, calf_len=b_clen
        )

        # ── LAYER 3: Exact Slim CROW_WallJump(F4) Tailored Torso & Sharp Unmodified Head ──
        sh_x, sh_y = stamp_sheared_torso_and_head_clean_96(
            canvas, torso_core, head_img, px, py,
            sp["torso_deg"], sp["head_world_deg"],
        )

        # ── LAYER 4: Front Leg (Right Leg knee raised high, flat sole at 0px) ──
        f_dx, f_dy = sp["front_hip_off"]
        f_tlen, f_clen = sp["front_lens"]
        draw_leg_3joint(
            canvas, px + f_dx, py + f_dy,
            sp["rt"], sp["rk"], sp["rf"],
            is_front_leg=True, pal=pal, thigh_len=f_tlen, calf_len=f_clen
        )

        # ── LAYER 5 (FOREGROUND): Forward-bent Right Arm + white gloved fist ──
        u_len, flen = sp["arm_lens"]
        fx, fy = draw_right_arm_96(canvas, sh_x, sh_y, sp["r_sh"], sp["r_el"], upper_len=u_len, fore_len=flen)
        draw_bright_gloved_fist_96(canvas, fx, fy)

        canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

        # Ground strictly onto row 62 (0px CONTACT)
        canvas = ground_frame_to_row(canvas, target_row=62)

        ys_c, xs_c = np.where(canvas[:, :, 3] > 0)
        head_top = int(ys_c.min())
        char_h = int(ys_c.max()) - head_top + 1
        head_above = 62 - head_top
        kojiri_cyan = (canvas[:, :24, 3] > 0) & (canvas[:, :24, 2] > 180)
        kojiri_y = int(np.where(kojiri_cyan)[0].max()) if np.any(kojiri_cyan) else -1
        kojiri_above = (62 - kojiri_y) if kojiri_y >= 0 else -1
        foot_xs = np.where(canvas[62, :, 3] > 0)[0]
        foot_span = f"[{foot_xs.min()}..{foot_xs.max()}]" if len(foot_xs) > 0 else "none"
        print(
            f"Crouch v3 F{f_idx+1} ({sp['label']}): x[{xs_c.min()}..{xs_c.max()}] "
            f"y[{head_top}..{ys_c.max()}] HeadY={head_above}px (h={char_h}px) | "
            f"FeetX={foot_span} | Kojiri y={kojiri_y} (Y={kojiri_above}px above 0px)"
        )
        frames.append(canvas)

    # Save clean 128x64 sprite sheet (NO guide lines)
    sheet_w = 2 * 64
    sheet = np.zeros((64, sheet_w, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * 64:(i + 1) * 64, :] = fr

    out_sheet = os.path.join(crow_dir, "Sheets", "CROW_Crouch.png")
    Image.fromarray(sheet, "RGBA").save(out_sheet)
    print(f"Saved sprite sheet: {out_sheet} ({sheet_w}x64)")

    # Build 4x Nearest-Neighbor preview (512x256)
    scale = 4
    out_w, out_h = sheet_w * scale, 64 * scale
    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            bg[y, x] = [34, 38, 48, 255] if ((x // 16) + (y // 16)) % 2 == 0 else [44, 49, 62, 255]
    prev = Image.fromarray(bg, "RGBA")
    d_bg = ImageDraw.Draw(prev)

    ground_base = 62
    ground_line_y = (ground_base + 1) * scale - 1  # 251
    d_bg.rectangle([(0, ground_line_y + 1), (out_w - 1, out_h - 1)], fill=(22, 26, 34, 255))
    d_bg.line([(0, ground_line_y), (out_w - 1, ground_line_y)], fill=(0, 230, 180, 255), width=2)

    # Standing reference head height dashed line at Y = 47px above 0px
    stand_head_row = ground_base - 47  # 15
    stand_y = stand_head_row * scale
    for x in range(0, out_w, 12):
        d_bg.line([(x, stand_y), (min(out_w - 1, x + 6), stand_y)], fill=(255, 190, 60, 200), width=1)
    d_bg.text((6, stand_y - 12), "STAND Y=47px", fill=(255, 200, 90, 240))

    prev.alpha_composite(Image.fromarray(sheet, "RGBA").resize((out_w, out_h), Image.NEAREST), (0, 0))
    draw = ImageDraw.Draw(prev)

    badge_specs = [
        ("F1 Crouch Transition", "H~39px | T+10 H-8", "Coiled Transition | 0px"),
        ("F2 Coiled Crouch",     "H~32px | T+15 H-12", "RT+72/-84 LT+16/-98 | 0px"),
    ]

    for f in range(2):
        fx = f * (64 * scale)
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(120, 135, 165, 255), width=2)

        # Small floor tick mark BELOW ground line ONLY (zero vertical lines over character!)
        cx_tick = fx + 32 * scale
        draw.line([(cx_tick, ground_line_y + 1), (cx_tick, out_h - 1)], fill=(255, 255, 255, 200), width=2)

        title, s1, s2 = badge_specs[f]
        draw.rectangle([(fx + 4, 4), (fx + 160, 43)], fill=(14, 18, 26, 220), outline=(70, 95, 130, 255))
        draw.text((fx + 8, 6), title, fill=(80, 245, 255, 255))
        draw.text((fx + 8, 18), s1, fill=(215, 228, 245, 255))
        draw.text((fx + 8, 30), s2, fill=(185, 205, 230, 255))

        draw.rectangle([(fx + 166, 4), (fx + 252, 18)], fill=(14, 18, 26, 210))
        draw.text((fx + 170, 6), "CONTACT (0px)", fill=(0, 230, 180, 255))

    out_prev = os.path.join(crow_dir, "preview_crouch_v3.png")
    prev.save(out_prev)
    print(f"Saved 4x inspection preview: {out_prev} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_crouch_v3_sheet(crow_dir)
