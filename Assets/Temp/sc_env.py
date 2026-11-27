from slum_px import *
from sc_props import rot_rect
from scipy.spatial import cKDTree

SKY_R = ramp(["#5a4d40", "#76665a", "#907d68", "#aa9479", "#c2ac8e", "#d8c6a6", "#eadcbd", "#f4e9cf"], 28)
HAZE = np.array([206, 190, 158], np.float32)


# ============================================================ ground tile (128 PPU concrete road + sand dusting + Voronoi subsoil, periodic in x)
def make_ground(seed=201):
    W, H = 1024, 512
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    rng = np.random.default_rng(seed)

    # 1. Seamless multi-scale FBM + organic sedimentary subsoil & scattered 128-PPU cobbles
    fbm = noise(H, W, 88, seed, octs=4)
    fine = noise(H, W, 14, seed + 1, octs=3)
    grit = noise(H, W, 4, seed + 2, octs=2)

    strata = 0.5 + 0.5 * np.sin(2.0 * math.pi * (Y / 42.0) + np.sin(2.0 * math.pi * X / 256.0) * 1.2 + fbm * 2.6)
    soil_h = (fbm - 0.5) * 4.2 + (fine - 0.5) * 2.4 + strata * 1.6 + (grit - 0.5) * 0.9
    soil_tone = (fbm - 0.5) * 0.22 + (fine - 0.5) * 0.12 + strata * 0.08 + micro(cv, seed + 3, 0.04)
    soil_tone += -0.26 * np.clip((Y - 70.0) / (H - 70.0), 0.0, 1.0)
    cv.part(m_rect(W, H, 0, 0, W, H), soil_h, P["sand_dark"], base=0.45, gain=1.70, tone=soil_tone, dither=0.72)

    # Embedded natural cobble stones & gravel pebbles (small, rounded, non-polygonal, wrapped cleanly in X)
    cobble_m = np.zeros((H, W), bool)
    cobble_h = cv.zeros()
    cobble_t = cv.zeros()
    for k in range(150):
        cx = rng.uniform(0, W)
        cy = rng.uniform(66, H - 14)
        rx = rng.uniform(7, 21)
        ry = rx * rng.uniform(0.52, 0.78)
        ang = rng.uniform(-0.35, 0.35)
        ctone = rng.uniform(-0.14, 0.12) - 0.22 * np.clip((cy - 70.0) / (H - 70.0), 0.0, 1.0)
        for off in (-W, 0, W):
            x0c = cx + off
            if x0c + rx * 1.5 < 0 or x0c - rx * 1.5 > W:
                continue
            ca, sa = math.cos(ang), math.sin(ang)
            dx_c = (X - x0c) * ca + (Y - cy) * sa
            dy_c = -(X - x0c) * sa + (Y - cy) * ca
            rr = np.sqrt((dx_c / rx) ** 2 + (dy_c / ry) ** 2)
            # Subtle organic pebble wobble from fine noise
            m_c = rr < (0.94 + (fine - 0.5) * 0.22)
            if not m_c.any():
                continue
            dome = np.clip(1.0 - rr * rr, 0.0, 1.0) * (3.2 + rx * 0.12)
            cobble_h = np.where(m_c, dome, cobble_h)
            cobble_t = np.where(m_c, ctone, cobble_t)
            cobble_m |= m_c

    cobble_rim = ndi.binary_dilation(cobble_m, structure=disk(2)) & ~cobble_m & (Y > 56)
    cv.rgb[cobble_rim] *= 0.58
    cv.part(cobble_m & (Y > 56), cobble_h + (grit - 0.5) * 0.8, P["sand_dark"],
            alt=P["concrete"], altmask=np.full((H, W), 0.25, np.float32),
            base=0.42, gain=1.65, tone=cobble_t + micro(cv, seed + 4, 0.05), outline=0.35, dither=0.68)

    # Fine branching dry soil fractures below the concrete slab
    sub_crk = np.zeros((H, W), bool)
    for k in range(14):
        cx = rng.uniform(0, W)
        pts = [(cx, rng.uniform(62, 220))]
        for _ in range(int(rng.integers(3, 6))):
            pts.append((pts[-1][0] + rng.uniform(-9, 9), pts[-1][1] + rng.uniform(12, 24)))
        for off in (-W, 0, W):
            sub_crk |= m_line(W, H, [(px + off, py) for px, py in pts], 1)
    cv.part(sub_crk & (Y > 56), None, P["sand_dark"], base=0.06, outline=0.0)

    # 2. Cracked concrete road slab at top (y = 0..~46px, jagged bottom lip + expansion joints)
    lip_x = np.arange(W, dtype=np.float32)
    lip_y = (
        45.0
        + 3.5 * np.sin(2.0 * math.pi * 4.0 * lip_x / W + 0.5)
        + 2.0 * np.sin(2.0 * math.pi * 11.0 * lip_x / W + 1.8)
        + (fbm[44, :] - 0.5) * 10.0
    ).astype(np.float32)
    slab_m = Y < lip_y[None, :]

    # Cast AO shadow directly below the overhanging concrete slab lip
    ao_band = (Y >= lip_y[None, :]) & (Y < lip_y[None, :] + 14.0)
    ao_fade = np.clip((Y - lip_y[None, :]) / 14.0, 0.0, 1.0)
    cv.rgb[ao_band] *= (0.42 + 0.58 * ao_fade[ao_band])[..., None]

    # Concrete height relief (top sunlit bevel -> weathered mid -> dark lower lip)
    conc_h = np.clip((5.0 - Y) * 0.65, 0.0, 3.0) - np.clip((Y - (lip_y[None, :] - 7.0)) * 0.7, 0.0, 5.0)
    conc_h += (fine - 0.5) * 2.0 + (grit - 0.5) * 1.1

    # Expansion joints every 128px (1m slabs)
    for jx in range(64, W, 128):
        conc_h += cv.groove_x(jx, 1.1, 3.6)

    # Branching organic concrete cracks across the slab
    slab_crk = np.zeros((H, W), bool)
    for k in range(14):
        cx = (k * 73.0 + rng.uniform(-12, 12)) % W
        pts = [(cx, 2.0)]
        dx_b = rng.uniform(-0.45, 0.45)
        for _ in range(int(rng.integers(5, 10))):
            pts.append((pts[-1][0] + dx_b * 6.0 + rng.uniform(-4.5, 4.5), pts[-1][1] + rng.uniform(4.0, 7.5)))
        for off in (-W, 0, W):
            slab_crk |= m_line(W, H, [(px + off, py) for px, py in pts], 2)
    slab_crk &= slab_m
    conc_h -= ndi.gaussian_filter(slab_crk.astype(np.float32), 0.65) * 4.5

    conc_tone = 0.24 * np.clip(1.0 - Y / 10.0, 0.0, 1.0) - 0.16 * np.clip((Y - 30.0) / 18.0, 0.0, 1.0)
    conc_tone += (fbm - 0.5) * 0.14 + micro(cv, seed + 5, 0.05) + blotch(cv, seed + 6, 0.06, 90)
    conc_tone = np.where(slab_crk, conc_tone - 0.28, conc_tone)

    cv.part(slab_m, conc_h, P["concrete"], alt=P["rust"], altmask=rust_mask(cv, seed + 7, 0.14, 0.85, 80),
            tone=conc_tone, base=0.52, gain=1.65, dither=0.65)

    # Crisp dark ink outline at bottom concrete lip & top ground edge
    lip_ink = (Y >= lip_y[None, :] - 1.5) & (Y <= lip_y[None, :] + 0.6)
    cv.rgb[lip_ink] = P["concrete"][0]
    cv.a |= slab_m

    # 3. Thin golden sand dusting along walkable road surface (crisp, clean, zero vertical ribs)
    sx = np.arange(W, dtype=np.float32)
    drift_h = (
        13.0
        + 5.5 * np.sin(2.0 * math.pi * 3.0 * sx / W + 0.9)
        + 2.8 * np.sin(2.0 * math.pi * 9.0 * sx / W + 2.1)
        + (fine[6, :] - 0.5) * 6.0
    )
    drift_h = np.clip(drift_h, 6.0, 24.0).astype(np.float32)
    sand_top_m = Y < drift_h[None, :]
    # Subtle grain scatter along lower edge of sand drift
    grain_m = (Y >= drift_h[None, :]) & (Y < drift_h[None, :] + 4.0) & (grit > 0.56)
    sand_dust_m = sand_top_m | grain_m
    sand_dust_h = np.clip((1.0 - Y / (drift_h[None, :] + 1.0)) * 3.2, 0.0, 3.2) + (grit - 0.5) * 0.65
    sand_dust_tone = 0.18 * np.clip(1.0 - Y / 7.0, 0.0, 1.0) - 0.12 * np.clip((Y - drift_h[None, :] + 4.0) / 5.0, 0.0, 1.0)
    sand_dust_tone += (fine - 0.5) * 0.14 + micro(cv, seed + 8, 0.04)
    cv.part(sand_dust_m, sand_dust_h, P["sand"], base=0.60, gain=1.45, tone=sand_dust_tone, dither=0.58)

    # 1px crisp dark outline at very top of ground (y = 0)
    cv.rgb[0, :, :] = P["sand_dark"][0]
    cv.a[0, :] = True
    return cv


# ============================================================ dry canal floor (cracked concrete)
def make_canal_floor(seed=211):
    W, H = 1024, 256
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    rng = np.random.default_rng(seed)
    n = 26
    pts = rng.random((n, 2)) * [W, H * 0.9]
    allp = np.concatenate([pts + [-W, 0], pts, pts + [W, 0]])
    tree = cKDTree(allp)
    q = np.stack([X.ravel(), Y.ravel()], 1)
    d, idx = tree.query(q, k=2)
    d1, d2 = d[:, 0].reshape(H, W), d[:, 1].reshape(H, W)
    cell = (idx[:, 0] % n).reshape(H, W)
    crack = (d2 - d1) < 3.2
    top_y = 22
    ys_ = np.full(W, top_y, np.float32) + (noise(1 + 1, W, 20, seed)[0] - 0.5) * 3
    surf = Y >= ys_[None, :]
    conc = surf & (Y < top_y + 56)
    soil = surf & ~conc
    ct = rng.random(n)
    Hh = (ct[cell] - 0.5) * 3.0 - crack * 4.0 + (noise(H, W, 8, seed + 1, octs=3) - 0.5) * 2.0
    # edge chipping near cracks
    Hh += -1.5 * smooth(3.2 + 3 - (d2 - d1), 0, 4)
    tone = (ct[cell] - 0.5) * 0.16 + micro(cv, seed + 2, 0.05) + blotch(cv, seed + 3, 0.08, 90)
    # dark water stain bands, crack darkening
    tone += -0.12 * (crack)
    cv.part(conc, Hh, P["concrete"], alt=P["rust"], altmask=rust_mask(cv, seed + 4, 0.18, 0.8, 70), tone=tone, base=0.5, gain=1.9, outline=0.0,
            ao=0.5, dither=0.7)
    # sand filling the cracks / edges
    sandy = conc & ((crack & (noise(H, W, 14, seed + 5) > 0.35)) | (noise(H, W, 40, seed + 6, octs=3) > 0.80))
    cv.part(sandy, (noise(H, W, 4, seed + 7) - 0.5) * 1.2, P["sand"], base=0.55, gain=1.6, tone=micro(cv, seed + 8, 0.05), outline=0, dither=0.6)
    cv.part(soil, (noise(H, W, 10, seed + 9, octs=3) - 0.5) * 3, P["sand_dark"], base=0.35, gain=1.9,
            tone=-0.25 * np.clip((Y - 80) / 176, 0, 1) + micro(cv, seed + 10, 0.04), dither=0.75)
    # ink line along the top surface
    topline = conc & ~shift(conc, 0, 1)
    cv.rgb[topline] *= 0.55
    return cv


def make_canal_wall(seed=221):
    W, H = 96, 512
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    wall = m_rect(W, H, 0, 0, W, H)
    Hh = (noise(H, W, 40, seed, octs=3) - 0.5) * 6
    for gy in range(0, H, 128):
        Hh += cv.groove_y(gy + 2, 1.2, 3.2)
    Hh += cv.groove_x(0, 1.0, 2.0)
    crk = np.zeros((H, W), bool)
    rng = np.random.default_rng(seed)
    for _ in range(4):
        x0_ = rng.uniform(10, 86)
        pts = [(x0_, rng.uniform(0, 400))]
        for s in range(6):
            pts.append((pts[-1][0] + rng.uniform(-6, 6), pts[-1][1] + rng.uniform(18, 40)))
        crk |= m_line(W, H, pts, 2)
    Hh -= ndi.gaussian_filter(crk.astype(np.float32), 0.6) * 5
    tone = -0.14 * smooth(1 - np.abs((Y - 250) / 70.0), 0, 1) + blotch(cv, seed + 1, 0.08, 60) + micro(cv, seed + 2, 0.05)
    cv.part(wall, Hh, P["concrete"], alt=P["rust"], altmask=rust_mask(cv, seed + 3, 0.2, 1.0, 50), tone=tone, base=0.5, gain=1.9, outline=0.0, ao=0.4)
    cv.part(crk, None, P["concrete"], base=0.08, outline=0)
    return cv


# ============================================================ background helpers
class BgLayer:
    def __init__(self, W, H, seed):
        self.cv = Cv(W, H)
        self.W, self.H = W, H
        cv = self.cv
        self.T = blotch(cv, seed, 0.07, 160) + micro(cv, seed + 1, 0.035)
        self.RM = rust_mask(cv, seed + 2, 0.30, 0.6, 100)
        self.mic = (noise(H, W, 3, seed + 3, octs=2) - 0.5)
        self.zero = cv.zeros()

    def part(self, mask, Hh=None, pal="iron", rust=True, base=0.5, gain=1.8, bevel=3, bevel_amp=2.5, outline=0.5, shadow=None,
             tone=0.0, dither=0.7, alt="rust", ao=0.0, edge_hi=0.0):
        if mask is None or not mask.any():
            return
        Hh = (self.zero if Hh is None else Hh) + self.mic * 0.45
        self.cv.part(mask, Hh, P[pal], alt=(P[alt] if rust else None), altmask=(self.RM if rust else None), tone=self.T + tone, base=base, gain=gain,
                     bevel=bevel, bevel_amp=bevel_amp, outline=outline, shadow=shadow, dither=dither, ao=ao, edge_hi=edge_hi)


def composite(dst, src, haze, vgrad=0.0):
    a = src.a
    if not a.any():
        return
    H, W = src.h, src.w
    h = haze + (1 - haze) * vgrad * (src.Y / H) ** 2
    h = np.clip(h, 0, 1)[..., None] if not np.isscalar(h) else h
    col = src.rgb * (1 - h) + HAZE * h
    dst.rgb[a] = col[a]
    dst.a |= a


def cyl(cv, x0, x1, k=0.3):
    cx, r = (x0 + x1) / 2, (x1 - x0) / 2
    dx = np.clip((cv.X - cx) / max(r, 1), -1, 1)
    return (np.sqrt(1 - dx * dx) * r * k).astype(np.float32)


def smoke_plume(L, x, y, length, rise, seed, w0=26, w1=140, pal="smoke", dens=1.0):
    W, H = L.W, L.H
    cv = L.cv
    base_n = noise(H, W, 46, seed, octs=4)
    n2 = noise(H, W, 16, seed + 1, octs=3)
    t = np.clip((cv.X - x) / length, 0, 1.25)
    cy = y - rise * (t ** 0.8) * 1.0
    cy = cy + np.sin(t * 7 + seed) * 10
    hw = w0 + (w1 - w0) * t
    d = 1.0 - np.abs(cv.Y - cy) / hw
    mask = (cv.X >= x - 6) & (t < 1.0)
    fade_out = smooth(1.0 - t, 0.0, 0.42) * smooth(t, 0.0, 0.03)
    v = np.clip(d, 0, 1) * fade_out * (0.4 + base_n * 0.9) * (0.7 + n2 * 0.5) * dens
    v = np.clip(v * 1.75, 0, 1) * mask
    lv = np.floor(v * 4 + (cv.bay - 0.5) * 0.9 + 0.5)
    keep = (lv >= 1) & ~((lv == 1) & (cv.bay > 0.5))
    shade = np.clip(0.55 - (base_n - 0.5) * 0.9 + (n2 - 0.5) * 0.4 - t * 0.2 + 0.1, 0, 1)
    nr = len(P[pal])
    idx = np.clip(np.floor(shade * (nr - 1) + (cv.bay - 0.5) * 0.8 + 0.5), 0, nr - 1).astype(int)
    cv.rgb[keep] = P[pal][idx][keep]
    cv.a |= keep


# ---- far industrial silhouettes
def chimney(L, x, base, wb, wt, h, seed, bands=True):
    cv = L.cv
    W, H = L.W, L.H
    pts = [(x - wb / 2, base), (x - wt / 2, base - h), (x + wt / 2, base - h), (x + wb / 2, base)]
    m = m_poly(W, H, pts)
    hw = (wb + (wt - wb) * ((base - cv.Y) / h)) / 2
    dx = np.clip((cv.X - x) / np.maximum(hw, 1), -1, 1)
    Hh = (np.sqrt(1 - dx * dx) * hw * 0.5).astype(np.float32)
    tone = np.where(((base - cv.Y) // 120) % 2 == 0, 0.08, -0.1) if bands else 0.0
    L.part(m, Hh, "concrete", rust=True, base=0.5, gain=1.8, bevel=0, outline=0.5, tone=tone, ao=0.3)
    rim = m_rect(W, H, x - wt / 2 - 6, base - h - 14, x + wt / 2 + 6, base - h + 6)
    L.part(rim, None, "iron", rust=True, base=0.45, bevel=3, bevel_amp=3, outline=0.6)
    # caged ladder strip
    lad = m_rect(W, H, x + wb * 0.18, base - h + 20, x + wb * 0.18 + 5, base)
    lad = m_poly(W, H, [(x + hw_ * 0.5, y) for hw_, y in []]) if False else lad
    L.part(lad & m, None, "iron", rust=False, base=0.25, bevel=0, outline=0)


def cooling_tower(L, x, base, w, h, seed):
    cv = L.cv
    W, H = L.W, L.H
    ys = np.linspace(base - h, base, 80)
    pts_l, pts_r = [], []
    for y in ys:
        t = (base - y) / h
        hw = w / 2 * (0.62 + 0.38 * ((t - 0.62) * 1.9) ** 2)
        pts_l.append((x - hw, y))
        pts_r.append((x + hw, y))
    m = m_poly(W, H, pts_l + pts_r[::-1])
    hw_arr = np.zeros(H, np.float32)
    for i in range(len(ys) - 1):
        hw_arr[int(ys[i]):int(ys[i + 1]) + 1] = abs(pts_r[i][0] - x)
    dx = np.clip((cv.X - x) / np.maximum(hw_arr[:, None], 1), -1, 1)
    Hh = (np.sqrt(1 - dx * dx) * w * 0.12).astype(np.float32)
    ribs = tri((cv.X - x) / 14.0) * 1.2
    L.part(m, Hh + ribs, "concrete", rust=True, base=0.5, gain=1.8, bevel=0, outline=0.5, tone=-0.05 * ((base - cv.Y) / h), ao=0.3)
    rim = m_rect(W, H, x - w * 0.34, base - h - 6, x + w * 0.34, base - h + 8)
    L.part(rim, None, "concrete", rust=False, base=0.6, bevel=2, bevel_amp=2, outline=0.5)


def tank(L, x, base, w, h, seed):
    cv = L.cv
    W, H = L.W, L.H
    body = m_rect(W, H, x - w / 2, base - h, x + w / 2, base)
    dome = m_ell(W, H, x, base - h, w / 2, h * 0.16) & (cv.Y <= base - h + 2)
    m = body | dome
    Hh = cyl(cv, x - w / 2, x + w / 2, 0.35)
    for k in range(1, 4):
        Hh += cv.groove_y(base - h + k * h / 4, 1.1, 2.2)
    L.part(m, Hh, "iron", rust=True, base=0.5, gain=1.8, bevel=0, outline=0.55, ao=0.3)
    # spiral stair
    for k in range(7):
        y0 = base - k * h / 7
        st = m_line(W, H, [(x + w / 2 - 8, y0), (x - w / 2 + 8, y0 - h / 7 * 0.9)], 4)
        L.part(st & m, None, "iron", rust=False, base=0.3, bevel=0, outline=0)


def pipe_rack(L, x, base, length, h, seed):
    W, H = L.W, L.H
    cv = L.cv
    rng = np.random.default_rng(seed)
    cols = np.zeros((H, W), bool)
    for cx in range(int(x), int(x + length), 150):
        cols |= m_rect(W, H, cx, base - h, cx + 12, base)
        cols |= m_line(W, H, [(cx + 6, base), (cx + 150, base - h)], 6) if cx + 150 <= x + length else np.zeros((H, W), bool)
    L.part(cols, None, "iron", rust=True, base=0.45, bevel=3, bevel_amp=2.5, outline=0.55)
    for k in range(4):
        py = base - h + 12 + k * 26
        pm = m_rect(W, H, x, py, x + length, py + 18)
        Hh = np.zeros((H, W), np.float32)
        dy = np.clip((cv.Y - (py + 9)) / 9.0, -1, 1)
        Hh += np.sqrt(1 - dy * dy) * 6
        for fx in range(int(x) + 60, int(x + length), 150):
            Hh += cv.groove_x(fx, 1.2, 2.5)
        L.part(pm, Hh, "iron" if k % 2 == 0 else "iron_blue", rust=True, base=0.5, gain=1.8, bevel=0, outline=0.5)
    # vertical riser stacks
    for k in range(2):
        vx = x + length * (0.25 + 0.5 * k) + rng.uniform(-20, 20)
        vm = m_rect(W, H, vx, base - h - 80, vx + 22, base - h + 40)
        L.part(vm, cyl(cv, vx, vx + 22, 0.5), "iron", rust=True, base=0.5, bevel=0, outline=0.55)


def warehouse(L, x, base, w, h, seed, saw=True):
    W, H = L.W, L.H
    cv = L.cv
    rng = np.random.default_rng(seed)
    body = m_rect(W, H, x, base - h, x + w, base)
    Hh = corrugation(cv, x, 12, 1.8)
    L.part(body, Hh, "iron" if seed % 2 else "wood_gray", rust=True, base=0.46, gain=1.7, bevel=2, bevel_amp=2, outline=0.55, ao=0.3)
    if saw:
        n = max(2, int(w // 120))
        for k in range(n):
            x0_ = x + k * w / n
            roof = m_poly(W, H, [(x0_, base - h), (x0_, base - h - 46), (x0_ + w / n, base - h)])
            L.part(roof, corrugation(cv, x0_, 12, 1.8), "iron", rust=True, base=0.48, bevel=2, bevel_amp=2, outline=0.55)
    # window strip
    for k in range(int(w // 70)):
        wx = x + 24 + k * 70
        if wx + 40 > x + w - 10:
            break
        wm = m_rect(W, H, wx, base - h + 30, wx + 40, base - h + 58)
        L.part(wm, None, "interior", rust=False, base=0.42, bevel=0, outline=0.5)
    # big door
    dm = m_rect(W, H, x + w * 0.62, base - h * 0.55, x + w * 0.62 + 90, base)
    L.part(dm, None, "interior", rust=False, base=0.36, bevel=0, outline=0.6)


def lattice_tower(L, x, base, h, w, seed):
    W, H = L.W, L.H
    m = np.zeros((H, W), bool)
    m |= m_line(W, H, [(x - w / 2, base), (x - 8, base - h)], 7) | m_line(W, H, [(x + w / 2, base), (x + 8, base - h)], 7)
    n = 9
    for k in range(n):
        y0 = base - h * k / n
        y1 = base - h * (k + 1) / n
        w0 = w / 2 * (1 - k / n) + 8 * k / n
        w1 = w / 2 * (1 - (k + 1) / n) + 8 * (k + 1) / n
        m |= m_line(W, H, [(x - w0, y0), (x + w1, y1)], 4) | m_line(W, H, [(x + w0, y0), (x - w1, y1)], 4) | m_line(W, H, [(x - w0, y0), (x + w0, y0)], 4)
    L.part(m, None, "iron", rust=True, base=0.45, bevel=2, bevel_amp=2, outline=0.55)
    arm = m_line(W, H, [(x - 60, base - h + 10), (x + 60, base - h + 10)], 6) | m_line(W, H, [(x - 46, base - h + 60), (x + 46, base - h + 60)], 6)
    L.part(arm, None, "iron", rust=False, base=0.42, bevel=2, bevel_amp=2, outline=0.55)


def make_sky(seed=301):
    W, H = 4096, 1280
    cv = Cv(W, H)
    t = cv.Y / H
    v = 0.14 + 0.66 * smooth(t, 0.0, 1.0) ** 0.85
    bands = noise(H, W, (240, 1024), seed, octs=3)
    v += (bands - 0.5) * 0.24 * (0.35 + t)
    v += (noise(H, W, (36, 128), seed + 1, octs=3) - 0.5) * 0.09
    # Horizontally periodic diagonal god-rays from top-left to bottom-right
    u = ((cv.X - cv.Y * 0.65) % W) / W
    ray_wave = (
        0.50 * np.sin(2 * math.pi * 3 * u + 0.4)
        + 0.32 * np.sin(2 * math.pi * 7 * u + 1.9)
        + 0.18 * np.sin(2 * math.pi * 13 * u + 3.1)
    )
    rays = smooth(ray_wave, 0.15, 0.88)
    v += rays * (1.0 - 0.45 * t) * 0.15
    sun_u = np.sin(math.pi * ((cv.X / W - 0.18) % 1.0))
    v += 0.18 * np.exp(-((sun_u / 0.22) ** 2)) * (1.0 - 0.5 * t)
    v = np.clip(v, 0, 1)
    n = len(SKY_R)
    q = np.clip(np.floor(v * (n - 1) + (cv.bay - 0.5) * 1.0 + 0.5), 0, n - 1).astype(int)
    return SKY_R[q]


def make_far(seed=311):
    W, H = 4096, 1792
    ground_line = H - 640
    out = Cv(W, H)
    # ---- tier A : farthest, huge, hazy
    A = BgLayer(W, H, seed)
    baseA = ground_line - 72
    dune_ridge(A, baseA - 10, 26, seed + 10)
    for x, h in ((280, 920), (1150, 820), (2260, 980), (3380, 860)):
        chimney(A, x, baseA, 86, 54, h, seed + x)
    cooling_tower(A, 720, baseA, 380, 620, seed + 1)
    cooling_tower(A, 2760, baseA, 410, 670, seed + 2)
    cooling_tower(A, 3860, baseA, 340, 560, seed + 3)
    for x, w, h in ((1500, 190, 340), (1700, 160, 290), (1880, 180, 360)):
        tank(A, x, baseA, w, h, seed + x)
    lattice_tower(A, 2000, baseA, 740, 150, seed + 5)
    lattice_tower(A, 3100, baseA, 660, 140, seed + 6)
    smoke_plume(A, 280, baseA - 920, 1100, 260, seed + 7, 30, 160, "smoke", 0.9)
    smoke_plume(A, 2260, baseA - 980, 1300, 300, seed + 8, 30, 180, "smoke", 1.0)
    smoke_plume(A, 1150, baseA - 820, 800, 200, seed + 9, 26, 130, "smoke", 0.8)
    composite(out, A.cv, 0.62, 0.6)
    # ---- tier B : mid refinery
    B = BgLayer(W, H, seed + 50)
    baseB = ground_line - 32
    dune_ridge(B, baseB - 8, 22, seed + 51)
    for x, l, h in ((100, 520, 230), (900, 640, 250), (1700, 460, 210), (2500, 700, 240), (3400, 560, 225)):
        pipe_rack(B, x, baseB, l, h, seed + x)
    for x, w, h in ((640, 320, 290), (1480, 360, 260), (2260, 340, 310), (3180, 380, 275), (3800, 300, 245)):
        warehouse(B, x, baseB, w, h, seed + x + 3)
    for x, w, h in ((30, 130, 330), (1320, 140, 380), (2860, 150, 350)):
        tank(B, x, baseB, w, h, seed + x + 9)
    lattice_tower(B, 780, baseB, 560, 135, seed + 31)
    lattice_tower(B, 1980, baseB, 510, 125, seed + 32)
    lattice_tower(B, 3600, baseB, 540, 130, seed + 33)
    chimney(B, 1840, baseB, 62, 40, 600, seed + 34)
    chimney(B, 3260, baseB, 64, 42, 630, seed + 35)
    smoke_plume(B, 1840, baseB - 600, 700, 160, seed + 36, 22, 100, "smoke", 0.85)
    smoke_plume(B, 3260, baseB - 630, 760, 180, seed + 37, 22, 110, "smoke", 0.9)
    composite(out, B.cv, 0.40, 0.45)
    # ---- tier C : near low structures + solid earth plateau skirt down to H
    C = BgLayer(W, H, seed + 90)
    baseC = ground_line
    dune_ridge(C, baseC - 6, 18, seed + 91)
    for x, w, h in ((200, 380, 185), (860, 440, 210), (1560, 400, 175), (2300, 460, 200), (3050, 420, 185), (3720, 360, 195)):
        warehouse(C, x, baseC, w, h, seed + x + 5, saw=(x % 3 != 0))
    for x, l, h in ((560, 280, 115), (2000, 320, 125), (3420, 260, 115)):
        pipe_rack(C, x, baseC, l, h, seed + x + 7)
    # Retaining wall band along horizon edge so lower ground exposure shows grounded concrete foundation
    wall_m = m_rect(W, H, 0, baseC - 4, W, baseC + 54)
    C.part(wall_m, corrugation(C.cv, 0, 18, 1.2), "concrete", rust=True, base=0.45, gain=1.6, bevel=2, bevel_amp=1.5, outline=0.45)
    composite(out, C.cv, 0.22, 0.3)
    out.finish(outline=False)
    return out


# ---- mid slum layer
SHACK_PALS = ("wood", "wood_gray", "iron", "rust", "concrete", "wood_gray", "teal")


def bg_shack(L, x, base, w, h, seed, tier_detail=1.0):
    W, H = L.W, L.H
    cv = L.cv
    rng = np.random.default_rng(seed)
    style = rng.choice(["shed", "gable", "flat", "stack"], p=[0.38, 0.22, 0.22, 0.18])
    x, w, h = int(x), int(w), int(h)
    # wall: 1-3 panel sections
    nsec = int(rng.integers(1, 4))
    cuts = sorted(rng.uniform(0.25, 0.75, nsec - 1))
    edges = [0.0] + list(cuts) + [1.0]
    for i in range(nsec):
        xa, xb = x + int(edges[i] * w), x + int(edges[i + 1] * w)
        pal = SHACK_PALS[int(rng.integers(0, len(SHACK_PALS)))]
        m = m_rect(W, H, xa, base - h, xb, base)
        if pal.startswith("wood"):
            Hh = np.zeros((H, W), np.float32)
            for gx in range(xa, xb, 14):
                Hh += cv.groove_x(gx, 0.8, 1.8)
        else:
            Hh = corrugation(cv, xa, 11, 1.8)
        L.part(m, Hh, pal, rust=True, base=0.5, gain=1.8, bevel=2, bevel_amp=2, outline=0.55, shadow=(2, 3, 0.35), ao=0.3)
    # roof
    top = base - h
    if style == "shed":
        roof = m_poly(W, H, [(x - 14, top + int(rng.integers(-16, 8))), (x + w + 14, top + 20), (x + w + 14, top + 44), (x - 14, top + 24)])
    elif style == "gable":
        roof = m_poly(W, H, [(x - 14, top + 6), (x + w / 2, top - 52), (x + w + 14, top + 6), (x + w + 14, top + 26), (x - 14, top + 26)])
    else:
        roof = m_rect(W, H, x - 8, top - 14, x + w + 8, top + 8)
    L.part(roof, corrugation(cv, x, 12, 2.0), "iron" if rng.random() < 0.6 else "rust", rust=True, base=0.5, gain=1.9, bevel=3, bevel_amp=2.5,
           outline=0.6, shadow=(3, 4, 0.45), alt="rust" if True else "iron")
    # windows / door
    nwin = max(1, w // 120)
    for k in range(nwin):
        wx = x + 26 + k * (w - 52) / max(1, nwin)
        wm = m_rect(W, H, wx, base - h * 0.62, wx + 44, base - h * 0.62 + 36)
        L.part(wm, None, "interior", rust=False, base=0.4, bevel=0, outline=0.65)
        fr = m_rect(W, H, wx - 4, base - h * 0.62 - 4, wx + 48, base - h * 0.62 + 40) & ~wm
        L.part(fr, None, "wood", rust=False, base=0.5, bevel=0, outline=0.5)
    if h > 160 and rng.random() < 0.8:
        dx_ = x + int(rng.uniform(0.15, 0.7) * w)
        dm = m_rect(W, H, dx_, base - 100, dx_ + 52, base)
        L.part(dm, None, "interior", rust=False, base=0.38, bevel=0, outline=0.65)
        cur = m_poly(W, H, [(dx_, base - 100), (dx_ + 52, base - 100), (dx_ + 44, base - 38), (dx_ + 26, base - 54), (dx_ + 8, base - 30)])
        L.part(cur, tri((cv.X - dx_) / 9.0) * 2, "cloth", rust=False, base=0.5, bevel=0, outline=0.55)
    # props
    r = rng.random()
    rx = x + int(rng.uniform(0.1, 0.8) * w)
    ry = top + (-14 if style in ("flat", "stack") else 8)
    if r < 0.30:   # water tank on stilts
        tw, th = 66, 64
        legs = m_line(W, H, [(rx + 6, ry), (rx + 2, ry - 40)], 5) | m_line(W, H, [(rx + tw - 6, ry), (rx + tw - 2, ry - 40)], 5)
        L.part(legs, None, "iron", rust=True, base=0.4, bevel=1, bevel_amp=1.5, outline=0.5)
        tk = m_rrect(W, H, rx, ry - 40 - th, rx + tw, ry - 40, 10)
        L.part(tk, cyl(cv, rx, rx + tw, 0.5) + cv.groove_y(ry - 40 - th / 2, 1, 1.5), "iron_blue" if rng.random() < 0.5 else "olive", rust=True,
               base=0.5, bevel=0, outline=0.6)
    elif r < 0.52:  # antenna + dish
        mast = m_line(W, H, [(rx, ry), (rx, ry - 120)], 3) | m_line(W, H, [(rx - 26, ry - 96), (rx + 26, ry - 96)], 2) | m_line(W, H, [(rx - 18, ry - 120), (rx + 18, ry - 120)], 2)
        L.part(mast, None, "iron", rust=False, base=0.3, bevel=0, outline=0)
        dish = m_ell(W, H, rx + 28, ry - 60, 26, 20) & ~m_ell(W, H, rx + 32, ry - 60, 22, 17)
        L.part(dish, None, "iron", rust=False, base=0.55, bevel=1, bevel_amp=2, outline=0.55)
    elif r < 0.72:  # chimney pipe
        cp = m_rect(W, H, rx, ry - 78, rx + 20, ry)
        L.part(cp, cyl(cv, rx, rx + 20, 0.6), "iron", rust=True, base=0.5, bevel=0, outline=0.55)
        cap = m_rect(W, H, rx - 4, ry - 86, rx + 24, ry - 76)
        L.part(cap, None, "iron", rust=True, base=0.5, bevel=2, bevel_amp=2, outline=0.55)
    elif r < 0.88:  # solar panel
        sp = rot_rect(cv, rx + 44, ry - 28, 92, 50, -0.3)
        L.part(sp, None, "iron_blue", rust=False, base=0.32, gain=1.5, bevel=2, bevel_amp=2, outline=0.6)
    else:  # laundry rope
        rope = m_line(W, H, [(x - 6, ry + 24), (x + w * 0.5, ry + 34), (x + w + 6, ry + 22)], 2)
        L.part(rope, None, "iron", rust=False, base=0.3, bevel=0, outline=0)
        for k in range(3):
            lx = x + 24 + k * w * 0.28
            rag = m_poly(W, H, [(lx, ry + 30), (lx + 22, ry + 31), (lx + 24, ry + 66), (lx + 10, ry + 60), (lx - 1, ry + 68)])
            L.part(rag, None, "cloth" if k % 2 else "cloth_dark", rust=False, base=0.5, bevel=0, outline=0.5)
    # second storey
    if style == "stack":
        w2, h2 = int(w * rng.uniform(0.45, 0.7)), int(h * rng.uniform(0.5, 0.7))
        x2 = x + int(rng.uniform(0, w - w2))
        m2 = m_rect(W, H, x2, top - 14 - h2, x2 + w2, top - 14)
        pal2 = SHACK_PALS[int(rng.integers(0, len(SHACK_PALS)))]
        L.part(m2, corrugation(cv, x2, 11, 1.8), pal2 if not pal2.startswith("wood") else "teal", rust=True, base=0.5, gain=1.8, bevel=2, bevel_amp=2,
               outline=0.55, shadow=(2, 3, 0.35))
        r2 = m_rect(W, H, x2 - 8, top - 14 - h2 - 14, x2 + w2 + 8, top - 14 - h2 + 6)
        L.part(r2, corrugation(cv, x2, 12, 2.0), "iron", rust=True, base=0.5, gain=1.9, bevel=3, bevel_amp=2.5, outline=0.6)
        wm = m_rect(W, H, x2 + w2 * 0.3, top - 14 - h2 * 0.7, x2 + w2 * 0.3 + 40, top - 14 - h2 * 0.7 + 32)
        L.part(wm, None, "interior", rust=False, base=0.4, bevel=0, outline=0.65)
    return top


def bg_container_stack(L, x, base, seed):
    W, H = L.W, L.H
    cv = L.cv
    rng = np.random.default_rng(seed)
    n = int(rng.integers(1, 3))
    for lvl in range(n):
        x0 = x + int(rng.uniform(-30, 30)) * lvl
        m = m_rect(W, H, x0, base - (lvl + 1) * 200, x0 + 520, base - lvl * 200)
        pal = ("red", "olive", "iron_blue", "teal")[int(rng.integers(0, 4))]
        L.part(m, corrugation(cv, x0, 14, 2.2), pal, rust=True, base=0.5, gain=1.8, bevel=3, bevel_amp=2.5, outline=0.6, shadow=(3, 4, 0.4), ao=0.3)


def bg_pole(L, x, base, h):
    W, H = L.W, L.H
    pm = m_rect(W, H, x - 7, base - h, x + 7, base)
    L.part(pm, None, "wood_gray", rust=False, base=0.4, bevel=0, outline=0.55)
    for yy, ww in ((base - h + 18, 90), (base - h + 70, 64)):
        arm = m_rect(W, H, x - ww // 2, yy, x + ww // 2, yy + 8)
        L.part(arm, None, "wood", rust=False, base=0.45, bevel=0, outline=0.55)
    return (x, base - h + 18)


def dune_ridge(L, base, amp, seed, wl=((1400, 1.0), (500, 0.5), (140, 0.18))):
    W, H = L.W, L.H
    cv = L.cv
    xs = np.arange(W, dtype=np.float32)
    y = np.full(W, base, np.float32)
    rng = np.random.default_rng(seed)
    for w_, a_ in wl:
        k = max(1, round(W / w_))
        y += amp * a_ * np.sin(2 * math.pi * k * xs / W + rng.random() * 6.28)
    m = cv.Y >= y[None, :]
    palette = "sand"
    # shading from profile
    Hh = -y[None, :] * 0.9 + np.zeros((H, W), np.float32)
    Hh = Hh.astype(np.float32) + (noise(H, W, 6, seed + 1, octs=2) - 0.5) * 0.8
    tone = (noise(H, W, 100, seed + 2, octs=3) - 0.5) * 0.12 - 0.1 * np.clip((cv.Y - base) / 120.0, 0, 1)
    cv.part(m, Hh, P[palette], base=0.58, gain=2.0, tone=tone, dither=0.6)


def make_mid(seed=401, density=1.0, W=5632):
    H = 1920
    ground_line = H - 640
    out = Cv(W, H)
    rng = np.random.default_rng(seed)
    tiers = [(0.56, ground_line - 180, 1.05, 1.0), (0.38, ground_line - 85, 1.25, 1.0), (0.20, ground_line, 1.42, 1.0)]
    for ti, (haze, base, scale, _) in enumerate(tiers):
        L = BgLayer(W, H, seed + ti * 20)
        dune_ridge(L, base - 10, 22, seed + ti)
        if ti == 2:
            # Grounded concrete retaining terrace & drainage lip so low terrain never looks unanchored
            ret = m_rect(W, H, 0, base - 4, W, base + 68)
            L.part(ret, corrugation(L.cv, 0, 24, 1.4), "concrete", rust=True, base=0.44, gain=1.65, bevel=2, bevel_amp=1.5, outline=0.45)
        x = rng.uniform(0, 160)
        while x < W - 200:
            w = rng.uniform(320, 720) * scale
            h = rng.uniform(340, 680) * scale
            if rng.random() < 0.20 and ti > 0:
                bg_container_stack(L, x, base, seed + int(x))
                w = 540
            else:
                bg_shack(L, x, base, w, h, seed + int(x) + ti * 1000)
            gap = rng.uniform(-90, 35) if density >= 1 else rng.uniform(90, 420)
            if ti == 0:
                gap += 35 * (1 if density >= 1 else 0.3)
            # Subtle distant vertical neon alley signs (pink / cyan) in gaps on tier 1
            if ti == 1 and rng.random() < 0.35:
                nx = int(x + w + max(18, gap * 0.4))
                ny = int(base - rng.uniform(180, 320))
                is_pink = (nx // 100) % 2 == 0
                outer_c = np.array([218, 112, 136] if is_pink else [104, 198, 188], np.float32)
                core_c = np.array([248, 198, 210] if is_pink else [196, 245, 238], np.float32)
                sm = m_rrect(W, H, nx, ny, nx + 22, ny + 54, 4)
                im = m_rect(W, H, nx + 5, ny + 8, nx + 17, ny + 46) & ~m_rect(W, H, nx + 8, ny + 16, nx + 14, ny + 38)
                L.cv.flat(sm, outer_c)
                L.cv.flat(im, core_c)
            x += w + gap
        # poles + cables on the nearer tiers
        if ti >= 1:
            px = rng.uniform(80, 300)
            pts = []
            while px < W - 100:
                ph = rng.uniform(620, 820) * scale
                pts.append(bg_pole(L, int(px), base, int(ph)))
                px += rng.uniform(780, 1020)
            for (xa, ya), (xb, yb) in zip(pts[:-1], pts[1:]):
                for k, off in enumerate((0, 26, 62)):
                    cab = [(xa + (xb - xa) * t, ya + off + (yb - ya) * t + 72 * 4 * t * (1 - t)) for t in np.linspace(0, 1, 60)]
                    m = m_line(W, H, cab, 3)
                    L.cv.part(m, None, P["iron"], base=0.14, outline=0)
        composite(out, L.cv, haze, 0.35 if ti < 2 else 0.18)
    out.finish(outline=False)
    return out


# ---- foreground junk (periodic)
def make_fg(seed=501):
    W, H = 2048, 340
    cv = Cv(W, H)
    rng = np.random.default_rng(seed)
    objs = []
    base_y = H - 8
    # heap mound
    ys_ = sand_profile(W, 200, [(2048, 30), (680, 24), (230, 14), (90, 7)], seed, rough=5)
    heap = cv.Y >= ys_[None, :]
    Hh = -ys_[None, :] * 0.9 + np.zeros((H, W), np.float32)
    Hh = Hh.astype(np.float32) + (noise(H, W, 7, seed + 1, octs=3) - 0.5) * 3
    cv.part(heap, Hh, P["rubber"], base=0.3, gain=1.6, tone=(noise(H, W, 40, seed + 2, octs=3) - 0.5) * 0.14, dither=0.7)
    for k in range(70):
        cx = rng.uniform(0, W)
        cy = ys_[int(cx) % W] + rng.uniform(-8, 40)
        kind = rng.choice(["beam", "plate", "tire", "pipe", "rebar"])
        for off in (-W, 0, W):
            if kind == "beam":
                a = rng.uniform(-0.9, 0.9)
                L_ = rng.uniform(80, 220)
                m = rot_rect(cv, cx + off, cy - 20, L_, rng.uniform(12, 22), a)
                Hq = cv.zeros()
                add_mask(Hq, m, 3)
                cv.part(m, Hq, P["iron"], base=0.3, gain=1.7, tone=-0.04, outline=0.6, bevel=3, bevel_amp=2, edge_hi=0.45)
            elif kind == "plate":
                a = rng.uniform(-0.6, 0.6)
                m = rot_rect(cv, cx + off, cy - 12, rng.uniform(50, 120), rng.uniform(22, 56), a)
                Hq = corr_tilt_local(cv, cx + off, cy - 12, a)
                cv.part(m, Hq, P["iron"], base=0.3, gain=1.7, tone=-0.04, outline=0.6, edge_hi=0.45)
            elif kind == "tire":
                r = rng.uniform(26, 44)
                ring = m_ell(W, H, cx + off, cy - r * 0.4, r, r * 0.92) & ~m_ell(W, H, cx + off, cy - r * 0.4, r * 0.5, r * 0.46)
                rr = np.sqrt((cv.X - cx - off) ** 2 + (cv.Y - cy + r * 0.4) ** 2)
                Hq = np.sin(np.clip((rr - r * 0.5) / (r * 0.5), 0, 1) * math.pi) * 7
                cv.part(ring, Hq.astype(np.float32), P["rubber"], base=0.28, gain=1.6, outline=0.55, edge_hi=0.4)
            elif kind == "pipe":
                a = rng.uniform(-0.5, 0.5)
                L_ = rng.uniform(80, 200)
                m = m_line(W, H, [(cx + off - L_ / 2 * math.cos(a), cy - 10 - L_ / 2 * math.sin(a)), (cx + off + L_ / 2 * math.cos(a), cy - 10 + L_ / 2 * math.sin(a))], int(rng.uniform(12, 22)))
                Hq = cv.zeros()
                add_mask(Hq, m, 3, 2)
                cv.part(m, Hq, P["iron"], base=0.28, gain=1.7, outline=0.6, edge_hi=0.4, bevel=4, bevel_amp=3)
            else:
                for j in range(6):
                    a = rng.uniform(-1.2, -0.3)
                    L_ = rng.uniform(30, 90)
                    m = m_line(W, H, [(cx + off + j * 6, cy), (cx + off + j * 6 + L_ * math.cos(a), cy + L_ * math.sin(a))], 2)
                    cv.part(m, None, P["rust"], base=0.2, outline=0)
    cv.rgb *= 0.78
    return cv


def corr_tilt_local(cv, cx, cy, ang):
    c, s = math.cos(ang), math.sin(ang)
    u = (cv.X - cx) * c + (cv.Y - cy) * s
    return 2.0 * tri(u / 11.0)


if __name__ == "__main__":
    import sys, time
    which = sys.argv[1:] or ["ground", "canal", "sky", "far", "mid", "fg"]
    for w in which:
        t = time.time()
        if w == "ground":
            img = make_ground().save("Ground_Sand")
            preview(img, "ground")
        elif w == "canal":
            img = make_canal_floor().save("Canal_Floor")
            preview(img, "canal_floor")
            img = make_canal_wall().save("Canal_Wall")
        elif w == "sky":
            rgb = make_sky()
            img = save_opaque(rgb, "Bg_Sky")
            preview(img, "sky", maxw=1400)
        elif w == "far":
            cv = make_far()
            img = cv.save("Bg_Far")
            preview(img, "far", maxw=1500, bg=(210, 195, 165))
        elif w == "mid":
            cv = make_mid()
            img = cv.save("Bg_Mid_Dense")
            preview(img, "mid", maxw=1500, bg=(210, 195, 165))
            cv = make_mid(seed=402, density=0.0)
            img = cv.save("Bg_Mid_Sparse")
            preview(img, "mid_sparse", maxw=1500, bg=(210, 195, 165))
        elif w == "fg":
            cv = make_fg()
            img = cv.save("Fg_Scrap")
            preview(img, "fg", maxw=1500)
        print(w, round(time.time() - t, 1), "s")
