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
from generate_death import (
    extract_suit_torso_core,
)


def extract_clean_slide_torso_core(torso_katana):
    """Strip protruding scabbard & hilt pixels plus the 1px hilt-socket notch at y=25/30-31 for a clean tailored jacket edge."""
    core = extract_suit_torso_core(torso_katana)
    core[25, 38:, :] = 0
    core[25, 37] = OUTLINE
    for y in (30, 31):
        if core[y, 37, 3] == 0:
            core[y, 37] = OUTLINE
    return core


def stamp_sheared_torso_and_head_clean_96(layer, torso_core, head_img, pelvis_x, pelvis_y, torso_deg, head_world_deg):
    """
    Shear-based torso stamping (matching Slash_1 / DashSlash / Run) so 1px white shirt lapels
    and necktie remain cleanly contiguous at -34°..-14° without nearest-neighbor pixel breakup.
    Attaches Head rotated to exact head_world_deg onto the shifted collar top.
    Returns (RightShoulder_X, RightShoulder_Y) in 96x64 coordinates.
    """
    h, w, _ = layer.shape
    src_cx = 30.0
    pelvis_y_src = 35.0
    rad = math.radians(torso_deg)
    if torso_deg < 0:
        # Stronger deep-slide recline & drop so F1 (-28°) vs F2 (-40°) read distinctly lower/leaned back
        shear_k = math.sin(rad) * 0.90
        drop_k = (1.0 - math.cos(rad)) * 0.45
        scale_y = max(0.75, 1.0 - drop_k)
    else:
        shear_k = math.sin(rad) * 0.65
        drop_k = (1.0 - math.cos(rad)) * 0.35
        scale_y = max(0.75, 1.0 - drop_k)

    dy_pelvis = pelvis_y - pelvis_y_src
    dx_int = int(round(pelvis_x - src_cx))
    dy_int = int(round(dy_pelvis))

    for ny in range(h):
        local_y = ny - dy_int
        if local_y < pelvis_y_src:
            sy = int(round(pelvis_y_src + (local_y - pelvis_y_src) / scale_y))
        else:
            sy = int(local_y)
        if sy < 0 or sy >= 64:
            continue
        span = max(0.0, pelvis_y_src - min(sy, pelvis_y_src))
        lean_shift = span * shear_k
        for nx in range(w):
            sx = int(round(nx - dx_int - lean_shift))
            if 0 <= sx < 64 and torso_core[sy, sx, 3] > 0:
                layer[ny, nx] = torso_core[sy, sx]

    # Collar anchor & rotated Head
    collar_span = pelvis_y_src - 14.5
    collar_shift = collar_span * shear_k
    collar_drop = collar_span * (1.0 - scale_y)
    neck_wx = pelvis_x + collar_shift - 0.5
    neck_wy = 14.5 + dy_int + collar_drop + 1.0

    head_pivot_src = (29.5, 12.0)
    h_rot = np.array(
        Image.fromarray(head_img, "RGBA").rotate(-head_world_deg, resample=Image.NEAREST, center=head_pivot_src)
    )
    h_dx = int(round(neck_wx - head_pivot_src[0]))
    h_dy = int(round(neck_wy - head_pivot_src[1]))
    for y in range(64):
        for x in range(64):
            if h_rot[y, x, 3] > 0:
                nx = x + h_dx
                ny = y + h_dy
                if 0 <= nx < w and 0 <= ny < h:
                    layer[ny, nx] = h_rot[y, x]

    # Shoulder anchor matching Torso jacket shoulder (26.0, 17.5)
    sh_span = pelvis_y_src - 17.5
    sh_wx = 26.0 + dx_int + sh_span * shear_k
    sh_wy = 17.5 + dy_int + sh_span * (1.0 - scale_y)
    return sh_wx, sh_wy


def draw_crow_clean_scabbard_behind(canvas, hx, hy, slope_step_x=2, rear_steps=-8, front_steps=8):
    """
    Render CROW's authentic sheathed katana BEHIND Torso & Legs, matching crow_clean_64.png:
    - slope_step_x=2 -> 2:1 (+26.5°); slope_step_x=3 -> 3:1 (+18.4°, keeps Kojiri clear above ground in low knee-slides)
    - Middle sheath sits under Torso/Pelvis/Front Thigh (naturally occluded when torso & legs draw on top!)
    - Only rear Kojiri tip and front Tsuba + Tsuka protrude outside silhouette with 1-2px restrained cyan accents
    """
    h, w, _ = canvas.shape
    OL = (1, 0, 10, 255)
    SCAB_HI = (40, 44, 55, 255)
    SCAB_DARK = (15, 17, 30, 255)
    TSUBA_COL = (77, 89, 105, 255)
    TSUKA_WRAP = (44, 48, 60, 255)
    CYAN_ACCENT = (0, 225, 255, 255)
    TEAL_RIM = (6, 95, 125, 255)

    buf = np.zeros_like(canvas)
    cx, cy = int(round(hx)), int(round(hy))
    tsuba_k = 3 if slope_step_x >= 3 else 4

    for k in range(rear_steps, front_steps + 1):
        px0 = cx + k * slope_step_x
        py0 = cy - k
        for ox in range(slope_step_x):
            px = px0 + ox
            if not (1 <= px < w - 1 and 2 <= py0 < h - 2):
                continue
            if k < tsuba_k:
                if k == rear_steps:
                    buf[py0, px] = CYAN_ACCENT if ox == 0 else TEAL_RIM
                    if py0 - 1 >= 1:
                        buf[py0 - 1, px] = SCAB_HI
                else:
                    buf[py0, px] = SCAB_DARK
                    if py0 - 1 >= 1:
                        buf[py0 - 1, px] = SCAB_HI
            elif k == tsuba_k:
                if ox == 0:
                    for oy in (-1, 0, 1):
                        if 1 <= py0 + oy < h - 1:
                            buf[py0 + oy, px] = TSUBA_COL if oy == 0 else OL
                elif ox == 1:
                    buf[py0, px] = CYAN_ACCENT
                else:
                    buf[py0, px] = TSUKA_WRAP
            else:
                if k == front_steps and ox == slope_step_x - 1:
                    buf[py0, px] = CYAN_ACCENT
                else:
                    buf[py0, px] = TSUKA_WRAP
                    if ox == 0 and py0 - 1 >= 1:
                        buf[py0 - 1, px] = SCAB_HI

    alpha = buf[:, :, 3] > 0
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if alpha[y, x]:
                for oy, ox in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                    ny_i, nx_i = y + oy, x + ox
                    if not alpha[ny_i, nx_i] and canvas[ny_i, nx_i, 3] == 0:
                        canvas[ny_i, nx_i] = OL
    canvas[alpha] = buf[alpha]


def draw_back_hand_behind_waist(canvas, hx, hy):
    """Subtle dark left sleeve/hand behind torso gripping front waist/Tsuka edge."""
    h, w, _ = canvas.shape
    cx, cy = int(round(hx)), int(round(hy))
    for oy in range(-1, 2):
        for ox in range(-2, 2):
            px, py = cx + ox, cy + oy
            if 1 <= px < w - 1 and 1 <= py < h - 1:
                if abs(ox) <= 1 and abs(oy) <= 0:
                    canvas[py, px] = GUNMETAL_MID
                elif canvas[py, px, 3] == 0:
                    canvas[py, px] = OUTLINE


def draw_sharp_slide_speed_lines(layer, char_snapshot, count=4):
    """
    F1 Only Speed Lines:
    4 razor-thin 1px horizontal #00F0FF velocity streaks behind shoulders & upper back.
    """
    h, w, _ = layer.shape
    CYAN = (0, 240, 255, 255)
    CYAN_TAIL = (0, 175, 220, 210)
    WHITE_TIP = (255, 255, 255, 255)

    lines = [
        (26, 3, 21, False),
        (32, 1, 23, True),
        (38, 4, 20, False),
        (43, 2, 16, True),
    ][:count]

    for sy, x0, x1, bright_tip in lines:
        for x in range(x0, x1 + 1):
            if 1 <= x < w - 2 and char_snapshot[sy, x, 3] == 0:
                if bright_tip and x >= x1 - 2:
                    layer[sy, x] = WHITE_TIP if x == x1 - 1 else CYAN
                elif x <= x0 + 3:
                    layer[sy, x] = CYAN_TAIL
                else:
                    layer[sy, x] = CYAN


def draw_slide_floor_sparks(layer, pts):
    """Crisp 1px cyan/white ground-friction sparks along floor row 60..62 (0px CONTACT)."""
    h, w, _ = layer.shape
    for px, py, col in pts:
        ix, iy = int(round(px)), int(round(py))
        if 1 <= ix < w - 2 and 1 <= iy <= 62 and layer[iy, ix, 3] == 0:
            layer[iy, ix] = col


def build_slide_v4_sheet(crow_dir):
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)

    torso_katana = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    torso_core = extract_clean_slide_torso_core(torso_katana)
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))

    pelvis_x = 32.0
    WHITE = (255, 255, 255, 255)
    CYAN = (0, 240, 255, 255)
    ICE = (140, 248, 255, 255)

    # 5-frame Cinematic Deep Low Slide v4:
    # - F1: Slide Entry (Torso -28°, Head +22° rel -> -6° world, R+72/-8/-40 heel slide 0px, L-28/-75 tucked back,
    #       Right Arm swept behind back, 3:1 scabbard behind body, 4x razor #00F0FF speed lines + front heel sparks)
    # - F2: Peak Low Slide (Torso -40°, Head +28° rel -> -12° world, lowest pelvis, R+82/-6/-42 stretched straight along 0px,
    #       L-56/-36 flat low under body, Right Arm grazing behind near 0px ground, NO upper speed lines,
    #       intense white + cyan friction spark debris behind trailing glove & floor contact)
    # - F3: Push-Up Decel (Torso +16°, Head -12° rel -> +4° world, 1/2 rise braking bridge, R+52/-68 flat sole, L-34/-14 toe push)
    # - F4 & F5: Exact preview_slide_v3.png Combat Ready & Recovery Bridge
    specs = [
        {
            "label": "F1 Slide Entry",
            "pelvis_y": 50.5,
            "torso_deg": -28.0,
            "head_world_deg": -4.0,   # visor locked sharply ahead
            "r_sh": -46.0,
            "r_el": +10.0,
            "rt": +70.0,
            "rk": -8.0,               # calf_world = +62° slight knee elasticity, sliding forward on heel
            "rf": -48.0,              # toe tilted cleanly UP, heel grounded at 0px
            "front_lens": (11.0, 10.6),
            "front_hip_dy": 0.0,
            "lt": -28.0,              # back thigh angled down-back
            "lk": -74.0,              # calf_world = -102° compact tucked back shin
            "lf": +14.0,
            "back_lens": (10.5, 10.2),
            "back_hip_dy": 0.8,
            "scab_slope_x": 3,        # gentle 3:1 (+18.4°) keeping Kojiri above 0px floor
            "scab_off": (-0.5, -2.5),
            "scab_rear": -6,
            "scab_front": 6,
            "grip_off": (3.5, -2.5),
            "vfx": "entry",
        },
        {
            "label": "F2 Peak Low Slide",
            "pelvis_y": 54.0,         # lowest hitbox ground-skim center of gravity
            "torso_deg": -40.0,
            "head_world_deg": -8.0,   # craning forward through deep low recline
            "r_sh": -26.0,
            "r_el": +6.0,             # white gloved fist trailing behind & grazing near 0px ground
            "rt": +82.0,
            "rk": -6.0,               # calf_world = +76° near-straight front leg skimming floor
            "rf": -48.0,              # toe pointed cleanly UP, heel sliding on 0px
            "front_lens": (11.4, 11.2),
            "front_hip_dy": 0.6,
            "lt": -58.0,              # tucked flat low along floor under hips
            "lk": -34.0,              # calf_world = -92° horizontal low tucked back shin
            "lf": -165.0,
            "back_lens": (10.2, 10.2),
            "back_hip_dy": 1.4,
            "scab_slope_x": 3,        # gentle 3:1 (+18.4°) Kojiri clear above ground
            "scab_off": (0.5, -3.5),
            "scab_rear": -5,
            "scab_front": 5,
            "grip_off": (3.0, -3.0),
            "vfx": "peak",
        },
        {
            "label": "F3 Push-Up Decel",
            "pelvis_y": 45.5,         # smooth 1/2 rise braking bridge between F2 & F4
            "torso_deg": +16.0,
            "head_world_deg": +4.0,   # +16 - 12 = +4°
            "r_sh": -12.0,            # right arm retracting beside torso
            "r_el": +32.0,
            "rt": +52.0,
            "rk": -68.0,              # calf_world = -16° planting full front sole on 0px to brake
            "rf": 0.0,
            "front_lens": (11.2, 11.2),
            "front_hip_dy": 0.2,
            "lt": -34.0,
            "lk": -14.0,              # calf_world = -48° back toe pushing off ground
            "lf": +34.0,
            "back_lens": (11.4, 11.4),
            "back_hip_dy": 1.0,
            "scab_slope_x": 2,        # 2:1 (+26.5°) transitioning cleanly into F4/F5
            "scab_off": (-0.5, 0.2),
            "scab_rear": -8,
            "scab_front": 8,
            "grip_off": None,
            "vfx": "decel",
        },
        {
            "label": "F4 Combat Ready",
            "pelvis_y": 41.0,
            "torso_deg": +14.0,
            "head_world_deg": +4.0,
            "r_sh": +12.0,
            "r_el": +34.0,
            "rt": +40.0,
            "rk": -56.0,
            "rf": 0.0,
            "front_lens": (11.5, 11.5),
            "front_hip_dy": 0.5,
            "lt": -26.0,
            "lk": -38.0,
            "lf": +22.0,
            "back_lens": (11.0, 11.0),
            "back_hip_dy": 0.5,
            "scab_slope_x": 2,
            "scab_off": (-0.5, 0.5),
            "scab_rear": -8,
            "scab_front": 8,
            "grip_off": (-2.0, -1.0),
            "vfx": "none",
        },
        {
            "label": "F5 Recovery Bridge",
            "pelvis_y": 38.0,
            "torso_deg": +4.0,
            "head_world_deg": +2.0,
            "r_sh": +6.0,
            "r_el": +22.0,
            "rt": +18.0,
            "rk": -24.0,
            "rf": 0.0,
            "front_lens": (11.5, 11.5),
            "front_hip_dy": 0.5,
            "lt": -14.0,
            "lk": -10.0,
            "lf": 0.0,
            "back_lens": (11.0, 11.0),
            "back_hip_dy": 0.0,
            "scab_slope_x": 2,
            "scab_off": (-0.5, 0.5),
            "scab_rear": -8,
            "scab_front": 8,
            "grip_off": (-2.0, -1.0),
            "vfx": "none",
        },
    ]

    frames = []
    for f_idx, sp in enumerate(specs):
        canvas = np.zeros((64, 96, 4), dtype=np.uint8)
        px = pelvis_x
        py = sp["pelvis_y"]

        # ── LAYER 1 (VERY BACK): Sheathed Katana + Left Grip Hand BEHIND Torso & Legs ──
        if sp["grip_off"] is not None:
            gx, gy = sp["grip_off"]
            draw_back_hand_behind_waist(canvas, px + gx, py + gy)
        sx_off, sy_off = sp["scab_off"]
        draw_crow_clean_scabbard_behind(
            canvas,
            px + sx_off,
            py + sy_off,
            slope_step_x=sp["scab_slope_x"],
            rear_steps=sp["scab_rear"],
            front_steps=sp["scab_front"],
        )

        # ── LAYER 2: Back leg (Left knee/shin scraping ground in F1-F2, pushing off in F3) ──
        b_tlen, b_clen = sp["back_lens"]
        draw_leg_3joint(
            canvas, px - 1.5, py + sp["back_hip_dy"],
            sp["lt"], sp["lk"], sp["lf"],
            is_front_leg=False, pal=pal, thigh_len=b_tlen, calf_len=b_clen
        )

        # ── LAYER 3: Sheared Torso + Head ──
        sh_x, sh_y = stamp_sheared_torso_and_head_clean_96(
            canvas, torso_core, head_img, px, py,
            sp["torso_deg"], sp["head_world_deg"],
        )

        # ── LAYER 4: Front leg (Right bent knee & flat sole on 0px) ──
        f_tlen, f_clen = sp["front_lens"]
        draw_leg_3joint(
            canvas, px + 1.0, py + sp["front_hip_dy"],
            sp["rt"], sp["rk"], sp["rf"],
            is_front_leg=True, pal=pal, thigh_len=f_tlen, calf_len=f_clen
        )

        # ── LAYER 5 (FOREGROUND): Right Arm + bright gloved fist ──
        fx, fy = draw_right_arm_96(canvas, sh_x, sh_y, sp["r_sh"], sp["r_el"], upper_len=9.8, fore_len=9.0)
        draw_bright_gloved_fist_96(canvas, fx, fy)

        canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

        # ── Ground strictly to row 62 (0px CONTACT) ──
        canvas = ground_frame_to_row(canvas, target_row=62)

        # ── LAYER 6: Cinematic Deep Low Slide VFX (F1 speed lines + heel sparks; F2 spark burst only) ──
        char_snap = canvas.copy()
        if sp["vfx"] == "entry":
            draw_sharp_slide_speed_lines(canvas, char_snap, count=4)
            draw_slide_floor_sparks(canvas, [
                (47, 62, WHITE), (44, 62, CYAN), (41, 61, CYAN), (38, 62, ICE),
                (17, 61, CYAN), (14, 62, WHITE),
            ])
        elif sp["vfx"] == "peak":
            # NO upper speed lines on F2 — concentrated white + cyan friction spark debris from trailing glove & floor contact
            gx_spark = max(4, int(round(fx)) - 2)
            gy_spark = min(61, max(50, int(round(fy))))
            draw_slide_floor_sparks(canvas, [
                # Debris spray shooting backward from trailing gloved hand grazing near ground
                (gx_spark - 1, gy_spark - 1, WHITE),
                (gx_spark - 3, gy_spark,     CYAN),
                (gx_spark - 5, gy_spark - 2, CYAN),
                (gx_spark - 4, min(62, gy_spark + 2), WHITE),
                (gx_spark - 7, min(62, gy_spark + 1), ICE),
                (gx_spark - 2, min(62, gy_spark + 3), CYAN),
                # Floor friction trail along lower sliding silhouette & heel contact
                (15, 62, WHITE), (18, 61, CYAN), (22, 62, CYAN),
                (26, 62, WHITE), (39, 62, CYAN), (44, 61, WHITE),
                (48, 62, CYAN),  (51, 62, WHITE),
            ])
        elif sp["vfx"] == "decel":
            draw_slide_floor_sparks(canvas, [
                (41, 62, CYAN), (19, 62, WHITE),
            ])

        ys_c, xs_c = np.where(canvas[:, :, 3] > 0)
        head_top = int(ys_c.min())
        print(f"Slide v4 F{f_idx+1} ({sp['label']}): x[{xs_c.min()}..{xs_c.max()}] y[{head_top}..{ys_c.max()}] (h={ys_c.max()-head_top+1}px)")
        frames.append(canvas)

    # Assemble 480x64 sprite sheet (5 frames of 96x64)
    sheet_w = 5 * 96
    sheet = np.zeros((64, sheet_w, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * 96:(i + 1) * 96, :] = fr

    out_sheet = os.path.join(crow_dir, "Sheets", "CROW_Slide.png")
    Image.fromarray(sheet, "RGBA").save(out_sheet)
    print(f"Saved {out_sheet} ({sheet_w}x64, 5 frames of 96x64)")

    # Build 4x Nearest-Neighbor preview (1920x256)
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
        ("F1 Slide Entry",       "T-28 H+22 | Arm-48/+10", "R+72/-8/+40t | 4x SpeedLine", "CONTACT (0px)"),
        ("F2 Peak Low Slide",    "T-40 H+28 | Arm-32/+8",  "Lowest | Hand+Floor Sparks",  "CONTACT (0px)"),
        ("F3 Push-Up Decel",     "T+16 H-12 | 1/2 Rise",   "R+52/-68 L-34/-48 | Brake",   "CONTACT (0px)"),
        ("F4 Combat Ready",      "T+14 H-10 | QuickDraw",  "R+40/-56 L-26/-38 | Hilt",    "CONTACT (0px)"),
        ("F5 Recovery Bridge",   "T+4 H-2 | Stand",        "R+18/-24 L-14/-10 | Idle",    "CONTACT (0px)"),
    ]

    for f in range(5):
        fx = f * (96 * scale)
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(110, 125, 150, 255), width=2)
        px_line = fx + 32 * scale
        draw.line([(px_line, 0), (px_line, ground_line_y)], fill=(90, 140, 190, 90), width=1)

        title, s1, s2, ground_tag = badge_specs[f]
        bx0 = fx + (96 * scale) - 186
        bx1 = fx + (96 * scale) - 4
        draw.rectangle([(bx0, 3), (bx1, 42)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
        draw.text((bx0 + 4, 5), title, fill=(80, 245, 255, 255))
        draw.text((bx0 + 4, 17), s1, fill=(210, 225, 245, 255))
        draw.text((bx0 + 4, 29), s2, fill=(185, 205, 230, 255))

        draw.rectangle([(fx + 4, 3), (fx + 106, 17)], fill=(16, 20, 28, 210))
        draw.text((fx + 8, 5), ground_tag, fill=(0, 230, 180, 255))

    out_prev = os.path.join(crow_dir, "preview_slide_v4.png")
    prev.save(out_prev)
    print(f"Saved 4x preview: {out_prev} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_slide_v4_sheet(crow_dir)
