from slum_px import *


# ---------------------------------------------------------------- helpers
def corr_tilt(cv, cx, cy, ang, period, amp):
    c, s = math.cos(ang), math.sin(ang)
    u = (cv.X - cx) * c + (cv.Y - cy) * s
    return amp * tri(u / period)


def rot_rect(cv, cx, cy, w, h, ang):
    c, s = math.cos(ang), math.sin(ang)
    pts = []
    for dx, dy in [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]:
        pts.append((cx + dx * c - dy * s, cy + dx * s + dy * c))
    return m_poly(cv.w, cv.h, pts)


def sand_base(cv, seed, top, amps=((500, 8), (160, 5), (60, 2)), tail_l=None, tail_r=None, ripple=0.55):
    W = cv.w
    yg = sand_profile(W, top, list(amps), seed, rough=3)
    xx = np.arange(W, dtype=np.float32)
    if tail_l:
        yg -= tail_l[1] * np.exp(-((xx - 0) / tail_l[0]) ** 2)
    if tail_r:
        yg -= tail_r[1] * np.exp(-((xx - W) / tail_r[0]) ** 2)
    m = cv.Y >= yg[None, :]
    paint_sand(cv, m, seed + 5, yg, ripple=ripple, shadow=(0, -3, 0.45))
    return yg


def stitched(cv, mask_rect_pts, seed):
    pass


def sandbag(cv, x, y, w, h, seed, tint=0.0):
    m = m_rrect(cv.w, cv.h, x, y, x + w, y + h, int(h * 0.46))
    H = cv.zeros()
    # lumpy fill
    H += (noise(cv.h, cv.w, 14, seed, octs=2) - 0.5) * 3.0
    mat(cv, m, "cloth", seed, H=H, rust=0, bevel=int(h * 0.5), bevel_amp=h * 0.12, base=0.58 + tint, gain=1.5, outline=0.55,
        tone=0.06, fade=0.09, ao=0.5, shadow=(2, 3, 0.35), dither=0.7)
    # stitched seam along the top
    seam = np.zeros((cv.h, cv.w), bool)
    for sx in range(int(x + h * 0.4), int(x + w - h * 0.4), 7):
        seam[int(y + h * 0.30):int(y + h * 0.30) + 2, sx:sx + 4] = True
    seam &= m
    cv.part(seam, None, P["cloth_dark"], base=0.35, outline=0)
    # tie knot
    kn = m_ell(cv.w, cv.h, x + w - h * 0.35, y + h * 0.38, 5, 4) & m
    cv.part(kn, None, P["cloth_dark"], base=0.5, outline=0.4)


def drum(cv, x0, x1, y0, y1, pal, seed, lying=False, label=True, rust=0.45):
    W_, H_ = cv.w, cv.h
    ry = 11
    body = m_rect(W_, H_, x0, y0 + ry, x1, y1 - ry) | m_ell(W_, H_, (x0 + x1) / 2, y0 + ry, (x1 - x0) / 2, ry) | \
        m_ell(W_, H_, (x0 + x1) / 2, y1 - ry, (x1 - x0) / 2, ry)
    Hh = drum_height(cv, x0, x1, y0, y1)
    for gy in (y0 + 26, y0 + (y1 - y0) // 2, y1 - 26):
        Hh += cv.groove_y(gy, 1.6, 3.2)
        Hh += cv.groove_y(gy + 6, 1.0, -1.5)
    for _ in range(4):
        add_blob(Hh, np.random.default_rng(seed).uniform(x0 + 15, x1 - 15) + _ * 3, y0 + 30 + _ * 18, 14, -2.2)
    mat(cv, body, pal, seed, H=Hh, rust=rust, streak=0.9, cell=30, base=0.5, gain=1.8, bevel=0, outline=0.55, ao=0.4,
        shadow=(2, 3, 0.35), tone=0.05, fade=0.08)
    # label band
    if label:
        lab = m_rect(W_, H_, x0, y0 + 44, x1, y0 + 66) & body
        cv.part(lab, Hh * 0.6, P["cream"], alt=P["rust"], altmask=rust_mask(cv, seed + 3, 0.6, 0.3, 14), base=0.5, gain=1.8,
                tone=micro(cv, seed + 4, 0.06), outline=0.0)
    # hazard stripe (muted)
    # lid
    lid = m_ell(W_, H_, (x0 + x1) / 2, y0 + ry, (x1 - x0) / 2 - 2, ry - 1)
    cv.part(lid, cv.zeros(), P["iron"], base=0.62, gain=1.0, tone=micro(cv, seed + 5, 0.05), outline=0.45)
    bung = m_ell(W_, H_, (x0 + x1) / 2 + 14, y0 + ry, 6, 3)
    cv.part(bung, None, P["rust"], base=0.45, outline=0.5)


def jerrycan(cv, x, y, w, h, pal, seed):
    W_, H_ = cv.w, cv.h
    body = m_rrect(W_, H_, x, y + 8, x + w, y + h, 9)
    Hh = cv.zeros()
    add_mask(Hh, body, 4, 1.5)
    # embossed X + ribs
    for k in range(3):
        Hh += cv.groove_y(y + 28 + k * 16, 0.9, 1.4)
    Hh += cv.groove_x(x + w * 0.5, 0.8, 1.2)
    rng = np.random.default_rng(seed)
    for _ in range(3):
        add_blob(Hh, rng.uniform(x + 8, x + w - 8), rng.uniform(y + 20, y + h - 10), rng.uniform(8, 16), -rng.uniform(1.5, 3.0))
    mat(cv, body, pal, seed, H=Hh, rust=0.12, streak=0.4, alt="rust", cell=24, base=0.52, gain=1.8, bevel=5, bevel_amp=3,
        outline=0.55, shadow=(2, 3, 0.35), tone=0.05, fade=0.08, ao=0.5)
    # handle
    hnd = m_rrect(W_, H_, x + 6, y, x + w * 0.58, y + 22, 7) & ~m_rrect(W_, H_, x + 14, y + 6, x + w * 0.58 - 8, y + 18, 4)
    cv.part(hnd, None, P[pal], base=0.5, outline=0.55)
    cap = m_rect(W_, H_, x + w * 0.64, y - 4, x + w * 0.88, y + 12)
    cv.part(cap, cv.zeros() + 1, P["rubber"], base=0.55, outline=0.6, bevel=3, bevel_amp=2)


def bucket(cv, x, y, w, h, seed):
    pts = [(x, y), (x + w, y), (x + w * 0.82, y + h), (x + w * 0.18, y + h)]
    m = m_poly(cv.w, cv.h, pts)
    Hh = drum_height(cv, x, x + w, y, y + h) * 1.1
    Hh += cv.groove_y(y + 8, 1.2, 2.0) + cv.groove_y(y + h - 10, 1.2, 2.0)
    mat(cv, m, "iron", seed, H=Hh, rust=0.4, streak=0.8, cell=20, base=0.5, gain=1.8, outline=0.55, shadow=(2, 3, 0.3), bevel=0)
    inner = m_ell(cv.w, cv.h, x + w / 2, y + 2, w / 2 - 2, 6)
    cv.part(inner, None, P["interior"], base=0.4, outline=0.5)


# ---------------------------------------------------------------- containers
def make_containers(seed=21):
    W, H = 960, 780
    cv = Cv(W, H)
    Y, X = cv.Y, cv.X
    rng = np.random.default_rng(seed)

    def container(x0, y0, x1, y1, pal, s, door_ids=True):
        body = m_rect(W, H, x0, y0, x1, y1)
        Hh = corrugation(cv, x0, 15, 1.9)
        Hh += (noise(H, W, 100, s, octs=3) - 0.5) * 5.0
        for _ in range(9):
            add_blob(Hh, rng.uniform(x0 + 40, x1 - 40), rng.uniform(y0 + 50, y1 - 40), rng.uniform(16, 44), -rng.uniform(3, 6))
        # top & bottom rails
        for ry0, ry1 in ((y0, y0 + 24), (y1 - 24, y1)):
            add_mask(Hh, m_rect(W, H, x0, ry0, x1, ry1), 7)
        for px0, px1 in ((x0, x0 + 30), (x1 - 30, x1)):
            add_mask(Hh, m_rect(W, H, px0, y0, px1, y1), 6)
        mat(cv, body, pal, s, H=Hh, rust=0.42, streak=0.95, cell=60, base=0.5, gain=1.8, bevel=3, bevel_amp=2, outline=0.6,
            shadow=(3, 4, 0.4), tone=0.06, fade=0.1, ao=0.6)
        # corner castings
        for cx_, cy_ in ((x0, y0), (x1 - 34, y0), (x0, y1 - 34), (x1 - 34, y1 - 34)):
            cm = m_rect(W, H, cx_, cy_, cx_ + 34, cy_ + 34)
            hc = cv.zeros()
            add_mask(hc, cm, 5)
            hc += cv.blob(cx_ + 17, cy_ + 17, 5, -3)
            mat(cv, cm, "iron", s + int(cx_), H=hc, rust=0.5, cell=14, base=0.5, gain=1.9, bevel=4, bevel_amp=3, outline=0.7)
        if door_ids:
            for k, (ix, iy, iw, ih) in enumerate([(x0 + 70, y0 + 52, 120, 26), (x0 + 70, y0 + 84, 56, 14)]):
                pm = m_rect(W, H, ix, iy, ix + iw, iy + ih) & body
                cv.part(pm, None, P["cream"], alt=P["rust"], altmask=rust_mask(cv, s + 30 + k, 0.7, 0.3, 14), base=0.55,
                        tone=micro(cv, s + 40 + k, 0.06) - 0.05, outline=0.0)
                for bx in range(ix + 6, ix + iw - 6, 14):
                    cv.part(m_rect(W, H, bx, iy + 5, bx + 6, iy + ih - 5) & pm, None, P["interior"], base=0.4, outline=0)
        return body

    # bottom (rust red)  -- ground floor
    bx0, bx1, by0, by1 = 50, 818, 436, 760
    b_body = container(bx0, by0, bx1, by1, "red", seed)
    # top container (olive green) overhanging
    tx0, tx1, ty0, ty1 = 138, 906, 110, 434
    t_body = container(tx0, ty0, tx1, ty1, "olive", seed + 100)

    # torn opening in the top container
    hole_pts = [(640, 150), (702, 142), (720, 176), (770, 150), (840, 160), (852, 214), (826, 262), (860, 318), (846, 392),
                (780, 404), (730, 392), (670, 402), (646, 340), (668, 290), (636, 236), (654, 192)]
    hole = m_poly(W, H, hole_pts) & t_body
    hole = ndi.binary_opening(hole, structure=disk(3))
    ring = ndi.binary_dilation(hole, structure=disk(9)) & ~hole & t_body
    hr = cv.zeros()
    add_mask(hr, ring, 5, 2.5)
    hr += (noise(H, W, 6, 5, octs=2) - 0.5) * 3
    mat(cv, ring, "iron", seed + 200, H=hr, rust=0.6, streak=0.3, cell=18, base=0.55, gain=2.0, bevel=0, outline=0.7,
        tone=0.06)
    # interior with back wall ribs
    ih = corrugation(cv, 0, 22, 2.5)
    ti = -0.1 + 0.07 * noise(H, W, 30, 3, octs=2) - 0.14 * smooth((X - 640) / 220.0, 0.0, 1.0)
    cv.part(hole, ih, P["interior"], base=0.42, gain=1.5, tone=ti, outline=0.7)
    # sand + floor inside
    fl = hole & (Y > 352)
    yfl = sand_profile(W, 360, [(160, 7), (60, 3)], 77)
    fl2 = hole & (Y >= yfl[None, :])
    paint_sand(cv, fl2, seed + 210, yfl, ripple=0.6)
    # bent peeled flap hanging from the top of the hole
    flap = m_poly(W, H, [(700, 146), (772, 150), (784, 226), (764, 286), (726, 246), (708, 190)]) & ~m_ell(W, H, 700, 100, 1, 1)
    hf = corrugation(cv, 700, 14, 3.0) + cv.blob(748, 210, 40, 5)
    mat(cv, flap, "olive", seed + 220, H=hf, rust=0.55, streak=0.8, cell=30, base=0.5, gain=1.9, bevel=4, bevel_amp=3,
        outline=0.7, shadow=(4, 5, 0.5), ao=0.6)

    # ladder on the left of the bottom container
    lx = 82
    for rx_ in (lx, lx + 34):
        rail = m_rect(W, H, rx_, 118, rx_ + 7, 764)
        mat(cv, rail, "iron", seed + 300 + rx_, rust=0.4, cell=30, base=0.5, gain=1.8, bevel=2, bevel_amp=2, outline=0.6,
            shadow=(2, 2, 0.4), micro_h=0.3)
    for ry_ in range(140, 760, 34):
        rung = m_rect(W, H, lx + 7, ry_, lx + 34, ry_ + 6)
        mat(cv, rung, "iron", seed + 400 + ry_, rust=0.4, cell=12, base=0.5, gain=1.8, bevel=2, bevel_amp=2, outline=0.6,
            shadow=(2, 2, 0.4))

    # sand drifts: roof of the top container (left), around the base
    xx = np.arange(W, dtype=np.float32)
    yr = np.full(W, 114.0, np.float32) - 16 * np.exp(-((xx - 300) / 90) ** 2) - 20 * np.exp(-((xx - 860) / 70) ** 2)
    roof = (Y >= yr[None, :]) & (Y <= 122) & (X > tx0 + 20) & (X < tx1 - 10) & ((np.exp(-((xx - 300) / 90) ** 2) + np.exp(-((xx - 860) / 70) ** 2)) > 0.1)[None, :]
    roof = ndi.binary_opening(roof, structure=disk(2))
    paint_sand(cv, roof, seed + 230, yr, ripple=0.5, shadow=(2, 3, 0.4))
    # floor-level drift between containers (overhang shadow)
    gap = m_rect(W, H, 50, 436, 138, 440)
    sand_base(cv, seed + 240, 724, amps=((600, 8), (180, 5), (70, 2.2)), tail_l=(130, 60), tail_r=(160, 40))
    cv.finish(0.3)
    return cv


# ---------------------------------------------------------------- barricade
def make_barricade(seed=31, broken=False):
    W, H = 600, 360
    cv = Cv(W, H)
    Y, X = cv.Y, cv.X
    rng = np.random.default_rng(seed)

    if not broken:
        # leaning corrugated tin sheets (back)
        sheets = [(150, 190, 120, 250, -0.10, "iron"), (250, 175, 128, 270, 0.06, "rust_p"), (370, 190, 118, 244, 0.13, "iron_blue"),
                  (470, 200, 110, 220, -0.05, "iron")]
        for i, (cx, cy, w, h, ang, pal) in enumerate(sheets):
            m = rot_rect(cv, cx, cy, w, h, ang)
            Hh = corr_tilt(cv, cx, cy, ang, 13, 2.6)
            Hh += (noise(H, W, 60, seed + i, octs=3) - 0.5) * 4
            pal_ = "iron" if pal == "rust_p" else pal
            mat(cv, m, pal_, seed + 10 + i, H=Hh, rust=0.55 if pal == "rust_p" else 0.4, streak=0.9, cell=40, base=0.52, gain=1.9,
                bevel=3, bevel_amp=2, outline=0.6, shadow=(3, 4, 0.4), fade=0.1)
            # nail heads
            for nx in np.linspace(cx - w * 0.38, cx + w * 0.38, 4):
                add_blob(Hh, nx, cy - h * 0.38, 2, 1)
        # wooden planks piece
        px0 = 214
        for i in range(7):
            x0_ = px0 + i * 26
            top = 78 + (i % 3) * 10 + rng.integers(-6, 6)
            m = m_rect(W, H, x0_, top, x0_ + 24, 290)
            Hh = cv.zeros()
            add_mask(Hh, m, 3)
            Hh += (noise(H, W, (80, 4), seed + 50 + i, octs=2) - 0.5) * 3
            Hh += cv.groove_x(x0_, 0.8, 1.8)
            mat(cv, m, "wood_gray" if i % 2 else "wood", seed + 60 + i, H=Hh, rust=0, bevel=2, bevel_amp=1.5, outline=0.6, base=0.5,
                gain=1.8, shadow=(2, 3, 0.4), tone=0.07, fade=0.1)
        for by_ in (122, 216):
            beam = m_rect(W, H, 206, by_, 412, by_ + 18)
            Hb = cv.zeros()
            add_mask(Hb, beam, 4)
            Hb += (noise(H, W, (6, 60), seed + by_, octs=2) - 0.5) * 2
            mat(cv, beam, "wood", seed + 70 + by_, H=Hb, rust=0, bevel=2, bevel_amp=2, outline=0.6, base=0.5, gain=1.8,
                shadow=(3, 4, 0.45))
            for nx in range(222, 404, 36):
                cv.part(m_ell(W, H, nx, by_ + 9, 3, 3), None, P["iron"], base=0.4, outline=0.5)
        # barbed wire on top
        wire_y = 62
        for k in range(12):
            cx_ = 60 + k * 40
            ring_ = m_ell(W, H, cx_, wire_y + (k % 2) * 3, 22, 17) & ~m_ell(W, H, cx_, wire_y + (k % 2) * 3, 19, 14)
            cv.part(ring_, cv.zeros() + 1, P["iron"], base=0.42, outline=0.5, bevel=1, bevel_amp=1)
        for yy_ in (wire_y - 14, wire_y + 14):
            ln = m_line(W, H, [(40, yy_), (300, yy_ + 3), (560, yy_)], 2)
            cv.part(ln, None, P["iron"], base=0.4, outline=0.4)
        for bx in range(60, 560, 26):
            by = wire_y - 14 + (bx // 26 % 2) * 28
            barb = m_line(W, H, [(bx - 4, by - 4), (bx + 4, by + 4)], 1) | m_line(W, H, [(bx - 4, by + 4), (bx + 4, by - 4)], 1)
            cv.part(barb, None, P["iron"], base=0.55, outline=0.0)
        # sandbag wall: three rows
        rows = [(300, 0), (262, 40), (224, 0)]
        for r_i, (ry, off) in enumerate(rows):
            n = 6 if r_i < 2 else 4
            x_start = 22 + (off if r_i == 1 else 0) + (60 if r_i == 2 else 0)
            for k in range(n):
                sandbag(cv, x_start + k * 90 - (30 if r_i == 1 else 0), ry, 96, 46, seed + 100 + r_i * 10 + k, tint=rng.uniform(-0.05, 0.05))
    else:
        # debris state: scattered planks / sheets + a few collapsed sandbags
        for i in range(6):
            cx = 90 + i * 85
            m = rot_rect(cv, cx, 318, 80, 14, rng.uniform(-0.35, 0.35))
            Hh = cv.zeros()
            add_mask(Hh, m, 3)
            mat(cv, m, "wood" if i % 2 else "wood_gray", seed + i, H=Hh, rust=0, bevel=2, bevel_amp=1.5, outline=0.6, base=0.5,
                shadow=(2, 3, 0.4))
        for i, (cx, cy, w, h, ang) in enumerate([(180, 300, 110, 40, 0.5), (400, 300, 100, 34, -0.35)]):
            m = rot_rect(cv, cx, cy, w, h, ang)
            Hh = corr_tilt(cv, cx, cy, ang, 12, 2.4)
            mat(cv, m, "iron", seed + 20 + i, H=Hh, rust=0.5, streak=0.6, cell=30, bevel=2, bevel_amp=1.5, outline=0.6,
                shadow=(2, 3, 0.4))
        for k in range(5):
            sandbag(cv, 40 + k * 100, 296 + (k % 2) * 6, 96, 46, seed + 300 + k)
    sand_base(cv, seed + 400, 332, amps=((300, 5), (110, 3)), tail_l=(60, 18), tail_r=(60, 18), ripple=0.35)
    cv.finish(0.3)
    return cv


# ---------------------------------------------------------------- barrels pile
def make_barrels(seed=41):
    W, H = 640, 360
    cv = Cv(W, H)
    rng = np.random.default_rng(seed)
    # back row standing drums
    drum(cv, 36, 146, 72, 296, "iron_blue", seed + 1, rust=0.45)
    drum(cv, 150, 262, 60, 296, "olive", seed + 2, rust=0.5)
    drum(cv, 266, 372, 82, 296, "red", seed + 3, rust=0.5)
    # jerrycan pyramid
    cans = [("iron_blue", 392, 220), ("olive", 462, 224), ("cream", 530, 222), ("olive", 426, 140), ("iron_blue", 498, 142),
            ("red", 462, 64)]
    for i, (pal, x, y) in enumerate(cans):
        jerrycan(cv, x, y, 72, 92, pal, seed + 20 + i)
    # buckets
    bucket(cv, 330, 230, 54, 64, seed + 40)
    bucket(cv, 580, 252, 46, 52, seed + 41)
    # fallen drum in front (lying)
    m = m_rrect(W, H, 90, 262, 330, 330, 20)
    Hh = cv.zeros()
    ry = (cv.Y - 296) / 34.0
    Hh += np.sqrt(np.clip(1 - np.clip(ry, -1, 1) ** 2, 0, 1)) * 14
    for gx in (130, 210, 290):
        Hh += cv.groove_x(gx, 1.6, 3.0)
    mat(cv, m, "iron", seed + 50, H=Hh, rust=0.55, streak=0.5, cell=30, base=0.5, gain=1.8, outline=0.6, shadow=(3, 4, 0.4), bevel=0)
    sand_base(cv, seed + 60, 322, amps=((260, 6), (90, 3)), tail_l=(60, 20), tail_r=(60, 26), ripple=0.35)
    cv.finish(0.3)
    return cv


# ---------------------------------------------------------------- tires + barbed wire
def tire_flat(cv, x, y, w, h, seed):
    m = m_rrect(cv.w, cv.h, x, y, x + w, y + h, int(h * 0.5))
    Hh = cv.zeros()
    ry = (cv.Y - (y + h / 2)) / (h / 2)
    Hh += np.sqrt(np.clip(1 - np.clip(ry, -1, 1) ** 2, 0, 1)) * 10
    Hh += tri((cv.X - x) / 16.0) * 2.0 * (np.abs(ry) < 0.6)
    Hh += (noise(cv.h, cv.w, 4, seed, octs=2) - 0.5) * 1.0
    mat(cv, m, "rubber", seed, H=Hh, rust=0, bevel=0, outline=0.7, base=0.52, gain=1.7, shadow=(3, 4, 0.5), tone=0.05, ao=0.6)


def make_tires(seed=51):
    W, H = 600, 300
    cv = Cv(W, H)
    rng = np.random.default_rng(seed)
    for k in range(4):
        tire_flat(cv, 30 + (k % 2) * 8, 230 - k * 44, 200, 46, seed + k)
    for k in range(3):
        tire_flat(cv, 250 + (k % 2) * 6, 236 - k * 44, 190, 44, seed + 10 + k)
    # upright tire leaning
    cx, cy = 480, 190
    R = 88
    outer = m_ell(W, H, cx, cy, R * 0.78, R)
    inner = m_ell(W, H, cx, cy, R * 0.36, R * 0.46)
    ring = outer & ~inner
    rr = np.sqrt(((cv.X - cx) / 0.78) ** 2 + (cv.Y - cy) ** 2)
    Hh = np.sin(np.clip((rr - R * 0.46) / (R - R * 0.46), 0, 1) * math.pi) * 12
    ang = np.arctan2(cv.Y - cy, cv.X - cx)
    Hh += tri(ang * 36 / (2 * math.pi)) * 2.5 * (rr > R * 0.78)
    mat(cv, ring, "rubber", seed + 30, H=Hh, rust=0, bevel=0, outline=0.7, base=0.52, gain=1.7, shadow=(4, 5, 0.5), ao=0.6)
    hub = m_ell(W, H, cx, cy, R * 0.34, R * 0.43)
    cv.part(hub, cv.zeros(), P["interior"], base=0.4, outline=0.6, tone=-0.04)
    # barbed wire coil (front)
    for k in range(9):
        cxk = 70 + k * 56
        a = m_ell(W, H, cxk, 262, 30, 24) & ~m_ell(W, H, cxk, 262, 27, 21)
        cv.part(a, cv.zeros() + 1, P["iron"], base=0.45, outline=0.5, bevel=1, bevel_amp=1)
    for bx in range(60, 560, 22):
        by = 262 + (-22 if (bx // 22) % 2 else 22)
        barb = m_line(W, H, [(bx - 5, by - 5), (bx + 5, by + 5)], 1) | m_line(W, H, [(bx - 5, by + 5), (bx + 5, by - 5)], 1)
        cv.part(barb, None, P["iron"], base=0.6, outline=0)
    sand_base(cv, seed + 60, 280, amps=((300, 5), (100, 3)), tail_l=(70, 24), tail_r=(70, 22), ripple=0.35)
    cv.finish(0.3)
    return cv


# ---------------------------------------------------------------- vending machine
def make_vending(seed=61):
    W, H = 230, 380
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    rng = np.random.default_rng(seed)
    body = m_rrect(W, H, 18, 14, 214, 366, 6)
    Hh = cv.zeros()
    add_mask(Hh, body, 4)
    for _ in range(4):
        add_blob(Hh, rng.uniform(40, 200), rng.uniform(260, 350), rng.uniform(10, 24), -rng.uniform(2, 4))
    mat(cv, body, "red", seed, H=Hh, rust=0.4, streak=0.9, cell=30, base=0.5, gain=1.8, bevel=5, bevel_amp=3, outline=0.65,
        shadow=(3, 4, 0.4), fade=0.1, ao=0.6)
    # top sign
    sign = m_rect(W, H, 32, 24, 200, 52)
    cv.part(sign, cv.zeros(), P["cream"], alt=P["rust"], altmask=rust_mask(cv, seed + 1, 0.55, 0.4, 14), base=0.4, gain=1.0,
            tone=-0.1 + micro(cv, seed + 2, 0.05), outline=0.7)
    for k in range(5):
        cv.part(m_rect(W, H, 44 + k * 28, 32, 62 + k * 28, 44) & sign, None, P["interior"], base=0.45, outline=0)
    # glass front with products
    gl = m_rect(W, H, 32, 62, 138, 262)
    cv.part(gl, cv.zeros(), P["interior"], base=0.4, tone=-0.05, outline=0.75)
    cols = ["olive", "teal", "cream", "red", "iron_blue"]
    for r in range(5):
        sy = 78 + r * 38
        shelf = m_rect(W, H, 32, sy + 28, 138, sy + 33)
        cv.part(shelf, None, P["iron"], base=0.5, outline=0.5)
        for c in range(6):
            if rng.random() < 0.18:
                continue
            pm = m_rrect(W, H, 38 + c * 16, sy + 4, 38 + c * 16 + 13, sy + 28, 3)
            Hp = cv.zeros()
            add_mask(Hp, pm, 3)
            mat(cv, pm, cols[(r + c) % 5], seed + r * 10 + c, H=Hp, rust=0, bevel=2, bevel_amp=2, outline=0.6, base=0.42, gain=1.8,
                micro_h=0.1)
    d = (X - 32) + (Y - 62) * 0.55
    streak = (smooth(np.sin(d / 16.0), 0.9, 0.99) * 0.5 + smooth(np.sin(d / 41.0 + 1), 0.93, 0.995) * 0.3) * 0.5
    ov = gl & (streak > 0.12)
    cv.part(ov, None, P["glass"], base=0.9, tone=0.0, outline=0)
    crk = np.zeros((H, W), bool)
    c0 = (96, 120)
    for ang in np.linspace(0, 6.28, 9)[:-1] + rng.uniform(-0.25, 0.25, 8):
        r = rng.uniform(30, 90)
        crk |= m_line(W, H, [c0, (c0[0] + math.cos(ang) * r * 0.5 + rng.uniform(-3, 3), c0[1] + math.sin(ang) * r * 0.5 + rng.uniform(-3, 3)),
                             (c0[0] + math.cos(ang) * r, c0[1] + math.sin(ang) * r)], 1)
    crk &= gl
    cv.part(crk, None, P["glass"], base=0.97, outline=0)
    # control panel
    cp = m_rect(W, H, 146, 62, 202, 262)
    Hc = cv.zeros()
    add_mask(Hc, cp, 3)
    mat(cv, cp, "iron_blue", seed + 90, H=Hc, rust=0.3, cell=20, base=0.45, gain=1.8, bevel=3, bevel_amp=2, outline=0.65)
    for r in range(4):
        for c in range(3):
            bm = m_rect(W, H, 154 + c * 16, 72 + r * 18, 164 + c * 16, 82 + r * 18)
            cv.part(bm, cv.zeros() + 1, P["cream"], alt=P["rust"], altmask=rust_mask(cv, seed + 91 + r * 3 + c, 0.5, 0.2, 8),
                    base=0.45, bevel=2, bevel_amp=1.5, outline=0.6)
    slot = m_rect(W, H, 160, 160, 190, 168)
    cv.part(slot, None, P["interior"], base=0.4, outline=0.6)
    led = m_rect(W, H, 158, 196, 192, 208)
    cv.part(led, cv.zeros(), P["teal"], base=0.25, outline=0.6, tone=0.0)
    cv.part(m_rect(W, H, 162, 199, 170, 205), None, P["teal"], base=0.75, outline=0)
    # dispenser
    dp = m_rect(W, H, 32, 276, 138, 330)
    cv.part(dp, cv.zeros(), P["interior"], base=0.4, tone=-0.06, outline=0.75)
    flap = m_poly(W, H, [(36, 280), (134, 280), (130, 300), (40, 304)])
    mat(cv, flap, "iron", seed + 99, rust=0.5, cell=12, bevel=2, bevel_amp=2, outline=0.6, base=0.45)
    # legs / base
    base_ = m_rect(W, H, 28, 366, 204, 376)
    mat(cv, base_, "iron", seed + 100, rust=0.4, cell=20, outline=0.6, bevel=2, bevel_amp=2)
    sand_base(cv, seed + 110, 366, amps=((120, 3), (50, 2)), tail_l=(40, 12), tail_r=(40, 12), ripple=0.3)
    cv.finish(0.3)
    return cv


# ---------------------------------------------------------------- wind turbine (mast + rotor)
def make_turbine_mast(seed=71):
    W, H = 200, 760
    cv = Cv(W, H)
    # lattice mast from y=140 to 740
    top_y, bot_y = 150, 748
    legs = []
    for sgn in (-1, 1):
        pts = [(100 + sgn * 10, top_y), (100 + sgn * 40, bot_y)]
        legs.append(m_line(W, H, pts, 9))
    lat = legs[0] | legs[1]
    for k in range(0, 8):
        y0 = top_y + k * 75
        y1 = y0 + 75
        xl0, xr0 = 100 - (10 + 30 * (y0 - top_y) / (bot_y - top_y)), 100 + (10 + 30 * (y0 - top_y) / (bot_y - top_y))
        xl1, xr1 = 100 - (10 + 30 * (y1 - top_y) / (bot_y - top_y)), 100 + (10 + 30 * (y1 - top_y) / (bot_y - top_y))
        lat |= m_line(W, H, [(xl0, y0), (xr1, y1)], 5)
        lat |= m_line(W, H, [(xr0, y0), (xl1, y1)], 5)
        lat |= m_line(W, H, [(xl1, y1), (xr1, y1)], 5)
    mat(cv, lat, "iron", seed, rust=0.5, streak=0.8, cell=40, base=0.5, gain=1.9, bevel=3, bevel_amp=3, outline=0.65,
        shadow=(2, 3, 0.4))
    # nacelle + tail
    nac = m_rrect(W, H, 60, 106, 150, 156, 12)
    Hn = cv.zeros()
    add_mask(Hn, nac, 4)
    mat(cv, nac, "teal", seed + 1, H=Hn, rust=0.4, cell=24, base=0.52, gain=1.9, bevel=5, bevel_amp=3, outline=0.65, shadow=(3, 4, 0.4))
    tail = m_poly(W, H, [(150, 120), (196, 100), (196, 150), (150, 142)])
    Ht = cv.zeros()
    add_mask(Ht, tail, 3)
    mat(cv, tail, "red", seed + 2, H=Ht, rust=0.5, cell=20, bevel=3, bevel_amp=2, outline=0.65, shadow=(3, 4, 0.4))
    # guy wires
    # base plate
    plate = m_rect(W, H, 52, 744, 148, 758)
    mat(cv, plate, "concrete", seed + 3, rust=0, bevel=3, bevel_amp=2, outline=0.6)
    sand_base(cv, seed + 4, 752, amps=((200, 3), (70, 2)), tail_l=(40, 8), tail_r=(40, 8), ripple=0.3)
    cv.finish(0.3)
    return cv


def make_turbine_rotor(seed=72):
    S = 340
    cv = Cv(S, S)
    cx = cy = S // 2
    n = 6
    for i in range(n):
        a0 = i * 2 * math.pi / n
        pts = []
        for r, wd, tw in [(30, 18, 0.0), (80, 34, 0.12), (140, 38, 0.30), (160, 22, 0.42)]:
            pts.append((r, wd, tw))
        left, right = [], []
        for r, wd, tw in pts:
            a = a0 + tw
            ux, uy = math.cos(a), math.sin(a)
            nx, ny = -uy, ux
            left.append((cx + ux * r + nx * wd * 0.5, cy + uy * r + ny * wd * 0.5))
            right.append((cx + ux * r - nx * wd * 0.5, cy + uy * r - ny * wd * 0.5))
        poly_ = left + right[::-1]
        m = m_poly(S, S, poly_)
        Hh = cv.zeros()
        add_mask(Hh, m, 4, 2.0)
        mat(cv, m, "iron_blue" if i % 2 else "iron", seed + i, H=Hh, rust=0.5, streak=0.4, cell=22, base=0.52, gain=1.9, bevel=4,
            bevel_amp=3, outline=0.7, shadow=(2, 3, 0.4))
    ring = m_ell(S, S, cx, cy, 168, 168) & ~m_ell(S, S, cx, cy, 160, 160)
    # no ring (open fan); hub
    hub = m_ell(S, S, cx, cy, 30, 30)
    Hh = cv.zeros()
    Hh += np.clip(1 - np.sqrt((cv.X - cx) ** 2 + (cv.Y - cy) ** 2) / 30, 0, 1) * 8
    mat(cv, hub, "iron", seed + 20, H=Hh, rust=0.5, cell=14, base=0.52, gain=1.9, outline=0.7)
    cap = m_ell(S, S, cx, cy, 12, 12)
    cv.part(cap, None, P["rust"], base=0.6, outline=0.6)
    cv.finish(0.3)
    return cv


# ---------------------------------------------------------------- power pole + cable span
POLE_ARM_Y = (92, 168)       # crossarm centre rows in the pole sprite
POLE_W = 176


def make_pole(seed=81):
    W, H = POLE_W, 860
    cv = Cv(W, H)
    rng = np.random.default_rng(seed)
    px = 88
    pole = m_poly(W, H, [(px - 15, 30), (px + 15, 30), (px + 20, 846), (px - 20, 846)])
    Hh = cv.zeros()
    Hh += (np.clip(1 - np.abs(cv.X - px) / 18, 0, 1)) * 8
    Hh += (noise(H, W, (150, 5), seed, octs=3) - 0.5) * 4
    for gy_ in range(120, 800, 64):
        add_blob(Hh, px + rng.uniform(-6, 6), gy_ + rng.uniform(-10, 10), 4, -3)
    mat(cv, pole, "wood_gray", seed, H=Hh, rust=0, bevel=0, outline=0.6, base=0.5, gain=1.8, shadow=(3, 4, 0.4), tone=0.07, fade=0.1, ao=0.4)
    for ay, aw in ((POLE_ARM_Y[0], 160), (POLE_ARM_Y[1], 124)):
        arm = m_rect(W, H, px - aw // 2, ay - 8, px + aw // 2, ay + 8)
        Ha = cv.zeros()
        add_mask(Ha, arm, 3)
        Ha += (noise(H, W, (4, 60), seed + ay, octs=2) - 0.5) * 2
        mat(cv, arm, "wood", seed + ay, H=Ha, rust=0, bevel=2, bevel_amp=2, outline=0.6, base=0.5, gain=1.8, shadow=(3, 4, 0.45))
        for ix in (px - aw // 2 + 10, px, px + aw // 2 - 10):
            ins = m_rect(W, H, ix - 4, ay - 22, ix + 4, ay - 8) | m_ell(W, H, ix, ay - 24, 8, 6)
            mat(cv, ins, "teal", seed + ix, rust=0, bevel=2, bevel_amp=2, outline=0.65, base=0.5, micro_h=0.1)
        brace = m_line(W, H, [(px - 8, ay + 8), (px - aw // 2 + 14, ay + 34)], 6) | m_line(W, H, [(px + 8, ay + 8), (px + aw // 2 - 14, ay + 34)], 6)
        mat(cv, brace, "wood", seed + ay + 5, rust=0, bevel=2, bevel_amp=2, outline=0.6, base=0.48)
    for by_ in (210, 260):
        band = m_rect(W, H, px - 19, by_, px + 19, by_ + 8)
        mat(cv, band, "iron", seed + by_, rust=0.6, bevel=1, bevel_amp=2, outline=0.6)
    # stones + sand at the base
    sand_base(cv, seed + 5, 836, amps=((160, 3), (60, 2)), tail_l=(40, 10), tail_r=(40, 10), ripple=0.3)
    cv.finish(0.3)
    return cv


def make_cable_span(seed=82, W=1024, H=170, y0=(30, 54, 92), sag=(54, 70, 62)):
    cv = Cv(W, H)
    x = np.arange(W)
    for k, (yy, sg) in enumerate(zip(y0, sag)):
        pts = [(int(xi), yy + sg * 4 * (xi / W) * (1 - xi / W)) for xi in range(0, W + 1, 8)]
        m = m_line(W, H, pts, 3)
        Hh = cv.zeros()
        add_mask(Hh, m, 2, 1.0)
        mat(cv, m, "iron", seed + k, H=Hh, rust=0, bevel=0, outline=0.0, base=0.3, gain=1.5, micro_h=0.0, tone=0.0, fade=0.0, ao=0)
    # hanging cloth rag + tied tarp on the middle cable
    for cx_, ln, pal in ((330, 42, "cloth"), (700, 56, "cloth_dark")):
        yy = y0[1] + sag[1] * 4 * (cx_ / W) * (1 - cx_ / W)
        rag = m_poly(W, H, [(cx_ - 7, yy), (cx_ + 7, yy), (cx_ + 11, yy + ln * 0.8), (cx_ + 2, yy + ln), (cx_ - 9, yy + ln * 0.7)])
        Hr = cv.zeros()
        Hr += tri((cv.X - cx_) / 8.0) * 3
        mat(cv, rag, pal, seed + cx_, H=Hr, rust=0, bevel=0, outline=0.6, base=0.5, gain=1.8)
    cv.finish(0.25, outline=False)
    return cv


if __name__ == "__main__":
    import sys
    which = sys.argv[1:] or ["containers", "barricade", "barrels", "tires", "vending", "turbine", "pole"]
    sheet = []
    import time
    for w in which:
        t = time.time()
        if w == "containers":
            img = make_containers().save("Containers_Stack")
        elif w == "barricade":
            img = make_barricade().save("Barricade_Intact")
            make_barricade(broken=True).save("Barricade_Debris")
        elif w == "barrels":
            img = make_barrels().save("Props_Barrels")
        elif w == "tires":
            img = make_tires().save("Props_Tires")
        elif w == "vending":
            img = make_vending().save("Props_Vending")
        elif w == "turbine":
            img = make_turbine_mast().save("Turbine_Mast")
            make_turbine_rotor().save("Turbine_Rotor")
        elif w == "pole":
            img = make_pole().save("Pole_Wood")
            make_cable_span().save("Cable_Span")
        preview(img, w)
        print(w, img.size, round(time.time() - t, 1), "s")
