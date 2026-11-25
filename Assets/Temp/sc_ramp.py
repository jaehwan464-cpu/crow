from slum_px import *
from sc_props import rot_rect, sand_base
from sc_struct import LAYOUT
import json


def make_ramp(seed=101):
    W, H = 1400, 620
    GY = 580                  # ground row (sprite bottom has 40px burial)
    SX0, SX1 = 70, 1290       # slab surface start / end (x)
    SLOPE = 0.29
    TH = 78
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    rng = np.random.default_rng(seed)
    xs = np.arange(W, dtype=np.float32)

    def ys(x):
        return GY - (np.clip(x, SX0, SX1) - SX0) * SLOPE

    top = ys(xs).astype(np.float32)
    under = top + TH
    XW = 720                       # sand wedge ends here
    y_wedge_end = float(ys(XW) + TH)

    # ---- cavity (visible between sand wedge and right retaining wall)
    cav = (X >= XW - 20) & (X <= SX1) & (Y >= under[None, :] - 4) & (Y <= GY + 12)
    tcav = -0.03 + 0.05 * noise(H, W, 40, 3, octs=2) - 0.08 * smooth((X - XW) / 500.0, 0, 1)
    cv.part(cav, cv.zeros(), P["interior"], base=0.34, gain=1.0, tone=tcav, outline=0.0)

    # ---- retaining wall of the plateau at the right end
    wall = m_rect(W, H, SX1, int(ys(SX1)), W, GY + 20)
    Hw = cv.zeros()
    for gy in range(int(ys(SX1)) + 64, GY, 64):
        Hw += cv.groove_y(gy, 1.2, 2.6)
    for gx in (SX1 + 54, SX1 + 108):
        Hw += cv.groove_x(gx, 1.2, 2.4)
    Hw += (noise(H, W, 30, seed + 1, octs=3) - 0.5) * 5
    mat(cv, wall, "concrete", seed + 2, H=Hw, rust=0.15, alt="rust", cell=60, base=0.48, gain=1.9, bevel=0, outline=0.0, ao=0.5, fade=0.12)

    # ---- piers
    for px_, pw in ((900, 100), (1180, 104)):
        ytop = float(ys(px_) + TH - 10)
        pier = m_poly(W, H, [(px_, GY + 8), (px_ + 6, ytop + 12), (px_ + pw * 0.35, ytop - 2), (px_ + pw * 0.7, ytop + 10), (px_ + pw, ytop + 2),
                             (px_ + pw + 6, GY + 8)])
        Hp = (noise(H, W, 30, seed + px_, octs=3) - 0.5) * 6
        for gy in range(int(ytop) + 40, GY, 52):
            Hp += cv.groove_y(gy + int(rng.integers(-4, 4)), 1.0, 2.0)
        mat(cv, pier, "concrete", seed + px_, H=Hp, rust=0.22, streak=0.9, alt="rust", cell=50, base=0.5, gain=1.9, bevel=5, bevel_amp=3,
            outline=0.65, shadow=(4, 4, 0.45), fade=0.12, ao=0.7)
        for k in range(5):
            bx = px_ + 12 + k * (pw - 24) / 4
            bar = m_line(W, H, [(bx, ytop + 10), (bx + rng.uniform(-6, 8), ytop - rng.uniform(18, 40))], 3)
            cv.part(bar, None, P["rust"], base=0.5, outline=0.5)

    # ---- slab body
    slab = m_poly(W, H, [(SX0 - 4, GY + 4), (SX0 + 2, float(ys(SX0 + 4)) + TH * 0.45), (SX0 + 54, float(ys(SX0 + 54)) + TH * 0.8),
                         (SX0 + 120, float(ys(SX0 + 120)) + TH + 8), (SX1 + 10, float(ys(SX1)) + TH + 8), (SX1 + 10, float(ys(SX1))),
                         (SX0 - 4, float(ys(SX0)))])
    for _ in range(16):
        cx = rng.uniform(SX0 + 150, SX1 - 30)
        cy = float(ys(cx) + TH + rng.uniform(-2, 6))
        slab &= ~m_ell(W, H, cx, cy, rng.uniform(10, 28), rng.uniform(6, 15))
    Hs = (noise(H, W, 40, seed, octs=4) - 0.5) * 7
    for _ in range(110):
        cx = rng.uniform(SX0 + 20, SX1)
        cy = float(ys(cx)) + rng.uniform(8, TH - 6)
        add_blob(Hs, cx, cy, rng.uniform(2.5, 6.0), -rng.uniform(1.5, 3.4))
    # vertical form joints
    for jx in range(int(SX0 + 180), int(SX1), 250):
        Hs += cv.groove_x(jx, 1.1, 2.4) * ((Y > top[None, :]) & (Y < under[None, :]))
    crk = np.zeros((H, W), bool)
    for _ in range(10):
        cx = rng.uniform(SX0 + 60, SX1 - 40)
        pts = [(cx, float(ys(cx)) + 2)]
        for s in range(5):
            pts.append((pts[-1][0] + rng.uniform(-14, 14), pts[-1][1] + rng.uniform(10, TH / 4.5)))
        crk |= m_line(W, H, pts, 2)
    crk &= slab
    Hs -= ndi.gaussian_filter(crk.astype(np.float32), 0.6) * 5
    mat(cv, slab, "concrete", seed + 3, H=Hs, rust=0.2, streak=1.0, alt="rust", cell=80, base=0.52, gain=1.9, bevel=7, bevel_amp=3.5,
        outline=0.65, shadow=(5, 5, 0.5), fade=0.12, ao=0.6, edge_hi=0.4)
    cv.part(crk, None, P["concrete"], base=0.08, outline=0)
    asph = slab & (Y <= top[None, :] + 15)
    cv.part(asph, (noise(H, W, 4, seed + 4, octs=3) - 0.5) * 3, P["iron"], base=0.36, gain=1.5, tone=micro(cv, seed + 5, 0.05), outline=0.0, dither=0.6)
    for dx_ in range(int(SX0 + 150), int(SX1 - 70), 130):
        y0_, y1_ = float(ys(dx_)), float(ys(dx_ + 64))
        dm = m_poly(W, H, [(dx_, y0_ + 5), (dx_ + 64, y1_ + 5), (dx_ + 64, y1_ + 10), (dx_, y0_ + 10)]) & slab
        cv.part(dm, None, P["cream"], alt=P["iron"], altmask=rust_mask(cv, seed + dx_, 0.6, 0.0, 10), base=0.38, outline=0)
    for k in range(6):
        sy = float(ys(SX0 + 24)) + 6 + k * 11
        bar = m_line(W, H, [(SX0 + 30, sy), (SX0 - 20 - rng.uniform(0, 30), sy + rng.uniform(4, 22))], 3)
        cv.part(bar, None, P["rust"], base=0.55, outline=0.55)
    for k in range(8):
        bx = rng.uniform(SX0 + 180, SX1 - 80)
        by = float(ys(bx)) + TH + 2
        bar = m_line(W, H, [(bx, by - 6), (bx + rng.uniform(-8, 8), by + rng.uniform(14, 32))], 3)
        cv.part(bar, None, P["rust"], base=0.5, outline=0.5)

    # ---- guard rail remains: posts perpendicular to the slope, beam parallel to it
    ang = math.atan(SLOPE)
    nx, ny = math.sin(ang), -math.cos(ang)          # slab surface normal (pointing up)
    posts = list(range(780, 1270, 94))
    for i, px_ in enumerate(posts):
        lean = rng.uniform(-0.12, 0.12)
        p0 = (px_, float(ys(px_)) + 3)
        ph = 64 if i != 3 else 24
        p1 = (px_ + nx * ph + ph * lean, float(ys(px_)) + ny * ph)
        post = m_line(W, H, [p0, p1], 12)
        mat(cv, post, "iron", seed + 200 + i, rust=0.45, streak=0.5, cell=14, bevel=3, bevel_amp=2.5, outline=0.65, base=0.5, shadow=(3, 3, 0.4))
    off = 52
    for seg, (xa, xb) in enumerate(((762, 960), (1000, 1160), (1190, 1288))):
        pts = []
        for x in range(xa, xb + 1, 8):
            sag = 0.0
            if seg == 1:
                sag = ((x - xa) / (xb - xa)) ** 2 * 20
            pts.append((x + nx * off, float(ys(x)) + ny * off + sag))
        beam = m_line(W, H, pts, 20)
        mat(cv, beam, "iron", seed + 300 + seg, rust=0.45, streak=0.4, cell=30, bevel=6, bevel_amp=4, outline=0.7, base=0.52, gain=1.9, shadow=(3, 4, 0.45))
        for dyk in (-5, 5):
            groove = m_line(W, H, [(x, y + dyk) for x, y in pts], 1)
            cv.part(groove & beam, None, P["iron"], base=0.12, outline=0)

    # ---- sand wedge buried under the lower slab, falling away to the ground
    wy = np.where(xs <= XW, under - 30, y_wedge_end - 30 + (xs - XW) * 1.25)
    wy = np.minimum(wy, GY + 6)
    wmask = (X >= 100) & (Y >= wy[None, :])
    paint_sand(cv, wmask, seed + 400, wy.astype(np.float32), ripple=0.5, shadow=(0, -3, 0.45))

    # ---- front mound + continuous ground sand
    yg = sand_profile(W, GY + 4, [(1100, 5), (300, 4), (90, 2)], seed + 410, rough=3)
    mound = 62 * np.exp(-((xs - 150) / 130) ** 2)
    yg_m = (yg - mound).astype(np.float32)
    paint_sand(cv, Y >= yg_m[None, :], seed + 420, yg_m, ripple=0.5, shadow=(0, -3, 0.45))

    # ---- sand cap on the plateau wall
    cap = m_rect(W, H, SX1 - 2, int(ys(SX1)) - 2, W, int(ys(SX1)) + 14)
    paint_sand(cv, cap, seed + 430, None, ripple=0.4)

    # ---- rubble chunks
    for _ in range(16):
        cx = rng.uniform(60, 760) if rng.random() < 0.55 else rng.uniform(900, 1280)
        cy = GY + rng.uniform(-6, 10)
        r = rng.uniform(14, 32)
        n = int(rng.integers(5, 8))
        pts = [(cx + math.cos(a) * r * rng.uniform(0.7, 1.15), cy + math.sin(a) * r * 0.75 * rng.uniform(0.7, 1.15)) for a in np.linspace(0, 2 * math.pi, n, endpoint=False)]
        ch = m_poly(W, H, pts)
        Hc = cv.zeros()
        add_mask(Hc, ch, 6, 2.0)
        mat(cv, ch, "concrete", seed + 500 + int(cx), H=Hc, rust=0.15, cell=14, base=0.52, gain=1.9, bevel=3, bevel_amp=3, outline=0.7, shadow=(3, 4, 0.5), micro_h=0.8)
    cv.finish(0.3)
    LAYOUT["ramp"] = {"w": W, "h": H, "ground_row": GY, "x0": SX0, "x1": SX1, "y1": float(ys(SX1)), "slope": SLOPE}
    return cv


if __name__ == "__main__":
    img = make_ramp().save("Rubble_Ramp")
    preview(img, "ramp", maxw=1400)
    json.dump(LAYOUT, open(os.path.join(OUT, "layout_ramp.json"), "w"))
