# Bakes every institute sign into a texture: worn paper posters (Uzbek Cyrillic for the Soviet-era ones,
# Latin Uzbek for the 2040s notes) and enamel door plates. Fonts: DejaVu (Bitstream Vera licence, free incl. commercial).
import math, random, sys, os
from PIL import Image, ImageDraw, ImageFont, ImageFilter
OUT = sys.argv[1]
SERIF = "/usr/share/fonts/truetype/dejavu/DejaVuSerif-Bold.ttf"
MONO = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono-Bold.ttf"
SANS = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
for f in (SERIF, MONO, SANS):
    if not os.path.exists(f): sys.exit("missing font " + f)

POSTERS = [  # name, header, body, ink (r,g,b), latin?
    ("tb",   "ТЕХНИКА ХАВФСИЗЛИГИ", "ҚОИДАЛАРГА\nРИОЯ ҚИЛИШ —\nҚОНУН!", (120, 18, 12)),
    ("dept", "«ЗАРЯ» ИЛМИЙ-ТАДҚИҚОТ ИНСТИТУТИ", "КИБЕРНЕТИКА\nБЎЛИМИ", (30, 40, 90)),
    ("smoke","ЁНҒИН ХАВФСИЗЛИГИ", "ЧЕКИШ\nМАН\nЭТИЛАДИ", (130, 20, 14)),
    ("pass", "КИРИШ ТАРТИБИ", "ЧИҚИШ ФАҚАТ\nРУХСАТНОМА\nБИЛАН", (35, 35, 35)),
    ("plan", "1979 — 1984", "БЕШ ЙИЛЛИК\nРЕЖАНИ\nБАЖАРАМИЗ!", (140, 22, 16)),
    ("volt", "ДИҚҚАТ!", "ЮҚОРИ\nКУЧЛАНИШ\nЭҲТИЁТ БЎЛИНГ", (20, 20, 20)),
    ("keep", "ОБЪЕКТ РЕЖИМИ", "БЕГОНАЛАРГА\nКИРИШ\nТАҚИҚЛАНАДИ", (110, 20, 14)),
    ("save", "ТЕЖАМКОРЛИК", "ЭЛЕКТР\nЭНЕРГИЯСИНИ\nТЕЖАНГ!", (25, 60, 40)),
    ("night","TUNGI SMENA — 2041", "22:00 dan keyin\nbinoda yolg'iz\nqolmang.\nUNIT-7 sinovda.", (40, 40, 40)),
    ("route","YO'NALISH", "ARXIV — 2-qavat\nSERVER ZALI — sharq\nPODVAL — zinapoya", (30, 40, 80)),
]

def paper(w, h, seed, tint=(222, 208, 172)):
    rnd = random.Random(seed)
    im = Image.new("RGB", (w, h), tint)
    px = im.load()
    for y in range(h):
        for x in range(w):
            n = rnd.randint(-9, 9)
            # yellow-brown edges (old paper), a few water stains
            ex = min(x, w - 1 - x, y, h - 1 - y) / (0.12 * min(w, h))
            age = max(0.0, 1.0 - ex) * 38
            r, g, b = px[x, y]
            px[x, y] = (int(r + n - age * 0.6), int(g + n - age * 0.9), int(b + n - age * 1.4))
    d = ImageDraw.Draw(im, "RGBA")
    for _ in range(3):
        cx, cy, rr = rnd.randint(0, w), rnd.randint(0, h), rnd.randint(30, 110)
        d.ellipse((cx - rr, cy - rr, cx + rr, cy + rr), outline=(150, 120, 70, 60), width=3)
        d.ellipse((cx - rr + 4, cy - rr + 4, cx + rr - 4, cy + rr - 4), fill=(170, 140, 90, 18))
    # fold creases: one horizontal, one vertical, light + shadow line
    for (a, b, c, e) in [(0, h * rnd.uniform(0.45, 0.55), w, h * rnd.uniform(0.45, 0.55)), (w * rnd.uniform(0.46, 0.54), 0, w * rnd.uniform(0.46, 0.54), h)]:
        d.line((a, b, c, e), fill=(255, 250, 235, 70), width=2)
        d.line((a + 2, b + 2, c + 2, e + 2), fill=(90, 70, 40, 60), width=2)
    return im

def fit(draw, text, font_path, max_w, max_h, start):
    s = start
    while s > 8:
        f = ImageFont.truetype(font_path, s)
        bb = draw.multiline_textbbox((0, 0), text, font=f, spacing=int(s * 0.25), align="center")
        if bb[2] - bb[0] <= max_w and bb[3] - bb[1] <= max_h: return f, bb
        s -= 2
    return ImageFont.truetype(font_path, 8), (0, 0, 10, 10)

def stamp(im, cx, cy, r, ink, seed):
    rnd = random.Random(seed)
    layer = Image.new("RGBA", im.size, (0, 0, 0, 0)); d = ImageDraw.Draw(layer)
    col = ink + (150,)
    d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=col, width=4)
    d.ellipse((cx - r + 10, cy - r + 10, cx + r - 10, cy + r - 10), outline=col, width=2)
    f = ImageFont.truetype(SANS, int(r * 0.22))
    txt = "«ЗАРЯ» ИТИ • ТОШКЕНТ • "
    for i, ch in enumerate(txt):
        a = -math.pi / 2 + i * 2 * math.pi / len(txt)
        x, y = cx + math.cos(a) * (r - 22), cy + math.sin(a) * (r - 22)
        t = Image.new("RGBA", (40, 40), (0, 0, 0, 0)); ImageDraw.Draw(t).text((20, 20), ch, font=f, fill=col, anchor="mm")
        t = t.rotate(-math.degrees(a) - 90, resample=Image.BICUBIC)
        layer.alpha_composite(t, (int(x - 20), int(y - 20)))
    d.text((cx, cy), "№ 7", font=ImageFont.truetype(SANS, int(r * 0.35)), fill=col, anchor="mm")
    # patchy ink
    mask = Image.new("L", im.size, 0); md = ImageDraw.Draw(mask)
    for _ in range(900):
        x, y = cx + rnd.randint(-r, r), cy + rnd.randint(-r, r); md.ellipse((x - 5, y - 5, x + 5, y + 5), fill=rnd.randint(120, 255))
    layer.putalpha(Image.composite(layer.getchannel("A"), Image.new("L", im.size, 0), mask.filter(ImageFilter.GaussianBlur(2))))
    layer = layer.rotate(rnd.uniform(-18, 18), center=(cx, cy), resample=Image.BICUBIC)
    im.alpha_composite(layer)

def tape(im, x, y, ang):
    t = Image.new("RGBA", (110, 34), (232, 226, 200, 150))
    ImageDraw.Draw(t).rectangle((0, 0, 109, 33), outline=(200, 190, 160, 120))
    t = t.rotate(ang, expand=True, resample=Image.BICUBIC)
    im.alpha_composite(t, (int(x - t.width / 2), int(y - t.height / 2)))

def poster(name, header, body, ink, seed):
    W, H = 512, 704
    im = paper(W, H, seed).convert("RGBA")
    d = ImageDraw.Draw(im)
    m = int(W * 0.10)
    d.rectangle((m - 14, m - 14, W - m + 14, H - m + 14), outline=ink + (230,), width=5)
    d.rectangle((m - 6, m - 6, W - m + 6, H - m + 6), outline=ink + (200,), width=2)
    fh, bb = fit(d, header, MONO, W - 2 * m - 20, 60, 34)
    d.rectangle((m, m, W - m, m + 70), fill=ink + (235,))
    d.multiline_text((W / 2, m + 35), header, font=fh, fill=(236, 226, 196), anchor="mm", align="center")
    fb, bb = fit(d, body, SERIF, W - 2 * m - 20, H - 2 * m - 230, 90)
    d.multiline_text((W / 2, m + 70 + (H - 2 * m - 70 - 120) / 2), body, font=fb, fill=ink + (245,), anchor="mm", align="center", spacing=int(fb.size * 0.25))
    stamp(im, W - m - 70, H - m - 70, 62, (90, 40, 120) if name not in ("night", "route") else (40, 70, 140), seed)
    d.line((m + 10, H - m - 40, m + 170, H - m - 40), fill=(40, 40, 40, 200), width=2)
    d.text((m + 10, H - m - 34), "Imzo / Имзо", font=ImageFont.truetype(SANS, 14), fill=(60, 60, 60, 200))
    tape(im, 70, 26, 12); tape(im, W - 70, 26, -9)
    # slight print wear: speckle the ink away a little
    rnd = random.Random(seed + 9); px = im.load()
    for _ in range(6000):
        x, y = rnd.randrange(W), rnd.randrange(H); r, g, b, a = px[x, y]
        if r + g + b < 360: px[x, y] = (min(255, r + 70), min(255, g + 65), min(255, b + 50), a)
    im.convert("RGB").save(os.path.join(OUT, f"NB_Sign_{name}.png"))

def plate(no, seed):
    W, H = 256, 140
    im = Image.new("RGBA", (W, H), (226, 222, 205, 255)); d = ImageDraw.Draw(im)
    d.rounded_rectangle((4, 4, W - 5, H - 5), 14, outline=(28, 40, 82), width=8)
    f, bb = fit(d, no, SANS, W - 50, H - 50, 84)
    d.text((W / 2, H / 2), no, font=f, fill=(28, 40, 82), anchor="mm")
    rnd = random.Random(seed)
    for _ in range(14):  # chipped enamel
        x, y, r = rnd.randrange(W), rnd.randrange(H), rnd.randint(2, 7)
        d.ellipse((x - r, y - r, x + r, y + r), fill=(52, 48, 44, 255))
    for (x, y) in [(18, H / 2), (W - 18, H / 2)]:
        d.ellipse((x - 6, y - 6, x + 6, y + 6), fill=(120, 118, 110, 255), outline=(60, 60, 60, 255))
    im.convert("RGB").save(os.path.join(OUT, f"NB_Plate_{no.replace('-', '_')}.png"))

for i, (n, h, b, ink) in enumerate(POSTERS): poster(n, h, b, ink, 100 + i)
for k in range(101, 161): plate(str(k), k)
for k in range(101, 141): plate("П-" + str(k), k + 500)
print("signs ok", len(POSTERS), "posters, 100 plates")
