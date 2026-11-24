import os
import glob
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

REF_DIR = r"C:\Users\jaehw\.gemini\antigravity\brain\10a1220b-8a56-4610-9b96-40a386d9d11e\.user_uploaded"
OUT_DIR = r"G:\project_crow\crow\Assets\Sprites\Environment"
os.makedirs(OUT_DIR, exist_ok=True)


def load_clean_512(path, green_row_range, has_y0_text=False):
    arr = np.array(Image.open(path).convert("RGB"), dtype=np.uint8)
    h, w, _ = arr.shape

    y_top, y_bot = green_row_range
    for y in range(max(2, y_top), min(h - 2, y_bot + 1)):
        above = arr[max(0, y_top - 2)].astype(np.float32)
        below = arr[min(h - 1, y_bot + 2)].astype(np.float32)
        t = (y - y_top + 1) / float(y_bot - y_top + 2)
        arr[y] = np.clip(above * (1 - t) + below * t, 0, 255).astype(np.uint8)

    if has_y0_text:
        arr[508:533, 0:72] = arr[508:533, 75:147][:, ::-1]

    wm_w, wm_h = 94, 83
    arr[571 - wm_h:571, 930:1024] = arr[571 - wm_h:571, 930 - wm_w:930][:, ::-1]

    im_512 = Image.fromarray(arr, mode="RGB").resize((512, 285), Image.Resampling.BILINEAR)
    q = im_512.quantize(colors=112, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    return np.array(q, dtype=np.uint8)


def save_rgba(arr, name):
    Image.fromarray(arr, mode="RGBA").save(os.path.join(OUT_DIR, name))


def extract_clean_cutout(
    src_rgb, box, poly_pts,
    clear_sky_bg=False, clear_sand_sides=False, sand_fade_edges=True,
    feather_radius=12.0, min_island_px=24
):
    """Extract sprite inside box clipped by polygon, cleanly stripping exterior sky/sand pockets and stray specks."""
    x0, y0, x1, y1 = box
    crop = src_rgb[y0:y1, x0:x1].copy()
    ch, cw, _ = crop.shape
    mask_im = Image.new("L", (cw, ch), 0)
    dr = ImageDraw.Draw(mask_im)
    dr.polygon([(px - x0, py - y0) for (px, py) in poly_pts], fill=255)
    mask = np.array(mask_im) > 128

    r = crop[:, :, 0].astype(np.int32)
    g = crop[:, :, 1].astype(np.int32)
    b = crop[:, :, 2].astype(np.int32)
    luma = (r + g + b) / 3.0

    # Exterior seed = 1px border of crop PLUS outside of polygon mask so flood fills reach concave cutouts
    poly_edge = ndimage.binary_dilation(~mask, iterations=1) & mask
    box_border = np.zeros_like(mask)
    box_border[0, :] = True
    box_border[-1, :] = True
    box_border[:, 0] = True
    box_border[:, -1] = True

    if clear_sky_bg:
        sky_like = (luma > 104) & (np.abs(r - g) < 28) & ((r - b) < 48)
        seed = (box_border | poly_edge) & sky_like
        bg = ndimage.binary_propagation(seed, mask=sky_like)
        mask = mask & (~bg)

    if clear_sand_sides:
        # Match sunlit AND shaded warm desert sand so exterior sand never forms rectangular walls
        sand_like = (r > 108) & ((r - b) > 22) & (luma > 88) & (np.abs(r - g) < 48)
        top_side_edge = np.zeros_like(mask)
        top_side_edge[0, :] = True
        top_side_edge[:, 0] = True
        top_side_edge[:, -1] = True
        top_side_poly = poly_edge.copy()
        top_side_poly[-3:, :] = False
        seed = (top_side_edge | top_side_poly) & sand_like
        bg = ndimage.binary_propagation(seed, mask=sand_like)
        mask = mask & (~bg)

    # Remove tiny disconnected floating pixel specks
    if min_island_px > 0:
        labeled, num = ndimage.label(mask)
        if num > 1:
            sizes = np.bincount(labeled.ravel())
            keep = sizes >= min_island_px
            keep[0] = False
            mask = keep[labeled]

    rgba = np.zeros((ch, cw, 4), dtype=np.uint8)
    rgba[:, :, :3] = crop
    if sand_fade_edges:
        sand_pix = (r > 106) & ((r - b) > 22) & (luma > 85)
        dist_edge = ndimage.distance_transform_edt(mask)
        feather = np.clip((dist_edge - 1.0) / float(feather_radius), 0.0, 1.0)
        alpha = np.where(mask, np.where(sand_pix & (dist_edge < feather_radius + 1.0), (feather * 255).astype(np.uint8), 255), 0)
        rgba[:, :, 3] = alpha.astype(np.uint8)
    else:
        rgba[:, :, 3] = np.where(mask, 255, 0).astype(np.uint8)
    return rgba


def blend_horizontal_loop(strips, seam_w=32):
    """Cross-fade horizontal strips and mirror-blend seamlessly into a closed horizontal loop."""
    cur = strips[0].copy()
    for nxt in strips[1:]:
        h = cur.shape[0]
        w1, w2 = cur.shape[1], nxt.shape[1]
        out = np.zeros((h, w1 + w2 - seam_w, 3), dtype=np.uint8)
        out[:, :w1 - seam_w] = cur[:, :-seam_w]
        t = np.linspace(0.0, 1.0, seam_w, dtype=np.float32)[None, :, None]
        out[:, w1 - seam_w:w1] = np.clip(cur[:, -seam_w:] * (1 - t) + nxt[:, :seam_w] * t, 0, 255).astype(np.uint8)
        out[:, w1:] = nxt[:, seam_w:]
        cur = out
    # Make seamless periodic loop by blending right seam_w back onto left edge of strips[0]
    tail = cur[:, -seam_w:].astype(np.float32)
    head = cur[:, :seam_w].astype(np.float32)
    t = np.linspace(0.0, 1.0, seam_w, dtype=np.float32)[None, :, None]
    cur[:, :seam_w] = np.clip(tail * (1 - t) + head * t, 0, 255).astype(np.uint8)
    cur = cur[:, :-seam_w]
    return cur


def main():
    paths = sorted(glob.glob(os.path.join(REF_DIR, "*")))
    img1 = load_clean_512(paths[0], (532, 537), has_y0_text=True)
    img2 = load_clean_512(paths[1], (506, 511), has_y0_text=False)
    img3 = load_clean_512(paths[2], (531, 537), has_y0_text=True)

    # 1. SEAMLESS INDUSTRIAL SKY PANORAMA (Img 3 + Img 2 matching warm smog & sunbeams -> ZERO dark cliff!)
    s_a = img3[0:114, 0:268]       # Left factory skyline + diagonal god-rays
    s_b = img2[0:114, 155:420]     # Distant industrial chimney + smog sky
    s_c = img3[0:114, 378:512]     # Right factory smoke & lattice pylon
    s_d = img1[0:114, 120:236]     # Mid skyline & tilted pylon
    sky_strip = blend_horizontal_loop([s_a, s_b, s_c, s_d], seam_w=48)
    # Softly fade bottom 36px into warm smog haze (no upside-down reflection!)
    sh, sw, _ = sky_strip.shape
    sky_full = np.zeros((sh + 36, sw, 3), dtype=np.uint8)
    sky_full[:sh] = sky_strip
    haze_col = np.array([154, 134, 102], dtype=np.float32)
    bot_line = ndimage.gaussian_filter1d(sky_strip[-6:].mean(axis=0).astype(np.float32), sigma=10.0, axis=0, mode="wrap")
    for y in range(36):
        t = min(1.0, (y + 1) / 28.0)
        t_sm = 0.5 - 0.5 * np.cos(np.pi * t)
        sky_full[sh + y] = np.clip(bot_line * (1 - t_sm) + haze_col * t_sm, 0, 255).astype(np.uint8)
    sky_rgba = np.zeros((sky_full.shape[0], sky_full.shape[1], 4), dtype=np.uint8)
    sky_rgba[:, :, :3] = sky_full
    # Softly blend top 14px into dusty smog tone so Parallax_SkyUpperFill never shows a horizon cut line
    mist_col = np.array([124.0, 114.0, 96.0], dtype=np.float32)
    for y in range(14):
        t = y / 14.0
        sky_rgba[y, :, :3] = np.clip(mist_col * (1.0 - t) + sky_full[y].astype(np.float32) * t, 0, 255).astype(np.uint8)
    sky_rgba[:, :, 3] = 255
    save_rgba(sky_rgba, "Slum_Il_SkyPanorama.png")

    # Seamless upper smog mist tile matching SkyPanorama top rows
    sm = np.zeros((128, 128, 4), dtype=np.uint8)
    rng_m = np.random.default_rng(73)
    m_noise = (rng_m.random((128, 128, 1), dtype=np.float32) - 0.5) * 3.0
    sm[:, :, :3] = np.clip(mist_col[None, None, :] + m_noise, 0, 255).astype(np.uint8)
    sm[:, :, 3] = 255
    save_rgba(sm, "Slum_Il_SkyMist.png")

    # 2. SEAMLESS DESERT SAND DUNES STRIP (100% pure golden sand crests, ZERO pipes/wires/blobs/seams!)
    # Pure dune strips with ZERO structures or pipes:
    # Img1 (218..244, y=132..168), Img1 (262..296, y=148..184), Img3 (400..438, y=154..190)
    d1 = img1[132:168, 218:244]
    d2 = img1[148:184, 262:296]
    d3 = img3[154:190, 400:438]
    d_mid = blend_horizontal_loop([d1, d2, d3, d1[:, ::-1], d3[:, ::-1], d2[:, ::-1]], seam_w=10)
    mh, dw = d_mid.shape[0], d_mid.shape[1]
    dh = 128
    dunes_rgba = np.zeros((dh, dw, 4), dtype=np.uint8)
    dunes_rgba[:mh, :, :3] = d_mid

    # Multi-band smooth fade into uniform wind-rippled golden sand (eliminates horizontal band seam!)
    target_sand = np.array([152.0, 124.0, 86.0], dtype=np.float32)
    base_band = ndimage.gaussian_filter1d(d_mid[mh - 14:mh].mean(axis=0).astype(np.float32), sigma=12.0, axis=0, mode="wrap")
    rng_s = np.random.default_rng(77)
    x_idx = np.arange(dw, dtype=np.float32)[None, :]
    noise_s = (rng_s.random((dh - (mh - 14), dw, 1), dtype=np.float32) - 0.5) * 4.0
    for idx_y, y in enumerate(range(mh - 14, dh)):
        t = min(1.0, idx_y / float(dh - mh + 14))
        t_smooth = 0.5 - 0.5 * np.cos(np.pi * t)
        ripple = (np.sin(x_idx * 0.085 + y * 0.35) * 2.2)[:, :, None].reshape(dw, 1)
        orig_w = max(0.0, 1.0 - idx_y / 14.0)
        smooth_rgb = base_band * (1 - t_smooth) + target_sand * t_smooth + ripple + noise_s[idx_y]
        if y < mh:
            dunes_rgba[y, :, :3] = np.clip(d_mid[y].astype(np.float32) * orig_w + smooth_rgb * (1.0 - orig_w), 0, 255).astype(np.uint8)
        else:
            dunes_rgba[y, :, :3] = np.clip(smooth_rgb, 0, 255).astype(np.uint8)
    dunes_rgba[:, :, 3] = 255

    # Remove hazy sky above crests AND discard ANY floating island not connected to bottom sand body!
    r = dunes_rgba[:mh, :, 0].astype(np.int32)
    b = dunes_rgba[:mh, :, 2].astype(np.int32)
    sky_candidates = (r - b) < 28
    sky_seed = np.zeros((mh, dw), dtype=bool)
    sky_seed[0, :] = True
    sky_top = ndimage.binary_propagation(sky_seed, mask=sky_candidates | (np.arange(mh)[:, None] < 4))
    sand_body = ~sky_top
    labeled_d, _ = ndimage.label(sand_body)
    bottom_labels = np.unique(labeled_d[-1, :])
    bottom_labels = bottom_labels[bottom_labels > 0]
    clean_crest = np.isin(labeled_d, bottom_labels)
    dunes_rgba[:mh, :, 3] = np.where(clean_crest, 255, 0).astype(np.uint8)
    dunes_rgba[:2, :, 3] = 0
    save_rgba(dunes_rgba, "Slum_Il_DunePanorama.png")

    # Warm sand fill tile matching Slum_Il_DunePanorama bottom (for DuneSubFill behind sunken plazas)
    sf = np.zeros((128, 128, 4), dtype=np.uint8)
    rng_sf = np.random.default_rng(79)
    sf_noise = (rng_sf.random((128, 128), dtype=np.float32) - 0.5) * 4.5
    sx = np.arange(128, dtype=np.float32)[None, :]
    sy = np.arange(128, dtype=np.float32)[:, None]
    sf_ripple = np.sin(sx * (2 * np.pi / 64.0) + sy * (2 * np.pi / 32.0)) * 2.5
    sf[:, :, 0] = np.clip(target_sand[0] + sf_ripple + sf_noise, 0, 255).astype(np.uint8)
    sf[:, :, 1] = np.clip(target_sand[1] + sf_ripple * 0.8 + sf_noise * 0.9, 0, 255).astype(np.uint8)
    sf[:, :, 2] = np.clip(target_sand[2] + sf_ripple * 0.6 + sf_noise * 0.7, 0, 255).astype(np.uint8)
    sf[:, :, 3] = 255
    save_rgba(sf, "Slum_Il_SandFill.png")

    # 3. GROUND SURFACE STRIP (100% pure cracked asphalt road & desert sand, NO baked rubble!)
    road_a = img2[228:258, 178:254]
    road_b = img2[228:258, 284:348]
    road = blend_horizontal_loop([road_a, road_b, road_a[:, ::-1]], seam_w=20)
    road_rgba = np.zeros((road.shape[0], road.shape[1], 4), dtype=np.uint8)
    road_rgba[:, :, :3] = road
    road_rgba[:, :, 3] = 255
    save_rgba(road_rgba, "Slum_Il_GroundRoad.png")

    # Illustrated concrete & steel catwalk/bridge platform beam (replaces plain procedural bridge slab!)
    plat_raw = img2[149:165, 326:418]
    plat_loop = blend_horizontal_loop([plat_raw, plat_raw[:, ::-1]], seam_w=16)
    plat_rgba = np.zeros((plat_loop.shape[0], plat_loop.shape[1], 4), dtype=np.uint8)
    plat_rgba[:, :, :3] = plat_loop
    plat_rgba[:, :, 3] = 255
    save_rgba(plat_rgba, "Slum_Il_PlatformBridge.png")

    # Quiet dark sedimentary earth fill (underground ONLY under road terrain)
    er = np.zeros((128, 128, 4), dtype=np.uint8)
    rng_e = np.random.default_rng(88)
    e_noise = (rng_e.random((128, 128), dtype=np.float32) - 0.5) * 8.0
    for y in range(128):
        strata = np.sin(y * 0.22) * 3.0
        er[y, :, 0] = np.clip(72 + strata + e_noise[y], 0, 255).astype(np.uint8)
        er[y, :, 1] = np.clip(58 + strata + e_noise[y], 0, 255).astype(np.uint8)
        er[y, :, 2] = np.clip(42 + strata + e_noise[y], 0, 255).astype(np.uint8)
    er[:, :, 3] = 255
    save_rgba(er, "Slum_Il_GroundFill.png")

    # 4. FOREGROUND SCRAP RIM (only keep dark silhouetted scrap below row 8, strip stray sand!)
    f1 = img1[258:285, 0:512]
    f3 = img3[258:285, 0:512]
    fg = blend_horizontal_loop([f1, f3], seam_w=32)
    fg_rgba = np.zeros((fg.shape[0], fg.shape[1], 4), dtype=np.uint8)
    fg_rgba[:, :, :3] = fg
    fr = fg[:, :, 0].astype(np.int32)
    fg_g = fg[:, :, 1].astype(np.int32)
    fb = fg[:, :, 2].astype(np.int32)
    luma_fg = (fr + fg_g + fb) / 3.0
    sand_fg = (luma_fg > 78) | ((fr - fb) > 28)
    seed_fg = np.zeros_like(sand_fg)
    seed_fg[0, :] = sand_fg[0, :]
    top_sand = ndimage.binary_propagation(seed_fg, mask=sand_fg)
    fg_rgba[:, :, 3] = np.where(top_sand, 0, 255).astype(np.uint8)
    save_rgba(fg_rgba, "Slum_Il_ForegroundRim.png")

    # 5. HERO ARCHITECTURE & PROP CUTOUTS (tight silhouette tracing -> ZERO rectangular sand boxes!)
    pipe = extract_clean_cutout(
        img1, (30, 156, 254, 232),
        [(32, 224), (34, 186), (92, 179), (158, 168), (220, 157), (250, 166), (252, 188),
         (226, 208), (190, 214), (156, 228), (110, 224), (62, 228)],
        clear_sky_bg=True, clear_sand_sides=True, sand_fade_edges=True, feather_radius=14.0
    )
    save_rgba(pipe, "Slum_Il_RustPipe.png")

    overpass = extract_clean_cutout(
        img1, (298, 72, 508, 248),
        [(300, 242), (300, 124), (356, 124), (356, 148), (394, 146), (402, 114),
         (440, 74), (496, 74), (506, 124), (498, 236), (402, 244), (332, 244)],
        clear_sky_bg=True, clear_sand_sides=True, sand_fade_edges=True, feather_radius=8.0
    )
    save_rgba(overpass, "Slum_Il_BrokenOverpass.png")

    outer_wall = extract_clean_cutout(
        img1, (272, 0, 512, 148),
        [(272, 92), (384, 0), (512, 0), (512, 130), (272, 148)],
        clear_sky_bg=True, clear_sand_sides=False, sand_fade_edges=False
    )
    save_rgba(outer_wall, "Slum_Il_OuterWall.png")

    booth = extract_clean_cutout(
        img1, (240, 94, 308, 148),
        [(240, 146), (242, 102), (280, 94), (306, 104), (306, 146)],
        clear_sky_bg=True, clear_sand_sides=True, sand_fade_edges=True, feather_radius=6.0
    )
    save_rgba(booth, "Slum_Il_GuardBooth.png")

    sandcrate = extract_clean_cutout(
        img1, (186, 206, 290, 248),
        [(188, 242), (190, 212), (240, 212), (248, 220), (286, 220), (286, 244)],
        clear_sand_sides=True, sand_fade_edges=True, feather_radius=10.0
    )
    save_rgba(sandcrate, "Slum_Il_SandbagsCrate.png")

    house_steps = extract_clean_cutout(
        img2, (0, 106, 184, 246),
        [(0, 242), (0, 108), (118, 110), (126, 118), (180, 122), (180, 184),
         (152, 186), (174, 226), (164, 244)],
        clear_sky_bg=True, clear_sand_sides=False, sand_fade_edges=False
    )
    save_rgba(house_steps, "Slum_Il_HouseWithSteps.png")

    deck_2tier = extract_clean_cutout(
        img2, (318, 48, 512, 240),
        [(336, 236), (336, 168), (318, 164), (318, 148), (326, 122),
         (404, 114), (412, 74), (414, 50), (512, 50), (512, 238)],
        clear_sky_bg=True, clear_sand_sides=False, sand_fade_edges=False
    )
    save_rgba(deck_2tier, "Slum_Il_TwoTierDeck.png")

    alley = extract_clean_cutout(
        img2, (142, 104, 266, 188),
        [(144, 182), (144, 130), (178, 126), (192, 108), (224, 106), (264, 126), (264, 184), (218, 182)],
        clear_sky_bg=True, clear_sand_sides=True, sand_fade_edges=True, feather_radius=10.0
    )
    save_rgba(alley, "Slum_Il_AlleyShacks.png")

    bus = extract_clean_cutout(
        img3, (14, 134, 132, 192),
        [(16, 174), (18, 138), (126, 140), (128, 184), (82, 188), (24, 186)],
        clear_sky_bg=True, clear_sand_sides=True, sand_fade_edges=True, feather_radius=12.0
    )
    save_rgba(bus, "Slum_Il_BuriedBus.png")

    truck = extract_clean_cutout(
        img3, (0, 184, 128, 246),
        [(0, 240), (0, 196), (34, 184), (66, 194), (124, 198), (124, 236), (76, 240)],
        clear_sand_sides=True, sand_fade_edges=True, feather_radius=12.0
    )
    save_rgba(truck, "Slum_Il_BuriedTruck.png")

    watchtower = extract_clean_cutout(
        img3, (186, 54, 384, 242),
        [(188, 238), (196, 214), (196, 120), (260, 116), (260, 100), (284, 94),
         (286, 60), (342, 54), (362, 62), (362, 124), (368, 130), (368, 184),
         (382, 190), (382, 224), (356, 228), (326, 238), (268, 238)],
        clear_sky_bg=True, clear_sand_sides=True, sand_fade_edges=True, feather_radius=9.0
    )
    save_rgba(watchtower, "Slum_Il_Watchtower.png")

    fence_gate = extract_clean_cutout(
        img3, (332, 170, 512, 246),
        [(334, 240), (334, 194), (420, 194), (442, 172), (510, 172), (510, 240)],
        clear_sky_bg=True, clear_sand_sides=True, sand_fade_edges=True, feather_radius=8.0
    )
    save_rgba(fence_gate, "Slum_Il_FenceGate.png")

    # Save visual check sheet to scratch folder (not inside Assets/)
    scratch_prev = r"C:\Users\jaehw\.gemini\antigravity\brain\10a1220b-8a56-4610-9b96-40a386d9d11e\scratch\extracted_preview.png"
    os.makedirs(os.path.dirname(scratch_prev), exist_ok=True)
    prev = Image.new("RGBA", (1024, 720), (54, 46, 38, 255))
    thumbs = [
        ("Sky", sky_rgba, (0, 0)),
        ("Dunes", dunes_rgba, (0, 145)),
        ("Road", road_rgba, (0, 275)),
        ("Plat", plat_rgba, (0, 315)),
        ("FG", fg_rgba, (180, 315)),
        ("Pipe", pipe, (0, 360)),
        ("Bus", bus, (240, 360)),
        ("Truck", truck, (370, 360)),
        ("Booth", booth, (0, 445)),
        ("Sand", sandcrate, (80, 445)),
        ("Alley", alley, (200, 445)),
        ("FenceGate", fence_gate, (340, 445)),
        ("Overpass", overpass, (520, 360)),
        ("HouseSteps", house_steps, (740, 360)),
        ("TwoTier", deck_2tier, (520, 510)),
        ("Watchtower", watchtower, (740, 510)),
    ]
    for _, im_arr, (tx, ty) in thumbs:
        pim = Image.fromarray(im_arr, mode="RGBA")
        if pim.width > 500:
            pim = pim.resize((500, min(140, pim.height)), Image.Resampling.NEAREST)
        prev.paste(pim, (tx, ty), pim)
    prev.save(scratch_prev)
    print("Re-extracted crisp seamless layers & tight silhouette hero cutouts.")


if __name__ == "__main__":
    main()
