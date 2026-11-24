import os
import math
import numpy as np
from PIL import Image, ImageDraw

OUT_DIR = r"G:\project_crow\crow\Assets\Sprites\Environment"
os.makedirs(OUT_DIR, exist_ok=True)

INK = (26, 20, 17, 255)

BAYER4 = np.array([
    [0,  8,  2, 10],
    [12, 4, 14,  6],
    [3, 11,  1,  9],
    [15, 7, 13,  5]
], dtype=np.float32) / 16.0 - 0.5


def canvas(w, h, col=(0, 0, 0, 0)):
    arr = np.zeros((h, w, 4), dtype=np.uint8)
    arr[:, :] = col
    return arr


def u8(arr):
    return np.clip(np.rint(arr), 0, 255).astype(np.uint8)


def bayer(h, w):
    return np.tile(BAYER4, (h // 4 + 1, w // 4 + 1))[:h, :w]


def fbm(h, w, seed=1, octaves=(16, 8, 3), periodic_x=False):
    acc = np.zeros((h, w), dtype=np.float32)
    amp = 1.0
    total = 0.0
    for idx, sc in enumerate(octaves):
        rng = np.random.default_rng(seed + idx * 37)
        gh = max(2, h // sc + 2)
        gw = max(2, w // sc + (0 if periodic_x else 2))
        grid = rng.random((gh, gw), dtype=np.float32)
        ys = np.linspace(0, gh - 1.001, h)
        if periodic_x:
            xs = np.linspace(0, gw, w, endpoint=False)
            yi = ys.astype(np.int32)
            xi = xs.astype(np.int32) % gw
            xi1 = (xi + 1) % gw
        else:
            xs = np.linspace(0, gw - 1.001, w)
            yi = ys.astype(np.int32)
            xi = xs.astype(np.int32)
            xi1 = xi + 1
        yf = (ys - yi)[:, None]
        xf = (xs - np.floor(xs))[None, :]
        v = (grid[yi[:, None], xi[None, :]] * (1 - xf) * (1 - yf)
             + grid[yi[:, None], xi1[None, :]] * xf * (1 - yf)
             + grid[(yi + 1)[:, None], xi[None, :]] * (1 - xf) * yf
             + grid[(yi + 1)[:, None], xi1[None, :]] * xf * yf)
        acc += v * amp
        total += amp
        amp *= 0.5
    return acc / total


def save_png(arr, name):
    Image.fromarray(arr, mode="RGBA").save(os.path.join(OUT_DIR, name))


def ink_outline(arr, col=INK, thresh=32):
    a = arr[:, :, 3] > thresh
    up = np.zeros_like(a); up[1:] = a[:-1]
    dn = np.zeros_like(a); dn[:-1] = a[1:]
    lf = np.zeros_like(a); lf[:, 1:] = a[:, :-1]
    rt = np.zeros_like(a); rt[:, :-1] = a[:, 1:]
    edge = (~a) & (up | dn | lf | rt)
    arr[edge] = col
    return arr


def paint_sand_drift(arr, x0, x1, base_y, max_h=12, seed=10):
    h, w, _ = arr.shape
    x0, x1 = max(0, int(x0)), min(w, int(x1))
    if x1 <= x0:
        return
    xs = np.arange(x0, x1, dtype=np.float32)
    t = (xs - x0) / max(1.0, float(x1 - x0))
    n = fbm(h, w, seed=seed, octaves=(12, 4))
    ridge_h = max_h * (0.45 + 0.55 * np.sin(t * math.pi)) * (0.78 + 0.32 * np.sin(t * math.pi * 2.7 + 0.5))
    for i, x in enumerate(range(x0, x1)):
        top = max(0, int(base_y - ridge_h[i]))
        for y in range(top, min(h, int(base_y) + 1)):
            d = y - top
            if d == 0:
                col = np.array([186, 154, 104], dtype=np.float32)
            elif d < 3:
                col = np.array([170, 138, 92], dtype=np.float32)
            else:
                col = np.array([144, 114, 74], dtype=np.float32)
            col += (n[y, x] - 0.5) * 14
            arr[y, x, :3] = u8(col)
            arr[y, x, 3] = 255


def draw_sandbag(arr, x0, y0, bw=22, bh=12, seed=1):
    # Pillowed oval sandbag with pinched corners, tie crease, cloth fold & bottom AO
    h, w, _ = arr.shape
    n = fbm(bh + 2, bw + 2, seed=seed, octaves=(4, 2))
    cx = (bw - 1) * 0.5
    cy = (bh - 1) * 0.5
    for dy in range(bh):
        for dx in range(bw):
            nx = (dx - cx) / max(1.0, cx)
            ny = (dy - cy) / max(1.0, cy)
            # Superellipse pillow shape (pinched corners)
            dist = (abs(nx) ** 2.6 + abs(ny) ** 2.2)
            if dist > 1.0:
                continue
            py, px = y0 + dy, x0 + dx
            if not (0 <= py < h and 0 <= px < w):
                continue
            if dist > 0.78:
                arr[py, px, :4] = INK
                continue
            # Cloth shading
            col = np.array([148, 126, 92], dtype=np.float32)
            if ny < -0.25:
                col = np.array([178, 152, 112], dtype=np.float32)  # Top lit cloth
            elif ny > 0.35:
                col = np.array([106, 86, 62], dtype=np.float32)    # Underside shadow
            # Center cloth fold crease & left/right tie pinch
            if abs(nx) < 0.14 and abs(ny) < 0.65:
                col *= 0.80
            if abs(abs(nx) - 0.72) < 0.12:
                col *= 0.74
            col += (n[dy, dx] - 0.5) * 16
            arr[py, px, :3] = u8(col)
            arr[py, px, 3] = 255


def draw_crate(arr, x0, y0, cw, ch, seed=1):
    h, w, _ = arr.shape
    n = fbm(ch + 2, cw + 2, seed=seed, octaves=(6, 2))
    for dy in range(ch):
        for dx in range(cw):
            py, px = y0 + dy, x0 + dx
            if not (0 <= py < h and 0 <= px < w):
                continue
            border = (dx == 0 or dx == cw - 1 or dy == 0 or dy == ch - 1)
            frame = (dx < 5 or dx >= cw - 5 or dy < 5 or dy >= ch - 5)
            diag1 = abs(dy - dx * (ch / float(cw))) < 2.3
            diag2 = abs(dy - (ch - 1 - dx * (ch / float(cw)))) < 2.3
            if border:
                arr[py, px, :4] = INK
                continue
            if frame or diag1 or diag2:
                col = np.array([124, 90, 56], dtype=np.float32)
                if dy < 3:
                    col *= 1.18
                elif dy >= ch - 3:
                    col *= 0.72
            else:
                # Inner horizontal slats
                col = np.array([96, 68, 42], dtype=np.float32)
                if dy % 6 == 0:
                    col *= 0.62
            col += (n[dy, dx] - 0.5) * 14
            arr[py, px, :3] = u8(col)
            arr[py, px, 3] = 255
    # Corner nails
    for nx, ny in [(2, 2), (cw - 4, 2), (2, ch - 4), (cw - 4, ch - 4)]:
        if 0 <= y0 + ny < h and 0 <= x0 + nx < w:
            arr[y0 + ny:y0 + ny + 2, x0 + nx:x0 + nx + 2, :4] = [44, 34, 26, 255]


def draw_corrugated_panel(arr, x0, y0, pw, ph, base_rgb=(112, 92, 74), rust_rgb=(128, 68, 42), vert=True, seed=1):
    h, w, _ = arr.shape
    n_rust = fbm(ph + 2, pw + 2, seed=seed, octaves=(8, 3))
    n_streak = fbm(ph + 2, pw + 2, seed=seed + 19, octaves=(16, 4))
    for dy in range(ph):
        for dx in range(pw):
            py, px = y0 + dy, x0 + dx
            if not (0 <= py < h and 0 <= px < w):
                continue
            wave = math.sin((dx if vert else dy) * 1.15)
            col = np.array(base_rgb, dtype=np.float32) * (0.82 + 0.24 * wave)
            # Top/bottom weathering & vertical rust streaks
            r_val = n_rust[dy, dx] * 0.65 + n_streak[dy, max(0, dx - 1)] * 0.35
            if r_val > 0.56:
                col = col * 0.45 + np.array(rust_rgb, dtype=np.float32) * 0.55
            if dy < 2:
                col *= 1.18
            elif dy > ph - 3:
                col *= 0.72
            arr[py, px, :3] = u8(col)
            arr[py, px, 3] = 255


def draw_barrel(arr, x0, y0, bw=26, bh=38, body_rgb=(142, 62, 42), seed=1):
    h, w, _ = arr.shape
    n = fbm(bh + 2, bw + 2, seed=seed, octaves=(6, 2))
    for dy in range(bh):
        for dx in range(bw):
            py, px = y0 + dy, x0 + dx
            if not (0 <= py < h and 0 <= px < w):
                continue
            if dx == 0 or dx == bw - 1 or dy == 0 or dy == bh - 1:
                arr[py, px, :4] = INK
                continue
            # Cylindrical shading across X
            nx = (dx / float(bw - 1)) * 2.0 - 1.0
            cyl = 0.62 + 0.52 * max(0.0, math.cos((nx + 0.22) * 1.3))
            col = np.array(body_rgb, dtype=np.float32) * cyl
            if dy in (1, 2, 12, 13, 25, 26, bh - 3, bh - 2):
                col *= 0.68  # Rolled barrel ribs
            if n[dy, dx] > 0.64:
                col = col * 0.55 + np.array([98, 56, 36]) * 0.45  # Rust
            arr[py, px, :3] = u8(col)
            arr[py, px, 3] = 255


# ==============================================================================
# 1. ATMOSPHERIC SKY, CLOUD WISPS, GOD-RAYS & INDUSTRIAL SKYLINE
# ==============================================================================
def gen_sky_and_backdrop():
    # Sky gradient with subtle wispy smog clouds (128x448 = 4m x 14m)
    w, h = 128, 448
    arr = canvas(w, h, (0, 0, 0, 255))
    palette = np.array([
        [72,  65,  54],
        [86,  77,  63],
        [102, 91,  73],
        [118, 104, 82],
        [134, 117, 91],
        [150, 130, 100],
        [165, 141, 107],
        [176, 149, 111],
        [164, 136, 98],
    ], dtype=np.float32)
    y_norm = np.linspace(0.0, len(palette) - 1.001, h)[:, None]
    clouds = fbm(h, w, seed=7, octaves=(32, 12, 4), periodic_x=True)
    # Stretch clouds horizontally by smearing along X
    clouds = (clouds + np.roll(clouds, 8, axis=1) + np.roll(clouds, -8, axis=1)) / 3.0
    idx = np.clip(np.floor(y_norm + bayer(h, w) * 0.7 + (clouds - 0.5) * 1.1), 0, len(palette) - 1).astype(np.int32)
    arr[:, :, :3] = palette[idx]
    save_png(arr, "Slum_SkyGradient.png")

    # Dusty diffused sun
    sun = canvas(128, 128)
    yy, xx = np.mgrid[0:128, 0:128]
    dist = np.sqrt((xx - 64) ** 2 + (yy - 64) ** 2)
    for r, a, c in [(60, 22, [218, 190, 138]), (44, 44, [228, 200, 150]), (28, 86, [238, 214, 166]), (16, 155, [246, 226, 184])]:
        sun[dist < r, :3] = c
        sun[dist < r, 3] = a
    save_png(sun, "Slum_Sun.png")

    # Diagonal God-Rays (512x384 = 16m x 12m)
    rw, rh = 512, 384
    rays = canvas(rw, rh)
    yy, xx = np.mgrid[0:rh, 0:rw]
    diag = xx * 0.68 - yy * 0.72
    b_mask = (np.exp(-((diag - 20) ** 2) / (2 * 26.0 ** 2)) * 0.75
              + np.exp(-((diag - 115) ** 2) / (2 * 38.0 ** 2)) * 1.0
              + np.exp(-((diag - 220) ** 2) / (2 * 22.0 ** 2)) * 0.65)
    fade_y = np.clip(1.0 - (yy / float(rh)) * 0.90, 0.0, 1.0)
    rays[:, :, :3] = [236, 210, 162]
    rays[:, :, 3] = u8(np.clip(b_mask * fade_y, 0.0, 1.0) * 58.0)
    save_png(rays, "Slum_GodRays.png")

    # Wide 40m (1280x256) Multi-Plane Industrial Skyline + Smoking Stacks + Slum Silhouettes
    sw, sh = 1280, 256
    skyline = canvas(sw, sh)
    im = Image.fromarray(skyline, mode="RGBA")
    dr = ImageDraw.Draw(im)

    # Plane 1 (Far haze refinery towers & massive smokestacks, #8d7c63)
    far_col = (138, 121, 96, 225)
    far_ridge = 158
    rng = np.random.default_rng(401)
    x = 0
    while x < sw:
        bw = int(rng.integers(38, 92))
        bh = int(rng.integers(50, 118))
        y_top = sh - bh - 48
        # Slanted factory roof or stepped industrial tank
        if rng.random() < 0.45:
            dr.polygon([(x, sh), (x, y_top + 14), (x + bw, y_top), (x + bw, sh)], fill=far_col)
        else:
            dr.rectangle((x, y_top, x + bw, sh), fill=far_col)
        # Tall tapered smokestack every ~120px
        if rng.random() < 0.55:
            sx = x + int(rng.integers(8, max(10, bw - 14)))
            st_h = int(rng.integers(55, 105))
            sy = max(14, y_top - st_h)
            dr.polygon([(sx + 2, sy), (sx + 10, sy), (sx + 15, y_top), (sx - 2, y_top)], fill=far_col)
            # Billowing smoke plume drifting upward right
            for k in range(7):
                px = sx + 6 + k * 14
                py = max(6, sy - 6 - k * 5)
                rx = 10 + k * 4
                ry = 5 + k * 2
                dr.ellipse((px - rx, py - ry, px + rx, py + ry), fill=(144, 128, 102, max(18, 92 - k * 12)))
        # Horizontal overhead pipe ducts between clusters
        if rng.random() < 0.5 and x + bw - 4 < sw:
            py = y_top + int(rng.integers(14, 34))
            dr.rectangle((x + bw - 4, py, min(sw - 1, x + bw + 48), py + 6), fill=far_col)
        x += bw + int(rng.integers(10, 32))

    # Plane 2 (Closer slum rooftop cluster, chimneys, crooked utility pylons, #6c5d49)
    mid_col = (106, 91, 71, 248)
    win_col = (64, 54, 42, 240)
    x = 14
    while x < sw - 20:
        bw = int(rng.integers(42, 86))
        bh = int(rng.integers(48, 92))
        y_top = sh - bh - 26
        # Slanted gable or shed roof
        tilt = int(rng.integers(-12, 13))
        dr.polygon([(x, sh), (x, y_top + max(0, tilt)), (x + bw, y_top + max(0, -tilt)), (x + bw, sh)], fill=mid_col)
        # Water tank or roof antenna
        if rng.random() < 0.45:
            tx = x + int(rng.integers(10, bw - 18))
            dr.rectangle((tx, y_top - 14, tx + 14, y_top), fill=mid_col)
        # Small dark recessed window slits
        for wy in range(y_top + 18, sh - 46, 16):
            for wx in range(x + 8, x + bw - 12, 14):
                if rng.random() < 0.55:
                    dr.rectangle((wx, wy, wx + 6, wy + 8), fill=win_col)
        x += bw + int(rng.integers(24, 58))

    # Crooked lattice transmission pylons + thin drooping cables across skyline
    pylons = [180, 540, 920]
    for tx in pylons:
        py_bot = sh - 20
        py_top = 84
        lean = 8
        dr.line((tx - 20, py_bot, tx + lean - 2, py_top), fill=(84, 72, 56, 255), width=2)
        dr.line((tx + 22, py_bot, tx + lean + 4, py_top), fill=(84, 72, 56, 255), width=2)
        for cy_off, hw in [(18, 22), (48, 18), (84, 15)]:
            dr.line((tx + lean - hw, py_top + cy_off, tx + lean + hw, py_top + cy_off + 2), fill=(84, 72, 56, 255), width=2)
        dr.line((tx - 15, py_top + 52, tx + 18, py_top + 96), fill=(84, 72, 56, 220), width=1)
        dr.line((tx + 17, py_top + 52, tx - 14, py_top + 96), fill=(84, 72, 56, 220), width=1)

    skyline = np.array(im)
    # Atmospheric haze near bottom
    n = fbm(sh, sw, seed=409, octaves=(8, 3), periodic_x=True)
    alpha_mask = skyline[:, :, 3] > 20
    skyline[alpha_mask, :3] = u8(skyline[alpha_mask, :3].astype(np.float32) + (n[alpha_mask] - 0.5)[:, None] * 10)
    haze_t = np.clip((np.arange(sh) - 165) / 91.0, 0.0, 1.0)[:, None, None] * 0.42
    skyline[:, :, :3] = u8(skyline[:, :, :3] * (1.0 - haze_t) + np.array([164, 138, 102])[None, None, :] * haze_t)
    save_png(skyline, "Slum_DistantMesas.png")

    # Wide 40m (1280x144) Asymmetric Wind-Carved Desert Sand Dunes (NO sine waves!)
    dw, dh = 1280, 144
    dunes = canvas(dw, dh)
    xs = np.linspace(0, 2 * math.pi, dw, endpoint=False)
    # Asymmetric windward/leeward profile: steep wind-cut spine + gentle back slope
    crest_x = [0, 140, 310, 470, 620, 790, 960, 1110, 1280]
    crest_y = [66, 38, 72, 34, 64, 42, 76, 36, 66]
    # Smooth cosine-skewed interpolation
    ridge = np.interp(np.arange(dw), crest_x, crest_y)
    # Add natural multi-scale dune undulation
    ridge += -9.0 * np.sin(xs * 4.0 + 0.4) - 5.0 * np.sin(xs * 7.0 + 1.2) - 3.0 * np.cos(xs * 11.0)
    # Shaded leeward ridge break line meandering down each dune peak
    dn = fbm(dh, dw, seed=420, octaves=(12, 4), periodic_x=True)
    db = bayer(dh, dw)
    for x in range(dw):
        top = int(np.clip(ridge[x], 10, dh - 20))
        slope = (ridge[(x + 6) % dw] - ridge[(x - 6) % dw]) / 12.0
        lee_blend = float(np.clip((slope - 0.04) * 3.5, 0.0, 1.0))
        for y in range(top, dh):
            d = y - top
            if d <= 1:
                col = np.array([208, 178, 124], dtype=np.float32)  # Sunlit wind-blown crest
            else:
                t = min(1.0, d / 58.0)
                lit_col = np.array([182, 150, 100]) * (1 - t) + np.array([140, 112, 74]) * t
                shd_col = np.array([134, 106, 70]) * (1 - t) + np.array([116, 92, 60]) * t
                fade_d = max(0.0, 1.0 - d / 44.0) * lee_blend
                col = lit_col * (1.0 - fade_d) + shd_col * fade_d
            # Subtle diagonal wind-ripple dither (no sharp vertical steps!)
            col += (dn[y, x] - 0.5) * 12 + db[y, x] * 4
            dunes[y, x, :3] = u8(col)
            dunes[y, x, 3] = 255

    # Half-buried desert scrap & leaning wooden poles with drooping wire in dunes
    dim = Image.fromarray(dunes, mode="RGBA")
    ddr = ImageDraw.Draw(dim)
    pole_pts = []
    for px in (90, 410, 750, 1080):
        py_b = int(ridge[px]) + 18
        top_p = (px - 5, max(8, py_b - 52))
        ddr.line((px, py_b, top_p[0], top_p[1]), fill=(68, 54, 40, 255), width=3)
        ddr.line((top_p[0] - 9, top_p[1] + 5, top_p[0] + 9, top_p[1] + 3), fill=(68, 54, 40, 255), width=2)
        pole_pts.append(top_p)
    for i in range(len(pole_pts) - 1):
        p1, p2 = pole_pts[i], pole_pts[i + 1]
        for s_step in range(48):
            t0 = s_step / 48.0
            t1 = (s_step + 1) / 48.0
            x_a = p1[0] + (p2[0] - p1[0]) * t0
            y_a = p1[1] + (p2[1] - p1[1]) * t0 + 18 * math.sin(t0 * math.pi)
            x_b = p1[0] + (p2[0] - p1[0]) * t1
            y_b = p1[1] + (p2[1] - p1[1]) * t1 + 18 * math.sin(t1 * math.pi)
            ddr.line((x_a, y_a, x_b, y_b), fill=(52, 42, 34, 210), width=1)
    save_png(np.array(dim), "Slum_MidDunes.png")


# ==============================================================================
# 2. SANDY & CRACKED ASPHALT GROUND (20m wide -> zero checkerboard seams!)
# ==============================================================================
def gen_ground_and_rim():
    # 640x48 = 20m x 1.5m sandy cracked-concrete road surface
    w, h = 640, 48
    surf = canvas(w, h, (0, 0, 0, 255))
    n1 = fbm(h, w, seed=501, octaves=(16, 6, 2), periodic_x=True)
    n2 = fbm(h, w, seed=502, octaves=(6, 2), periodic_x=True)
    b = bayer(h, w)
    for x in range(w):
        # Alternate patches of blown warm sand over cracked weathered asphalt slabs
        asphalt_zone = (math.sin(x * 2 * math.pi / 320.0 + 0.5) + n1[6, x] * 0.9) > 0.55
        for y in range(h):
            if y == 0:
                col = np.array([28, 22, 18], dtype=np.float32)
            elif y <= 14:
                if asphalt_zone and y >= 2 and y <= 12:
                    col = np.array([104, 98, 90], dtype=np.float32)  # Broken grey road slab
                    if (x % 48 == 0 or (n2[y, x] > 0.78 and y > 4)):
                        col *= 0.65  # Slab cracks & potholes
                else:
                    t = y / 14.0
                    col = np.array([178, 148, 100]) * (1 - t) + np.array([144, 116, 76]) * t
            else:
                # Subtle underground shadow strata (much cleaner & darker-muted)
                t = (y - 14) / 33.0
                col = np.array([112, 88, 60]) * (1 - t) + np.array([76, 60, 42]) * t
            col += (n1[y, x] - 0.5) * 14 + b[y, x] * 5
            if y > 4 and n2[y, x] > 0.85:
                col = np.array([124, 108, 86], dtype=np.float32)  # Pebble
            surf[y, x, :3] = u8(col)
    save_png(surf, "Slum_GroundSurface.png")

    # Quiet sedimentary earth fill (256x128 = 8m x 4m, subtle horizontal strata)
    fw, fh = 256, 128
    fill = canvas(fw, fh, (0, 0, 0, 255))
    nf = fbm(fh, fw, seed=510, octaves=(16, 6), periodic_x=True)
    for y in range(fh):
        strata = math.sin(y * 0.16) * 4.0
        for x in range(fw):
            col = np.array([74, 58, 40], dtype=np.float32) + strata + (nf[y, x] - 0.5) * 10
            fill[y, x, :3] = u8(col)
    save_png(fill, "Slum_GroundFill.png")

    # Wide 16m (512x56) non-repetitive foreground scrap/tire/rebar rim
    rw, rh = 512, 56
    rim = canvas(rw, rh)
    im = Image.fromarray(rim, mode="RGBA")
    dr = ImageDraw.Draw(im)
    rng = np.random.default_rng(530)
    # Jagged scrap heap base across full 512px
    poly = [(0, rh)]
    for px in range(0, rw + 16, 16):
        poly.append((min(rw - 1, px), int(rng.integers(24, 42))))
    poly.append((rw, rh))
    dr.polygon(poly, fill=(26, 22, 19, 255))
    # Detailed silhouetted tires, crushed metal beams & protruding rebar spikes
    for tx in (44, 178, 316, 442):
        ty = int(rng.integers(20, 28))
        dr.ellipse((tx - 16, ty, tx + 16, ty + 32), fill=(20, 17, 15, 255), outline=(42, 36, 30, 255))
        dr.ellipse((tx - 7, ty + 9, tx + 7, ty + 23), fill=(54, 46, 38, 255))
    for bx in range(18, rw - 30, 56):
        by = int(rng.integers(28, 38))
        ang_x = bx + int(rng.integers(-22, 26))
        ang_y = max(6, by - int(rng.integers(14, 24)))
        dr.line((bx, by, ang_x, ang_y), fill=(48, 40, 34, 255), width=2)
    rim = np.array(im)
    ink_outline(rim, (16, 13, 11, 255))
    save_png(rim, "Slum_ForegroundDebris.png")


# ==============================================================================
# 3. HIGH-CRAFT LANDMARKS & PROPS MATCHING ALL 3 REFERENCE IMAGES
# ==============================================================================
def gen_landmarks():
    # A. Sandbags & Crate Pile (128x48 = 4m x 1.5m)
    arr = canvas(128, 48)
    for sx, sy in [(4, 34), (24, 34), (44, 34), (13, 25), (33, 25), (22, 16)]:
        draw_sandbag(arr, sx, sy, 22, 12, seed=sx * 3 + sy)
    draw_crate(arr, 74, 12, 42, 35, seed=601)
    paint_sand_drift(arr, 2, 122, 47, max_h=6, seed=602)
    ink_outline(arr)
    save_png(arr, "Slum_SandbagsCrate.png")

    # B. Road Barricade with Sandbags (128x64 = 4m x 2m)
    arr = canvas(128, 64)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    for x1, x2 in [(16, 8), (24, 34), (102, 92), (110, 120)]:
        dr.line((x1, 16, x2, 62), fill=(72, 54, 38, 255), width=5)
    arr = np.array(im)
    draw_corrugated_panel(arr, 8, 14, 112, 16, base_rgb=(48, 42, 36), rust_rgb=(96, 62, 38), vert=False, seed=610)
    for sx in range(14, 110, 16):
        arr[17:27, sx:sx + 7, :4] = [204, 154, 44, 255]
    for sx, sy in [(10, 50), (30, 50), (50, 50), (70, 50), (90, 50), (20, 41), (40, 41), (60, 41), (80, 41)]:
        draw_sandbag(arr, sx, sy, 21, 12, seed=sx + sy)
    paint_sand_drift(arr, 4, 124, 63, max_h=6, seed=611)
    ink_outline(arr)
    save_png(arr, "Slum_Barricade.png")

    # C. Giant Rusted Pipe with Picket Fence & Sand Drift (288x96 = 9m x 3m)
    arr = canvas(288, 96)
    n = fbm(96, 288, seed=620, octaves=(10, 4))
    for y in range(20, 74):
        t = (y - 20) / 54.0
        # cylindrical wrap + upper specular strip
        cyl = 0.50 + 0.56 * math.sin(t * math.pi)
        if 25 <= y <= 31:
            cyl *= 1.22
        for x in range(14, 268):
            col = np.array([78, 86, 90], dtype=np.float32) * cyl
            if n[y, x] > 0.54:
                col = col * 0.48 + np.array([136, 72, 42], dtype=np.float32) * 0.52
            if n[max(0, y - 4), x] > 0.65 and y > 40:
                col = col * 0.65 + np.array([112, 58, 34]) * 0.35  # Vertical rust drip
            arr[y, x, :3] = u8(col)
            arr[y, x, 3] = 255
    # Concrete cradle pier & bolted flange joints
    for fx in (36, 114, 192):
        draw_corrugated_panel(arr, fx, 15, 11, 64, base_rgb=(96, 76, 58), rust_rgb=(128, 68, 42), vert=False, seed=fx)
        for ry in range(19, 75, 9):
            arr[ry:ry + 3, fx + 3:fx + 7, :4] = [34, 28, 24, 255]
    # Shattered right concrete pipe mouth & interior dark hole
    draw_corrugated_panel(arr, 258, 22, 16, 50, base_rgb=(28, 24, 22), rust_rgb=(42, 36, 32), vert=True, seed=622)
    # Crooked wooden scrap fence at left foreground of pipe
    for px in range(18, 92, 12):
        ph = 24 + (px * 7) % 10
        draw_corrugated_panel(arr, px, 92 - ph, 7, ph, base_rgb=(92, 66, 44), rust_rgb=(74, 52, 34), vert=True, seed=px)
    paint_sand_drift(arr, 6, 278, 95, max_h=16, seed=623)
    ink_outline(arr)
    save_png(arr, "Slum_RustPipe.png")

    # D. Collapsed Concrete Overpass / Viaduct Landmark (320x192 = 10m x 6m)
    arr = canvas(320, 192)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    # Cylindrical right pier + cracked concrete base
    dr.rectangle((258, 52, 290, 190), fill=(96, 98, 96, 255))
    dr.rectangle((276, 52, 290, 190), fill=(68, 70, 70, 255))
    # Upper tilted fractured concrete highway span
    dr.polygon([(164, 92), (296, 24), (306, 54), (186, 116)], fill=(122, 120, 112, 255))
    dr.polygon([(176, 104), (302, 40), (306, 56), (188, 118)], fill=(80, 80, 78, 255))
    # Lower collapsed slab resting in desert sand
    dr.polygon([(22, 176), (138, 112), (160, 142), (62, 188)], fill=(122, 118, 110, 255))
    dr.polygon([(46, 182), (150, 124), (162, 146), (76, 190)], fill=(82, 80, 76, 255))
    # Hanging cables & 7 crooked rebar wires bridging fracture gap
    for rx1, ry1, rx2, ry2 in [(138, 116, 166, 94), (144, 124, 174, 102), (150, 132, 180, 110),
                                 (156, 138, 184, 116), (134, 112, 162, 90)]:
        mx = (rx1 + rx2) // 2
        my = min(ry1, ry2) - 4
        dr.line((rx1, ry1, mx, my, rx2, ry2), fill=(46, 40, 36, 255), width=2)
    # Railing & glowing searchlight lamp atop upper deck
    for rx in range(214, 304, 14):
        ry = int(84 - (rx - 180) * 0.48)
        dr.line((rx, ry, rx, ry - 18), fill=(82, 66, 48, 255), width=3)
    dr.ellipse((238, 30, 252, 44), fill=(248, 224, 142, 255))
    arr = np.array(im)
    n = fbm(192, 320, seed=630, octaves=(10, 4))
    m = arr[:, :, 3] > 200
    arr[m, :3] = u8(arr[m, :3].astype(np.float32) + (n[m] - 0.5)[:, None] * 18)
    paint_sand_drift(arr, 14, 200, 191, max_h=14, seed=631)
    ink_outline(arr)
    save_png(arr, "Slum_BrokenOverpass.png")

    # E. Buried Desert Bus (288x108 = 9m x 3.375m)
    arr = canvas(288, 108)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    # Curved bus chassis tilted slightly right
    dr.polygon([(18, 92), (22, 32), (34, 20), (252, 16), (266, 30), (266, 92)], fill=(128, 118, 104, 255))
    # Faded terracotta stripe
    dr.polygon([(20, 56), (266, 52), (266, 68), (18, 72)], fill=(124, 68, 46, 255))
    # Recessed dark windows with vertical metal pillars
    for wx in range(36, 240, 32):
        dr.rectangle((wx, 30, wx + 24, 50), fill=(26, 22, 20, 255))
        dr.rectangle((wx + 2, 32, wx + 22, 35), fill=(44, 40, 38, 255))
    # Partially buried wheels
    dr.ellipse((58, 72, 94, 106), fill=(30, 28, 26, 255))
    dr.ellipse((68, 82, 84, 96), fill=(78, 74, 68, 255))
    dr.ellipse((202, 70, 238, 104), fill=(30, 28, 26, 255))
    dr.ellipse((212, 80, 228, 94), fill=(78, 74, 68, 255))
    arr = np.array(im)
    n = fbm(108, 288, seed=640, octaves=(8, 3))
    rust = (arr[:, :, 3] > 200) & (n > 0.56)
    arr[rust, :3] = u8(arr[rust, :3] * 0.55 + np.array([124, 68, 42]) * 0.45)
    paint_sand_drift(arr, 10, 278, 107, max_h=20, seed=641)
    ink_outline(arr)
    save_png(arr, "Slum_BuriedBus.png")

    # F. Buried Flatbed Truck (224x96 = 7m x 3m)
    arr = canvas(224, 96)
    im = Image.fromarray(arr, mode="RGBA")
    dr = ImageDraw.Draw(im)
    dr.polygon([(14, 78), (18, 42), (42, 22), (86, 22), (90, 78)], fill=(122, 82, 58, 255))
    dr.polygon([(44, 28), (80, 28), (80, 48), (32, 48)], fill=(26, 22, 20, 255))
    dr.rectangle((90, 50, 208, 78), fill=(104, 78, 54, 255))
    for sx in range(96, 204, 18):
        dr.rectangle((sx, 36, sx + 5, 52), fill=(86, 62, 42, 255))
    dr.rectangle((92, 36, 208, 41), fill=(94, 68, 46, 255))
    dr.ellipse((30, 60, 64, 92), fill=(30, 28, 26, 255))
    dr.ellipse((150, 60, 184, 92), fill=(30, 28, 26, 255))
    arr = np.array(im)
    n = fbm(96, 224, seed=650, octaves=(6, 3))
    rust = (arr[:, :, 3] > 200) & (n > 0.56)
    arr[rust, :3] = u8(arr[rust, :3] * 0.65 + np.array([118, 64, 38]) * 0.35)
    paint_sand_drift(arr, 8, 216, 95, max_h=14, seed=651)
    ink_outline(arr)
    save_png(arr, "Slum_BuriedTruck.png")

    # G. Multi-Tier Scrap Watchtower Complex (320x256 = 10m x 8m) - Image 3
    arr = canvas(320, 256)
    # Left 1F slanted corrugated shed
    draw_corrugated_panel(arr, 26, 134, 148, 120, base_rgb=(112, 92, 74), rust_rgb=(132, 72, 44), vert=True, seed=660)
    # Slanted roof sheets
    for x in range(18, 182):
        ry = int(122 + (x - 18) * 0.08)
        draw_corrugated_panel(arr, x, ry, 2, 16, base_rgb=(122, 76, 52) if (x // 5) % 2 == 0 else (98, 62, 44), vert=False, seed=661)
    # Dark interior doorway + boarded window
    draw_corrugated_panel(arr, 114, 178, 44, 76, base_rgb=(22, 18, 16), rust_rgb=(26, 22, 19), vert=True, seed=662)
    draw_corrugated_panel(arr, 46, 158, 48, 36, base_rgb=(24, 20, 18), vert=True, seed=663)
    # Timber support columns & cross braces for 2F/3F
    for px in (166, 226, 282):
        draw_corrugated_panel(arr, px, 78, 8, 176, base_rgb=(84, 62, 44), rust_rgb=(68, 48, 34), vert=False, seed=px)
    # 2F balcony deck & railings
    draw_corrugated_panel(arr, 114, 118, 178, 11, base_rgb=(96, 72, 50), rust_rgb=(78, 56, 38), vert=False, seed=664)
    for rx in range(120, 288, 14):
        draw_corrugated_panel(arr, rx, 94, 4, 24, base_rgb=(86, 64, 44), vert=False, seed=rx)
    draw_corrugated_panel(arr, 116, 92, 176, 5, base_rgb=(104, 78, 54), vert=False, seed=665)
    # Hanging laundry clothes under 2F deck
    for cx, col_c in [(194, (132, 72, 72)), (212, (88, 112, 128)), (230, (148, 134, 108))]:
        draw_corrugated_panel(arr, cx, 78, 12, 18, base_rgb=col_c, rust_rgb=col_c, vert=False, seed=cx)
    # 3F elevated guard cabin + corrugated roof + green LED control box + stovepipe
    draw_corrugated_panel(arr, 108, 72, 166, 9, base_rgb=(88, 66, 46), vert=False, seed=666)
    draw_corrugated_panel(arr, 152, 18, 108, 56, base_rgb=(118, 96, 76), rust_rgb=(132, 74, 46), vert=True, seed=667)
    draw_corrugated_panel(arr, 144, 6, 122, 14, base_rgb=(112, 66, 44), rust_rgb=(88, 50, 36), vert=False, seed=668)
    draw_corrugated_panel(arr, 232, 0, 7, 12, base_rgb=(66, 64, 62), vert=False, seed=669)
    draw_corrugated_panel(arr, 164, 28, 36, 46, base_rgb=(20, 17, 15), vert=True, seed=670)
    draw_corrugated_panel(arr, 236, 34, 18, 22, base_rgb=(68, 78, 82), vert=False, seed=671)
    arr[41:47, 241:249, :4] = [128, 244, 148, 255]  # Green LED indicator
    # Decorative ladders (1F -> 2F & 2F -> 3F)
    for lx1, ly0, ly1 in [(248, 72, 118), (64, 164, 252)]:
        arr[ly0:ly1, lx1:lx1 + 3, :4] = [48, 40, 36, 255]
        arr[ly0:ly1, lx1 + 14:lx1 + 17, :4] = [48, 40, 36, 255]
        for ry in range(ly0 + 6, ly1 - 4, 8):
            arr[ry:ry + 2, lx1:lx1 + 17, :4] = [92, 82, 72, 255]
    paint_sand_drift(arr, 12, 304, 255, max_h=12, seed=672)
    ink_outline(arr)
    save_png(arr, "Slum_WatchtowerComplex.png")

    # H. Upgrade Existing Shacks, Checkpoint Booth, Two-Story Buildings & Oil Barrels
    # Oil Barrel Cluster (112x64 = 3.5m x 2m)
    arr = canvas(112, 64)
    draw_barrel(arr, 8, 20, 28, 42, (148, 62, 42), seed=701)
    draw_barrel(arr, 40, 24, 28, 38, (62, 86, 102), seed=702)
    draw_barrel(arr, 72, 28, 28, 34, (118, 88, 54), seed=703)
    paint_sand_drift(arr, 4, 108, 63, max_h=7, seed=704)
    ink_outline(arr)
    save_png(arr, "Slum_OilBarrels.png")

    # Checkpoint Booth (224x160 = 7m x 5m)
    arr = canvas(224, 160)
    draw_corrugated_panel(arr, 18, 134, 188, 25, base_rgb=(104, 98, 90), rust_rgb=(82, 76, 68), vert=False, seed=710)
    draw_corrugated_panel(arr, 26, 46, 172, 90, base_rgb=(134, 114, 88), rust_rgb=(112, 82, 58), vert=True, seed=711)
    for x in range(12, 212):
        ry = int(32 - (x - 12) * 0.04)
        draw_corrugated_panel(arr, x, ry, 2, 16, base_rgb=(122, 74, 48) if (x // 6) % 2 == 0 else (96, 58, 38), vert=False, seed=712)
    draw_corrugated_panel(arr, 42, 60, 84, 42, base_rgb=(24, 20, 18), vert=False, seed=713)
    draw_corrugated_panel(arr, 140, 62, 42, 74, base_rgb=(78, 74, 70), rust_rgb=(96, 62, 42), vert=True, seed=714)
    for sx, sy in [(22, 142), (44, 142), (66, 142), (88, 142), (32, 132), (54, 132), (76, 132)]:
        draw_sandbag(arr, sx, sy, 22, 12, seed=sx + sy)
    paint_sand_drift(arr, 10, 214, 159, max_h=8, seed=715)
    ink_outline(arr)
    save_png(arr, "Slum_CheckpointBooth.png")

    # Empty Shack A (224x144 = 7m x 4.5m)
    arr = canvas(224, 144)
    draw_corrugated_panel(arr, 18, 42, 188, 101, base_rgb=(118, 94, 68), rust_rgb=(124, 70, 44), vert=True, seed=720)
    draw_corrugated_panel(arr, 8, 28, 86, 16, base_rgb=(104, 62, 40), vert=False, seed=721)
    draw_corrugated_panel(arr, 114, 30, 98, 14, base_rgb=(96, 58, 38), vert=False, seed=722)
    draw_corrugated_panel(arr, 38, 72, 48, 71, base_rgb=(20, 16, 14), vert=True, seed=723)
    draw_corrugated_panel(arr, 122, 64, 60, 40, base_rgb=(20, 16, 14), vert=True, seed=724)
    paint_sand_drift(arr, 8, 216, 143, max_h=14, seed=725)
    ink_outline(arr)
    save_png(arr, "Slum_EmptyShack_A.png")

    # Empty Shack B (192x128 = 6m x 4m)
    arr = canvas(192, 128)
    draw_corrugated_panel(arr, 14, 42, 164, 85, base_rgb=(128, 102, 74), rust_rgb=(118, 68, 42), vert=True, seed=730)
    draw_corrugated_panel(arr, 6, 28, 174, 15, base_rgb=(98, 60, 40), vert=False, seed=731)
    draw_corrugated_panel(arr, 36, 66, 46, 61, base_rgb=(20, 16, 14), vert=True, seed=732)
    draw_corrugated_panel(arr, 112, 62, 42, 34, base_rgb=(20, 16, 14), vert=True, seed=733)
    paint_sand_drift(arr, 6, 186, 127, max_h=12, seed=734)
    ink_outline(arr)
    save_png(arr, "Slum_EmptyShack_B.png")


if __name__ == "__main__":
    gen_sky_and_backdrop()
    gen_ground_and_rim()
    gen_landmarks()
    print("Generated high-craft sepia slum pixel art successfully.")
