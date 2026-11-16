import os
import numpy as np
from PIL import Image, ImageDraw

from generate_natural_run import (
    extract_lower_body_palette,
    draw_leg_3joint,
    stamp_sheared_torso_and_head,
    draw_arm_2stage_welded,
    quantize_to_exact_crow_palette,
)


def build_crow_air(crow_dir):
    """
    Generate single-frame Assets/Sprites/CROW/Sheets/CROW_Air.png (64x64)
    preserving crow_clean_64.png palette & v6 slacks/shoe/arm aesthetic:
    - Upright torso (+3 deg) & level head (-2 deg)
    - Streamlined trailing right arm (-38 deg / +12 deg)
    - Long, cleanly separated legs below the katana scabbard:
      * Back leg (Left): straight & nearly perpendicular to floor (-6 deg / +2 deg) with downward-pointed toe (+42 deg)
      * Front leg (Right): sharply tucked forward (+58 deg / -82 deg, toe +32 deg) with clear air gap between legs
    """
    crow_clean_path = os.path.join(crow_dir, "crow_clean_64.png")
    pal = extract_lower_body_palette(crow_clean_path)
    torso_img = np.array(Image.open(os.path.join(crow_dir, "Torso_Katana.png")).convert("RGBA"))
    head_img = np.array(Image.open(os.path.join(crow_dir, "Head.png")).convert("RGBA"))

    canvas = np.zeros((64, 64, 4), dtype=np.uint8)

    # Center vertically inside 64x64 so full extended leg + upright torso fit with clean top/bottom margins
    dx_pelvis = 0.0
    dy_pelvis = -1.0
    hip_x = 29.0
    hip_y = 35.0 + dy_pelvis  # 34.0

    # Back leg (Left): straight vertical drop perpendicular to floor, sleek pointed toe (+36 deg), Bot>=2~3px margin
    l_hx = hip_x - 1.5
    l_hy = hip_y
    draw_leg_3joint(
        canvas, l_hx, l_hy,
        thigh_deg=-4.0, knee_bend_deg=2.0, foot_deg=36.0,
        is_front_leg=False, pal=pal, thigh_len=11.5, calf_len=11.5
    )

    # Upright Torso_Katana (+3 deg) & level Head (-2 deg)
    welded_sh_x, welded_sh_y = stamp_sheared_torso_and_head(
        canvas, torso_img, head_img, dx_pelvis=dx_pelvis, dy_pelvis=dy_pelvis, torso_deg=3.0, head_deg=-2.0
    )

    # Front tucked leg (Right): separated forward (+1.5px) for clear negative-space gap below scabbard
    r_hx = hip_x + 1.5
    r_hy = hip_y + 1.0
    draw_leg_3joint(
        canvas, r_hx, r_hy,
        thigh_deg=58.0, knee_bend_deg=-82.0, foot_deg=32.0,
        is_front_leg=True, pal=pal, thigh_len=12.0, calf_len=12.0
    )

    # Streamlined trailing Right Arm welded to Shoulder_XY
    draw_arm_2stage_welded(canvas, welded_sh_x, welded_sh_y, upper_deg=-38.0, elbow_bend_deg=12.0)

    canvas = quantize_to_exact_crow_palette(canvas, crow_clean_path)

    out_path = os.path.join(crow_dir, "Sheets", "CROW_Air.png")
    Image.fromarray(canvas, "RGBA").save(out_path)

    ys, xs = np.where(canvas[:, :, 3] > 0)
    top_m = int(ys.min())
    bot_m = 63 - int(ys.max())
    print(f"Saved {out_path} (64x64): x[{xs.min()}..{xs.max()}] y[{ys.min()}..{ys.max()}], top=+{top_m}px, bot=+{bot_m}px")

    # 4x Nearest-Neighbor preview on checkerboard for visual verification
    scale = 4
    bg = np.zeros((64 * scale, 64 * scale, 4), dtype=np.uint8)
    for y in range(64 * scale):
        for x in range(64 * scale):
            bg[y, x] = [38, 42, 52, 255] if ((x // 16) + (y // 16)) % 2 == 0 else [48, 53, 66, 255]
    prev = Image.fromarray(bg, "RGBA")
    prev.alpha_composite(Image.fromarray(canvas, "RGBA").resize((64 * scale, 64 * scale), Image.NEAREST), (0, 0))
    d = ImageDraw.Draw(prev)
    d.rectangle([(2, 2), (96, 28)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
    d.text((5, 4), "CROW_Air (1f)", fill=(80, 245, 255, 255))
    d.text((5, 16), f"Top+{top_m} Bot+{bot_m}", fill=(0, 230, 180, 255))
    prev_path = os.path.join(crow_dir, "preview_air_v5.png")
    prev.save(prev_path)
    print(f"Saved preview: {prev_path}")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_crow_air(crow_dir)
