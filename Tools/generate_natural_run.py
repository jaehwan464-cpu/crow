import os
import math
import numpy as np
from PIL import Image


# Exact palette colors from crow_clean_64.png
OUTLINE = (0, 1, 14, 255)
SUIT_DARK = (15, 17, 30, 255)
SUIT_BACK = (10, 12, 22, 255)
SUIT_SHADOW = (11, 15, 27, 255)
SUIT_BACK_BASE = (13, 15, 28, 255)
GUNMETAL_DARK = (32, 36, 47, 255)
SLATE_CREASE_RIGHT = (33, 37, 48, 255)
SLATE_CREASE_RIGHT_ACCENT = (40, 44, 55, 255)
SLATE_CREASE_LEFT = (24, 28, 40, 255)
SHOE_SHINE_RIGHT_MID = (52, 59, 78, 255)
SHOE_SHINE_RIGHT_BRIGHT = (108, 124, 150, 255)
SHOE_SHINE_LEFT_DIM = (33, 37, 48, 255)
SHOE_SHINE_LEFT_MID = (52, 59, 78, 255)
GUNMETAL_MID = (48, 55, 71, 255)
GLOVE_LIGHT = (116, 135, 165, 255)
SHIRT_WHITE = (214, 227, 235, 255)
SHIRT_MID = (164, 172, 195, 255)
CYAN_BRIGHT = (40, 244, 255, 255)
CYAN_MID = (53, 236, 250, 255)


def extract_lower_body_palette(crow_clean_path):
    """
    Verify & extract the authentic tailored slacks and dress shoe RGB palette
    from the lower body region (y=35..60) of crow_clean_64.png.
    """
    ref = np.array(Image.open(crow_clean_path).convert("RGBA"))
    lower = ref[35:61, :, :]
    mask = lower[:, :, 3] > 0
    cols = np.unique(lower[mask][:, :3], axis=0)

    def nearest_exact(target):
        t = np.array(target, dtype=np.int32)
        d = np.sum((cols.astype(np.int32) - t) ** 2, axis=1)
        c = cols[int(np.argmin(d))]
        return (int(c[0]), int(c[1]), int(c[2]), 255)

    pal = {
        "outline": nearest_exact((0, 1, 14)),
        "base_right": nearest_exact((15, 17, 30)),
        "base_left": nearest_exact((13, 15, 28)),
        "shadow": nearest_exact((11, 15, 27)),
        "crease_right": nearest_exact((33, 37, 48)),
        "crease_right_hi": nearest_exact((40, 44, 55)),
        "crease_left": nearest_exact((24, 28, 40)),
        "shoe_shine_mid": nearest_exact((52, 59, 78)),
        "shoe_shine_bright": nearest_exact((108, 124, 150)),
    }
    return pal


def set_px(canvas, x, y, color):
    h, w, _ = canvas.shape
    ix, iy = int(round(x)), int(round(y))
    if 0 <= ix < w and 0 <= iy < h:
        canvas[iy, ix] = color


def draw_segment_fill(buf, x0, y0, x1, y1, r0, r1, fill_col, rim_col=None):
    """
    Draw the interior fill and subtle leading-edge rim of a tapered segment onto buf
    WITHOUT adding an internal outline yet (so connected segments can be outlined as one continuous piece).
    """
    h, w, _ = buf.shape
    dx = x1 - x0
    dy = y1 - y0
    len_sq = dx * dx + dy * dy
    seg_len = math.hypot(dx, dy)
    if seg_len < 1e-4:
        return

    nx = -dy / seg_len
    ny = dx / seg_len
    if nx < 0:
        nx, ny = -nx, -ny

    max_r = max(r0, r1) + 2
    min_x = max(0, int(min(x0, x1) - max_r))
    max_x = min(w - 1, int(max(x0, x1) + max_r))
    min_y = max(0, int(min(y0, y1) - max_r))
    max_y = min(h - 1, int(max(y0, y1) + max_r))

    for py in range(min_y, max_y + 1):
        for px in range(min_x, max_x + 1):
            t = max(0.0, min(1.0, ((px - x0) * dx + (py - y0) * dy) / len_sq))
            cx = x0 + t * dx
            cy = y0 + t * dy
            r = r0 + t * (r1 - r0)
            dist = math.hypot(px - cx, py - cy)
            if dist <= r:
                side_proj = (px - cx) * nx + (py - cy) * ny
                if rim_col is not None and side_proj >= r - 1.05:
                    buf[py, px] = rim_col
                else:
                    buf[py, px] = fill_col


def composite_with_1px_outline(layer, buf):
    """Apply a continuous 1px dark outline around the unified silhouette in buf and composite onto layer."""
    h, w, _ = buf.shape
    alpha = buf[:, :, 3] > 0
    outlined = buf.copy()
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if not alpha[y, x]:
                if alpha[y - 1, x] or alpha[y + 1, x] or alpha[y, x - 1] or alpha[y, x + 1]:
                    outlined[y, x] = OUTLINE

    mask = outlined[:, :, 3] > 0
    layer[mask] = outlined[mask]


def draw_slacks_segment(buf, x0, y0, x1, y1, r0, r1, is_front_leg, pal, is_calf=False):
    """
    Draw a tailored suit-slacks segment onto buf using crow_clean_64.png's obsidian black palette,
    a 1px vertical slate-navy tailored crease along the anterior line, dark posterior shadow,
    and an ankle cuff break hem overhang on calves.
    """
    h, w, _ = buf.shape
    dx = x1 - x0
    dy = y1 - y0
    len_sq = dx * dx + dy * dy
    seg_len = math.hypot(dx, dy)
    if seg_len < 1e-4:
        return

    # Anatomical anterior normal: rotating (dx, dy) from straight down (0,+1) -> (+1,0) front (+X)
    nx = dy / seg_len
    ny = -dx / seg_len

    base_col = pal["base_right"] if is_front_leg else pal["base_left"]
    shadow_col = pal["shadow"]
    crease_col = pal["crease_right"] if is_front_leg else pal["crease_left"]
    crease_hi = pal["crease_right_hi"] if is_front_leg else pal["crease_left"]

    max_r = max(r0, r1) + 2.5
    min_x = max(0, int(min(x0, x1) - max_r))
    max_x = min(w - 1, int(max(x0, x1) + max_r))
    min_y = max(0, int(min(y0, y1) - max_r))
    max_y = min(h - 1, int(max(y0, y1) + max_r))

    for py in range(min_y, max_y + 1):
        for px in range(min_x, max_x + 1):
            t = max(0.0, min(1.0, ((px - x0) * dx + (py - y0) * dy) / len_sq))
            cx = x0 + t * dx
            cy = y0 + t * dy
            r = r0 + t * (r1 - r0)
            if is_calf and 0.84 <= t <= 0.96:
                r += 0.35  # subtle slacks trouser hem flaring over shoe collar (cuff break)

            dist = math.hypot(px - cx, py - cy)
            if dist <= r:
                side_proj = (px - cx) * nx + (py - cy) * ny
                if is_calf and t >= 0.95:
                    # 1px horizontal dark shadow break right under trouser cuff hem
                    buf[py, px] = shadow_col
                elif side_proj <= -r * 0.32:
                    # Deep shadow along posterior hamstring / calf back
                    buf[py, px] = shadow_col
                elif 0.15 <= side_proj <= 1.15:
                    # Crisp 1px tailored vertical crease along anterior thigh / shin
                    if is_front_leg and 0.12 <= t <= 0.78:
                        buf[py, px] = crease_hi
                    else:
                        buf[py, px] = crease_col
                else:
                    buf[py, px] = base_col


def draw_leg_3joint(layer, hip_x, hip_y, thigh_deg, knee_bend_deg, foot_deg, is_front_leg, pal=None, thigh_len=11.0, calf_len=11.0):
    """
    Draw a 3-joint running leg (Hip -> Knee -> Ankle -> Dress Shoe) matching crow_clean_64.png's
    tailored obsidian suit slacks & dress shoe aesthetic while keeping v6's slacks texture & 0px ground contact:
    - Obsidian black slacks base matching torso jacket + dark rear shadow
    - Crisp 1px vertical slate-navy tailored crease from thigh continuously through knee to ankle
    - Left leg highlights stepped 1 brightness level darker than Right leg for silhouette separation
    - 1px trouser cuff break above shoe + rectangular dress-shoe heel + 1-2px toe-cap leather shine dot
    """
    if pal is None:
        pal = {
            "outline": OUTLINE,
            "base_right": SUIT_DARK,
            "base_left": SUIT_BACK_BASE,
            "shadow": SUIT_SHADOW,
            "crease_right": SLATE_CREASE_RIGHT,
            "crease_right_hi": SLATE_CREASE_RIGHT_ACCENT,
            "crease_left": SLATE_CREASE_LEFT,
            "shoe_shine_mid": SHOE_SHINE_RIGHT_MID,
            "shoe_shine_bright": SHOE_SHINE_RIGHT_BRIGHT,
        }

    calf_world_deg = thigh_deg + knee_bend_deg
    t_rad = math.radians(thigh_deg)
    c_rad = math.radians(calf_world_deg)

    knee_x = hip_x + thigh_len * math.sin(t_rad)
    knee_y = hip_y + thigh_len * math.cos(t_rad)

    ankle_x = knee_x + calf_len * math.sin(c_rad)
    ankle_y = knee_y + calf_len * math.cos(c_rad)

    base_col = pal["base_right"] if is_front_leg else pal["base_left"]
    shadow_col = pal["shadow"]

    leg_buf = np.zeros_like(layer)

    # 1. Structured Dress Shoe (drawn first so trouser cuff break overlaps cleanly on top)
    rad = math.radians(foot_deg)
    fx, fy = math.cos(rad), math.sin(rad)
    dnx, dny = -math.sin(rad), math.cos(rad)  # sole downward normal
    shoe_cx = ankle_x
    shoe_cy = ankle_y + 1.0

    min_sx = max(0, int(shoe_cx - 5))
    max_sx = min(63, int(shoe_cx + 6))
    min_sy = max(0, int(shoe_cy - 5))
    max_sy = min(63, int(shoe_cy + 5))

    for py in range(min_sy, max_sy + 1):
        for px in range(min_sx, max_sx + 1):
            rx = px - shoe_cx
            ry = py - shoe_cy
            s = rx * fx + ry * fy
            d = rx * dnx + ry * dny

            in_shoe = False
            if -2.2 <= s <= -0.35 and -0.8 <= d <= 1.85:
                in_shoe = True  # rectangular dress-shoe heel block
            elif -0.35 < s <= 1.15 and -0.9 <= d <= 1.25:
                in_shoe = True  # contoured waist / arch step
            elif 1.15 < s <= 4.15:
                u = (s - 1.15) / 3.0
                top_d = -0.9 + 1.45 * (u ** 1.35)
                if top_d <= d <= 1.75:
                    in_shoe = True  # sleek dress-shoe vamp & beveled toe box

            if in_shoe:
                if s <= -0.35 or d >= 1.35:
                    leg_buf[py, px] = shadow_col
                elif 2.3 <= s <= 3.55 and d <= (-0.9 + 1.45 * (((s - 1.15) / 3.0) ** 1.35)) + 0.90:
                    # 1-2px bright leather shine dot on toe cap (Left leg stepped 1 tone darker)
                    if is_front_leg:
                        leg_buf[py, px] = pal["shoe_shine_bright"] if 2.4 <= s <= 3.15 else pal["shoe_shine_mid"]
                    else:
                        leg_buf[py, px] = pal["shoe_shine_mid"] if 2.4 <= s <= 3.15 else pal["crease_right"]
                elif is_front_leg and 0.2 <= s <= 1.1 and d <= -0.1:
                    leg_buf[py, px] = pal["crease_right"]
                else:
                    leg_buf[py, px] = base_col

    # 2. Tailored Slacks Calf + Thigh onto SAME buffer with unbroken vertical crease & cuff break
    draw_slacks_segment(leg_buf, knee_x, knee_y, ankle_x, ankle_y, 2.15, 1.75, is_front_leg, pal, is_calf=True)
    draw_slacks_segment(leg_buf, hip_x, hip_y, knee_x, knee_y, 2.85, 2.30, is_front_leg, pal, is_calf=False)

    # 3. 1px dark trouser cuff shadow break across ankle top of shoe (keep subtle dark shadow without harsh dot)
    cx_int, cy_int = int(round(ankle_x)), int(round(ankle_y))
    for off in (-1, 0, 1):
        bx = int(round(cx_int + off * fx + 0.7 * dnx))
        by = int(round(cy_int + off * fy + 0.7 * dny))
        if 0 <= bx < 64 and 0 <= by < 64 and leg_buf[by, bx, 3] > 0:
            leg_buf[by, bx] = shadow_col

    # 4. Knee fabric fold crease on posterior bend (leaving the anterior 1px tailored crease intact)
    if knee_bend_deg <= -15.0:
        avg_nx = (math.cos(t_rad) + math.cos(c_rad)) * 0.5
        avg_ny = (-math.sin(t_rad) - math.sin(c_rad)) * 0.5
        n_len = max(1e-4, math.hypot(avg_nx, avg_ny))
        avg_nx /= n_len
        avg_ny /= n_len
        for step in (0.3, 1.2):
            kx = int(round(knee_x - step * avg_nx))
            ky = int(round(knee_y - step * avg_ny))
            if 0 <= kx < 64 and 0 <= ky < 64 and leg_buf[ky, kx, 3] > 0:
                leg_buf[ky, kx] = pal["outline"] if step > 1.0 else shadow_col

    # 5. Outline the entire continuous leg silhouette once and composite onto layer
    composite_with_1px_outline(layer, leg_buf)


def retexture_leg_parts_from_crow_clean(crow_dir, pal):
    """
    Restore authentic crow_clean_64.png suit slacks + dress shoe textures onto
    RightThigh.png, RightCalf.png, LeftThigh.png, and LeftCalf.png:
    - Obsidian black base matching torso suit (removing flat grey tights/knee blocks)
    - 1px crisp vertical slate-navy tailored crease (Left stepped 1 brightness darker than Right)
    - 1px dark knee bend crease & ankle cuff break + rectangular heel + 1-2px toe-cap shine dot
    """
    def lum(px):
        return (int(px[0]) + int(px[1]) + int(px[2])) / 3.0

    for fname, is_front, is_calf in [
        ("RightThigh.png", True, False),
        ("RightCalf.png", True, True),
        ("LeftThigh.png", False, False),
        ("LeftCalf.png", False, True),
    ]:
        fpath = os.path.join(crow_dir, fname)
        rgba = np.array(Image.open(fpath).convert("RGBA"))
        out = rgba.copy()
        base_col = pal["base_right"] if is_front else pal["base_left"]
        crease_col = pal["crease_right"] if is_front else pal["crease_left"]

        # Re-map interior pixels to obsidian black suit slacks + clean crease + shoe details
        for y in range(64):
            xs = np.where(rgba[y, :, 3] > 0)[0]
            if len(xs) == 0:
                continue
            x_min, x_max = int(xs.min()), int(xs.max())
            for x in xs:
                l = lum(rgba[y, x])
                if l < 8.0:
                    out[y, x] = pal["outline"]
                    continue

                if is_calf:
                    if y in (45, 46):
                        # Remove flat bright grey knee-cap block; preserve 1px dark knee fold & vertical crease
                        if x == x_min + 1:
                            out[y, x] = pal["shadow"]
                        elif x == x_max - 2 or (x_max - x_min <= 4 and x == x_max - 1):
                            out[y, x] = crease_col
                        else:
                            out[y, x] = base_col
                        continue
                    if y == 47:
                        # 1px dark knee fold crease at trailing side while keeping anterior vertical crease continuous
                        if x <= x_min + 2:
                            out[y, x] = pal["shadow"]
                        elif x == x_max - 2:
                            out[y, x] = crease_col
                        else:
                            out[y, x] = base_col
                        continue
                    if y == 55:
                        # 1px horizontal trouser cuff break above shoe
                        out[y, x] = pal["shadow"] if x < x_max - 1 else crease_col
                        continue
                    if y >= 56:
                        # Dress shoe leather + toe-cap shine (preserve shine dot, dim left leg 1 step)
                        if l >= 75.0:
                            out[y, x] = pal["shoe_shine_bright"] if is_front else pal["shoe_shine_mid"]
                        elif l >= 48.0:
                            out[y, x] = pal["shoe_shine_mid"] if is_front else pal["crease_right"]
                        elif x <= x_min + 2:
                            out[y, x] = pal["shadow"]
                        else:
                            out[y, x] = base_col
                        continue

                # Slacks body (Thigh & Calf shaft): dark rear shadow, obsidian base, 1px anterior slate crease
                if x == x_min + 1 and (x_max - x_min) >= 4:
                    out[y, x] = pal["shadow"]
                elif l >= 28.0:
                    # Original slate crease line (narrow to sharp tailored crease, Left leg 1 step darker)
                    if is_front:
                        out[y, x] = pal["crease_right"] if x >= (x_min + x_max) * 0.45 else base_col
                    else:
                        out[y, x] = pal["crease_left"] if x >= (x_min + x_max) * 0.45 else base_col
                else:
                    out[y, x] = base_col

        # Restore crisp 1-2px toe-cap leather shine on LeftCalf.png if absent (at y=58, x=36..38)
        if fname == "LeftCalf.png":
            out[58, 36] = pal["crease_right"]
            out[58, 37] = pal["shoe_shine_mid"]
            out[56, 36] = pal["crease_right"]
        elif fname == "RightCalf.png":
            out[59, 21] = pal["shoe_shine_mid"]
            out[59, 22] = pal["shoe_shine_bright"]
            out[59, 23] = pal["shoe_shine_mid"]

        Image.fromarray(out, "RGBA").save(fpath)
    print("Retextured RightThigh, RightCalf, LeftThigh, LeftCalf with crow_clean_64.png slacks & shoe palette.")


def extract_and_reinforce_shoulder_elbow(crow_dir):
    """
    1. Trace exact Shoulder_XY and Elbow_XY in crow_clean_64.png's 64x64 coordinate space
       where Torso_Katana meets RightUpperArm and where RightUpperArm meets RightForearm.
    2. Reinforce RightUpperArm.png with a 3px rounded Deltoid Cap in dark suit color (SUIT_DARK + OUTLINE)
       above Shoulder_XY so rotating the upper arm never leaves a shoulder gap or jagged edge.
    """
    upper_path = os.path.join(crow_dir, "RightUpperArm.png")
    fore_path = os.path.join(crow_dir, "RightForearm.png")
    torso_path = os.path.join(crow_dir, "Torso_Katana.png")

    upper_rgba = np.array(Image.open(upper_path).convert("RGBA"))
    fore_rgba = np.array(Image.open(fore_path).convert("RGBA"))
    torso_rgba = np.array(Image.open(torso_path).convert("RGBA"))

    # Exact contact center in 64x64 top-left pixel coordinates:
    # Torso_Katana (x=23..25, y=14..19) <-> RightUpperArm (x=19..23, y=14..19) => Shoulder_XY = (22.5, 16.5)
    # RightUpperArm (x=17..21, y=23..27) <-> RightForearm (x=17..21, y=23..27)  => Elbow_XY    = (19.5, 25.0)
    shoulder_xy = (22.5, 16.5)
    elbow_xy = (19.5, 25.0)

    # Reinforce RightUpperArm.png with a 3px rounded Deltoid Cap above Shoulder_XY (22.5, 16.5)
    cap_buf = np.zeros_like(upper_rgba)
    # Existing interior pixels (non-outline)
    for y in range(64):
        for x in range(64):
            if upper_rgba[y, x, 3] > 0:
                r, g, b, _ = upper_rgba[y, x]
                if r > 5 or g > 5 or b > 18:
                    cap_buf[y, x] = upper_rgba[y, x]

    # Add 3px rounded Deltoid Cap centered at Shoulder_XY (22.5, 16.5) extending 3px upward (to y=13.5)
    sx, sy = shoulder_xy
    for py in range(12, 21):
        for px in range(18, 26):
            dist = math.hypot(px - sx, (py - (sy - 0.5)) * 0.95)
            if dist <= 2.75:
                if cap_buf[py, px, 3] == 0:
                    cap_buf[py, px] = SUIT_DARK

    # Re-apply continuous 1px dark outline around reinforced RightUpperArm
    reinforced_upper = np.zeros_like(upper_rgba)
    composite_with_1px_outline(reinforced_upper, cap_buf)
    Image.fromarray(reinforced_upper, "RGBA").save(upper_path)
    print(f"Traced Shoulder_XY={shoulder_xy}, Elbow_XY={elbow_xy} (64x64 top-left) & reinforced RightUpperArm.png with 3px Deltoid Cap.")
    return shoulder_xy, elbow_xy


def stamp_sheared_torso_and_head(layer, torso_img, head_img, dx_pelvis, dy_pelvis, torso_deg, head_deg):
    """
    Stamp CROW's authentic Torso_Katana.png with Sprint forward lean (26°~30°)
    using gap-free inverse (backward) nearest-neighbor sampling so shirt & scabbard never break into scanlines,
    and align Head.png with counter-rotation (-20°~-24°) so collar, neck, and spine stay locked.
    Returns exact welded Shoulder_XY in the sheared torso's coordinate space.
    """
    h, w, _ = layer.shape
    pelvis_y_orig = 37.0
    rad = math.radians(torso_deg)
    shear_k = math.sin(rad) * 0.65
    drop_k = (1.0 - math.cos(rad)) * 0.35

    # Inverse-sampled forward shear + subtle vertical compression (zero scanline holes)
    scale_y = max(0.75, 1.0 - drop_k)
    for ny in range(h):
        sy_float = pelvis_y_orig + (ny - dy_pelvis - pelvis_y_orig) / (scale_y if (ny - dy_pelvis) < pelvis_y_orig else 1.0)
        sy = int(round(sy_float))
        if sy < 0 or sy >= h:
            continue
        eff_y = min(sy, 35)
        span = max(0.0, pelvis_y_orig - eff_y)
        lean_shift = span * shear_k
        for nx in range(w):
            sx = int(round(nx - dx_pelvis - lean_shift))
            if 0 <= sx < w and torso_img[sy, sx, 3] > 0:
                layer[ny, nx] = torso_img[sy, sx]

    # Lock Head neck base to the shifted collar top (y=15) + net sprint gaze tilt (torso + head counter-rotation)
    collar_span = pelvis_y_orig - 15.0
    collar_shift = collar_span * shear_k
    collar_drop = collar_span * (1.0 - scale_y)
    head_net_deg = torso_deg + head_deg  # e.g. 27 + (-21) = +6 deg forward gaze
    head_rot = np.array(
        Image.fromarray(head_img, "RGBA").rotate(-head_net_deg, resample=Image.NEAREST, center=(29.0, 15.0))
    )

    head_dx = int(round(dx_pelvis + collar_shift - 1.0))
    head_dy = int(round(dy_pelvis + collar_drop + 1.0))
    for y in range(h):
        for x in range(w):
            if head_rot[y, x, 3] > 0:
                nx = x + head_dx
                ny = y + head_dy
                if 0 <= nx < w and 0 <= ny < h:
                    layer[ny, nx] = head_rot[y, x]

    # Exact welded Shoulder_XY on sheared Torso_Katana at y_orig = 16.5
    sh_span = pelvis_y_orig - 16.5
    sh_lean = sh_span * shear_k
    sh_drop = sh_span * (1.0 - scale_y)
    welded_sh_x = 24.5 + dx_pelvis + sh_lean
    welded_sh_y = 16.5 + dy_pelvis + sh_drop
    return welded_sh_x, welded_sh_y


def draw_arm_2stage_welded(layer, sh_x, sh_y, upper_deg, elbow_bend_deg):
    """
    Draw 2-stage right arm (RightUpperArm + RightForearm) welded directly to Shoulder_XY (sh_x, sh_y)
    with a 3px rounded Deltoid Cap at the top and exact Elbow_XY continuity.
    """
    # Slightly longer anatomical reach when pumping forward so the elbow clears the bottom of the white shirt
    # and the fist projects cleanly past the front edge of the black suit jacket in F3/F4.
    forward_factor = min(1.35, max(0.0, (upper_deg + 10.0) / 14.0))
    upper_len = 9.0 + 0.9 * forward_factor
    fore_len = 8.4 + 1.4 * forward_factor

    u_rad = math.radians(upper_deg)
    f_rad = math.radians(upper_deg + elbow_bend_deg)

    el_x = sh_x + upper_len * math.sin(u_rad)
    el_y = sh_y + upper_len * math.cos(u_rad)

    wr_x = el_x + fore_len * math.sin(f_rad)
    wr_y = el_y + fore_len * math.cos(f_rad)

    sleeve_buf = np.zeros_like(layer)

    # 1. 3px rounded Deltoid Cap above Shoulder_XY (sh_x, sh_y) so shoulder top is round and welded into suit shoulder
    cap_top_x = sh_x - 0.5 * math.sin(u_rad)
    cap_top_y = sh_y - 1.2 * math.cos(u_rad)
    draw_segment_fill(sleeve_buf, cap_top_x, cap_top_y, sh_x, sh_y, 2.5, 2.6, SUIT_DARK, rim_col=GUNMETAL_MID)

    # 2. UpperArm (Shoulder_XY -> Elbow_XY) + Forearm (Elbow_XY -> Wrist)
    draw_segment_fill(sleeve_buf, sh_x, sh_y, el_x, el_y, 2.4, 2.0, SUIT_DARK, rim_col=GUNMETAL_MID)
    draw_segment_fill(sleeve_buf, el_x, el_y, wr_x, wr_y, 2.0, 1.7, SUIT_DARK, rim_col=GUNMETAL_MID)

    # 3. Elbow corner reinforcement at Elbow_XY (el_x, el_y)
    c0_x = el_x - 1.8 * math.sin(u_rad)
    c0_y = el_y - 1.8 * math.cos(u_rad)
    c1_x = el_x + 1.8 * math.sin(f_rad)
    c1_y = el_y + 1.8 * math.cos(f_rad)
    draw_segment_fill(sleeve_buf, c0_x, c0_y, c1_x, c1_y, 2.0, 1.9, SUIT_DARK, rim_col=GUNMETAL_MID)

    # 4. Weld shoulder cap cleanly onto Torso_Katana without overwriting white shirt/tie pixels
    h, w, _ = layer.shape
    alpha = sleeve_buf[:, :, 3] > 0
    outlined = sleeve_buf.copy()
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if not alpha[y, x]:
                if alpha[y - 1, x] or alpha[y + 1, x] or alpha[y, x - 1] or alpha[y, x + 1]:
                    # At the top-right shoulder weld inside the suit jacket (y <= sh_y + 2, x >= sh_x),
                    # blend seamlessly into the dark suit shoulder instead of cutting an internal black seam
                    if y <= int(round(sh_y)) + 2 and x >= int(round(sh_x)) and layer[y, x, 3] > 0:
                        continue
                    outlined[y, x] = OUTLINE

    for y in range(h):
        for x in range(w):
            if outlined[y, x, 3] > 0:
                # Never overwrite bright white dress shirt/tie pixels on chest (y <= sh_y + 9)
                if layer[y, x, 3] > 0 and layer[y, x, 0] > 110 and y <= int(round(sh_y)) + 9:
                    continue
                layer[y, x] = outlined[y, x]

    # Seal any 1px armpit/back pinhole trapped between the welded upper arm and Torso_Katana
    for y in range(int(round(sh_y)), min(h - 1, int(round(sh_y)) + 12)):
        for x in range(1, w - 1):
            if layer[y, x, 3] == 0 and outlined[y, x - 1, 3] > 0 and layer[y, x + 1, 3] > 0:
                layer[y, x] = SUIT_DARK

    # 5. Grey gloved fist at wrist tip
    fist_buf = np.zeros_like(layer)
    fist_x = wr_x + 1.5 * math.sin(f_rad)
    fist_y = wr_y + 1.5 * math.cos(f_rad)
    draw_segment_fill(fist_buf, wr_x, wr_y, fist_x, fist_y, 1.8, 1.7, GUNMETAL_MID, rim_col=GLOVE_LIGHT)
    composite_with_1px_outline(layer, fist_buf)


def build_natural_run_frames(crow_dir):
    extract_and_reinforce_shoulder_elbow(crow_dir)
    pal = extract_lower_body_palette(os.path.join(crow_dir, "crow_clean_64.png"))
    retexture_leg_parts_from_crow_clean(crow_dir, pal)
    torso_img = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))

    base_hip_x = 29.5
    base_hip_y = 36.0

    # Smooth 8-frame Sprint cycle (4 frames per stride, 512x64, 16 FPS):
    # - Torso & Head smooth wave: Contact 17°/-13°, Down 20°/-16°, Pass 18°/-14°, Push 15°/-11°
    # - Pelvis wave: 0 (Contact) -> +1 (Down, -1px lower in Unity Y) -> 0 (Pass) -> -1 (Push, +2px AIR)
    specs = [
        # (pelvis_dy, r_thigh, r_knee, r_foot_deg, l_thigh, l_knee, l_foot_deg, torso_deg, head_deg, r_sh_deg, r_el_deg)
        # F1 (R-Contact - 0px CONTACT)
        ( 0.0,  +38.0, -12.0, -16.0,   -36.0, -45.0, +62.0,   17.0, -13.0,  -46.0, +32.0),
        # F2 (R-Down - 0px CONTACT, pelvis -1px lower, left leg folded through mid-stance)
        (+1.0,  +12.0, -28.0,   0.0,    +5.0, -85.0, +50.0,   20.0, -16.0,  -30.0, +46.0),
        # F3 (R-Pass - 0px CONTACT, push-off start & left knee drive)
        ( 0.0,  -18.0, -18.0, +20.0,   +48.0, -80.0, +35.0,   18.0, -14.0,  -12.0, +60.0),
        # F4 (R-Push - +2px AIR, rear kick & front extension)
        (-1.0,  -42.0, -32.0, +48.0,   +42.0, -38.0, +20.0,   15.0, -11.0,   +4.0, +70.0),
        # F5 (L-Contact - 0px CONTACT)
        ( 0.0,  -36.0, -45.0, +62.0,   +38.0, -12.0, -16.0,   17.0, -13.0,   -8.0, +62.0),
        # F6 (L-Down - 0px CONTACT, pelvis -1px lower, right leg folded through mid-stance)
        (+1.0,   +5.0, -85.0, +50.0,   +12.0, -28.0,   0.0,   20.0, -16.0,  -24.0, +48.0),
        # F7 (L-Pass - 0px CONTACT, push-off start & right knee drive)
        ( 0.0,  +48.0, -80.0, +35.0,   -18.0, -18.0, +20.0,   18.0, -14.0,  -38.0, +38.0),
        # F8 (L-Push - +2px AIR, rear kick & front extension)
        (-1.0,  +42.0, -38.0, +20.0,   -42.0, -32.0, +48.0,   15.0, -11.0,  -48.0, +30.0),
    ]

    frames = []
    for idx, (p_dy, rt, rk, rf_deg, lt, lk, lf_deg, torso_deg, head_deg, r_sh, r_el) in enumerate(specs):
        canvas = np.zeros((64, 64, 4), dtype=np.uint8)

        hip_x = base_hip_x
        hip_y = base_hip_y + p_dy

        r_hx = hip_x - 0.5 + (1.5 if rt > 25 else (-1.0 if rt < -15 else 0.0))
        l_hx = hip_x + 0.5 + (1.5 if lt > 25 else (-1.0 if lt < -15 else 0.0))

        # Calibrated per-phase hip height & reach so Contact/Down/Pass touch y=62 while Push lifts +2px AIR
        if idx in (0, 4):  # Contact (F1, F5): landing heel flush at y=62 (0px CONTACT)
            r_hy = hip_y + (2.8 if rt > 20 else 0.0)
            l_hy = hip_y + (2.8 if lt > 20 else 0.0)
            r_tlen, r_clen = (11.5, 11.5) if rt > 20 else (11.0, 11.0)
            l_tlen, l_clen = (11.5, 11.5) if lt > 20 else (11.0, 11.0)
        elif idx in (2, 6):  # Pass / Push-off start (F3, F7): rear toe pushing ground at y=62
            r_hy = hip_y + (2.2 if rt < 0 else 0.0)
            l_hy = hip_y + (2.2 if lt < 0 else 0.0)
            r_tlen, r_clen = 11.0, 11.0
            l_tlen, l_clen = 11.0, 11.0
        elif idx in (3, 7):  # Push / Flight (F4, F8)
            r_hy = hip_y + (1.0 if rt > 20 else 0.0)
            l_hy = hip_y + (1.0 if lt > 20 else 0.0)
            r_tlen, r_clen = 11.0, 11.0
            l_tlen, l_clen = 11.0, 11.0
        else:  # Down (F2, F6)
            r_hy = hip_y
            l_hy = hip_y
            r_tlen, r_clen = 11.0, 11.0
            l_tlen, l_clen = 11.0, 11.0

        # 1. Far-side Left Leg (always behind, highlighted 1 step darker for clear separation)
        draw_leg_3joint(canvas, l_hx, l_hy, lt, lk, lf_deg, is_front_leg=False, pal=pal, thigh_len=l_tlen, calf_len=l_clen)

        # 2. Rhythmic-Pumping Torso_Katana + Counter-Rotated Head (returns exact welded Shoulder_XY)
        welded_sh_x, welded_sh_y = stamp_sheared_torso_and_head(
            canvas, torso_img, head_img, dx_pelvis=0.0, dy_pelvis=p_dy, torso_deg=torso_deg, head_deg=head_deg
        )

        # 3. Camera-side Right Leg (always in front, crisp tailored crease + toe-cap leather shine)
        draw_leg_3joint(canvas, r_hx, r_hy, rt, rk, rf_deg, is_front_leg=True, pal=pal, thigh_len=r_tlen, calf_len=r_clen)

        # 4. Camera-side Right Arm welded directly to Shoulder_XY with 3px Deltoid Cap & Elbow_XY continuity
        draw_arm_2stage_welded(canvas, welded_sh_x, welded_sh_y, r_sh, r_el)

        frames.append(canvas)

    return frames


def quantize_to_exact_crow_palette(sheet_rgba, crow_clean_path):
    ref = np.array(Image.open(crow_clean_path).convert("RGBA"))
    opaque_ref = ref[ref[:, :, 3] > 0][:, :3]
    unique_rgb = np.unique(opaque_ref, axis=0).astype(np.int32)

    out = sheet_rgba.copy()
    mask = out[:, :, 3] > 0
    pts = out[mask][:, :3].astype(np.int32)
    diffs = pts[:, None, :] - unique_rgb[None, :, :]
    dist_sq = np.sum(diffs * diffs, axis=2)
    nearest_idx = np.argmin(dist_sq, axis=1)
    snapped_rgb = unique_rgb[nearest_idx].astype(np.uint8)

    out_pixels = out[mask]
    out_pixels[:, :3] = snapped_rgb
    out_pixels[:, 3] = 255
    out[mask] = out_pixels
    out[~mask] = [0, 0, 0, 0]
    return out


def main():
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    sheets_dir = os.path.join(crow_dir, "Sheets")
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")

    frames = build_natural_run_frames(crow_dir)
    frame_count = len(frames)
    run_sheet = np.zeros((64, frame_count * 64, 4), dtype=np.uint8)
    for i, f in enumerate(frames):
        run_sheet[:, i * 64:(i + 1) * 64, :] = f

    run_sheet = quantize_to_exact_crow_palette(run_sheet, crow_clean_path)
    out_sheet_path = os.path.join(sheets_dir, "CROW_Run.png")
    Image.fromarray(run_sheet, "RGBA").save(out_sheet_path)
    print(f"Saved final {frame_count}-frame CROW_Run.png ({frame_count * 64}x64): {out_sheet_path}")

    from refine_run_legs_and_preview import generate_preview_run_detail
    generate_preview_run_detail(crow_dir, out_name="preview_run_8f_v1.png")


if __name__ == "__main__":
    main()
