from slum_px import *
from sc_props import (corr_tilt, rot_rect, sand_base, sandbag, drum, jerrycan, bucket)
import json

LAYOUT = {}


# ================================================================ rubble ramp (collapsed highway slab)
def make_ramp(seed=101):
    W, H = 1340, 600
    GY = 560            # ground row
    SX0, SX1 = 70, 1290
    SLOPE = 0.30
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    rng = np.random.default_rng(seed)

    def ys(x):
        return GY - (x - SX0) * SLOPE

    TH = 74  # slab vertical thickness
    xs = np.arange(W, dtype=np.float32)
    top = np.array([ys(x) for x in xs], np.float32)

    # dark cavity under slab (only visible right of the sand wedge)
    cav = (X >= 700) & (X <= SX1 + 20) & (Y >= top[None, :] + TH - 4) & (Y <= GY + 10)
    cv.part(cav, cv.zeros(), P["interior"], base=0.34, gain=1.0, tone=-0.04 + 0.05 * noise(H, W, 40, 3, octs=2), outline=0.0)

    # ---- piers
    for px_, pw in ((820, 96), (1170, 104)):
        ytop = ys(px_) + TH - 8
        pier = m_poly(W, H, [(px_, GY + 6), (px_ + 8, ytop + 10), (px_ + pw * 0.4, ytop - 6), (px_ + pw, ytop + 8), (px_ + pw + 6, GY + 6)])
        Hp = cv.zeros()
        Hp += (noise(H, W, 30, seed + px_, octs=3) - 0.5) * 6
        for gy in range(int(ytop) + 30, GY, 38):
            Hp += cv.groove_y(gy + rng.integers(-4, 4), 1.1, 2.2)
        mat(cv, pier, "concrete", seed + px_, H=Hp, rust=0.25, streak=0.9, alt="rust", cell=50, base=0.5, gain=1.9, bevel=5,
            bevel_amp=3, outline=0.65, shadow=(4, 4, 0.45), fade=0.12, ao=0.7)
        # exposed rebar at the top
        for k in range(5):
            bx = px_ + 12 + k * (pw - 24) / 4
            bar = m_line(W, H, [(bx, ytop + 8), (bx + rng.uniform(-6, 8), ytop - rng.uniform(22, 40))], 3)
            cv.part(bar, None, P["rust"], base=0.5, outline=0.5)

    # ---- slab body
    slab_pts = [(SX0, ys(SX0) + 6), (SX0 + 3, ys(SX0) + TH * 0.55), (SX0 + 40, ys(SX0 + 40) + TH * 0.8), (SX0 + 90, ys(SX0 + 90) + TH + 10),
                (SX1, ys(SX1) + TH + 6), (SX1 + 24, ys(SX1) + TH * 0.5), (SX1 + 24, ys(SX1) - 4), (SX0 + 4, ys(SX0) - 4)]
    # slab polygon along the real slope (top edge exactly on ys)
    slab_pts = [(SX0, GY + 2), (SX0 + 6, ys(SX0 + 6) + TH * 0.5), (SX0 + 52, ys(SX0 + 52) + TH * 0.82), (SX0 + 110, ys(SX0 + 110) + TH + 8),
                (SX1, ys(SX1) + TH + 8), (SX1 + 24, ys(SX1) + TH * 0.4), (SX1 + 24, ys(SX1)), (SX0, ys(SX0))]
    slab = m_poly(W, H, slab_pts)
    # chipped underside
    for _ in range(14):
        cx = rng.uniform(SX0 + 140, SX1 - 30)
        cy = ys(cx) + TH + rng.uniform(-2, 6)
        slab &= ~m_ell(W, H, cx, cy, rng.uniform(10, 26), rng.uniform(6, 14))
    Hs = cv.zeros()
    # horizontal strata along the slope (poured layers)
    for k in range(1, 5):
        Hs += (-1.8 * np.exp(-((Y - (top[None, :] + k * TH / 5.0)) ** 2) / (2 * 1.2 ** 2))).astype(np.float32)
    Hs += (noise(H, W, 36, seed, octs=4) - 0.5) * 7
    # aggregate pits
    for _ in range(80):
        cx = rng.uniform(SX0 + 20, SX1)
        cy = ys(cx) + rng.uniform(8, TH - 6)
        add_blob(Hs, cx, cy, rng.uniform(2.5, 5.5), -rng.uniform(1.5, 3.2))
    # cracks
    crk = np.zeros((H, W), bool)
    for _ in range(9):
        cx = rng.uniform(SX0 + 60, SX1 - 40)
        y0_ = ys(cx) + 2
        pts = [(cx, y0_)]
        for s in range(5):
            pts.append((pts[-1][0] + rng.uniform(-14, 14), pts[-1][1] + rng.uniform(10, TH / 4.5)))
        crk |= m_line(W, H, pts, 2)
    crk &= slab
    Hs -= ndi.gaussian_filter(crk.astype(np.float32), 0.6) * 5
    mat(cv, slab, "concrete", seed + 1, H=Hs, rust=0.28, streak=1.0, alt="rust", cell=70, base=0.52, gain=1.9, bevel=7, bevel_amp=3.5,
        outline=0.65, shadow=(5, 5, 0.5), fade=0.12, ao=0.6, edge_hi=0.4)
    cv.part(crk, None, P["concrete"], base=0.08, outline=0)
    # asphalt top layer
    asph = slab & (Y <= top[None, :] + 15)
    Ha = (noise(H, W, 4, seed + 3, octs=3) - 0.5) * 3
    cv.part(asph, Ha, P["iron"], base=0.36, gain=1.5, tone=micro(cv, seed + 4, 0.05), outline=0.0, dither=0.6)
    # faded road paint dashes
    for dx_ in range(int(SX0 + 140), int(SX1 - 60), 120):
        dm = m_poly(W, H, [(dx_, ys(dx_) + 5), (dx_ + 62, ys(dx_ + 62) + 5), (dx_ + 62, ys(dx_ + 62) + 10), (dx_, ys(dx_) + 10)]) & slab
        cv.part(dm, None, P["cream"], alt=P["iron"], altmask=rust_mask(cv, seed + dx_, 0.6, 0.0, 10), base=0.4, outline=0)
    # rebar mesh peeking out of the broken left end
    for k in range(6):
        sy = ys(SX0 + 24) + 6 + k * 11
        bar = m_line(W, H, [(SX0 + 30, sy), (SX0 - 18 - rng.uniform(0, 30), sy + rng.uniform(4, 22))], 3)
        cv.part(bar, None, P["rust"], base=0.55, outline=0.55)
    # rebar stubs along the underside
    for k in range(7):
        bx = rng.uniform(SX0 + 160, SX1 - 80)
        by = ys(bx) + TH + 2
        bar = m_line(W, H, [(bx, by - 6), (bx + rng.uniform(-8, 8), by + rng.uniform(14, 32))], 3)
        cv.part(bar, None, P["rust"], base=0.5, outline=0.5)

    # ---- guard rail remains (W-beam) on the upper half
    def rail_y(x):
        return ys(x) - 54
    posts = list(range(760, 1260, 92))
    for i, px_ in enumerate(posts):
        lean = rng.uniform(-0.18, 0.18)
        p0 = (px_, ys(px_) + 3)
        p1 = (px_ + 60 * lean, ys(px_) - 62)
        post = m_line(W, H, [p0, p1], 12)
        mat(cv, post, "iron", seed + 200 + i, rust=0.5, streak=0.5, cell=14, bevel=3, bevel_amp=2.5, outline=0.65, base=0.5,
            shadow=(3, 3, 0.4))
    for seg, (xa, xb) in enumerate(((740, 880), (905, 1010), (1060, 1285))):
        pts = [(x, rail_y(x) + (math.sin(x * 0.05 + seg) * 3)) for x in range(xa, xb, 10)]
        if seg == 1:
            pts = [(x, rail_y(x) + ((x - xa) / (xb - xa)) ** 2 * 26) for x in range(xa, xb, 10)]
        beam = m_line(W, H, pts, 22)
        Hb = cv.zeros()
        Hb += tri((Y - (cv.zeros() + 0) - 0) / 11.0) * 0
        mat(cv, beam, "iron", seed + 300 + seg, rust=0.5, streak=0.4, cell=30, bevel=6, bevel_amp=4, outline=0.7, base=0.52,
            gain=1.9, shadow=(3, 4, 0.45))
        groove = m_line(W, H, [(x, y + 1) for x, y in pts], 2)
        cv.part(groove & beam, None, P["iron"], base=0.12, outline=0)

    # ---- sand: wedge that buries the lower slab and a smooth mound in front
    under = np.array([ys(x) + TH + 4 for x in xs], np.float32)
    wedge_top = np.minimum(under, np.full(W, GY + 4, np.float32))
    # wedge between x=120 and the first pier: sand reaches the slab underside
    wmask = (X >= 96) & (X <= 835) & (Y >= under[None, :] - 28) & (Y <= H)
    # soften the right end of the wedge (sand slope falling away)
    slope_end = 835 - (Y - (GY - 60)) * 0.0
    yw = np.minimum(under - 28, GY + 0)
    yw_edge = np.where(xs > 700, under - 28 + (xs - 700) * 1.55, under - 28)
    wmask = (X >= 96) & (Y >= yw_edge[None, :]) & (Y >= under[None, :] - 28)
    wmask &= (Y >= np.where(xs > 700, np.maximum(under - 28 + (xs - 700) * 1.55, 0), under - 28)[None, :])
    wy = np.where(xs > 700, under - 28 + (xs - 700) * 1.55, under - 28)
    wmask = (X >= 96) & (Y >= wy[None, :])
    paint_sand(cv, wmask, seed + 400, wy, ripple=0.5, shadow=(0, -3, 0.45))

    # front mound + base
    yg = sand_profile(W, GY + 4, [(900, 6), (260, 4), (80, 2)], seed + 410, rough=3)
    mound = 70 * np.exp(-((xs - 150) / 120) ** 2)
    yg_m = yg - mound
    paint_sand(cv, Y >= yg_m[None, :], seed + 420, yg_m, ripple=0.5, shadow=(0, -3, 0.45))

    # rubble chunks
    for _ in range(14):
        cx = rng.uniform(60, 760) if rng.random() < 0.6 else rng.uniform(820, 1280)
        cy = GY + rng.uniform(-10, 10)
        r = rng.uniform(14, 34)
        pts = []
        n = rng.integers(5, 8)
        for a in np.linspace(0, 2 * math.pi, n, endpoint=False):
            rr = r * rng.uniform(0.7, 1.15)
            pts.append((cx + math.cos(a) * rr, cy + math.sin(a) * rr * 0.75))
        ch = m_poly(W, H, pts)
        Hc = cv.zeros()
        add_mask(Hc, ch, 6, 2.0)
        mat(cv, ch, "concrete", seed + 500 + int(cx), H=Hc, rust=0.2, cell=14, base=0.52, gain=1.9, bevel=3, bevel_amp=3, outline=0.7,
            shadow=(3, 4, 0.5), micro_h=0.8)
    cv.finish(0.3)
    LAYOUT["ramp"] = {"w": W, "h": H, "ground_row": GY, "x0": SX0, "x1": SX1, "y1": float(ys(SX1)), "slope": SLOPE}
    return cv


# ================================================================ shack helpers
def wall_panels(cv, x0, y0, x1, y1, seed, pals=("teal", "iron", "olive", "red", "iron_blue", "wood", "wood_gray")):
    rng = np.random.default_rng(seed)
    x = x0
    i = 0
    while x < x1:
        w = int(rng.integers(58, 108))
        if x + w > x1 - 30:
            w = x1 - x
        pal = pals[int(rng.integers(0, len(pals)))]
        m = m_rect(cv.w, cv.h, x, y0, x + w, y1)
        if pal.startswith("wood"):
            Hh = cv.zeros()
            for gx in range(x, x + w, 17):
                Hh += cv.groove_x(gx, 0.8, 2.0)
            Hh += (noise(cv.h, cv.w, (60, 4), seed + i, octs=2) - 0.5) * 3
            mat(cv, m, pal, seed + 10 + i, H=Hh, rust=0, bevel=2, bevel_amp=1.5, outline=0.6, base=0.5, gain=1.8, shadow=(2, 3, 0.4),
                tone=0.07, fade=0.1)
            for ny_ in (y0 + 14, y1 - 14):
                for nx in range(x + 8, x + w, 17):
                    cv.part(m_ell(cv.w, cv.h, nx, ny_, 1.6, 1.6), None, P["iron"], base=0.3, outline=0)
        else:
            Hh = corrugation(cv, x, 13, 2.0) + (noise(cv.h, cv.w, 70, seed + i, octs=3) - 0.5) * 4
            mat(cv, m, pal, seed + 10 + i, H=Hh, rust=0.45, streak=0.9, cell=44, base=0.5, gain=1.8, bevel=2, bevel_amp=2, outline=0.6,
                shadow=(3, 4, 0.4), fade=0.1)
        x += w
        i += 1


def window(cv, x0, y0, x1, y1, seed, bars=True):
    frame = m_rect(cv.w, cv.h, x0 - 6, y0 - 6, x1 + 6, y1 + 6)
    Hf = cv.zeros()
    add_mask(Hf, frame, 3)
    mat(cv, frame, "wood", seed, H=Hf, rust=0, bevel=2, bevel_amp=2, outline=0.65, base=0.5, shadow=(2, 3, 0.4))
    gl = m_rect(cv.w, cv.h, x0, y0, x1, y1)
    cv.part(gl, cv.zeros(), P["interior"], base=0.4, tone=-0.04 + 0.05 * noise(cv.h, cv.w, 10, seed), outline=0.7)
    if bars:
        for bx in np.linspace(x0 + 8, x1 - 8, 4):
            b = m_rect(cv.w, cv.h, bx - 2, y0, bx + 2, y1)
            cv.part(b, cv.zeros() + 1, P["iron"], base=0.5, outline=0.5, bevel=1, bevel_amp=1)


def door_opening(cv, x0, y0, x1, y1, seed):
    fr = m_rect(cv.w, cv.h, x0 - 8, y0 - 8, x1 + 8, y1)
    Hf = cv.zeros()
    add_mask(Hf, fr, 3)
    mat(cv, fr, "wood", seed, H=Hf, rust=0, bevel=2, bevel_amp=2, outline=0.65, base=0.5, shadow=(2, 3, 0.4))
    op = m_rect(cv.w, cv.h, x0, y0, x1, y1)
    cv.part(op, cv.zeros(), P["interior"], base=0.36, tone=-0.05 + 0.05 * noise(cv.h, cv.w, 12, seed), outline=0.7)
    # torn cloth curtain
    cur = m_poly(cv.w, cv.h, [(x0 - 2, y0 - 2), (x1 + 2, y0 - 2), (x1 - 6, y0 + (y1 - y0) * 0.78), (x1 - 22, y0 + (y1 - y0) * 0.62),
                             (x0 + (x1 - x0) * 0.5, y0 + (y1 - y0) * 0.92), (x0 + 14, y0 + (y1 - y0) * 0.66), (x0 + 2, y0 + (y1 - y0) * 0.84)])
    Hc = tri((cv.X - x0) / 11.0) * 4 + (noise(cv.h, cv.w, 30, seed + 3, octs=2) - 0.5) * 3
    mat(cv, cur, "cloth", seed + 4, H=Hc, rust=0, bevel=0, outline=0.65, base=0.5, gain=1.8, shadow=(3, 4, 0.5), fade=0.12)


def roof_shed(cv, x0, y0, x1, y1, seed, thick=24, pal="iron"):
    pts = [(x0, y0), (x1, y1), (x1, y1 + thick), (x0, y0 + thick)]
    m = m_poly(cv.w, cv.h, pts)
    Hh = corrugation(cv, x0, 14, 2.4) + (noise(cv.h, cv.w, 80, seed, octs=3) - 0.5) * 4
    mat(cv, m, pal, seed + 1, H=Hh, rust=0.5, streak=0.5, cell=50, base=0.52, gain=1.9, bevel=4, bevel_amp=2.5, outline=0.65,
        shadow=(3, 5, 0.5), fade=0.1)
    return m


def solar_panel(cv, cx, cy, w, h, ang, seed):
    m = rot_rect(cv, cx, cy, w, h, ang)
    c, s = math.cos(ang), math.sin(ang)
    u = (cv.X - cx) * c + (cv.Y - cy) * s
    v = -(cv.X - cx) * s + (cv.Y - cy) * c
    fr = m
    inner = rot_rect(cv, cx, cy, w - 14, h - 14, ang)
    Hh = cv.zeros()
    add_mask(Hh, fr, 3)
    mat(cv, fr, "iron", seed, H=Hh, rust=0.35, cell=20, bevel=3, bevel_amp=2, outline=0.7, base=0.55, shadow=(3, 4, 0.5))
    Hc = cv.zeros()
    Hc += -1.6 * np.exp(-((((u + w * 5) % (w / 6.0)) - 0) ** 2) / 1.6)
    Hc += -1.6 * np.exp(-((((v + h * 5) % (h / 3.0)) - 0) ** 2) / 1.6)
    t = -0.05 + 0.12 * smooth(np.sin((u + v * 0.4) / 14.0), 0.5, 0.95) + 0.1 * noise(cv.h, cv.w, 20, seed + 2, octs=2)
    cv.part(inner, Hc, P["iron_blue"], base=0.3, gain=1.5, tone=t, outline=0.5)
    # crack
    crk = np.zeros((cv.h, cv.w), bool)
    c0 = (cx + w * 0.1, cy)
    for a in np.linspace(0, 6.28, 7)[:-1] + 0.3:
        r = w * 0.3
        crk |= m_line(cv.w, cv.h, [c0, (c0[0] + math.cos(a) * r, c0[1] + math.sin(a) * r)], 1)
    crk &= inner
    cv.part(crk, None, P["iron_blue"], base=0.95, outline=0)


def tarp(cv, pts, seed, pal="cloth"):
    m = m_poly(cv.w, cv.h, pts)
    Hh = tri((cv.X) / 22.0) * 3 + (noise(cv.h, cv.w, 40, seed, octs=3) - 0.5) * 5
    mat(cv, m, pal, seed + 1, H=Hh, rust=0, bevel=0, outline=0.65, base=0.5, gain=1.8, shadow=(3, 5, 0.5), fade=0.14, ao=0.5)
    return m


def ladder(cv, x, y0, y1, seed):
    for rx_ in (x, x + 30):
        rail = m_rect(cv.w, cv.h, rx_, y0, rx_ + 6, y1)
        mat(cv, rail, "wood", seed + rx_, rust=0, bevel=2, bevel_amp=1.5, outline=0.6, base=0.5, shadow=(2, 2, 0.4))
    for ry_ in range(int(y0) + 20, int(y1), 32):
        rung = m_rect(cv.w, cv.h, x + 6, ry_, x + 30, ry_ + 5)
        mat(cv, rung, "wood_gray", seed + ry_, rust=0, bevel=1, bevel_amp=1.5, outline=0.6, base=0.5, shadow=(2, 2, 0.4))


def make_shack_a(seed=111):
    W, H = 760, 520
    GY = 484
    cv = Cv(W, H)
    wall_panels(cv, 70, 214, 560, GY, seed)
    # roof shed sloping down to the right, with overhang
    roof_shed(cv, 38, 166, 592, 206, seed + 20, thick=26)
    roof_shed(cv, 58, 196, 580, 226, seed + 21, thick=0) if False else None
    # solar panel on roof
    solar_panel(cv, 330, 134, 190, 100, 0.07, seed + 30)
    # stays
    for sx in (188, 470):
        stay = m_line(cv.w, cv.h, [(sx, 168), (sx + 20, 214)], 5)
        mat(cv, stay, "iron", seed + sx, rust=0.5, bevel=1, bevel_amp=1.5, outline=0.5, base=0.5)
    window(cv, 120, 276, 206, 346, seed + 40)
    door_opening(cv, 300, 292, 388, GY - 8, seed + 50)
    # lean-to tarp awning on the right + pole
    tarp(cv, [(558, 252), (706, 330), (706, 352), (672, 346), (640, 358), (604, 344), (558, 292)], seed + 60, "cloth")
    pole = m_rect(cv.w, cv.h, 696, 330, 704, GY)
    mat(cv, pole, "wood", seed + 61, rust=0, bevel=2, bevel_amp=1.5, outline=0.6, base=0.5, shadow=(2, 3, 0.4))
    drum(cv, 586, 676, 360, GY - 4, "iron_blue", seed + 62, rust=0.4)
    jerrycan(cv, 612, 390 + 40, 56, 70, "olive", seed + 63)
    bucket(cv, 560, GY - 52, 44, 50, seed + 64)
    ladder(cv, 28, 200, GY - 4, seed + 70)
    # roof sand + base sand
    xx = np.arange(W, dtype=np.float32)
    yr = 200 - 22 * np.exp(-((xx - 520) / 70) ** 2) - 12 * np.exp(-((xx - 120) / 50) ** 2)
    yline = 166 + (xx - 38) * (206 - 166) / (592 - 38)
    top_ = np.minimum(yr, yline)
    roof_m = (cv.Y >= (yline - 10 - 18 * np.exp(-((xx - 520) / 70) ** 2))[None, :]) & (cv.Y <= (yline + 8)[None, :]) & (cv.X > 340) & (cv.X < 580)
    roof_m = ndi.binary_opening(roof_m, structure=disk(2))
    sand_base(cv, seed + 80, GY - 2, amps=((420, 8), (150, 5), (60, 2)), tail_l=(110, 46), tail_r=(110, 30), ripple=0.5)
    cv.finish(0.3)
    return cv


def make_shack_b(seed=121):
    W, H = 860, 880
    GY = 846
    cv = Cv(W, H)
    DECK_Y = 520
    # ---- ground floor
    wall_panels(cv, 70, DECK_Y + 14, 640, GY, seed)
    # support posts under the balcony
    for px_ in (668, 776):
        post = m_rect(cv.w, cv.h, px_, DECK_Y + 22, px_ + 14, GY)
        Hp = cv.zeros()
        add_mask(Hp, post, 4)
        mat(cv, post, "wood_gray", seed + px_, H=Hp, rust=0, bevel=2, bevel_amp=2, outline=0.65, base=0.5, shadow=(3, 4, 0.45))
    for k in range(2):
        brace = m_line(cv.w, cv.h, [(668, GY - 60 - k * 100), (782, GY - 160 - k * 100)], 6)
        mat(cv, brace, "wood", seed + 800 + k, rust=0, bevel=2, bevel_amp=1.5, outline=0.6, base=0.5)
    door_opening(cv, 152, DECK_Y + 80, 240, GY - 8, seed + 10)
    window(cv, 400, DECK_Y + 96, 488, DECK_Y + 164, seed + 20)
    window(cv, 540, DECK_Y + 96, 600, DECK_Y + 164, seed + 21, bars=False)
    # ---- deck
    deck = m_rect(cv.w, cv.h, 46, DECK_Y, 816, DECK_Y + 22)
    Hd = cv.zeros()
    for gx in range(60, 816, 38):
        Hd += cv.groove_x(gx, 0.8, 1.6)
    Hd += (noise(cv.h, cv.w, (5, 60), seed + 3, octs=2) - 0.5) * 2
    add_mask(Hd, deck, 3)
    mat(cv, deck, "wood", seed + 30, H=Hd, rust=0, bevel=3, bevel_amp=2.5, outline=0.7, base=0.5, gain=1.8, shadow=(3, 5, 0.5))
    # ---- upper room
    wall_panels(cv, 120, 276, 478, DECK_Y, seed + 40, pals=("iron", "teal", "wood", "wood_gray", "olive"))
    roof_shed(cv, 96, 238, 520, 214, seed + 41, thick=26)
    window(cv, 168, 340, 252, 414, seed + 50)
    door_opening(cv, 372, 372, 450, DECK_Y - 6, seed + 51)
    solar_panel(cv, 304, 196, 170, 90, -0.06, seed + 52)
    # ---- railing on the balcony
    for rx_ in range(496, 816, 64):
        rp = m_rect(cv.w, cv.h, rx_, DECK_Y - 120, rx_ + 8, DECK_Y)
        mat(cv, rp, "iron", seed + rx_, rust=0.5, bevel=2, bevel_amp=2, outline=0.6, base=0.5, shadow=(2, 3, 0.4))
    for ry_ in (DECK_Y - 118, DECK_Y - 62):
        rr = m_rect(cv.w, cv.h, 492, ry_, 820, ry_ + 7)
        mat(cv, rr, "iron", seed + ry_, rust=0.5, bevel=2, bevel_amp=2, outline=0.6, base=0.5, shadow=(2, 3, 0.4))
    # ---- laundry rope + rags
    rope = m_line(cv.w, cv.h, [(496, DECK_Y - 300), (656, DECK_Y - 270), (816, DECK_Y - 302)], 2)
    cv.part(rope, None, P["iron"], base=0.3, outline=0)
    for lx, ly, lw, lh, pal in ((540, DECK_Y - 292, 40, 70, "cloth"), (610, DECK_Y - 280, 34, 56, "cloth_dark"), (700, DECK_Y - 282, 44, 78, "teal")):
        rag = m_poly(cv.w, cv.h, [(lx, ly), (lx + lw, ly + 2), (lx + lw + 4, ly + lh), (lx + lw * 0.5, ly + lh - 6), (lx - 3, ly + lh)])
        Hr = tri((cv.X - lx) / 9.0) * 3
        mat(cv, rag, pal if pal != "teal" else "cloth", seed + lx, H=Hr, rust=0, bevel=0, outline=0.6, base=0.5, gain=1.8)
    # ---- tarp awning from the upper wall to the railing
    tarp(cv, [(476, DECK_Y - 232), (824, DECK_Y - 196), (824, DECK_Y - 170), (780, DECK_Y - 182), (740, DECK_Y - 166), (690, DECK_Y - 184),
              (640, DECK_Y - 170), (590, DECK_Y - 188), (540, DECK_Y - 176), (476, DECK_Y - 196)], seed + 60, "cloth_dark")
    # ---- on-deck props
    drum(cv, 520, 606, DECK_Y - 130, DECK_Y - 2, "olive", seed + 70, rust=0.4)
    drum(cv, 612, 694, DECK_Y - 112, DECK_Y - 2, "iron_blue", seed + 71, rust=0.4)
    jerrycan(cv, 706, DECK_Y - 72, 56, 70, "cream", seed + 72)
    bucket(cv, 760, DECK_Y - 46, 40, 44, seed + 73)
    # ---- ladder from ground to the deck
    ladder(cv, 28, DECK_Y - 4, GY - 4, seed + 80)
    sand_base(cv, seed + 90, GY - 2, amps=((520, 9), (170, 5), (60, 2)), tail_l=(110, 46), tail_r=(110, 34), ripple=0.5)
    cv.finish(0.3)
    LAYOUT["shack_b"] = {"w": W, "h": H, "ground_row": GY, "deck_row": DECK_Y, "deck_x0": 46, "deck_x1": 816}
    return cv


# ================================================================ crane tower + platform
def make_crane_tower(seed=131):
    W, H = 800, 1620
    cv = Cv(W, H)
    rng = np.random.default_rng(seed)
    GY = 1590
    tx0, tx1 = 300, 470
    top_y = 330
    truss = np.zeros((H, W), bool)
    # chords
    truss |= m_rect(W, H, tx0, top_y, tx0 + 24, GY - 30)
    truss |= m_rect(W, H, tx1 - 24, top_y, tx1, GY - 30)
    seg = 140
    y = top_y
    while y + seg <= GY - 30:
        truss |= m_rect(W, H, tx0, y - 5, tx1, y + 5)
        truss |= m_line(W, H, [(tx0 + 12, y), (tx1 - 12, y + seg)], 9)
        truss |= m_line(W, H, [(tx1 - 12, y), (tx0 + 12, y + seg)], 9)
        y += seg
    truss |= m_rect(W, H, tx0, y - 5, tx1, y + 5)
    mat(cv, truss, "iron", seed, rust=0.5, streak=0.9, cell=60, base=0.5, gain=1.9, bevel=4, bevel_amp=3.2, outline=0.7,
        shadow=(4, 5, 0.5), fade=0.1, ao=0.6)
    # gusset plates at the joints
    y = top_y
    while y <= GY - 30:
        for gx in (tx0, tx1 - 24):
            gp = m_rect(W, H, gx - 4, y - 10, gx + 28, y + 12)
            Hg = cv.zeros()
            add_mask(Hg, gp, 3)
            for rx_ in (gx + 2, gx + 22):
                add_blob(Hg, rx_, y - 4, 2, 2)
                add_blob(Hg, rx_, y + 6, 2, 2)
            mat(cv, gp, "iron", seed + int(y) + gx, H=Hg, rust=0.5, cell=14, bevel=2, bevel_amp=2, outline=0.65, base=0.5)
        y += seg
    # ladder
    for lx in (498, 528):
        rail = m_rect(W, H, lx, top_y + 40, lx + 6, GY - 30)
        mat(cv, rail, "iron", seed + lx, rust=0.4, bevel=2, bevel_amp=2, outline=0.6, base=0.5, shadow=(2, 2, 0.4))
    for ry_ in range(top_y + 60, GY - 40, 32):
        rung = m_rect(W, H, 504, ry_, 530, ry_ + 5)
        cv.part(rung, cv.zeros() + 1, P["iron"], base=0.5, outline=0.55)
    for yy in range(top_y + 40, GY - 30, 150):
        br = m_rect(W, H, 470, yy, 500, yy + 6)
        cv.part(br, None, P["iron"], base=0.5, outline=0.55)
    # head
    head = m_rect(W, H, 250, 290, 520, 346)
    Hh = cv.zeros()
    add_mask(Hh, head, 5)
    mat(cv, head, "iron", seed + 1, H=Hh, rust=0.45, cell=40, base=0.5, gain=1.9, bevel=5, bevel_amp=3, outline=0.7, shadow=(4, 5, 0.5))
    # jib arm to the left (triangular truss)
    jib = np.zeros((H, W), bool)
    jib |= m_line(W, H, [(250, 296), (40, 334)], 14)
    jib |= m_line(W, H, [(250, 346), (40, 346)], 12)
    for k in range(6):
        xa = 250 - k * 35
        xb = xa - 35
        ya = 296 + (250 - xa) * (334 - 296) / 210
        yb = 296 + (250 - xb) * (334 - 296) / 210
        jib |= m_line(W, H, [(xa, ya), (xb, 346)], 7) | m_line(W, H, [(xa, 346), (xb, yb)], 7)
    mat(cv, jib, "iron", seed + 2, rust=0.5, cell=40, base=0.5, gain=1.9, bevel=3, bevel_amp=3, outline=0.7, shadow=(3, 4, 0.5))
    # counterweight chain + block
    for k in range(18):
        ln = m_ell(W, H, 48, 366 + k * 22, 7, 12) & ~m_ell(W, H, 48, 366 + k * 22, 3, 7)
        if k % 2:
            ln = m_ell(W, H, 48, 366 + k * 22, 4, 12) & ~m_ell(W, H, 48, 366 + k * 22, 1, 9)
        cv.part(ln, cv.zeros() + 1, P["iron"], base=0.45, outline=0.55)
    blk = m_rect(W, H, 6, 766, 92, 880)
    Hk = cv.zeros()
    add_mask(Hk, blk, 5)
    mat(cv, blk, "concrete", seed + 3, H=Hk, rust=0.2, cell=30, bevel=4, bevel_amp=3, outline=0.7, shadow=(4, 5, 0.5), base=0.5)
    # pulley wheel
    cx, cy, R = 396, 168, 150
    rr = np.sqrt((cv.X - cx) ** 2 + (cv.Y - cy) ** 2)
    ring = m_ell(W, H, cx, cy, R, R) & ~m_ell(W, H, cx, cy, R - 24, R - 24)
    Hr = np.sin(np.clip((rr - (R - 24)) / 24.0, 0, 1) * math.pi) * 6
    Hr += cv.groove_x(0, 1, 0)
    mat(cv, ring, "iron", seed + 4, H=Hr, rust=0.5, streak=0.3, cell=34, base=0.52, gain=1.9, bevel=0, outline=0.7, shadow=(5, 6, 0.55), ao=0.5)
    sp = np.zeros((H, W), bool)
    for a in np.linspace(0, 2 * math.pi, 9)[:-1]:
        sp |= m_line(W, H, [(cx, cy), (cx + math.cos(a) * (R - 22), cy + math.sin(a) * (R - 22))], 11)
    mat(cv, sp, "iron", seed + 5, rust=0.5, cell=30, base=0.5, gain=1.9, bevel=4, bevel_amp=3, outline=0.7, shadow=(3, 4, 0.5))
    hub = m_ell(W, H, cx, cy, 38, 38)
    Hh2 = np.clip(1 - rr / 38, 0, 1) * 9
    mat(cv, hub, "iron", seed + 6, H=Hh2, rust=0.45, cell=16, base=0.52, gain=1.9, outline=0.7, shadow=(3, 4, 0.5))
    cv.part(m_ell(W, H, cx, cy, 11, 11), None, P["rust"], base=0.6, outline=0.6)
    # footing
    foot = m_rect(W, H, 240, GY - 34, 530, GY + 22)
    Hf = cv.zeros()
    add_mask(Hf, foot, 5)
    mat(cv, foot, "concrete", seed + 7, H=Hf, rust=0.15, cell=40, bevel=5, bevel_amp=3.5, outline=0.7, shadow=(4, 5, 0.5), base=0.5)
    sand_base(cv, seed + 8, GY + 2, amps=((260, 5), (100, 3)), tail_l=(60, 20), tail_r=(60, 20), ripple=0.35)
    cv.finish(0.3)
    LAYOUT["crane"] = {"w": W, "h": H, "pulley_cx": cx, "pulley_cy": cy, "pulley_r": R, "ground_row": GY}
    return cv


def make_crane_platform(seed=141):
    W, H = 600, 560
    cv = Cv(W, H)
    cx = 300
    # chain from top
    for k in range(9):
        y = 6 + k * 20
        ln = m_ell(W, H, cx, y + 10, 8, 13) & ~m_ell(W, H, cx, y + 10, 4, 8) if k % 2 == 0 else m_ell(W, H, cx, y + 10, 5, 13) & ~m_ell(W, H, cx, y + 10, 2, 9)
        cv.part(ln, cv.zeros() + 1, P["iron"], base=0.45, outline=0.55)
    ring = m_ell(W, H, cx, 196, 20, 20) & ~m_ell(W, H, cx, 196, 11, 11)
    mat(cv, ring, "iron", seed, rust=0.4, bevel=0, outline=0.65, base=0.5, micro_h=0.1)
    DECK = 470
    for sx in (64, 536):
        sl = m_line(W, H, [(cx, 204), (sx, DECK - 210)], 6)
        mat(cv, sl, "iron", seed + sx, rust=0.5, bevel=2, bevel_amp=2, outline=0.6, base=0.5, shadow=(3, 4, 0.4))
    # railing posts, rails
    for rx_ in (56, 190, 300, 410, 528):
        rp = m_rect(W, H, rx_, DECK - 210, rx_ + 12, DECK)
        mat(cv, rp, "iron", seed + rx_, rust=0.5, bevel=3, bevel_amp=2, outline=0.65, base=0.5, shadow=(3, 4, 0.4))
    for ry_ in (DECK - 212, DECK - 140, DECK - 70):
        rr = m_rect(W, H, 52, ry_, 546, ry_ + 10)
        mat(cv, rr, "iron", seed + ry_, rust=0.5, bevel=3, bevel_amp=2, outline=0.65, base=0.5, shadow=(3, 4, 0.4))
    # chain-link mesh on one side
    mesh = m_rect(W, H, 68, DECK - 138, 188, DECK - 72)
    Hm = (tri((cv.X + cv.Y) / 10.0) * tri((cv.X - cv.Y) / 10.0)) * 1.0
    cv.part(mesh & ((np.sin((cv.X + cv.Y) / 5.0) > 0.2) | (np.sin((cv.X - cv.Y) / 5.0) > 0.2)), None, P["iron"], base=0.45, outline=0.0)
    # deck
    deck = m_rect(W, H, 36, DECK, 566, DECK + 34)
    Hd = cv.zeros()
    for gx in range(44, 566, 14):
        Hd += cv.groove_x(gx, 1.0, 2.0)
    add_mask(Hd, deck, 3)
    mat(cv, deck, "iron", seed + 30, H=Hd, rust=0.5, streak=0.6, cell=30, bevel=4, bevel_amp=3, outline=0.7, base=0.5, gain=1.9, shadow=(4, 6, 0.5))
    frame = m_rect(W, H, 28, DECK + 24, 574, DECK + 40)
    mat(cv, frame, "iron", seed + 31, rust=0.5, cell=26, bevel=3, bevel_amp=2.5, outline=0.7, base=0.46, shadow=(3, 5, 0.5))
    # toe board
    tb = m_rect(W, H, 40, DECK - 18, 560, DECK)
    mat(cv, tb, "iron", seed + 32, rust=0.5, cell=26, bevel=2, bevel_amp=2, outline=0.6, base=0.48)
    # crates on deck
    crate = m_rect(W, H, 380, DECK - 96, 470, DECK - 18)
    Hc = cv.zeros()
    for gx in range(384, 470, 18):
        Hc += cv.groove_x(gx, 0.8, 1.8)
    add_mask(Hc, crate, 3)
    mat(cv, crate, "wood", seed + 40, H=Hc, rust=0, bevel=3, bevel_amp=2, outline=0.65, base=0.5, shadow=(3, 4, 0.45))
    cv.finish(0.3)
    LAYOUT["platform"] = {"w": W, "h": H, "deck_row": DECK, "chain_x": cx}
    return cv


# ================================================================ pipe, rupture, trestle, steam
def _pipe_base(cv, seed, rupture=False):
    W, H = cv.w, cv.h
    cy, R = 170, 150
    body = m_rect(W, H, 0, cy - R, W, cy + R)
    dy = np.clip((cv.Y - cy) / R, -1, 1)
    Hh = (np.sqrt(1 - dy * dy) * R * 0.55).astype(np.float32)
    # circumferential welds / plates
    for wx in (170, 340, 682, 852):
        Hh += cv.groove_x(wx, 1.4, 3.0)
        for ry_ in range(cy - R + 14, cy + R - 10, 22):
            add_blob(Hh, wx - 7, ry_, 1.8, 2.2)
            add_blob(Hh, wx + 7, ry_, 1.8, 2.2)
    Hh += cv.groove_y(cy - 45, 1.2, 2.2)
    # flanges at x=0 and x=512 (periodic)
    fl = m_rect(W, H, 0, cy - R - 12, 22, cy + R + 12) | m_rect(W, H, W - 22, cy - R - 12, W, cy + R + 12) | m_rect(W, H, 502, cy - R - 12, 522, cy + R + 12)
    Hh += fl * 5.0
    for fx in (6, W - 6, 512):
        for ry_ in range(cy - R, cy + R + 1, 36):
            add_blob(Hh, fx, ry_ + 6, 4, 2)
    Hh += (noise(H, W, 90, seed, octs=3) - 0.5) * 6
    full = body | fl
    return full, Hh, cy, R


def make_pipe(seed=151):
    W, H = 1024, 340
    cv = Cv(W, H)
    full, Hh, cy, R = _pipe_base(cv, seed)
    mat(cv, full, "iron", seed, H=Hh, rust=0.24, streak=1.0, alt="rust", cell=70, base=0.46, gain=1.8, bevel=0, outline=0.7, ao=0.5,
        fade=0.12, strength=1.0)
    cv.finish(0.3)
    return cv


def make_pipe_rupture(seed=152):
    W, H = 1024, 340
    cv = Cv(W, H)
    full, Hh, cy, R = _pipe_base(cv, seed)
    hole_pts = [(380, 78), (430, 60), (470, 84), (520, 66), (560, 96), (588, 150), (566, 206), (512, 232), (452, 224), (404, 196), (372, 144)]
    hole = m_poly(W, H, hole_pts)
    body = full & ~ndi.binary_dilation(hole, structure=disk(1))
    Hh2 = Hh.copy()
    ring = ndi.binary_dilation(hole, structure=disk(12)) & ~hole
    add_mask(Hh2, ring, 9, 3.0)
    mat(cv, full & ~hole, "iron", seed, H=Hh2, rust=0.26, streak=1.0, alt="rust", cell=70, base=0.46, gain=1.8, bevel=0, outline=0.7,
        ao=0.5, fade=0.12)
    # interior cavity
    cv.part(hole, cv.zeros(), P["interior"], base=0.36, tone=-0.05 + 0.08 * noise(H, W, 20, seed + 4, octs=2), outline=0.75)
    # curled petals
    for i, (a, b, c) in enumerate([[(372, 144), (340, 96), (386, 110)], [(380, 78), (402, 30), (440, 66)], [(560, 96), (606, 74), (594, 130)],
                                   [(566, 206), (612, 232), (576, 252)], [(404, 196), (380, 244), (430, 226)]]):
        pt = m_poly(W, H, [a, b, c])
        Hp = cv.zeros()
        add_mask(Hp, pt, 5, 1.5)
        mat(cv, pt, "iron", seed + 20 + i, H=Hp, rust=0.6, cell=14, base=0.55, gain=2.0, bevel=2, bevel_amp=3, outline=0.7, shadow=(3, 4, 0.5))
    cv.finish(0.3)
    LAYOUT["rupture"] = {"w": W, "h": H, "hole_cx": 478, "hole_cy": 148}
    return cv


def make_trestle(seed=161):
    W, H = 400, 300
    cv = Cv(W, H)
    members = np.zeros((H, W), bool)
    members |= m_line(W, H, [(200, 30), (60, 290)], 24)
    members |= m_line(W, H, [(200, 30), (340, 290)], 24)
    members |= m_line(W, H, [(110, 200), (290, 200)], 14)
    members |= m_line(W, H, [(110, 200), (260, 120)], 10) | m_line(W, H, [(290, 200), (140, 120)], 10)
    members |= m_line(W, H, [(86, 250), (314, 250)], 12)
    mat(cv, members, "iron", seed, rust=0.55, streak=0.9, cell=40, base=0.5, gain=1.9, bevel=4, bevel_amp=3.2, outline=0.7, shadow=(4, 5, 0.5), ao=0.5)
    sad = m_poly(W, H, [(120, 38), (280, 38), (240, 6), (160, 6)]) | m_rect(W, H, 150, 0, 250, 14)
    Hs = cv.zeros()
    add_mask(Hs, sad, 4)
    mat(cv, sad, "iron", seed + 1, H=Hs, rust=0.5, cell=24, base=0.5, gain=1.9, bevel=4, bevel_amp=3, outline=0.7, shadow=(3, 4, 0.5))
    for fx in (30, 270):
        ft = m_rect(W, H, fx, 270, fx + 100, 300)
        Hf = cv.zeros()
        add_mask(Hf, ft, 4)
        mat(cv, ft, "concrete", seed + fx, H=Hf, rust=0.15, cell=30, bevel=4, bevel_amp=3, outline=0.7, shadow=(3, 4, 0.5), base=0.5)
    cv.finish(0.3)
    return cv


def make_steam(frames=4, seed=171, W=320, H=560):
    out = []
    base_n = noise(H * 2, W, 34, seed, octs=4)
    for f in range(frames):
        cv = Cv(W, H)
        off = int(f * H * 2 / frames * 0.5)
        n = np.roll(base_n, -off, axis=0)[:H]
        n2 = np.roll(noise(H * 2, W, 12, seed + 1, octs=3), -off * 2, axis=0)[:H]
        yy = (H - cv.Y) / H                      # 0 at the source (bottom), 1 at top
        hw = 26 + yy * 120
        sway = np.sin(yy * 5.0 + f * 1.4) * 22 * yy
        d = 1.0 - np.abs(cv.X - (W / 2 + sway)) / hw
        dens = np.clip(d, 0, 1) * (1 - yy) ** 0.7 * (0.35 + n * 0.95) * (0.7 + n2 * 0.5)
        v = np.clip(dens * 1.6, 0, 1)
        bay = cv.bay
        alpha_lv = np.floor(v * 4 + (bay - 0.5) * 0.9 + 0.5)
        keep = alpha_lv >= 1
        shade = np.clip(0.35 + (n2 - 0.5) * 0.7 + (1 - yy) * 0.25, 0, 1)
        n_r = len(P["steam"])
        idx = np.clip(np.floor(shade * (n_r - 1) + (bay - 0.5) * 0.8 + 0.5), 0, n_r - 1).astype(int)
        cv.rgb = P["steam"][idx]
        cv.a = keep
        # fake translucency by thinning with stronger dither at low density
        thin = (alpha_lv == 1) & (bay > 0.5)
        cv.a &= ~thin
        out.append(cv)
    return out


# ================================================================ dunes
def make_dune(name, W, H, seed, hump=(0.5, 120), width_amp=0.8):
    cv = Cv(W, H)
    xs = np.arange(W, dtype=np.float32)
    x = xs / W
    prof = H - 20 - hump[1] * np.exp(-((x - hump[0]) / 0.22) ** 2) - 0.45 * hump[1] * np.exp(-((x - hump[0] + 0.22) / 0.12) ** 2)
    prof += np.sin(x * 40 + seed) * 2.0
    taper = smooth(x, 0.0, 0.18) * smooth(1 - x, 0.0, 0.18)
    prof = H - (H - prof) * taper
    m = cv.Y >= prof[None, :]
    paint_sand(cv, m, seed + 3, prof, ripple=0.5, shadow=None)
    cv.finish(0.3, outline=False)
    return cv


if __name__ == "__main__":
    import sys, time
    which = sys.argv[1:] or ["ramp", "shacks", "crane", "pipe", "steam", "dune"]
    for w in which:
        t = time.time()
        img = None
        if w == "ramp":
            img = make_ramp().save("Rubble_Ramp")
        elif w == "shacks":
            img = make_shack_a().save("Shack_A")
            preview(img, "shack_a")
            img = make_shack_b().save("Shack_B")
        elif w == "crane":
            img = make_crane_tower().save("Crane_Tower")
            preview(img, "crane_tower", maxw=700)
            img = make_crane_platform().save("Crane_Platform")
        elif w == "pipe":
            img = make_pipe().save("Pipe_Seg")
            preview(img, "pipe")
            img = make_pipe_rupture().save("Pipe_Rupture")
            preview(img, "pipe_rupture")
            img = make_trestle().save("Pipe_Trestle")
        elif w == "steam":
            fr = make_steam()
            for i, cv in enumerate(fr):
                img = cv.save("Steam_%d" % i)
        elif w == "dune":
            img = make_dune("a", 1500, 300, 5, (0.5, 150)).save("Dune_A")
            img = make_dune("b", 1000, 240, 9, (0.4, 110)).save("Dune_B")
        if img is not None:
            preview(img, w, maxw=1500)
        print(w, round(time.time() - t, 1), "s")
    json.dump(LAYOUT, open(os.path.join(OUT, "layout_struct.json"), "w"))
