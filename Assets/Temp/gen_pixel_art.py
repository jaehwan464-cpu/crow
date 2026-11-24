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
# 1. SLUM SEPIA SMOG SKY & PARALLAX LAYERS (Matched to Concept Reference)
# ==============================================================================
def gen_slum_sky():
    # 64x448 = 2m x 14m at 32 PPU -> dusty sepia/smog sky gradient + warm haze
    w, h = 64, 448
    arr = make_canvas(w, h, (0, 0, 0, 255))
    palette = np.array([
        [78,  70,  58],
        [94,  84,  68],
        [112, 100, 80],
        [130, 114, 90],
        [148, 128, 98],
        [164, 140, 106],
        [176, 150, 112],
        [182, 154, 114],
        [168, 138, 100],
    ], dtype=np.float32)
    y_norm = np.linspace(0.0, len(palette) - 1.001, h)[:, None]
    b = bayer_tile(h, w) * 0.72
    idx = np.clip(np.floor(y_norm + b), 0, len(palette) - 1).astype(np.int32)
    arr[:, :, :3] = palette[idx]
    save_np(arr, "Slum_SkyGradient.png")

    # Dusty sun glow disc (128x128 = 4m x 4m)
    sun = make_canvas(128, 128)
    yy, xx = np.mgrid[0:128, 0:128]
    dist = np.sqrt((xx - 64) ** 2 + (yy - 64) ** 2)
    sun[dist < 58, :4] = [224, 198, 148, 28]
    sun[dist < 42, :4] = [232, 206, 158, 56]
    sun[dist < 26, :4] = [240, 218, 174, 110]
    sun[dist < 15, :4] = [246, 228, 190, 175]
    save_np(sun, "Slum_Sun.png")

    # Diagonal sunbeams / god-rays overlay (384x320 = 12m x 10m)
    rw, rh = 384, 320
    rays = make_canvas(rw, rh)
    yy, xx = np.mgrid[0:rh, 0:rw]
    diag = (xx * 0.72 - yy * 0.68)
    beam1 = np.exp(-((diag - 18) ** 2) / (2 * 24.0 ** 2))
    beam2 = np.exp(-((diag - 96) ** 2) / (2 * 32.0 ** 2))
    beam3 = np.exp(-((diag - 178) ** 2) / (2 * 18.0 ** 2))
    vfade = np.clip(1.0 - (yy / float(rh)) * 0.85, 0.0, 1.0)
    alpha = np.clip((beam1 * 0.8 + beam2 * 1.0 + beam3 * 0.65) * vfade, 0.0, 1.0) * 52.0
    rays[:, :, :3] = [238, 214, 168]
    rays[:, :, 3] = clamp_u8(alpha)
    save_np(rays, "Slum_GodRays.png")


def gen_slum_far_mesas():
    # Dystopian industrial skyline + smoking chimneys + distant slum silhouettes (20m x 6m)
    w, h = 640, 192
    arr = make_canvas(w, h)
    n_rock = hash2d(h, w, seed=22, scale=4)

    # Layer 1 (further smog silhouettes): tall factory stacks, pipes & industrial towers
    xs = np.linspace(0, 2 * math.pi, w, endpoint=False)
    ridge_far = 112 - 20 * np.sin(xs * 2.0 + 0.4) - 10 * np.cos(xs * 5.0)
    stacks = [
        (46, 18, 16), (92, 42, 12), (168, 30, 14), (242, 48, 11),
        (338, 14, 18), (366, 34, 13), (446, 22, 16), (518, 44, 12), (586, 26, 15)
    ]
    blocks_far = [
        (10, 68, 72), (82, 92, 60), (154, 78, 78), (232, 96, 68),
        (316, 62, 86), (426, 74, 88), (508, 86, 64), (572, 70, 62)
    ]

    for x in range(w):
        top = int(ridge_far[x])
        for bx, by, bw in blocks_far:
            if bx <= x <= bx + bw:
                top = min(top, by)
        for sx, sy, sw in stacks:
            if sx <= x <= sx + sw:
                top = min(top, sy)
                # Chimney smoke plume drifting right
        for y in range(max(0, top), h):
            col = np.array([124, 110, 88], dtype=np.float32) + (n_rock[y, x] - 0.5) * 8
            fade = min(1.0, max(0.0, (y - 95) / 96.0)) * 0.35
            col = col * (1 - fade) + np.array([154, 132, 102]) * fade
            arr[y, x, :3] = clamp_u8(col)
            arr[y, x, 3] = 225

    # Horizontal connecting pipes & tilted pylon silhouette
    for px0, px1, py in [(48, 165, 86), (344, 460, 74), (520, 620, 92)]:
        arr[py:py + 5, px0:px1, :4] = [112, 98, 78, 220]
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    # Tilted rusted transmission tower silhouette (like Image 1 & 3)
    for tx in (276, 560):
        dr.line((tx - 16, 165, tx + 2, 74), fill=(92, 80, 64, 235), width=2)
        dr.line((tx + 20, 165, tx + 2, 74), fill=(92, 80, 64, 235), width=2)
        dr.line((tx - 16, 92, tx + 22, 88), fill=(92, 80, 64, 235), width=2)
        dr.line((tx - 12, 116, tx + 16, 114), fill=(92, 80, 64, 235), width=2)
        dr.line((tx - 12, 116, tx + 16, 140), fill=(92, 80, 64, 210), width=1)
        dr.line((tx + 14, 116, tx - 14, 142), fill=(92, 80, 64, 210), width=1)
    # Soft smoke plumes above main stacks
    for sx, sy, sw in stacks[::2]:
        for k in range(5):
            cx = sx + sw // 2 + k * 9
            cy = max(6, sy - 6 - k * 4)
            r = 8 + k * 3
            dr.ellipse((cx - r, cy - r // 2, cx + r, cy + r // 2), fill=(138, 122, 96, max(20, 95 - k * 18)))
    arr = np.array(im)

    # Layer 2 (closer slum shack/factory ridge silhouettes)
    ridge_mid = 132 - 14 * np.sin(xs * 3.0 + 1.2) - 8 * np.cos(xs * 6.0)
    for bx, by, bw in [(24, 108, 52), (190, 114, 48), (402, 104, 56)]:
        for x in range(bx, bx + bw):
            ridge_mid[x % w] = min(ridge_mid[x % w], by + (x % 9 < 3) * 3)
    for x in range(w):
        top = int(ridge_mid[x])
        for y in range(top, h):
            col = np.array([104, 90, 72], dtype=np.float32) + (n_rock[y, x] - 0.5) * 10
            arr[y, x, :3] = clamp_u8(col)
            arr[y, x, 3] = 255

    save_np(arr, "Slum_DistantMesas.png")


def gen_slum_mid_dunes():
    # Rolling warm sepia desert sand dunes + leaning utility poles (20m x 3.5m)
    w, h = 640, 112
    arr = make_canvas(w, h)
    xs = np.linspace(0, 2 * math.pi, w, endpoint=False)
    ridge = 48 - 16 * np.sin(xs * 3.0 + 0.9) - 9 * np.cos(xs * 5.0 - 0.5)
    n = hash2d(h, w, seed=31, scale=4)
    b = bayer_tile(h, w)
    for x in range(w):
        top = int(ridge[x])
        slope = math.cos(xs[x] * 3.0 + 0.9) * 3.0
        for y in range(top, h):
            d = y - top
            if d < 3:
                col = np.array([186, 152, 102], dtype=np.float32)
            elif slope > 0.4 and d < 28:
                col = np.array([144, 114, 74], dtype=np.float32)  # Shaded dune leeward side
            else:
                t = min(1.0, d / 44.0)
                col = np.array([168, 134, 88]) * (1 - t) + np.array([134, 104, 68]) * t
            col += (n[y, x] - 0.5) * 12 + b[y, x] * 6
            arr[y, x, :3] = clamp_u8(col)
            arr[y, x, 3] = 255
    # Small leaning poles & wire hint in midground dunes
    for px in (110, 320, 520):
        py_base = int(ridge[px]) + 10
        arr[max(6, py_base - 40):py_base, px:px + 3, :4] = [76, 62, 46, 255]
        arr[max(8, py_base - 36):max(10, py_base - 34), px - 6:px + 9, :4] = [76, 62, 46, 255]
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
    # Slum Weathered Corrugated Tin & Timber Roof (muted rust/sepia)
    arr = make_canvas(128, 24)
    shade_rect_bevel(arr, 0, 1, 128, 13, (112, 86, 66), top_boost=1.22, bot_dim=0.68, noise_amp=16, seed=71)
    for x in range(2, 128, 6):
        arr[2:12, x:x + 2, :3] = clamp_u8(arr[2:12, x:x + 2, :3].astype(np.float32) * 0.72)
        arr[2:12, x + 2:x + 3, :3] = clamp_u8(arr[2:12, x + 2:x + 3, :3].astype(np.float32) * 1.15)
    # Timber plank edge & dark underside shadow
    shade_rect_bevel(arr, 0, 13, 128, 20, (76, 56, 40), top_boost=0.88, bot_dim=0.62, noise_amp=10, seed=72)
    arr[0:1, :, :4] = [26, 20, 16, 255]
    arr[20:22, 2:126, :4] = [20, 16, 14, 150]
    save_np(arr, "Slum_RoofPlatform.png")

    # Slum Cracked Concrete & Timber 2F Deck (like Image 2)
    arr = make_canvas(128, 24)
    shade_rect_bevel(arr, 0, 1, 128, 12, (124, 118, 108), top_boost=1.22, bot_dim=0.72, noise_amp=14, seed=77)
    for cx in (18, 54, 96):
        arr[2:11, cx:cx + 2, :3] = clamp_u8(arr[2:11, cx:cx + 2, :3] * 0.58)
    # Sand drift specks on top & rusted timber beam underneath
    arr[1:3, 8:42, :4] = [174, 146, 98, 255]
    arr[1:3, 76:114, :4] = [166, 138, 92, 255]
    shade_rect_bevel(arr, 2, 12, 126, 20, (82, 54, 38), top_boost=0.90, bot_dim=0.60, noise_amp=8, seed=78)
    arr[0, :, :4] = [24, 20, 18, 255]
    save_np(arr, "Slum_ConcreteBridgeSlab.png")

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
    # Striped weathered rust/ochre awning between 1F and 2F + deep shadow underneath!
    for x in range(6, 250):
        col = (138, 76, 48) if ((x // 10) % 2 == 0) else (178, 146, 98)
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
    # External pipe running down left side + subtle slum alley neon sign (Image 2 accent)
    shade_rect_bevel(arr, 18, 36, 26, 220, (74, 78, 82), noise_amp=8, seed=156)
    shade_rect_bevel(arr, 232, 42, 246, 78, (28, 34, 38), noise_amp=4, seed=157)
    arr[46:54, 235:243, :4] = [110, 224, 238, 255]
    arr[58:72, 236:242, :4] = [226, 86, 92, 255]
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


def gen_slum_reference_landmarks():
    # 1. Giant Rusted Pipe (256x80 = 8m x 2.5m) - Image 1 & 3
    arr = make_canvas(256, 80)
    n = hash2d(80, 256, seed=301, scale=3)
    for y in range(18, 66):
        t = (y - 18) / 48.0
        # Cylindrical shading: bright upper rim, deep rust-grey underside
        shade = math.sin(t * math.pi)
        base = np.array([76, 82, 86], dtype=np.float32) * (0.55 + 0.55 * shade)
        if 22 <= y <= 27:
            base *= 1.18
        for x in range(12, 244):
            col = base.copy() + (n[y, x] - 0.5) * 14
            if n[y, x] > 0.60:
                col = col * 0.65 + np.array([138, 76, 46]) * 0.35  # Rust patches
            arr[y, x, :3] = clamp_u8(col)
            arr[y, x, 3] = 255
    # Bolted pipe flange rings
    for fx in (34, 108, 184):
        shade_rect_bevel(arr, fx, 14, fx + 10, 70, (98, 78, 62), noise_amp=10, seed=fx)
        for ry in range(18, 66, 9):
            arr[ry:ry + 3, fx + 3:fx + 7, :4] = [36, 30, 26, 255]
    # Broken jagged right end + sand pile along bottom
    arr[22:62, 236:244, :4] = [24, 20, 18, 255]
    for x in range(6, 250):
        sh = int(8 + 6 * math.sin(x * 0.04) ** 2)
        arr[80 - sh:80, x, :4] = [158, 128, 86, 255]
    add_pixel_outline(arr)
    save_np(arr, "Slum_RustPipe.png")

    # 2. Collapsed Concrete Overpass / Broken Viaduct Landmark (256x160 = 8m x 5m) - Image 1
    arr = make_canvas(256, 160)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    # Right concrete column supporting upper broken deck
    dr.rectangle((210, 46, 236, 158), fill=(104, 106, 106, 255))
    dr.rectangle((226, 46, 236, 158), fill=(72, 74, 76, 255))
    # Upper diagonal collapsed slab (top-right -> center jagged break)
    dr.polygon([(128, 74), (242, 18), (248, 44), (144, 96)], fill=(116, 114, 108, 255))
    dr.polygon([(136, 86), (246, 32), (248, 48), (146, 102)], fill=(78, 78, 76, 255))
    # Lower fallen concrete ramp on left-center resting in sand
    dr.polygon([(18, 148), (112, 92), (132, 118), (52, 156)], fill=(118, 114, 106, 255))
    dr.polygon([(40, 152), (124, 104), (134, 122), (60, 158)], fill=(82, 80, 76, 255))
    # Bent twisted rebar rods across the fracture gap!
    for rx1, ry1, rx2, ry2 in [(112, 96, 134, 78), (118, 106, 140, 86), (124, 112, 142, 94), (108, 92, 128, 72)]:
        dr.line((rx1, ry1, (rx1 + rx2) // 2, ry1 - 6, rx2, ry2), fill=(48, 42, 38, 255), width=2)
    # Yellow/amber searchlight beacon on upper slab edge
    dr.ellipse((194, 24, 206, 36), fill=(246, 218, 132, 255))
    arr = np.array(im)
    n = hash2d(160, 256, seed=305, scale=4)
    concrete = arr[:, :, 3] > 200
    arr[concrete, :3] = clamp_u8(arr[concrete, :3].astype(np.float32) + (n[concrete] - 0.5)[:, None] * 18)
    add_pixel_outline(arr)
    save_np(arr, "Slum_BrokenOverpass.png")

    # 3. Buried Desert Bus Wreck (256x96 = 8m x 3m) - Image 3
    arr = make_canvas(256, 96)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    # Tilted bus hull half-buried in sand
    dr.polygon([(18, 78), (22, 24), (224, 16), (236, 48), (236, 82)], fill=(128, 116, 102, 255))
    dr.polygon([(20, 48), (232, 42), (236, 56), (18, 62)], fill=(122, 68, 46, 255))  # Rusted side stripe
    # Dark empty broken windows
    for wx in range(34, 206, 30):
        dr.rectangle((wx, 26, wx + 22, 43), fill=(28, 24, 22, 255))
    # Partially buried wheels & sand drift over bottom
    dr.ellipse((54, 64, 86, 92), fill=(32, 30, 28, 255))
    dr.ellipse((178, 62, 210, 90), fill=(32, 30, 28, 255))
    arr = np.array(im)
    n = hash2d(96, 256, seed=310, scale=3)
    rust = (arr[:, :, 3] > 200) & (n > 0.62)
    arr[rust, :3] = clamp_u8(arr[rust, :3] * 0.72 + np.array([120, 68, 42]) * 0.28)
    for x in range(8, 248):
        sh = int(14 + 7 * math.sin(x * 0.035) ** 2)
        arr[96 - sh:96, x, :4] = [158, 130, 88, 255]
    add_pixel_outline(arr)
    save_np(arr, "Slum_BuriedBus.png")

    # 4. Buried Flatbed Truck Wreck (192x88 = 6m x 2.75m) - Image 3
    arr = make_canvas(192, 88)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.polygon([(14, 72), (18, 36), (40, 20), (76, 20), (80, 72)], fill=(116, 78, 56, 255))  # Cab
    dr.rectangle((42, 26, 70, 44), fill=(26, 22, 20, 255))  # Cab window
    dr.rectangle((80, 46, 178, 72), fill=(98, 74, 52, 255))  # Cargo bed
    for sx in range(84, 176, 16):
        dr.rectangle((sx, 36, sx + 4, 48), fill=(82, 58, 40, 255))
    dr.ellipse((26, 56, 56, 84), fill=(30, 28, 26, 255))
    dr.ellipse((128, 56, 158, 84), fill=(30, 28, 26, 255))
    arr = np.array(im)
    for x in range(6, 186):
        sh = int(10 + 5 * math.cos(x * 0.05) ** 2)
        arr[88 - sh:88, x, :4] = [158, 130, 88, 255]
    add_pixel_outline(arr)
    save_np(arr, "Slum_BuriedTruck.png")

    # 5. Multi-Tier Scrap Watchtower Complex (256x224 = 8m x 7m) - Image 3
    arr = make_canvas(256, 224)
    # 1F corrugated shed left + timber supports right
    shade_rect_bevel(arr, 18, 128, 152, 222, (112, 92, 74), noise_amp=18, seed=320)
    for x in range(22, 150, 8):
        arr[132:220, x:x + 2, :3] = clamp_u8(arr[132:220, x:x + 2, :3] * 0.75)
    shade_rect_bevel(arr, 18, 114, 158, 128, (124, 72, 48), noise_amp=12, seed=321)  # 1F sloped roof
    shade_rect_bevel(arr, 96, 162, 134, 222, (24, 20, 18), noise_amp=4, seed=322)  # Dark doorway
    # Scaffold framing & timber watchtower legs up to 2F & 3F
    for px in (158, 224, 108):
        shade_rect_bevel(arr, px, 60, px + 7, 222, (82, 62, 44), noise_amp=10, seed=px)
    # 2F railing balcony
    shade_rect_bevel(arr, 102, 106, 236, 116, (94, 70, 48), noise_amp=10, seed=323)
    for rx in range(106, 234, 12):
        shade_rect_bevel(arr, rx, 86, rx + 4, 108, (86, 64, 44), noise_amp=6, seed=rx)
    shade_rect_bevel(arr, 102, 84, 236, 89, (104, 78, 54), noise_amp=8, seed=324)
    # 3F guard shack on upper platform (Y=18..76)
    shade_rect_bevel(arr, 86, 68, 228, 76, (88, 66, 46), noise_amp=8, seed=325)
    shade_rect_bevel(arr, 124, 16, 214, 70, (118, 96, 78), noise_amp=16, seed=326)
    shade_rect_bevel(arr, 118, 6, 222, 18, (104, 64, 44), noise_amp=12, seed=327)
    shade_rect_bevel(arr, 134, 26, 166, 68, (22, 18, 16), noise_amp=4, seed=328)
    # Subtle green power box LED on guard shack
    shade_rect_bevel(arr, 196, 34, 210, 50, (72, 82, 86), noise_amp=6, seed=329)
    arr[39:43, 200:206, :4] = [120, 236, 146, 255]
    # Decorative vertical ladder connecting 2F -> 3F & 1F -> 2F
    for lx in (176, 188):
        arr[68:156, lx:lx + 3, :4] = [56, 48, 42, 255]
    for ly in range(74, 154, 8):
        arr[ly:ly + 2, 176:191, :4] = [84, 72, 62, 255]
    add_pixel_outline(arr)
    save_np(arr, "Slum_WatchtowerComplex.png")

    # 6. Towering Industrial Outer Fortress Wall (256x256 = 8m x 8m) - Image 1 right
    arr = make_canvas(256, 256)
    shade_rect_bevel(arr, 4, 8, 252, 255, (64, 72, 80), noise_amp=14, seed=340)
    # Heavy vertical concrete/steel buttress ribs
    for bx in (20, 88, 156, 224):
        shade_rect_bevel(arr, bx, 0, bx + 20, 255, (78, 86, 94), noise_amp=10, seed=bx)
    # Exhaust fan grill & pipes & glowing wall floodlights
    shade_rect_bevel(arr, 114, 52, 146, 84, (36, 40, 46), noise_amp=6, seed=341)
    for fx in range(118, 144, 6):
        arr[56:80, fx:fx + 2, :4] = [58, 64, 70, 255]
    shade_rect_bevel(arr, 44, 96, 220, 104, (48, 54, 62), noise_amp=6, seed=342)
    arr[118:128, 186:198, :4] = [242, 214, 134, 255]
    add_pixel_outline(arr)
    save_np(arr, "Slum_OuterWall.png")

    # 7. Chain-Link Wire Fence (128x64 = 4m x 2m) - Image 1 & 3
    arr = make_canvas(128, 64)
    for px in (4, 62, 120):
        shade_rect_bevel(arr, px, 2, px + 4, 63, (88, 84, 78), noise_amp=6, seed=px)
    arr[4:7, 4:124, :4] = [88, 84, 78, 255]
    for y in range(8, 60):
        for x in range(8, 120):
            if ((x + y) % 8 == 0) or ((x - y) % 8 == 0):
                arr[y, x, :4] = [108, 102, 94, 210]
    save_np(arr, "Slum_ChainFence.png")

    # 8. Steel/Wood Scaffold Frame (128x112 = 4m x 3.5m) - Image 1, 2, 3
    arr = make_canvas(128, 112)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    for px in (8, 58, 114):
        dr.rectangle((px, 4, px + 5, 111), fill=(92, 68, 48, 255))
    for py in (6, 56, 102):
        dr.rectangle((6, py, 122, py + 5), fill=(106, 78, 54, 255))
    dr.line((12, 12, 58, 54), fill=(76, 56, 40, 255), width=3)
    dr.line((62, 58, 114, 100), fill=(76, 56, 40, 255), width=3)
    arr = np.array(im)
    add_pixel_outline(arr)
    save_np(arr, "Slum_Scaffold.png")

    # 9. Decorative Vertical Ladder (32x128 = 1m x 4m, non-climbable visual)
    arr = make_canvas(32, 128)
    shade_rect_bevel(arr, 6, 2, 10, 127, (84, 78, 72), noise_amp=6, seed=350)
    shade_rect_bevel(arr, 22, 2, 26, 127, (84, 78, 72), noise_amp=6, seed=351)
    for ry in range(10, 122, 12):
        shade_rect_bevel(arr, 8, ry, 24, ry + 3, (116, 106, 94), noise_amp=6, seed=ry)
    add_pixel_outline(arr)
    save_np(arr, "Slum_LadderDecor.png")

    # 10. Sandbags & Supply Crate Pile (128x48 = 4m x 1.5m)
    arr = make_canvas(128, 48)
    for sx, sy in [(6, 34), (28, 34), (50, 34), (16, 24), (38, 24)]:
        shade_rect_bevel(arr, sx, sy, sx + 21, sy + 12, (148, 126, 92), top_boost=1.18, bot_dim=0.72, noise_amp=12, seed=sx + sy)
    # Wood crate with X brace on right
    shade_rect_bevel(arr, 78, 12, 118, 46, (118, 84, 52), noise_amp=14, seed=360)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.line((82, 16, 114, 42), fill=(84, 58, 36, 255), width=3)
    dr.line((114, 16, 82, 42), fill=(84, 58, 36, 255), width=3)
    arr = np.array(im)
    add_pixel_outline(arr)
    save_np(arr, "Slum_SandbagsCrate.png")

    # 11. Concrete Support Pillar (64x160 = 2m x 5m) - clean industrial column
    arr = make_canvas(64, 160)
    shade_rect_bevel(arr, 6, 0, 58, 160, (98, 98, 96), noise_amp=16, seed=365)
    arr[:, 46:58, :3] = clamp_u8(arr[:, 46:58, :3] * 0.72)
    for cy in (34, 92, 134):
        arr[cy:cy + 2, 10:42, :3] = clamp_u8(arr[cy:cy + 2, 10:42, :3] * 0.55)
    add_pixel_outline(arr)
    save_np(arr, "Slum_ConcreteWallPillar.png")

    # 12. Bottom Foreground Scrap Silhouettes (256x48 = 8m x 1.5m) - bottom frame like all 3 images
    arr = make_canvas(256, 48)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.polygon([(0, 48), (0, 22), (34, 16), (62, 28), (108, 14), (154, 30), (194, 12), (236, 24), (256, 18), (256, 48)], fill=(30, 26, 22, 255))
    dr.ellipse((44, 16, 74, 46), fill=(24, 22, 20, 255))
    dr.ellipse((53, 25, 65, 37), fill=(52, 46, 40, 255))
    dr.ellipse((188, 18, 216, 46), fill=(24, 22, 20, 255))
    dr.line((12, 34, 48, 8), fill=(58, 52, 46, 255), width=3)
    dr.line((128, 38, 174, 10), fill=(58, 52, 46, 255), width=3)
    arr = np.array(im)
    add_pixel_outline(arr, (16, 14, 12, 255))
    save_np(arr, "Slum_ForegroundDebris.png")


if __name__ == "__main__":
    gen_slum_sky()
    gen_slum_far_mesas()
    gen_slum_mid_dunes()
    gen_ground_pair("Slum", (166, 138, 94), (136, 108, 72), (92, 72, 48), (66, 52, 36), (112, 94, 72), seed=51)
    gen_ground_pair("Factory", (74, 80, 90), (56, 60, 68), (42, 46, 54), (30, 34, 40), (62, 68, 76), accent_stripe=(222, 168, 34), seed=61)
    gen_ground_pair("Military", (84, 98, 96), (56, 66, 68), (38, 46, 50), (26, 32, 36), (68, 78, 84), accent_stripe=(178, 46, 42), seed=71)
    gen_platforms()
    gen_slum_props()
    gen_slum_reference_landmarks()
    gen_factory_and_boss_assets()
    print("Generated 32-PPU pixel-art sprites successfully.")
