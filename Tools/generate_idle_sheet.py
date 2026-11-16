import os
import numpy as np
from PIL import Image


def composite_shifted(dst, src, dx=0, dy=0):
    h, w, _ = src.shape
    for y in range(h):
        ny = y + dy
        if not (0 <= ny < h):
            continue
        for x in range(w):
            nx = x + dx
            if 0 <= nx < w and src[y, x, 3] > 0:
                dst[ny, nx] = src[y, x]


def build_idle_sheet(crow_dir):
    """
    Generate Assets/Sprites/CROW/Sheets/CROW_Idle.png (128x64, 2 frames) from crow_clean_64.png:
    - Shifts base sprite +2px down so back outsole sits on row y=62.
    - Grounds the front (right) lower leg & shoe onto row y=62 as well (dropping x>=30, y>=52 by 1px
      and planting the front heel on y=62) so both feet rest solidly on the floor with 0px bobbing.
    - Frame 1 applies only a subtle 1-pixel visor glow shimmer (no silhouette movement).
    """
    crow_clean = np.array(Image.open(os.path.join(crow_dir, "crow_clean_64.png")).convert("RGBA"))

    # Frame 0 & Frame 1: exact crow_clean_64.png shifted +2px down so back shoe sole is at y=62
    f0 = np.zeros((64, 64, 4), dtype=np.uint8)
    composite_shifted(f0, crow_clean, dx=0, dy=2)

    # Ground front/right lower leg & shoe (x>=30, y>=52) by 1px so both shoes touch ground row y=62
    orig_f0 = f0.copy()
    f0[52:64, 30:45] = 0
    for y in range(52, 62):
        f0[y + 1, 30:45] = orig_f0[y, 30:45]
    # Seamlessly bridge the 1px trouser shin transition at y=52 from original y=52
    f0[52, 30:35] = orig_f0[52, 30:35]
    # Plant the front heel (x=31..33) cleanly down onto outsole row y=62 while keeping 1px arch notch at x=34
    sole_dark = np.array([0, 2, 15, 255], dtype=np.uint8)
    f0[62, 31:34] = sole_dark
    f0[62, 35:41] = np.where(f0[62, 35:41, 3:4] > 0, f0[62, 35:41], sole_dark)

    f1 = f0.copy()
    # Ultra-subtle cyber visor pulse on inner pixel without moving any body/head pixel
    f1[10, 34] = [6, 178, 212, 255] if f1[10, 34, 3] > 0 else f1[10, 34]
    f1[11, 34] = [22, 200, 228, 255] if f1[11, 34, 3] > 0 else f1[11, 34]

    sheet = np.zeros((64, 128, 4), dtype=np.uint8)
    sheet[:, 0:64, :] = f0
    sheet[:, 64:128, :] = f1

    out_path = os.path.join(crow_dir, "Sheets", "CROW_Idle.png")
    Image.fromarray(sheet, "RGBA").save(out_path)

    for idx, fr in enumerate((f0, f1)):
        ys, xs = np.where(fr[:, :, 3] > 0)
        print(f"CROW_Idle F{idx}: x[{xs.min()}..{xs.max()}] y[{ys.min()}..{ys.max()}]")
    print(f"Saved {out_path} (128x64, steady idle with 0px body bob)")


if __name__ == "__main__":
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    build_idle_sheet(crow_dir)
