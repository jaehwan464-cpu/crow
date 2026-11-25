from slum_px import *


def make_bus(seed=11):
    W, H = 1080, 480
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    rng = np.random.default_rng(seed)

    # ------------------------------------------------------------------ body
    body = m_poly(W, H, [(30, 160), (52, 104), (78, 92), (940, 92), (1004, 132), (1034, 206), (1034, 398), (30, 398)])
    body = ndi.binary_opening(body, structure=disk(15))

    hb = cv.zeros()
    # panel seams / ribs
    for sx in [150, 300, 452, 604, 756, 905]:
        hb += cv.groove_x(sx, 1.1, 2.6)
        rivet_row(hb, [sx - 5, sx + 5], 0, 0.1, 0)
        for ry in range(110, 392, 17):
            add_blob(hb, sx - 6, ry, 1.5, 2.0)
            add_blob(hb, sx + 6, ry, 1.5, 2.0)
    hb += cv.groove_y(262, 1.2, 2.4)
    hb += cv.groove_y(292, 1.2, 2.4)
    hb += cv.groove_y(246, 1.0, 1.6)
    hb += cv.groove_y(334, 1.2, 2.0)
    # beltline rail
    add_mask(hb, m_rect(W, H, 30, 238, 1034, 246), 2.5)
    # dents (oil canning)
    for _ in range(14):
        add_blob(hb, rng.uniform(80, 980), rng.uniform(250, 380), rng.uniform(18, 46), -rng.uniform(2.5, 5.0))
    for _ in range(6):
        add_blob(hb, rng.uniform(80, 980), rng.uniform(250, 380), rng.uniform(10, 24), rng.uniform(1.5, 3))
    hb += (noise(H, W, 90, seed, octs=3) - 0.5) * 6.0
    hb += (noise(H, W, 3, seed + 1, octs=2) - 0.5) * 0.35
    rust = rust_mask(cv, seed + 2, amount=0.27, streak=0.8, cell=64)
    rust = np.maximum(rust, 0.7 * smooth(noise(H, W, (210, 7), seed + 4, octs=2), 0.66, 0.85) * (Y > 250))
    tone = blotch(cv, seed + 3, 0.09, 110) + micro(cv, seed + 4, 0.05)
    tone += -0.06 * np.clip((Y - 300) / 100, 0, 1)  # dirt toward the bottom
    cv.part(body, hb, P["teal"], alt=P["rust"], altmask=rust, tone=tone, base=0.58, gain=1.9, bevel=6,
            bevel_amp=3.0, ao=0.7, outline=0.25)

    # lower dark rubber skirt + cream stripe
    stripe = m_rect(W, H, 30, 296, 1034, 322) & body
    hs = cv.zeros()
    hs += cv.groove_y(296, 1, 1.8)
    hs += (noise(H, W, 3, seed + 9, octs=2) - 0.5) * 1.0
    cv.part(stripe, hs, P["cream"], alt=P["rust"], altmask=rust_mask(cv, seed + 10, 0.55, 0.5, 40),
            tone=micro(cv, seed + 11, 0.05) + blotch(cv, seed + 12, 0.08, 70), base=0.55, gain=1.8, outline=0.2)

    # ------------------------------------------------------------ wheel wells
    wheels = [(236, 398), (782, 398)]
    for wx, wy in wheels:
        arch = m_ell(W, H, wx, wy, 86, 88) & body & (Y < 396)
        cv.part(arch, cv.zeros(), P["interior"], base=0.35, gain=1.0, tone=-0.05 * noise(H, W, 12, 4), outline=0.6)
        # arch lip
        lip = m_ell(W, H, wx, wy, 94, 96) & ~m_ell(W, H, wx, wy, 85, 87) & body & (Y < 396)
        hl = cv.zeros()
        add_mask(hl, lip, 3.0)
        cv.part(lip, hl, P["teal"], alt=P["rust"], altmask=rust_mask(cv, seed + 20, 0.6, 0.3, 30), base=0.5, gain=1.8,
                tone=micro(cv, seed + 21, 0.05), outline=0.3)

    # ------------------------------------------------------------------ roof gear
    # luggage rails and AC pod
    pod = m_rrect(W, H, 380, 56, 690, 98, 8)
    hp = cv.zeros()
    add_mask(hp, pod, 4)
    for gx in range(392, 680, 14):
        hp += cv.groove_x(gx, 0.9, 1.4)
    hp += (noise(H, W, 3, seed + 31, octs=2) - 0.5) * 1.0
    cv.part(pod, hp, P["iron"], alt=P["rust"], altmask=rust_mask(cv, seed + 32, 0.5, 0.4, 40), base=0.5, gain=1.9,
            bevel=5, bevel_amp=3, tone=micro(cv, seed + 33, 0.05), outline=0.35, shadow=(2, 3, 0.35))
    for rx0 in (120, 220, 760, 860):
        post = m_rect(W, H, rx0, 76, rx0 + 6, 96)
        cv.part(post, None, P["iron"], base=0.45, gain=1.0, outline=0.4)
    rail = m_rect(W, H, 112, 72, 880, 78)
    cv.part(rail, cv.zeros() + 2 * (Y < 75), P["iron"], alt=P["rust"], altmask=rust_mask(cv, 41, 0.6, 0.2, 30), base=0.55,
            outline=0.4)

    # ------------------------------------------------------------------ windows
    states = ["full", "broken", "cracked", "broken", "full", "broken"]
    xs = [120, 228, 336, 444, 552, 660]
    for i, (wx, st) in enumerate(zip(xs, states)):
        x0, y0, x1, y1 = wx, 130, wx + 96, 236
        outer = m_rrect(W, H, x0 - 7, y0 - 7, x1 + 7, y1 + 7, 8)
        hf = cv.zeros()
        add_mask(hf, outer, 3)
        cv.part(outer, hf, P["iron"], alt=P["rust"], altmask=rust_mask(cv, seed + 50 + i, 0.55, 0.4, 24),
                base=0.45, gain=1.8, bevel=3, bevel_amp=2, outline=0.5, tone=micro(cv, seed + 60 + i, 0.05))
        gl = m_rrect(W, H, x0, y0, x1, y1, 5)
        if st == "broken":
            # interior visible
            hi = cv.zeros()
            tone_i = -0.1 + 0.18 * smooth((X - x0) / 96.0, 0.6, 1.0) * 0 + 0.03 * noise(H, W, 8, seed + i)
            cv.part(gl, hi, P["interior"], base=0.4, gain=1.0, tone=tone_i, outline=0.5)
            # seats
            seat = m_rrect(W, H, x0 + 18, y0 + 38, x0 + 74, y1 + 4, 8) & gl
            hs2 = cv.zeros()
            add_mask(hs2, seat, 3)
            cv.part(seat, hs2, P["wood_gray"], base=0.28, gain=1.3, bevel=5, bevel_amp=2, outline=0.5,
                    tone=-0.1 + micro(cv, seed + 70 + i, 0.05))
            head = m_ell(W, H, x0 + 46, y0 + 28, 17, 13) & gl
            cv.part(head, None, P["wood_gray"], base=0.3, outline=0.5)
            # light from the far windows
            sky = m_rect(W, H, x0 + 82, y0 + 4, x0 + 94, y1 - 6) & gl
            cv.part(sky, None, P["glass"], base=0.5, tone=0.2 * noise(H, W, 6, i), outline=0.0)
            # remaining shards at the corners
            for tri_pts in ([(x0, y0), (x0 + 38, y0), (x0, y0 + 46)], [(x1, y1), (x1 - 30, y1), (x1, y1 - 42)],
                            [(x1, y0), (x1 - 20, y0), (x1, y0 + 24)]):
                sh = m_poly(W, H, tri_pts) & gl
                cv.part(sh, None, P["glass"], base=0.55, tone=0.25 * (1 - (X - x0) / 96), outline=0.5)
        else:
            hg = cv.zeros()
            tg = -0.05 + 0.10 * noise(H, W, 40, seed + 80 + i, octs=2)
            # diagonal reflection streaks
            d = (X - x0) + (Y - y0) * 0.55
            streak = smooth(np.sin(d / 9.0), 0.55, 0.95) * 0.35 + smooth(np.sin(d / 23.0 + 1), 0.7, 0.98) * 0.25
            tg += streak * smooth((y1 - Y) / 106.0, 0.0, 0.9)
            # dust at the bottom
            tg += 0.1 * smooth((Y - (y1 - 28)) / 28.0, 0, 1) * noise(H, W, 5, seed + 90 + i)
            cv.part(gl, hg, P["glass"], base=0.45, gain=1.0, tone=tg, outline=0.5)
            if st == "cracked":
                pts = [(x0 + 52, y0 + 40)]
                cr = np.zeros((H, W), bool)
                for ang in np.linspace(0, 6.28, 9)[:-1] + rng.uniform(-0.2, 0.2, 8):
                    r = rng.uniform(34, 70)
                    mid = (pts[0][0] + math.cos(ang) * r * 0.5 + rng.uniform(-4, 4), pts[0][1] + math.sin(ang) * r * 0.5 + rng.uniform(-4, 4))
                    end = (pts[0][0] + math.cos(ang) * r, pts[0][1] + math.sin(ang) * r)
                    cr |= m_line(W, H, [pts[0], mid, end], 1)
                cr &= gl
                cv.part(cr, None, P["glass"], base=0.95, outline=0.0)
        # sill
        sill = m_rect(W, H, x0 - 8, y1 + 7, x1 + 8, y1 + 13)
        hsill = cv.zeros()
        add_mask(hsill, sill, 3)
        cv.part(sill, hsill, P["iron"], alt=P["rust"], altmask=rust_mask(cv, seed + 100 + i, 0.6, 0.3, 20), base=0.52, gain=1.8,
                outline=0.4, tone=micro(cv, seed + 110 + i, 0.05))

    # ------------------------------------------------------------------ front door + windshield
    door = m_rrect(W, H, 800, 128, 906, 380, 6)
    hd = cv.zeros()
    add_mask(hd, door, 3)
    hd += cv.groove_x(853, 1.2, 2.8)
    cv.part(door, hd, P["iron"], alt=P["rust"], altmask=rust_mask(cv, seed + 120, 0.6, 0.4, 30), base=0.46, gain=1.8,
            bevel=4, bevel_amp=2.5, outline=0.5, tone=micro(cv, seed + 121, 0.05))
    for px0 in (806, 859):
        pane = m_rect(W, H, px0, 136, px0 + 42, 330)
        tg = -0.05 + 0.1 * noise(H, W, 40, seed + px0, octs=2)
        d = (X - px0) + (Y - 136) * 0.5
        tg += smooth(np.sin(d / 8.0), 0.6, 0.95) * 0.35
        cv.part(pane, cv.zeros(), P["glass"], base=0.45, gain=1.0, tone=tg, outline=0.5)
    # handle
    cv.part(m_rect(W, H, 846, 250, 850, 282), None, P["iron"], base=0.7, outline=0.5)
    # windshield
    ws = m_poly(W, H, [(946, 112), (996, 144), (1014, 210), (946, 210)]) & body
    tg = -0.02 + 0.12 * noise(H, W, 30, seed + 130, octs=2)
    d = (X - 946) * 0.8 + (Y - 112) * 0.7
    tg += smooth(np.sin(d / 10.0), 0.6, 0.95) * 0.3
    cv.part(ws, cv.zeros(), P["glass"], base=0.5, gain=1.0, tone=tg, outline=0.55)
    cr = np.zeros((H, W), bool)
    c0 = (985, 168)
    for ang in np.linspace(0, 6.28, 11)[:-1] + rng.uniform(-0.25, 0.25, 10):
        r = rng.uniform(28, 70)
        cr |= m_line(W, H, [c0, (c0[0] + math.cos(ang) * r * 0.5 + rng.uniform(-3, 3), c0[1] + math.sin(ang) * r * 0.5 + rng.uniform(-3, 3)),
                           (c0[0] + math.cos(ang) * r, c0[1] + math.sin(ang) * r)], 1)
    cr &= ws
    cv.part(cr, None, P["glass"], base=0.97, outline=0.0)
    # destination board
    board = m_rect(W, H, 800, 100, 940, 122)
    cv.part(board, cv.zeros(), P["interior"], base=0.45, tone=micro(cv, 140, 0.04), outline=0.6)
    for k in range(7):
        cv.part(m_rect(W, H, 812 + k * 17, 106, 822 + k * 17, 116), None, P["cream"], base=0.15 + 0.06 * (k % 3), outline=0.0)

    # headlight & bumper
    hl = m_ell(W, H, 1010, 330, 20, 26) & m_rect(W, H, 0, 0, 1034, H)
    hh = cv.zeros()
    add_mask(hh, hl, 5, 2)
    cv.part(hl, hh, P["glass"], base=0.5, gain=1.6, tone=0.05, outline=0.6)
    cv.part(m_ell(W, H, 1004, 322, 6, 8), None, P["cream"], base=0.6, outline=0.0)
    bump = m_poly(W, H, [(960, 346), (1052, 350), (1056, 386), (960, 388)])
    hbp = cv.zeros()
    add_mask(hbp, bump, 4)
    cv.part(bump, hbp, P["iron"], alt=P["rust"], altmask=rust_mask(cv, seed + 150, 0.65, 0.3, 24), base=0.5, gain=1.8,
            bevel=5, bevel_amp=3, outline=0.5, tone=micro(cv, seed + 151, 0.05))
    rbump = m_rect(W, H, 14, 352, 56, 392)
    cv.part(rbump, hbp * 0 + 1.0, P["iron"], alt=P["rust"], altmask=rust_mask(cv, seed + 152, 0.7, 0.3, 24), base=0.45,
            gain=1.8, bevel=4, bevel_amp=3, outline=0.5)

    # ------------------------------------------------------------------ wheels
    for k, (wx, wy) in enumerate(wheels):
        tire = m_ell(W, H, wx, wy + 4, 68, 68)
        ht = cv.zeros()
        r_ = np.sqrt((X - wx) ** 2 + (Y - wy - 4) ** 2)
        ht += np.clip(1 - r_ / 68, 0, 1) * 10
        ang_ = np.arctan2(Y - wy - 4, X - wx)
        lug = tri(ang_ * 30 / (2 * math.pi)) * (r_ > 50) * 2.0
        ht += lug
        ht += (noise(H, W, 4, seed + 160 + k, octs=2) - 0.5) * 1.2
        cv.part(tire, ht, P["rubber"], base=0.5, gain=1.6, outline=0.7, tone=micro(cv, seed + 170 + k, 0.04), shadow=(3, 4, 0.5))
        rim = m_ell(W, H, wx, wy + 4, 38, 38)
        hr = cv.zeros()
        hr += np.clip(1 - r_ / 38, 0, 1) * 6
        for a_ in np.linspace(0, 2 * math.pi, 7)[:-1]:
            add_blob(hr, wx + math.cos(a_) * 24, wy + 4 + math.sin(a_) * 24, 3.0, -2.4)
        add_blob(hr, wx, wy + 4, 9, 4)
        cv.part(rim, hr, P["iron"], alt=P["rust"], altmask=rust_mask(cv, seed + 180 + k, 0.6, 0.2, 18), base=0.5, gain=1.9,
                outline=0.7, tone=micro(cv, seed + 190 + k, 0.05))

    # undercarriage shadow so the body never floats above the sand
    under = m_rect(W, H, 40, 392, 1034, H)
    cv.part(under, cv.zeros(), P["interior"], base=0.3, gain=1.0, tone=-0.04 * noise(H, W, 10, 5), outline=0.0)

    # ------------------------------------------------------------------ sand
    # roof drift
    yr = np.full(W, 94.0, np.float32)
    xx = np.arange(W, dtype=np.float32)
    yr -= 40 * np.exp(-((xx - 880) / 130) ** 2) + 22 * np.exp(-((xx - 300) / 90) ** 2)
    yr += (noise(1 + 1, W, 10, 3)[0] - 0.5) * 4
    roof_sand = (Y >= yr[None, :]) & (Y <= 99) & (X > 150) & (X < 1034) & (np.exp(-((xx - 880) / 130) ** 2) + np.exp(-((xx - 300) / 90) ** 2) > 0.06)[None, :]
    roof_sand = ndi.binary_opening(roof_sand, structure=disk(2))
    paint_sand(cv, roof_sand, seed + 200, yr, ripple=0.9, shadow=(2, 3, 0.4))

    # ground mound
    yg = sand_profile(W, 424, [(620, 10), (210, 6), (70, 2.5)], seed + 7, rough=4)
    yg -= 90 * np.exp(-((xx - 26) / 150) ** 2)  # tail drift at rear
    yg -= 40 * np.exp(-((xx - 1060) / 90) ** 2)
    ground = (Y >= yg[None, :])
    paint_sand(cv, ground, seed + 210, yg, ripple=1.1, shadow=(0, -3, 0.45))

    cv.finish(ink=0.30)
    return cv


if __name__ == "__main__":
    import time
    t = time.time()
    cv = make_bus()
    img = cv.save("Bus_Wreck")
    preview(img, "Bus_Wreck")
    print("bus", img.size, round(time.time() - t, 1), "s")
