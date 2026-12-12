"""Compare our start shot with film frames: 4x3 grid luminance, black/white levels, lit-wall colour balance.
usage: light_compare.py ours.jpg out_prefix   (film frames come from the scratch reference sheet)"""
import sys
import numpy as np
from PIL import Image, ImageDraw
REF = "/tmp/claude-1000/s/311569513167/scratchpad/ref/sheet1_005-090s.jpg"
# film tiles in the 1280x581 contact sheet: (name, box)
TILES = [("5s", (0, 0, 515, 290)), ("30s", (517, 0, 1032, 290)), ("60s", (0, 292, 515, 581))]
W, H = 768, 432

def lum(a): return 0.2126 * a[..., 0] + 0.7152 * a[..., 1] + 0.0722 * a[..., 2]

def stats(img):
    a = np.asarray(img.convert("RGB").resize((W, H)), dtype=np.float32)
    L = lum(a)
    grid = np.array([[L[r * H // 3:(r + 1) * H // 3, c * W // 4:(c + 1) * W // 4].mean() for c in range(4)] for r in range(3)])
    wall = a[:H // 2, :W // 3].reshape(-1, 3)
    wall = wall[lum(wall) > np.percentile(lum(wall), 50)]
    return dict(a=a, grid=grid, p5=np.percentile(L, 5), p95=np.percentile(L, 95), mean=L.mean(), wall=wall.mean(0))

ours = Image.open(sys.argv[1]); out = sys.argv[2]
sheet = Image.open(REF)
o = stats(ours)
lines = [f"ours: mean {o['mean']:.0f} p5 {o['p5']:.0f} p95 {o['p95']:.0f} wall RGB {o['wall'].round().astype(int).tolist()}",
         "ours grid:\n" + "\n".join(" ".join(f"{v:5.0f}" for v in row) for row in o["grid"])]
canvas = Image.new("RGB", (W * 2, H * len(TILES)))
for i, (name, box) in enumerate(TILES):
    f = sheet.crop(box); fs = stats(f)
    diff = (o["grid"] - fs["grid"]) / np.maximum(fs["grid"], 8) * 100
    lines.append(f"film {name}: mean {fs['mean']:.0f} p5 {fs['p5']:.0f} p95 {fs['p95']:.0f} wall RGB {fs['wall'].round().astype(int).tolist()}")
    lines.append(f"film {name} grid:\n" + "\n".join(" ".join(f"{v:5.0f}" for v in row) for row in fs["grid"]))
    lines.append(f"diff % vs {name}:\n" + "\n".join(" ".join(f"{v:+5.0f}" for v in row) for row in diff))
    canvas.paste(ours.convert("RGB").resize((W, H)), (0, i * H)); canvas.paste(f.convert("RGB").resize((W, H)), (W, i * H))
    d = ImageDraw.Draw(canvas)
    for r in range(3):
        for c in range(4):
            x, y = c * W // 4, i * H + r * H // 3
            col = (90, 255, 90) if abs(diff[r, c]) <= 10 else (255, 80, 60)
            d.rectangle([x, y, x + W // 4 - 1, y + H // 3 - 1], outline=col)
            d.text((x + 6, y + 6), f"{diff[r, c]:+.0f}%", fill=col)
    d.text((W + 8, i * H + 8), "film " + name, fill=(255, 255, 0))
canvas.save(out + ".jpg", quality=88)
open(out + ".txt", "w").write("\n".join(lines) + "\n")
print("\n".join(lines))
