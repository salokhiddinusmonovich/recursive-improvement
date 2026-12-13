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
FONT_B = "/usr/share/fonts/truetype/dejavu/DejaVuSansCondensed-Bold.ttf"
FONT_R = "/usr/share/fonts/truetype/dejavu/DejaVuSansCondensed.ttf"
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


def sign(name, text, w, h, bg, fg, font=FONT_B, sub=None, fade=0.45, border=True):
    img = Image.new("RGB", (w, h), bg)
    d = ImageDraw.Draw(img)
    if border:
        d.rectangle([6, 6, w - 7, h - 7], outline=fg, width=4)
    size = int(h * (0.52 if sub else 0.62))
    f = ImageFont.truetype(font, size)
    while d.textlength(text, font=f) > w * 0.9:
        size -= 2
        f = ImageFont.truetype(font, size)
    tw = d.textlength(text, font=f)
    y = h * (0.12 if sub else 0.17)
    d.text(((w - tw) / 2, y), text, font=f, fill=fg)
    if sub:
        fs = ImageFont.truetype(FONT_R, int(h * 0.2))
        sw = d.textlength(sub, font=fs)
        d.text(((w - sw) / 2, h * 0.7), sub, font=fs, fill=fg)
    save(faded_paint(img, fade, hash(name) % 100), name)


def signs():
    sign("sign_nii.png", "НИИ «ЗАРЯ»", 2048, 256, (122, 28, 22), (226, 214, 190), FONT_SERIF, None, 0.5)
    sign("sign_checkpoint.png", "ПРОХОДНАЯ", 1024, 192, (40, 52, 70), (220, 214, 196), FONT_B, None, 0.4)
    sign("sign_noentry.png", "ПОСТОРОННИМ ВХОД ВОСПРЕЩЁН", 1024, 160, (220, 214, 200), (150, 30, 24), FONT_B, None, 0.55)
    sign("sign_kiosk.png", "ГАЗЕТЫ  ЖУРНАЛЫ", 1024, 128, (34, 70, 110), (230, 225, 210), FONT_B, None, 0.5, border=False)
    sign("sign_phone.png", "ТЕЛЕФОН", 512, 128, (170, 40, 30), (235, 230, 215), FONT_B, None, 0.45, border=False)
    sign("sign_bread.png", "ХЛЕБ  МОЛОКО", 1024, 160, (230, 225, 210), (40, 60, 120), FONT_B, None, 0.5, border=False)
    sign("sign_street.png", "ул. ЗАВОДСКАЯ", 768, 192, (30, 60, 120), (235, 235, 230), FONT_B, None, 0.35)
    sign("sign_house.png", "17", 256, 192, (30, 60, 120), (235, 235, 230), FONT_B, None, 0.35)
    # bus stop plate: yellow with A
    img = Image.new("RGB", (512, 512), (214, 170, 40))
    d = ImageDraw.Draw(img)
    d.rectangle([14, 14, 497, 497], outline=(30, 30, 30), width=10)
    f = ImageFont.truetype(FONT_B, 360)
    tw = d.textlength("А", font=f)
    d.text(((512 - tw) / 2, 40), "А", font=f, fill=(30, 30, 30))
    save(faded_paint(img, 0.35, 21), "sign_busstop.png")
    # slogan banner on the factory hall
    sign("sign_slogan.png", "СЛАВА ТРУДУ", 2048, 256, (120, 30, 24), (220, 205, 170), FONT_SERIF, None, 0.6, border=False)


# ---------------- paper notices (alpha, torn) ----------------
def notices():
    w, h = 1024, 512
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    titles = ["ОБЪЯВЛЕНИЕ", "ПРОДАЮ", "ВНИМАНИЕ", "ПРОПАЛА СОБАКА", "РАСПИСАНИЕ", "КУПЛЮ"]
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


if __name__ == "__main__":
    birch(); leaves(); fence_panel(); signs(); notices(); curtains(); glazing(); fx(); misc()
    grime(); mosaic(); beams(); curtains2(); kiosk_goods()
