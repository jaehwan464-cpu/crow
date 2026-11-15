import os
import numpy as np
from PIL import Image


def add_rounded_cap(canvas, y_rows, x_start, x_end, fill_col, outline_col, taper_end=True):
    """Draw a rounded pixel-art joint cap across y_rows."""
    for idx, y in enumerate(y_rows):
        if y < 0 or y >= 64:
            continue
        is_tip = taper_end and (idx == len(y_rows) - 1)
        xs = x_start + (1 if is_tip and (x_end - x_start) >= 4 else 0)
        xe = x_end - (1 if is_tip and (x_end - x_start) >= 4 else 0)
        for x in range(xs, xe + 1):
            if 0 <= x < 64:
                if x == xs or x == xe or is_tip:
                    canvas[y, x] = outline_col
                else:
                    canvas[y, x] = fill_col


def split_limbs(crow_dir):
    outline = np.array([1, 1, 13, 255], dtype=np.uint8)
    leg_dark = np.array([15, 17, 30, 255], dtype=np.uint8)
    leg_mid = np.array([31, 35, 46, 255], dtype=np.uint8)
    arm_dark = np.array([15, 17, 30, 255], dtype=np.uint8)
    arm_mid = np.array([33, 37, 49, 255], dtype=np.uint8)

    # 1. RightLeg.png -> RightThigh.png (y <= 47) + RightCalf.png (y >= 47), knee at y=47
    rleg = np.array(Image.open(os.path.join(crow_dir, "RightLeg.png")).convert("RGBA"))
    r_thigh = np.zeros_like(rleg)
    r_calf = np.zeros_like(rleg)

    r_thigh[:48, :] = rleg[:48, :]
    # 3px rounded lower knee cap on RightThigh (y=48, 49, 50; x=19..24)
    add_rounded_cap(r_thigh, [48, 49, 50], 19, 24, leg_dark, outline, taper_end=True)

    r_calf[47:, :] = rleg[47:, :]
    # 3px rounded upper knee cap on RightCalf (y=46, 45, 44; x=19..25)
    add_rounded_cap(r_calf, [46, 45, 44], 19, 25, leg_mid, outline, taper_end=True)

    Image.fromarray(r_thigh, "RGBA").save(os.path.join(crow_dir, "RightThigh.png"))
    Image.fromarray(r_calf, "RGBA").save(os.path.join(crow_dir, "RightCalf.png"))

    # 2. LeftLeg.png -> LeftThigh.png (y <= 47) + LeftCalf.png (y >= 47), knee at y=47
    lleg = np.array(Image.open(os.path.join(crow_dir, "LeftLeg.png")).convert("RGBA"))
    l_thigh = np.zeros_like(lleg)
    l_calf = np.zeros_like(lleg)

    l_thigh[:48, :] = lleg[:48, :]
    # 3px rounded lower knee cap on LeftThigh (y=48, 49, 50; x=30..34)
    add_rounded_cap(l_thigh, [48, 49, 50], 30, 34, leg_dark, outline, taper_end=True)

    l_calf[47:, :] = lleg[47:, :]
    # 3px rounded upper knee cap on LeftCalf (y=46, 45, 44; x=30..34)
    add_rounded_cap(l_calf, [46, 45, 44], 30, 34, leg_mid, outline, taper_end=True)

    Image.fromarray(l_thigh, "RGBA").save(os.path.join(crow_dir, "LeftThigh.png"))
    Image.fromarray(l_calf, "RGBA").save(os.path.join(crow_dir, "LeftCalf.png"))

    # 3. RightArm.png -> RightUpperArm.png (y <= 25) + RightForearm.png (y >= 25), elbow at y=25
    rarm = np.array(Image.open(os.path.join(crow_dir, "RightArm.png")).convert("RGBA"))
    r_upper = np.zeros_like(rarm)
    r_fore = np.zeros_like(rarm)

    r_upper[:26, :] = rarm[:26, :]
    # 2px rounded lower elbow cap on RightUpperArm (y=26, 27; x=17..21)
    add_rounded_cap(r_upper, [26, 27], 17, 21, arm_dark, outline, taper_end=True)

    r_fore[25:, :] = rarm[25:, :]
    # 2px rounded upper elbow cap on RightForearm (y=24, 23; x=17..21)
    add_rounded_cap(r_fore, [24, 23], 17, 21, arm_mid, outline, taper_end=True)

    Image.fromarray(r_upper, "RGBA").save(os.path.join(crow_dir, "RightUpperArm.png"))
    Image.fromarray(r_fore, "RGBA").save(os.path.join(crow_dir, "RightForearm.png"))

    # 4. LeftArm_Combat.png -> LeftUpperArm_Combat.png (y <= 27) + LeftForearm_Combat.png (y >= 27), elbow at y=27
    larm = np.array(Image.open(os.path.join(crow_dir, "LeftArm_Combat.png")).convert("RGBA"))
    l_upper = np.zeros_like(larm)
    l_fore = np.zeros_like(larm)

    l_upper[:28, :] = larm[:28, :]
    # 2px rounded lower elbow cap on LeftUpperArm_Combat (y=28, 29; x=36..41)
    add_rounded_cap(l_upper, [28, 29], 36, 41, arm_dark, outline, taper_end=True)

    l_fore[27:, :] = larm[27:, :]
    # 2px rounded upper elbow cap on LeftForearm_Combat (y=26, 25; x=36..40)
    add_rounded_cap(l_fore, [26, 25], 36, 40, arm_mid, outline, taper_end=True)

    Image.fromarray(l_upper, "RGBA").save(os.path.join(crow_dir, "LeftUpperArm_Combat.png"))
    Image.fromarray(l_fore, "RGBA").save(os.path.join(crow_dir, "LeftForearm_Combat.png"))

    for fn in [
        "RightThigh.png", "RightCalf.png",
        "LeftThigh.png", "LeftCalf.png",
        "RightUpperArm.png", "RightForearm.png",
        "LeftUpperArm_Combat.png", "LeftForearm_Combat.png",
    ]:
        arr = np.array(Image.open(os.path.join(crow_dir, fn)))
        cnt = int((arr[:, :, 3] > 0).sum())
        print(f"Saved {fn}: {cnt} opaque pixels")


def main():
    crow_dir = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Sprites", "CROW"))
    split_limbs(crow_dir)


if __name__ == "__main__":
    main()
