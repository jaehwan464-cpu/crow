import os
import math
import numpy as np
from PIL import Image


# Exact palette colors sampled from crow_clean_64.png
OUTLINE = (0, 1, 14, 255)
SUIT_DARK = (15, 17, 30, 255)
SUIT_SHADOW = (14, 16, 28, 255)
GUNMETAL_DARK = (32, 36, 47, 255)
GUNMETAL_MID = (48, 55, 71, 255)
GLOVE_LIGHT = (116, 135, 165, 255)
SHIRT_WHITE = (214, 227, 235, 255)
SHIRT_MID = (164, 172, 195, 255)
CYAN_BRIGHT = (40, 244, 255, 255)
CYAN_CORE = (35, 243, 255, 255)
CYAN_MID = (53, 236, 250, 255)
CYAN_DEEP = (36, 91, 130, 255)
CYAN_DARK = (31, 83, 120, 255)


def set_px(canvas, x, y, color):
    h, w, _ = canvas.shape
    ix, iy = int(round(x)), int(round(y))
    if 0 <= ix < w and 0 <= iy < h:
        canvas[iy, ix] = color


def draw_capsule(canvas, x0, y0, x1, y1, radius, fill_color, highlight_color=None):
    h, w, _ = canvas.shape
    min_x = max(0, int(min(x0, x1) - radius - 2))
    max_x = min(w - 1, int(max(x0, x1) + radius + 2))
    min_y = max(0, int(min(y0, y1) - radius - 2))
    max_y = min(h - 1, int(max(y0, y1) + radius + 2))

    dx = x1 - x0
    dy = y1 - y0
    seg_len_sq = dx * dx + dy * dy

    for py in range(min_y, max_y + 1):
        for px in range(min_x, max_x + 1):
            if seg_len_sq == 0:
                t = 0.0
            else:
                t = max(0.0, min(1.0, ((px - x0) * dx + (py - y0) * dy) / seg_len_sq))
            cx = x0 + t * dx
            cy = y0 + t * dy
            dist = math.hypot(px - cx, py - cy)
            if dist <= radius:
                if highlight_color is not None and py < cy - radius * 0.22:
                    canvas[py, px] = highlight_color
                else:
                    canvas[py, px] = fill_color


def apply_1px_outline(canvas, outline_color=OUTLINE):
    h, w, _ = canvas.shape
    alpha = canvas[:, :, 3] > 0
    out = canvas.copy()
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if not alpha[y, x]:
                if alpha[y - 1, x] or alpha[y + 1, x] or alpha[y, x - 1] or alpha[y, x + 1]:
                    out[y, x] = outline_color
    return out


def draw_head_helmet(canvas, cx, cy, angle_deg, visor_bright=True):
    """Draw CROW's exo-helmet with gunmetal crown, obsidian base, and glowing cyan visor."""
    rad = math.radians(angle_deg)
    cos_a, sin_a = math.cos(rad), math.sin(rad)
    for dy in range(-6, 7):
        for dx in range(-6, 7):
            if (dx / 5.2) ** 2 + (dy / 4.8) ** 2 <= 1.0:
                wx = int(round(cx + dx * cos_a - dy * sin_a))
                wy = int(round(cy + dx * sin_a + dy * cos_a))
                if 0 <= wx < 64 and 0 <= wy < 64:
                    if dy < -1:
                        canvas[wy, wx] = GUNMETAL_MID if dx > 0 else GUNMETAL_DARK
                    else:
                        canvas[wy, wx] = SUIT_DARK
    # Glowing cyan visor strip on front side of helmet
    for dy in (-1, 0, 1):
        for dx in (1, 2, 3, 4, 5):
            if abs(dy) == 1 and dx in (1, 5):
                continue
            wx = int(round(cx + dx * cos_a - dy * sin_a))
            wy = int(round(cy + dx * sin_a + dy * cos_a))
            if 0 <= wx < 64 and 0 <= wy < 64:
                if dy == 0 and dx in (2, 3, 4) and visor_bright:
                    canvas[wy, wx] = CYAN_BRIGHT
                else:
                    canvas[wy, wx] = CYAN_MID if visor_bright else CYAN_DEEP


def build_roll_frame_0_dive():
    """Frame 0 (Diving): Head tucked down, both hands extended forward throwing body low into dive."""
    f = np.zeros((64, 64, 4), dtype=np.uint8)

    # Back leg pushing off ground (left foot to hip)
    draw_capsule(f, 8, 57, 17, 45, 2.7, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 17, 45, 26, 37, 3.2, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 7, 58, 12, 59, 1.7, SUIT_DARK)

    # Front leg bent underneath diving torso
    draw_capsule(f, 25, 39, 34, 48, 3.0, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 34, 48, 23, 54, 2.4, SUIT_DARK)

    # Scabbard angled along back hip
    draw_capsule(f, 12, 33, 30, 41, 1.5, GUNMETAL_DARK, GUNMETAL_MID)
    set_px(f, 31, 41, CYAN_MID)

    # Diving torso (pitched low forward toward ground)
    draw_capsule(f, 25, 37, 42, 34, 5.2, SUIT_DARK, GUNMETAL_DARK)
    # White dress shirt & tie flash on chest underside
    draw_capsule(f, 35, 36, 42, 36, 1.3, SHIRT_MID)
    set_px(f, 39, 36, SHIRT_WHITE)
    set_px(f, 40, 36, SHIRT_WHITE)
    set_px(f, 41, 36, SHIRT_WHITE)

    # Back arm (left arm) reaching forward low
    draw_capsule(f, 40, 33, 49, 39, 2.2, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 49, 39, 57, 43, 1.9, GUNMETAL_DARK, GLOVE_LIGHT)

    # Front arm (right arm) reaching forward toward ground
    draw_capsule(f, 39, 36, 48, 43, 2.4, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 48, 43, 55, 48, 2.0, GUNMETAL_MID, GLOVE_LIGHT)

    # Tucked exo-head pitching downward at (45, 31), angled +38 deg down
    draw_head_helmet(f, 45, 31, 38.0, visor_bright=True)

    f = apply_1px_outline(f, OUTLINE)
    # Cyan visor speed streak behind head
    for sx, sy, col in [
        (42, 27, CYAN_BRIGHT), (40, 26, CYAN_MID), (38, 26, CYAN_MID),
        (36, 25, CYAN_DEEP), (34, 25, CYAN_DARK)
    ]:
        set_px(f, sx, sy, col)

    return f


def build_roll_frame_1_spin():
    """Frame 1 (Mid-air Spin): Compact curled black spherical silhouette + circular cyan visor motion blur."""
    f = np.zeros((64, 64, 4), dtype=np.uint8)
    cx, cy = 32.0, 41.0

    # Compact curled spherical body core (radius ~12.2px with tucked back & limbs)
    for y in range(26, 57):
        for x in range(17, 48):
            dx = x - cx
            dy = y - cy
            r = math.hypot(dx, dy)
            ang = math.atan2(dy, dx)
            radius_mod = 11.8 + 1.2 * math.sin(ang * 2.0 - 0.5)
            if r <= radius_mod:
                if r >= radius_mod - 2.5 and (dx * 0.4 - dy * 0.9 > 2.2):
                    f[y, x] = GUNMETAL_MID if r < radius_mod - 1.1 else GUNMETAL_DARK
                elif r <= 4.8 and -2 <= dx <= 2 and -2 <= dy <= 2:
                    f[y, x] = GUNMETAL_DARK
                else:
                    f[y, x] = SUIT_DARK

    # Tucked knees & boots silhouette bump on upper-left of roll
    draw_capsule(f, 21, 36, 24, 30, 2.6, SUIT_DARK, GUNMETAL_DARK)
    # Tucked head at bottom-right of spin
    draw_head_helmet(f, 37, 46, 125.0, visor_bright=True)

    # Diagonal scabbard across the rolling ball
    draw_capsule(f, 21, 47, 40, 34, 1.4, GUNMETAL_DARK, GUNMETAL_MID)

    # White shirt flash inside chest fold
    set_px(f, 32, 42, SHIRT_WHITE)
    set_px(f, 33, 41, SHIRT_WHITE)
    set_px(f, 31, 43, SHIRT_MID)

    f = apply_1px_outline(f, OUTLINE)

    # Circular cyan visor motion blur arc sweeping ~245 deg around the rolling silhouette
    for deg in range(-155, 90, 2):
        rad = math.radians(deg)
        t = (deg + 155) / 245.0
        for dr in (-1.0, -0.3, 0.4, 1.1):
            if t < 0.30 and abs(dr) > 0.4:
                continue
            r_arc = 9.6 + dr
            px = int(round(cx + r_arc * math.cos(rad)))
            py = int(round(cy + r_arc * math.sin(rad)))
            if 0 <= px < 64 and 0 <= py < 64:
                if t > 0.72:
                    f[py, px] = CYAN_BRIGHT if abs(dr) < 0.5 else CYAN_MID
                elif t > 0.38:
                    f[py, px] = CYAN_MID if abs(dr) < 0.5 else CYAN_DEEP
                else:
                    f[py, px] = CYAN_DEEP if t > 0.18 else CYAN_DARK

    return f


def build_roll_frame_2_recovery():
    """Frame 2 (Roll Recovery): Feet coming down toward ground as curled body uncoils low."""
    f = np.zeros((64, 64, 4), dtype=np.uint8)

    # Curved back rolling off the ground on the left-bottom
    draw_capsule(f, 19, 47, 28, 36, 5.0, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 23, 50, 34, 43, 4.4, SUIT_DARK, GUNMETAL_DARK)

    # Left leg (back leg) uncoiling toward ground
    draw_capsule(f, 28, 48, 20, 54, 2.8, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 20, 54, 12, 58, 2.2, SUIT_DARK)

    # Right leg (front leg) planted forward with bent knee as body comes up
    draw_capsule(f, 32, 44, 42, 45, 3.0, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 42, 45, 40, 58, 2.5, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 40, 59, 45, 59, 1.6, SUIT_DARK)

    # Scabbard emerging at left hip
    draw_capsule(f, 14, 42, 32, 46, 1.4, GUNMETAL_DARK, GUNMETAL_MID)
    set_px(f, 33, 46, CYAN_MID)

    # White shirt / tie flash on front torso
    draw_capsule(f, 31, 39, 35, 43, 1.3, SHIRT_MID)
    set_px(f, 33, 40, SHIRT_WHITE)
    set_px(f, 34, 41, SHIRT_WHITE)

    # Right arm bracing forward
    draw_capsule(f, 31, 36, 40, 40, 2.2, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 40, 40, 47, 38, 1.9, GUNMETAL_MID, GLOVE_LIGHT)

    # Exo-head rising at (34, 29), slight forward tilt (+18 deg)
    draw_head_helmet(f, 34, 29, 18.0, visor_bright=True)

    f = apply_1px_outline(f, OUTLINE)

    # Curved cyan visor wake trailing from bottom-left up to the rising visor
    wake_pts = [
        (24, 39, CYAN_DARK), (25, 37, CYAN_DEEP), (26, 35, CYAN_DEEP),
        (28, 33, CYAN_MID), (30, 31, CYAN_MID), (32, 30, CYAN_BRIGHT),
        (29, 32, CYAN_MID), (31, 31, CYAN_BRIGHT)
    ]
    for wx, wy, col in wake_pts:
        set_px(f, wx, wy, col)

    return f


def build_roll_frame_3_landing():
    """Frame 3 (Katana ZERO Low Slide Landing): Front knee deeply bent, back leg stretched low along ground, ready to strike."""
    f = np.zeros((64, 64, 4), dtype=np.uint8)

    # Back leg stretched low and flat behind along ground (x=7..28, y=47..59)
    draw_capsule(f, 27, 46, 17, 52, 3.0, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 17, 52, 8, 57, 2.4, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 6, 58, 11, 59, 1.6, SUIT_DARK)

    # Scabbard behind waist angled sleekly
    draw_capsule(f, 12, 41, 35, 43, 1.5, GUNMETAL_DARK, GUNMETAL_MID)
    # Cyan katana tsuba & hilt at front of waist ready for instant iaido draw
    draw_capsule(f, 35, 42, 41, 40, 1.4, GUNMETAL_MID, CYAN_MID)
    set_px(f, 36, 42, CYAN_BRIGHT)
    set_px(f, 39, 40, CYAN_BRIGHT)

    # Low crouched torso pitched forward (~30 deg)
    draw_capsule(f, 27, 44, 36, 31, 4.8, SUIT_DARK, GUNMETAL_DARK)
    # White shirt & tie V-neck highlight
    draw_capsule(f, 35, 32, 37, 38, 1.3, SHIRT_MID)
    set_px(f, 36, 33, SHIRT_WHITE)
    set_px(f, 37, 34, SHIRT_WHITE)
    set_px(f, 37, 35, SHIRT_WHITE)

    # Front leg (Right leg) with deep knee bend forward (x=28..45, foot planted at x=43..49, y=59)
    draw_capsule(f, 29, 45, 43, 43, 3.2, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 43, 43, 44, 58, 2.5, SUIT_DARK, GUNMETAL_MID)
    draw_capsule(f, 43, 59, 49, 59, 1.7, SUIT_DARK, GUNMETAL_DARK)

    # Right arm bent with hand gripping katana hilt at waist (combat-ready slide)
    draw_capsule(f, 34, 32, 29, 39, 2.2, SUIT_DARK, GUNMETAL_DARK)
    draw_capsule(f, 29, 39, 37, 41, 2.0, GUNMETAL_MID, GLOVE_LIGHT)

    # Exo-head low and level at (38, 23), looking sharply forward (+8 deg)
    draw_head_helmet(f, 38, 23, 8.0, visor_bright=True)

    f = apply_1px_outline(f, OUTLINE)
    return f


def quantize_to_exact_crow_palette(sheet_rgba, crow_clean_path):
    """Snap every opaque pixel in sheet_rgba to its nearest RGB match in crow_clean_64.png."""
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


def update_katana_drawn(crow_dir):
    """
    Create crisp 16-bit pixel-art Katana_Drawn.png (64x64) with handle grip at x=19, y=32,
    cyan tsuba at x=21, and razor-sharp blade extending to x=36 (16px blade ahead of grip)
    so 100% straight UpperArm + Forearm + Katana fits inside 64x64 at all angles without clipping.
    """
    canvas = np.zeros((64, 64, 4), dtype=np.uint8)
    y_c = 32

    # Handle (Tsuka): x=16..20 (5px)
    for x in range(16, 21):
        canvas[y_c - 1, x] = OUTLINE
        canvas[y_c + 1, x] = OUTLINE
        canvas[y_c, x] = CYAN_BRIGHT if x in (17, 19) else GUNMETAL_DARK
    canvas[y_c, 15] = OUTLINE

    # Guard (Tsuba): x=21 (height 5px: y=30..34)
    for y in range(y_c - 2, y_c + 3):
        if y in (y_c - 2, y_c + 2):
            canvas[y, 21] = OUTLINE
        else:
            canvas[y, 21] = CYAN_BRIGHT if y == y_c else CYAN_MID
    canvas[y_c - 1, 20] = OUTLINE
    canvas[y_c + 1, 20] = OUTLINE

    # Blade (Nagasa): x=22..36 (15px ahead of tsuba, 17px ahead of grip center, slight katana sori curve at tip)
    for x in range(22, 37):
        dy = -1 if x >= 32 else 0
        by = y_c + dy
        if x < 35:
            canvas[by - 1, x] = SHIRT_WHITE
            canvas[by, x] = CYAN_MID if x % 2 == 0 else CYAN_BRIGHT
            canvas[by + 1, x] = OUTLINE
            canvas[by - 2, x] = OUTLINE
        elif x == 35:
            canvas[by - 1, x] = CYAN_BRIGHT
            canvas[by, x] = SHIRT_WHITE
            canvas[by + 1, x] = OUTLINE
            canvas[by - 2, x] = OUTLINE
        else:  # x == 36 (Kissaki sharp tip)
            canvas[by - 1, x] = SHIRT_WHITE
            canvas[by, x] = OUTLINE
            canvas[by - 2, x] = OUTLINE

    out_path = os.path.join(crow_dir, "Katana_Drawn.png")
    Image.fromarray(canvas, "RGBA").save(out_path)
    print(f"Updated Katana_Drawn.png: {out_path}")


def main():
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    sheets_dir = os.path.join(crow_dir, "Sheets")
    os.makedirs(sheets_dir, exist_ok=True)
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")

    f0 = build_roll_frame_0_dive()
    f1 = build_roll_frame_1_spin()
    f2 = build_roll_frame_2_recovery()
    f3 = build_roll_frame_3_landing()

    roll_sheet = np.zeros((64, 256, 4), dtype=np.uint8)
    for idx, frame in enumerate([f0, f1, f2, f3]):
        roll_sheet[:, idx * 64:(idx + 1) * 64, :] = frame

    roll_sheet = quantize_to_exact_crow_palette(roll_sheet, crow_clean_path)

    roll_path = os.path.join(sheets_dir, "CROW_Roll.png")
    Image.fromarray(roll_sheet, "RGBA").save(roll_path)
    print(f"Saved CROW_Roll.png (256x64, 4 frames): {roll_path}")

    dash_path = os.path.join(sheets_dir, "CROW_Dash.png")
    if os.path.exists(dash_path):
        os.remove(dash_path)
    if os.path.exists(dash_path + ".meta"):
        os.remove(dash_path + ".meta")

    update_katana_drawn(crow_dir)


if __name__ == "__main__":
    main()
