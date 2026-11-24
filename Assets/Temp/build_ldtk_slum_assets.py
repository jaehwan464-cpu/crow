import os
import math
import numpy as np
from PIL import Image
from scipy import ndimage

LDTK_TEX_DIR = r"G:\project_crow\crow\Assets\LDtk\Textures"
ENV_DIR = r"G:\project_crow\crow\Assets\Sprites\Environment"
SCRATCH_DIR = r"C:\Users\jaehw\.gemini\antigravity\brain\10a1220b-8a56-4610-9b96-40a386d9d11e\scratch"
os.makedirs(LDTK_TEX_DIR, exist_ok=True)
os.makedirs(ENV_DIR, exist_ok=True)
os.makedirs(SCRATCH_DIR, exist_ok=True)

TILE = 64  # 64x64 pixels per 1.0m tile (64 PPU -> matches 1024x571 reference pixel density 1:1!)


def hex_rgba(h):
    h = h.lstrip("#")
    return np.array([int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), 255], dtype=np.uint8)


def make_ramp(hex_list):
    return np.array([hex_rgba(h) for h in hex_list], dtype=np.uint8)


# ---------------------------------------------------------------------------
# Rich Multi-Tone Color Ramps (10-16 tones per material, warm desert grading)
# ---------------------------------------------------------------------------
C_INK = hex_rgba("#16110e")
C_INK_SOFT = hex_rgba("#241c17")

RAMP_SAND = make_ramp([
    "#2a1d13", "#39281b", "#4b3523", "#5e432c", "#725236", "#866241",
    "#9b734d", "#af855a", "#c29768", "#d2a978", "#e0ba8a", "#ecd0a2"
])

RAMP_CONCRETE = make_ramp([
    "#181412", "#241f1c", "#312b27", "#3f3833", "#4e463f", "#5e554d",
    "#6e645b", "#7f746a", "#908579", "#a29689", "#b4a89a", "#c7bbb0"
])

RAMP_SOIL = make_ramp([
    "#15100d", "#1f1813", "#2a211a", "#362a22", "#43342a",
    "#513f33", "#604b3d", "#705847", "#816653", "#937560"
])

RAMP_IRON = make_ramp([
    "#171311", "#231e1b", "#312b27", "#403934", "#504741",
    "#615750", "#73685f", "#85796f", "#988b80", "#ada094"
])

RAMP_RUST = make_ramp([
    "#1c110d", "#2e1a12", "#422417", "#582f1d", "#6f3b23",
    "#87482a", "#9e5632", "#b4673d", "#c87b4c", "#da9260"
])

RAMP_WOOD = make_ramp([
    "#18120d", "#271d15", "#38291e", "#4a3728", "#5d4632",
    "#71563e", "#85674b", "#9a7959", "#af8c69", "#c4a17b"
])

RAMP_OLIVE = make_ramp([
    "#171814", "#242620", "#33362d", "#43473b", "#54594a",
    "#666c5a", "#79806b", "#8d947d", "#a2aa90"
])

RAMP_SKY = make_ramp([
    "#362e26", "#42392f", "#4f4438", "#5c5042", "#695c4c", "#766856",
    "#837461", "#90806b", "#9c8c76", "#a89881", "#b4a38c", "#bfb097",
    "#cabba2", "#d4c5ad", "#ded0b8", "#e7dac3"
])


def sample_ramp(ramp, t_arr):
    """Map float array t in [0..1] to an (H, W, 4) RGBA image using micro-dithered ramp lookup."""
    n = len(ramp)
    h, w = t_arr.shape
    # Ordered + hash micro-jitter (+/- 0.35 step) prevents flat banding WITHOUT visible checkerboard!
    yy, xx = np.mgrid[0:h, 0:w]
    jitter = (((xx * 73 + yy * 151 + (xx ^ yy) * 37) & 255) / 255.0 - 0.5) * (0.65 / n)
    idx = np.clip(np.floor((t_arr + jitter) * (n - 0.001)).astype(np.int32), 0, n - 1)
    return ramp[idx]


def tileable_fbm(h, w, octaves=(1, 2, 4, 8), weights=(0.45, 0.28, 0.17, 0.10), seed=1):
    """Generate 2D periodic (horizontally & vertically seamless) multi-octave FBM noise in [0..1]."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    for freq, wt in zip(octaves, weights):
        gh, gw = max(2, freq * 2), max(2, freq * 2)
        grid = rng.random((gh, gw), dtype=np.float32)
        # Tile periodically via wrapping indices + bilinear interpolation
        fy = (yy / h) * gh
        fx = (xx / w) * gw
        iy0 = np.floor(fy).astype(np.int32) % gh
        ix0 = np.floor(fx).astype(np.int32) % gw
        iy1 = (iy0 + 1) % gh
        ix1 = (ix0 + 1) % gw
        ty = fy - np.floor(fy)
        tx = fx - np.floor(fx)
        ty = ty * ty * (3.0 - 2.0 * ty)
        tx = tx * tx * (3.0 - 2.0 * tx)
        v00 = grid[iy0, ix0]
        v10 = grid[iy0, ix1]
        v01 = grid[iy1, ix0]
        v11 = grid[iy1, ix1]
        val = (v00 * (1 - tx) + v10 * tx) * (1 - ty) + (v01 * (1 - tx) + v11 * tx) * ty
        acc += val * wt
    mn, mx = acc.min(), acc.max()
    return (acc - mn) / max(1e-5, mx - mn)


def voronoi_stones(h, w, n_pts=18, seed=10):
    """Periodic cellular Voronoi distance (f1, f2-f1 edge, and cell light directional gradient)."""
    rng = np.random.default_rng(seed)
    pts_y = rng.random(n_pts) * h
    pts_x = rng.random(n_pts) * w
    pts_tone = rng.random(n_pts) * 0.25 - 0.12
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    d1 = np.full((h, w), 1e9, dtype=np.float32)
    d2 = np.full((h, w), 1e9, dtype=np.float32)
    best_dy = np.zeros((h, w), dtype=np.float32)
    best_dx = np.zeros((h, w), dtype=np.float32)
    best_tone = np.zeros((h, w), dtype=np.float32)

    for py, px, pt in zip(pts_y, pts_x, pts_tone):
        dy = yy - py
        dx = xx - px
        dy = (dy + h * 0.5) % h - h * 0.5
        dx = (dx + w * 0.5) % w - w * 0.5
        dist = np.sqrt(dx * dx + dy * dy)
        mask1 = dist < d1
        d2 = np.where(mask1, d1, np.minimum(d2, dist))
        d1 = np.where(mask1, dist, d1)
        best_dy = np.where(mask1, dy, best_dy)
        best_dx = np.where(mask1, dx, best_dx)
        best_tone = np.where(mask1, pt, best_tone)

    edge = d2 - d1
    # Directional top-left lighting inside each stone cell
    light = (-best_dy * 0.7 - best_dx * 0.5) / max(1.0, (h / math.sqrt(n_pts)))
    return edge, np.clip(light + best_tone, -0.5, 0.5)


def add_ink_outline(tile, outline_col=C_INK):
    a = tile[:, :, 3] > 0
    padded = np.pad(a, 1, mode="constant", constant_values=False)
    nbr = padded[:-2, 1:-1] | padded[2:, 1:-1] | padded[1:-1, :-2] | padded[1:-1, 2:]
    border = nbr & (~a)
    out = tile.copy()
    out[border] = outline_col
    return out


def new_tile(h=TILE, w=TILE):
    return np.zeros((h, w, 4), dtype=np.uint8)


# ---------------------------------------------------------------------------
# 64x64 High-Density Tile Generators
# ---------------------------------------------------------------------------
def make_subsoil_tile(variant=0):
    """64x64 deeply textured sedimentary desert earth & embedded cobbles/rubble (seamless X & Y)."""
    fbm = tileable_fbm(TILE, TILE, octaves=(1, 2, 4, 8), weights=(0.38, 0.30, 0.20, 0.12), seed=100 + variant * 17)
    fine = tileable_fbm(TILE, TILE, octaves=(4, 8, 16), weights=(0.4, 0.35, 0.25), seed=200 + variant * 31)
    edge, stone_lit = voronoi_stones(TILE, TILE, n_pts=22, seed=300 + variant * 23)

    yy, xx = np.mgrid[0:TILE, 0:TILE].astype(np.float32)
    # Horizontal compressed strata waves (periodic in X and Y)
    strata = 0.5 + 0.5 * np.sin(2.0 * math.pi * (yy / 16.0) + np.sin(2.0 * math.pi * xx / 64.0) * 1.3 + fbm * 2.2)

    t = 0.28 + fbm * 0.34 + (fine - 0.5) * 0.18 + strata * 0.14
    # Embedded cobble stones where edge > 2.2
    is_stone = (edge > 2.4) & (fbm > 0.48)
    crevice = (edge >= 1.4) & (edge <= 2.4) & (fbm > 0.46)
    t = np.where(is_stone, np.clip(0.45 + stone_lit * 0.65 + fine * 0.15, 0.15, 0.92), t)
    t = np.where(crevice, t * 0.45, t)

    # Ensure exact wrap continuity on 2px borders so adjacent variants blend invisibly
    base_fbm = tileable_fbm(TILE, TILE, octaves=(1, 2, 4), weights=(0.5, 0.3, 0.2), seed=999)
    border_w = np.minimum(np.minimum(xx, TILE - 1 - xx), np.minimum(yy, TILE - 1 - yy)) / 6.0
    bw = np.clip(border_w, 0.0, 1.0)
    t = t * bw + (0.36 + base_fbm * 0.28) * (1.0 - bw)

    return sample_ramp(RAMP_SOIL, np.clip(t, 0.04, 0.94))


def carve_crack(t_arr, x0, y0, length, dx_bias=0.2, seed=1):
    rng = np.random.default_rng(seed)
    cx, cy = float(x0), float(y0)
    h, w = t_arr.shape
    for i in range(length):
        ix, iy = int(round(cx)) % w, int(round(cy))
        if 1 <= iy < h - 1:
            t_arr[iy, ix] = 0.05  # Dark crack crevice
            if ix + 1 < w:
                t_arr[iy, ix + 1] = min(0.95, t_arr[iy, ix + 1] + 0.22)  # Sunlit chipped edge!
            if iy + 1 < h:
                t_arr[iy + 1, ix] = min(0.95, t_arr[iy + 1, ix] + 0.18)
        cx += dx_bias + (rng.random() - 0.48) * 1.1
        cy += 0.75 + rng.random() * 0.45


def make_road_top_tile(variant=0, sand_dusted=False):
    """64x64 cracked concrete/asphalt street slab resting over detailed sedimentary subsoil."""
    tile = make_subsoil_tile(variant=variant % 4)
    fbm = tileable_fbm(TILE, TILE, octaves=(1, 2, 4, 8), weights=(0.35, 0.30, 0.20, 0.15), seed=500 + variant * 19)
    grit = tileable_fbm(TILE, TILE, octaves=(6, 12, 20), weights=(0.45, 0.35, 0.20), seed=600 + variant * 29)
    yy, xx = np.mgrid[0:TILE, 0:TILE].astype(np.float32)

    # Concrete slab thickness y=0..24 with irregular chipped bottom edge
    conc_t = np.zeros((TILE, TILE), dtype=np.float32)
    for y in range(28):
        # Vertical lighting gradient across concrete slab: bright top bevel -> weathered mid -> dark underside
        if y == 0:
            base_v = 0.02
        elif y <= 2:
            base_v = 0.86 - (y - 1) * 0.06
        elif y <= 6:
            base_v = 0.68 - (y - 3) * 0.03
        elif y <= 17:
            base_v = 0.54 - (y - 7) * 0.015
        else:
            base_v = 0.34 - (y - 18) * 0.03
        conc_t[y, :] = base_v + (fbm[y, :] - 0.5) * 0.22 + (grit[y, :] - 0.5) * 0.14

    # Expansion joint seams + chipped bevels
    jx = 32 if variant % 2 == 0 else (18 if variant == 1 else 46)
    conc_t[1:22, jx] = 0.08
    conc_t[2:21, jx - 1] = np.minimum(conc_t[2:21, jx - 1], 0.24)
    conc_t[1:22, (jx + 1) % TILE] = np.maximum(conc_t[1:22, (jx + 1) % TILE], 0.82)

    # Organic branching fractures
    carve_crack(conc_t, (jx + 14) % TILE, 2, 16, dx_bias=0.25, seed=710 + variant)
    carve_crack(conc_t, (jx + 41) % TILE, 4, 14, dx_bias=-0.3, seed=790 + variant)

    conc_rgba = sample_ramp(RAMP_CONCRETE, np.clip(conc_t, 0.0, 0.98))

    # Composite slab over subsoil with jagged chipped lower concrete lip + 5px cast AO shadow
    for x in range(TILE):
        wave = math.sin(2.0 * math.pi * x / 64.0) * 1.5 + (fbm[20, x] - 0.5) * 4.5
        lip_y = int(round(22 + wave))
        tile[:lip_y, x] = conc_rgba[:lip_y, x]
        tile[lip_y, x] = C_INK
        tile[0, x] = C_INK
        # Soft cast AO shadow directly under concrete slab lip onto subsoil
        for sy in range(1, 6):
            if lip_y + sy < TILE:
                fade = 0.45 + 0.55 * (sy / 6.0)
                tile[lip_y + sy, x, :3] = (tile[lip_y + sy, x, :3].astype(np.float32) * fade).astype(np.uint8)

    if sand_dusted:
        # Multi-layered golden desert sand drift across top of road slab
        sand_t = 0.52 + (fbm - 0.5) * 0.28 + (grit - 0.5) * 0.16
        for x in range(TILE):
            drift_h = int(round(9 + 4.0 * math.sin(2.0 * math.pi * x / 64.0 + variant * 1.2) + (fbm[4, x] - 0.5) * 4.0))
            drift_h = max(5, min(17, drift_h))
            tile[0, x] = C_INK
            for y in range(1, drift_h):
                yn = y / float(drift_h)
                sv = (0.90 - yn * 0.36) + (sand_t[y, x] - 0.5) * 0.22
                tile[y, x] = sample_ramp(RAMP_SAND, np.array([[np.clip(sv, 0.15, 0.96)]]))[0, 0]
            # Crisp dark shadow rim + scattered sand grains under drift edge
            tile[drift_h, x] = RAMP_SAND[2]
            if drift_h + 1 < 20 and grit[drift_h + 1, x] > 0.45:
                tile[drift_h + 1, x] = RAMP_SAND[5]

    return tile


def make_curb_tile(left_side=True):
    """64x64 heavy concrete retaining corner block (alpha=0 outside cliff!)."""
    t = make_road_top_tile(variant=0, sand_dusted=False)
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.45, 0.35, 0.20), seed=811)
    t[:, :4] = 0
    t[0, 4:] = C_INK
    t[:, 4] = C_INK
    # Massive vertical concrete corner quoin x=5..22
    for y in range(1, TILE):
        for x in range(5, 22):
            if x <= 7:
                v = 0.84
            elif x <= 18:
                v = 0.58 - (x - 8) * 0.015
            else:
                v = 0.26
            if y in (22, 44):
                v = 0.12  # Horizontal concrete block mortar joint
            elif y in (23, 45):
                v = 0.80
            v += (fbm[y, x] - 0.5) * 0.20
            t[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.05, 0.95)]]))[0, 0]
    t[1:, 22] = C_INK_SOFT
    # Rusted tie-rod bolts & rust drips
    for by in (12, 33, 53):
        t[by - 1:by + 2, 11:15] = RAMP_RUST[2]
        t[by, 12:14] = RAMP_IRON[7]
        for dy in range(2, 8):
            if by + dy < TILE:
                t[by + dy, 12] = RAMP_RUST[4]
    if not left_side:
        t = t[:, ::-1].copy()
    return t


def make_cliff_side_tile(left_side=True):
    """64x64 exposed vertical concrete retaining wall below a terrace curb."""
    t = make_subsoil_tile(variant=1)
    curb = make_curb_tile(left_side=True)
    # Copy the vertical concrete retaining pillar columns x=0..23
    t[:, :23] = curb[:, :23]
    t[0, 5:22] = RAMP_CONCRETE[5]
    if not left_side:
        t = t[:, ::-1].copy()
    return t


def make_stair_tile(right_up=True):
    """64x64 4-step heavy weathered concrete staircase with sand-drifted step corners."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.45, 0.35, 0.20), seed=905)
    for step in range(4):
        sx0 = step * 16
        sx1 = sx0 + 16
        sy = 48 - step * 16 if right_up else step * 16
        for y in range(sy, TILE):
            for x in range(sx0, sx1):
                dy = y - sy
                dx = (x - sx0) if right_up else (sx1 - 1 - x)
                if dy == 0 or dx == 0:
                    t[y, x] = C_INK
                elif dy <= 2:
                    v = 0.86 + (fbm[y, x] - 0.5) * 0.14
                    t[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.1, 0.96)]]))[0, 0]
                elif dx <= 2 and dy < 16:
                    v = 0.72 + (fbm[y, x] - 0.5) * 0.16
                    t[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.1, 0.96)]]))[0, 0]
                elif dy < 16:
                    v = 0.54 - dy * 0.012 + (fbm[y, x] - 0.5) * 0.22
                    t[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.08, 0.92)]]))[0, 0]
                else:
                    # Solid masonry foundation blocks under stairs
                    bm = ((y % 16 == 0) or ((x + (y // 16) * 16) % 32 == 0))
                    v = 0.16 if bm else (0.36 + (fbm[y, x] - 0.5) * 0.22)
                    t[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.05, 0.85)]]))[0, 0]
        # Wind-blown sand tucked into step corner crease
        if step > 0:
            cx_corner = sx0 if right_up else sx1 - 1
            cy_corner = sy + 15
            for sdx in range(6):
                for sdy in range(max(1, 4 - sdx // 2)):
                    px = cx_corner - sdx - 1 if right_up else cx_corner + sdx + 1
                    py = cy_corner - sdy
                    if 0 <= px < TILE and 0 <= py < TILE:
                        t[py, px] = RAMP_SAND[7 - sdy]
    return t


def make_oneway_deck_tile(kind="concrete", pos="mid", variant=0):
    """64x64 top-aligned (y=0..26) reinforced concrete & steel I-beam overpass or truss gantry."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.45, 0.35, 0.20), seed=1010 + variant * 13)
    if kind == "concrete":
        # Concrete top deck y=0..11 + rusted steel I-beam girder y=12..25
        for y in range(26):
            for x in range(TILE):
                if y in (0, 12, 25):
                    t[y, x] = C_INK
                elif y <= 2:
                    v = 0.86 + (fbm[y, x] - 0.5) * 0.14
                    t[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.1, 0.96)]]))[0, 0]
                elif y <= 11:
                    v = 0.62 - (y - 3) * 0.025 + (fbm[y, x] - 0.5) * 0.20
                    if x in (31, 32) and variant == 1:
                        v = 0.15
                    t[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.1, 0.95)]]))[0, 0]
                elif y in (13, 14, 23, 24):
                    # Steel I-beam top & bottom flanges
                    v = 0.68 if y in (13, 23) else 0.42
                    v += (fbm[y, x] - 0.5) * 0.18
                    use_rust = fbm[y, x] > 0.66
                    t[y, x] = sample_ramp(RAMP_RUST if use_rust else RAMP_IRON, np.array([[np.clip(v, 0.1, 0.9)]]))[0, 0]
                else:
                    # Recessed I-beam web y=15..22 with rivets & rust
                    v = 0.34 + (fbm[y, x] - 0.5) * 0.24
                    use_rust = fbm[y, x] > 0.55
                    t[y, x] = sample_ramp(RAMP_RUST if use_rust else RAMP_IRON, np.array([[np.clip(v, 0.08, 0.85)]]))[0, 0]
        # 3D riveted web stiffeners every 16px
        for rx in range(8, TILE, 16):
            t[15:23, rx] = RAMP_IRON[6]
            t[15:23, rx + 1] = C_INK_SOFT
            for ry in (16, 20):
                t[ry, rx - 3] = RAMP_IRON[8]
                t[ry + 1, rx - 3] = C_INK
                t[ry, rx + 4] = RAMP_IRON[8]
                t[ry + 1, rx + 4] = C_INK
        if pos == "left":
            t[:, :4] = 0
            t[0:26, 4] = C_INK
            t[1:25, 5:9] = RAMP_IRON[6]
            t[1:25, 9] = C_INK_SOFT
        elif pos == "right":
            return make_oneway_deck_tile("concrete", "left", variant)[:, ::-1].copy()
    else:
        # Industrial open-truss steel catwalk y=0..25
        for y in range(26):
            for x in range(TILE):
                if y in (0, 6, 21, 25):
                    t[y, x] = C_INK
                elif y in (1, 2):
                    t[y, x] = RAMP_IRON[8] if (x % 4 != 0) else RAMP_RUST[6]
                elif y in (3, 4, 5):
                    t[y, x] = RAMP_IRON[4] if (x + y) % 2 == 0 else RAMP_RUST[3]
                elif y in (22, 23, 24):
                    t[y, x] = RAMP_IRON[6] if y == 22 else RAMP_RUST[3]
        # Thick 3D Warren truss diagonals y=7..20
        for x in range(TILE):
            m = x % 16
            d1 = 7 + (m * 14) // 16
            d2 = 20 - (m * 14) // 16
            for dy in (-1, 0, 1):
                if 7 <= d1 + dy <= 20:
                    t[d1 + dy, x] = C_INK if dy == 1 else (RAMP_IRON[7] if dy == -1 else RAMP_RUST[5])
                if 7 <= d2 + dy <= 20:
                    t[d2 + dy, x] = C_INK if dy == 1 else (RAMP_IRON[6] if dy == -1 else RAMP_IRON[4])
            if m in (0, 15):
                t[7:21, x] = RAMP_IRON[5] if m == 0 else C_INK
        if pos == "left":
            t[:, :4] = 0
            t[0:26, 4] = C_INK
            t[1:25, 5:8] = RAMP_RUST[6]
        elif pos == "right":
            return make_oneway_deck_tile("gantry", "left", variant)[:, ::-1].copy()
    return t


def make_corrugated_wall(variant=0):
    """64x64 rich multi-tone corrugated metal siding with dented ribs, riveted patch plates, and rust drips."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(1, 2, 4, 8), weights=(0.35, 0.30, 0.20, 0.15), seed=1200 + variant * 37)
    rust_map = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=1300 + variant * 41)

    # 8px corrugated wave period (8 ribs per 64px tile -> seamless horizontal wrap!)
    for y in range(TILE):
        for x in range(TILE):
            # Subtle horizontal dent warps rib phase
            dent = (fbm[y, x] - 0.5) * 1.4
            phase = ((x + dent) % 8.0) / 8.0
            rib_light = 0.5 + 0.42 * math.sin(2.0 * math.pi * phase - 0.6)
            v = rib_light + (fbm[y, x] - 0.5) * 0.20
            # Vertical rust streak weighting (heavier near top/bottom seams)
            seam_prox = min(y, abs(y - 32), TILE - 1 - y) / 16.0
            is_rust = (rust_map[y, x] - seam_prox * 0.18) > 0.44
            ramp = RAMP_RUST if is_rust else RAMP_IRON
            t[y, x] = sample_ramp(ramp, np.array([[np.clip(v, 0.06, 0.94)]]))[0, 0]

    # Horizontal lapped sheet-metal seam at y=31..33 with rivets & cast shadow
    t[31, :] = C_INK
    t[32, :] = RAMP_IRON[7]
    t[33, :] = RAMP_RUST[3]
    for rx in range(4, TILE, 8):
        t[29:31, rx:rx + 2] = RAMP_IRON[8]
        t[30, rx:rx + 2] = C_INK

    # Overlapped riveted patchwork repair plate (different position per variant)
    px0, py0, pw, ph = (10, 8, 22, 18) if variant == 0 else (34, 38, 22, 18)
    for y in range(py0, py0 + ph):
        for x in range(px0, px0 + pw):
            if y in (py0, py0 + ph - 1) or x in (px0, px0 + pw - 1):
                t[y, x] = C_INK
            elif y == py0 + 1 or x == px0 + 1:
                t[y, x] = RAMP_RUST[7] if variant == 0 else RAMP_IRON[7]
            else:
                v = 0.48 + (fbm[y, x] - 0.5) * 0.25
                t[y, x] = sample_ramp(RAMP_RUST if variant == 0 else RAMP_IRON, np.array([[v]]))[0, 0]
    for rx in (px0 + 3, px0 + pw - 4):
        for ry in (py0 + 3, py0 + ph - 4):
            t[ry, rx] = RAMP_IRON[9]
            t[ry + 1, rx] = C_INK
    return t


def make_door_wall():
    t = make_corrugated_wall(variant=0)
    # Weathered timber frame x=10..53, y=6..63
    t[6:64, 10:54] = C_INK
    for y in range(7, 64):
        for x in range(11, 53):
            if x < 16 or x >= 48 or y < 12:
                # Timber frame posts & header lintel
                grain = 0.55 + 0.2 * math.sin(y * 0.4 + x * 1.3)
                if x in (11, 48) or y == 7:
                    grain = 0.82
                elif x in (15, 52) or y == 11:
                    grain = 0.22
                t[y, x] = sample_ramp(RAMP_WOOD, np.array([[np.clip(grain, 0.1, 0.92)]]))[0, 0]
            else:
                # Recessed doorway interior + half-open metal door leaf on right (x=30..47)
                if x < 30:
                    t[y, x] = RAMP_SOIL[0] if x > 18 else C_INK
                else:
                    rib = 0.35 + 0.25 * math.sin((x - 30) * 1.1)
                    t[y, x] = sample_ramp(RAMP_RUST if (x + y) % 7 < 3 else RAMP_IRON, np.array([[rib]]))[0, 0]
                    if x == 30:
                        t[y, x] = C_INK
                    elif x == 31:
                        t[y, x] = RAMP_IRON[6]
    # Concrete door threshold step at y=58..63
    t[58, 9:55] = C_INK
    t[59:61, 10:54] = RAMP_CONCRETE[8]
    t[61:64, 10:54] = RAMP_CONCRETE[4]
    return t


def make_window_wall():
    t = make_corrugated_wall(variant=1)
    # Recessed dark window frame x=10..53, y=12..48
    t[12:49, 10:54] = C_INK
    t[13:48, 11:53] = RAMP_WOOD[3]
    t[16:45, 14:50] = RAMP_SOIL[0]
    # Broken vertical iron bars inside window shadow
    for bx in (22, 32, 42):
        t[16:45, bx] = RAMP_IRON[3]
        t[16:45, bx + 1] = C_INK
    # 3 weathered wooden planks nailed across window with cast drop shadows
    for py0, tilt in [(17, 1), (28, -1), (38, 0)]:
        for x in range(7, 57):
            sy = py0 + ((x - 32) * tilt) // 18
            t[sy, x] = C_INK
            for dy in range(1, 7):
                grain = 0.68 - dy * 0.06 + 0.12 * math.sin(x * 0.35 + dy)
                t[sy + dy, x] = sample_ramp(RAMP_WOOD, np.array([[np.clip(grain, 0.15, 0.92)]]))[0, 0]
            t[sy + 7, x] = C_INK
            if sy + 8 < TILE:
                t[sy + 8, x, :3] = (t[sy + 8, x, :3].astype(np.float32) * 0.45).astype(np.uint8)
            if x in (12, 13, 50, 51):
                t[sy + 3:sy + 5, x] = C_INK
    return t


def make_bunker_wall():
    """64x64 heavy poured-concrete outer fortress wall with conduits, tie holes, and panel bevels."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(1, 2, 4, 8), weights=(0.35, 0.30, 0.20, 0.15), seed=1410)
    grit = tileable_fbm(TILE, TILE, octaves=(6, 12), weights=(0.6, 0.4), seed=1420)
    for y in range(TILE):
        for x in range(TILE):
            v = 0.48 + (fbm[y, x] - 0.5) * 0.22 + (grit[y, x] - 0.5) * 0.12
            # Panel seams at y=0, 31, 63 and x=0, 63
            if y in (0, 31) or x == 0:
                v = 0.12
            elif y in (1, 32) or x == 1:
                v = 0.78
            elif y in (30, 63) or x == 63:
                v = 0.22
            t[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.06, 0.92)]]))[0, 0]

    # Formwork tie-rod holes + rust stains
    for hx, hy in [(12, 10), (34, 10), (12, 22), (34, 22), (12, 42), (34, 42), (12, 54), (34, 54)]:
        t[hy:hy + 3, hx:hx + 3] = C_INK
        t[hy + 2, hx + 1:hx + 3] = RAMP_CONCRETE[8]
        for dy in range(3, 8):
            if hy + dy < TILE:
                t[hy + dy, hx + 1] = RAMP_RUST[3]

    # Heavy vertical steel conduit pipes at x=45..54
    for x in range(44, 55):
        if x in (44, 50, 54):
            t[:, x] = C_INK
        elif x in (45, 51):
            t[:, x] = RAMP_IRON[8]
        elif x in (46, 47, 52):
            t[:, x] = RAMP_IRON[5]
        else:
            t[:, x] = RAMP_RUST[3]
    for by in (14, 46):
        t[by:by + 4, 42:57] = RAMP_RUST[3]
        t[by, 42:57] = C_INK
        t[by + 3, 42:57] = C_INK
        t[by + 1, 43:56] = RAMP_IRON[7]
    return t


def make_booth_wall():
    t = make_corrugated_wall(variant=0)
    # Recessed armored control terminal + louver shutter
    t[10:50, 10:54] = C_INK
    t[11:49, 11:53] = RAMP_IRON[3]
    t[12, 12:52] = RAMP_IRON[7]
    # Glowing sage-green CRT radar screen x=15..37, y=16..36
    t[15:38, 14:39] = C_INK
    for y in range(16, 37):
        for x in range(15, 38):
            scan = 0.85 if (y % 3 == 0) else 1.0
            dist = math.sqrt(((x - 26) / 12.0) ** 2 + ((y - 26) / 11.0) ** 2)
            g = max(0.3, (1.05 - dist * 0.55) * scan)
            t[y, x] = np.array([int(75 * g), int(165 * g), int(130 * g), 255], dtype=np.uint8)
    # Louver vents on right x=41..50
    for vy in range(17, 45, 5):
        t[vy, 41:50] = C_INK
        t[vy + 1, 41:50] = RAMP_IRON[7]
        t[vy + 2, 41:50] = RAMP_RUST[3]
    return t


def make_roof_tile(pos="mid"):
    """64x64 sloped layered corrugated tin roof flush to y=63 (0px gap above walls!)."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.45, 0.35, 0.20), seed=1510)
    for x in range(TILE):
        top_y = 28
        if pos == "left":
            top_y = 46 - (x * 18) // TILE
        elif pos == "right":
            top_y = 28 + (x * 18) // TILE

        phase = (x % 8) / 8.0
        rib = 0.52 + 0.38 * math.sin(2.0 * math.pi * phase - 0.5)
        t[top_y, x] = C_INK
        t[top_y + 1, x] = RAMP_IRON[9]
        for y in range(top_y + 2, 57):
            v = rib - (y - top_y) * 0.006 + (fbm[y, x] - 0.5) * 0.22
            is_rust = fbm[y, x] > 0.52 or (y > 50 and x % 5 < 3)
            t[y, x] = sample_ramp(RAMP_RUST if is_rust else RAMP_IRON, np.array([[np.clip(v, 0.08, 0.94)]]))[0, 0]
        # Corrugated wavy eave lip + heavy timber fascia beam at y=57..63
        wave_eave = 56 + int(round(math.sin(2.0 * math.pi * phase)))
        t[wave_eave, x] = C_INK
        for y in range(wave_eave + 1, TILE - 1):
            t[y, x] = RAMP_WOOD[3] if y < 60 else RAMP_WOOD[1]
        t[TILE - 1, x] = C_INK
    if pos == "left":
        t[46:, 0] = C_INK
    elif pos == "right":
        t[46:, TILE - 1] = C_INK
    return t


def make_railing_tile(has_left_end=False):
    """64x64 weathered timber & scrap-iron deck railing reaching flush to y=63."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=1610)
    posts = [5, 32, 58] if has_left_end else [28, 58]
    for px in posts:
        for y in range(22, TILE):
            for x in range(px - 3, px + 4):
                rel = (x - (px - 3)) / 6.0
                v = 0.78 - rel * 0.52 + (fbm[y, x] - 0.5) * 0.16
                t[y, x] = sample_ramp(RAMP_WOOD, np.array([[np.clip(v, 0.1, 0.92)]]))[0, 0]
    x0 = 2 if has_left_end else 0
    for ry, rh in [(24, 6), (42, 5)]:
        for y in range(ry, ry + rh):
            for x in range(x0, TILE):
                rel = (y - ry) / float(rh)
                v = 0.82 - rel * 0.55 + (fbm[y, x] - 0.5) * 0.18
                t[y, x] = sample_ramp(RAMP_WOOD, np.array([[np.clip(v, 0.12, 0.94)]]))[0, 0]
        # Rusted iron strap brackets where rails cross posts
        for px in posts:
            t[ry + 1:ry + rh - 1, px - 2:px + 3] = RAMP_RUST[4]
            t[ry + 2, px] = RAMP_IRON[8]
    out = add_ink_outline(t)
    if not has_left_end:
        # Clear outline on x=0 and x=63 inside rail bars so horizontal tiling is seamless
        for ry, rh in [(24, 6), (42, 5)]:
            out[ry + 1:ry + rh - 1, 0] = t[ry + 1:ry + rh - 1, 0]
            out[ry + 1:ry + rh - 1, TILE - 1] = t[ry + 1:ry + rh - 1, TILE - 1]
    return out


def make_pillar_tile():
    """64x64 continuous heavy timber & riveted steel support column (x=21..42)."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=1710)
    for y in range(TILE):
        for x in range(21, 43):
            if x in (21, 42):
                t[y, x] = C_INK
            else:
                rel = abs(x - 29) / 12.0
                v = 0.76 - rel * 0.48 + 0.12 * math.sin(y * 0.25 + x) + (fbm[y, x] - 0.5) * 0.18
                t[y, x] = sample_ramp(RAMP_WOOD, np.array([[np.clip(v, 0.12, 0.92)]]))[0, 0]
    # Rusted steel gusset collar plates at top/bottom/mid
    for y0 in (0, 28, 56):
        for y in range(y0, min(TILE, y0 + 8)):
            for x in range(19, 45):
                if x in (19, 44) or y in (y0, min(TILE - 1, y0 + 7)):
                    t[y, x] = C_INK
                else:
                    v = 0.65 - (x - 19) / 36.0 + (fbm[y, x] - 0.5) * 0.2
                    t[y, x] = sample_ramp(RAMP_RUST if fbm[y, x] > 0.5 else RAMP_IRON, np.array([[v]]))[0, 0]
        for rx in (23, 39):
            if y0 + 3 < TILE:
                t[y0 + 3, rx] = RAMP_IRON[9]
                t[y0 + 4, rx] = C_INK
    return t


def make_ladder_tile():
    t = new_tile()
    for sx in (18, 42):
        t[:, sx] = C_INK
        t[:, sx + 1] = RAMP_IRON[8]
        t[:, sx + 2:sx + 4] = RAMP_RUST[5]
        t[:, sx + 4] = RAMP_IRON[2]
        t[:, sx + 5] = C_INK
    for ry in range(6, TILE, 16):
        t[ry, 23:43] = C_INK
        t[ry + 1, 23:43] = RAMP_IRON[8]
        t[ry + 2:ry + 4, 23:43] = RAMP_RUST[5]
        t[ry + 4, 23:43] = C_INK
    return t


def make_fence_tile(has_post=True):
    """64x64 fine woven chain-link fence with tubular steel frame & weathered rust."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=1810)
    # Tubular steel top rail y=8..13
    t[8, :] = C_INK
    t[9, :] = RAMP_IRON[8]
    t[10:12, :] = RAMP_IRON[5]
    t[12, :] = RAMP_RUST[3]
    t[13, :] = C_INK
    # Woven diamond chain-link wire mesh y=14..63 (8px diamond pitch)
    for y in range(14, TILE):
        for x in range(TILE):
            d1 = (x + y) % 8
            d2 = (x - y) % 8
            if d1 == 0 or d2 == 0:
                is_rust = (y > 46) or (fbm[y, x] > 0.62)
                if d1 == 0 and d2 == 0:
                    t[y, x] = RAMP_IRON[9]  # Wire knot glint
                else:
                    t[y, x] = RAMP_RUST[5] if is_rust else RAMP_IRON[6]
    if has_post:
        for y in range(5, TILE):
            t[y, 1] = C_INK
            t[y, 2:4] = RAMP_IRON[8]
            t[y, 4:7] = RAMP_IRON[5]
            t[y, 7] = RAMP_RUST[3]
            t[y, 8] = C_INK
        t[4, 1:9] = C_INK
    return t


def make_barrels_prop():
    """64x64 pair of detailed corroded 55-gallon steel oil drums with sand banked at base."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=1910)

    def drum(x0, y0, w, h, ramp_main, is_rusted=True):
        for y in range(y0, y0 + h):
            for x in range(x0, x0 + w):
                nx = (x - x0) / float(w - 1)
                # Cylindrical shading profile: core shadow on right, rim highlight on left
                cyl = math.sin(math.pi * (1.0 - nx) ** 0.85) * 0.72 + (0.22 if 0.12 < nx < 0.28 else 0.0)
                v = cyl + (fbm[y, x] - 0.5) * 0.22
                # Rolling ribs
                ry = y - y0
                if ry in (1, 2, h // 3, h // 3 + 1, (2 * h) // 3, (2 * h) // 3 + 1):
                    v = min(0.95, v + 0.22)
                elif ry in (h // 3 + 2, (2 * h) // 3 + 2):
                    v = max(0.08, v - 0.28)
                use_rust = is_rusted and (fbm[y, x] > 0.38 or ry > h - 8)
                t[y, x] = sample_ramp(RAMP_RUST if use_rust else ramp_main, np.array([[np.clip(v, 0.06, 0.94)]]))[0, 0]

    drum(6, 20, 24, 42, RAMP_RUST, is_rusted=True)
    drum(33, 22, 24, 40, RAMP_OLIVE, is_rusted=True)
    # Drift sand banked around bottom y=57..62
    for x in range(4, 60):
        sh = 59 + int(round(1.5 * math.sin(x * 0.22)))
        for y in range(sh, 63):
            t[y, x] = RAMP_SAND[8 if y == sh else 5]
    return add_ink_outline(t)


def make_crates_prop():
    """64x64 stacked wooden supply crates with plank grain, cross-bracing, and iron corners."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=2010)

    def crate(x0, y0, w, h):
        for y in range(y0, y0 + h):
            for x in range(x0, x0 + w):
                rx, ry = x - x0, y - y0
                frame = (rx < 4 or rx >= w - 4 or ry < 4 or ry >= h - 4)
                diag = abs(rx - ry) <= 2
                v = 0.66 if (frame or diag) else 0.48
                if ry == 1 or rx == 1:
                    v = 0.86
                elif ry == h - 2 or rx == w - 2 or (not frame and ry % 5 == 0):
                    v = 0.20
                v += (fbm[y % TILE, x % TILE] - 0.5) * 0.18
                t[y, x] = sample_ramp(RAMP_WOOD, np.array([[np.clip(v, 0.08, 0.94)]]))[0, 0]
                if rx in (0, w - 1) or ry in (0, h - 1):
                    t[y, x] = C_INK
        # Iron corner brackets
        for cx in (x0 + 1, x0 + w - 4):
            for cy in (y0 + 1, y0 + h - 4):
                t[cy:cy + 3, cx:cx + 3] = RAMP_IRON[4]
                t[cy + 1, cx + 1] = RAMP_IRON[8]

    crate(4, 30, 30, 32)
    crate(33, 34, 26, 28)
    crate(16, 6, 28, 25)
    return add_ink_outline(t)


def make_sandbags_props():
    """128x64 (2 tiles) multi-tier plump burlap sandbag barricade with fabric folds & sand drift."""
    wide = new_tile(TILE, TILE * 2)
    fbm = tileable_fbm(TILE, TILE * 2, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=2110)
    bags = [
        (8, 48, 30, 14), (36, 48, 32, 14), (66, 48, 32, 14), (96, 49, 24, 13),
        (16, 36, 32, 14), (46, 35, 34, 15), (78, 36, 30, 14),
        (28, 24, 32, 13), (58, 24, 30, 13),
        (42, 13, 28, 12),
    ]
    for bx, by, bw, bh in bags:
        for y in range(by, by + bh):
            for x in range(bx, bx + bw):
                nx = (x - bx) / float(bw - 1) * 2.0 - 1.0
                ny = (y - by) / float(bh - 1) * 2.0 - 1.0
                r2 = nx * nx * 0.85 + ny * ny
                if r2 > 1.08:
                    continue
                if r2 > 0.90:
                    wide[y, x] = C_INK
                else:
                    # 3D plump pillow lighting (bright top-left, deep crease bottom)
                    lit = 0.62 - ny * 0.32 - nx * 0.12 + (fbm[y, x] - 0.5) * 0.18
                    # Burlap center seam stitch
                    if abs(ny - 0.15) < 0.12 and (x % 3 == 0):
                        lit -= 0.18
                    wide[y, x] = sample_ramp(RAMP_SAND, np.array([[np.clip(lit, 0.12, 0.95)]]))[0, 0]
    return wide[:, :TILE].copy(), wide[:, TILE:].copy()


def make_pipe_props():
    """128x64 (2 tiles) heavy corroded industrial steel pipeline on concrete cradles."""
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.45, 0.35, 0.20), seed=2210)
    mid = new_tile()
    # Cylindrical pipe body y=20..52
    for y in range(20, 53):
        ny = (y - 20) / 32.0
        cyl = math.sin(math.pi * (1.0 - ny) ** 0.82) * 0.74 + (0.20 if 0.12 < ny < 0.28 else 0.0)
        for x in range(TILE):
            if y in (20, 52):
                mid[y, x] = C_INK
            else:
                v = cyl + (fbm[y, x] - 0.5) * 0.24
                is_rust = fbm[y, x] > 0.48 or (ny > 0.72 and x % 3 == 0)
                mid[y, x] = sample_ramp(RAMP_RUST if is_rust else RAMP_IRON, np.array([[np.clip(v, 0.06, 0.94)]]))[0, 0]

    # Heavy bolted flange collar at x=28..35
    for y in range(17, 56):
        for x in range(28, 36):
            if x in (28, 35) or y in (17, 55):
                mid[y, x] = C_INK
            else:
                ny = (y - 17) / 38.0
                v = 0.78 - ny * 0.55
                mid[y, x] = sample_ramp(RAMP_IRON, np.array([[np.clip(v, 0.1, 0.92)]]))[0, 0]
        if (y - 17) % 6 == 3:
            mid[y, 26:28] = RAMP_IRON[7]
            mid[y, 36:38] = RAMP_RUST[3]

    # Concrete saddle support piers at x=10..19 and x=44..53, y=50..63
    for sx in (10, 44):
        for y in range(50, TILE):
            for x in range(sx, sx + 10):
                if x in (sx, sx + 9) or y == TILE - 1:
                    mid[y, x] = C_INK
                else:
                    v = 0.65 - (x - sx) * 0.04 + (fbm[y, x] - 0.5) * 0.18
                    mid[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.1, 0.9)]]))[0, 0]

    cap = mid.copy()
    cap[:, :6] = 0
    for y in range(18, 55):
        cap[y, 6] = C_INK
        cap[y, 7:13] = RAMP_IRON[6] if y < 34 else RAMP_RUST[3]
        cap[y, 13] = C_INK
        if 22 <= y <= 50:
            cap[y, 8:12] = C_INK if y < 44 else RAMP_RUST[1]  # Hollow dark pipe mouth!
    return cap, mid


def make_generator_props():
    """128x64 (2 tiles) detailed diesel generator with muffler stack, louvers, gauges & caution stripes."""
    wide = new_tile(TILE, TILE * 2)
    fbm = tileable_fbm(TILE, TILE * 2, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=2310)
    # Main steel housing x=10..118, y=18..58
    for y in range(18, 59):
        for x in range(10, 118):
            ny = (y - 18) / 40.0
            v = 0.78 - ny * 0.50 + (fbm[y, x] - 0.5) * 0.20
            if y in (19, 20):
                v = 0.88
            use_rust = fbm[y, x] > 0.58 or y > 52
            wide[y, x] = sample_ramp(RAMP_RUST if use_rust else RAMP_OLIVE, np.array([[np.clip(v, 0.08, 0.92)]]))[0, 0]
    # Heavy steel skid base y=57..62
    wide[57:63, 6:122] = RAMP_IRON[3]
    wide[58, 7:121] = RAMP_IRON[7]
    # Exhaust muffler stack x=20..30, y=4..19
    for y in range(4, 19):
        for x in range(20, 30):
            v = 0.72 - (x - 20) * 0.06 + (fbm[y, x] - 0.5) * 0.2
            wide[y, x] = sample_ramp(RAMP_RUST, np.array([[np.clip(v, 0.1, 0.9)]]))[0, 0]
    # Recessed louver cooling bay x=38..84, y=26..48
    wide[26:49, 38:85] = C_INK
    wide[27:48, 39:84] = RAMP_IRON[2]
    for vx in range(42, 82, 5):
        wide[29:46, vx:vx + 3] = C_INK
        wide[29:46, vx + 3] = RAMP_IRON[6]
    # Control gauge panel & yellow-black hazard stripe x=88..112
    wide[26:42, 88:112] = C_INK
    wide[27:41, 89:111] = RAMP_IRON[4]
    wide[30:37, 92:99] = hex_rgba("#76b99a")
    for y in range(46, 52):
        for x in range(88, 113):
            wide[y, x] = hex_rgba("#d9a446") if ((x + y) // 4) % 2 == 0 else C_INK
    wide = add_ink_outline(wide)
    return wide[:, :TILE].copy(), wide[:, TILE:].copy()


def make_trash_prop():
    """64x64 scrap metal, half-buried rubber tire, tied salvage sacks & drifted sand."""
    t = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=2410)
    # Sand & rubble base mound y=36..62
    for y in range(34, 63):
        w = min(56, (y - 32) * 2 + 10)
        x0 = 32 - w // 2
        for x in range(x0, x0 + w):
            ny = (y - 34) / 28.0
            v = 0.68 - ny * 0.35 + (fbm[y, x] - 0.5) * 0.28
            ramp = RAMP_SAND if fbm[y, x] > 0.52 else (RAMP_RUST if fbm[y, x] < 0.28 else RAMP_IRON)
            t[y, x] = sample_ramp(ramp, np.array([[np.clip(v, 0.08, 0.92)]]))[0, 0]
    # Half-buried ribbed rubber tire emerging on left (center 22, 48, r_out=13, r_in=6)
    for y in range(33, 61):
        for x in range(8, 36):
            r = math.sqrt((x - 22) ** 2 + (y - 48) ** 2)
            if 6.0 <= r <= 13.0:
                ang = math.atan2(y - 48, x - 22)
                tread = 0.15 if int(round(ang * 8)) % 2 == 0 else 0.32
                t[y, x] = sample_ramp(RAMP_IRON, np.array([[tread]]))[0, 0]
    return add_ink_outline(t)


def make_pole_props():
    """Two 64x64 tiles: crooked weathered wooden utility pole with crossarms, insulators & dangling wires."""
    bot = new_tile()
    top = new_tile()
    fbm = tileable_fbm(TILE, TILE, octaves=(2, 4, 8), weights=(0.5, 0.3, 0.2), seed=2510)
    for tile_idx, arr in enumerate([bot, top]):
        y_start = 10 if tile_idx == 1 else 0
        for y in range(y_start, TILE):
            gy = y + (0 if tile_idx == 1 else TILE)
            px = 29 + gy // 24
            for dx in range(7):
                v = 0.78 - dx * 0.10 + (fbm[y, (px + dx) % TILE] - 0.5) * 0.18
                arr[y, px + dx] = sample_ramp(RAMP_WOOD, np.array([[np.clip(v, 0.12, 0.92)]]))[0, 0]
    # Crossarms + ceramic insulators + snapped cables on top tile
    for dx in range(-18, 19):
        cx = 32 + dx
        cy = 18 + dx // 10
        for dy in range(4):
            top[cy + dy, cx] = RAMP_WOOD[7 - dy]
    for ix in (16, 24, 40, 48):
        top[14:18, ix:ix + 3] = RAMP_CONCRETE[10]
    for t_step in range(28):
        wx1 = 16 - t_step // 4
        wy1 = 18 + t_step + (t_step * t_step) // 45
        if 0 <= wx1 < TILE and 0 <= wy1 < TILE:
            top[wy1, wx1] = C_INK
        wx2 = 48 + t_step // 5
        wy2 = 19 + t_step
        if 0 <= wx2 < TILE and 0 <= wy2 < TILE:
            top[wy2, wx2] = C_INK
    return add_ink_outline(bot), add_ink_outline(top)


def make_tileset():
    atlas = np.zeros((TILE * 16, TILE * 16, 4), dtype=np.uint8)

    def put(c, r, tile):
        atlas[r * TILE:(r + 1) * TILE, c * TILE:(c + 1) * TILE] = tile

    for c in range(4):
        put(c, 0, make_road_top_tile(variant=c, sand_dusted=False))
    put(4, 0, make_curb_tile(left_side=True))
    put(5, 0, make_curb_tile(left_side=False))
    for c in range(2):
        put(6 + c, 0, make_road_top_tile(variant=c, sand_dusted=True))

    for c in range(4):
        put(c, 1, make_subsoil_tile(variant=c))
    put(4, 1, make_cliff_side_tile(left_side=True))
    put(5, 1, make_cliff_side_tile(left_side=False))

    put(0, 2, make_stair_tile(right_up=True))
    put(1, 2, make_stair_tile(right_up=True))
    put(2, 2, make_stair_tile(right_up=False))
    put(3, 2, make_stair_tile(right_up=False))

    put(0, 3, make_oneway_deck_tile("concrete", "left", 0))
    put(1, 3, make_oneway_deck_tile("concrete", "mid", 0))
    put(2, 3, make_oneway_deck_tile("concrete", "mid", 1))
    put(3, 3, make_oneway_deck_tile("concrete", "right", 0))
    put(4, 3, make_oneway_deck_tile("gantry", "left", 0))
    put(5, 3, make_oneway_deck_tile("gantry", "mid", 0))
    put(6, 3, make_oneway_deck_tile("gantry", "mid", 1))
    put(7, 3, make_oneway_deck_tile("gantry", "right", 0))

    put(0, 4, make_corrugated_wall(0))
    put(1, 4, make_corrugated_wall(1))
    put(2, 4, make_door_wall())
    put(3, 4, make_window_wall())
    put(4, 4, make_bunker_wall())
    put(5, 4, make_booth_wall())

    put(0, 5, make_roof_tile("left"))
    put(1, 5, make_roof_tile("mid"))
    put(2, 5, make_roof_tile("right"))
    put(3, 5, make_railing_tile(has_left_end=True))
    put(4, 5, make_railing_tile(has_left_end=False))
    put(5, 5, make_pillar_tile())
    put(6, 5, make_ladder_tile())
    put(7, 5, make_fence_tile(has_post=True))
    put(8, 5, make_fence_tile(has_post=False))

    put(0, 6, make_barrels_prop())
    put(1, 6, make_crates_prop())
    sl, sr = make_sandbags_props()
    put(2, 6, sl)
    put(3, 6, sr)
    pl, pm = make_pipe_props()
    put(4, 6, pl)
    put(5, 6, pm)
    gl, gr = make_generator_props()
    put(6, 6, gl)
    put(7, 6, gr)
    put(8, 6, make_trash_prop())
    p_bot, p_top = make_pole_props()
    put(9, 6, p_bot)
    put(10, 6, p_top)

    def solid_icon(col_rgb):
        ic = new_tile()
        ic[8:56, 12:52, :3] = col_rgb
        ic[8:56, 12:52, 3] = 255
        ic[8:12, 12:52] = C_INK
        ic[52:56, 12:52] = C_INK
        ic[8:56, 12:16] = C_INK
        ic[8:56, 48:52] = C_INK
        return ic

    put(0, 7, solid_icon((40, 210, 245)))
    put(1, 7, solid_icon((220, 65, 55)))
    put(2, 7, solid_icon((85, 165, 95)))
    put(3, 7, solid_icon((225, 175, 55)))
    put(4, 7, solid_icon((230, 105, 40)))
    put(5, 7, solid_icon((165, 235, 95)))
    return atlas


# ---------------------------------------------------------------------------
# High-Density 1024px 64 PPU Parallax Panoramas (Rich Mid-Tones, Zero Bayer Grid!)
# ---------------------------------------------------------------------------
def build_sky_panorama():
    """1024x320 @ 64 PPU seamless multi-plane industrial skyline, volumetric smog clouds & sunbeams."""
    w, h = 1024, 320
    fbm_clouds = tileable_fbm(h, w, octaves=(1, 2, 4, 8), weights=(0.45, 0.30, 0.15, 0.10), seed=3100)
    fbm_detail = tileable_fbm(h, w, octaves=(4, 8, 16), weights=(0.5, 0.3, 0.2), seed=3200)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)

    # 1. Rich multi-tone cloudy smog sky + diagonal crepuscular sunbeams
    yn = yy / float(h - 1)
    sky_t = 0.88 - yn * 0.42 + (fbm_clouds - 0.5) * 0.24 + (fbm_detail - 0.5) * 0.08
    # Volumetric diagonal light shafts from top-left
    beam_coord = ((xx - yy * 0.72) % w) / float(w)
    beams = (
        np.exp(-((beam_coord - 0.18) / 0.065) ** 2) * 0.18 +
        np.exp(-((beam_coord - 0.54) / 0.080) ** 2) * 0.15 +
        np.exp(-((beam_coord - 0.82) / 0.055) ** 2) * 0.13
    ) * np.clip(1.0 - yn * 1.15, 0.0, 1.0)
    sky_t = np.clip(sky_t + beams, 0.28, 0.98)

    # 2. Plane 1 (Furthest misty industrial silhouettes: cooling towers, domes, blast furnaces)
    p1_top = np.full(w, h, dtype=np.int32)
    far_shapes = [
        (20, 155, 85, "gable"), (115, 130, 68, "dome"), (195, 148, 110, "saw"),
        (320, 122, 74, "cooling"), (410, 150, 96, "step"), (525, 128, 72, "dome"),
        (615, 144, 118, "saw"), (755, 124, 76, "cooling"), (850, 146, 92, "gable"),
        (950, 154, 70, "step")
    ]
    for bx, by, bw, kind in far_shapes:
        for dx in range(bw):
            x = (bx + dx) % w
            nx = dx / float(max(1, bw - 1))
            if kind == "gable":
                ty = by + int(abs(nx - 0.5) * 28)
            elif kind == "dome":
                ty = by + int(((nx - 0.5) * 2.0) ** 2 * 24)
            elif kind == "saw":
                ty = by + ((dx % 28) * 14) // 28
            elif kind == "cooling":
                # Hyperbolic cooling tower profile
                ty = by
            else:
                ty = by + (18 if nx > 0.55 else 0)
            p1_top[x] = min(p1_top[x], ty)

    # Tall tapered smokestacks + organic billowing FBM smoke plumes
    stacks = [(78, 56, 14), (248, 44, 16), (478, 62, 14), (696, 38, 18), (904, 58, 15)]
    for sx, sy, sw in stacks:
        for y in range(sy, h):
            taper = (y - sy) // 45
            for dx in range(-taper, sw + taper):
                x = (sx + dx) % w
                p1_top[x] = min(p1_top[x], sy)
        # Billowing wind-drifted smoke plume rising from stack mouth
        for kx in range(140):
            px = (sx + sw // 2 + kx) % w
            center_y = sy - 4 - int(kx * 0.36 + 5.0 * math.sin(kx * 0.08))
            rad = 6 + int(kx * 0.22)
            for dy in range(-rad, rad + 1):
                py = center_y + dy
                if 2 <= py < h - 20:
                    dist = abs(dy) / float(rad)
                    wisp = fbm_clouds[py, px] * (1.0 - dist * dist) * (1.0 - kx / 150.0)
                    if wisp > 0.24:
                        sky_t[py, px] = np.clip(sky_t[py, px] - wisp * 0.22, 0.32, 0.95)

    for x in range(w):
        ty = p1_top[x]
        if ty < h:
            for y in range(ty, h):
                haze = (y - ty) / float(max(1, h - ty))
                sky_t[y, x] = 0.36 + haze * 0.14 + (fbm_detail[y, x] - 0.5) * 0.04

    # 3. Plane 2 (Mid-distance refinery complexes, pipes, cranes & lattice power pylons)
    p2_top = np.full(w, h, dtype=np.int32)
    mid_shapes = [
        (36, 184, 104, "saw"), (166, 170, 88, "tower"), (290, 178, 118, "shed"),
        (446, 166, 94, "tower"), (578, 180, 112, "saw"), (734, 172, 96, "shed"),
        (868, 182, 110, "tower")
    ]
    for bx, by, bw, kind in mid_shapes:
        for dx in range(bw):
            x = (bx + dx) % w
            if kind == "saw":
                ty = by + ((dx % 32) * 14) // 32
            elif kind == "shed":
                ty = by + (dx * 16) // bw
            else:
                ty = by + (22 if (dx < 22 or dx > bw - 22) else 0)
            p2_top[x] = min(p2_top[x], ty)

    for x in range(w):
        ty = p2_top[x]
        if ty < h:
            for y in range(ty, h):
                v = 0.18 + ((y - ty) / float(max(1, h - ty))) * 0.16 + (fbm_detail[y, x] - 0.5) * 0.05
                if y == ty:
                    v = 0.10
                sky_t[y, x] = v

    # Overhead curved refinery pipelines & lattice transmission pylons
    for px0, py0, px1, py1 in [(125, 198, 185, 188), (395, 194, 465, 184), (675, 196, 755, 188), (960, 200, 1050, 192)]:
        for s in range(px1 - px0):
            x = (px0 + s) % w
            y = py0 - (14 if s > 16 else s)
            sky_t[y:y + 7, x] = 0.18
            sky_t[y, x] = 0.28
            sky_t[y + 6, x] = 0.08

    for px in (272, 628, 846):
        py_top = 114
        for y in range(py_top, 270):
            hw = 3 + (y - py_top) // 11
            sky_t[y, (px - hw) % w] = 0.16
            sky_t[y, (px + hw) % w] = 0.16
            if (y - py_top) % 14 == 0:
                for dx in range(-hw, hw + 1):
                    sky_t[y, (px + dx) % w] = 0.18
            # Cross-bracing diagonal inside pylon
            diag_x = -hw + (((y - py_top) % 14) * (2 * hw)) // 14
            sky_t[y, (px + diag_x) % w] = 0.22
        for ay in (py_top + 16, py_top + 38):
            for dx in range(-22, 23):
                sky_t[ay:ay + 2, (px + dx) % w] = 0.16

    # 4. Soft rising desert dust mist along lower horizon y=236..319 (smooth organic blend!)
    for y in range(230, h):
        mist = ((y - 230) / float(h - 230)) ** 1.35
        for x in range(w):
            m_val = np.clip(mist + (fbm_clouds[y, x] - 0.5) * 0.16, 0.0, 1.0)
            sky_t[y, x] = sky_t[y, x] * (1.0 - m_val) + 0.44 * m_val

    # Ensure top 24px (y=0..23) converge smoothly to 0.88 so Parallax_SkyUpperFill joins with 0px seam!
    for y in range(24):
        ut = 1.0 - (y / 24.0)
        ut = ut * ut * (3.0 - 2.0 * ut)
        sky_t[y, :] = sky_t[y, :] * (1.0 - ut) + (0.88 + (fbm_detail[y, :] - 0.5) * 0.04) * ut

    return sample_ramp(RAMP_SKY, np.clip(sky_t, 0.02, 0.98))


def build_mid_panorama():
    """1024x384 @ 64 PPU seamless desert slum midground: 12-tone dunes, shantytown, guard booth, buried bus & cables."""
    w, h = 1024, 384
    img = np.zeros((h, w, 4), dtype=np.uint8)
    fbm = tileable_fbm(h, w, octaves=(1, 2, 4, 8), weights=(0.40, 0.30, 0.18, 0.12), seed=4100)
    fine = tileable_fbm(h, w, octaves=(6, 12, 24), weights=(0.45, 0.35, 0.20), seed=4200)

    dune_back = np.zeros(w, dtype=np.int32)
    dune_front = np.zeros(w, dtype=np.int32)
    for x in range(w):
        th = 2.0 * math.pi * x / float(w)
        # Organic asymmetrical wind-carved dune ridges
        yb = 152 - 32 * math.sin(th * 2 + 0.3) - 14 * math.sin(th * 4 - 0.8) - 7 * math.cos(th * 7)
        yf = 204 - 28 * math.sin(th * 3 - 0.5) - 13 * math.cos(th * 5 + 1.1) - 6 * math.sin(th * 8)
        dune_back[x] = int(round(yb))
        dune_front[x] = int(round(yf))

    # Helper: detailed weathered corrugated shanty buildings behind dune crests (extend down to y=200 so dune clips base with 0 gap!)
    def paint_mid_shack(cx, roof_base_y, bw, bh, slope_dir=1, has_tower=False):
        extend_bot = 200
        for dx in range(bw):
            x = (cx + dx) % w
            roof_y = roof_base_y - bh + ((dx * 10) // bw if slope_dir > 0 else ((bw - dx) * 10) // bw)
            rib = 0.42 + 0.25 * math.sin(dx * 0.9)
            for y in range(roof_y, min(h, extend_bot)):
                if y in (roof_y, roof_y + 1) or dx in (0, bw - 1):
                    img[y, x] = C_INK_SOFT
                elif y <= roof_y + 7:
                    v = 0.58 + (fbm[y, x] - 0.5) * 0.22
                    img[y, x] = sample_ramp(RAMP_RUST if dx % 5 < 3 else RAMP_IRON, np.array([[v]]))[0, 0]
                else:
                    v = rib - (y - roof_y) * 0.003 + (fbm[y, x] - 0.5) * 0.20
                    use_rust = fbm[y, x] > 0.50
                    img[y, x] = sample_ramp(RAMP_RUST if use_rust else RAMP_IRON, np.array([[np.clip(v, 0.1, 0.85)]]))[0, 0]
        # Dark doorway & boarded window details
        for y in range(roof_base_y - 30, min(h, extend_bot)):
            for dx in range(bw // 2 - 7, bw // 2 + 7):
                img[y, (cx + dx) % w] = C_INK_SOFT if dx in (bw // 2 - 7, bw // 2 + 6) else RAMP_SOIL[1]
        if has_tower:
            for sx in (cx - 28, cx - 4):
                for y in range(roof_base_y - bh - 18, extend_bot):
                    img[y, sx % w] = C_INK_SOFT
                    img[y, (sx + 1) % w] = RAMP_WOOD[5]
            for sy in range(roof_base_y - bh - 18, extend_bot, 20):
                for dx in range(-28, 0):
                    img[sy:sy + 2, (cx + dx) % w] = RAMP_WOOD[4]

    paint_mid_shack(208, 156, 66, 56, slope_dir=1, has_tower=False)    # Ridge guard booth clearly above back dune
    paint_mid_shack(516, 154, 96, 68, slope_dir=-1, has_tower=True)    # Two-tier alley shantytown clearly visible
    paint_mid_shack(606, 164, 76, 56, slope_dir=1, has_tower=False)

    # Half-buried corroded transit bus tilted in sand dune (x=800..944)
    for dx in range(140):
        x = (800 + dx) % w
        tilt = dx // 12
        curve = 7 if (dx < 14 or dx > 128) else (3 if (dx < 22 or dx > 120) else 0)
        top_y = 118 + tilt + curve
        bot_y = 178 + tilt
        for y in range(top_y, min(h, bot_y)):
            ry = y - top_y
            if ry in (0, 1) or dx in (0, 139):
                img[y, x] = C_INK_SOFT
            elif ry <= 7:
                v = 0.72 - ry * 0.04 + (fbm[y, x] - 0.5) * 0.16
                img[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[v]]))[0, 0]
            elif 10 <= ry <= 28 and 12 <= dx <= 126 and (dx % 18) not in (0, 1, 2):
                # Hollow broken bus windows showing dusty sky haze behind
                img[y, x] = RAMP_SKY[6] if (dx + ry) % 11 != 0 else RAMP_IRON[6]
            elif ry in (30, 31, 42, 43):
                img[y, x] = RAMP_RUST[6]  # Corroded side trim ribs
            else:
                v = 0.42 - ry * 0.005 + (fbm[y, x] - 0.5) * 0.25
                img[y, x] = sample_ramp(RAMP_RUST if fbm[y, x] > 0.44 else RAMP_IRON, np.array([[np.clip(v, 0.1, 0.85)]]))[0, 0]

    # Paint Back Dunes with continuous 12-tone windward/leeward illumination
    for x in range(w):
        crest = dune_back[x]
        slope = (dune_back[(x + 8) % w] - dune_back[(x - 8) % w]) / 16.0
        img[crest, x] = RAMP_SAND[3]
        img[crest + 1, x] = RAMP_SAND[10 if slope <= 0 else 6]
        for y in range(crest + 2, h):
            depth = (y - crest) / 90.0
            # Continuous smooth directional slope lighting + wind-ripple micro-waves
            lit = 0.66 - slope * 0.26 - depth * 0.18 + (fbm[y, x] - 0.5) * 0.14 + (fine[y, x] - 0.5) * 0.08
            img[y, x] = sample_ramp(RAMP_SAND, np.array([[np.clip(lit, 0.18, 0.94)]]))[0, 0]

    # Leaning wooden utility poles + multi-strand catenary wires across dunes
    poles = [(108, 78, 102), (412, 68, 110), (740, 82, 104)]
    for px0, py0, ph in poles:
        for k in range(ph):
            px = (px0 + k // 14) % w
            py = py0 + k
            if py < h:
                img[py, px] = C_INK_SOFT
                img[py, (px + 1) % w] = RAMP_WOOD[7]
                img[py, (px + 2) % w] = RAMP_WOOD[5]
                img[py, (px + 3) % w] = RAMP_WOOD[2]
                img[py, (px + 4) % w] = C_INK_SOFT
        for cx in range(-16, 17):
            img[py0 + 10:py0 + 13, (px0 + cx) % w] = RAMP_WOOD[4]
            img[py0 + 10, (px0 + cx) % w] = C_INK_SOFT

    spans = [(108, 88, 414, 78), (414, 78, 742, 92), (742, 92, 108 + w, 88)]
    for x0, y0, x1, y1 in spans:
        span = x1 - x0
        for dx in range(span + 1):
            t = dx / float(span)
            sag = 34.0 * 4.0 * t * (1.0 - t)
            wy = int(round(y0 * (1.0 - t) + y1 * t + sag))
            wx = (x0 + dx) % w
            if 0 <= wy < h:
                img[wy, wx] = C_INK_SOFT
            wy2 = wy + int(round(12.0 * t * (1.0 - t))) + 5
            if 0 <= wy2 < h:
                img[wy2, wx] = RAMP_IRON[2]

    # Paint Front Dunes with crisp sunlit S-crests, curving slip-face ridge shadows & smooth 12-tone gradients
    for x in range(w):
        crest = dune_front[x]
        slope = (dune_front[(x + 12) % w] - dune_front[(x - 12) % w]) / 24.0
        img[crest, x] = RAMP_SAND[2]
        # Curving slip-face ridge line sweeps diagonally down-right from dune peaks
        for y in range(crest + 1, h):
            dy = y - crest
            # Gentle diagonal windward/leeward flow (NO high-freq horizontal y*0.24 caterpillar ovals!)
            flow_slope = (dune_front[(x - dy // 3 + 12) % w] - dune_front[(x - dy // 3 - 12) % w]) / 24.0
            if dy <= 3:
                lit = (0.93 if slope <= 0.05 else 0.56) - dy * 0.03
            else:
                # Smooth sigmoidal shadow transition across the leeward slip-face
                shade = math.tanh(flow_slope * 1.45) * 0.24
                lit = 0.66 - shade - (dy / 165.0) * 0.24 + (fbm[y, x] - 0.5) * 0.11 + (fine[y, x] - 0.5) * 0.05
            if y > 305:
                bt = (y - 305) / float(h - 1 - 305)
                bt = bt * bt * (3.0 - 2.0 * bt)
                target_base = 0.38 + (fine[y, x] - 0.5) * 0.06
                lit = lit * (1.0 - bt) + target_base * bt
            img[y, x] = sample_ramp(RAMP_SAND, np.array([[np.clip(lit, 0.14, 0.96)]]))[0, 0]

    return img


def build_factory_entrance_gate():
    """640x1280 (10m x 20m @ 64 PPU) towering monolithic industrial fortress facade rising off-screen."""
    w, h = 640, 1280
    portal_top = 704  # Lower 576px (9m) holds the blast gate; upper 704px (11m) towers straight past screen top!
    img = new_tile(h, w)
    fbm = tileable_fbm(h, w, octaves=(1, 2, 4, 8), weights=(0.38, 0.30, 0.20, 0.12), seed=6100)
    fine = tileable_fbm(h, w, octaves=(6, 12, 24), weights=(0.45, 0.35, 0.20), seed=6200)

    # 1. Monolithic poured-concrete facade rising continuously from y=1279 all the way up past y=0
    for y in range(h):
        # Upper altitude subtle warm dust-haze lift + deep base AO
        alt_haze = max(0.0, (portal_top - y) / float(portal_top)) * 0.14
        for x in range(w):
            v = 0.44 - (y / float(h)) * 0.12 + alt_haze + (fbm[y, x] - 0.5) * 0.20 + (fine[y, x] - 0.5) * 0.10
            # Recessed concrete formwork tiers every 128px vertically + monumental pier joints
            if (y % 128 == 0) or x in (0, w - 1, 148, 492):
                v = 0.10
            elif (y % 128 == 1) or x in (1, 149, 493):
                v = 0.72
            elif (y % 128 == 127):
                v = 0.22
            img[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.05, 0.92)]]))[0, 0]

    # Monumental recessed structural bays on upper superstructure (gives towering vertical rhythm!)
    for bay_x0, bay_x1 in [(28, 92), (176, 304), (336, 464), (548, 612)]:
        for y in range(0, portal_top - 24):
            for x in range(bay_x0, bay_x1):
                if x in (bay_x0, bay_x1 - 1):
                    img[y, x] = C_INK
                elif x <= bay_x0 + 3:
                    img[y, x] = RAMP_CONCRETE[2]
                elif x >= bay_x1 - 4:
                    img[y, x] = RAMP_CONCRETE[7]
                else:
                    v = 0.30 + (fbm[y, x] - 0.5) * 0.18 + max(0.0, (portal_top - y) / float(portal_top)) * 0.12
                    img[y, x] = sample_ramp(RAMP_CONCRETE, np.array([[np.clip(v, 0.06, 0.88)]]))[0, 0]
        # Horizontal structural cross-girders inside upper bays every 192px
        for gy in (128, 320, 512):
            img[gy:gy + 22, bay_x0:bay_x1] = RAMP_IRON[3]
            img[gy, bay_x0:bay_x1] = C_INK
            img[gy + 21, bay_x0:bay_x1] = C_INK
            img[gy + 2:gy + 5, bay_x0 + 1:bay_x1 - 1] = RAMP_IRON[7]
            for vx in range(bay_x0 + 8, bay_x1 - 8, 18):
                img[gy + 6:gy + 17, vx:vx + 4] = RAMP_RUST[4] if (vx + gy) % 3 == 0 else RAMP_IRON[5]

    # Colossal vertical exhaust conduits & steel buttress columns rising straight through the top (y=0..1279!)
    for cx0, cx1 in [(104, 144), (496, 536)]:
        for y in range(h):
            for x in range(cx0, cx1):
                nx = (x - cx0) / float(cx1 - cx0 - 1)
                v = 0.68 - nx * 0.45 + (fbm[y, x] - 0.5) * 0.20
                use_rust = fbm[y, x] > 0.56 or (y % 64 > 54)
                img[y, x] = sample_ramp(RAMP_RUST if use_rust else RAMP_IRON, np.array([[np.clip(v, 0.08, 0.90)]]))[0, 0]
                if x in (cx0, cx1 - 1):
                    img[y, x] = C_INK
        for by in range(48, h, 88):
            img[by:by + 10, cx0 - 4:cx1 + 4] = RAMP_IRON[4]
            img[by, cx0 - 4:cx1 + 4] = C_INK
            img[by + 9, cx0 - 4:cx1 + 4] = C_INK
            img[by + 3:by + 6, cx0 + 4] = RAMP_IRON[8]
            img[by + 3:by + 6, cx1 - 5] = RAMP_IRON[8]

    # Twin giant rooftop ventilation shafts & cooling louver banks in upper facade (y=160..300 & y=380..500)
    for vy0, vy1 in [(168, 290), (376, 488)]:
        for bx0, bx1 in [(188, 292), (348, 452)]:
            img[vy0:vy1, bx0:bx1] = C_INK
            img[vy0 + 2:vy1 - 2, bx0 + 2:bx1 - 2] = RAMP_IRON[2]
            for ly in range(vy0 + 8, vy1 - 8, 12):
                img[ly:ly + 4, bx0 + 6:bx1 - 6] = RAMP_IRON[6]
                img[ly + 4:ly + 7, bx0 + 6:bx1 - 6] = C_INK

    # High-altitude cantilevered maintenance catwalk & railing (y=632..676 -> ~9.5m above ground, adds human-scale depth!)
    for y in range(654, 676):
        img[y, 146:494] = RAMP_IRON[4] if y < 668 else RAMP_RUST[3]
        if y in (654, 675):
            img[y, 146:494] = C_INK
        elif y == 656:
            img[y, 147:493] = RAMP_IRON[8]
    # Catwalk handrail y=624..654
    img[624:628, 148:492] = RAMP_IRON[6]
    img[638:641, 148:492] = RAMP_IRON[5]
    img[624, 148:492] = C_INK
    img[627, 148:492] = C_INK
    for px in range(152, 492, 24):
        img[624:654, px:px + 4] = RAMP_IRON[6]
        img[624:654, px] = C_INK
        img[624:654, px + 3] = C_INK

    # Tiny lit control room slit-windows & high warning beacons at +10.5m and +16m altitude (sells massive building scale!)
    for wy, glow_col in [(584, "#d9a446"), (256, "#76b99a")]:
        for wx0 in (196, 368):
            img[wy:wy + 20, wx0:wx0 + 76] = C_INK
            img[wy + 3:wy + 17, wx0 + 3:wx0 + 73] = RAMP_IRON[2]
            for pane in range(wx0 + 6, wx0 + 70, 14):
                img[wy + 5:wy + 15, pane:pane + 9] = hex_rgba(glow_col)

    # Vertical safety maintenance ladder climbing up right facade pier (x=562..584, y=200..900)
    for y in range(200, 900):
        img[y, 562:566] = RAMP_IRON[6]
        img[y, 580:584] = RAMP_IRON[6]
        img[y, 562] = C_INK
        img[y, 583] = C_INK
        if (y - 200) % 18 < 4:
            img[y, 565:581] = RAMP_RUST[5] if y % 36 < 18 else RAMP_IRON[7]
            if (y - 200) % 18 == 0:
                img[y, 565:581] = C_INK

    # Multi-tier sagging heavy industrial power cables at y=460 & y=820
    for cy_off, thick in [(450, 3), (468, 2), (832, 3), (846, 2)]:
        for x in range(16, 624):
            t = (x - 16) / 608.0
            wy = int(round(cy_off + 28 * 4 * t * (1.0 - t)))
            for dy in range(thick):
                img[wy + dy, x] = C_INK if dy == thick - 1 else RAMP_IRON[2]

    # 2. Lower Blast Portal Header, Diagonal Hazard Chevrons & Floodlight Cones (x=148..492, y=870..942)
    hy0 = portal_top + 166
    hy1 = portal_top + 238
    for y in range(hy0, hy1):
        for x in range(148, 492):
            if y in (hy0, hy0 + 1, hy0 + 34, hy1 - 2, hy1 - 1) or x in (148, 491):
                img[y, x] = C_INK
            elif y < hy0 + 34:
                v = 0.56 - ((y - hy0 - 2) / 32.0) * 0.28 + (fbm[y, x] - 0.5) * 0.18
                img[y, x] = sample_ramp(RAMP_RUST if fbm[y, x] > 0.62 else RAMP_IRON, np.array([[v]]))[0, 0]
            else:
                diag = ((x + y) // 24) % 2 == 0
                wear = fbm[y, x]
                if wear > 0.72:
                    img[y, x] = RAMP_RUST[3]
                elif diag:
                    shade = 0.85 - ((y - hy0 - 34) / 36.0) * 0.30 + (fine[y, x] - 0.5) * 0.16
                    img[y, x] = np.clip(np.array([225, 168, 62, 255]) * shade, 20, 255).astype(np.uint8)
                else:
                    img[y, x] = RAMP_IRON[2] if wear < 0.45 else RAMP_IRON[3]

    # Floodlight lamps & volumetric light cones
    for lx in (176, 320, 464):
        img[hy0 + 6:hy0 + 28, lx - 14:lx + 14] = C_INK
        img[hy0 + 8:hy0 + 26, lx - 12:lx + 12] = RAMP_IRON[4]
        img[hy0 + 12:hy0 + 22, lx - 8:lx + 8] = hex_rgba("#76b99a") if lx == 320 else hex_rgba("#d9a446")
        for dy in range(1, 56):
            cone_hw = 10 + dy // 2
            alpha_l = (1.0 - dy / 56.0) * 0.16
            for dx in range(-cone_hw, cone_hw + 1):
                px, py = lx + dx, hy0 + 28 + dy
                if 148 < px < 492 and py < hy1 - 2:
                    tint = np.array([150, 220, 175] if lx == 320 else [235, 195, 110], dtype=np.float32)
                    img[py, px, :3] = np.clip(img[py, px, :3].astype(np.float32) * (1.0 - alpha_l) + tint * alpha_l, 0, 255).astype(np.uint8)

    # 3. Recessed Blast Door Jambs + Half-Raised Steel Shutter + Dark Factory Corridor (y=942..1279)
    shutter_bot = portal_top + 358
    for y in range(hy1, h):
        for x in list(range(156, 178)) + list(range(462, 484)):
            v = 0.58 - ((y - portal_top) / 576.0) * 0.22 + (fbm[y, x] - 0.5) * 0.18
            img[y, x] = sample_ramp(RAMP_RUST if fbm[y, x] > 0.58 else RAMP_IRON, np.array([[v]]))[0, 0]
            if x in (156, 177, 462, 483):
                img[y, x] = C_INK

        for x in range(178, 462):
            if y < shutter_bot:
                rib_y = (y - hy1) % 20
                if rib_y in (0, 19):
                    v = 0.10
                elif rib_y <= 4:
                    v = 0.68
                elif rib_y <= 14:
                    v = 0.45 - (rib_y - 5) * 0.02
                else:
                    v = 0.24
                v += (fbm[y, x] - 0.5) * 0.20
                use_rust = fbm[y, x] > 0.54 or (y > shutter_bot - 16)
                img[y, x] = sample_ramp(RAMP_RUST if use_rust else RAMP_IRON, np.array([[np.clip(v, 0.06, 0.88)]]))[0, 0]
                if y >= shutter_bot - 4:
                    img[y, x] = C_INK if y == shutter_bot - 1 else hex_rgba("#d9a446") if ((x // 14) % 2 == 0) else C_INK_SOFT
            else:
                base_col = np.array([18, 16, 15], dtype=np.float32)
                if 235 <= x <= 246 or 394 <= x <= 405:
                    base_col = np.array([34, 30, 27], dtype=np.float32)
                elif shutter_bot + 7 <= y <= shutter_bot + 52:
                    if (x % 24) < 3 or y in (shutter_bot + 10, shutter_bot + 47):
                        base_col = np.array([38, 34, 30], dtype=np.float32)
                if shutter_bot + 34 <= y <= shutter_bot + 40 and (256 <= x <= 264 or 376 <= x <= 384):
                    base_col = np.array([105, 175, 145], dtype=np.float32)
                if y < shutter_bot + 27:
                    base_col *= (y - shutter_bot) / 27.0
                img[y, x, :3] = np.clip(base_col, 8, 255).astype(np.uint8)
                img[y, x, 3] = 255

    # Keypad & card-reader terminal on left concrete pier
    ky0 = portal_top + 410
    img[ky0:ky0 + 52, 66:96] = C_INK
    img[ky0 + 2:ky0 + 50, 68:94] = RAMP_IRON[4]
    img[ky0 + 8:ky0 + 24, 72:90] = hex_rgba("#76b99a")
    for gy in (ky0 + 30, ky0 + 36, ky0 + 42):
        img[gy:gy + 3, 73:89] = RAMP_IRON[7]

    # Banked desert sand drifts hugging base of fortress portal corners
    for x in range(w):
        if 158 <= x <= 482:
            continue
        dist_edge = max(0, 158 - x) if x < 158 else max(0, x - 482)
        sh = int(round((h - 12) - min(22, dist_edge * 0.16) + (fbm[h - 26, x] - 0.5) * 6))
        sh = max(h - 40, min(h - 4, sh))
        img[sh, x] = RAMP_SAND[3]
        for y in range(sh + 1, h):
            v = 0.82 - (y - sh) * 0.015 + (fine[y, x] - 0.5) * 0.14
            img[y, x] = sample_ramp(RAMP_SAND, np.array([[np.clip(v, 0.25, 0.94)]]))[0, 0]

    return img


def build_fill_tile(mode="sand"):
    """128x128 @ 64 PPU seamless fill tiles matching panorama/ground edges."""
    h, w = 128, 128
    fine = tileable_fbm(h, w, octaves=(4, 8, 16), weights=(0.45, 0.35, 0.20), seed=5100)
    if mode == "sand":
        t = 0.38 + (fine - 0.5) * 0.07
        return sample_ramp(RAMP_SAND, np.clip(t, 0.1, 0.9))
    elif mode == "mist":
        t = 0.88 + (fine - 0.5) * 0.05
        return sample_ramp(RAMP_SKY, np.clip(t, 0.1, 0.98))
    else:
        out = np.zeros((h, w, 4), dtype=np.uint8)
        for r in range(2):
            for c in range(2):
                out[r * TILE:(r + 1) * TILE, c * TILE:(c + 1) * TILE] = make_subsoil_tile((r * 2 + c) % 4)
        return out


def main():
    tileset = make_tileset()
    Image.fromarray(tileset, mode="RGBA").save(os.path.join(LDTK_TEX_DIR, "Slum_Tileset.png"))

    mid_pano = build_mid_panorama()
    Image.fromarray(mid_pano, mode="RGBA").save(os.path.join(LDTK_TEX_DIR, "Slum_MidPanorama.png"))

    sky_pano = build_sky_panorama()
    Image.fromarray(sky_pano, mode="RGBA").save(os.path.join(ENV_DIR, "Slum_Il_SkyPanorama.png"))

    Image.fromarray(build_fill_tile("sand"), mode="RGBA").save(os.path.join(ENV_DIR, "Slum_Il_SandFill.png"))
    Image.fromarray(build_fill_tile("mist"), mode="RGBA").save(os.path.join(ENV_DIR, "Slum_Il_SkyMist.png"))
    Image.fromarray(build_fill_tile("ground"), mode="RGBA").save(os.path.join(ENV_DIR, "Slum_Il_GroundFill.png"))

    gate_img = build_factory_entrance_gate()
    Image.fromarray(gate_img, mode="RGBA").save(os.path.join(ENV_DIR, "Slum_FactoryEntranceGate.png"))
    Image.fromarray(gate_img, mode="RGBA").save(os.path.join(SCRATCH_DIR, "factory_gate_64ppu_preview.png"))

    # Inspection sheet in scratch
    chk = Image.new("RGBA", (1024, 1740), (28, 22, 18, 255))
    sky_im = Image.fromarray(sky_pano, mode="RGBA")
    mid_im = Image.fromarray(mid_pano, mode="RGBA")
    ts_im = Image.fromarray(tileset, mode="RGBA")
    chk.paste(sky_im, (0, 0), sky_im)
    chk.paste(mid_im, (0, 325), mid_im)
    chk.paste(ts_im, (0, 712), ts_im)
    chk.save(os.path.join(SCRATCH_DIR, "high_density_64ppu_preview.png"))
    print("Built 64 PPU high-density Slum_Tileset (1024x1024), Slum_MidPanorama (1024x384), Slum_Il_SkyPanorama (1024x320).")


if __name__ == "__main__":
    main()
