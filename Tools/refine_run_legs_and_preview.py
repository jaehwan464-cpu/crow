import os
import sys
import numpy as np
from PIL import Image, ImageDraw


OUTLINE = (0, 1, 14, 255)
SUIT_DARK = (15, 17, 30, 255)
GUNMETAL_DARK = (32, 36, 47, 255)
GUNMETAL_MID = (48, 55, 71, 255)


def harmonize_calf_boots(crow_dir):
    """
    Ensure both RightCalf.png and LeftCalf.png have:
    - Knee joint center at pil_y = 47
    - Boot sole bottom at pil_y = 60 (exact 13px knee-to-sole length)
    - Clean side-profile forward-pointing boot toe so F1-F3 and F4-F6 match at 4x zoom.
    """
    rc_path = os.path.join(crow_dir, "RightCalf.png")
    lc_path = os.path.join(crow_dir, "LeftCalf.png")

    rc = np.array(Image.open(rc_path).convert("RGBA"))
    lc = np.array(Image.open(lc_path).convert("RGBA"))

    # Add a clean 3px forward-pointing boot toe to RightCalf at y=57..60, x=24..27
    # (In RightCalf, ankle is at x=19..24, y=56..60)
    rc[57, 24] = GUNMETAL_DARK
    rc[57, 25] = OUTLINE
    rc[58, 24] = GUNMETAL_MID
    rc[58, 25] = SUIT_DARK
    rc[58, 26] = OUTLINE
    rc[59, 24] = SUIT_DARK
    rc[59, 25] = SUIT_DARK
    rc[59, 26] = SUIT_DARK
    rc[59, 27] = OUTLINE
    for x in range(20, 27):
        rc[60, x] = OUTLINE

    # Extend LeftCalf sole by 1px to y=60 so both RightCalf and LeftCalf end at y=60
    # (In LeftCalf, boot bottom was at y=58..59, x=31..40)
    for x in range(32, 40):
        if lc[59, x, 3] == 0 and lc[58, x, 3] > 0:
            lc[59, x] = SUIT_DARK
        elif lc[59, x, 3] > 0:
            lc[59, x] = SUIT_DARK
    lc[59, 31] = OUTLINE
    lc[59, 40] = OUTLINE
    for x in range(32, 40):
        lc[60, x] = OUTLINE

    Image.fromarray(rc, "RGBA").save(rc_path)
    Image.fromarray(lc, "RGBA").save(lc_path)
    print("Harmonized RightCalf.png and LeftCalf.png boot soles at pil_y=60.")


def generate_preview_run_detail(crow_dir, out_name="preview_run_8f_v1.png"):
    """
    Generate Assets/Sprites/CROW/<out_name>:
    - All frames of CROW_Run.png upscaled 4x with Nearest-Neighbor (256x256 per frame, 2048x256 for 8 frames)
    - Frame numbers (F1~F8), joint angles, and ground clearance (px)
    - Ground reference line clearly marked across all frames
    """
    run_sheet_path = os.path.join(crow_dir, "Sheets", "CROW_Run.png")
    if not os.path.exists(run_sheet_path):
        raise FileNotFoundError(f"Missing {run_sheet_path}")

    im = Image.open(run_sheet_path).convert("RGBA")
    w, h = im.size
    assert h == 64 and w % 64 == 0, f"Expected N*64x64, got {w}x{h}"
    frame_count = w // 64

    scale = 4
    out_w, out_h = w * scale, h * scale

    # Checkerboard background (16x16 tiles in 4x space = 4x4 original pixels)
    bg = np.zeros((out_h, out_w, 4), dtype=np.uint8)
    for y in range(out_h):
        for x in range(out_w):
            cx = x // 16
            cy = y // 16
            if (cx + cy) % 2 == 0:
                bg[y, x] = [38, 42, 52, 255]
            else:
                bg[y, x] = [48, 53, 66, 255]

    canvas = Image.fromarray(bg, "RGBA")

    # Find lowest opaque pixel in contact/support frames to place exact ground line
    arr = np.array(im)
    frame_bounds = []
    max_ground_y = 0
    support_indices = (0, 1, 2, 4, 5, 6) if frame_count == 8 else (1, 4)
    for f in range(frame_count):
        sub = arr[:, f * 64:(f + 1) * 64, 3]
        ys, xs = np.where(sub > 0)
        y_min, y_max = int(ys.min()), int(ys.max())
        x_min, x_max = int(xs.min()), int(xs.max())
        frame_bounds.append((x_min, x_max, y_min, y_max))
        if f in support_indices:
            max_ground_y = max(max_ground_y, y_max)

    ground_line_y = min(out_h - 2, (max_ground_y + 1) * scale - 1)

    # Draw ground reference line BEFORE compositing character so character pixels sit cleanly on top
    draw_bg = ImageDraw.Draw(canvas)
    if ground_line_y + 1 <= out_h - 1:
        draw_bg.rectangle([(0, ground_line_y + 1), (out_w - 1, out_h - 1)], fill=(24, 28, 36, 255))
    draw_bg.line([(0, ground_line_y), (out_w - 1, ground_line_y)], fill=(0, 230, 180, 255), width=2)

    # Composite 4x Nearest-Neighbor upscaled CROW_Run sheet
    upscaled = im.resize((out_w, out_h), Image.NEAREST)
    canvas.alpha_composite(upscaled, (0, 0))

    draw = ImageDraw.Draw(canvas)
    if frame_count == 8:
        labels = [
            ("F1 R-Contact", "T17|Sh-46 E+32"),
            ("F2 R-Down",    "T20|Sh-30 E+46"),
            ("F3 R-Pass",    "T18|Sh-12 E+60"),
            ("F4 R-Push",    "T15|Sh+4  E+70"),
            ("F5 L-Contact", "T17|Sh-8  E+62"),
            ("F6 L-Down",    "T20|Sh-24 E+48"),
            ("F7 L-Pass",    "T18|Sh-38 E+38"),
            ("F8 L-Push",    "T15|Sh-48 E+30"),
        ]
    else:
        labels = [
            ("F1 (R-Strike)", "Sh-48 El+32 | T16"),
            ("F2 (R-Pass)",   "Sh-26 El+52 | T19"),
            ("F3 (R-Push)",   "Sh+4  El+72 | T13"),
            ("F4 (L-Strike)", "Sh-2  El+68 | T16"),
            ("F5 (L-Pass)",   "Sh-28 El+48 | T19"),
            ("F6 (L-Push)",   "Sh-44 El+35 | T13"),
        ]

    for f in range(frame_count):
        fx = f * 256
        if f > 0:
            draw.line([(fx, 0), (fx, out_h - 1)], fill=(110, 125, 150, 255), width=2)

        # Compact top-left header badge so character head/visor is never occluded
        draw.rectangle([(fx + 2, 4), (fx + 100, 34)], fill=(16, 20, 28, 215), outline=(70, 90, 120, 255))
        title, spec = labels[f]
        draw.text((fx + 5, 6), title, fill=(80, 245, 255, 255))
        draw.text((fx + 5, 19), spec, fill=(210, 225, 245, 255))

        # Foot clearance indicator relative to ground line (placed on left side above ground line)
        x_min, x_max, y_min, y_max = frame_bounds[f]
        clearance_px = max_ground_y - y_max
        foot_status = "CONTACT (0px)" if clearance_px == 0 else f"+{clearance_px}px AIR"
        badge_col = (0, 230, 180, 255) if clearance_px == 0 else (255, 205, 95, 255)
        draw.rectangle([(fx + 4, ground_line_y - 18), (fx + 96, ground_line_y - 3)], fill=(16, 20, 28, 200))
        draw.text((fx + 8, ground_line_y - 16), foot_status, fill=badge_col)
        print(f"F{f+1}: x[{x_min}..{x_max}] y[{y_min}..{y_max}] (clearance from ground y={max_ground_y}: {clearance_px}px)")

    out_path = os.path.join(crow_dir, out_name)
    canvas.save(out_path)
    print(f"Saved 4x inspection sheet: {out_path} ({out_w}x{out_h})")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    if "--harmonize" in sys.argv:
        harmonize_calf_boots(crow_dir)
    if "--preview" in sys.argv:
        generate_preview_run_detail(crow_dir)
