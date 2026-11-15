import os
import numpy as np
from PIL import Image, ImageDraw


def main():
    sheets_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW", "Sheets"))
    names = [
        "CROW_Idle.png",
        "CROW_Run.png",
        "CROW_Jump.png",
        "CROW_Fall.png",
        "CROW_Roll.png",
        "CROW_Slash_1.png",
        "CROW_Slash_2.png",
        "CROW_Dash_Slash.png",
        "CROW_Parry.png",
        "CROW_Slash_VFX.png",
    ]

    scale = 2
    row_h = 64 * scale  # 128
    label_w = 180
    max_frames = 6
    canvas_w = label_w + max_frames * 64 * scale
    canvas_h = len(names) * row_h

    # Checkerboard background
    bg = np.zeros((canvas_h, canvas_w, 4), dtype=np.uint8)
    for y in range(canvas_h):
        for x in range(canvas_w):
            if x < label_w:
                bg[y, x] = [28, 32, 40, 255]
            else:
                cx = (x - label_w) // 8
                cy = y // 8
                if (cx + cy) % 2 == 0:
                    bg[y, x] = [50, 54, 64, 255]
                else:
                    bg[y, x] = [64, 69, 82, 255]

    canvas = Image.fromarray(bg, "RGBA")
    draw = ImageDraw.Draw(canvas)

    for idx, fname in enumerate(names):
        y_off = idx * row_h
        path = os.path.join(sheets_dir, fname)
        if not os.path.exists(path):
            draw.text((10, y_off + 54), f"MISSING: {fname}", fill=(255, 80, 80, 255))
            continue

        im = Image.open(path).convert("RGBA")
        w, h = im.size
        frames = max(1, w // 64)
        arr = np.array(im)
        bboxes = []
        for f in range(frames):
            sub = arr[:, f * 64:(f + 1) * 64, 3]
            ys, xs = np.where(sub > 0)
            if len(xs) > 0:
                bboxes.append(f"F{f}:x[{xs.min()}..{xs.max()}]y[{ys.min()}..{ys.max()}]")
        print(f"{fname:22s} -> " + " | ".join(bboxes))
        scaled = im.resize((w * scale, h * scale), Image.NEAREST)
        canvas.alpha_composite(scaled, (label_w, y_off))

        label = fname.replace(".png", "")
        draw.text((10, y_off + 44), f"{label}", fill=(220, 238, 255, 255))
        draw.text((10, y_off + 62), f"({frames}f, {w}x{h})", fill=(140, 175, 210, 255))

        # Horizontal row divider & vertical frame dividers
        draw.line([(0, y_off), (canvas_w - 1, y_off)], fill=(95, 108, 128, 255), width=1)
        for f in range(1, frames + 1):
            fx = label_w + f * 64 * scale
            if fx < canvas_w:
                draw.line([(fx, y_off), (fx, y_off + row_h - 1)], fill=(85, 96, 114, 255), width=1)

    out_path_v3 = os.path.join(sheets_dir, "preview_all_motions_v3.png")
    canvas.save(out_path_v3)
    print(f"Saved: {out_path_v3} ({canvas_w}x{canvas_h})")


if __name__ == "__main__":
    main()
