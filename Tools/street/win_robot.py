"""Lit window with a ZARYA-UY standing inside, facing out (head + shoulders), for the CCTV epilogue.
Writes Assets/NightBuild/Street/Tex/win_robot.png. Usage: python3 win_robot.py <out.png>"""
import sys, math, random
from PIL import Image, ImageDraw, ImageFilter

W, H = 384, 432
img = Image.new("RGB", (W, H))
px = img.load()
random.seed(7)
for y in range(H):
    for x in range(W):
        v = y / H
        # warm-grey room: a ceiling lamp glow near the top, falling off to a dim floor
        lamp = math.exp(-(((x - W * 0.55) / (W * 0.55)) ** 2 + ((y - H * 0.05) / (H * 0.5)) ** 2))
        k = 0.28 + 0.55 * lamp - 0.12 * v
        n = random.uniform(-0.015, 0.015)
        px[x, y] = tuple(int(255 * max(0, min(1, (k + n) * c))) for c in (1.0, 0.9, 0.76))
d = ImageDraw.Draw(img)
# a curtain edge on the left, a back-wall doorway
d.rectangle([0, 0, 46, H], fill=(70, 58, 46)); d.rectangle([250, 120, 330, H], fill=(52, 46, 40))
# the robot: shoulders, a slightly too-long neck, a narrow elongated head, one faint slit
cx, sil = 170, (12, 11, 10)
d.ellipse([cx - 120, 300, cx + 120, 520], fill=sil)                      # shoulders / chest
d.polygon([(cx - 92, 330), (cx + 92, 330), (cx + 120, H), (cx - 120, H)], fill=sil)
d.rectangle([cx - 15, 200, cx + 15, 330], fill=sil)                       # neck
for dx in (-22, 22): d.line([(cx + dx, 240), (cx + dx * 0.4, 330)], fill=sil, width=5)  # cable bundles
d.ellipse([cx - 40, 92, cx + 40, 232], fill=sil)                          # head (narrow, tall)
d.rectangle([cx - 24, 158, cx + 24, 162], fill=(150, 156, 160))           # sensor slit, faint cold
img = img.filter(ImageFilter.GaussianBlur(1.2))
d = ImageDraw.Draw(img)
# window frame: Soviet double casement, a transom
fr = (20, 18, 16)
d.rectangle([0, 0, W - 1, H - 1], outline=fr, width=10)
d.rectangle([W - 70, 70, W - 62, H], fill=fr)   # the casement edge, clear of the figure
d.rectangle([0, 62, W, 70], fill=fr)
img.save(sys.argv[1])
