import os
import numpy as np
from PIL import Image, ImageDraw


def generate_air_preview(crow_dir):
    """
    Generate Assets/Sprites/CROW/preview_air_v1.png (1536x256):
    - 3 frames of CROW_Jump.png (J1~J3) + 3 frames of CROW_Fall.png (F1~F3)
    - 4x Nearest-Neighbor upscaled (256x256 per frame)
    - Exact ground reference line at y_img=62, joint angle labels, and foot clearance badges
    """
    jump_path = os.path.join(crow_dir, "Sheets", "CROW_Jump.png")
    fall_path = os.path.join(crow_dir, "Sheets", "CROW_Fall.png")
    jump_im = Image.open(jump_path).convert("RGBA")
    fall_im = Image.open(fall_path).convert("RGBA")

    assert jump_im.size == (192, 64), f"Expected 192x64 Jump, got {jump_im.size}"
    assert fall_im.size == (192, 64), f"Expected 192x64 Fall, got {fall_im.size}"

    combined = Image.new("RGBA", (384, 64), (0, 0, 0, 0))
    combined.paste(jump_im, (0, 0))
    combined.paste(fall_im, (192, 0))

    scale = 4
    out_w, out_h = 384 * scale, 64 * scale  # 1536 x 256

    # Checkerboard background
    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            if ((x // 16) + (y // 16)) % 2 == 0:
                bg[y, x] = [38, 42, 52, 255]
            else:
                bg[y, x] = [48, 53, 66, 255]
    canvas = Image.fromarray(bg, "RGBA")

    ground_y_img = 62
    ground_line_y = (ground_y_img + 1) * scale - 1  # 251

    draw_bg = ImageDraw.Draw(canvas)
    draw_bg.rectangle([(0, ground_line_y + 1), (out_w - 1, out_h - 1)], fill=(24, 28, 36, 255))
    draw_bg.line([(0, ground_line_y), (out_w - 1, ground_line_y)], fill=(0, 230, 180, 255), width=2)

    upscaled = combined.resize((out_w, out_h), Image.NEAREST)
    canvas.alpha_composite(upscaled, (0, 0))

    draw = ImageDraw.Draw(canvas)
    labels = [
        ("J1 Launch",     "T+14 H-10|A-38/+28", "R+34-60 L-26-14"),
        ("J2 Ascent",     "T+10 H-8 |A-24/+45", "R+54-90 L-18-52"),
        ("J3 Apex",       "T+6  H-4 |A-14/+38", "R+38-68 L-22-58"),
        ("F1 DropStart",  "T+5  H-3 |A-16/+32", "R+24-34 L-20-54"),
        ("F2 Descending", "T+7  H-5 |A-22/+26", "R+20-28 L-24-60"),
        ("F3 Loop",       "T+6  H-4 |A-18/+30", "R+22-32 L-22-56"),
    ]

    arr = np.array(combined)
    for f in range(6):
        fx = f * 256
        if f > 0:
            sep_col = (0, 230, 180, 255) if f == 3 else (110, 125, 150, 255)
            draw.line([(fx, 0), (fx, out_h - 1)], fill=sep_col, width=3 if f == 3 else 2)

        sub = arr[:, f * 64:(f + 1) * 64, 3]
        ys, xs = np.where(sub > 0)
        y_min, y_max = int(ys.min()), int(ys.max())
        x_min, x_max = int(xs.min()), int(xs.max())
        clearance_px = ground_y_img - y_max

        # Top-left compact badge clear of helmet silhouette
        draw.rectangle([(fx + 2, 3), (fx + 106, 42)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
        title, spec1, spec2 = labels[f]
        draw.text((fx + 4, 5), title, fill=(80, 245, 255, 255) if f < 3 else (255, 180, 95, 255))
        draw.text((fx + 4, 17), spec1, fill=(210, 225, 245, 255))
        draw.text((fx + 4, 29), spec2, fill=(185, 205, 230, 255))

        # Ground clearance badge
        draw.rectangle([(fx + 4, ground_line_y - 18), (fx + 82, ground_line_y - 3)], fill=(16, 20, 28, 210))
        draw.text((fx + 8, ground_line_y - 16), f"+{clearance_px}px AIR", fill=(255, 205, 95, 255))
        print(f"{title}: x[{x_min}..{x_max}] y[{y_min}..{y_max}] clearance=+{clearance_px}px")

    out_path = os.path.join(crow_dir, "preview_air_v1.png")
    canvas.save(out_path)
    print(f"Saved 4x air inspection sheet: {out_path} ({out_w}x{out_h})")


def generate_air_v4_preview(crow_dir):
    """
    Generate Assets/Sprites/CROW/preview_air_v4.png (768x256):
    - 3 frames of CROW_Air.png (F1~F3) upscaled 4x Nearest-Neighbor (256x256 per frame)
    - Displays frame labels, joint angles, and top (>=3px) / bottom (>=3px) margin lines & status
    """
    air_path = os.path.join(crow_dir, "Sheets", "CROW_Air.png")
    air_im = Image.open(air_path).convert("RGBA")
    assert air_im.size == (192, 64), f"Expected 192x64 CROW_Air.png, got {air_im.size}"

    scale = 4
    out_w, out_h = 192 * scale, 64 * scale  # 768 x 256

    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            if ((x // 16) + (y // 16)) % 2 == 0:
                bg[y, x] = [38, 42, 52, 255]
            else:
                bg[y, x] = [48, 53, 66, 255]
    canvas = Image.fromarray(bg, "RGBA")

    # Top (>=3px -> y=12) & Bottom (>=3px -> y=244) margin guide lines
    draw_bg = ImageDraw.Draw(canvas)
    top_guide_y = 3 * scale
    bot_guide_y = (64 - 3) * scale - 1
    draw_bg.line([(0, top_guide_y), (out_w - 1, top_guide_y)], fill=(80, 200, 255, 160), width=1)
    draw_bg.line([(0, bot_guide_y), (out_w - 1, bot_guide_y)], fill=(0, 230, 180, 180), width=1)

    upscaled = air_im.resize((out_w, out_h), Image.NEAREST)
    canvas.alpha_composite(upscaled, (0, 0))

    draw = ImageDraw.Draw(canvas)
    labels = [
        ("F1 Air_1", "T+2 H-1 | A-30/+16", "F+52/-76 B-20/-6"),
        ("F2 Air_2", "T+3 H-2 | A-38/+12", "F+56/-80 B-26/-10"),
        ("F3 Air_3", "T+1 H0  | A-26/+18", "F+48/-72 B-16/-4"),
    ]

    arr = np.array(air_im)
    for f in range(3):
        fx = f * 256
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(110, 125, 150, 255), width=2)

        sub = arr[:, f * 64:(f + 1) * 64, 3]
        ys, xs = np.where(sub > 0)
        y_min, y_max = int(ys.min()), int(ys.max())
        x_min, x_max = int(xs.min()), int(xs.max())
        top_margin = y_min
        bot_margin = 63 - y_max

        draw.rectangle([(fx + 2, 2), (fx + 106, 40)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
        title, spec1, spec2 = labels[f]
        draw.text((fx + 4, 4), title, fill=(80, 245, 255, 255))
        draw.text((fx + 4, 16), spec1, fill=(210, 225, 245, 255))
        draw.text((fx + 4, 28), spec2, fill=(185, 205, 230, 255))

        margin_ok = top_margin >= 3 and bot_margin >= 3
        m_col = (0, 230, 180, 255) if margin_ok else (255, 110, 110, 255)
        draw.rectangle([(fx + 4, out_h - 19), (fx + 122, out_h - 3)], fill=(16, 20, 28, 210))
        draw.text((fx + 7, out_h - 17), f"Top+{top_margin}px Bot+{bot_margin}px", fill=m_col)
        print(f"{title}: x[{x_min}..{x_max}] y[{y_min}..{y_max}] top=+{top_margin}px bot=+{bot_margin}px")

    out_path = os.path.join(crow_dir, "preview_air_v4.png")
    canvas.save(out_path)
    print(f"Saved 4x CROW_Air v4 inspection sheet: {out_path} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    generate_air_v4_preview(crow_dir)
