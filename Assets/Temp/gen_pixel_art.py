import os
import math
import numpy as np
from PIL import Image, ImageDraw

OUT_DIR = r"G:\project_crow\crow\Assets\Sprites\Environment"
os.makedirs(OUT_DIR, exist_ok=True)

BAYER4 = np.array([
    [0,  8,  2, 10],
    [12, 4, 14,  6],
    [3, 11,  1,  9],
    [15, 7, 13,  5]
], dtype=np.float32) / 16.0 - 0.5


def make_canvas(w, h, color=(0, 0, 0, 0)):
    arr = np.zeros((h, w, 4), dtype=np.uint8)
    arr[:, :] = color
    return arr


def hash2d(h, w, seed=1, scale=1):
    rng = np.random.default_rng(seed)
    gh = max(2, h // scale + 2)
    gw = max(2, w // scale + 2)
    grid = rng.random((gh, gw), dtype=np.float32)
    ys = np.linspace(0, gh - 1.001, h)
    xs = np.linspace(0, gw - 1.001, w)
    yi = ys.astype(np.int32)
    xi = xs.astype(np.int32)
    yf = (ys - yi)[:, None]
    xf = (xs - xi)[None, :]
    v00 = grid[yi[:, None], xi[None, :]]
    v10 = grid[yi[:, None], xi[None, :] + 1]
    v01 = grid[yi[:, None] + 1, xi[None, :]]
    v11 = grid[yi[:, None] + 1, xi[None, :] + 1]
    return (v00 * (1 - xf) * (1 - yf) + v10 * xf * (1 - yf) +
            v01 * (1 - xf) * yf + v11 * xf * yf)


def bayer_tile(h, w):
    return np.tile(BAYER4, (h // 4 + 1, w // 4 + 1))[:h, :w]


def clamp_u8(arr):
    return np.clip(np.rint(arr), 0, 255).astype(np.uint8)


def add_pixel_outline(arr, outline_rgba=(22, 18, 16, 255)):
    h, w, _ = arr.shape
    a = arr[:, :, 3] > 20
    up = np.zeros_like(a); up[1:] = a[:-1]
    dn = np.zeros_like(a); dn[:-1] = a[1:]
    lf = np.zeros_like(a); lf[:, 1:] = a[:, :-1]
    rt = np.zeros_like(a); rt[:, :-1] = a[:, 1:]
    edge = (~a) & (up | dn | lf | rt)
    arr[edge] = outline_rgba
    return arr


def shade_rect_bevel(arr, x0, y0, x1, y1, base_rgb, top_boost=1.22, bot_dim=0.72, noise_amp=14, seed=1):
    x0, y0 = max(0, int(x0)), max(0, int(y0))
    x1, y1 = min(arr.shape[1], int(x1)), min(arr.shape[0], int(y1))
    if x1 <= x0 or y1 <= y0:
        return
    rh, rw = y1 - y0, x1 - x0
    n = (hash2d(rh, rw, seed=seed, scale=4) - 0.5) * noise_amp
    b = bayer_tile(rh, rw) * 10.0
    rgb = np.zeros((rh, rw, 3), dtype=np.float32)
    rgb[:, :] = np.array(base_rgb, dtype=np.float32)
    rgb += (n + b)[:, :, None]
    # Top sunlight & bottom shadow
    rgb[:2, :] *= top_boost
    rgb[-2:, :] *= bot_dim
    rgb[:, :2] *= 1.08
    rgb[:, -2:] *= 0.84
    arr[y0:y1, x0:x1, :3] = clamp_u8(rgb)
    arr[y0:y1, x0:x1, 3] = 255


def save_np(arr, name):
    Image.fromarray(arr, mode="RGBA").save(os.path.join(OUT_DIR, name))


# ==============================================================================
# 1. SLUM DESERT SKY & PARALLAX LAYERS (PPU=32 -> 512px = 16m, 640px = 20m)
# ==============================================================================
def gen_slum_sky():
    # 64x448 = 2m x 14m at 32 PPU (taller than 10m camera height -> ZERO vertical repeat!)
    w, h = 64, 448
    arr = make_canvas(w, h, (0, 0, 0, 255))
    palette = np.array([
        [88,  150, 198],
        [108, 166, 208],
        [132, 182, 214],
        [160, 198, 212],
        [188, 208, 202],
        [214, 212, 186],
        [232, 206, 162],
        [240, 190, 134],
        [232, 170, 114],
    ], dtype=np.float32)
    y_norm = np.linspace(0.0, len(palette) - 1.001, h)[:, None]
    b = bayer_tile(h, w) * 0.72
    idx = np.clip(np.floor(y_norm + b), 0, len(palette) - 1).astype(np.int32)
    arr[:, :, :3] = palette[idx]
    save_np(arr, "Slum_SkyGradient.png")

    # Separate standalone non-tiled Desert Sun sprite (128x128 = 4m x 4m at 32 PPU)
    sun = make_canvas(128, 128)
    yy, xx = np.mgrid[0:128, 0:128]
    dist = np.sqrt((xx - 64) ** 2 + (yy - 64) ** 2)
    sun[dist < 56, :4] = [255, 240, 198, 42]
    sun[dist < 40, :4] = [255, 246, 212, 90]
    sun[dist < 26, :4] = [255, 250, 224, 175]
    sun[dist < 17, :4] = [255, 253, 238, 255]
    save_np(sun, "Slum_Sun.png")


def gen_slum_far_mesas():
    w, h = 640, 192
    arr = make_canvas(w, h)
    # Seamless mesa height profile using periodic sines + plateau clamping
    xs = np.linspace(0, 2 * math.pi, w, endpoint=False)
    ridge = (
        92
        - 28 * np.clip(np.sin(xs * 2.0 + 0.3) * 1.4, -0.7, 0.9)
        - 16 * np.clip(np.cos(xs * 5.0 - 0.8) * 1.5, -0.8, 0.8)
        - 8 * np.sin(xs * 9.0)
    )
    n_strata = hash2d(h, w, seed=22, scale=6)
    n_rock = hash2d(h, w, seed=23, scale=3)

    # Distant industrial factory silhouette behind mesa gap around x=430..570
    for x in range(440, 565):
        top_y = 66 if 465 <= x <= 540 else 84
        for sx in (455, 488, 524, 548):
            if sx <= x <= sx + 10:
                top_y = 26
        for y in range(top_y, h):
            # Subtle haze fade
            col = np.array([154, 134, 118], dtype=np.float32) + (n_rock[y, x] - 0.5) * 10
            if (x - 440) % 16 < 2:
                col *= 0.88
            arr[y, x, :3] = clamp_u8(col)
            arr[y, x, 3] = 215

    for x in range(w):
        top = int(ridge[x])
        for y in range(top, h):
            depth = y - top
            # Rock strata banding
            band = math.sin(y * 0.22 + n_strata[y, x] * 2.5)
            base = np.array([186, 138, 94], dtype=np.float32)
            if depth < 4:
                base = np.array([218, 174, 124], dtype=np.float32)  # Sunlit mesa cap
            elif band > 0.35:
                base = np.array([162, 114, 76], dtype=np.float32)
            elif band < -0.4:
                base = np.array([200, 152, 106], dtype=np.float32)
            # Atmospheric fade near bottom
            fade = min(1.0, max(0.0, (y - 125) / 67.0)) * 0.25
            col = base * (1.0 - fade) + np.array([218, 186, 146]) * fade
            col += (n_rock[y, x] - 0.5) * 14
            arr[y, x, :3] = clamp_u8(col)
            arr[y, x, 3] = 255
    save_np(arr, "Slum_DistantMesas.png")


def gen_slum_mid_dunes():
    w, h = 640, 112
    arr = make_canvas(w, h)
    xs = np.linspace(0, 2 * math.pi, w, endpoint=False)
    ridge = 48 - 14 * np.sin(xs * 3.0 + 1.1) - 8 * np.cos(xs * 7.0)
    n = hash2d(h, w, seed=31, scale=4)
    b = bayer_tile(h, w)
    for x in range(w):
        top = int(ridge[x])
        for y in range(top, h):
            d = y - top
            if d < 3:
                col = np.array([212, 166, 112], dtype=np.float32)
            else:
                t = min(1.0, d / 40.0)
                col = np.array([178, 128, 78]) * (1 - t) + np.array([142, 98, 58]) * t
            col += (n[y, x] - 0.5) * 14 + b[y, x] * 6
            arr[y, x, :3] = clamp_u8(col)
            arr[y, x, 3] = 255
    # Ruined telegraph poles in midground
    for px in (95, 290, 485):
        py_base = int(ridge[px]) + 8
        arr[max(4, py_base - 44):py_base, px:px + 3, :3] = [92, 66, 46]
        arr[max(4, py_base - 44):py_base, px:px + 3, 3] = 255
        arr[max(4, py_base - 40):max(6, py_base - 38), px - 7:px + 10, :3] = [92, 66, 46]
        arr[max(4, py_base - 40):max(6, py_base - 38), px - 7:px + 10, 3] = 255
    save_np(arr, "Slum_MidDunes.png")


# ==============================================================================
# 2. SEAMLESS GROUND SURFACES + DEEP FILLS (32 PPU, NO VERTICAL SEAM BUG!)
# ==============================================================================
def gen_ground_pair(prefix, top_hl, top_mid, earth_a, earth_b, stone_col, accent_stripe=None, seed=50):
    # Surface strip: 128x32 (4m wide x 1m tall) -> ONLY tiled horizontally!
    w, h = 128, 32
    surf = make_canvas(w, h, (0, 0, 0, 255))
    n1 = hash2d(h, w, seed=seed, scale=4)
    n2 = hash2d(h, w, seed=seed + 1, scale=2)
    b = bayer_tile(h, w)
    for y in range(h):
        for x in range(w):
            if y == 0:
                col = np.array([28, 22, 18], dtype=np.float32)
            elif y <= 4:
                col = np.array(top_hl, dtype=np.float32) + (n2[y, x] - 0.5) * 18
            elif y <= 10:
                col = np.array(top_mid, dtype=np.float32) + (n1[y, x] - 0.5) * 20 + b[y, x] * 8
            else:
                t = (y - 10) / 21.0
                col = np.array(earth_a) * (1 - t) + np.array(earth_b) * t + (n1[y, x] - 0.5) * 22 + b[y, x] * 10
            if accent_stripe and 6 <= y <= 9 and ((x // 8) % 2 == 0):
                col = np.array(accent_stripe, dtype=np.float32)
            elif n2[y, x] > 0.78 and y > 4:
                col = np.array(stone_col, dtype=np.float32)
            surf[y, x, :3] = clamp_u8(col)
    save_np(surf, f"{prefix}_GroundSurface.png")

    # Deep fill: 128x128 (4m x 4m) seamless in X and Y, NO dark horizontal edge!
    fw, fh = 128, 128
    fill = make_canvas(fw, fh, (0, 0, 0, 255))
    nf1 = hash2d(fh, fw, seed=seed + 5, scale=8)
    nf2 = hash2d(fh, fw, seed=seed + 6, scale=3)
    bf = bayer_tile(fh, fw)
    t_mix = np.clip(nf1 + bf * 0.25, 0, 1)
    rgb = np.array(earth_a)[None, None, :] * (1 - t_mix[:, :, None]) + np.array(earth_b)[None, None, :] * t_mix[:, :, None]
    rgb += (nf2[:, :, None] - 0.5) * 18
    stones = nf2 > 0.84
    rgb[stones] = np.array(stone_col)
    fill[:, :, :3] = clamp_u8(rgb)
    save_np(fill, f"{prefix}_GroundFill.png")


# ==============================================================================
# 3. ONE-WAY PLATFORMS (128x24 = 4m x 0.75m, 32 PPU)
# ==============================================================================
def gen_platforms():
    # Slum Corrugated Tin Roof
    arr = make_canvas(128, 24)
    shade_rect_bevel(arr, 0, 1, 128, 14, (132, 76, 48), top_boost=1.28, bot_dim=0.68, noise_amp=16, seed=71)
    for x in range(2, 128, 6):
        arr[2:13, x:x + 2, :3] = clamp_u8(arr[2:13, x:x + 2, :3].astype(np.float32) * 0.72)
        arr[2:13, x + 2:x + 3, :3] = clamp_u8(arr[2:13, x + 2:x + 3, :3].astype(np.float32) * 1.18)
    # Wooden purlin beam & dark shadow lip underneath
    shade_rect_bevel(arr, 2, 14, 126, 20, (78, 52, 34), top_boost=0.85, bot_dim=0.65, noise_amp=10, seed=72)
    arr[0:1, :, :4] = [32, 22, 16, 255]
    arr[20:22, 4:124, :4] = [24, 18, 14, 140]
    save_np(arr, "Slum_RoofPlatform.png")

    # Factory Catwalk (Steel Grate + Yellow Hazard Edge)
    arr = make_canvas(128, 24)
    shade_rect_bevel(arr, 0, 1, 128, 12, (74, 82, 94), top_boost=1.25, bot_dim=0.70, noise_amp=12, seed=73)
    for x in range(0, 128, 8):
        arr[1:4, x:x + 4, :4] = [226, 172, 34, 255]
        arr[1:4, x + 4:x + 8, :4] = [34, 38, 44, 255]
        arr[6:10, x + 2:x + 6, :4] = [28, 32, 38, 255]
    shade_rect_bevel(arr, 0, 12, 128, 18, (46, 52, 60), top_boost=0.9, bot_dim=0.65, noise_amp=8, seed=74)
    arr[0, :, :4] = [20, 22, 26, 255]
    save_np(arr, "Factory_CatwalkPlatform.png")

    # Military Catwalk (Armored Dark Steel + Red Trim)
    arr = make_canvas(128, 24)
    shade_rect_bevel(arr, 0, 1, 128, 12, (58, 68, 66), top_boost=1.25, bot_dim=0.70, noise_amp=10, seed=75)
    arr[1:4, :, :4] = [182, 44, 40, 255]
    for x in range(4, 124, 16):
        arr[6:10, x:x + 8, :4] = [32, 38, 40, 255]
    shade_rect_bevel(arr, 0, 12, 128, 18, (34, 40, 44), top_boost=0.9, bot_dim=0.65, noise_amp=6, seed=76)
    arr[0, :, :4] = [16, 18, 22, 255]
    save_np(arr, "Military_CatwalkPlatform.png")


# ==============================================================================
# 4. SLUM BUILDINGS & PROPS (32 PPU!)
# ==============================================================================
def gen_slum_props():
    # Checkpoint Booth (192x144 = 6m x 4.5m)
    arr = make_canvas(192, 144)
    # Concrete base plinth
    shade_rect_bevel(arr, 14, 124, 178, 143, (112, 102, 88), noise_amp=14, seed=101)
    # Main booth weathered stucco walls
    shade_rect_bevel(arr, 20, 42, 172, 125, (162, 134, 98), noise_amp=18, seed=102)
    # Slanted corrugated roof overhang
    for x in range(8, 184):
        ry = int(26 - (x - 8) * 0.04)
        shade_rect_bevel(arr, x, ry, x + 1, ry + 14, (132, 74, 48) if (x // 5) % 2 == 0 else (106, 56, 36), noise_amp=8, seed=103)
    # Deep roof shadow
    arr[38:46, 20:172, :3] = clamp_u8(arr[38:46, 20:172, :3].astype(np.float32) * 0.55)
    # Guard window opening + rolled metal shutter + counter
    shade_rect_bevel(arr, 34, 54, 114, 92, (28, 24, 22), noise_amp=6, seed=104)
    shade_rect_bevel(arr, 36, 56, 112, 68, (88, 92, 96), noise_amp=8, seed=105)  # Half-open shutter
    shade_rect_bevel(arr, 30, 90, 118, 98, (96, 68, 44), noise_amp=10, seed=106)
    # Side armored door with rivet grid
    shade_rect_bevel(arr, 128, 56, 162, 124, (84, 78, 72), noise_amp=10, seed=107)
    arr[86:92, 132:136, :4] = [212, 168, 56, 255]  # Handle
    # Hazard stripe band at lower wall
    for x in range(22, 124, 10):
        arr[112:122, x:x + 5, :4] = [222, 166, 38, 255]
        arr[112:122, x + 5:x + 10, :4] = [36, 32, 28, 255]
    # Sandbags piled in front (flat stitched sack silhouettes, not plain balls)
    for sx, sy in [(20, 127), (44, 127), (68, 127), (32, 118), (56, 118)]:
        shade_rect_bevel(arr, sx, sy, sx + 22, sy + 13, (152, 124, 86), top_boost=1.18, bot_dim=0.72, noise_amp=14, seed=sx + sy)
        arr[sy + 6:sy + 8, sx + 2:sx + 20, :3] = clamp_u8(arr[sy + 6:sy + 8, sx + 2:sx + 20, :3] * 0.80)
    add_pixel_outline(arr)
    save_np(arr, "Slum_CheckpointBooth.png")

    # Barricade (128x64 = 4m x 2m)
    arr = make_canvas(128, 64)
    img = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(img)
    for lx1, lx2 in [(16, 6), (22, 34), (104, 92), (110, 122)]:
        dr.line((lx1, 16, lx2, 61), fill=(76, 56, 40, 255), width=5)
    arr = np.array(img)
    shade_rect_bevel(arr, 6, 14, 122, 30, (44, 38, 32), noise_amp=8, seed=110)
    for x in range(10, 116, 14):
        arr[16:28, x:x + 7, :4] = [226, 168, 38, 255]
    # Stitched rectangular sandbag wall
    for sx, sy in [(12, 50), (36, 50), (60, 50), (84, 50), (24, 40), (48, 40), (72, 40)]:
        shade_rect_bevel(arr, sx, sy, sx + 22, sy + 12, (148, 120, 84), top_boost=1.16, bot_dim=0.72, noise_amp=14, seed=sx + sy)
        arr[sy + 5:sy + 7, sx + 2:sx + 20, :3] = clamp_u8(arr[sy + 5:sy + 7, sx + 2:sx + 20, :3] * 0.82)
    add_pixel_outline(arr)
    save_np(arr, "Slum_Barricade.png")

    # Empty Shack A (224x144 = 7m x 4.5m) - Ruined hollow empty house
    arr = make_canvas(224, 144)
    shade_rect_bevel(arr, 18, 40, 206, 143, (132, 98, 66), noise_amp=22, seed=120)
    for x in range(24, 204, 14):
        arr[42:142, x:x + 2, :3] = clamp_u8(arr[42:142, x:x + 2, :3].astype(np.float32) * 0.72)
    # Broken corrugated roof with large gaps
    shade_rect_bevel(arr, 8, 24, 72, 41, (108, 62, 40), noise_amp=14, seed=121)
    shade_rect_bevel(arr, 110, 26, 164, 41, (108, 62, 40), noise_amp=14, seed=122)
    shade_rect_bevel(arr, 180, 28, 218, 41, (108, 62, 40), noise_amp=14, seed=123)
    # Empty dark doorway & broken window revealing interior
    shade_rect_bevel(arr, 40, 72, 86, 143, (22, 17, 14), noise_amp=4, seed=124)
    shade_rect_bevel(arr, 122, 62, 182, 104, (22, 17, 14), noise_amp=4, seed=125)
    # Angled wooden board across window
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.line((116, 70, 188, 96), fill=(118, 82, 50, 255), width=6)
    dr.line((116, 98, 176, 66), fill=(96, 66, 40, 255), width=5)
    arr = np.array(im)
    # Sand drift piled against base
    for x in range(10, 214):
        sh = int(10 * math.sin(x * 0.05) ** 2 + 6)
        arr[144 - sh:144, x, :4] = [184, 142, 92, 255]
    add_pixel_outline(arr)
    save_np(arr, "Slum_EmptyShack_A.png")

    # Empty Shack B (192x128 = 6m x 4m)
    arr = make_canvas(192, 128)
    shade_rect_bevel(arr, 14, 44, 174, 127, (146, 112, 76), noise_amp=20, seed=128)
    shade_rect_bevel(arr, 6, 30, 148, 45, (112, 68, 44), noise_amp=12, seed=129)
    shade_rect_bevel(arr, 36, 66, 82, 127, (20, 16, 14), noise_amp=4, seed=130)
    shade_rect_bevel(arr, 108, 60, 152, 94, (20, 16, 14), noise_amp=4, seed=131)
    add_pixel_outline(arr)
    save_np(arr, "Slum_EmptyShack_B.png")

    # Two-Story Slum Building A (256x224 = 8m x 7m)
    arr = make_canvas(256, 224)
    # 1F & 2F walls
    shade_rect_bevel(arr, 12, 112, 244, 223, (146, 112, 78), noise_amp=20, seed=140)
    shade_rect_bevel(arr, 18, 28, 238, 114, (132, 96, 66), noise_amp=20, seed=141)
    # Corrugated roof + rooftop water tank + rusty AC unit
    shade_rect_bevel(arr, 8, 18, 248, 31, (108, 62, 42), noise_amp=12, seed=142)
    shade_rect_bevel(arr, 186, 2, 224, 20, (82, 94, 98), noise_amp=10, seed=143)
    arr[12:18, 192:218, :4] = [44, 48, 52, 255]
    # Striped orange/terracotta awning between 1F and 2F + deep shadow underneath!
    for x in range(6, 250):
        col = (182, 84, 42) if ((x // 10) % 2 == 0) else (218, 166, 108)
        shade_rect_bevel(arr, x, 106, x + 1, 122, col, noise_amp=6, seed=144)
    arr[122:136, 12:244, :3] = clamp_u8(arr[122:136, 12:244, :3].astype(np.float32) * 0.45)
    # 2F Windows with shutters & AC box
    for wx in (36, 98, 162):
        shade_rect_bevel(arr, wx, 46, wx + 36, 86, (26, 22, 20), noise_amp=4, seed=145)
        shade_rect_bevel(arr, wx - 4, 42, wx + 40, 48, (86, 60, 42), noise_amp=6, seed=146)
        arr[64:68, wx:wx + 36, :4] = [74, 52, 36, 255]
    shade_rect_bevel(arr, 206, 56, 234, 82, (118, 114, 106), noise_amp=10, seed=147)
    # 1F Shop shutter & doorway
    shade_rect_bevel(arr, 32, 144, 94, 223, (22, 18, 15), noise_amp=4, seed=148)
    shade_rect_bevel(arr, 116, 146, 224, 208, (76, 80, 84), noise_amp=10, seed=149)
    for ry in range(152, 206, 6):
        arr[ry:ry + 2, 118:222, :3] = [44, 46, 50]
    add_pixel_outline(arr)
    save_np(arr, "Slum_TwoStoryBuilding_A.png")

    # Two-Story Slum Building B (256x224 = 8m x 7m)
    arr = make_canvas(256, 224)
    shade_rect_bevel(arr, 16, 110, 240, 223, (128, 96, 68), noise_amp=20, seed=150)
    shade_rect_bevel(arr, 24, 34, 232, 112, (114, 82, 58), noise_amp=18, seed=151)
    shade_rect_bevel(arr, 16, 22, 240, 35, (92, 58, 40), noise_amp=12, seed=152)
    # Faded vertical sign + horizontal metal sign
    shade_rect_bevel(arr, 34, 100, 222, 124, (58, 76, 74), noise_amp=8, seed=153)
    for sx in range(48, 210, 18):
        arr[107:117, sx:sx + 10, :4] = [218, 186, 126, 255]
    for wx in (44, 148):
        shade_rect_bevel(arr, wx, 48, wx + 46, 86, (24, 20, 18), noise_amp=4, seed=154)
        arr[48:86, wx + 22:wx + 25, :4] = [68, 50, 36, 255]
    shade_rect_bevel(arr, 94, 146, 164, 223, (22, 18, 15), noise_amp=4, seed=155)
    # External pipe running down left side
    shade_rect_bevel(arr, 18, 36, 26, 220, (86, 88, 92), noise_amp=8, seed=156)
    add_pixel_outline(arr)
    save_np(arr, "Slum_TwoStoryBuilding_B.png")

    # Power Pole (64x208 = 2m x 6.5m)
    arr = make_canvas(64, 208)
    shade_rect_bevel(arr, 27, 8, 37, 207, (96, 66, 42), noise_amp=14, seed=160)
    shade_rect_bevel(arr, 6, 20, 58, 27, (112, 76, 48), noise_amp=10, seed=161)
    shade_rect_bevel(arr, 12, 46, 52, 52, (112, 76, 48), noise_amp=10, seed=162)
    shade_rect_bevel(arr, 20, 62, 36, 88, (76, 84, 88), noise_amp=8, seed=163)  # Transformer
    for ix in (10, 52, 16, 46):
        arr[16:21, ix:ix + 3, :4] = [178, 204, 208, 255]
    add_pixel_outline(arr)
    save_np(arr, "Slum_PowerPole.png")

    # Rusted Car Wreck (160x72 = 5m x 2.25m)
    arr = make_canvas(160, 72)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.polygon([(10, 60), (16, 32), (46, 30), (62, 10), (114, 10), (132, 30), (152, 34), (152, 60)], fill=(134, 72, 44, 255))
    dr.polygon([(66, 15), (86, 15), (86, 30), (50, 30)], fill=(28, 24, 24, 255))
    dr.polygon([(92, 15), (112, 15), (126, 30), (92, 30)], fill=(28, 24, 24, 255))
    dr.ellipse((24, 44, 52, 70), fill=(32, 28, 26, 255))
    dr.ellipse((32, 52, 44, 62), fill=(84, 80, 76, 255))
    dr.ellipse((106, 44, 134, 70), fill=(32, 28, 26, 255))
    dr.ellipse((114, 52, 126, 62), fill=(84, 80, 76, 255))
    arr = np.array(im)
    n = hash2d(72, 160, seed=170, scale=3)
    rust_mask = (arr[:, :, 3] > 200) & (arr[:, :, 0] > 100) & (n > 0.65)
    arr[rust_mask, :3] = clamp_u8(arr[rust_mask, :3] * 0.72)
    add_pixel_outline(arr)
    save_np(arr, "Slum_RustedCar.png")

    # Factory Entrance Gate (288x256 = 9m x 8m)
    arr = make_canvas(288, 256)
    shade_rect_bevel(arr, 12, 32, 276, 255, (76, 74, 70), noise_amp=16, seed=180)
    shade_rect_bevel(arr, 34, 0, 62, 36, (54, 52, 50), noise_amp=10, seed=181)
    shade_rect_bevel(arr, 226, 0, 254, 36, (54, 52, 50), noise_amp=10, seed=182)
    shade_rect_bevel(arr, 30, 88, 258, 114, (36, 34, 32), noise_amp=8, seed=183)
    for x in range(36, 250, 16):
        arr[92:110, x:x + 8, :4] = [228, 170, 36, 255]
    shade_rect_bevel(arr, 54, 114, 234, 255, (14, 16, 20), noise_amp=4, seed=184)
    shade_rect_bevel(arr, 68, 126, 220, 255, (8, 10, 14), noise_amp=2, seed=185)
    add_pixel_outline(arr)
    save_np(arr, "Slum_FactoryEntranceGate.png")


# ==============================================================================
# 5. FACTORY, MILITARY & BOSS HANGAR HIGH-CRAFT 32-PPU ASSETS
# ==============================================================================
def gen_factory_and_boss_assets():
    # Factory Wall Backdrop (256x256 = 8m x 8m seamless steel trusses + frosted windows)
    arr = make_canvas(256, 256, (32, 36, 42, 255))
    shade_rect_bevel(arr, 0, 0, 256, 256, (34, 39, 46), top_boost=1.0, bot_dim=1.0, noise_amp=10, seed=200)
    for x in (0, 124, 244):
        shade_rect_bevel(arr, x, 0, x + 12, 256, (24, 28, 34), noise_amp=6, seed=201)
    for y in (0, 122, 244):
        shade_rect_bevel(arr, 0, y, 256, y + 12, (26, 30, 36), noise_amp=6, seed=202)
    for wx in (26, 150):
        shade_rect_bevel(arr, wx, 24, wx + 80, 96, (56, 70, 82), noise_amp=8, seed=203)
        arr[28:92, wx + 38:wx + 42, :4] = [24, 28, 34, 255]
        arr[58:62, wx:wx + 80, :4] = [24, 28, 34, 255]
    save_np(arr, "Factory_WallBackdrop.png")

    # Military Wall Backdrop (256x256 = 8m x 8m)
    arr = make_canvas(256, 256, (22, 27, 32, 255))
    shade_rect_bevel(arr, 0, 0, 256, 256, (24, 30, 36), top_boost=1.0, bot_dim=1.0, noise_amp=8, seed=205)
    for x in (0, 124):
        shade_rect_bevel(arr, x, 0, x + 14, 256, (18, 22, 28), noise_amp=5, seed=206)
    for y in (0, 124):
        shade_rect_bevel(arr, 0, y, 256, y + 12, (32, 38, 44), noise_amp=5, seed=207)
        arr[y + 5:y + 7, :, :4] = [144, 38, 36, 255]
    save_np(arr, "Military_WallBackdrop.png")

    # Car Chassis on Assembly Lift (192x96 = 6m x 3m) - Detailed automotive frame + suspension + lift
    arr = make_canvas(192, 96)
    shade_rect_bevel(arr, 14, 76, 178, 94, (54, 58, 66), noise_amp=10, seed=210)
    for hx in range(20, 172, 16):
        arr[82:88, hx:hx + 8, :4] = [220, 162, 28, 255]
    shade_rect_bevel(arr, 32, 58, 46, 76, (218, 156, 28), noise_amp=8, seed=211)
    shade_rect_bevel(arr, 146, 58, 160, 76, (218, 156, 28), noise_amp=8, seed=212)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.polygon([(12, 58), (22, 32), (56, 30), (74, 10), (132, 10), (154, 30), (180, 34), (180, 58)], fill=(116, 128, 142, 255))
    dr.polygon([(78, 15), (102, 15), (102, 30), (62, 30)], fill=(26, 30, 36, 255))
    dr.polygon([(108, 15), (128, 15), (146, 30), (108, 30)], fill=(26, 30, 36, 255))
    # Wheel well cutouts & suspension struts
    dr.ellipse((24, 42, 54, 66), fill=(26, 28, 34, 255))
    dr.ellipse((134, 42, 164, 66), fill=(26, 28, 34, 255))
    dr.rectangle((36, 46, 42, 62), fill=(182, 134, 36, 255))
    dr.rectangle((146, 46, 152, 62), fill=(182, 134, 36, 255))
    arr = np.array(im)
    # Metallic specular & door/hood panel seams
    n_car = hash2d(96, 192, seed=213, scale=3)
    body_mask = (arr[:, :, 3] > 200) & (arr[:, :, 0] > 95) & (arr[:, :, 0] < 140)
    arr[body_mask, :3] = clamp_u8(arr[body_mask, :3] + (n_car[body_mask, None] - 0.5) * 20)
    arr[10:34, 12:180, :3] = np.where(body_mask[10:34, 12:180, None], clamp_u8(arr[10:34, 12:180, :3] * 1.15), arr[10:34, 12:180, :3])
    arr[32:58, 74:76, :3] = [56, 62, 70]
    arr[32:58, 104:106, :3] = [56, 62, 70]
    arr[32:58, 134:136, :3] = [56, 62, 70]
    arr[38:41, 20:176, :3] = [82, 92, 104]
    add_pixel_outline(arr)
    save_np(arr, "Factory_CarChassis.png")

    # Overhead Crane (192x112 = 6m x 3.5m)
    arr = make_canvas(192, 112)
    shade_rect_bevel(arr, 8, 2, 184, 24, (224, 162, 28), noise_amp=10, seed=215)
    shade_rect_bevel(arr, 86, 24, 106, 74, (64, 68, 76), noise_amp=8, seed=216)
    shade_rect_bevel(arr, 46, 74, 146, 90, (202, 142, 24), noise_amp=8, seed=217)
    add_pixel_outline(arr)
    save_np(arr, "Factory_OverheadCrane.png")

    # Mechanic Workbench + Pegboard + Welding Tanks (128x80 = 4m x 2.5m)
    arr = make_canvas(128, 80)
    shade_rect_bevel(arr, 10, 6, 90, 34, (44, 48, 56), noise_amp=6, seed=219)  # Tool pegboard
    for tx in range(18, 84, 12):
        arr[12:26, tx:tx + 3, :4] = [156, 166, 178, 255]
    shade_rect_bevel(arr, 8, 34, 92, 79, (64, 70, 80), noise_amp=10, seed=220)
    for dy in (44, 56, 68):
        shade_rect_bevel(arr, 14, dy, 54, dy + 8, (148, 46, 38), noise_amp=6, seed=220 + dy)
    shade_rect_bevel(arr, 6, 30, 94, 38, (176, 52, 42), noise_amp=8, seed=221)
    shade_rect_bevel(arr, 98, 14, 112, 79, (184, 72, 34), noise_amp=8, seed=222)
    shade_rect_bevel(arr, 114, 22, 124, 79, (46, 118, 164), noise_amp=8, seed=223)
    arr[10:15, 102:108, :4] = [212, 188, 92, 255]
    arr[18:23, 116:122, :4] = [212, 188, 92, 255]
    add_pixel_outline(arr)
    save_np(arr, "Factory_Workbench.png")

    # Military Weapon Crate (128x72 = 4m x 2.25m)
    arr = make_canvas(128, 72)
    shade_rect_bevel(arr, 8, 24, 120, 71, (56, 72, 46), noise_amp=12, seed=225)
    shade_rect_bevel(arr, 14, 28, 114, 38, (42, 54, 34), noise_amp=8, seed=226)
    shade_rect_bevel(arr, 44, 44, 84, 56, (192, 160, 56), noise_amp=6, seed=227)
    add_pixel_outline(arr)
    save_np(arr, "Military_WeaponCrate.png")

    # Military Beacon (32x48 = 1m x 1.5m)
    arr = make_canvas(32, 48)
    shade_rect_bevel(arr, 8, 28, 24, 46, (52, 58, 64), noise_amp=6, seed=228)
    shade_rect_bevel(arr, 8, 8, 24, 28, (232, 48, 42), noise_amp=6, seed=229)
    arr[12:18, 12:18, :4] = [255, 192, 172, 255]
    add_pixel_outline(arr)
    save_np(arr, "Military_BeaconLight.png")

    # Military Exit Door (128x160 = 4m x 5m)
    arr = make_canvas(128, 160)
    shade_rect_bevel(arr, 6, 4, 122, 159, (52, 60, 68), noise_amp=10, seed=230)
    shade_rect_bevel(arr, 20, 20, 108, 159, (26, 30, 36), noise_amp=6, seed=231)
    arr[20:159, 62:66, :4] = [14, 16, 20, 255]
    arr[8:14, 26:102, :4] = [56, 224, 118, 255]
    add_pixel_outline(arr)
    save_np(arr, "Military_ExitDoor.png")

    # Boss Hangar Backdrop (256x256 = 8m x 8m)
    arr = make_canvas(256, 256, (16, 20, 26, 255))
    shade_rect_bevel(arr, 0, 0, 256, 256, (18, 22, 28), top_boost=1.0, bot_dim=1.0, noise_amp=8, seed=235)
    for x in (0, 122):
        shade_rect_bevel(arr, x, 0, x + 18, 256, (28, 34, 44), noise_amp=6, seed=236)
    for y in (0, 124):
        shade_rect_bevel(arr, 0, y, 256, y + 10, (24, 30, 38), noise_amp=5, seed=237)
        arr[y + 4:y + 6, :, :4] = [164, 38, 38, 255]
    save_np(arr, "Boss_HangarBackdrop.png")

    # Boss Unfinished Invasion Mech Pod (192x224 = 6m x 7m) - Spherical shaded prototype hull
    arr = make_canvas(192, 224)
    shade_rect_bevel(arr, 18, 0, 174, 24, (52, 58, 68), noise_amp=10, seed=240)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.line((52, 24, 66, 72), fill=(36, 40, 48, 255), width=7)
    dr.line((140, 24, 126, 72), fill=(36, 40, 48, 255), width=7)
    # Shoulder hydraulic mounts & exposed ribs
    dr.rectangle((22, 84, 46, 134), fill=(48, 54, 64, 255))
    dr.rectangle((146, 84, 170, 134), fill=(48, 54, 64, 255))
    # Dangling hydraulic wires & incomplete lower leg struts
    dr.line((72, 158, 64, 210), fill=(78, 86, 98, 255), width=10)
    dr.line((120, 158, 128, 198), fill=(78, 86, 98, 255), width=10)
    dr.line((88, 158, 84, 216), fill=(214, 96, 32, 255), width=4)
    dr.line((104, 158, 110, 206), fill=(46, 188, 224, 255), width=4)
    arr = np.array(im)

    # Shaded metallic spherical carapace with panel seams & unlit/dim crimson eye
    yy, xx = np.mgrid[0:224, 0:192]
    dx = (xx - 96.0) / 56.0
    dy = (yy - 110.0) / 54.0
    r2 = dx * dx + dy * dy
    in_sphere = r2 <= 1.0
    nz = np.sqrt(np.maximum(0.0, 1.0 - r2))
    light = np.clip(-0.42 * dx - 0.52 * dy + 0.72 * nz, 0.0, 1.0)
    b = bayer_tile(224, 192) * 0.12
    tone = np.clip(light + b, 0.0, 1.0)
    sphere_rgb = np.zeros((224, 192, 3), dtype=np.float32)
    sphere_rgb[:, :, 0] = 38 + tone * 68
    sphere_rgb[:, :, 1] = 44 + tone * 76
    sphere_rgb[:, :, 2] = 56 + tone * 88
    # Armor seam ring & center plate line
    seam = (np.abs(r2 - 0.62) < 0.04) | (np.abs(xx - 96) <= 1)
    sphere_rgb[seam] *= 0.62
    arr[in_sphere, :3] = clamp_u8(sphere_rgb[in_sphere])
    arr[in_sphere, 3] = 255
    # Visor slit + dim crimson sensor eye
    arr[94:116, 60:132, :4] = [18, 20, 26, 255]
    eye = ((xx - 96) / 11.0) ** 2 + ((yy - 105) / 8.0) ** 2 <= 1.0
    arr[eye, :4] = [186, 36, 36, 255]
    eye_core = ((xx - 95) / 5.0) ** 2 + ((yy - 104) / 3.5) ** 2 <= 1.0
    arr[eye_core, :4] = [255, 110, 92, 255]

    add_pixel_outline(arr)
    save_np(arr, "Boss_UnfinishedMechPod.png")

    # Desert Dry Scrub & Oil Barrel cluster props (32 PPU)
    scrub = make_canvas(64, 48)
    sim = Image.fromarray(scrub, mode="RGBA")
    sdr = ImageDraw.Draw(sim)
    for bx, by, ex, ey in [(32, 45, 14, 16), (32, 45, 24, 10), (32, 45, 38, 12), (32, 45, 50, 20), (26, 34, 10, 26), (38, 34, 54, 28)]:
        sdr.line((bx, by, ex, ey), fill=(116, 92, 54, 255), width=2)
    scrub = np.array(sim)
    add_pixel_outline(scrub, (42, 32, 20, 255))
    save_np(scrub, "Slum_DryScrub.png")

    barrels = make_canvas(96, 56)
    shade_rect_bevel(barrels, 8, 18, 36, 55, (158, 56, 38), noise_amp=12, seed=250)
    barrels[28:32, 8:36, :3] = clamp_u8(barrels[28:32, 8:36, :3] * 0.7)
    barrels[42:46, 8:36, :3] = clamp_u8(barrels[42:46, 8:36, :3] * 0.7)
    shade_rect_bevel(barrels, 38, 22, 66, 55, (58, 86, 108), noise_amp=12, seed=251)
    barrels[32:36, 38:66, :3] = clamp_u8(barrels[32:36, 38:66, :3] * 0.7)
    shade_rect_bevel(barrels, 62, 30, 90, 55, (116, 84, 52), noise_amp=12, seed=252)
    add_pixel_outline(barrels)
    save_np(barrels, "Slum_OilBarrels.png")

    # Boss Robotic Arm (128x192 = 4m x 6m)
    arr = make_canvas(128, 192)
    shade_rect_bevel(arr, 32, 0, 96, 26, (62, 68, 78), noise_amp=8, seed=245)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.line((64, 26, 44, 104), fill=(214, 152, 28, 255), width=14)
    dr.ellipse((30, 92, 58, 120), fill=(52, 56, 64, 255))
    dr.line((44, 112, 74, 164), fill=(196, 138, 24, 255), width=10)
    dr.polygon([(58, 164), (90, 164), (98, 188), (84, 188), (74, 172), (64, 188), (50, 188)], fill=(86, 94, 106, 255))
    arr = np.array(im)
    add_pixel_outline(arr)
    save_np(arr, "Boss_RoboticArm.png")


if __name__ == "__main__":
    gen_slum_sky()
    gen_slum_far_mesas()
    gen_slum_mid_dunes()
    gen_ground_pair("Slum", (174, 132, 86), (146, 104, 66), (104, 72, 46), (78, 52, 34), (118, 92, 66), seed=51)
    gen_ground_pair("Factory", (74, 80, 90), (56, 60, 68), (42, 46, 54), (30, 34, 40), (62, 68, 76), accent_stripe=(222, 168, 34), seed=61)
    gen_ground_pair("Military", (84, 98, 96), (56, 66, 68), (38, 46, 50), (26, 32, 36), (68, 78, 84), accent_stripe=(178, 46, 42), seed=71)
    gen_platforms()
    gen_slum_props()
    gen_factory_and_boss_assets()
    print("Generated 32-PPU pixel-art sprites successfully.")
