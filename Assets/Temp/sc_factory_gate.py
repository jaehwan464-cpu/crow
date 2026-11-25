from slum_px import *
from sc_props import sand_base


def make_factory_wall(seed=601):
    """512x1792 @ 128 PPU (4m wide x 14m tall) tileable towering titanium/concrete outer fortress wall."""
    W, H = 512, 1792
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y

    base_m = m_rect(W, H, 0, 0, W, H)
    Hh = cv.zeros()
    # Heavy horizontal armor tier joints every 256px (2.0m) and vertical seams
    for gy in range(128, H, 256):
        Hh += cv.groove_y(gy, 1.8, 4.2)
    for gx in (128, 256, 384):
        Hh += cv.groove_x(gx, 1.4, 3.4)
    # Recessed vertical coffer panels
    for py0 in range(160, H - 180, 256):
        for px0 in (36, 292):
            panel = m_rect(W, H, px0, py0, px0 + 184, py0 + 190)
            add_mask(Hh, panel, -3.5, 1.5)
    # Vertical structural buttress ribs at x=0..24 and x=244..268
    rib = m_rect(W, H, 0, 0, 22, H) | m_rect(W, H, W - 22, 0, W, H) | m_rect(W, H, 245, 0, 267, H)
    add_mask(Hh, rib, 5.0, 1.2)
    Hh += (noise(H, W, 64, seed, octs=3) - 0.5) * 4.5

    mat(cv, base_m, "iron_blue", seed, H=Hh, rust=0.28, streak=0.95, alt="rust", cell=90,
        base=0.40, gain=1.85, bevel=0, outline=0.0, ao=0.5, fade=0.10)

    # Horizontal pipes & conduit runs near mid-height
    for py in (H - 380, H - 430, H - 960):
        pm = m_rect(W, H, 0, py, W, py + 28)
        dy = np.clip((Y - (py + 14.0)) / 14.0, -1.0, 1.0)
        Hp = np.sqrt(1.0 - dy * dy) * 9.0
        for fx in range(64, W, 128):
            Hp += cv.groove_x(fx, 1.2, 3.0)
        mat(cv, pm, "iron", seed + py, H=Hp, rust=0.45, cell=50, base=0.46, gain=1.85, bevel=0, outline=0.55)

    # Top battlements / cornice
    cornice = m_rect(W, H, 0, 0, W, 84)
    Hc = cv.zeros()
    add_mask(Hc, cornice, 6.0, 1.5)
    Hc += cv.groove_y(44, 1.5, 3.5)
    mat(cv, cornice, "iron", seed + 19, H=Hc, rust=0.35, cell=60, base=0.48, gain=1.9, bevel=4, bevel_amp=3.0, outline=0.6)
    return cv


def make_factory_gate_door(seed=611):
    """560x680 @ 128 PPU (4.375m x 5.31m) heavy armored sliding blast door."""
    W, H = 560, 680
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y

    body = m_rect(W, H, 8, 6, W - 8, H - 4)
    Hh = corrugation(cv, 0, 28, 2.8)
    # Heavy horizontal blast ribs
    for ry in (18, 170, 340, 510, H - 64):
        rib = m_rect(W, H, 12, ry, W - 12, ry + 36)
        add_mask(Hh, rib, 6.5, 1.2)
        for rx in range(36, W - 30, 44):
            add_blob(Hh, rx, ry + 18, 2.8, 3.0)
    # Vertical center seam & side stiles
    Hh += cv.groove_x(W // 2, 1.8, 5.0)
    stile = m_rect(W, H, 8, 6, 44, H - 4) | m_rect(W, H, W - 44, 6, W - 8, H - 4)
    add_mask(Hh, stile, 5.5, 1.2)

    mat(cv, body, "iron", seed, H=Hh, rust=0.38, streak=0.85, alt="rust", cell=64,
        base=0.44, gain=1.9, bevel=5, bevel_amp=3.2, outline=0.7, ao=0.6)

    # Bottom caution chevron bar (muted desert yellow/black)
    caut = m_rect(W, H, 20, H - 62, W - 20, H - 14) & body
    stripe = (((X + Y) // 28) % 2) == 0
    Hc = cv.zeros()
    add_mask(Hc, caut, 3.0)
    cv.part(caut & stripe, Hc, P["cream"], alt=P["rust"], altmask=rust_mask(cv, seed + 2, 0.45, 0.4, 24),
            base=0.46, gain=1.6, outline=0.0)
    cv.part(caut & ~stripe, Hc, P["rubber"], base=0.32, gain=1.5, outline=0.0)
    cv.finish(0.30)
    return cv


def make_factory_gate_frame(seed=621):
    """1152x2560 @ 128 PPU (9.0m wide x 20.0m tall) colossal factory entrance gate frame."""
    W, H = 1152, 2560
    cv = Cv(W, H)
    X, Y = cv.X, cv.Y
    GY = H - 24
    cx = W // 2

    # Portal opening rectangle: width=520px (4.06m), height=640px (5.0m)
    pw_half = 260
    py_top = GY - 640
    portal = m_rect(W, H, cx - pw_half, py_top, cx + pw_half, GY)

    # Dark interior depth behind the sliding blast door
    cv.part(portal, cv.zeros(), P["interior"], base=0.22, gain=1.0,
            tone=-0.06 + 0.05 * noise(H, W, 32, seed, octs=2), outline=0.0)
    # Distant interior ceiling lights & steel columns inside portal
    for ix in (cx - 170, cx, cx + 170):
        col = m_rect(W, H, ix - 14, py_top + 20, ix + 14, GY) & portal
        cv.part(col, cv.zeros(), P["iron_blue"], base=0.18, outline=0.0)
    for ly in (py_top + 70, py_top + 180):
        lamp = m_rect(W, H, cx - 90, ly, cx + 90, ly + 10) & portal
        cv.part(lamp, cv.zeros(), P["teal"], base=0.55, outline=0.0)

    # Main 20m monolithic tower body surrounding the portal
    tower = (
        m_rect(W, H, 48, 360, W - 48, GY)
        | m_rect(W, H, 120, 120, W - 120, 360)
        | m_rect(W, H, 210, 20, W - 210, 120)
    ) & ~portal

    Ht = cv.zeros()
    for gy in range(180, GY, 192):
        Ht += cv.groove_y(gy, 1.8, 4.5)
    for gx in (180, 310, cx - pw_half, cx, cx + pw_half, W - 310, W - 180):
        Ht += cv.groove_x(gx, 1.6, 4.0)
    # Recessed armored coffer panels on the towering upper facade
    for py0 in range(420, py_top - 220, 240):
        for px0, px1 in ((96, 286), (336, cx - 36), (cx + 36, W - 336), (W - 286, W - 96)):
            pan = m_rect(W, H, px0, py0, px1, py0 + 180)
            add_mask(Ht, pan, -4.0, 1.5)
    Ht += (noise(H, W, 80, seed + 1, octs=3) - 0.5) * 5.0

    mat(cv, tower, "iron_blue", seed + 2, H=Ht, rust=0.32, streak=0.95, alt="rust", cell=96,
        base=0.42, gain=1.9, bevel=6, bevel_amp=3.5, outline=0.7, ao=0.6, fade=0.12)

    # Massive vertical twin pilasters flanking the gate
    for sgn in (-1, 1):
        px0 = cx + sgn * (pw_half + 70) - 56
        pil = m_rect(W, H, px0, 140, px0 + 112, GY)
        Hp = cyl(cv, px0, px0 + 112, 0.45) if False else cv.zeros()
        add_mask(Hp, pil, 7.0, 2.0)
        for gy in range(200, GY, 160):
            Hp += cv.groove_y(gy, 1.6, 3.8)
            add_blob(Hp, px0 + 24, gy + 24, 3.0, 3.2)
            add_blob(Hp, px0 + 88, gy + 24, 3.0, 3.2)
        mat(cv, pil, "iron", seed + 10 + sgn, H=Hp, rust=0.38, streak=0.9, cell=70,
            base=0.46, gain=1.95, bevel=5, bevel_amp=3.5, outline=0.7, shadow=(4, 5, 0.5), ao=0.5)

    # Heavy portal architrave & lintel beam above the doorway
    lintel = m_rect(W, H, cx - pw_half - 90, py_top - 110, cx + pw_half + 90, py_top + 12)
    Hl = cv.zeros()
    add_mask(Hl, lintel, 8.0, 2.0)
    Hl += cv.groove_y(py_top - 54, 1.5, 3.8)
    for rx in range(cx - pw_half - 60, cx + pw_half + 65, 48):
        add_blob(Hl, rx, py_top - 80, 3.2, 3.4)
        add_blob(Hl, rx, py_top - 24, 3.2, 3.4)
    mat(cv, lintel, "iron", seed + 30, H=Hl, rust=0.42, cell=60,
        base=0.48, gain=1.95, bevel=6, bevel_amp=3.8, outline=0.75, shadow=(5, 6, 0.55))

    # Door guide tracks on left & right of portal
    for gx in (cx - pw_half - 24, cx + pw_half):
        trk = m_rect(W, H, gx, py_top - 640, gx + 24, GY)
        Hk = cv.zeros()
        add_mask(Hk, trk, 4.5)
        mat(cv, trk, "iron", seed + gx, H=Hk, rust=0.45, cell=40,
            base=0.42, gain=1.9, bevel=3, bevel_amp=2.5, outline=0.7)

    # Upper industrial gantry bridge & smokestack vents at top of the 20m facade
    gantry = m_rect(W, H, 24, 680, W - 24, 760) | m_rect(W, H, 16, 1260, W - 16, 1330)
    Hg = cv.zeros()
    add_mask(Hg, gantry, 6.0, 1.5)
    for gx in range(48, W - 40, 36):
        Hg += cv.groove_x(gx, 1.2, 2.8)
    mat(cv, gantry, "iron", seed + 40, H=Hg, rust=0.45, cell=64,
        base=0.46, gain=1.9, bevel=4, bevel_amp=3.0, outline=0.7, shadow=(4, 6, 0.5))

    sand_base(cv, seed + 90, GY + 2, amps=((420, 6), (140, 3)), tail_l=(90, 26), tail_r=(90, 26), ripple=0.35)
    cv.finish(0.30)
    return cv


def make_factory_panel(seed=631, unlocked=False):
    """180x260 @ 128 PPU (1.4m x 2.0m) heavy industrial gate control terminal."""
    W, H = 180, 260
    cv = Cv(W, H)
    GY = H - 14

    # Pedestal column & base plate
    base_pl = m_rect(W, H, 26, GY - 22, W - 26, GY)
    ped = m_rect(W, H, 48, 128, W - 48, GY - 20)
    head = m_rrect(W, H, 22, 28, W - 22, 136, 8)
    hood = m_poly(W, H, [(16, 34), (26, 14), (W - 26, 14), (W - 16, 34)])

    Hp = cv.zeros()
    add_mask(Hp, base_pl | ped | head | hood, 4.0, 1.5)
    Hp += cv.groove_y(132, 1.2, 3.0) + cv.groove_x(W // 2, 1.0, 2.0) * (cv.Y > 136)
    mat(cv, base_pl | ped | head | hood, "iron_blue", seed, H=Hp, rust=0.38, streak=0.8, cell=28,
        base=0.46, gain=1.85, bevel=4, bevel_amp=2.8, outline=0.7, shadow=(3, 4, 0.45), ao=0.5)

    # Armored side conduit pipe
    pipe = m_rect(W, H, 30, 118, 44, GY - 20)
    mat(cv, pipe, "iron", seed + 2, rust=0.5, cell=18, base=0.45, bevel=2, bevel_amp=2.0, outline=0.6)

    # Terminal screen
    scr = m_rect(W, H, 36, 42, W - 36, 94)
    cv.part(scr, cv.zeros(), P["interior"], base=0.22, outline=0.75)

    # Status display bars inside screen (crimson when locked, cyan-teal when unlocked)
    bar_pal = "teal" if unlocked else "red"
    bar_base = 0.82 if unlocked else 0.62
    for ry in (52, 66, 80):
        bm = m_rect(W, H, 46, ry, W - 46, ry + 7) & scr
        cv.part(bm, cv.zeros(), P[bar_pal], base=bar_base, outline=0.0)
    # Indicator lamp above screen
    lamp = m_ell(W, H, W // 2, 24, 9, 6)
    cv.part(lamp, cv.zeros(), P[bar_pal], base=0.88 if unlocked else 0.65, outline=0.6)

    # Physical keypad buttons & heavy pull lever below screen
    for r in range(2):
        for c in range(4):
            bx = 42 + c * 24
            by = 102 + r * 13
            btn = m_rect(W, H, bx, by, bx + 16, by + 9)
            cv.part(btn, cv.zeros() + 1.0, P["cream"], base=0.5, bevel=1, bevel_amp=1.5, outline=0.55)

    sand_base(cv, seed + 10, GY, amps=((100, 3), (40, 1.5)), tail_l=(30, 8), tail_r=(30, 8), ripple=0.25)
    cv.finish(0.30)
    return cv


if __name__ == "__main__":
    import time
    t = time.time()
    w_img = make_factory_wall().save("Factory_Wall_Tile")
    preview(w_img, "factory_wall", maxw=600)
    d_img = make_factory_gate_door().save("Factory_Gate_Door")
    preview(d_img, "factory_door", maxw=600)
    f_img = make_factory_gate_frame().save("Factory_Gate_Frame")
    preview(f_img, "factory_frame", maxw=800)
    p1 = make_factory_panel(unlocked=False).save("Factory_Panel_Locked")
    p2 = make_factory_panel(unlocked=True).save("Factory_Panel_Unlocked")
    preview(p2, "factory_panel", maxw=400)
    print("factory gate assets generated in", round(time.time() - t, 1), "s")
