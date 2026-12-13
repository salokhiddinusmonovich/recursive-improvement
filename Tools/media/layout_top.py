"""Draw the room's floor plan (layout_top.jpg) from the NBPLAN lines the scene builder logs."""
import sys, re
from PIL import Image, ImageDraw
log, out = sys.argv[1], sys.argv[2]
items = {}
for line in open(log, errors='ignore'):
    m = re.match(r'NBPLAN (\S+) (\S+) (\S+) (\S+) (\S+)', line)
    if m: items[m.group(1)] = tuple(map(float, m.groups()[1:]))
rx0, rz0, rx1, rz1 = items.pop('Room')
S, M = 140, 60
W, H = int((rx1 - rx0) * S) + 2 * M, int((rz1 - rz0) * S) + 2 * M
im = Image.new('RGB', (W, H), (24, 24, 24)); d = ImageDraw.Draw(im)
P = lambda x, z: (M + (x - rx0) * S, M + (rz1 - z) * S)   # north (+z, the note wall) at the top
d.rectangle([P(rx0, rz1), P(rx1, rz0)], outline=(200, 200, 200), width=3)
col = {'Desk': (190, 140, 80), 'RobotChair': (230, 230, 230), 'DeskLamp': (255, 240, 150), 'Workbench': (160, 110, 60),
       'Pegboard': (240, 240, 240), 'FoldingTable': (220, 220, 220), 'Start': (90, 200, 255)}
for n, (x0, z0, x1, z1) in items.items():
    c = col.get(n, (110, 110, 120) if 'Shel' in n else (230, 120, 200) if 'Notes' in n else (150, 150, 150))
    d.rectangle([P(x0, z1), P(x1, z0)], outline=c, width=2)
    tx, ty = P(x0, z1); d.text((tx + 3, ty + 3), n, fill=c)
d.text((M, 12), 'TOP VIEW  (north = note wall, at the top; 1 grid = 1 m)', fill='white')
for gx in range(int(rx0), int(rx1) + 1):
    d.line([P(gx, rz0), P(gx, rz1)], fill=(45, 45, 45))
for gz in range(int(rz0), int(rz1) + 1):
    d.line([P(rx0, gz), P(rx1, gz)], fill=(45, 45, 45))
im.save(out, quality=90); print(out, len(items), 'items')
