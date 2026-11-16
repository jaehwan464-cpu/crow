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

VISOR_OFF_SLATE = (30, 38, 49, 255)  # #1E2631


def apply_visor_state(head_rgba, brightness=1.0, visor_off=False):
    """
    Control glowing cyan visor & forehead sensor brightness on Head.png:
    - brightness=1.0: original glowing cyan (#23F3FF / #35ECFA)
    - brightness=0.70 / 0.55 / 0.30: dimmed flickering cyan
    - visor_off=True: completely extinguished dark slate gray #1E2631
    """
    out = head_rgba.copy()
    h, w, _ = out.shape
    for y in range(h):
        for x in range(w):
            r, g, b, a = [int(v) for v in out[y, x]]
            if a == 0:
                continue
            is_core_cyan = (g - r > 80) and (b > 170)
            is_teal_rim = (b - r > 35) and (g - r > 35) and (b < 110) and (r < 25)
            if visor_off and (is_core_cyan or is_teal_rim):
                out[y, x] = VISOR_OFF_SLATE
            elif brightness < 0.99 and (is_core_cyan or is_teal_rim):
                if is_core_cyan:
                    nr = max(0, int(round(r * brightness * 0.55)))
                    ng = max(0, int(round(g * brightness)))
                    nb = max(0, int(round(b * brightness)))
                    out[y, x] = (nr, ng, nb, a)
                else:
                    out[y, x] = (
                        int(round(r * brightness)),
                        int(round(g * brightness)),
                        int(round(b * brightness)),
                        a,
                    )
    return out


def extract_suit_torso_core(torso_katana):
    """
    Isolate CROW's suit jacket + white shirt/tie torso core from Torso_Katana.png
    without the protruding diagonal scabbard/Tsuka tips (so the scabbard rests naturally beside the floor at -90°).
    """
    core = torso_katana.copy()
    core[:, :23, :] = 0
    core[26:, 38:, :] = 0
    core[36:, :, :] = 0
    for x in range(23, 38):
        if core[35, x, 3] > 0:
            core[36, x] = OUTLINE
    return core


def draw_sheathed_katana_on_waist(canvas, hx, hy, katana_deg_from_fwd):
    """
    Draw CROW's crisp sheathed katana + scabbard centered at waist (hx, hy):
    - Dark obsidian scabbard tail extending backward (-dir) with signature #00F0FF cyan trim accents
    - Tsuba guard + silver/slate wrapped Tsuka hilt forward (+dir) with cyan butt pommel
    """
    h, w, _ = canvas.shape
    CYAN = (0, 240, 255, 255)
    CYAN_DIM = (20, 175, 210, 255)
    SCABBARD_CORE = (14, 18, 32, 255)
    SCABBARD_HI = (42, 52, 74, 255)
    TSUKA_HI = (118, 134, 162, 255)

    rad = math.radians(katana_deg_from_fwd)
    ux, uy = math.cos(rad), math.sin(rad)
    nx, ny = -uy, ux

    buf = np.zeros_like(canvas)
    samples = 90
    for i in range(samples):
        s = -16.0 + 27.0 * (i / (samples - 1))
        px = hx + ux * s
        py = hy + uy * s
        if -16.0 <= s <= 2.2:
            for d_n in (-0.5, 0.5):
                ix, iy = int(round(px + nx * d_n)), int(round(py + ny * d_n))
                if 1 <= ix < w - 1 and 1 <= iy < h - 1:
                    col = SCABBARD_HI if d_n < 0 else SCABBARD_CORE
                    if abs(s + 14.5) < 0.8 or abs(s - 0.5) < 0.8:
                        col = CYAN
                    buf[iy, ix] = col
        elif 2.2 < s <= 3.6:
            for d_n in (-1.3, 0.0, 1.3):
                ix, iy = int(round(px + nx * d_n)), int(round(py + ny * d_n))
                if 1 <= ix < w - 1 and 1 <= iy < h - 1:
                    buf[iy, ix] = OUTLINE if abs(d_n) > 1.0 else SCABBARD_HI
        else:
            ix, iy = int(round(px)), int(round(py))
            if 1 <= ix < w - 1 and 1 <= iy < h - 1:
                buf[iy, ix] = CYAN_DIM if s >= 9.6 else TSUKA_HI

    alpha = buf[:, :, 3] > 0
    for y in range(1, h - 1):
        for x in range(1, w - 1):
            if alpha[y, x]:
                for oy, ox in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                    ny_i, nx_i = y + oy, x + ox
                    if not alpha[ny_i, nx_i] and canvas[ny_i, nx_i, 3] == 0:
                        canvas[ny_i, nx_i] = OUTLINE
    canvas[alpha] = buf[alpha]


def rotate_rigid_torso_and_head_96(
    layer, torso_core_img, head_img, pelvis_x, pelvis_y, torso_deg, head_world_deg, visor_brightness=1.0, visor_off=False
):
    """
    Rigid-body rotation of Torso & Head around pelvis pivot (30, 35) in 64x64 space,
    supporting extreme knockback & supine floor angles (-30°, -60°, -84°, -90°).
    """
    h, w, _ = layer.shape  # 64 x 96
    pivot_src = (30.0, 35.0)
    rad = math.radians(torso_deg)
    c_r, s_r = math.cos(rad), math.sin(rad)

    def local_to_world(lx, ly):
        dx = lx - pivot_src[0]
        dy = ly - pivot_src[1]
        wx = pelvis_x + (dx * c_r - dy * s_r)
        wy = pelvis_y + (dx * s_r + dy * c_r)
        return wx, wy

    t_rot = np.array(
        Image.fromarray(torso_core_img, "RGBA").rotate(-torso_deg, resample=Image.NEAREST, center=pivot_src)
    )
    dx_t = int(round(pelvis_x - pivot_src[0]))
    dy_t = int(round(pelvis_y - pivot_src[1]))
    for y in range(64):
        for x in range(64):
            if t_rot[y, x, 3] > 0:
                nx = x + dx_t
                ny = y + dy_t
                if 0 <= nx < w and 0 <= ny < h:
                    layer[ny, nx] = t_rot[y, x]

    neck_wx, neck_wy = local_to_world(29.5, 14.5)
    head_styled = apply_visor_state(head_img, brightness=visor_brightness, visor_off=visor_off)
    head_pivot_src = (29.5, 12.0)
    h_rot = np.array(
        Image.fromarray(head_styled, "RGBA").rotate(-head_world_deg, resample=Image.NEAREST, center=head_pivot_src)
    )
    dx_h = int(round(neck_wx - head_pivot_src[0]))
    dy_h = int(round(neck_wy - head_pivot_src[1]))
    for y in range(64):
        for x in range(64):
            if h_rot[y, x, 3] > 0:
                nx = x + dx_h
                ny = y + dy_h
                if 0 <= nx < w and 0 <= ny < h:
                    layer[ny, nx] = h_rot[y, x]

    # Front/upper chest shoulder anchor so knocked arms extend out clearly without burying behind ribs
    sh_wx, sh_wy = local_to_world(28.5, 17.5)
    return sh_wx, sh_wy


def draw_chest_impact_spark_vfx(canvas, cx, cy):
    """F1 Lethal Hit Knockback: crisp 4~5px cyan/white cross burst right at front chest strike zone."""
    h, w, _ = canvas.shape
    WHITE = (255, 255, 255, 255)
    CYAN = (0, 240, 255, 255)
    ICE = (150, 250, 255, 255)
    ix, iy = int(round(cx)), int(round(cy))

    for dx in range(-4, 5):
        px = ix + dx
        if 1 <= px < w - 1 and 1 <= iy < h - 1:
            canvas[iy, px] = WHITE if abs(dx) <= 1 else (ICE if abs(dx) == 2 else CYAN)
    for dy in range(-4, 5):
        py = iy + dy
        if 1 <= ix < w - 1 and 1 <= py < h - 1:
            canvas[py, ix] = WHITE if abs(dy) <= 1 else (ICE if abs(dy) == 2 else CYAN)
    for ox, oy in [(-1, -1), (1, -1), (-1, 1), (1, 1)]:
        if 1 <= ix + ox < w - 1 and 1 <= iy + oy < h - 1:
            canvas[iy + oy, ix + ox] = ICE
    for ox, oy in [(3, -2), (4, 2)]:
        if 1 <= ix + ox < w - 1 and 1 <= iy + oy < h - 1:
            canvas[iy + oy, ix + ox] = CYAN


def draw_slam_ground_sparks_vfx(canvas, shoulder_x, hip_x, ground_row=62):
    """F3 Ground Slam VFX: crisp 1px cyan/dust sparks flanking where shoulders & hip slam row 62."""
    h, w, _ = canvas.shape
    CYAN = (0, 240, 255, 255)
    WHITE = (255, 255, 255, 255)
    DUST = (132, 152, 178, 225)

    pts = [
        (int(shoulder_x) - 3, ground_row - 1, CYAN),
        (int(shoulder_x) - 5, ground_row - 2, DUST),
        (int(shoulder_x) + 1, ground_row - 4, WHITE),
        (int(hip_x) + 4, ground_row - 1, CYAN),
        (int(hip_x) + 7, ground_row - 2, DUST),
    ]
    for px, py, col in pts:
        if 1 <= px < w - 1 and 1 <= py <= ground_row and canvas[py, px, 3] == 0:
            canvas[py, px] = col


def position_frame_with_clearance(canvas, clearance_px, target_ground_row=62):
    ys = np.where(canvas[:, :, 3] > 0)[0]
    if len(ys) == 0:
        return canvas, 0
    max_y = int(ys.max())
    desired_bottom = target_ground_row - clearance_px
    dy = desired_bottom - max_y
    if dy == 0:
        return canvas, 0
    out = np.zeros_like(canvas)
    h = canvas.shape[0]
    for y in range(h):
        ny = y + dy
        if 0 <= ny < h:
            out[ny] = canvas[y]
    return out, dy


def build_death_sheet(crow_dir):
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)

    torso_katana = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    torso_core = extract_suit_torso_core(torso_katana)
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))

    specs = [
        {
            "label": "F1 Hit Knockback",
            "pelvis_x": 32.0,
            "pelvis_y": 37.0,
            "torso_deg": -30.0,
            "head_world_deg": -38.0,  # head snapped back in lethal shock
            "r_sh": 66.0,             # flung clearly out in front of chest in shock
            "r_el": 15.0,
            "arm_lens": (10.6, 9.8),
            "rt": 32.0,
            "rk": -48.0,
            "rf": -14.0,
            "lt": 12.0,
            "lk": -35.0,
            "lf": -10.0,
            "kat_deg": -12.0,
            "kat_off": (-1.0, 1.0),
            "visor_bright": 1.0,
            "visor_off": False,
            "clearance": 3,
            "vfx": "hit_spark",
        },
        {
            "label": "F2 Mid-Air Tumble",
            "pelvis_x": 31.0,
            "pelvis_y": 40.0,
            "torso_deg": -60.0,
            "head_world_deg": -68.0,
            "r_sh": 88.0,             # flung wide forward into open air
            "r_el": 22.0,
            "arm_lens": (10.8, 9.8),
            "rt": 46.0,
            "rk": -65.0,
            "rf": -18.0,
            "lt": 24.0,
            "lk": -50.0,
            "lf": -16.0,
            "kat_deg": -24.0,
            "kat_off": (-1.0, 1.0),
            "visor_bright": 0.70,
            "visor_off": False,
            "clearance": 6,
            "vfx": "none",
        },
        {
            "label": "F3 Ground Slam",
            "pelvis_x": 36.0,
            "pelvis_y": 56.0,
            "torso_deg": -84.0,
            "head_world_deg": -86.0,
            "r_sh": 124.0,            # whole arm bounced clearly upward-right off back slam
            "r_el": -12.0,
            "arm_lens": (10.6, 9.6),
            "rt": 90.0 + 58.0,        # knees kicked UP off floor on back slam
            "rk": -75.0,
            "rf": -16.0,
            "lt": 90.0 + 38.0,
            "lk": -62.0,
            "lf": -14.0,
            "kat_deg": -6.0,
            "kat_off": (-1.0, 2.0),
            "visor_bright": 0.55,
            "visor_off": False,
            "clearance": 0,
            "vfx": "ground_sparks",
        },
        {
            "label": "F4 Limb Collapse",
            "pelvis_x": 36.0,
            "pelvis_y": 57.5,
            "torso_deg": -90.0,
            "head_world_deg": -90.0,
            "r_sh": 106.0,            # arm collapsing down beside hip onto floor
            "r_el": -24.0,
            "arm_lens": (10.4, 9.4),
            "rt": 90.0 + 16.0,
            "rk": -32.0,              # calves dropping toward row 62
            "rf": -8.0,
            "lt": 90.0 + 8.0,
            "lk": -18.0,
            "lf": -6.0,
            "kat_deg": -2.0,
            "kat_off": (-1.0, 2.5),
            "visor_bright": 0.30,
            "visor_off": False,
            "clearance": 0,
            "vfx": "none",
        },
        {
            "label": "F5 Dead Visor Off",
            "pelvis_x": 36.0,
            "pelvis_y": 58.0,
            "torso_deg": -90.0,
            "head_world_deg": -90.0,
            "r_sh": 96.0,             # arm slack along hip/ground with visible gloved hand on floor
            "r_el": -14.0,
            "arm_lens": (10.6, 9.6),
            "rt": 90.0 + 6.0,
            "rk": -16.0,              # shoe heel & leg settled flush onto row 61-62
            "rf": -4.0,
            "lt": 90.0 + 2.0,
            "lk": -10.0,
            "lf": -2.0,
            "kat_deg": 0.0,           # scabbard flat alongside waist/floor
            "kat_off": (-1.0, 3.0),
            "visor_bright": 0.0,
            "visor_off": True,
            "clearance": 0,
            "vfx": "none",
        },
    ]

    frames = []
    for f_idx, sp in enumerate(specs):
        canvas = np.zeros((64, 96, 4), dtype=np.uint8)
        px, py = sp["pelvis_x"], sp["pelvis_y"]

        # 1. Left leg (background slacks + dress shoe)
        draw_leg_3joint(
            canvas, px - 1.0, py,
            sp["lt"], sp["lk"], sp["lf"],
            is_front_leg=False, pal=pal, thigh_len=11.5, calf_len=11.5
        )

        # 2. Rigid Torso + Head
        sh_x, sh_y = rotate_rigid_torso_and_head_96(
            canvas, torso_core, head_img, px, py,
            sp["torso_deg"], sp["head_world_deg"],
            visor_brightness=sp["visor_bright"],
            visor_off=sp["visor_off"],
        )

        # 3. Right leg (foreground slacks + dress shoe)
        draw_leg_3joint(
            canvas, px + 0.5, py + 0.5,
            sp["rt"], sp["rk"], sp["rf"],
            is_front_leg=True, pal=pal, thigh_len=11.5, calf_len=11.5
        )

        # 4. Sheathed Katana resting beside waist / ground
        kx, ky = sp["kat_off"]
        draw_sheathed_katana_on_waist(canvas, px + kx, py + ky, sp["kat_deg"])

        # 5. Right arm + bright gloved fist for crystal silhouette readability
        u_len, f_len = sp["arm_lens"]
        fx, fy = draw_right_arm_96(canvas, sh_x, sh_y, sp["r_sh"], sp["r_el"], upper_len=u_len, fore_len=f_len)
        draw_bright_gloved_fist_96(canvas, fx, fy)

        if not sp["visor_off"] and sp["visor_bright"] >= 0.99:
            canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

        # 6. Align vertically to exact ground clearance (+3px, +6px, 0px, 0px, 0px)
        canvas, dy = position_frame_with_clearance(canvas, sp["clearance"], target_ground_row=62)

        # 7. Frame VFX
        if sp["vfx"] == "hit_spark":
            draw_chest_impact_spark_vfx(canvas, px + 5.0, py + dy - 13.0)
        elif sp["vfx"] == "ground_sparks":
            draw_slam_ground_sparks_vfx(canvas, sh_x - 3.0, px, ground_row=62)

        ys_c, xs_c = np.where(canvas[:, :, 3] > 0)
        print(f"Death F{f_idx+1} ({sp['label']}): x[{xs_c.min()}..{xs_c.max()}] y[{ys_c.min()}..{ys_c.max()}] (bottom={ys_c.max()}, clr={62 - ys_c.max()}px)")
        frames.append(canvas)

    # Assemble 480x64 sprite sheet (5 frames of 96x64)
    sheet_w = 5 * 96
    sheet = np.zeros((64, sheet_w, 4), dtype=np.uint8)
    for i, fr in enumerate(frames):
        sheet[:, i * 96:(i + 1) * 96, :] = fr

    out_sheet = os.path.join(crow_dir, "Sheets", "CROW_Death.png")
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
        ("F1 Hit Knockback",   "T-30 H+24 | Arm+48/+15", "Leg+32/-48 | Chest Spark",  "AIR (+3px)"),
        ("F2 Mid-Air Tumble",  "T-60 H+18 | Arm+72/+22", "Leg+46/-65 | Visor 70%",    "AIR (+6px)"),
        ("F3 Ground Slam",     "T-84 Slam | Knees Up",   "Leg+58/-75 | Floor Sparks", "CONTACT (0px)"),
        ("F4 Limb Collapse",   "T-90 H+0 | Arm+18/+8",   "Leg+16/-22 | Visor 30%",    "CONTACT (0px)"),
        ("F5 Dead Visor Off",  "T-90 Flat | Sheathed",   "Leg+6/-8 | Visor #1E2631",  "CONTACT (0px)"),
    ]

    for f in range(5):
        fx = f * (96 * scale)
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(110, 125, 150, 255), width=2)
        px_line = fx + 32 * scale
        draw.line([(px_line, 0), (px_line, ground_line_y)], fill=(90, 140, 190, 90), width=1)

        title, s1, s2, ground_tag = badge_specs[f]
        # Top-right badge per frame so left-leaning heads are never overlapped
        bx0 = fx + (96 * scale) - 166
        bx1 = fx + (96 * scale) - 4
        draw.rectangle([(bx0, 3), (bx1, 42)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
        draw.text((bx0 + 4, 5), title, fill=(80, 245, 255, 255))
        draw.text((bx0 + 4, 17), s1, fill=(210, 225, 245, 255))
        draw.text((bx0 + 4, 29), s2, fill=(185, 205, 230, 255))

        clr_col = (255, 205, 95, 255) if "AIR" in ground_tag else (0, 230, 180, 255)
        draw.rectangle([(fx + 4, ground_line_y - 18), (fx + 114, ground_line_y - 3)], fill=(16, 20, 28, 210))
        draw.text((fx + 8, ground_line_y - 16), ground_tag, fill=clr_col)

    out_prev = os.path.join(crow_dir, "preview_death_v1.png")
    prev.save(out_prev)
    print(f"Saved 4x preview: {out_prev} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_death_sheet(crow_dir)
