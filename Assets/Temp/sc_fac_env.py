"""
sc_fac_env.py - 128 PPU Factory Lower interior pixel-art backgrounds, floor, truss walls, catwalks & stairs.
Palette matches the 5 industrial automotive factory reference images:
  * Deep slate-charcoal shadows + cool steel girders + subtle rusted iron rivets
  * High grid skylight windows with diagonal volumetric dust rays
  * Localized amber industrial cage lamps & warning beacons (no blinding large red/orange fires)
  * Cracked concrete slab floor with steel tread plates & floor drainage grates
"""
import os
import math
import numpy as np
from PIL import Image
from scipy import ndimage as ndi
from slum_px import (
    P, ramp, noise, smooth, tri, bayer, shift,
    m_poly, m_rect, m_rrect, m_ell, m_line, disk,
    add_blob, add_mask, rivet_row, Cv, mat, rust_mask, micro, blotch, corrugation
)

FAC_OUT = r"G:\project_crow\crow\Assets\Sprites\FactoryShowcase"
FAC_PREV = r"C:\Users\jaehw\.gemini\antigravity\brain\10a1220b-8a56-4610-9b96-40a386d9d11e\scratch\factory_showcase"
os.makedirs(FAC_OUT, exist_ok=True)
os.makedirs(FAC_PREV, exist_ok=True)

# Extend P with cool factory industrial materials
P["fac_steel"] = ramp(["#0e1116", "#1c222b", "#2d3643", "#424f5e", "#5b6b7c", "#778898", "#96a6b4"], 14)
P["fac_dark"] = ramp(["#080a0d", "#11151b", "#1b212a", "#262e39", "#343e4c", "#455162"], 12)
P["fac_conc"] = ramp(["#111214", "#212326", "#34373b", "#494c50", "#616466", "#7b7d7c", "#959691", "#b0afa6"], 16)
P["fac_amber"] = ramp(["#3a1908", "#6b310d", "#a34f14", "#d67721", "#f4a63a", "#ffd370", "#fff0b0"], 14)
P["fac_hazard"] = ramp(["#261c0b", "#4e3911", "#7a5b18", "#a87e22", "#d2a232", "#ecc254"], 12)
P["fac_brick"] = ramp(["#190f0c", "#2e1a14", "#47271e", "#63372a", "#7f4a39", "#9b604d", "#b57b66"], 14)
P["fac_win"] = ramp(["#383e42", "#596266", "#7d8686", "#a2a9a3", "#c4c8bc", "#dfe0d2"], 12)

FAC_FOG = np.array([34, 41, 49], np.float32)  # Cool dark slate factory hall haze


def save_fac(cv, name):
    img = Image.fromarray(cv.to_rgba(), "RGBA")
    img.save(os.path.join(FAC_OUT, name + ".png"))
    return img


def save_fac_opaque(rgb, name):
    img = Image.fromarray(np.clip(rgb + 0.5, 0, 255).astype(np.uint8), "RGB")
    img.save(os.path.join(FAC_OUT, name + ".png"))
    return img


def preview_fac(img, name, maxw=1400, bg=(26, 32, 39)):
    im = img.convert("RGBA")
    base = Image.new("RGBA", im.size, bg + (255,))
    base.alpha_composite(im)
    if base.width > maxw:
        s = maxw / base.width
        base = base.resize((maxw, max(1, int(base.height * s))), Image.NEAREST)
    base.convert("RGB").save(os.path.join(FAC_PREV, name + ".png"))


def blend_fog(dst, src, haze=0.5):
    a = src.a
    if not a.any():
        return
    col = src.rgb * (1.0 - haze) + FAC_FOG * haze
    dst.rgb[a] = col[a]
    dst.a |= a


# ============================================================ 1. Deep Atmospheric Cavern & Skylights
def make_fac_depth(seed=701):
    """2048x1280 @ 128 PPU (16m x 10m seamless tileable indoor factory depth backdrop)."""
    W, H = 2048, 1280
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y

    # Base vertical dark factory interior gradient
    t = Y / H
    n_mist = noise(H, W, 160, seed, octs=3)
    n_fine = noise(H, W, 32, seed + 1, octs=2)
    v = 0.25 + 0.35 * (1.0 - t) + (n_mist - 0.5) * 0.28 + (n_fine - 0.5) * 0.08
    v = np.clip(v, 0.05, 0.92)
    n_r = len(P["fac_dark"])
    idx = np.clip(np.floor(v * (n_r - 1) + (cv.bay - 0.5) * 0.8 + 0.5), 0, n_r - 1).astype(int)
    cv.rgb = P["fac_dark"][idx]
    cv.a[:] = True

    # Tier 1: Distant hazy superstructure, hanging car silhouettes & exhaust fans
    L1 = Cv(W, H)
    # Distant columns and catwalk girders
    for gx in range(120, W, 384):
        col = m_rect(W, H, gx, 0, gx + 48, H)
        L1.part(col, None, P["fac_steel"], base=0.35, outline=0.0)
    for gy in (260, 560, 880):
        gir = m_rect(W, H, 0, gy, W, gy + 26)
        L1.part(gir, None, P["fac_steel"], base=0.38, outline=0.0)
    # Silhouetted suspended car shells in deep mist
    for cx, cy in ((320, 440), (740, 440), (1380, 460), (1760, 460), (540, 790), (1560, 790)):
        shell = m_poly(W, H, [
            (cx - 115, cy + 28), (cx - 108, cy + 2), (cx - 72, cy - 28), (cx + 12, cy - 30),
            (cx + 58, cy - 2), (cx + 114, cy + 6), (cx + 116, cy + 28)
        ])
        ch1 = m_line(W, H, [(cx - 72, 270), (cx - 72, cy - 10)], 3)
        ch2 = m_line(W, H, [(cx + 56, 270), (cx + 56, cy - 4)], 3)
        L1.part(shell | ch1 | ch2, None, P["fac_dark"], base=0.22, outline=0.0)
    # Giant wall exhaust fans in background
    for fx, fy, fr in ((1024, 520, 145), (1860, 720, 120)):
        box = m_rect(W, H, fx - fr - 18, fy - fr - 18, fx + fr + 18, fy + fr + 18)
        hole = m_ell(W, H, fx, fy, fr, fr)
        L1.part(box & ~hole, None, P["fac_steel"], base=0.30, outline=0.4)
        L1.part(hole, None, P["interior"], base=0.15, outline=0.0)
        blades = m_ell(W, H, fx, fy, 26, 26)
        for a in np.linspace(0, 2 * math.pi, 7)[:-1] + 0.3:
            p1 = (fx + math.cos(a) * fr * 0.92, fy + math.sin(a) * fr * 0.92)
            p2 = (fx + math.cos(a + 0.35) * fr * 0.92, fy + math.sin(a + 0.35) * fr * 0.92)
            blades |= m_poly(W, H, [(fx, fy), p1, p2])
        L1.part(blades & hole, None, P["fac_dark"], base=0.40, outline=0.0)
    blend_fog(cv, L1, haze=0.58)

    # Tier 2: High factory grid skylight windows + diagonal volumetric dust shafts
    L2 = Cv(W, H)
    win_centers = [280, 620, 1340, 1680]
    ray_field = np.zeros((H, W), np.float32)
    for wx in win_centers:
        wrect = m_rect(W, H, wx - 110, 64, wx + 110, 250)
        frame = (m_rect(W, H, wx - 118, 56, wx + 118, 258) & ~wrect)
        for mx in range(wx - 70, wx + 80, 38):
            frame |= m_rect(W, H, mx - 3, 64, mx + 3, 250)
        for my in (122, 186):
            frame |= m_rect(W, H, wx - 110, my - 3, wx + 110, my + 3)
        L2.part(wrect & ~frame, (n_fine - 0.5) * 1.4, P["fac_win"], base=0.68, gain=1.2, outline=0.0)
        L2.part(frame, None, P["fac_dark"], base=0.30, outline=0.0)

        # Diagonal light shaft flowing down-right (slope dx/dy = 0.62)
        cx_ray = wx + (Y - 160.0) * 0.62
        half_w = 105.0 + (Y - 160.0) * 0.24
        ray = (
            np.clip(1.0 - np.abs(X - cx_ray) / np.maximum(half_w, 1.0), 0.0, 1.0)
            * smooth(Y, 70.0, 220.0)
            * np.clip(1.0 - (Y - 180.0) / 1020.0, 0.0, 1.0)
        )
        ray_field = np.maximum(ray_field, ray)

    blend_fog(cv, L2, haze=0.22)

    # Composite subtle volumetric dust shafts directly onto backdrop using Bayer dither
    beam_col = np.array([154, 152, 138], np.float32)
    ray_dith = np.clip(ray_field * (0.28 + 0.14 * n_mist), 0.0, 0.36)
    cv.rgb = cv.rgb * (1.0 - ray_dith[..., None]) + beam_col * ray_dith[..., None]
    # Tiny floating dust motes inside rays
    motes = (noise(H, W, 6, seed + 12, octs=1) > 0.87) & (ray_field > 0.25) & ((cv.bay > 0.5))
    cv.rgb[motes] = np.minimum(255.0, cv.rgb[motes] + 45.0)
    return cv


# ============================================================ 2. Mid-Depth Steel Bay Wall (Transparent open windows/bays)
def make_fac_mid_bay(seed=711):
    """2048x1024 @ 128 PPU (16m x 8m repeatable mid-depth structural steel frames, pipes & wall boxes)."""
    W, H = 2048, 1024
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y

    # Main overhead H-beam & 4 vertical riveted I-beam columns
    top_beam = m_rect(W, H, 0, 0, W, 64)
    Hb = cv.zeros()
    Hb += cv.groove_y(16, 1.4, 3.2) + cv.groove_y(48, 1.4, 3.2)
    mat(cv, top_beam, "fac_steel", seed, H=Hb, rust=0.35, streak=0.6, cell=60, base=0.40, gain=1.8, bevel=3, bevel_amp=2.5, outline=0.6)

    col_xs = [64, 576, 1088, 1600]
    for cx in col_xs:
        cm = m_rect(W, H, cx, 64, cx + 68, H)
        Hc = cv.zeros()
        Hc += cv.groove_x(cx + 14, 1.2, 2.8) + cv.groove_x(cx + 54, 1.2, 2.8)
        for ry in range(96, H, 84):
            Hc += cv.groove_y(ry, 1.1, 2.4)
            add_blob(Hc, cx + 8, ry + 18, 2.2, 2.4)
            add_blob(Hc, cx + 60, ry + 18, 2.2, 2.4)
        mat(cv, cm, "fac_steel", seed + cx, H=Hc, rust=0.40, streak=0.9, cell=56, base=0.42, gain=1.85, bevel=3, bevel_amp=2.6, outline=0.65, shadow=(4, 3, 0.4))

    # Horizontal conduit pipe bundle & hanging cable sag at upper wall
    for py, r_sz, pal in ((110, 18, "fac_steel"), (144, 14, "iron")):
        pm = m_rect(W, H, 0, py, W, py + r_sz * 2)
        dy = np.clip((Y - (py + r_sz)) / r_sz, -1.0, 1.0)
        Hp = np.sqrt(1.0 - dy * dy) * r_sz * 0.65
        for fx in range(128, W, 256):
            Hp += cv.groove_x(fx, 1.2, 2.6)
        mat(cv, pm, pal, seed + py, H=Hp, rust=0.42, cell=50, base=0.42, gain=1.8, bevel=0, outline=0.6)

    # Sagging power cables between columns
    for i in range(len(col_xs)):
        x0 = col_xs[i] + 64
        x1 = (col_xs[(i + 1) % len(col_xs)] if i + 1 < len(col_xs) else col_xs[0] + W)
        for k, sag in enumerate((56, 84)):
            pts = [(x0 + (x1 - x0) * u, 62 + sag * 4 * u * (1 - u)) for u in np.linspace(0, 1, 48)]
            cab = m_line(W, H, [(px % W, py) for px, py in pts], 3)
            # avoid wrap-around artifact lines across width
            for a, b in zip(pts[:-1], pts[1:]):
                if abs((a[0] % W) - (b[0] % W)) < 120:
                    seg = m_line(W, H, [(a[0] % W, a[1]), (b[0] % W, b[1])], 3)
                    cv.part(seg, None, P["fac_dark"], base=0.18, outline=0.0)

    # Wall electrical breaker panels next to 2 columns
    for bx in (152, 1176):
        by = 540
        bm = m_rrect(W, H, bx, by, bx + 96, by + 136, 4)
        Hb2 = cv.zeros()
        add_mask(Hb2, bm, 4.0)
        Hb2 += cv.groove_x(bx + 48, 1.0, 2.2)
        mat(cv, bm, "fac_steel", seed + bx, H=Hb2, rust=0.35, cell=28, base=0.46, gain=1.8, bevel=3, bevel_amp=2.4, outline=0.65, shadow=(3, 4, 0.45))
        # Tiny status indicator dots
        cv.part(m_rect(W, H, bx + 16, by + 22, bx + 34, by + 32), None, P["fac_amber"], base=0.72, outline=0.0)
        cv.part(m_rect(W, H, bx + 62, by + 22, bx + 76, by + 32), None, P["teal"], base=0.65, outline=0.0)

    cv.finish(0.30, outline=False)
    return cv


# ============================================================ 3. Industrial Concrete Slab Floor (Clean crisp 128 PPU)
def make_fac_floor(seed=721):
    """1024x512 @ 128 PPU (8m x 4m seamless concrete slab floor with steel tread plates & floor drainage grates)."""
    W, H = 1024, 512
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    rng = np.random.default_rng(seed)

    fbm = noise(H, W, 96, seed, octs=4)
    fine = noise(H, W, 16, seed + 1, octs=3)
    grit = noise(H, W, 5, seed + 2, octs=2)

    # Dark reinforced foundation under-slab (y = 0..H)
    strata = 0.5 + 0.5 * np.sin(2.0 * math.pi * (Y / 64.0) + fbm * 1.8)
    sub_h = (fbm - 0.5) * 4.0 + (fine - 0.5) * 2.2 + strata * 1.3
    for gx in range(128, W, 256):
        sub_h += cv.groove_x(gx, 1.5, 3.0)
    for gy in (128, 256, 384):
        sub_h += cv.groove_y(gy, 1.4, 2.8)
    sub_tone = (fbm - 0.5) * 0.16 + micro(cv, seed + 3, 0.04) - 0.28 * np.clip((Y - 70.0) / (H - 70.0), 0.0, 1.0)
    cv.part(m_rect(W, H, 0, 0, W, H), sub_h, P["fac_dark"], base=0.45, gain=1.65, tone=sub_tone, dither=0.72)

    # Top walkable heavy reinforced concrete slab (0..64px = 0.5m)
    lip_y = (
        62.0
        + 2.5 * np.sin(2.0 * math.pi * 4.0 * np.arange(W) / W)
        + (fbm[60, :] - 0.5) * 6.0
    ).astype(np.float32)
    slab_m = Y < lip_y[None, :]

    # AO shadow beneath lip
    ao_b = (Y >= lip_y[None, :]) & (Y < lip_y[None, :] + 14.0)
    cv.rgb[ao_b] *= (0.40 + 0.60 * np.clip((Y - lip_y[None, :]) / 14.0, 0.0, 1.0)[ao_b])[..., None]

    conc_h = np.clip((5.0 - Y) * 0.7, 0.0, 3.0) - np.clip((Y - (lip_y[None, :] - 7.0)) * 0.7, 0.0, 5.0)
    conc_h += (fine - 0.5) * 1.8 + (grit - 0.5) * 1.0
    for jx in range(64, W, 128):
        conc_h += cv.groove_x(jx, 1.2, 3.8)

    # Branching floor cracks + oil stain spots
    crk = np.zeros((H, W), bool)
    for k in range(10):
        cx = (k * 97.0 + rng.uniform(-10, 10)) % W
        pts = [(cx, 2.0)]
        for _ in range(int(rng.integers(5, 9))):
            pts.append((pts[-1][0] + rng.uniform(-5, 5), pts[-1][1] + rng.uniform(5, 9)))
        for off in (-W, 0, W):
            crk |= m_line(W, H, [(px + off, py) for px, py in pts], 2)
    crk &= slab_m
    conc_h -= ndi.gaussian_filter(crk.astype(np.float32), 0.6) * 4.0

    oil = smooth(noise(H, W, (32, 96), seed + 8, octs=2), 0.65, 0.85)
    conc_tone = (
        0.22 * np.clip(1.0 - Y / 10.0, 0.0, 1.0)
        - 0.16 * np.clip((Y - 44.0) / 18.0, 0.0, 1.0)
        + (fbm - 0.5) * 0.14
        - oil * 0.22
        + micro(cv, seed + 5, 0.045)
    )
    conc_tone = np.where(crk, conc_tone - 0.30, conc_tone)
    cv.part(slab_m, conc_h, P["fac_conc"], alt=P["rust"], altmask=rust_mask(cv, seed + 9, 0.12, 0.8, 70),
            tone=conc_tone, base=0.50, gain=1.65, dither=0.66)

    # Bolted steel floor patches & drainage grate slots built flush into slab
    for px0, px1, kind in ((148, 252, "plate"), (430, 540, "grate"), (740, 860, "plate")):
        pm = m_rect(W, H, px0, 3, px1, 28) & slab_m
        Hp = cv.zeros()
        add_mask(Hp, pm, 2.5)
        if kind == "grate":
            for sx in range(px0 + 10, px1 - 8, 12):
                Hp += cv.groove_x(sx, 1.5, 4.0)
        else:
            rivet_row(Hp, range(px0 + 12, px1 - 8, 24), 8, 1.8, 2.0)
            rivet_row(Hp, range(px0 + 12, px1 - 8, 24), 22, 1.8, 2.0)
        mat(cv, pm, "fac_steel", seed + px0, H=Hp, rust=0.45, cell=28, base=0.46, gain=1.8, bevel=2, bevel_amp=1.5, outline=0.65)

    # Crisp dark ink outline at top and bottom lip
    lip_ink = (Y >= lip_y[None, :] - 1.5) & (Y <= lip_y[None, :] + 0.6)
    cv.rgb[lip_ink] = P["fac_conc"][0]
    cv.rgb[0, :, :] = P["fac_conc"][0]
    cv.a |= slab_m
    cv.a[0, :] = True
    return cv


# ============================================================ 4. Vertical Side Steel Truss Column
def make_fac_truss_wall(seed=731):
    """256x1024 @ 128 PPU (2m x 8m vertical tileable truss framing column)."""
    W, H = 256, 1024
    cv = Cv(W, H)
    # Dark outer wall backing + truss lattice
    back = m_rect(W, H, 0, 0, W, H)
    mat(cv, back, "fac_dark", seed, rust=0.2, cell=60, base=0.36, gain=1.6, bevel=0, outline=0.0)

    truss = m_rect(W, H, 16, 0, 48, H) | m_rect(W, H, W - 48, 0, W - 16, H)
    seg = 128
    for y in range(0, H, seg):
        truss |= m_rect(W, H, 16, y, W - 16, y + 14)
        truss |= m_line(W, H, [(34, y + 7), (W - 34, y + seg - 7)], 12)
        truss |= m_line(W, H, [(W - 34, y + 7), (34, y + seg - 7)], 12)
    Ht = cv.zeros()
    add_mask(Ht, truss, 5.0, 1.5)
    for y in range(0, H, seg):
        rivet_row(Ht, [24, 40, W - 40, W - 24], y + 7, 2.2, 2.4)
    mat(cv, truss, "fac_steel", seed + 1, H=Ht, rust=0.40, streak=0.7, cell=48,
        base=0.48, gain=1.9, bevel=4, bevel_amp=3.0, outline=0.7, shadow=(4, 4, 0.5))
    return cv


# ============================================================ 5. Steel Catwalk Platform (Tileable 4m)
def make_fac_catwalk(seed=741):
    """512x192 @ 128 PPU (4m wide x 1.5m tall seamless steel catwalk + handrail + deck truss)."""
    W, H = 512, 192
    cv = Cv(W, H)
    DECK_Y = 92   # walkable top surface y row (pivot at y = 1 - 92/192 = 0.5208)

    # Back handrail posts & twin horizontal bars
    for rx in range(0, W, 128):
        post = m_rect(W, H, rx, 10, rx + 12, DECK_Y)
        mat(cv, post, "fac_steel", seed + rx, rust=0.35, cell=20, base=0.46, bevel=2, bevel_amp=2.0, outline=0.65)
    for ry in (10, 50):
        rail = m_rect(W, H, 0, ry, W, ry + 10)
        Hr = cv.zeros()
        add_mask(Hr, rail, 2.5)
        mat(cv, rail, "fac_steel", seed + ry, H=Hr, rust=0.38, cell=30, base=0.50, bevel=2, bevel_amp=2.0, outline=0.65, shadow=(0, 3, 0.4))

    # Under-deck steel cross-brace truss
    truss = m_rect(W, H, 0, DECK_Y + 26, W, DECK_Y + 38)
    for x in range(0, W, 128):
        truss |= m_line(W, H, [(x, DECK_Y + 26), (x + 64, DECK_Y + 86)], 8)
        truss |= m_line(W, H, [(x + 64, DECK_Y + 86), (x + 128, DECK_Y + 26)], 8)
    truss |= m_rect(W, H, 0, DECK_Y + 82, W, DECK_Y + 92)
    mat(cv, truss, "fac_dark", seed + 50, rust=0.45, cell=36, base=0.44, gain=1.8, bevel=3, bevel_amp=2.2, outline=0.65, shadow=(3, 3, 0.45))

    # Main walkable grating deck beam
    deck = m_rect(W, H, 0, DECK_Y, W, DECK_Y + 28)
    Hd = cv.zeros()
    add_mask(Hd, deck, 4.0)
    Hd += cv.groove_y(DECK_Y + 12, 1.1, 2.6)
    for gx in range(8, W, 16):
        Hd += cv.groove_x(gx, 0.8, 1.8) * (cv.Y < DECK_Y + 12)
    for rx in range(24, W, 64):
        add_blob(Hd, rx, DECK_Y + 20, 2.0, 2.2)
    mat(cv, deck, "fac_steel", seed + 70, H=Hd, rust=0.40, streak=0.4, cell=40,
        base=0.52, gain=1.9, bevel=3, bevel_amp=2.5, outline=0.7, shadow=(0, 4, 0.5))
    cv.finish(0.30, outline=False)
    return cv


# ============================================================ 6. Industrial Steel Staircase (3.5m x 3.0m, '/')
def make_fac_stair(seed=751):
    """448x384 @ 128 PPU (3.5m wide x 3.0m rise '/' ascending steel staircase matching StairPlatform)."""
    W, H = 448, 384
    cv = Cv(W, H)

    # Bottom-left (0, H-1) -> Top-right (W-1, 74): rise = 310.. wait let's match 384px = 3.0m exact!
    # Stair surface runs from (0, 384) up-right to (448, 0) -> handrail 76px above surface (needs extra headroom)
    # Use H=460 so deck-to-deck rise is 384px (y=460 -> y=76)!
    return _make_fac_stair_tall(seed)


def _make_fac_stair_tall(seed=751):
    W, H = 448, 464
    cv = Cv(W, H)
    # Walkable step line runs from (0, 460) to (448, 76) -> exact 384px (3.0m) rise over 448px (3.5m)!
    p0 = (0.0, 460.0)
    p1 = (float(W), 76.0)

    # Vertical support stanchions & diagonal stringer
    for frac in (0.18, 0.52, 0.88):
        sx = p0[0] + (p1[0] - p0[0]) * frac
        sy = p0[1] + (p1[1] - p0[1]) * frac
        sup = m_rect(W, H, sx - 6, sy + 24, sx + 6, H)
        mat(cv, sup, "fac_dark", seed + int(sx), rust=0.45, cell=24, base=0.42, bevel=2, bevel_amp=2.0, outline=0.65)
        hp = m_rect(W, H, sx - 5, sy - 74, sx + 5, sy + 4)
        mat(cv, hp, "fac_steel", seed + int(sx) + 5, rust=0.35, cell=20, base=0.48, bevel=2, bevel_amp=1.8, outline=0.65)

    # Stepped diamond-plate treads along the slope (12 crisp steps)
    steps = 12
    for i in range(steps):
        t0 = i / float(steps)
        t1 = (i + 1) / float(steps)
        x0 = p0[0] + (p1[0] - p0[0]) * t0
        x1 = p0[0] + (p1[0] - p0[0]) * t1 + 6
        y = p0[1] + (p1[1] - p0[1]) * t1
        tread = m_rect(W, H, x0, y, x1, y + 14)
        Ht = cv.zeros()
        add_mask(Ht, tread, 3.0)
        mat(cv, tread, "fac_steel", seed + 100 + i, H=Ht, rust=0.40, cell=18, base=0.56, gain=1.9, bevel=2, bevel_amp=2.0, outline=0.7, shadow=(2, 4, 0.45))

    # Diagonal main steel stringer beams
    stringer = m_line(W, H, [(p0[0], p0[1] + 22), (p1[0], p1[1] + 22)], 24)
    mat(cv, stringer, "fac_steel", seed + 200, rust=0.42, cell=36, base=0.46, gain=1.9, bevel=4, bevel_amp=3.0, outline=0.7, shadow=(3, 5, 0.5))

    # Sloped top handrail & mid-rail
    for off in (-72, -38):
        hr = m_line(W, H, [(p0[0], p0[1] + off), (p1[0], p1[1] + off)], 9)
        mat(cv, hr, "fac_steel", seed + abs(off), rust=0.35, cell=28, base=0.52, bevel=2, bevel_amp=2.0, outline=0.65, shadow=(2, 3, 0.4))

    cv.finish(0.30, outline=False)
    return cv


# ============================================================ 7. Amber Industrial Cage Lamp (Glowing Point Accent)
def make_fac_amber_lamp(seed=761):
    """160x192 @ 128 PPU warm amber cage lamp with subtle radial glow halo."""
    W, H = 160, 192
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    cx, cy = W / 2.0, 96.0

    # Soft transparent radial warm halo
    dist = np.sqrt((X - cx) ** 2 + (Y - cy) ** 2)
    halo = np.clip(1.0 - dist / 74.0, 0.0, 1.0) ** 1.8
    halo_m = (halo > 0.06) & ((cv.bay < halo * 0.72))
    cv.rgb[halo_m] = P["fac_amber"][9]
    cv.a |= halo_m

    # Metal mount cap, cage bars & glowing core
    cap = m_rrect(W, H, cx - 18, 52, cx + 18, 72, 6)
    bulb = m_rrect(W, H, cx - 14, 72, cx + 14, 118, 10)
    mat(cv, cap, "fac_dark", seed, rust=0.3, cell=14, base=0.48, bevel=3, bevel_amp=2.0, outline=0.7)
    cv.part(bulb, cv.zeros() + 3.0, P["fac_amber"], base=0.82, gain=1.4, bevel=6, bevel_amp=3.5, outline=0.7)
    cv.part(m_rrect(W, H, cx - 6, 82, cx + 6, 106, 4), None, P["fac_amber"], base=0.98, outline=0.0)
    cage = (
        m_rect(W, H, cx - 15, 72, cx - 12, 118)
        | m_rect(W, H, cx + 12, 72, cx + 15, 118)
        | m_rect(W, H, cx - 2, 72, cx + 2, 118)
        | m_rect(W, H, cx - 15, 92, cx + 15, 95)
        | m_rect(W, H, cx - 14, 116, cx + 14, 122)
    )
    cv.part(cage, None, P["fac_dark"], base=0.22, outline=0.0)
    return cv


if __name__ == "__main__":
    import time
    t0 = time.time()
    for name, fn in [
        ("Fac_Bg_Depth", make_fac_depth),
        ("Fac_Bg_MidBay", make_fac_mid_bay),
        ("Fac_Floor_Concrete", make_fac_floor),
        ("Fac_Wall_Truss", make_fac_truss_wall),
        ("Fac_Catwalk", make_fac_catwalk),
        ("Fac_Stair", make_fac_stair),
        ("Fac_AmberLamp", make_fac_amber_lamp),
    ]:
        t1 = time.time()
        cv = fn()
        img = save_fac_opaque(cv.rgb, name) if name == "Fac_Bg_Depth" else save_fac(cv, name)
        preview_fac(img, name)
        print(name, img.size, round(time.time() - t1, 1), "s")
    print("Total fac env:", round(time.time() - t0, 1), "s")
