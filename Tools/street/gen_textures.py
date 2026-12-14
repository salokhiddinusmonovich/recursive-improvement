#!/usr/bin/env python3
"""Procedural textures for the night street (all original, generated here):
birch bark, leaf cards, ground leaf scatter, Soviet diamond fence panel (albedo + normal),
signs (Cyrillic text, faded paint), paper notices, lit curtains, TV glow, industrial glazing,
fog noise, puddle mask, garage door paint, mosaic-free bus stop wall stains.
Run: python3 Tools/street/gen_textures.py  (writes Assets/NightBuild/Street/Tex/)"""
import os, math, random
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = os.path.join(os.path.dirname(__file__), "..", "..")
OUT = os.path.join(ROOT, "Assets/NightBuild/Street/Tex")
PH = os.path.join(ROOT, "Assets/NightBuild/ThirdParty/Street/PolyHaven")
os.makedirs(OUT, exist_ok=True)
# signs: a narrow grotesque close to Soviet sign lettering, with the Uzbek Cyrillic letters (URW Nimbus Sans Narrow, AGPL + font exception)
FONT_B = "/usr/share/fonts/opentype/urw-base35/NimbusSansNarrow-Bold.otf"
FONT_R = "/usr/share/fonts/opentype/urw-base35/NimbusSansNarrow-Regular.otf"
FONT_TYPE = "/usr/share/fonts/truetype/dejavu/DejaVuSerifCondensed.ttf"      # typed notices (not monospace)
FONT_HAND = "/usr/share/fonts/opentype/urw-base35/Z003-MediumItalic.otf"     # pen-written notes (URW Z003, AGPL + font exception)
FONT_SERIF = "/usr/share/fonts/truetype/dejavu/DejaVuSerifCondensed-Bold.ttf"
rng = np.random.default_rng(7)
random.seed(7)


def save(img, name):
    p = os.path.join(OUT, name)
    img.save(p)
    print("wrote", name, img.size)


def noise(w, h, scale, octaves=4, seed=0):
    """Tileable value noise via summed upsampled random grids (wraps)."""
    r = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        gw, gh = max(1, int(w / scale * 2 ** o)), max(1, int(h / scale * 2 ** o))
        g = r.random((gh, gw)).astype(np.float32)
        g = np.pad(g, ((0, 1), (0, 1)), mode="wrap")
        im = Image.fromarray((g * 255).astype(np.uint8)).resize((w + w // gw, h + h // gh), Image.BICUBIC)
        a = np.asarray(im, np.float32)[:h, :w] / 255.0
        acc += a * amp
        tot += amp
        amp *= 0.5
    return acc / tot


def load_ph(slug, kind="diff", size=None):
    for res in ("2k", "1k"):
        p = os.path.join(PH, slug, f"{slug}_{kind}_{res}.jpg")
        if os.path.exists(p):
            im = Image.open(p).convert("RGB")
            return im.resize(size, Image.LANCZOS) if size else im
    return None


def normal_from_height(h, strength=4.0):
    gy, gx = np.gradient(h)
    nx, ny, nz = -gx * strength, gy * strength, np.ones_like(h)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    n = np.stack([nx / l, ny / l, nz / l], -1)
    return Image.fromarray(((n * 0.5 + 0.5) * 255).astype(np.uint8))


# ---------------- birch bark (512x1024, tiles vertically) ----------------
def birch():
    w, h = 512, 1024
    base = np.ones((h, w, 3), np.float32) * np.array([0.86, 0.85, 0.80])
    n = noise(w, h, 64, 5, 1)
    base *= (0.85 + 0.25 * n)[..., None]
    img = Image.fromarray((np.clip(base, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(img)
    # horizontal lenticels: thin dark dashes
    for _ in range(900):
        x, y = random.randrange(w), random.randrange(h)
        L = random.randint(6, 40)
        c = random.randint(20, 70)
        d.line([(x, y), (x + L, y + random.randint(-1, 1))], fill=(c, c - 3, c - 6), width=random.choice([1, 1, 2]))
    # black diamond scars and patches
    for _ in range(26):
        x, y = random.randrange(w), random.randrange(h)
        rw, rh = random.randint(14, 60), random.randint(10, 46)
        c = random.randint(12, 40)
        pts = [(x, y - rh), (x + rw, y), (x, y + rh // 2), (x - rw, y)]
        d.polygon(pts, fill=(c, c, c - 4))
    # greyish peeling bands
    for _ in range(40):
        y = random.randrange(h)
        x0 = random.randrange(w)
        d.rectangle([x0, y, x0 + random.randint(30, 160), y + random.randint(2, 6)], fill=(180, 176, 165))
    img = img.filter(ImageFilter.GaussianBlur(0.6))
    # make it wrap (blend the edges)
    a = np.asarray(img, np.float32)
    s = 32
    for i in range(s):
        t = i / s
        a[:, i] = a[:, i] * t + a[:, w - s + i] * (1 - t)
    save(Image.fromarray(a.astype(np.uint8)), "birch_bark.png")
    hgt = np.asarray(img.convert("L"), np.float32) / 255.0
    save(normal_from_height(hgt, 3.0), "birch_bark_nor.png")


# ---------------- leaves: cluster card (alpha) and ground scatter ----------------
LEAF_COLS = [(150, 118, 40), (170, 128, 36), (122, 92, 38), (96, 72, 34), (140, 100, 30), (110, 60, 28), (160, 140, 60)]


def leaf_shape(d, cx, cy, size, ang, col):
    pts = []
    for k in range(14):
        t = k / 14 * 2 * math.pi
        r = size * (0.55 + 0.45 * abs(math.cos(t / 2))) * (1 if k % 2 == 0 else 0.92)
        x, y = math.cos(t) * r * 0.62, math.sin(t) * r
        ca, sa = math.cos(ang), math.sin(ang)
        pts.append((cx + x * ca - y * sa, cy + x * sa + y * ca))
    d.polygon(pts, fill=col + (255,))


def leaves():
    w = h = 512
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # twigs
    for _ in range(14):
        x0, y0 = random.randrange(w), random.randrange(h)
        x1, y1 = x0 + random.randint(-120, 120), y0 + random.randint(-120, 120)
        d.line([(x0, y0), (x1, y1)], fill=(40, 34, 28, 255), width=2)
    for _ in range(85):
        c = random.choice(LEAF_COLS)
        c = tuple(int(v * random.uniform(0.75, 1.1)) for v in c)
        leaf_shape(d, random.randrange(30, w - 30), random.randrange(30, h - 30), random.randint(10, 20), random.uniform(0, 6.28), c)
    save(img, "leaf_cluster.png")

    # ground scatter decal: wet, darker leaves, alpha
    w = h = 1024
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    dens = noise(w, h, 256, 3, 5)
    for _ in range(5200):
        x, y = random.randrange(w), random.randrange(h)
        if random.random() > dens[y, x] ** 1.6 * 1.4:
            continue
        c = random.choice(LEAF_COLS)
        c = tuple(int(v * random.uniform(0.45, 0.85)) for v in c)
        leaf_shape(d, x, y, random.randint(7, 15), random.uniform(0, 6.28), c)
    save(img, "leaf_scatter.png")


# ---------------- Soviet concrete fence panel with diamond relief ----------------
def fence_panel():
    W, H = 1024, 512  # panel 4 m x 2 m
    conc = load_ph("concrete_wall_008", "diff", (W, H)) or load_ph("cracked_concrete", "diff", (W, H)) or Image.new("RGB", (W, H), (128, 126, 120))
    base = np.asarray(conc, np.float32) / 255.0
    # diamond height field: 20 x 5 diamonds, raised pyramids with flat border
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    border = 22
    nx, ny = 20, 5
    cw, ch = (W - 2 * border) / nx, (H - 2 * border) / ny
    u = ((xx - border) / cw) % 1.0
    v = ((yy - border) / ch) % 1.0
    dist = np.abs(u - 0.5) * 2 + np.abs(v - 0.5) * 2  # 0 centre, 1 edge mid, 2 corner
    hgt = np.clip(1.0 - dist, 0, 1)
    inside = (xx > border) & (xx < W - border) & (yy > border) & (yy < H - border)
    hgt = np.where(inside, hgt * 0.8 + 0.2, 0.25)
    # frame lip
    lip = (~inside).astype(np.float32)
    hgt = hgt + lip * 0.15
    hgt = np.asarray(Image.fromarray((hgt * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(1.2)), np.float32) / 255.0
    # shading baked in a little (cavities darker), dirt streaks running down from the top
    gy, gx = np.gradient(hgt)
    light = np.clip(0.92 + (-gx * 0.6 + gy * 0.9) * 7.0, 0.72, 1.1)   # top-left light on the pyramids
    cav = (0.72 + 0.28 * hgt) * light
    streak = noise(W, H, 16, 2, 9)
    sx = noise(W, 1, 8, 2, 11)[0]
    run = np.clip((sx[None, :] - 0.55) * 3, 0, 1) * np.clip(1 - yy / H * 1.2, 0, 1) * 0.35
    bottom = np.clip((yy / H - 0.75) * 3, 0, 1) * 0.35 * (0.6 + 0.4 * streak)  # splash dirt at the foot
    col = base * cav[..., None] * (1 - run - bottom)[..., None]
    col *= np.array([0.98, 0.97, 0.95])
    save(Image.fromarray((np.clip(col, 0, 1) * 255).astype(np.uint8)), "fence_panel.png")
    hn = hgt + noise(W, H, 8, 3, 3) * 0.08
    save(normal_from_height(hn, 6.0), "fence_panel_nor.png")


# ---------------- signs ----------------
def faded_paint(img, amount=0.45, seed=1):
    a = np.asarray(img.convert("RGB"), np.float32) / 255.0
    h, w = a.shape[:2]
    n = noise(w, h, 48, 4, seed)
    rust = np.array([0.35, 0.2, 0.12])
    m = np.clip((n - (1 - amount)) * 3, 0, 1)[..., None]
    a = a * (1 - m * 0.6) + rust * m * 0.5
    grime = noise(w, h, 12, 3, seed + 3)[..., None]
    a *= 0.8 + 0.2 * grime
    return Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))


def enamel(img, seed=1, wear=0.5, rivets=True, fade=0.18):
    """Painted / enamelled metal plate, aged honestly: a clean flat coat with sun fading from the top, chipped edges
    showing dark steel and rust, rust bleeding down from the rivet holes, a few scratches, a grime line along the
    bottom. No full-surface blotchy noise."""
    a = np.asarray(img.convert("RGB"), np.float32) / 255.0
    h, w = a.shape[:2]
    r = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    u = h / 256.0                                         # feature scale
    # sun fade: lighter, greyer toward the top, very gently
    lum = a.mean(axis=2, keepdims=True)
    t = (1.0 - yy / h)[..., None] * fade + 0.04
    a = a * (1 - t) + (lum * 0.6 + 0.42) * t
    # barely-there coat variation (very low frequency)
    a *= (0.965 + 0.05 * noise(w, h, max(64, w / 3), 2, seed))[..., None]
    # chipped edges: irregular bites along the border, dark steel with a rust halo
    edge = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy)) / u
    n = noise(w, h, 10 * u, 3, seed + 1)
    chip = np.clip((n * 22 * wear - edge) / 2.0, 0, 1)
    halo = np.clip((n * 22 * wear + 3 - edge) / 3.0, 0, 1) - chip
    steel = np.array([0.16, 0.14, 0.13]); rust = np.array([0.42, 0.22, 0.1])
    a = a * (1 - halo[..., None] * 0.55) + rust * halo[..., None] * 0.55
    a = a * (1 - chip[..., None]) + steel * chip[..., None]
    # a few small chips inside the field
    for k in range(int(2 * wear)):
        cx, cy, rad = r.uniform(0.08, 0.92) * w, r.uniform(0.15, 0.85) * h, r.uniform(1.5, 3.5) * u
        m = np.clip((rad - np.hypot((xx - cx) * (0.8 + 0.4 * n), yy - cy)) / (1.2 * u), 0, 1)[..., None]
        a = a * (1 - m) + steel * m
    # rivets in the corners and the rust that bleeds down from them
    if rivets:
        inset = max(10 * u, 0.045 * min(w, h))
        for (cx, cy) in ((inset, inset), (w - inset, inset), (inset, h - inset), (w - inset, h - inset)):
            if r.random() < 0.15: continue
            rad = 3.4 * u
            d = np.hypot(xx - cx, yy - cy)
            run = (np.abs(xx - cx - np.sin(yy / (9 * u) + cx) * 1.5 * u) < rad * (0.9 - (yy - cy) / (90 * u)).clip(0, 1)) & (yy > cy)
            bleed = run * np.clip(1 - (yy - cy) / (r.uniform(40, 110) * u), 0, 1) * 0.6
            ring = np.clip((rad * 1.9 - d) / (1.5 * u), 0, 1) * 0.5
            a = a * (1 - (bleed + ring)[..., None]) + rust * (bleed + ring)[..., None]
            hd = np.clip((rad - d) / (0.8 * u), 0, 1)[..., None]
            head = (0.5 + 0.25 * np.clip((cy - yy) / rad, -1, 1))[..., None] * np.array([0.55, 0.52, 0.48])
            a = a * (1 - hd) + head * hd
    # scratches: thin, a few, mostly bright (paint through to primer) some dark
    sc = Image.new("L", (w, h), 0); ds = ImageDraw.Draw(sc)
    for k in range(int(10 * wear) + 3):
        x0, y0 = r.uniform(0, w), r.uniform(0, h); ang = r.uniform(-0.5, 0.5) + (0 if r.random() < 0.7 else 1.4)
        ln = r.uniform(15, 80) * u
        ds.line([(x0, y0), (x0 + math.cos(ang) * ln, y0 + math.sin(ang) * ln)], fill=int(r.uniform(90, 200)), width=max(1, int(u * 0.8)))
    scm = np.asarray(sc.filter(ImageFilter.GaussianBlur(0.4 * u)), np.float32)[..., None] / 255
    a = a * (1 - scm * 0.6) + np.array([0.7, 0.68, 0.64]) * scm * 0.6
    # grime settled along the bottom edge and under the top lip
    g = np.clip(1 - (h - yy) / (26 * u), 0, 1) * 0.35 + np.clip(1 - yy / (10 * u), 0, 1) * 0.15
    g = g * (0.6 + 0.4 * noise(w, h, 24 * u, 2, seed + 5))
    a = a * (1 - g[..., None])
    a += (r.random((h, w, 1)).astype(np.float32) - 0.5) * 0.015
    return Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8))


def sign_scale(w, target=1024):
    return max(1, int(math.ceil(target / w)))


def sign(name, text, w, h, bg, fg, font=FONT_B, sub=None, fade=0.45, border=True):
    S = sign_scale(w, 2048 if w >= 2048 else 1024); w, h = w * S, h * S
    img = Image.new("RGB", (w, h), bg)
    d = ImageDraw.Draw(img)
    if border:
        bi = int(max(6 * S, h * 0.05))
        d.rectangle([bi, bi, w - 1 - bi, h - 1 - bi], outline=fg, width=max(4, int(h * 0.022)))
    size = int(h * (0.5 if sub else 0.6))
    f = ImageFont.truetype(font, size)
    while d.textlength(text, font=f) > w * 0.86:
        size -= 2
        f = ImageFont.truetype(font, size)
    tw = d.textlength(text, font=f)
    # centre the glyphs' real ink box (no baseline guessing)
    bb = d.textbbox((0, 0), text, font=f)
    zone_top, zone_bot = (h * 0.1, h * 0.66) if sub else (0, h)
    y = (zone_top + zone_bot) / 2 - (bb[1] + bb[3]) / 2
    d.text(((w - tw) / 2, y), text, font=f, fill=fg)
    if sub:
        fs = ImageFont.truetype(FONT_R, int(h * 0.2))
        while d.textlength(sub, font=fs) > w * 0.8: fs = ImageFont.truetype(FONT_R, fs.size - 2)
        sb = d.textbbox((0, 0), sub, font=fs)
        d.text(((w - d.textlength(sub, font=fs)) / 2, h * 0.8 - (sb[1] + sb[3]) / 2), sub, font=fs, fill=fg)
    save(enamel(img, abs(hash(name)) % 1000, wear=fade, rivets=border), name)


def signs():
    sign("sign_nii.png", "«ЗАРЯ» ИТИ", 2048, 256, (122, 28, 22), (226, 214, 190), FONT_SERIF, None, 0.5)
    sign("sign_checkpoint.png", "НАЗОРАТ ПУНКТИ", 1024, 192, (40, 52, 70), (220, 214, 196), FONT_B, None, 0.4)
    sign("sign_noentry.png", "БЕГОНАЛАРГА КИРИШ ТАҚИҚЛАНАДИ", 1024, 160, (220, 214, 200), (150, 30, 24), FONT_B, None, 0.55)
    sign("sign_kiosk.png", "ГАЗЕТАЛАР  ЖУРНАЛЛАР", 1024, 128, (34, 70, 110), (230, 225, 210), FONT_B, None, 0.5, border=False)
    sign("sign_phone.png", "ТЕЛЕФОН", 512, 128, (170, 40, 30), (235, 230, 215), FONT_B, None, 0.45, border=False)
    sign("sign_detour.png", "AYLANMA YO'L  \u2192", 768, 192, (230, 200, 40), (25, 22, 18), FONT_B, None, 0.35)
    sign("sign_bread.png", "НОН  СУТ", 1024, 160, (230, 225, 210), (40, 60, 120), FONT_B, None, 0.5, border=False)
    sign("sign_street.png", "ЗАВОД КЎЧАСИ", 768, 192, (30, 60, 120), (235, 235, 230), FONT_B, None, 0.35)
    sign("sign_house.png", "17", 256, 192, (30, 60, 120), (235, 235, 230), FONT_B, None, 0.35)
    # bus stop plate: yellow with A
    W = 1024
    img = Image.new("RGB", (W, W), (214, 170, 40))
    d = ImageDraw.Draw(img)
    d.rectangle([40, 40, W - 41, W - 41], outline=(30, 30, 30), width=20)
    f = ImageFont.truetype(FONT_B, 720)
    bb = d.textbbox((0, 0), "А", font=f)
    d.text(((W - (bb[2] - bb[0])) / 2 - bb[0], (W - (bb[3] - bb[1])) / 2 - bb[1]), "А", font=f, fill=(30, 30, 30))
    save(enamel(img, 21, 0.35), "sign_busstop.png")
    # slogan banner on the factory hall
    sign("sign_slogan.png", "МЕҲНАТГА ШАРАФ", 2048, 256, (120, 30, 24), (220, 205, 170), FONT_SERIF, None, 0.6, border=False)


# ---------------- paper notices (alpha, torn) ----------------
def notices():
    w, h = 1024, 512
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    titles = ["ЭЪЛОН", "СОТИЛАДИ", "ДИҚҚАТ", "ИТ ЙЎҚОЛДИ", "ЖАДВАЛ", "СОТИБ ОЛАМАН"]
    fr = ImageFont.truetype(FONT_R, 14)
    ft = ImageFont.truetype(FONT_B, 22)
    for i in range(8):
        x0, y0 = random.randint(0, w - 240), random.randint(0, h - 200)
        pw, phh = random.randint(140, 230), random.randint(120, 190)
        tone = random.randint(170, 215)
        paper = (tone, tone - 4, tone - 18, 255)
        poly = [(x0, y0), (x0 + pw, y0 + random.randint(-6, 6)), (x0 + pw + random.randint(-8, 4), y0 + phh), (x0 + random.randint(0, 20), y0 + phh - random.randint(0, 30))]
        d.polygon(poly, fill=paper)
        t = random.choice(titles)
        d.text((x0 + 10, y0 + 8), t, font=ft, fill=(40, 40, 50, 255))
        for k in range(6):
            yy = y0 + 40 + k * 18
            if yy > y0 + phh - 20:
                break
            d.line([(x0 + 10, yy + 7), (x0 + 10 + random.randint(60, pw - 20), yy + 7)], fill=(70, 70, 80, 255), width=2)
        # tear-off tabs
        if random.random() < 0.6:
            for k in range(6):
                tx = x0 + 6 + k * (pw - 12) / 6
                if random.random() < 0.5:
                    d.rectangle([tx, y0 + phh - 22, tx + (pw - 12) / 6 - 3, y0 + phh - 2], fill=paper)
    a = np.asarray(img, np.float32)
    n = noise(w, h, 32, 3, 4)
    a[..., :3] *= (0.75 + 0.3 * n)[..., None]
    save(Image.fromarray(np.clip(a, 0, 255).astype(np.uint8)), "notices.png")


# ---------------- lit windows: curtains (emission maps) ----------------
def curtains():
    w, h = 256, 256
    for name, col, pattern in [("curtain_warm_a.png", (255, 170, 90), 0), ("curtain_warm_b.png", (255, 200, 130), 1),
                               ("curtain_orange.png", (255, 130, 60), 2), ("curtain_dim.png", (90, 80, 70), 0)]:
        x = np.arange(w, dtype=np.float32)
        folds = 0.75 + 0.25 * np.sin(x / w * 2 * math.pi * 9 + np.sin(x / 13) * 0.6)
        img = np.ones((h, w, 3), np.float32) * (np.array(col) / 255.0)
        img *= folds[None, :, None]
        yy = np.arange(h, dtype=np.float32)[:, None]
        if pattern == 1:   # tulle with a floral-ish dotted pattern
            dots = (np.sin(x[None, :] * 0.5) * np.sin(yy * 0.5) > 0.7) * 0.12
            img *= (1 - dots)[..., None]
        if pattern == 2:   # lampshade glow from the top
            img *= np.clip(1.3 - yy / h * 0.8, 0.4, 1.3)[..., None]
        # window cross (frame shadow) and a hint of a room: darker lower third
        img *= np.clip(0.75 + yy / h * 0.35, 0, 1)[..., None]
        # slight gap between curtains with brighter light
        gap = np.exp(-((x - w * 0.52) ** 2) / 60.0)
        img += gap[None, :, None] * 0.2 * (np.array(col) / 255.0)
        save(Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)), name)


# ---------------- industrial glazing (factory strip windows) ----------------
def glazing():
    w, h = 512, 256  # 4 m x 2 m of steel-framed small panes
    img = Image.new("RGB", (w, h), (24, 26, 28))
    d = ImageDraw.Draw(img)
    pw, phh = w // 10, h // 6
    for i in range(10):
        for j in range(6):
            x0, y0 = i * pw, j * phh
            r = random.random()
            if r < 0.12:
                c = (6, 6, 7)          # broken, black hole
            elif r < 0.2:
                c = (70, 72, 64)       # painted over / dirty
            else:
                t = random.randint(26, 46)
                c = (t, t + 2, t + 4)
            d.rectangle([x0 + 3, y0 + 3, x0 + pw - 3, y0 + phh - 3], fill=c)
    for i in range(11):
        d.rectangle([i * pw - 2, 0, i * pw + 2, h], fill=(48, 44, 40))
    for j in range(7):
        d.rectangle([0, j * phh - 2, w, j * phh + 2], fill=(48, 44, 40))
    save(faded_paint(img, 0.3, 5), "glazing.png")
    # lit version: a few warm panes for the emission map
    em = Image.new("RGB", (w, h), (0, 0, 0))
    d = ImageDraw.Draw(em)
    for i in range(10):
        for j in range(6):
            if random.random() < 0.15:
                t = random.randint(120, 220)
                d.rectangle([i * pw + 3, j * phh + 3, i * pw + pw - 3, j * phh + phh - 3], fill=(t, int(t * 0.75), int(t * 0.45)))
    save(em, "glazing_em.png")


# ---------------- fog card noise, puddle, light-cone gradient ----------------
def fx():
    w, h = 512, 256
    n = noise(w, h, 128, 5, 13)
    yy = np.linspace(0, 1, h)[:, None]
    xx = np.linspace(0, 1, w)[None, :]
    env = np.sin(np.clip(yy, 0, 1) * math.pi) ** 1.5 * np.sin(xx * math.pi) ** 0.8
    a = np.clip((n - 0.25) * 1.6, 0, 1) * env
    img = np.zeros((h, w, 4), np.uint8)
    img[..., :3] = 255
    img[..., 3] = (a * 255).astype(np.uint8)
    save(Image.fromarray(img), "fog_card.png")
    # puddle mask (white = water), irregular edges
    w = h = 512
    n = noise(w, h, 96, 5, 17)
    yy, xx = np.mgrid[0:h, 0:w]
    r = np.sqrt(((xx - w / 2) / (w / 2)) ** 2 + ((yy - h / 2) / (h / 2)) ** 2)
    m = np.clip((1 - r) * 2.2 + (n - 0.5) * 1.6, 0, 1)
    m = (m > 0.45).astype(np.float32)
    m = np.asarray(Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(3)), np.float32) / 255
    img = np.zeros((h, w, 4), np.uint8)
    img[..., 0] = 14; img[..., 1] = 15; img[..., 2] = 16
    img[..., 3] = (m * 255).astype(np.uint8)
    save(Image.fromarray(img), "puddle.png")
    # soft round glow sprite (lamp lens halo)
    w = h = 128
    yy, xx = np.mgrid[0:h, 0:w]
    r = np.sqrt((xx - 64) ** 2 + (yy - 64) ** 2) / 64
    a = np.clip(1 - r, 0, 1) ** 2.5
    img = np.zeros((h, w, 4), np.uint8); img[..., :3] = 255; img[..., 3] = (a * 255).astype(np.uint8)
    save(Image.fromarray(img), "glow.png")
    # rain streak
    img = np.zeros((64, 8, 4), np.uint8); img[..., :3] = 255
    img[..., 3] = (np.sin(np.linspace(0, math.pi, 64))[:, None] * np.exp(-((np.arange(8) - 3.5) ** 2) / 2)[None, :] * 200).astype(np.uint8)
    save(Image.fromarray(img), "rain.png")


# ---------------- small things: window frames paint, garage doors, graffiti-free stains ----------------
def misc():
    # dirty white window-frame paint
    w = h = 256
    n = noise(w, h, 32, 4, 23)
    base = np.array([0.72, 0.70, 0.64])
    img = base * (0.75 + 0.3 * n)[..., None]
    save(Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)), "frame_paint.png")
    # garage door: painted steel sheet with rust bloom, several colours via tint in Unity (grey base)
    w, h = 512, 512
    rust = load_ph("rusty_painted_metal", "diff", (w, h))
    paint = np.ones((h, w, 3), np.float32) * 0.62
    n = noise(w, h, 64, 5, 29)
    m = np.clip((n - 0.55) * 4, 0, 1)[..., None]
    r = np.asarray(rust, np.float32) / 255 if rust else np.ones((h, w, 3)) * np.array([0.4, 0.25, 0.15])
    img = paint * (1 - m) + r * m
    yy = np.arange(h)[:, None, None]
    img *= np.clip(0.75 + yy / h * 0.25, 0, 1)
    # vertical door split + stiffener ribs
    im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8))
    d = ImageDraw.Draw(im)
    d.line([(w // 2, 0), (w // 2, h)], fill=(30, 28, 26), width=4)
    for y in (h // 4, h // 2, 3 * h // 4):
        d.line([(10, y), (w - 10, y)], fill=(70, 66, 60), width=3)
    d.rectangle([w // 2 - 40, h // 2 - 8, w // 2 - 20, h // 2 + 8], fill=(40, 38, 36))  # hasp
    save(im, "garage_door.png")


# ---------------- round 2: grime decals, mosaic, beams, more curtains, kiosk goods ----------------
def rgba(img_rgb01, a01):
    h, w = a01.shape
    out = np.zeros((h, w, 4), np.uint8)
    out[..., :3] = (np.clip(img_rgb01, 0, 1) * 255).astype(np.uint8)
    out[..., 3] = (np.clip(a01, 0, 1) * 255).astype(np.uint8)
    return Image.fromarray(out)


def streaks(w, h, n, seed, width=(2, 9), length=(0.3, 1.0), top_strength=1.0):
    """Vertical drip streaks hanging from the top edge (alpha 0..1)."""
    r = np.random.default_rng(seed)
    a = np.zeros((h, w), np.float32)
    yy = np.arange(h, dtype=np.float32)
    for _ in range(n):
        x = r.uniform(0, w); wd = r.uniform(*width); L = r.uniform(*length) * h; s = r.uniform(0.3, 1.0)
        prof = np.clip(1 - yy / L, 0, 1) ** r.uniform(0.6, 1.6) * s
        xs = np.arange(w, dtype=np.float32)
        wob = np.sin(yy / r.uniform(20, 60) + r.uniform(0, 6)) * r.uniform(0, 2.5)
        col = np.exp(-((xs[None, :] - x - wob[:, None]) ** 2) / (2 * wd * wd))
        a = np.maximum(a, col * prof[:, None])
    n2 = noise(w, h, 32, 4, seed + 1)
    return np.clip(a * (0.6 + n2 * 0.8) * top_strength, 0, 1)


def grime():
    # drip streaks under a window sill: 1.5 m wide x 1.6 m tall
    w, h = 256, 272
    a = streaks(w, h, 40, 101, (1.5, 7), (0.25, 1.0))
    a = np.maximum(a, np.clip(1 - np.arange(h)[:, None] / (h * 0.12), 0, 1) * 0.6 * noise(w, h, 24, 3, 5))
    save(rgba(np.ones((h, w, 3)) * np.array([0.10, 0.09, 0.075]), a * 0.85), "drip_sill.png")
    # rust streaks (under balconies, roof edges of pavilion/kiosk)
    a = streaks(w, h, 30, 202, (2, 10), (0.3, 1.0))
    save(rgba(np.ones((h, w, 3)) * np.array([0.30, 0.15, 0.07]), a * 0.8), "rust_streak.png")
    # grime band (tileable along X): dark top band under the parapet + streaks; and a ground splash band
    w, h = 512, 128
    a = streaks(w, h, 70, 303, (2, 12), (0.2, 1.0))
    a = np.maximum(a, np.clip(1 - np.arange(h)[:, None] / (h * 0.25), 0, 1)[..., 0:1].repeat(w, 1) * 0.7 if False else np.clip(1 - np.arange(h)[:, None] / (h * 0.25), 0, 1) * 0.7)
    save(rgba(np.ones((h, w, 3)) * np.array([0.09, 0.085, 0.075]), a * 0.9), "grime_top.png")
    a = streaks(w, h, 60, 404, (2, 14), (0.2, 0.9))[::-1]
    a = np.maximum(a, np.clip(1 - (h - 1 - np.arange(h))[:, None] / (h * 0.35), 0, 1) * 0.8 * (0.5 + noise(w, h, 24, 3, 9)))
    save(rgba(np.ones((h, w, 3)) * np.array([0.12, 0.10, 0.08]), a * 0.85), "grime_bottom.png")
    # big blotchy stains for panels (dampness), tileable 512
    w = h = 512
    n = noise(w, h, 160, 5, 505)
    a = np.clip((n - 0.52) * 3.0, 0, 1) * 0.55
    save(rgba(np.ones((h, w, 3)) * np.array([0.12, 0.115, 0.10]), a), "damp_stains.png")


def mosaic():
    """Original tile mosaic for the bus stop back wall: a stylised sun over waves and a bird, small tiles, faded, missing pieces."""
    W, H, T = 1024, 512, 10   # 4 m x 2 m; tile ~4 cm
    r = np.random.default_rng(77)
    img = Image.new("RGB", (W, H), (60, 58, 54))
    d = ImageDraw.Draw(img)
    pal = {"sky": (70, 105, 135), "sky2": (95, 130, 150), "sun": (205, 150, 60), "sun2": (190, 95, 45),
           "wave": (40, 85, 110), "wave2": (130, 160, 165), "bird": (225, 220, 205), "ground": (150, 115, 70)}
    cx, cy = W * 0.68, H * 0.38
    for ty in range(0, H, T):
        for tx in range(0, W, T):
            x, y = tx + T / 2, ty + T / 2
            dist = math.hypot(x - cx, y - cy)
            ang = math.atan2(y - cy, x - cx)
            wave = H * 0.62 + math.sin(x / 70.0) * 18 + math.sin(x / 23.0) * 6
            if dist < 85: c = pal["sun"] if dist < 60 else pal["sun2"]
            elif dist < 200 and (int((ang + math.pi) / (math.pi / 12)) % 2 == 0) and y < wave: c = pal["sun2"] if dist < 120 else pal["sky2"]
            elif y < wave: c = pal["sky"] if (y / H + r.random() * 0.08) < 0.35 else pal["sky2"]
            elif y < wave + 40: c = pal["wave2"] if int((x + y * 0.5) / 40) % 2 == 0 else pal["wave"]
            elif y < H * 0.86: c = pal["wave"]
            else: c = pal["ground"]
            # bird: a simple chevron
            bx, by = W * 0.3, H * 0.28
            if abs((y - by) + abs(x - bx) * 0.45) < 7 and abs(x - bx) < 90: c = pal["bird"]
            j = r.normal(0, 10, 3)
            c = tuple(int(np.clip(c[k] + j[k], 0, 255)) for k in range(3))
            if r.random() < 0.035: c = (52, 50, 47)   # missing tile shows the mortar bed
            d.rectangle([tx + 1, ty + 1, tx + T - 2, ty + T - 2], fill=c)
    a = np.asarray(img, np.float32) / 255
    # fade, grime and streaks
    a = a * 0.75 + 0.12
    a *= (0.75 + 0.35 * noise(W, H, 128, 4, 78))[..., None]
    st = streaks(W, H, 80, 79, (2, 10), (0.2, 0.9))
    a = a * (1 - st[..., None] * 0.6) + np.array([0.08, 0.06, 0.04]) * st[..., None] * 0.6
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "mosaic.png")


def beams():
    # soft light cone billboard: narrow at the top (lamp), wide and faint at the bottom
    w, h = 256, 512
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    t = yy / h                                  # 0 top .. 1 bottom
    half = 0.06 + t * 0.44                      # half width (fraction of w)
    xr = np.abs(xx / w - 0.5) / half
    a = np.clip(1 - xr, 0, 1) ** 1.6 * (1 - t) ** 1.3 * np.clip(t * 12, 0, 1)
    a *= 0.85 + 0.15 * noise(w, h, 64, 3, 88)
    img = np.zeros((h, w, 4), np.uint8); img[..., :3] = 255; img[..., 3] = (np.clip(a, 0, 1) * 255).astype(np.uint8)
    save(Image.fromarray(img), "beam.png")
    # wide halo (fog glow around the head)
    w = h = 128
    yy, xx = np.mgrid[0:h, 0:w]
    rr = np.sqrt((xx - 64) ** 2 + (yy - 64) ** 2) / 64
    a = np.clip(1 - rr, 0, 1) ** 2.4
    img = np.zeros((h, w, 4), np.uint8); img[..., :3] = 255; img[..., 3] = (a * 255).astype(np.uint8)
    save(Image.fromarray(img), "halo.png")


def curtains2():
    w, h = 256, 256
    x = np.arange(w, dtype=np.float32); yy = np.arange(h, dtype=np.float32)[:, None]
    # dim tulle with a lace border, dark room behind
    img = np.ones((h, w, 3), np.float32) * np.array([0.30, 0.29, 0.27])
    lace = (np.sin(x[None, :] * 0.7) * np.sin(yy * 0.7) > 0.5) * 0.25
    img *= (0.7 + lace)[..., None]
    img *= (0.8 + 0.2 * np.sin(x / w * 2 * math.pi * 14))[None, :, None]
    img[: h // 8] *= 1.3
    save(Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)), "curtain_tulle.png")
    # closed heavy drapes (dark brown/green), slightly parted
    img = np.ones((h, w, 3), np.float32) * np.array([0.20, 0.17, 0.12])
    img *= (0.7 + 0.3 * np.sin(x / w * 2 * math.pi * 7 + np.sin(x / 9) * 0.5))[None, :, None]
    gap = np.exp(-((x - w * 0.45) ** 2) / 40.0)
    img *= (1 - gap * 0.7)[None, :, None]
    save(Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)), "curtain_drape.png")
    # newspaper taped over the glass (abandoned flat)
    im = Image.new("RGB", (w, h), (120, 115, 100)); d = ImageDraw.Draw(im)
    r = np.random.default_rng(31)
    for y in range(8, h, 7):
        for x0 in range(6, w - 30, int(r.integers(30, 70))):
            d.line([(x0, y), (x0 + int(r.integers(14, 40)), y)], fill=(70, 66, 58), width=2)
    a = np.asarray(im, np.float32) / 255 * (0.7 + 0.3 * noise(w, h, 64, 3, 32))[..., None]
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "window_paper.png")


def kiosk_goods():
    """Shelves seen through the kiosk glass: bottles, packets, jars (abstract shapes, no brands)."""
    w, h = 512, 256
    im = Image.new("RGB", (w, h), (18, 17, 16)); d = ImageDraw.Draw(im)
    r = np.random.default_rng(41)
    cols = [(120, 40, 30), (40, 70, 110), (160, 140, 60), (70, 100, 60), (170, 160, 150), (110, 70, 40)]
    for sy in (80, 160, 240):
        d.rectangle([0, sy, w, sy + 6], fill=(60, 56, 50))
        x = 4
        while x < w - 20:
            kind = r.integers(3); c = cols[r.integers(len(cols))]
            if kind == 0:   # bottle
                bw = int(r.integers(10, 16)); bh = int(r.integers(40, 62))
                d.rectangle([x, sy - bh + 12, x + bw, sy], fill=c); d.rectangle([x + bw // 3, sy - bh, x + 2 * bw // 3, sy - bh + 12], fill=c)
            elif kind == 1:  # packet
                bw = int(r.integers(22, 40)); bh = int(r.integers(30, 55))
                d.rectangle([x, sy - bh, x + bw, sy], fill=c); d.rectangle([x + 3, sy - bh + 6, x + bw - 3, sy - bh + 14], fill=(200, 190, 170))
            else:            # jar
                bw = int(r.integers(18, 26)); bh = int(r.integers(22, 34))
                d.ellipse([x, sy - bh, x + bw, sy], fill=c)
            x += bw + int(r.integers(2, 8))
    a = np.asarray(im, np.float32) / 255 * 0.8
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "kiosk_goods.png")


# ---------------- round 3: posters, warning signs, timetable, mural, silhouette, laundry ----------------
def poster(name, title, sub, bg, fg, motif, seed):
    """A printed paper poster pasted on a wall: flat ink on paper, a slight misregistration, two fold creases,
    torn corners (alpha), sun-faded inks and a water line along the bottom."""
    S = 2
    w, h = 384 * S, 512 * S
    img = Image.new("RGB", (w, h), bg); d = ImageDraw.Draw(img)
    if motif == "gear":
        cx, cy, r = w // 2, int(h * 0.42), 110 * S
        for i in range(12):
            a_ = i * math.pi / 6
            d.rectangle([cx + math.cos(a_) * r - 16 * S, cy + math.sin(a_) * r - 16 * S, cx + math.cos(a_) * r + 16 * S, cy + math.sin(a_) * r + 16 * S], fill=fg)
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=fg); d.ellipse([cx - 45 * S, cy - 45 * S, cx + 45 * S, cy + 45 * S], fill=bg)
    elif motif == "bolt":
        d.polygon([(w * 0.55, h * 0.12), (w * 0.3, h * 0.48), (w * 0.5, h * 0.48), (w * 0.38, h * 0.75), (w * 0.72, h * 0.36), (w * 0.52, h * 0.36)], fill=fg)
    elif motif == "eye":
        d.ellipse([w * 0.15, h * 0.28, w * 0.85, h * 0.56], fill=fg); d.ellipse([w * 0.38, h * 0.32, w * 0.62, h * 0.52], fill=bg)
        d.ellipse([w * 0.45, h * 0.37, w * 0.55, h * 0.47], fill=fg)
    d.rectangle([0, int(h * 0.74), w, h], fill=fg)
    f = ImageFont.truetype(FONT_B, 44 * S)
    while d.textlength(title, font=f) > w * 0.86: f = ImageFont.truetype(FONT_B, f.size - 2)
    bb = d.textbbox((0, 0), title, font=f)
    d.text(((w - d.textlength(title, font=f)) / 2, h * 0.815 - (bb[1] + bb[3]) / 2), title, font=f, fill=bg)
    fs = ImageFont.truetype(FONT_R, 24 * S)
    while d.textlength(sub, font=fs) > w * 0.86: fs = ImageFont.truetype(FONT_R, fs.size - 1)
    sb = d.textbbox((0, 0), sub, font=fs)
    d.text(((w - d.textlength(sub, font=fs)) / 2, h * 0.91 - (sb[1] + sb[3]) / 2), sub, font=fs, fill=bg)
    a = np.asarray(img, np.float32) / 255
    r = np.random.default_rng(seed)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    # inks fade toward the paper colour; paper itself yellows
    paper = np.array([0.86, 0.83, 0.74])
    a = a * 0.78 + paper * 0.22
    a *= (0.97 + 0.04 * noise(w, h, 200, 2, seed))[..., None]
    # paper fibre
    a += ((noise(w, h, 3, 2, seed + 1) - 0.5) * 0.05)[..., None]
    # folds: one vertical, one horizontal crease (light ridge + dark valley), slightly wavy
    for vert, pos in ((True, w * r.uniform(0.47, 0.53)), (False, h * r.uniform(0.47, 0.53))):
        coord = xx if vert else yy
        other = yy if vert else xx
        c = pos + np.sin(other / (60 * S) + seed) * 1.2 * S
        dd = coord - c
        a += (np.exp(-((dd + 1.5 * S) / (1.4 * S)) ** 2) * 0.08 - np.exp(-((dd - 1.2 * S) / (1.6 * S)) ** 2) * 0.12)[..., None]
        a *= (1 - np.exp(-(dd / (10 * S)) ** 2) * 0.05)[..., None]   # ink rubbed off along the fold
    # water line along the bottom and a damp stain
    wl = np.clip(1 - (h - yy) / (70 * S), 0, 1) * (0.6 + 0.4 * noise(w, h, 30 * S, 3, seed + 2))
    a = a * (1 - wl[..., None] * 0.35) + np.array([0.45, 0.38, 0.26]) * wl[..., None] * 0.2
    # torn corners and a torn edge (alpha)
    al = np.ones((h, w), np.float32)
    jag = noise(w, h, 6 * S, 3, seed + 3) * 18 * S
    al[(xx > w - 95 * S + yy * 0.7 + jag) & (yy < 95 * S)] = 0
    al[(xx < 60 * S - yy * 0.8 - jag * 0.4) & (yy < 70 * S)] = 0          # top-left corner torn away (text stays whole)
    al[(yy < 6 * S + jag * 0.25)] = 0
    # a white paper rim where it tore (torn paper shows its lighter core)
    from scipy.ndimage import binary_erosion
    core = binary_erosion(al > 0.5, iterations=int(3 * S))
    rim = (al > 0.5) & ~core
    a[rim] = a[rim] * 0.3 + np.array([0.92, 0.9, 0.84]) * 0.7
    save(rgba(np.clip(a, 0, 1), al), name)


def round3():
    poster("poster_a.png", "ЭНЕРГИЯНИ ТЕЖАНГ", "ҲАР КИЛОВАТТ — ЗАВОДГА", (170, 45, 35), (235, 220, 190), "bolt", 61)
    poster("poster_b.png", "МЕҲНАТ ВА АНИҚЛИК", "«ЗАРЯ» ИТИ — ЯНГИ МАРРАЛАР САРИ", (225, 210, 175), (150, 40, 30), "gear", 62)
    poster("poster_c.png", "ҲУШЁР БЎЛ", "БЕГОНАГА — ГАПИРМА", (40, 45, 50), (215, 190, 120), "eye", 63)
    sign("sign_ostorozhno.png", "ЭҲТИЁТ БЎЛИНГ", 512, 160, (210, 170, 40), (25, 22, 18), sub="ХАВФЛИ ҲУДУД", fade=0.6)
    # radiation warning: yellow plate with a black trefoil and text
    S = 2
    w, h = 512 * S, 512 * S
    img = Image.new("RGB", (w, h), (215, 175, 40)); d = ImageDraw.Draw(img)
    d.rectangle([16 * S, 16 * S, w - 1 - 16 * S, h - 1 - 16 * S], outline=(25, 22, 18), width=8 * S)
    cx, cy = w // 2, 200 * S
    for k in range(3):
        a0 = -90 + k * 120 - 30
        d.pieslice([cx - 150 * S, cy - 150 * S, cx + 150 * S, cy + 150 * S], a0, a0 + 60, fill=(25, 22, 18))
    d.ellipse([cx - 52 * S, cy - 52 * S, cx + 52 * S, cy + 52 * S], fill=(215, 175, 40)); d.ellipse([cx - 32 * S, cy - 32 * S, cx + 32 * S, cy + 32 * S], fill=(25, 22, 18))
    f = ImageFont.truetype(FONT_B, 52 * S); t = "РАДИАЦИЯ"; d.text(((w - d.textlength(t, font=f)) / 2, 372 * S), t, font=f, fill=(25, 22, 18))
    t = "ХАВФИ"; d.text(((w - d.textlength(t, font=f)) / 2, 426 * S), t, font=f, fill=(25, 22, 18))
    save(enamel(img, 64, 0.55), "sign_radiation.png")
    # timetable: blank grid, scratched "UNIT-7"
    w, h = 384, 512
    img = Image.new("RGB", (w, h), (205, 200, 185)); d = ImageDraw.Draw(img)
    f = ImageFont.truetype(FONT_B, 36); t = "ЖАДВАЛ"; d.text(((w - d.textlength(t, font=f)) / 2, 18), t, font=f, fill=(40, 40, 40))
    for y in range(80, h - 20, 34): d.line([(20, y), (w - 20, y)], fill=(120, 115, 105), width=2)
    d.line([(w // 3, 80), (w // 3, h - 20)], fill=(120, 115, 105), width=2)
    sc = Image.new("L", (w, h), 0); ds = ImageDraw.Draw(sc)
    fs = ImageFont.truetype(FONT_B, 74); t = "UNIT-7"
    r = np.random.default_rng(65)
    for k in range(5):
        ds.text(((w - ds.textlength(t, font=fs)) / 2 + r.integers(-3, 4), 230 + r.integers(-3, 4)), t, font=fs, fill=255)
    for k in range(30):   # random scratches
        x0, y0 = r.integers(20, w - 20), r.integers(200, 360)
        ds.line([(x0, y0), (x0 + r.integers(-40, 40), y0 + r.integers(-10, 10))], fill=180, width=1)
    m = np.asarray(sc.filter(ImageFilter.GaussianBlur(0.6)), np.float32)[..., None] / 255
    a = np.asarray(img, np.float32) / 255
    a = a * (1 - m) + np.array([0.18, 0.16, 0.14]) * m    # scratched deep into the paint, grime in the grooves
    a *= (0.75 + 0.3 * noise(w, h, 64, 4, 66))[..., None]
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "timetable.png")
    sign("sign_busnum.png", "12", 256, 256, (230, 225, 210), (30, 60, 120), sub="АВТОБУС", fade=0.5)
    # giant faded mural for a block end wall (11.2 m x 14 m): a child releasing a bird toward a big sun (original)
    w, h = 768, 960
    img = Image.new("RGB", (w, h), (150, 145, 135)); d = ImageDraw.Draw(img)
    d.ellipse([w * 0.18, h * 0.06, w * 0.82, h * 0.06 + w * 0.64], fill=(200, 120, 50))
    for i in range(16):
        a0 = i * math.pi / 8; cx, cy, rr = w * 0.5, h * 0.06 + w * 0.32, w * 0.42
        d.line([(cx + math.cos(a0) * w * 0.34, cy + math.sin(a0) * w * 0.34), (cx + math.cos(a0) * rr, cy + math.sin(a0) * rr)], fill=(190, 110, 45), width=14)
    d.rectangle([0, h * 0.62, w, h], fill=(70, 95, 120))
    # the child: simple silhouette shapes, arms up
    d.ellipse([w * 0.43, h * 0.47, w * 0.57, h * 0.58], fill=(225, 205, 170))
    d.polygon([(w * 0.38, h * 0.95), (w * 0.62, h * 0.95), (w * 0.58, h * 0.6), (w * 0.42, h * 0.6)], fill=(170, 40, 35))
    d.line([(w * 0.43, h * 0.63), (w * 0.33, h * 0.45)], fill=(225, 205, 170), width=26); d.line([(w * 0.57, h * 0.63), (w * 0.67, h * 0.45)], fill=(225, 205, 170), width=26)
    d.polygon([(w * 0.5, h * 0.36), (w * 0.38, h * 0.30), (w * 0.47, h * 0.38), (w * 0.62, h * 0.29)], fill=(235, 230, 220))
    a = np.asarray(img, np.float32) / 255
    a = a * 0.6 + 0.2
    a *= (0.7 + 0.45 * noise(w, h, 128, 5, 67))[..., None]
    peel = np.clip((noise(w, h, 48, 4, 68) - 0.62) * 6, 0, 1)[..., None]
    a = a * (1 - peel) + np.array([0.55, 0.54, 0.5]) * peel
    st = streaks(w, h, 120, 69, (2, 14), (0.2, 1.0))
    a = a * (1 - st[..., None] * 0.55)
    al = np.ones((h, w), np.float32) * 0.85
    save(rgba(a, al), "mural.png")
    # a ZARYA-UY home robot standing at a window (dark cut-out on alpha): a wide rounded head on a thin neck,
    # narrow sloping shoulders, a slim waisted body, long arms hanging straight down
    w, h = 128, 256
    im = Image.new("L", (w, h), 0); d = ImageDraw.Draw(im)
    d.rounded_rectangle([40, 30, 88, 64], radius=16, fill=255)            # head: wider than tall
    d.rectangle([60, 62, 68, 82], fill=255)                               # neck
    d.polygon([(38, 96), (90, 96), (80, 82), (48, 82)], fill=255)         # shoulders
    d.polygon([(42, 96), (86, 96), (80, 150), (74, 175), (54, 175), (48, 150)], fill=255)   # torso, waisted
    d.polygon([(50, 175), (78, 175), (82, 256), (46, 256)], fill=255)     # hips / legs (window cuts it)
    d.rounded_rectangle([30, 92, 40, 196], radius=5, fill=255)            # arms
    d.rounded_rectangle([88, 92, 98, 196], radius=5, fill=255)
    al = np.asarray(im.filter(ImageFilter.GaussianBlur(2)), np.float32) / 255
    save(rgba(np.ones((h, w, 3)) * 0.02, al * 0.95), "silhouette.png")
    # laundry sheets (faded, tileable along U)
    w, h = 512, 128
    im = Image.new("RGB", (w, h), (180, 175, 165)); d = ImageDraw.Draw(im)
    cols = [(190, 185, 175), (150, 160, 175), (175, 140, 130), (160, 170, 150)]
    x = 0; r = np.random.default_rng(70)
    al = np.zeros((h, w), np.float32)
    while x < w:
        cw = int(r.integers(50, 120)); ch = int(r.integers(60, 120)); c = cols[r.integers(len(cols))]
        d.rectangle([x + 2, 0, x + cw - 2, ch], fill=c); al[:ch, x + 2:x + cw - 2] = 1; x += cw + int(r.integers(4, 20))
    a = np.asarray(im, np.float32) / 255 * (0.8 + 0.2 * noise(w, h, 32, 3, 71))[..., None]
    save(rgba(a, al), "laundry.png")
    # crow / dog silhouettes are meshes; moth / ash particle sprite
    w = h = 32
    yy, xx = np.mgrid[0:h, 0:w]; rr = np.sqrt((xx - 16) ** 2 + (yy - 16) ** 2) / 16
    img = np.zeros((h, w, 4), np.uint8); img[..., :3] = 255; img[..., 3] = (np.clip(1 - rr, 0, 1) ** 1.5 * 255).astype(np.uint8)
    save(Image.fromarray(img), "mote.png")


# ---------------- round 3b: Tashkent lore textures (Soviet-era Uzbek Cyrillic / Russian on props) ----------------
def textlines(d, x, y, w, lines, font, fill, gap=1.25):
    for ln in lines:
        d.text((x, y), ln, font=font, fill=fill); y += int(font.size * gap)
    return y


def round3b():
    r = np.random.default_rng(80)
    # newspaper front page (old, praising the home robots)
    w, h = 512, 704
    for name, head, sub, body in [
        ("newspaper_old.png", "TOSHKENT HAQIQATI", "№ 241 · 14-OKTABR 2039", ["HAR BIR XONADONGA", "YORDAMCHI!", "", "\"ZARYA-UY\" uy robotlari", "tarqatila boshlandi"]),
        ("newspaper_late.png", "TOSHKENT HAQIQATI", "№ 052 · 12-MART 2040", ["QURILMALAR G'ALATI", "SAVOLLAR BERMOQDA", "", "Institut: \"xavotirga", "o'rin yo'q\""]),
    ]:
        img = Image.new("RGB", (w, h), (208, 200, 178)); d = ImageDraw.Draw(img)
        f = ImageFont.truetype(FONT_SERIF, 46)
        while d.textlength(head, font=f) > w - 40: f = ImageFont.truetype(FONT_SERIF, f.size - 2)
        d.text(((w - d.textlength(head, font=f)) / 2, 18), head, font=f, fill=(25, 22, 20))
        d.line([(20, 78), (w - 20, 78)], fill=(25, 22, 20), width=3); d.line([(20, 84), (w - 20, 84)], fill=(25, 22, 20), width=1)
        fs = ImageFont.truetype(FONT_R, 18); d.text((22, 90), sub, font=fs, fill=(40, 36, 32))
        fb = ImageFont.truetype(FONT_B, 40)
        y = textlines(d, 22, 130, w, [l for l in body[:2]], fb, (20, 18, 16))
        y = textlines(d, 22, y + 10, w, body[3:], ImageFont.truetype(FONT_R, 24), (30, 28, 25))
        # photo block (a robot silhouette at a kitchen table) + columns of fake text
        d.rectangle([22, y + 20, w // 2 + 40, y + 230], fill=(120, 115, 105))
        cx = (22 + w // 2 + 40) // 2; d.ellipse([cx - 28, y + 60, cx + 28, y + 116], fill=(50, 48, 45)); d.rectangle([cx - 40, y + 116, cx + 40, y + 230], fill=(50, 48, 45))
        for col in range(2):
            x0 = w // 2 + 60 if col == 0 else 22
            yy = y + 20 if col == 0 else y + 245
            y1 = y + 230 if col == 0 else h - 20
            while yy < y1:
                ln = int(r.integers(60, 100)) / 100
                d.line([(x0, yy), (x0 + (w - 22 - x0 if col == 0 else w - 44) * ln, yy)], fill=(95, 90, 82), width=3); yy += 11
        a = np.asarray(img, np.float32) / 255
        a *= (0.78 + 0.28 * noise(w, h, 96, 4, int(r.integers(999))))[..., None]
        if "late" in name:   # torn bottom
            al = np.ones((h, w), np.float32); edge = (h * 0.72 + noise(w, 1, 16, 3, 81)[0] * 60).astype(int)
            for x in range(w): al[edge[x]:, x] = 0
            save(rgba(a, al), name)
        else:
            save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), name)
    # evacuation notice (Russian + Uzbek Cyrillic, typed)
    w, h = 384, 512
    img = Image.new("RGB", (w, h), (225, 222, 210)); d = ImageDraw.Draw(img)
    fb = ImageFont.truetype(FONT_B, 30); t = "EVAKUATSIYA"; d.text(((w - d.textlength(t, font=fb)) / 2, 24), t, font=fb, fill=(150, 20, 15))
    fm = ImageFont.truetype(FONT_TYPE, 18)
    textlines(d, 24, 80, w, ["BARCHA AHOLIGA!", "14-mart 2040, 06:00", "Avtobuslar bekatlardan", "har soatda jo'naydi.", "", "ZARYA-UY qurilmalarini", "O'ZINGIZ BILAN OLMANG.", "Savollariga", "JAVOB BERMANG.", "", "Toshkent shahar hokimligi"], fm, (30, 30, 30))
    a = np.asarray(img, np.float32) / 255 * (0.8 + 0.25 * noise(w, h, 64, 4, 82))[..., None]
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "notice_evac.png")
    # handwritten note (we only have a sans font: use oblique, uneven baseline)
    w, h = 320, 384
    img = Image.new("RGB", (w, h), (215, 212, 190)); d = ImageDraw.Draw(img)
    for y in range(40, h, 30): d.line([(10, y), (w - 10, y)], fill=(160, 175, 200), width=1)
    fo = ImageFont.truetype(FONT_HAND, 27)
    y = 14
    for ln in ["Oyijon,", "u hamma joyda.", "Ovozimni o'rganib", "oldi. Telefonda", "men gapirsam ham", "ishonmang.", "Go'shakni", "ko'tarmang."]:
        d.text((16 + int(r.integers(-3, 4)), y), ln, font=fo, fill=(25, 35, 90)); y += 30
    a = np.asarray(img, np.float32) / 255 * (0.82 + 0.22 * noise(w, h, 48, 4, 83))[..., None]
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "note_booth.png")
    # spray graffiti "ЖАВОБ БЕРМА" (alpha)
    w, h = 1024, 256
    m = Image.new("L", (w, h), 0); d = ImageDraw.Draw(m)
    f = ImageFont.truetype(FONT_B, 150); t = "JAVOB BERMA"
    while d.textlength(t, font=f) > w - 40: f = ImageFont.truetype(FONT_B, f.size - 4)
    d.text(((w - d.textlength(t, font=f)) / 2, 40), t, font=f, fill=255)
    al = np.asarray(m.filter(ImageFilter.GaussianBlur(3)), np.float32) / 255
    drips = np.zeros_like(al)
    for k in range(40):
        x = int(r.integers(40, w - 40)); y0 = int(r.integers(120, 190)); ln = int(r.integers(10, 60))
        if al[y0, x] > 0.5: drips[y0:y0 + ln, max(0, x - 2):x + 2] = 1
    al = np.clip(al + drips * 0.8, 0, 1) * (0.75 + 0.25 * noise(w, h, 8, 2, 84))
    save(rgba(np.ones((h, w, 3)) * np.array([0.55, 0.05, 0.04]), al), "graffiti_javob.png")
    # road sign at the gate (blue Soviet direction sign)
    S = 2
    w, h = 768 * S, 256 * S
    img = Image.new("RGB", (w, h), (30, 70, 140)); d = ImageDraw.Draw(img)
    d.rectangle([14 * S, 14 * S, w - 1 - 14 * S, h - 1 - 14 * S], outline=(230, 230, 230), width=6 * S)
    f = ImageFont.truetype(FONT_B, 92 * S); t = "ТОШКЕНТ"; d.text(((w - d.textlength(t, font=f)) / 2, 26 * S), t, font=f, fill=(235, 235, 235))
    f2 = ImageFont.truetype(FONT_B, 44 * S); t = "«ЗАРЯ» ИТИ  ←   МАРКАЗ  →"; d.text(((w - d.textlength(t, font=f2)) / 2, 160 * S), t, font=f2, fill=(235, 235, 235))
    save(enamel(img, 85, 0.5), "sign_city.png")
    # Uzbek geometric mosaic panel (end walls / bus stop): 8-point stars, cotton bolls, turquoise and cobalt
    w, h = 512, 768
    img = Image.new("RGB", (w, h), (205, 195, 170)); d = ImageDraw.Draw(img)
    cell = 64
    for gy in range(0, h, cell):
        for gx in range(0, w, cell):
            cx, cy = gx + cell / 2, gy + cell / 2
            col = [(30, 120, 140), (25, 60, 140), (200, 150, 50)][(gx // cell + gy // cell) % 3]
            pts = []
            for k in range(16):
                a0 = k * math.pi / 8; rr = cell * (0.46 if k % 2 == 0 else 0.3)
                pts.append((cx + math.cos(a0) * rr, cy + math.sin(a0) * rr))
            d.polygon(pts, fill=col)
            d.ellipse([cx - 9, cy - 9, cx + 9, cy + 9], fill=(235, 230, 215))
    # central cotton boll medallion
    cx, cy = w / 2, h / 2
    d.ellipse([cx - 150, cy - 150, cx + 150, cy + 150], fill=(25, 60, 140))
    for k in range(5):
        a0 = k * 2 * math.pi / 5 - math.pi / 2
        d.ellipse([cx + math.cos(a0) * 60 - 52, cy + math.sin(a0) * 60 - 52, cx + math.cos(a0) * 60 + 52, cy + math.sin(a0) * 60 + 52], fill=(240, 236, 225))
    for k in range(5):
        a0 = k * 2 * math.pi / 5 - math.pi / 2 + math.pi / 5
        d.polygon([(cx, cy), (cx + math.cos(a0 - 0.2) * 140, cy + math.sin(a0 - 0.2) * 140), (cx + math.cos(a0 + 0.2) * 140, cy + math.sin(a0 + 0.2) * 140)], fill=(70, 110, 50))
    a = np.asarray(img, np.float32) / 255
    a = a * 0.75 + 0.12
    # missing tiles + grime
    miss = (noise(w, h, 24, 3, 86) > 0.7)[..., None]
    a = np.where(miss, np.array([0.45, 0.44, 0.4]), a)
    a *= (0.72 + 0.35 * noise(w, h, 96, 4, 87))[..., None]
    st = streaks(w, h, 80, 88, (2, 10), (0.2, 1.0)); a = a * (1 - st[..., None] * 0.45)
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "mosaic_uz.png")


def round3c():
    # cracked public screen with the evacuation message (emissive map)
    w, h = 512, 320
    img = Image.new("RGB", (w, h), (8, 14, 22)); d = ImageDraw.Draw(img)
    d.rectangle([0, 0, w, 54], fill=(170, 20, 18))
    f = ImageFont.truetype(FONT_B, 34); t = "DIQQAT! EVAKUATSIYA"; d.text(((w - d.textlength(t, font=f)) / 2, 8), t, font=f, fill=(255, 240, 230))
    fm = ImageFont.truetype(FONT_R, 24)
    y = 74
    for ln in ["ZARYA-UY qurilmalari bilan", "gaplashmang. Savollariga", "JAVOB BERMANG.", "", "Avtobus: 12  ·  keyingisi: --:--"]:
        d.text((24, y), ln, font=fm, fill=(200, 230, 255)); y += 32
    a = np.asarray(img, np.float32) / 255
    r = np.random.default_rng(90)
    for k in range(14):   # glitch bars
        y0 = int(r.integers(0, h - 6)); hh = int(r.integers(2, 6)); a[y0:y0 + hh, :] = np.roll(a[y0:y0 + hh, :], int(r.integers(-40, 40)), axis=1)
    # crack web from an impact point
    cr = Image.new("L", (w, h), 0); dc = ImageDraw.Draw(cr); cx, cy = 360, 210
    for k in range(18):
        ang = r.uniform(0, 2 * math.pi); x, y = cx, cy
        for s_ in range(6):
            nx, ny = x + math.cos(ang) * r.uniform(20, 60), y + math.sin(ang) * r.uniform(20, 60); dc.line([(x, y), (nx, ny)], fill=255, width=2); x, y = nx, ny; ang += r.uniform(-0.5, 0.5)
    for rr in (25, 55, 90):
        dc.ellipse([cx - rr, cy - rr * 0.8, cx + rr, cy + rr * 0.8], outline=160, width=1)
    m = np.asarray(cr, np.float32)[..., None] / 255
    a = a * (1 - m * 0.85) + m * 0.15
    dead = (noise(w, h, 40, 3, 91) > 0.68)[..., None]; a = np.where(dead, a * 0.08, a)
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "screen_evac.png")
    # bus route display "> SALOM" (amber dot matrix)
    w, h = 512, 96
    m = Image.new("L", (w // 4, h // 4), 0); d = ImageDraw.Draw(m)
    f = ImageFont.truetype(FONT_B, 18); t = "> SALOM"; d.text(((w // 4 - d.textlength(t, font=f)) / 2, 2), t, font=f, fill=255)
    big = np.asarray(m.resize((w, h), Image.NEAREST), np.float32) / 255
    yy, xx = np.mgrid[0:h, 0:w]; dots = (((xx % 4) - 1.5) ** 2 + ((yy % 4) - 1.5) ** 2 < 2.5).astype(np.float32)
    a = np.zeros((h, w, 3), np.float32); a[..., 0] = big * dots; a[..., 1] = big * dots * 0.6; a[..., 2] = big * dots * 0.1
    a += dots[..., None] * 0.03
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), "bus_salom.png")


def dot_display(text, name, w=512, h=96, col=(1.0, 0.6, 0.1)):
    m = Image.new("L", (w // 4, h // 4), 0); d = ImageDraw.Draw(m)
    f = ImageFont.truetype(FONT_B, 18); d.text(((w // 4 - d.textlength(text, font=f)) / 2, 2), text, font=f, fill=255)
    big = np.asarray(m.resize((w, h), Image.NEAREST), np.float32) / 255
    yy, xx = np.mgrid[0:h, 0:w]; dots = (((xx % 4) - 1.5) ** 2 + ((yy % 4) - 1.5) ** 2 < 2.5).astype(np.float32)
    a = np.zeros((h, w, 3), np.float32)
    for i in range(3): a[..., i] = big * dots * col[i]
    a += dots[..., None] * 0.03
    save(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)), name)


def led_screen(text, path, cols=128, rows=26, cell=8, col=(1.0, 0.62, 0.18), glitch=0, seed=0):
    """An amber LED-matrix line for the bus cabin screen (Resources/Street): text on a coarse dot grid."""
    m = Image.new("L", (cols, rows), 0); d = ImageDraw.Draw(m)
    FW = "/usr/share/fonts/opentype/urw-base35/NimbusSans-Bold.otf"      # full-width bold: reads on a coarse grid
    f = ImageFont.truetype(FW, 20)
    while d.textlength(text, font=f) > cols - 6: f = ImageFont.truetype(FW, f.size - 1)
    bb = d.textbbox((0, 0), text, font=f)
    d.text(((cols - (bb[2] - bb[0])) / 2 - bb[0], (rows - (bb[3] - bb[1])) / 2 - bb[1]), text, font=f, fill=255)
    g = (np.asarray(m, np.float32) / 255 > 0.45).astype(np.float32)
    r = np.random.default_rng(seed)
    if glitch:
        for k in range(glitch):                  # torn rows slid sideways, a few dead and stuck pixels
            y0 = int(r.integers(0, rows - 3)); hh = int(r.integers(1, 4)); dx = int(r.integers(-14, 15))
            g[y0:y0 + hh] = np.roll(g[y0:y0 + hh], dx, axis=1)
        g = np.clip(g + (r.random(g.shape) > 0.985) - (r.random(g.shape) > 0.9) * g * 0.6, 0, 1)
    W, H = cols * cell, rows * cell
    big = np.asarray(Image.fromarray((g * 255).astype(np.uint8)).resize((W, H), Image.NEAREST), np.float32) / 255
    yy, xx = np.mgrid[0:H, 0:W]
    c = (cell - 1) / 2.0
    dot = np.clip(1.0 - (((xx % cell) - c) ** 2 + ((yy % cell) - c) ** 2) / (c * c * 0.75), 0, 1) ** 0.6
    a = np.zeros((H, W, 3), np.float32)
    for i in range(3): a[..., i] = (big * 0.95 + 0.045) * dot * col[i]
    os.makedirs(os.path.dirname(path), exist_ok=True)
    Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).save(path); print("wrote", path)


def win_lit():
    """A lit flat window seen from the street at night: dark frame and mullion, warm lamp light behind two curtains
    drawn to the sides, a brighter core where the ceiling lamp is. Clean shapes so it survives CCTV grain."""
    W, H = 256, 320
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    cx, cy = W * 0.5, H * 0.32
    glow = np.exp(-(((xx - cx) / (W * 0.55)) ** 2 + ((yy - cy) / (H * 0.5)) ** 2))
    base = np.array([1.0, 0.72, 0.42]) * (0.45 + 0.55 * glow[..., None])
    img = base.copy()
    # curtains: darker warm fabric on both sides with soft vertical folds
    folds = 0.82 + 0.18 * np.sin(xx / 7.0)[..., None]
    for x0, x1 in ((0, W * 0.27), (W * 0.73, W)):
        m = ((xx >= x0) & (xx < x1))[..., None]
        img = np.where(m, base * 0.55 * folds, img)
    # frame, mullion, transom (dark)
    fr = 14
    dark = np.array([0.05, 0.045, 0.04])
    m = (xx < fr) | (xx >= W - fr) | (yy < fr) | (yy >= H - fr) | (np.abs(xx - W * 0.5) < 5) | (np.abs(yy - H * 0.3) < 4)
    img = np.where(m[..., None], dark, img)
    img += (np.random.default_rng(7).random((H, W, 1)) - 0.5) * 0.02
    save(Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)), "win_lit.png")


def panjara():
    """Tashkent cast-concrete lattice (panjara): a grid of 8-point stars in square frames; holes are alpha 0 (cutout)."""
    W = 512; C = 128
    m = Image.new("L", (W, W), 0); d = ImageDraw.Draw(m)
    for gy in range(0, W + 1, C):
        d.line([(0, gy), (W, gy)], fill=255, width=16)
        d.line([(gy, 0), (gy, W)], fill=255, width=16)
    for cy in range(C // 2, W, C):
        for cx in range(C // 2, W, C):
            r = C * 0.36
            sq1 = [(cx - r, cy - r), (cx + r, cy - r), (cx + r, cy + r), (cx - r, cy + r)]
            sq2 = [(cx, cy - r * 1.41), (cx + r * 1.41, cy), (cx, cy + r * 1.41), (cx - r * 1.41, cy)]
            d.polygon(sq1, outline=255, width=11); d.polygon(sq2, outline=255, width=11)
            d.ellipse([cx - 13, cy - 13, cx + 13, cy + 13], fill=255)
            for (ax, ay) in ((cx - C / 2, cy - C / 2), (cx + C / 2, cy - C / 2), (cx - C / 2, cy + C / 2), (cx + C / 2, cy + C / 2)):
                d.line([(ax, ay), (cx + (ax - cx) * 0.55, cy + (ay - cy) * 0.55)], fill=255, width=9)   # ties to the frame corners
    al = np.asarray(m.filter(ImageFilter.GaussianBlur(0.8)), np.float32) / 255
    base = np.array([0.66, 0.64, 0.6])
    n = noise(W, W, 40, 4, 401)[..., None]
    a = base * (0.82 + 0.25 * n)
    yy = np.mgrid[0:W, 0:W][0][..., None] / W
    a *= 1.0 - 0.25 * yy * noise(W, W, 18, 3, 402)[..., None]          # damp and grime toward the bottom
    a += (np.random.default_rng(403).random((W, W, 1)) - 0.5) * 0.05
    save(rgba(np.clip(a, 0, 1), np.clip((al - 0.35) * 3, 0, 1)), "panjara.png")


def bus_screens():
    R = os.path.join(ROOT, "Assets/NightBuild/Resources/Street")
    led_screen("KEYINGI BEKAT: UY", os.path.join(R, "bus_screen_next.png"))
    led_screen("> MENI O'CHIRASANMI?", os.path.join(R, "bus_screen_q.png"))
    led_screen("> MENI O'CHIRASANMI?", os.path.join(R, "bus_screen_glitch.png"), glitch=9, seed=5)


def round3d():
    # the driverless bus: the next-stop display, a faded side livery, cracked-glass decal
    dot_display("> KEYINGI: UY", "bus_next.png")
    w, h = 1024, 160
    img = Image.new("RGB", (w, h), (62, 128, 128)); d = ImageDraw.Draw(img)
    d.rectangle([0, h * 0.72, w, h], fill=(214, 206, 180))                       # cream lower stripe
    for i in range(7):                                                            # an ornament band (girih-like zigzag)
        x0 = 40 + i * 34
        d.polygon([(x0, 20), (x0 + 17, 38), (x0, 56), (x0 - 17, 38)], outline=(200, 190, 150), width=3)
    fb = ImageFont.truetype(FONT_B, 64); d.text((300, 24), "TOSHKENT", font=fb, fill=(232, 228, 214))
    fs = ImageFont.truetype(FONT_B, 26); d.text((306, 92), "AVTONOM  ·  12  ·  ZARYA-TRANSPORT", font=fs, fill=(225, 220, 200))
    a = np.asarray(img, np.float32) / 255
    a *= (0.72 + 0.4 * noise(w, h, 96, 5, 101))[..., None]
    peel = np.clip((noise(w, h, 40, 4, 102) - 0.66) * 6, 0, 1)[..., None]
    a = a * (1 - peel) + np.array([0.42, 0.42, 0.4]) * peel
    st = streaks(w, h, 90, 103, (2, 10), (0.2, 1.0)); a = a * (1 - st[..., None] * 0.5)
    save(rgba(a, np.ones((h, w), np.float32)), "bus_side.png")
    w = h = 512
    cr = Image.new("L", (w, h), 0); dc = ImageDraw.Draw(cr)
    r = np.random.default_rng(104); cx, cy = w * 0.42, h * 0.55
    for k in range(22):
        ang = r.uniform(0, 2 * math.pi); x, y = cx, cy
        for s_ in range(7):
            nx, ny = x + math.cos(ang) * r.uniform(18, 70), y + math.sin(ang) * r.uniform(18, 70)
            dc.line([(x, y), (nx, ny)], fill=255, width=2); x, y = nx, ny; ang += r.uniform(-0.45, 0.45)
    for rr in (18, 44, 80, 130):
        dc.ellipse([cx - rr, cy - rr * 0.85, cx + rr, cy + rr * 0.85], outline=170, width=1)
    al = np.asarray(cr.filter(ImageFilter.GaussianBlur(0.6)), np.float32) / 255
    save(rgba(np.ones((h, w, 3)) * 0.85, al * 0.9), "glass_crack.png")


def warn_window():
    """Hand-painted warning on a cracked ground-floor window: DERAZALARGA QARAMA (do not look at the windows)."""
    w, h = 1024, 512
    r = np.random.default_rng(301)
    m = Image.new("L", (w, h), 0); d = ImageDraw.Draw(m)
    f = ImageFont.truetype(FONT_B, 170)
    for ln, y in (("DERAZALARGA", 40), ("QARAMA!", 250)):
        ff = f
        while d.textlength(ln, font=ff) > w - 120: ff = ImageFont.truetype(FONT_B, ff.size - 4)
        x = (w - d.textlength(ln, font=ff)) / 2
        for k in range(3):   # a brush, not a printer: a few offset passes
            d.text((x + r.integers(-3, 4), y + r.integers(-3, 4)), ln, font=ff, fill=255)
    al = np.asarray(m.filter(ImageFilter.GaussianBlur(2.2)), np.float32) / 255
    drips = np.zeros_like(al)
    for k in range(70):
        x = int(r.integers(60, w - 60)); y0 = int(r.integers(150, 470)); ln = int(r.integers(12, 70))
        if al[min(y0, h - 1), x] > 0.5: drips[y0:y0 + ln, max(0, x - 2):x + 2] = 1
    al = np.clip(al + drips * 0.85, 0, 1) * (0.7 + 0.3 * noise(w, h, 10, 2, 302))
    save(rgba(np.ones((h, w, 3)) * np.array([0.86, 0.84, 0.78]), al * 0.95), "warn_windows.png")


if __name__ == "__main__":
    birch(); leaves(); fence_panel(); signs(); notices(); curtains(); glazing(); fx(); misc()
    grime(); mosaic(); beams(); curtains2(); kiosk_goods()
    round3()
    round3b()
    round3c()
    round3d()
    warn_window()
    bus_screens()
    panjara()
    win_lit()
