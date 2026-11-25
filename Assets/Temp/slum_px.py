"""
slum_px.py - 128 PPU high-density pixel-art engine for the CROW Slum showcase.

Everything is rendered at final pixel resolution (no up/down sampling):
  * every part is a binary mask + a height (relief) map
  * relief -> Lambert lighting (light from top-left) -> value 0..1
  * value -> 12..16 step colour ramp with 8x8 Bayer ordered dithering
  * 1px ink outlines, contact shadows, ambient occlusion, rust/paint mixing
"""
import os
import math
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as ndi

OUT = r"G:\project_crow\crow\Assets\Sprites\SlumShowcase"
PREV = r"C:\Users\jaehw\.gemini\antigravity\brain\10a1220b-8a56-4610-9b96-40a386d9d11e\scratch\showcase"
os.makedirs(OUT, exist_ok=True)
os.makedirs(PREV, exist_ok=True)


# ----------------------------------------------------------------------------
# colour ramps
# ----------------------------------------------------------------------------
def hexc(h):
    h = h.lstrip("#")
    return [int(h[i:i + 2], 16) for i in (0, 2, 4)]


def ramp(keys, n=14):
    cols = np.array([hexc(k) for k in keys], np.float32)
    xs = np.linspace(0, 1, len(keys))
    xn = np.linspace(0, 1, n)
    return np.stack([np.interp(xn, xs, cols[:, c]) for c in range(3)], 1).astype(np.float32)


P = {
    "sand": ramp(["#251b13", "#3b2d20", "#554131", "#715840", "#8f7152", "#ad8f6b", "#c8aa84", "#dec6a0"], 16),
    "sand_dark": ramp(["#1d140e", "#33241a", "#4d3827", "#6b4e35", "#8a6a47", "#a98760"], 12),
    "iron": ramp(["#13110f", "#26211e", "#3d3631", "#5a5048", "#7c7064", "#a39683", "#c8baa3"], 14),
    "iron_blue": ramp(["#11151a", "#222a31", "#38444d", "#566670", "#7d8f98", "#a9bac0", "#cfdcdc"], 14),
    "rust": ramp(["#1a100c", "#2f1f18", "#4a3125", "#69452f", "#885e3d", "#a97c52", "#c9a070"], 14),
    "wood": ramp(["#17100b", "#2b1d13", "#44301e", "#634629", "#85613a", "#a98351", "#cba878"], 14),
    "wood_gray": ramp(["#14110e", "#272220", "#3f3833", "#5c5249", "#7e7165", "#a39482"], 12),
    "concrete": ramp(["#171412", "#2c2724", "#453f39", "#625a51", "#837a6d", "#a79d8d", "#cbc1ae", "#e4dac6"], 16),
    "olive": ramp(["#12140e", "#232819", "#38402a", "#505b3a", "#6f7c4d", "#93a068", "#b6c086"], 14),
    "red": ramp(["#1a100d", "#30201b", "#4b3228", "#684637", "#865f4a", "#a57b61", "#c49a7c"], 14),
    "teal": ramp(["#10151a", "#1e2a2b", "#334548", "#4d6566", "#6b8481", "#8fa69d", "#b3c6b8"], 14),
    "cream": ramp(["#2a2218", "#4c4030", "#76664b", "#a38f6a", "#c9b68c", "#e6d8b0"], 12),
    "cloth": ramp(["#221c15", "#3f352a", "#62553f", "#8b7b5c", "#b3a37e", "#d6c8a2"], 12),
    "cloth_dark": ramp(["#18140f", "#2d261d", "#473d2e", "#65583f", "#86775a"], 10),
    "rubber": ramp(["#0b0a09", "#171413", "#252120", "#36312e", "#4b4541", "#625b55"], 10),
    "glass": ramp(["#0a0908", "#141210", "#201e1b", "#312f2c", "#474947", "#657070", "#8b9a97"], 12),
    "interior": ramp(["#070605", "#0e0c0a", "#171411", "#221e19", "#312a22", "#463b2f"], 10),
    "smoke": ramp(["#2a2623", "#3b3631", "#4f4841", "#655c52", "#7d7266"], 10),
    "steam": ramp(["#b9b5ad", "#cfcbc3", "#e2dfd8", "#f2f0ea"], 8),
}


# ----------------------------------------------------------------------------
# noise & helpers
# ----------------------------------------------------------------------------
_B8 = None


def bayer(h, w):
    global _B8
    if _B8 is None:
        b = np.array([[0.0]])
        for _ in range(3):
            b = np.block([[4 * b, 4 * b + 2], [4 * b + 3, 4 * b + 1]])
        _B8 = ((b + 0.5) / 64.0).astype(np.float32)
    return np.tile(_B8, (h // 8 + 1, w // 8 + 1))[:h, :w]


def _fit(z, h, w):
    zh, zw = z.shape
    if zh >= h and zw >= w:
        return z[:h, :w]
    return np.pad(z, ((0, max(0, h - zh)), (0, max(0, w - zw))), mode="edge")[:h, :w]


def noise(h, w, cell, seed, octs=1, pers=0.5):
    """periodic (wrapping) value noise in 0..1. cell may be (cy, cx)."""
    rng = np.random.default_rng(seed)
    cy, cx = (cell, cell) if np.isscalar(cell) else cell
    tot = np.zeros((h, w), np.float32)
    amp, norm = 1.0, 0.0
    for o in range(octs):
        sy = max(2.0, cy / (2 ** o))
        sx = max(2.0, cx / (2 ** o))
        gy = max(2, int(round(h / sy)))
        gx = max(2, int(round(w / sx)))
        g = rng.random((gy, gx)).astype(np.float32)
        z = ndi.zoom(g, (h / gy, w / gx), order=3, mode="grid-wrap", grid_mode=True)
        tot += _fit(z, h, w).astype(np.float32) * amp
        norm += amp
        amp *= pers
    tot /= norm
    lo, hi = np.percentile(tot, [1, 99])
    return np.clip((tot - lo) / (hi - lo + 1e-6), 0, 1).astype(np.float32)


def smooth(a, lo, hi):
    t = np.clip((a - lo) / (hi - lo + 1e-6), 0, 1)
    return (t * t * (3 - 2 * t)).astype(np.float32)


def tri(x):
    return (np.abs((x % 1.0) - 0.5) * 2.0).astype(np.float32)


# ----------------------------------------------------------------------------
# mask helpers (PIL, un-antialiased)
# ----------------------------------------------------------------------------
def _im(w, h):
    return Image.new("L", (w, h), 0)


def m_poly(w, h, pts):
    im = _im(w, h)
    ImageDraw.Draw(im).polygon([(float(x), float(y)) for x, y in pts], fill=255)
    return np.asarray(im) > 0


def m_rect(w, h, x0, y0, x1, y1):
    m = np.zeros((h, w), bool)
    m[max(0, int(y0)):max(0, int(y1)), max(0, int(x0)):max(0, int(x1))] = True
    return m


def m_rrect(w, h, x0, y0, x1, y1, r):
    im = _im(w, h)
    ImageDraw.Draw(im).rounded_rectangle([x0, y0, x1, y1], radius=r, fill=255)
    return np.asarray(im) > 0


def m_ell(w, h, cx, cy, rx, ry):
    im = _im(w, h)
    ImageDraw.Draw(im).ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=255)
    return np.asarray(im) > 0


def m_line(w, h, pts, width=1):
    im = _im(w, h)
    ImageDraw.Draw(im).line([(float(x), float(y)) for x, y in pts], fill=255, width=int(width), joint="curve")
    return np.asarray(im) > 0


def disk(r):
    y, x = np.ogrid[-r:r + 1, -r:r + 1]
    return (x * x + y * y) <= r * r


def shift(m, dx, dy):
    out = np.zeros_like(m)
    h, w = m.shape
    xs0, xs1 = max(0, -dx), min(w, w - dx)
    ys0, ys1 = max(0, -dy), min(h, h - dy)
    out[ys0 + dy:ys1 + dy, xs0 + dx:xs1 + dx] = m[ys0:ys1, xs0:xs1]
    return out


# ----------------------------------------------------------------------------
# canvas
# ----------------------------------------------------------------------------
LIGHT = np.array([-0.5, -0.72, 0.48], np.float32)


class Cv:
    def __init__(self, w, h):
        self.w, self.h = w, h
        self.rgb = np.zeros((h, w, 3), np.float32)
        self.a = np.zeros((h, w), bool)
        self.bay = bayer(h, w)
        self.Y, self.X = np.mgrid[0:h, 0:w].astype(np.float32)

    # -- height helpers ------------------------------------------------------
    def zeros(self):
        return np.zeros((self.h, self.w), np.float32)

    def blob(self, cx, cy, r, amp):
        """gaussian bump (amp<0 => dent)."""
        return (amp * np.exp(-(((self.X - cx) ** 2 + (self.Y - cy) ** 2) / (2.0 * r * r)))).astype(np.float32)

    def groove_x(self, x, width, depth):
        return (-depth * np.exp(-((self.X - x) ** 2) / (2.0 * width * width))).astype(np.float32)

    def groove_y(self, y, width, depth):
        return (-depth * np.exp(-((self.Y - y) ** 2) / (2.0 * width * width))).astype(np.float32)

    # -- main painting op ---------------------------------------------------
    def part(self, mask, height=None, rmp=None, alt=None, altmask=None, tone=None, base=0.52, gain=1.7,
             strength=1.0, ao=0.0, bevel=0, bevel_amp=0.0, shadow=None, outline=0.0, dither=0.8,
             edge_hi=0.0):
        if mask is None or not mask.any():
            return
        ys, xs = np.where(mask)
        y0, y1 = max(0, ys.min() - 3), min(self.h, ys.max() + 4)
        x0, x1 = max(0, xs.min() - 3), min(self.w, xs.max() + 4)
        sl = (slice(y0, y1), slice(x0, x1))
        m = mask[sl]

        if shadow is not None:
            dx, dy, st = shadow
            sm = shift(mask, dx, dy) & ~mask & self.a
            self.rgb[sm] *= (1.0 - st)

        H = height[sl].copy() if height is not None else np.zeros(m.shape, np.float32)
        if bevel > 0:
            d = ndi.distance_transform_edt(m)
            H = H + np.minimum(d, bevel) / bevel * bevel_amp
        gy, gx = np.gradient(H)
        gx *= strength
        gy *= strength
        l = (-gx * LIGHT[0] - gy * LIGHT[1] + LIGHT[2]) / np.sqrt(gx * gx + gy * gy + 1.0)
        v = base + (l - LIGHT[2]) * gain
        if ao > 0:
            occ = np.clip(ndi.gaussian_filter(H, 5) - H, 0, None)
            v = v - occ * ao
        if tone is not None:
            v = v + (tone if np.isscalar(tone) else tone[sl])
        v = np.clip(v, 0.0, 1.0)
        bay = self.bay[sl]

        def quant(rm, vv):
            n = len(rm)
            idx = np.clip(np.floor(vv * (n - 1) + (bay - 0.5) * dither + 0.5), 0, n - 1).astype(np.int32)
            return rm[idx]

        col = quant(rmp, v)
        if alt is not None and altmask is not None:
            use = altmask[sl] > (bay * 0.55 + 0.22)
            col = np.where(use[..., None], quant(alt, v), col)
        if outline > 0:
            edge = m & ~ndi.binary_erosion(m)
            col[edge] = col[edge] * (1 - outline) + rmp[0] * outline
        if edge_hi > 0:
            hi = m & ~shift(m, 1, 1) & ndi.binary_erosion(m)
            col[hi] = col[hi] * (1 - edge_hi) + rmp[-2] * edge_hi
        sub = self.rgb[sl]
        sub[m] = col[m]
        self.a[sl] |= m

    def flat(self, mask, color, alpha_mask=None):
        self.rgb[mask] = color
        self.a |= mask

    # -- final -------------------------------------------------------------------
    def finish(self, ink=0.30, outline=True):
        a = self.a
        if outline:
            dil = ndi.binary_dilation(a, structure=np.ones((3, 3), bool))
            edge = dil & ~a
            if edge.any():
                d, (iy, ix) = ndi.distance_transform_edt(~a, return_indices=True)
                col = self.rgb[iy, ix] * ink
                self.rgb[edge] = col[edge]
                self.a = dil
        return self

    def to_rgba(self):
        a = self.a
        rgb = self.rgb.copy()
        if (~a).any() and a.any():
            _, (iy, ix) = ndi.distance_transform_edt(~a, return_indices=True)
            bleed = self.rgb[iy, ix]
            rgb[~a] = bleed[~a]
        out = np.zeros((self.h, self.w, 4), np.uint8)
        out[..., :3] = np.clip(rgb + 0.5, 0, 255).astype(np.uint8)
        out[..., 3] = np.where(a, 255, 0).astype(np.uint8)
        return out

    def save(self, name, preview_scale=None):
        img = Image.fromarray(self.to_rgba(), "RGBA")
        img.save(os.path.join(OUT, name + ".png"))
        return img


def save_opaque(rgb, name):
    img = Image.fromarray(np.clip(rgb + 0.5, 0, 255).astype(np.uint8), "RGB")
    img.save(os.path.join(OUT, name + ".png"))
    return img


def preview(img, name, maxw=1500, bg=(120, 150, 175)):
    im = img.convert("RGBA")
    base = Image.new("RGBA", im.size, bg + (255,))
    base.alpha_composite(im)
    if base.width > maxw:
        s = maxw / base.width
        base = base.resize((maxw, max(1, int(base.height * s))), Image.NEAREST)
    base.convert("RGB").save(os.path.join(PREV, name + ".png"))


# ----------------------------------------------------------------------------
# generic surfaces  (return height, tone, rustmask) for canvas-sized arrays
# ----------------------------------------------------------------------------
def rust_mask(cv, seed, amount=0.5, streak=0.5, cell=70):
    base = noise(cv.h, cv.w, cell, seed, octs=4)
    st = noise(cv.h, cv.w, (cell * 2.2, max(4, cell // 9)), seed + 7, octs=2)
    fine = noise(cv.h, cv.w, 5, seed + 3, octs=2)
    m = base * 0.62 + st * streak * 0.55 + fine * 0.10
    return smooth(m, 1.0 - amount - 0.18, 1.0 - amount + 0.12)


def micro(cv, seed, amp=0.06):
    return (noise(cv.h, cv.w, 3, seed, octs=2) - 0.5) * amp * 2


def blotch(cv, seed, amp=0.10, cell=90):
    return (noise(cv.h, cv.w, cell, seed, octs=3) - 0.5) * amp * 2


def corrugation(cv, x0, period, amp):
    return amp * tri((cv.X - x0) / period)


def sand_profile(w, base_y, amps, seed, rough=0.0):
    """top edge y(x) for a dune; amps = [(wavelength, amplitude), ...]; periodic in w"""
    x = np.arange(w, dtype=np.float32)
    y = np.full(w, base_y, np.float32)
    rng = np.random.default_rng(seed)
    for wl, am in amps:
        k = max(1, int(round(w / wl)))
        y += am * np.sin(2 * math.pi * k * x / w + rng.random() * 6.28)
    if rough > 0:
        y += (noise(1 + 1, w, 14, seed + 5)[0] - 0.5) * rough
    return y


def paint_sand(cv, mask, seed, y_of_x=None, ripple=1.0, palette="sand", base=0.62, gain=2.1, tone_amp=0.07,
               shadow=None):
    """wind-rippled sand on mask. y_of_x gives large scale shading from the profile."""
    h, w = cv.h, cv.w
    H = cv.zeros()
    if y_of_x is not None:
        H += -y_of_x[None, :].astype(np.float32) * 0.9
        # vertical component: sand gets lighter towards its crest, darker deeper
    rp = noise(h, w, 38, seed, octs=2)
    kx = 2 * math.pi * max(1, round(0.13 * w / (2 * math.pi))) / w   # periodic ripple frequency
    phase = (cv.X * kx + cv.Y * 0.34 + rp * 11.0)
    calm = 0.35 + 0.65 * smooth(noise(h, w, 70, seed + 9, octs=2), 0.25, 0.75)
    H += ripple * calm * (np.sin(phase) * 0.55 + np.sin(phase * 2.3 + 1.7) * 0.16)
    H += (noise(h, w, 5, seed + 1, octs=2) - 0.5) * 0.55
    tone = (noise(h, w, 80, seed + 2, octs=3) - 0.5) * tone_amp * 2 + micro(cv, seed + 3, 0.04)
    # depth darkening towards the bottom of the mask
    if mask.any():
        ys = np.where(mask)[0]
        yt, yb = ys.min(), ys.max()
        tone += -0.12 * np.clip((cv.Y - yt) / max(1.0, (yb - yt)), 0, 1)
    cv.part(mask, H, P[palette], base=base, gain=gain, tone=tone, shadow=shadow, dither=0.6)


def add_blob(H, cx, cy, r, amp):
    h, w = H.shape
    R = int(r * 3) + 1
    x0, x1 = max(0, int(cx) - R), min(w, int(cx) + R + 1)
    y0, y1 = max(0, int(cy) - R), min(h, int(cy) + R + 1)
    if x0 >= x1 or y0 >= y1:
        return
    yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
    H[y0:y1, x0:x1] += amp * np.exp(-(((xx - cx) ** 2 + (yy - cy) ** 2) / (2.0 * r * r)))


def add_mask(H, mask, amp, blur=0.7):
    m = mask.astype(np.float32)
    if blur > 0:
        m = ndi.gaussian_filter(m, blur)
    H += amp * m


def rivet_row(H, xs, y, r=2.2, amp=2.4):
    for x in xs:
        add_blob(H, x, y, r, amp)


def mat(cv, mask, pal, seed, H=None, rust=0.3, streak=0.5, alt="rust", cell=40, base=0.5, gain=1.8, bevel=4,
        bevel_amp=2.5, outline=0.45, shadow=None, tone=0.05, ao=0.5, micro_h=0.35, fade=0.07, dither=0.7,
        edge_hi=0.0, strength=1.0):
    """one-call material part: lit relief + rust/paint-loss mixing + grime."""
    if H is None:
        H = cv.zeros()
    H = H + (noise(cv.h, cv.w, 3, seed + 1, octs=2) - 0.5) * micro_h
    am = rust_mask(cv, seed, rust, streak, cell) if rust > 0 else None
    t = micro(cv, seed + 2, tone) + blotch(cv, seed + 3, fade, 80)
    cv.part(mask, H, P[pal], alt=(P[alt] if am is not None else None), altmask=am, tone=t, base=base, gain=gain,
            bevel=bevel, bevel_amp=bevel_amp, outline=outline, shadow=shadow, ao=ao, dither=dither,
            edge_hi=edge_hi, strength=strength)


def drum_height(cv, x0, x1, y0, y1, ribs=0):
    """cylinder (vertical axis) height map between x0..x1"""
    cx = (x0 + x1) / 2.0
    r = (x1 - x0) / 2.0
    dx = np.clip((cv.X - cx) / r, -1, 1)
    h = np.sqrt(1 - dx * dx) * r * 0.5
    return h.astype(np.float32)
