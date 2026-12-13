"""compare_views_v4.jpg: each of our views next to the matching film tile, with the spec numbers measured on both."""
import sys, os
sys.path.insert(0, os.path.dirname(__file__))
from spec_stats import stats
from PIL import Image, ImageDraw
REF, LOOK, OUT = sys.argv[1], sys.argv[2], sys.argv[3]
sheet = Image.open(os.path.join(REF, 'film_sheet_every10s_0-240.jpg')).convert('RGB')
def tile(sec):
    i = sec // 10; c, r = i % 6, i // 6
    x0, y0 = round(c * 1280 / 6), r * 120
    return sheet.crop((x0 + 2, y0 + 14, x0 + 211, y0 + 118))   # skip the time label
TARGET = {'A': 'mean 69-79 p5 7-10 med 32-54 p95 189-213', 'B': 'mean 21-26 p5 6-7 med 11-16 p95 52-95',
          'C': 'mean 60-120', 'D': 'mean ~13 p5 ~8'}
pairs = [(5, 'v_desk', 'A'), (55, 'v_robot', 'A'), (15, 'v_back', 'B'), (205, 'v_south', 'B'),
         (155, 'v_west', 'B'), (25, 'v_door', 'B'), (135, 'v_deskclose', 'C'), (85, 'v_floor', 'C'),
         (225, 'v_east', 'D'), (165, 'v_bench', 'B')]
W, H = 560, 315
out = Image.new('RGB', (W * 2, (H + 46) * len(pairs)), (18, 18, 18)); d = ImageDraw.Draw(out)
for k, (sec, v, typ) in enumerate(pairs):
    y = k * (H + 46)
    f = tile(sec); fs = stats_img = None
    f.save('/tmp/_t.jpg'); fs = stats('/tmp/_t.jpg')
    out.paste(f.resize((W, H)), (0, y)); out.paste(Image.open(os.path.join(LOOK, v + '.jpg')).convert('RGB').resize((W, H)), (W, y))
    vs = stats(os.path.join(LOOK, v + '.jpg'))
    fmt = lambda s: f"mean {s['mean']:.0f}  p5 {s['p5']:.0f}  med {s['med']:.0f}  p95 {s['p95']:.0f}  L/R {s['left']:.0f}/{s['right']:.0f}  R-B {s['rb']:+.0f}"
    d.text((6, y + 4), f"FILM {sec}s", fill='yellow'); d.text((W + 6, y + 4), f"OURS {v}", fill='yellow')
    d.text((6, y + H + 4), 'film: ' + fmt(fs), fill='white'); d.text((W + 6, y + H + 4), 'ours: ' + fmt(vs), fill='white')
    d.text((6, y + H + 22), f"type {typ} target: {TARGET[typ]}", fill=(150, 220, 150))
out.save(OUT, quality=88)
print(OUT)
