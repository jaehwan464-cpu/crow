import importlib
import os
import subprocess
import sys


def ensure_packages():
    for pkg, mod in [("pillow", "PIL"), ("numpy", "numpy")]:
        try:
            importlib.import_module(mod)
        except ImportError:
            subprocess.check_call([sys.executable, "-m", "pip", "install", pkg])


ensure_packages()

import numpy as np
from PIL import Image, ImageDraw


def create_left_arm_combat(torso_arr):
    """Extract LeftArm_Combat (left sleeve + cuff + grey-gloved left hand) from Torso_Katana."""
    h, w, _ = torso_arr.shape
    opaque = torso_arr[:, :, 3] > 0
    arm_mask = np.zeros((h, w), dtype=bool)

    # Left arm sleeve, cuff, and grey-gloved hand coordinates on the 64x64 canvas
    arm_ranges = {
        23: (37, 39),  # upper shoulder top/outline
        24: (37, 39),
        25: (37, 40),
        26: (37, 41),
        27: (37, 42),
        28: (37, 42),
        29: (37, 43),  # cuff edge
        30: (38, 44),  # cuff + wrist + top of glove
        31: (40, 44),  # top of fist/knuckles (x=38..39 is tsuba top)
        32: (40, 44),  # fist outline + hand
        33: (40, 45),  # gloved fingers + outline
        34: (41, 44),  # bottom gloved finger + outline
    }
    for y, (x0, x1) in arm_ranges.items():
        arm_mask[y, x0:x1] = True

    left_arm = np.zeros((h, w, 4), dtype=np.uint8)
    left_arm[arm_mask & opaque] = torso_arr[arm_mask & opaque]

    # Add a clean 1px dark outline along the inner upper-arm edge (x=36, y=25..28)
    # and bottom-left palm outline so the separated arm reads cleanly when rotated in combat.
    outline = np.array([1, 1, 13, 255], dtype=np.uint8)
    for y in range(25, 29):
        left_arm[y, 36] = outline
    left_arm[29, 37] = outline
    left_arm[30, 39] = outline
    left_arm[31, 40] = outline
    left_arm[32, 40] = outline
    left_arm[33, 40] = outline

    return left_arm


def create_torso_empty_scabbard(torso_arr):
    """
    Remove front katana hilt, tsuba, and left arm/hand from Torso_Katana,
    and naturally fill the covered suit jacket & tie/abdomen region.
    Keeps the back empty scabbard intact.
    """
    out = torso_arr.copy()
    h, w, _ = out.shape

    # 1. Remove everything belonging to left arm, tsuba, front hilt, and front scabbard overlap
    # Keep the clean torso up to x=36 (where x=36 is the right jacket outline)
    remove_mask = np.zeros((h, w), dtype=bool)
    remove_mask[22:, 37:] = True

    # Also remove the scabbard/tsuba protrusion on x=36 at y=33..35 (we'll redraw clean outline)
    # and clean up any leftover pixels at y=29..36 to the right of x=36
    out[remove_mask] = [0, 0, 0, 0]

    # 2. Restore / clean up the right jacket flank & outline (x=34..36, y=23..36)
    suit_outline = np.array([1, 1, 13, 255], dtype=np.uint8)
    suit_dark = np.array([15, 17, 30, 255], dtype=np.uint8)
    suit_mid = np.array([22, 26, 38, 255], dtype=np.uint8)
    suit_fold = np.array([10, 12, 22, 255], dtype=np.uint8)

    # Clean right jacket silhouette along x=35 (fill) and x=36 (1px dark outline)
    for y in range(23, 36):
        out[y, 36] = suit_outline
    out[36, 36] = np.array([0, 1, 6, 255], dtype=np.uint8)

    # Fill abdomen/jacket panel where tsuba/scabbard mouth overlapped (y=30..35, x=33..35)
    # Surroundings: x=31..32 is dark tie/abdomen, x=33..35 is right suit jacket panel
    out[30, 33] = np.array([15, 17, 30, 255], dtype=np.uint8)
    out[30, 34] = suit_mid
    out[30, 35] = suit_dark

    out[31, 33] = suit_fold
    out[31, 34] = suit_mid
    out[31, 35] = suit_dark

    out[32, 33] = suit_dark
    out[32, 34] = suit_mid
    out[32, 35] = suit_dark

    out[33, 33] = suit_dark
    out[33, 34] = suit_mid
    out[33, 35] = suit_dark

    out[34, 33] = suit_mid
    out[34, 34] = suit_dark
    out[34, 35] = suit_dark

    out[35, 34] = suit_fold
    out[35, 35] = suit_dark

    # Smooth the lower tie / belt transition at x=30..32, y=31..34 so abdomen looks natural
    # (y=30, x=30..31 has belt highlight 373d4d / 5a6579; y=31, x=30 is 7d8da6 buckle)
    out[32, 30] = np.array([14, 16, 29, 255], dtype=np.uint8)
    out[32, 31] = np.array([15, 17, 30, 255], dtype=np.uint8)
    out[32, 32] = np.array([14, 16, 29, 255], dtype=np.uint8)

    # Ensure top shoulder right edge (y=22..23, x=36..37) tapers cleanly
    out[22, 37] = np.array([0, 0, 0, 0], dtype=np.uint8)
    out[22, 36] = suit_outline

    return out


def create_katana_drawn():
    """
    Create a 16-bit pixel art drawn katana (~28px long, 1px dark outline,
    dark handle with cyan pommel accent, cyan tsuba guard, silver-white & cyan-edged blade)
    on a 64x64 transparent canvas.
    """
    canvas = np.zeros((64, 64, 4), dtype=np.uint8)

    def px(x, y, hex_col):
        r = int(hex_col[0:2], 16)
        g = int(hex_col[2:4], 16)
        b = int(hex_col[4:6], 16)
        canvas[y, x] = [r, g, b, 255]

    OL = "01010d"      # 1px dark outline matching CROW
    # Handle (Tsuka) palette matching existing hilt
    H_DARK = "181a24"
    H_MID = "262a36"
    H_HI = "465165"
    H_CYAN = "067a99"
    # Tsuba (Guard) cyan palette matching CROW visor/tsuba
    T_DARK = "06293c"
    T_MID = "0f7d9e"
    T_HI = "23f3ff"
    # Blade silver-white & cyan-teal edge palette
    B_WHITE = "eef5fa"
    B_SILV = "c3d5e3"
    B_TEAL = "4ab8cf"
    B_CYAN = "23f3ff"
    B_SHAD = "687b94"

    # Horizontal katana from x=18 to x=45 (28px total length), centered around y=31..32
    # 1. Pommel & Handle (x=18..24)
    px(18, 31, OL)
    px(18, 32, OL)
    for x in range(19, 25):
        px(x, 30, OL)
        px(x, 33, OL)

    # Pommel cyan point
    px(19, 31, H_CYAN)
    px(19, 32, T_DARK)
    # Tsuka-ito wrap pattern
    px(20, 31, H_MID)
    px(20, 32, H_DARK)
    px(21, 31, H_HI)
    px(21, 32, H_MID)
    px(22, 31, H_DARK)
    px(22, 32, H_MID)
    px(23, 31, H_MID)
    px(23, 32, H_HI)
    px(24, 31, H_DARK)
    px(24, 32, H_MID)

    # 2. Cyan Tsuba (x=25..27, y=28..35)
    px(25, 28, OL)
    px(26, 28, OL)
    px(25, 35, OL)
    px(26, 35, OL)

    px(24, 29, OL)
    px(24, 34, OL)
    px(27, 29, OL)
    px(27, 34, OL)

    px(25, 29, T_MID)
    px(26, 29, T_DARK)
    px(25, 30, T_HI)
    px(26, 30, T_MID)
    px(25, 31, T_HI)
    px(26, 31, T_MID)
    px(25, 32, T_MID)
    px(26, 32, T_DARK)
    px(25, 33, T_MID)
    px(26, 33, T_DARK)
    px(25, 34, T_DARK)
    px(26, 34, T_DARK)

    # 3. Blade (x=27..45): silver-white top/core + cyan-teal cutting edge + gentle 1px katana curve
    # Straight/slightly curved body x=27..38 (y=30..33)
    for x in range(27, 39):
        px(x, 30, OL)
        px(x, 33, OL)
        px(x, 31, B_WHITE if x % 4 != 0 else B_SILV)
        px(x, 32, B_TEAL if x < 37 else B_CYAN)

    # Habaki (blade collar at x=27..28)
    px(27, 31, B_SILV)
    px(27, 32, T_MID)
    px(28, 31, B_WHITE)
    px(28, 32, B_SHAD)

    # Gentle 1px upward curve toward tip (x=39..43, y=29..32)
    for x in range(39, 44):
        px(x, 29, OL)
        px(x, 32, OL)
        px(x, 30, B_WHITE)
        px(x, 31, B_CYAN if x >= 41 else B_TEAL)

    # Kissaki (sharp curved tip at x=44..45)
    px(44, 28, OL)
    px(44, 29, B_WHITE)
    px(44, 30, B_CYAN)
    px(44, 31, OL)
    px(45, 28, OL)
    px(45, 29, OL)
    px(45, 30, OL)

    return canvas


def make_combat_preview(parts):
    """Render the 3 combat parts side-by-side at 2x Nearest-Neighbor on a subtle checkerboard."""
    names = ["LeftArm_Combat.png", "Torso_EmptyScabbard.png", "Katana_Drawn.png"]
    scale = 2
    tile = 64 * scale  # 128
    header = 24
    w = tile * len(names)
    h = tile + header

    bg = np.zeros((h, w, 4), dtype=np.uint8)
    for y in range(h):
        for x in range(w):
            if y < header:
                bg[y, x] = [30, 34, 42, 255]
            else:
                cy = (y - header) // 8
                cx = x // 8
                if (cx + cy) % 2 == 0:
                    bg[y, x] = [52, 56, 66, 255]
                else:
                    bg[y, x] = [66, 71, 84, 255]

    canvas = Image.fromarray(bg, "RGBA")
    draw = ImageDraw.Draw(canvas)

    for idx, fname in enumerate(names):
        x_off = idx * tile
        part_img = Image.fromarray(parts[fname], "RGBA").resize((tile, tile), Image.NEAREST)
        canvas.alpha_composite(part_img, (x_off, header))
        label = fname.replace(".png", "")
        draw.text((x_off + 6, 5), label, fill=(220, 235, 255, 255))
        if idx > 0:
            draw.line([(x_off, 0), (x_off, h - 1)], fill=(110, 120, 140, 255), width=1)

    return canvas


def main():
    base_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    torso_path = os.path.join(base_dir, "Torso_Katana.png")
    if not os.path.exists(torso_path):
        raise FileNotFoundError(f"Torso_Katana.png not found: {torso_path}")

    torso_arr = np.array(Image.open(torso_path).convert("RGBA"))

    left_arm = create_left_arm_combat(torso_arr)
    torso_empty = create_torso_empty_scabbard(torso_arr)
    katana_drawn = create_katana_drawn()

    outputs = {
        "LeftArm_Combat.png": left_arm,
        "Torso_EmptyScabbard.png": torso_empty,
        "Katana_Drawn.png": katana_drawn,
    }

    for fname, arr in outputs.items():
        out_path = os.path.join(base_dir, fname)
        Image.fromarray(arr, "RGBA").save(out_path)
        non_empty = int((arr[:, :, 3] > 0).sum())
        print(f"Saved: {out_path} ({non_empty} opaque pixels)")

    preview = make_combat_preview(outputs)
    preview_path = os.path.join(base_dir, "preview_combat_parts.png")
    preview.save(preview_path)
    print(f"Saved: {preview_path}")


if __name__ == "__main__":
    main()
