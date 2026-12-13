# Server hall cables, authored in Unity world coordinates of the institute (converted on the fly):
# bundles lying in the 4 ceiling trays with drops into the racks, feed cables from rack row 3 sagging to the floor,
# and UNIT-7's nest in the NE corner (x 68..72, z 1..5): piled loops around the glowing core at (70.2, 0.4, 3.2),
# plus cables hanging from ceiling hooks into it. Nothing pierces a wall, the floor or the ceiling.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
OUT = sys.argv[-1]; TEX = os.path.join(OUT, "Textures"); os.makedirs(TEX, exist_ok=True)
R = random.Random(4242)
sc = reset()
mats = {k: mat(f"M_Cable{k}", c, 0.55) for k, c in (("Black", (0.02, 0.02, 0.02)), ("Grey", (0.16, 0.17, 0.17)), ("Red", (0.25, 0.04, 0.03)), ("Blue", (0.04, 0.07, 0.16)))}
def U(x, y, z): return Vector((-x, -z, y))      # Unity world -> Blender
objs = {k: [] for k in mats}

def cable(pts_unity, r, kind, res=6):
    pts = [U(*p) for p in pts_unity]
    cd = bpy.data.curves.new("c", 'CURVE'); cd.dimensions = '3D'; cd.bevel_depth = r; cd.bevel_resolution = 1
    cd.resolution_u = res; cd.use_fill_caps = True
    sp = cd.splines.new('BEZIER'); sp.bezier_points.add(len(pts) - 1)
    for bp, p in zip(sp.bezier_points, pts): bp.co = p; bp.handle_left_type = bp.handle_right_type = 'AUTO'
    o = bpy.data.objects.new("c", cd); sc.collection.objects.link(o)
    o.data.materials.append(mats[kind])
    objs[kind].append(o)
    return o

def kind(): return R.choices(["Black", "Grey", "Red", "Blue"], [6, 3, 1, 1.5])[0]

def catenary(a, b, sag, n=7):
    a, b = Vector(a), Vector(b)
    return [tuple(a.lerp(b, t) - Vector((0, sag * 4 * t * (1 - t), 0))) for t in (i / (n - 1) for i in range(n))]

# ---- ceiling trays: x = row, y 4.2 (tray top 4.23), z -6.25 .. 2.25 ----
rows = [58.0, 61.5, 65.0, 68.5]
for ri, rx in enumerate(rows):
    for k in range(10):
        off = -0.15 + 0.3 * (k / 9); yy = 4.245 + (k % 3) * 0.022
        pts = [(rx + off + R.uniform(-0.01, 0.01), yy + R.uniform(0, 0.01), z) for z in np.linspace(-6.2, 2.2, 9)]
        cable(pts, R.uniform(0.008, 0.013), kind(), 1)
    # drops into the racks: from the tray edge, an S-bend down to the rack top (y 2.1), entering at its back edge
    n = 8 if ri == 3 else 12
    for j in range(0, n, 2):
        zc = -6.0 + 0.3 + 0.6 * j
        for s in range(R.randint(1, 3)):
            x0 = rx + R.uniform(-0.12, 0.12); z0 = zc + R.uniform(-0.15, 0.15)
            # heavy cable never falls plumb: it bows out from the tray lip and swings back into the rack top
            bx = R.choice([-1, 1]) * R.uniform(0.12, 0.32); bz = R.uniform(0.15, 0.45)
            cable([(x0, 4.24, z0 + 0.4), (x0, 4.19, z0 + 0.24), (x0 + bx * 0.45, 3.75, z0 + 0.12 + bz * 0.6),
                   (x0 + bx, 3.15, z0 + bz), (x0 + bx * 0.8, 2.6, z0 + bz * 0.7), (x0 + bx * 0.3, 2.25, z0 + 0.12), (x0, 2.12, z0)], 0.009, kind(), 6)

# ---- feed cables: from the tops of the last racks of row 3 (x 65, z -0.5..1.0) over to the nest, lying on the floor ----
for i in range(9):
    z0 = -0.6 + i * 0.2
    ex, ez = R.uniform(68.6, 69.4), R.uniform(1.8, 3.4)
    p = [(65.1, 2.12, z0), (65.6, 1.6, z0 + 0.1), (66.1, 0.35, z0 + 0.3), (66.6, 0.012 + 0.009, z0 + 0.6),
         (67.4, 0.021, (z0 + ez) / 2 + R.uniform(-0.2, 0.2)), (ex, 0.021 + 0.02 * (i % 3), ez)]
    cable(p, 0.012 if i % 3 else 0.016, kind(), 6)

# ---- the nest: loops piled on a mound around the core ----
CX, CZ = 70.2, 3.2
def mound(x, z):
    d = math.hypot(x - CX, z - CZ)
    return max(0.0, 0.55 * math.exp(-((d - 0.42) ** 2) / 0.18)) if d > 0.25 else 0.55 * (d / 0.25) ** 2
layer = 0
for i in range(110):
    r = R.uniform(0.3, 1.6); a0 = R.uniform(0, 2 * math.pi); span = R.uniform(1.2, 4.5); n = int(6 + span * 3)
    rad = R.uniform(0.007, 0.016)
    pts = []
    for k in range(n):
        a = a0 + span * k / (n - 1)
        rr = r + 0.25 * math.sin(a * 2.3 + i) + R.uniform(-0.05, 0.05)
        x, z = CX + math.cos(a) * rr, CZ + math.sin(a) * rr
        x = min(max(x, 68.15), 71.82); z = min(max(z, 1.15), 4.85)       # walls at x 72 and z 5 (faces 71.9 / 4.9)
        y = mound(x, z) + rad + 0.012 * (i // 10) + R.uniform(0, 0.01)
        pts.append((x, y, z))
    cable(pts, rad, kind(), 2)
# coils on the floor at the edge of the nest
for c in range(6):
    cx, cz = R.uniform(68.4, 69.4) if c % 2 else R.uniform(70.8, 71.5), R.uniform(1.4, 4.6)
    rr = R.uniform(0.18, 0.32); rad = 0.01
    pts = []
    for k in range(36):
        a = k / 36 * 3 * 2 * math.pi
        pts.append((cx + math.cos(a) * (rr - k * 0.002), rad + 0.004 + (k // 12) * rad * 2.1, cz + math.sin(a) * (rr - k * 0.002)))
    cable(pts, rad, kind(), 2)
# hanging from ceiling hooks (y 4.48) and the end of tray 4 down into the nest
hooks = [(68.6, 4.48, 2.2), (69.4, 4.48, 1.6), (70.8, 4.48, 2.0), (71.3, 4.48, 3.6), (69.8, 4.48, 4.4), (68.5, 4.24, 2.25), (68.6, 4.24, 2.2)]
for h in hooks:
    for k in range(R.randint(2, 4)):
        end = (CX + R.uniform(-0.5, 0.5), 0.0, CZ + R.uniform(-0.5, 0.5))
        end = (end[0], mound(end[0], end[2]) + 0.02, end[2])
        # draped, not plumb: out from the hook, a long belly that sags below the straight line, then over the pile
        sw = (R.uniform(-0.45, 0.45), R.uniform(-0.45, 0.45))
        mid0 = (h[0] + sw[0] * 0.4, h[1] - 0.35, h[2] + sw[1] * 0.4)
        mid1 = (h[0] + (end[0] - h[0]) * 0.25 + sw[0], h[1] - 1.5 - R.uniform(0, 0.5), h[2] + (end[2] - h[2]) * 0.25 + sw[1])
        mid2 = (h[0] + (end[0] - h[0]) * 0.6 + sw[0] * 0.6, 0.55 + R.uniform(0, 0.5), h[2] + (end[2] - h[2]) * 0.6 + sw[1] * 0.6)
        mid3 = (end[0] + (h[0] - end[0]) * 0.15, end[1] + 0.12, end[2] + (h[2] - end[2]) * 0.15)
        pts = [(h[0], h[1], h[2]), mid0, mid1, mid2, mid3, end]
        pts = [(min(max(x, 68.1), 71.85), y, min(max(z, 1.1), 4.85)) for (x, y, z) in pts]   # keep off the walls
        cable(pts, R.uniform(0.007, 0.012), kind(), 6)
    if h[1] > 4.4:   # the hook itself: a small bracket on the ceiling
        b = box("hook", tuple(U(h[0], 4.49, h[2])), (0.05, 0.05, 0.02), mats["Grey"]); objs["Grey"].append(b)

final = []
for k, lst in objs.items():
    for o in lst:
        if o.type == 'CURVE':
            with bpy.context.temp_override(object=o, active_object=o, selected_objects=[o], selected_editable_objects=[o]):
                bpy.ops.object.convert(target='MESH')
    lst2 = [o for o in bpy.context.scene.objects if o.type == 'MESH' and o.data.materials and o.data.materials[0] == mats[k]]
    if not lst2: continue
    j = join(lst2, f"Cables{k}")
    uv_unwrap(j, 0.002, 70)
    final.append(j); print(k, "tris", tris(j))
# one tiling rubber texture (dusty on top handled by colour only)
G = 512
n1 = vnoise((G, G), 16, 61, 4); n2 = vnoise((G, G), 64, 62, 2)
for k, base in (("Black", (0.035, 0.035, 0.035)), ("Grey", (0.2, 0.21, 0.21)), ("Red", (0.3, 0.06, 0.04)), ("Blue", (0.06, 0.09, 0.2))):
    col = np.array(base) * (0.85 + 0.3 * n1[..., None]) + 0.05 * (n2[..., None] > 0.7)
    save_png(f"{TEX}/T_Cable{k}_BaseColor.png", np.clip(col, 0, 1))
save_png(f"{TEX}/T_Cable_Normal.png", height_to_normal(n1 * 0.4 + n2 * 0.2, 3.0))
save_png(f"{TEX}/T_Cable_MS.png", np.stack([np.zeros_like(n1)] * 3 + [0.32 + 0.1 * n2], -1))
export_fbx(f"{OUT}/ServerCables.fbx", final)
print("done")
