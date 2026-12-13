# Bakes the signs that used to be floating TextMesh text into textures (loaded at runtime from Resources/Signs):
# stencil floor numbers, the evacuation-plan legend, the gate and corridor plaques, small marker labels.
# Fonts: DejaVu (Bitstream Vera licence, free incl. commercial). Usage: python3 make_runtime_signs.py <outdir>
import random, sys, os
from PIL import Image, ImageDraw, ImageFont, ImageFilter
OUT = sys.argv[1]; os.makedirs(OUT, exist_ok=True)
SANS = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
COND = "/usr/share/fonts/truetype/dejavu/DejaVuSansCondensed-Bold.ttf"
SERIF = "/usr/share/fonts/truetype/dejavu/DejaVuSerif-Bold.ttf"
for f in (SANS, COND, SERIF):
    if not os.path.exists(f): sys.exit("missing font " + f)

def F(path, size): return ImageFont.truetype(path, size)

def fit(d, text, path, size, maxw):
    while size > 10 and d.textbbox((0, 0), text, font=F(path, size))[2] > maxw: size -= 2
    return F(path, size)

def centered(d, y, text, font, fill, w):
    b = d.textbbox((0, 0), text, font=font); d.text(((w - (b[2] - b[0])) / 2 - b[0], y - b[1]), text, font=font, fill=fill)
    return b[3] - b[1]

def worn_alpha(im, seed, amount=0.35, specks=900):
    """Spray paint on old plaster: soft edges, missing flecks, a few drips."""
    rnd = random.Random(seed)
    a = im.split()[3].filter(ImageFilter.GaussianBlur(1.2))
    px = a.load(); w, h = a.size
    for _ in range(specks):
        x, y, r = rnd.randrange(w), rnd.randrange(h), rnd.randint(1, 5)
        for yy in range(max(0, y - r), min(h, y + r)):
            for xx in range(max(0, x - r), min(w, x + r)):
                px[xx, yy] = int(px[xx, yy] * (1 - amount * rnd.random()))
    im.putalpha(a); return im

def stencil(name, big, small, rgb, seed):
    W, H = 512, 640
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    fb, fs = F(COND, 330), F(COND, 96)
    centered(d, 40, big, fb, rgb + (235,), W)
    centered(d, 470, small, fs, rgb + (235,), W)
    worn_alpha(im, seed).save(os.path.join(OUT, name))

def legend(name):
    W, H = 1024, 150
    im = Image.new("RGB", (W, H), (226, 220, 200)); d = ImageDraw.Draw(im)
    d.rectangle((0, 0, W - 1, H - 1), outline=(40, 40, 40), width=4)
    centered(d, 12, "EVAKUATSIYA REJASI  ·  1-QAVAT VA PODVAL", fit(d, "EVAKUATSIYA REJASI  ·  1-QAVAT VA PODVAL", SANS, 40, W * 0.9), (25, 25, 25), W)
    items = [((200, 30, 25), "saqlagichlar"), ((40, 70, 170), "shchit (podval)"), ((230, 190, 30), "siz shu yerdasiz"), ((40, 150, 70), "kalitlar")]
    f = F(SANS, 30)
    while True:
        tot = sum(60 + d.textbbox((0, 0), t, font=f)[2] for _, t in items)
        if tot < W - 60 or f.size <= 14: break
        f = F(SANS, f.size - 2)
    x = (W - tot) / 2 + 10
    for col, txt in items:
        d.ellipse((x, 85, x + 34, 119), fill=col, outline=(20, 20, 20), width=3)
        d.text((x + 46, 86), txt, font=f, fill=(25, 25, 25))
        x += 60 + d.textbbox((0, 0), txt, font=f)[2]
    im.save(os.path.join(OUT, name))

def plate(name, lines, size, bg, ink, font=SERIF, border=None, seed=1, rust=0.0):
    W, H = size
    im = Image.new("RGB", (W, H), bg); d = ImageDraw.Draw(im)
    if border: d.rectangle((10, 10, W - 11, H - 11), outline=border, width=8)
    fonts = [fit(d, txt, font, s, W * 0.84) for txt, s in lines]
    hs = [d.textbbox((0, 0), txt, font=f)[3] - d.textbbox((0, 0), txt, font=f)[1] for (txt, _), f in zip(lines, fonts)]
    gap = 0.3 * min(hs); y = (H - sum(hs) - gap * (len(hs) - 1)) / 2
    for (txt, _), f, h in zip(lines, fonts, hs):
        centered(d, y, txt, f, ink, W); y += h + gap
    rnd = random.Random(seed)
    px = im.load()
    for _ in range(int(W * H * 0.02)):   # grime and rust specks
        x, yy = rnd.randrange(W), rnd.randrange(H)
        r, g, b = px[x, yy]; k = rnd.random() * (0.3 + rust)
        px[x, yy] = (int(r * (1 - k) + 90 * k), int(g * (1 - k) + 55 * k), int(b * (1 - k) + 30 * k))
    im = im.filter(ImageFilter.GaussianBlur(0.6))
    im.save(os.path.join(OUT, name))

def marker(name, text, size, seed):
    W, H = size
    im = Image.new("RGB", (W, H), (205, 196, 160)); d = ImageDraw.Draw(im)   # masking tape
    rnd = random.Random(seed)
    lines = text.split("\n"); s = int(H / (len(lines) + 0.6))
    y = (H - s * len(lines) * 1.05) / 2
    for ln in lines:
        b = d.textbbox((0, 0), ln, font=F(COND, s)); x = (W - (b[2] - b[0])) / 2
        for k, ch in enumerate(ln):   # wobbly hand lettering
            d.text((x, y + rnd.randint(-3, 3)), ch, font=F(COND, s), fill=(20, 22, 30))
            x += d.textbbox((0, 0), ch, font=F(COND, s))[2] + rnd.randint(-1, 2)
        y += s * 1.05
    im.save(os.path.join(OUT, name))

stencil("NB_Stencil_1.png", "1", "QAVAT", (196, 178, 132), 3)
stencil("NB_Stencil_m1.png", "-1", "PODVAL", (176, 44, 30), 4)
legend("NB_PlanLegend.png")
plate("NB_Plaque_gate.png", [("НИИ «ЗАРЯ»", 150)], (1024, 256), (34, 46, 40), (196, 182, 140), border=(150, 140, 100), seed=5, rust=0.5)
plate("NB_Plaque_gate2.png", [("ЮК ОРТИШ ЦЕХИ", 110)], (1024, 192), (34, 46, 40), (180, 168, 128), border=(140, 130, 95), seed=6, rust=0.5)
plate("NB_Plaque_corr.png", [("«ЗАРЯ» ИЛМИЙ-ТАДҚИҚОТ", 64), ("ИНСТИТУТИ", 64), ("ТОШКЕНТ · 1974", 54)], (1024, 400), (120, 92, 46), (40, 28, 12), border=(80, 60, 28), seed=7)
marker("NB_Label_koz.png", "KO'Z\nUNIT-7", (512, 320), 8)
marker("NB_Label_quvvat.png", "QUVVAT", (512, 160), 9)
print("signs written to", OUT)
