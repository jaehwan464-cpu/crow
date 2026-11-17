import os
import math
import numpy as np
from PIL import Image, ImageDraw

from generate_natural_run import (
    OUTLINE,
    SUIT_DARK,
    SUIT_BACK_BASE,
    GUNMETAL_MID,
    extract_lower_body_palette,
    draw_segment_fill,
    composite_with_1px_outline,
    quantize_to_exact_crow_palette,
)
from generate_slide import (
    extract_clean_slide_torso_core,
    draw_crow_clean_scabbard_behind,
)


def extract_armless_tailored_torso(torso_katana):
    """
    Remove both the protruding hilt pixels AND the straight hanging 'at-attention' arm
    (left side x<=27 for y>=19) from Torso_Katana.png so no vertical idle arm remains.
    Keeps the 1px white shirt, dark tie, lapels, and tailored jacket crisp.
    """
    core = extract_clean_slide_torso_core(torso_katana)
    # Strip the hanging vertical sleeve on x <= 27 from y=19 down to waist y=36
    for y in range(19, 37):
        core[y, :28, :] = 0
        # Ensure clean 1px dark jacket outline along left torso border
        if core[y, 28, 3] > 0:
            core[y, 27] = OUTLINE
    # Smooth shoulder roundness at y=16..18
    core[16, :25, :] = 0
    core[17, :25, :] = 0
    core[18, :26, :] = 0
    for y in (16, 17):
        if core[y, 25, 3] > 0:
            core[y, 24] = OUTLINE
    if core[18, 26, 3] > 0:
        core[18, 25] = OUTLINE
    return core


def stamp_torso_and_left_facing_head_64(layer, torso_core, head_img, pelvis_x, pelvis_y, torso_deg, head_world_deg):
    """
    Stamp armless tailored Torso sheared by torso_deg, and attach Head horizontally FLIPPED
    so CROW looks LEFT into open air (black helmet outline + glowing #00F0FF visor facing -X).
    Returns (RightWallShoulder_XY, LeftFrontShoulder_XY) in 64x64 coordinates.
    """
    h, w, _ = layer.shape
    src_cx = 32.0
    pelvis_y_src = 35.0
    rad = math.radians(torso_deg)
    shear_k = math.sin(rad) * 0.60
    drop_k = (1.0 - math.cos(rad)) * 0.35
    scale_y = max(0.80, 1.0 - drop_k)

    dy_int = int(round(pelvis_y - pelvis_y_src))
    dx_int = int(round(pelvis_x - src_cx))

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

    # Collar anchor & horizontally flipped Head (looking LEFT -X away from right wall X=44)
    collar_span = pelvis_y_src - 15.0
    collar_shift = collar_span * shear_k
    collar_drop = collar_span * (1.0 - scale_y)
    neck_wx = pelvis_x + collar_shift - 0.5
    neck_wy = 15.0 + dy_int + collar_drop + 1.0

    # Flip Head horizontally so visor faces LEFT (-X); source nose/visor at x~33 -> flipped at x~30
    head_flipped = Image.fromarray(head_img, "RGBA").transpose(Image.FLIP_LEFT_RIGHT)
    head_pivot_flipped = (63.0 - 29.5, 12.0)  # (33.5, 12.0)
    h_rot = np.array(head_flipped.rotate(-head_world_deg, resample=Image.NEAREST, center=head_pivot_flipped))
    h_dx = int(round(neck_wx - head_pivot_flipped[0]))
    h_dy = int(round(neck_wy - head_pivot_flipped[1]))
    for y in range(64):
        for x in range(64):
            if h_rot[y, x, 3] > 0:
                nx = x + h_dx
                ny = y + h_dy
                if 0 <= nx < w and 0 <= ny < h:
                    layer[ny, nx] = h_rot[y, x]

    # Wall-side upper shoulder (front-right edge of jacket above chest)
    sh_span = pelvis_y_src - 18.0
    r_sh_x = 35.5 + dx_int + sh_span * shear_k
    r_sh_y = 18.0 + dy_int + sh_span * (1.0 - scale_y)

    # Near-side shoulder (left/back edge of jacket for quick-draw LeftArm)
    l_sh_x = 28.5 + dx_int + sh_span * shear_k
    l_sh_y = 18.5 + dy_int + sh_span * (1.0 - scale_y)
    return (r_sh_x, r_sh_y), (l_sh_x, l_sh_y)


def draw_right_wall_arm_64(canvas, sh_x, sh_y, el_x, el_y, palm_y, wall_x=44):
    """
    Draw CROW's raised right arm cleanly emerging from the revealed right shoulder (right of head),
    bending up through (el_x, el_y) and pressing a white-gloved palm flush onto X = wall_x.
    Never overlaps the left-facing helmet or protrudes > wall_x.
    """
    wr_x = wall_x - 2.0
    wr_y = float(palm_y)

    arm_buf = np.zeros_like(canvas)
    # Dark tailored sleeve (rim highlight on top-left leading edge)
    draw_segment_fill(arm_buf, sh_x, sh_y, el_x, el_y, 2.0, 1.85, SUIT_DARK, rim_col=GUNMETAL_MID)
    draw_segment_fill(arm_buf, el_x, el_y, wr_x, wr_y, 1.80, 1.55, SUIT_DARK, rim_col=GUNMETAL_MID)
    composite_with_1px_outline(canvas, arm_buf)

    # White/silver gloved palm pressing flat against X = wall_x (outline pixel at x=wall_x)
    DARK = (1, 0, 6, 255)
    GLOVE_MID = (104, 118, 144, 255)
    GLOVE_HI = (195, 213, 227, 255)
    GLOVE_WHITE = (224, 236, 245, 255)

    palm = np.zeros_like(canvas)
    py_c = int(round(palm_y))
    # Wrist cuff + vertical flat palm braced flush on wall_x - 1
    for oy in range(-2, 2):
        for ox in range(-2, 0):
            px = wall_x + ox  # 42, 43
            py = py_c + oy
            if 1 <= px < 63 and 1 <= py < 63:
                if ox == -1:
                    palm[py, px] = GLOVE_WHITE if oy <= 0 else GLOVE_HI
                else:
                    palm[py, px] = GLOVE_HI if oy <= 0 else GLOVE_MID
    # Thumb/wrist bridge back toward forearm
    if 1 <= py_c + 1 < 63:
        palm[py_c + 1, wall_x - 3] = GLOVE_MID
    if 1 <= py_c < 63:
        palm[py_c, wall_x - 3] = GLOVE_HI

    alpha = palm[:, :, 3] > 0
    for y in range(1, 63):
        for x in range(1, 63):
            if not alpha[y, x]:
                if alpha[y - 1, x] or alpha[y + 1, x] or alpha[y, x - 1] or alpha[y, x + 1]:
                    if x <= wall_x:
                        canvas[y, x] = DARK
    canvas[alpha] = palm[alpha]


def draw_bent_quickdraw_left_arm_64(canvas, sh_x, sh_y, el_x, el_y, hand_x, hand_y):
    """
    Draw CROW's bent near-side LeftArm (no vertical at-attention arm!):
    bent elbow near rib/waist and white gloved hand resting directly atop front Tsuka katana hilt.
    """
    arm_buf = np.zeros_like(canvas)
    draw_segment_fill(arm_buf, sh_x, sh_y, el_x, el_y, 2.05, 1.85, SUIT_DARK, rim_col=GUNMETAL_MID)
    draw_segment_fill(arm_buf, el_x, el_y, hand_x, hand_y, 1.80, 1.55, SUIT_DARK, rim_col=GUNMETAL_MID)
    composite_with_1px_outline(canvas, arm_buf)

    # Crisp white-gloved assassin hand resting atop front katana hilt (Tsuka)
    DARK = (1, 0, 6, 255)
    GLOVE_MID = (104, 118, 144, 255)
    GLOVE_HI = (205, 222, 236, 255)
    cx, cy = int(round(hand_x)), int(round(hand_y))
    grip = np.zeros_like(canvas)
    for oy in (-1, 0, 1):
        for ox in (-1, 0, 1):
            px, py = cx + ox, cy + oy
            if 1 <= px < 63 and 1 <= py < 63 and (abs(ox) + abs(oy) <= 1 or (ox == 1 and oy == 0)):
                grip[py, px] = GLOVE_HI if oy <= 0 else GLOVE_MID
    alpha = grip[:, :, 3] > 0
    for y in range(1, 63):
        for x in range(1, 63):
            if not alpha[y, x] and (alpha[y - 1, x] or alpha[y + 1, x] or alpha[y, x - 1] or alpha[y, x + 1]):
                canvas[y, x] = DARK
    canvas[alpha] = grip[alpha]


def draw_vertical_shin_wall_leg(canvas, hip_x, hip_y, knee_x, knee_y, ankle_x, ankle_y, is_front_leg, pal, wall_x=44):
    """
    Explicit IK-placed wall-brace leg guaranteeing:
    - Knee strictly inside X <= 42 (never protruding toward X=44 wall)
    - Vertical/near-vertical front shin (ankle_x aligned cleanly under knee_x)
    - Dress shoe toe & sole extended forward to flush contact on X = wall_x (no pixel > wall_x).
    Returns shoe tip (wall_x, toe_y).
    """
    assert knee_x <= 42.1, f"Knee X={knee_x} exceeds wall safety X<=42!"
    buf = np.zeros_like(canvas)

    base_col = pal["base_right"] if is_front_leg else pal["base_left"]
    shadow_col = pal["shadow"]
    crease_col = pal["crease_right"] if is_front_leg else pal["crease_left"]
    crease_hi = pal["crease_right_hi"] if is_front_leg else pal["crease_left"]
    ol = pal["outline"]
    shine_mid = pal["shoe_shine_mid"]
    shine_hi = pal["shoe_shine_bright"] if is_front_leg else pal["shoe_shine_mid"]

    # Render thigh & calf slacks with tailored slate crease along front-top edge
    def fill_seg(x0, y0, x1, y1, r0, r1, is_calf=False):
        dx, dy = x1 - x0, y1 - y0
        len_sq = dx * dx + dy * dy
        seg_len = math.hypot(dx, dy)
        if seg_len < 1e-4:
            return
        nx, ny = dy / seg_len, -dx / seg_len  # anterior/top normal for crease
        max_r = max(r0, r1) + 2.0
        for py in range(max(1, int(min(y0, y1) - max_r)), min(63, int(max(y0, y1) + max_r) + 1)):
            for px in range(max(1, int(min(x0, x1) - max_r)), min(wall_x, int(max(x0, x1) + max_r) + 1)):
                t = max(0.0, min(1.0, ((px - x0) * dx + (py - y0) * dy) / len_sq))
                cx, cy = x0 + t * dx, y0 + t * dy
                r = r0 + t * (r1 - r0)
                dist = math.hypot(px - cx, py - cy)
                if dist <= r:
                    proj = (px - cx) * nx + (py - cy) * ny
                    if is_calf and t >= 0.86 and r <= dist + 0.85:
                        buf[py, px] = ol
                    elif abs(proj - 0.15 * r) <= 0.75:
                        buf[py, px] = crease_hi if (t < 0.55 and is_front_leg) else crease_col
                    elif proj < -0.30 * r:
                        buf[py, px] = shadow_col
                    else:
                        buf[py, px] = base_col

    fill_seg(hip_x, hip_y, knee_x, knee_y, 2.75, 2.35, is_calf=False)
    fill_seg(knee_x, knee_y, ankle_x, ankle_y, 2.30, 1.75, is_calf=True)

    # Crisp dress shoe extending forward from ankle to flush X = wall_x wall press
    ay = int(round(ankle_y))
    ax = int(round(ankle_x))
    # Ankle cuff / heel back
    for py in (ay, ay + 1, ay + 2):
        for px in range(max(1, ax - 1), wall_x):
            if 1 <= py < 63:
                if py == ay and px >= ax:
                    buf[py, px] = shine_hi if px >= wall_x - 2 else shine_mid
                elif py == ay + 1:
                    buf[py, px] = shine_mid if px == wall_x - 1 else base_col
                else:
                    buf[py, px] = base_col
    # Toe tip angled slightly up along wall_x - 1 for wall grip silhouette
    if 1 <= ay - 1 < 63:
        buf[ay - 1, wall_x - 2] = shine_mid
        buf[ay - 1, wall_x - 1] = shine_hi if is_front_leg else pal["crease_right_hi"]

    # Unified 1px dark outline cleanly stopping at X = wall_x (never > wall_x)
    alpha = buf[:, :, 3] > 0
    for y in range(1, 63):
        for x in range(1, wall_x + 1):
            if not alpha[y, x]:
                if alpha[y - 1, x] or alpha[y + 1, x] or alpha[y, x - 1] or (x + 1 < 64 and alpha[y, x + 1]):
                    canvas[y, x] = ol
    canvas[alpha] = buf[alpha]
    return float(wall_x), float(ay - 1)


def draw_wall_sparks(canvas, pts):
    h, w, _ = canvas.shape
    for px, py, col in pts:
        ix, iy = int(round(px)), int(round(py))
        if 0 <= ix <= 44 and 1 <= iy < h - 1:
            canvas[iy, ix] = col


def build_wall_slide_v2_sheet(crow_dir):
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)

    torso_katana = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    torso_core = extract_armless_tailored_torso(torso_katana)
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))

    wall_x = 44
    pelvis_x = 31.5  # centered cleanly near 32px while giving open knee/arm clearance before X=44 wall

    CYAN = (0, 240, 255, 255)
    WHITE = (255, 255, 255, 255)
    ICE = (150, 248, 255, 255)
    DIM_CYAN = (0, 175, 215, 210)

    # 3-frame CROW_WallSlide v2 (64x64 per frame, 192x64 total, 12 FPS, Loop = true):
    # - Head flipped LEFT (-X) showing crisp helmet contour + cyan #00F0FF visor
    # - RightArm clearly connects revealed right shoulder -> elbow -> wrist -> white gloved palm on X=44
    # - LeftArm bent naturally gripping waist Tsuka hilt (ZERO at-attention hanging arm)
    # - Front leg knee raised chest-high with vertical shin (knee X<=41) -> shoe pressed on X=44
    # - Back leg 11px lower (knee X<=39) -> shoe pressed on X=44
    # - F1: baseline | F2: exact +1px body/head/arm drop + +1px tighter raised knee | F3: rebound back to F1
    specs = [
        {
            "label": "F1 Wall Grip",
            "pelvis_y": 37.0,
            "torso_deg": +6.0,
            "head_world_deg": +6.0,   # left-facing head tilted slightly down/outward toward player horizon
            "r_el": (40.0, 14.5),     # clear open-air elbow outside helmet (X <= 42)
            "palm_y": 11,
            "l_el": (24.5, 28.0),     # bent near-side elbow tucked back
            "l_hand": (35.5, 32.5),   # white glove resting right on front Tsuka hilt
            "r_knee": (39.2, 38.5),   # high chest-level bent knee strictly X <= 42 (clean gap before wall!)
            "r_ankle": (38.8, 46.5),  # vertical shin straight down from knee
            "l_knee": (37.8, 49.0),   # lower knee strictly X <= 42
            "l_ankle": (38.8, 57.5),  # 11px below upper shoe!
            "phase": "f1",
        },
        {
            "label": "F2 Gravity Drop",
            "pelvis_y": 38.0,         # exact +1px downward body/head/left-arm drop from slide gravity
            "torso_deg": +6.0,
            "head_world_deg": +6.0,
            "r_el": (40.0, 15.0),     # palm stays pinned against X=44 while torso/elbow yield slightly
            "palm_y": 11,
            "l_el": (24.5, 29.0),     # left elbow + hand drop +1px with torso & katana
            "l_hand": (35.5, 33.5),
            "r_knee": (38.8, 38.0),   # upper knee compresses +1px tighter/higher against dropping torso!
            "r_ankle": (38.8, 46.5),  # vertical shin holding wall brace
            "l_knee": (37.8, 49.5),   # subtle 0.5-1px weight shift in lower knee
            "l_ankle": (38.8, 57.5),
            "phase": "f2",
        },
        {
            "label": "F3 Rebound Loop",
            "pelvis_y": 37.0,         # springs back cleanly to F1 posture for seamless loop
            "torso_deg": +6.0,
            "head_world_deg": +6.0,
            "r_el": (40.0, 14.5),
            "palm_y": 11,
            "l_el": (24.5, 28.0),
            "l_hand": (35.5, 32.5),
            "r_knee": (39.2, 38.5),
            "r_ankle": (38.8, 46.5),
            "l_knee": (37.8, 49.0),
            "l_ankle": (38.8, 57.5),
            "phase": "f3",
        },
    ]

    frames = []
    for sp in specs:
        canvas = np.zeros((64, 64, 4), dtype=np.uint8)
        px = pelvis_x
        py = sp["pelvis_y"]

        # ── LAYER 1 (VERY BACK): 2:1 Sheathed Katana BEHIND Torso & Legs ──
        draw_crow_clean_scabbard_behind(
            canvas,
            px - 1.5,
            py + 1.0,
            slope_step_x=2,      # exact 2:1 (+26.5°) matching crow_clean_64.png
            rear_steps=-7,       # rear Kojiri (1-2px cyan) out behind hips
            front_steps=5,       # front Tsuba + Tsuka protruding cleanly at waist (X <= 42)
        )

        # ── LAYER 2: Lower Back Leg (Left Leg, knee X<=42, shoe X=44, 11px below front shoe) ──
        _, bot_toe_y = draw_vertical_shin_wall_leg(
            canvas,
            px - 1.0, py + 1.0,
            sp["l_knee"][0], sp["l_knee"][1],
            sp["l_ankle"][0], sp["l_ankle"][1],
            is_front_leg=False, pal=pal, wall_x=wall_x
        )

        # ── LAYER 3: Armless Tailored Torso + Left-Facing Head (helmet & #00F0FF visor clear) ──
        # Draw raised RightArm right shoulder-up BEFORE/BEHIND Head only if needed — here right shoulder
        # sits cleanly to the right of left-facing helmet, so connect arm cleanly then head!
        torso_buf = np.zeros_like(canvas)
        (r_sh_x, r_sh_y), (l_sh_x, l_sh_y) = stamp_torso_and_left_facing_head_64(
            torso_buf, torso_core, head_img, px, py,
            sp["torso_deg"], sp["head_world_deg"],
        )

        # Draw raised RightArm first from upper-right jacket shoulder -> elbow -> white palm on X=44,
        # then stamp Torso+Left-Facing Head cleanly so helmet never intersects forearm seam
        arm_r_buf = np.zeros_like(canvas)
        draw_right_wall_arm_64(
            arm_r_buf,
            r_sh_x, r_sh_y,
            sp["r_el"][0], sp["r_el"][1],
            sp["palm_y"], wall_x=wall_x
        )
        m_ar = arm_r_buf[:, :, 3] > 0
        canvas[m_ar] = arm_r_buf[m_ar]

        m_tr = torso_buf[:, :, 3] > 0
        canvas[m_tr] = torso_buf[m_tr]

        # ── LAYER 4: Upper Front Leg (Right Leg raised chest-high, vertical shin, knee<=42, shoe X=44) ──
        _, top_toe_y = draw_vertical_shin_wall_leg(
            canvas,
            px + 1.0, py + 0.0,
            sp["r_knee"][0], sp["r_knee"][1],
            sp["r_ankle"][0], sp["r_ankle"][1],
            is_front_leg=True, pal=pal, wall_x=wall_x
        )

        # ── LAYER 5 (FOREGROUND): Bent Quick-Draw LeftArm + White Glove resting atop front Tsuka hilt ──
        draw_bent_quickdraw_left_arm_64(
            canvas,
            l_sh_x, l_sh_y,
            sp["l_el"][0], sp["l_el"][1],
            sp["l_hand"][0], sp["l_hand"][1],
        )

        canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

        # Strict wall clamp: nothing solid passes X = 44
        canvas[:, wall_x + 1:, :] = 0

        # ── LAYER 6: Wall-Slide Friction Sparks along X=44px ──
        py_palm = int(round(sp["palm_y"]))
        py_top = int(round(top_toe_y))
        py_bot = int(round(bot_toe_y))

        if sp["phase"] == "f1":
            # Sparks just igniting above braced palm (X=44) & upper shoe contact (X=44)
            draw_wall_sparks(canvas, [
                (44, py_palm - 3, WHITE),
                (43, py_palm - 4, CYAN),
                (44, py_top - 2,  WHITE),
                (43, py_top - 3,  CYAN),
            ])
        elif sp["phase"] == "f2":
            # F1 sparks streak +3px upward along X=44 + new 1px cyan spark at lower shoe contact
            draw_wall_sparks(canvas, [
                (44, py_palm - 5, CYAN),
                (44, py_palm - 6, WHITE),
                (43, py_palm - 7, ICE),
                (44, py_top - 4,  CYAN),
                (44, py_top - 5,  WHITE),
                (43, py_top - 6,  CYAN),
                # New lower shoe contact spark
                (44, py_bot - 2,  CYAN),
                (43, py_bot - 3,  WHITE),
            ])
        elif sp["phase"] == "f3":
            # Trail dissipated +5px upward as 1px cyan embers about to vanish into F1
            draw_wall_sparks(canvas, [
                (44, py_palm - 8, DIM_CYAN),
                (44, py_top - 7,  CYAN),
                (44, py_bot - 5,  DIM_CYAN),
            ])

        ys_c, xs_c = np.where(canvas[:, :, 3] > 0)
        # Verify strict rule: at X=44 only palm rows, upper shoe rows, lower shoe rows, or spark rows exist!
        x44_ys = sorted([int(y) for y in np.where(canvas[:, 44, 3] > 0)[0]])
        x43_non_contact = [
            int(y) for y in np.where(canvas[:, 43, 3] > 0)[0]
            if not (py_palm - 8 <= y <= py_palm + 2 or py_top - 7 <= y <= py_top + 4 or py_bot - 6 <= y <= py_bot + 4)
        ]
        print(f"WallSlide v2 {sp['label']}: x[{xs_c.min()}..{xs_c.max()}] y[{ys_c.min()}..{ys_c.max()}], x44_ys={x44_ys}, x43_body_leaks={x43_non_contact}")
        frames.append(canvas)

    # Assemble clean 192x64 sprite sheet (NO guide lines on actual sheet)
    sheet_w = 3 * 64
    sheet = np.zeros((64, sheet_w, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * 64:(i + 1) * 64, :] = fr

    out_sheet = os.path.join(crow_dir, "Sheets", "CROW_WallSlide.png")
    Image.fromarray(sheet, "RGBA").save(out_sheet)
    print(f"Saved clean sprite sheet: {out_sheet} ({sheet_w}x64)")

    # Build 4x Nearest-Neighbor inspection preview (768x256)
    scale = 4
    out_w, out_h = sheet_w * scale, 64 * scale
    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            bg[y, x] = [34, 38, 48, 255] if ((x // 16) + (y // 16)) % 2 == 0 else [44, 49, 62, 255]
    prev = Image.fromarray(bg, "RGBA")
    d_bg = ImageDraw.Draw(prev)

    for f in range(3):
        fx = f * (64 * scale)
        wall_px = fx + wall_x * scale + scale - 1
        d_bg.rectangle([(wall_px + 1, 0), (fx + 64 * scale - 1, out_h - 1)], fill=(20, 24, 32, 255))

    prev.alpha_composite(Image.fromarray(sheet, "RGBA").resize((out_w, out_h), Image.NEAREST), (0, 0))
    draw = ImageDraw.Draw(prev)

    badge_specs = [
        ("F1 Wall Grip",    "Head-Left | Tsuka LeftArm", "Palm + 2 Shoes @ X=44"),
        ("F2 Gravity Drop", "Body/Arm Y+1px | Knee +1",  "Sparks +3px + BotSpark"),
        ("F3 Rebound Loop", "Return F1 | 12 FPS Loop",   "Sparks +5px Ember Fade"),
    ]

    for f in range(3):
        fx = f * (64 * scale)
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(120, 135, 165, 255), width=2)

        cx_line = fx + 32 * scale
        draw.line([(cx_line, 0), (cx_line, out_h - 1)], fill=(90, 145, 200, 85), width=1)

        wx_line = fx + wall_x * scale + scale - 1
        draw.line([(wx_line, 0), (wx_line, out_h - 1)], fill=(0, 240, 255, 220), width=2)

        title, s1, s2 = badge_specs[f]
        draw.rectangle([(fx + 4, out_h - 46), (fx + 148, out_h - 4)], fill=(14, 18, 26, 225), outline=(70, 95, 130, 255))
        draw.text((fx + 8, out_h - 43), title, fill=(80, 245, 255, 255))
        draw.text((fx + 8, out_h - 31), s1, fill=(215, 228, 245, 255))
        draw.text((fx + 8, out_h - 19), s2, fill=(185, 205, 230, 255))

        draw.text((wx_line + 6, 8), "WALL X=44", fill=(0, 230, 180, 255))

    out_prev = os.path.join(crow_dir, "preview_wall_slide_v2.png")
    prev.save(out_prev)
    print(f"Saved 4x inspection preview: {out_prev} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_wall_slide_v2_sheet(crow_dir)
