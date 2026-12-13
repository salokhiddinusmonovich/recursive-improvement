# Soviet-style CCTV monitor: steel case with hammer-tone paint, black bezel, curved CRT face (separate mesh, UV 0-1,
# named CCTVScreen so the game puts the camera feed on it), knob row, vents, tapered rear, cable.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
OUT = sys.argv[-1]; TEX = os.path.join(OUT, "Textures"); os.makedirs(TEX, exist_ok=True)
sc = reset()
mCase = mat("M_CRTCase", (0.42, 0.41, 0.37), 0.6)
mBez = mat("M_CRTBezel", (0.05, 0.05, 0.05), 0.5)
mScr = mat("M_CRTScreen", (0.02, 0.02, 0.02), 0.2)
W, H, D = 0.44, 0.38, 0.30           # front case; rear tube housing extends further back
parts = []
# case shell: front box + tapered rear (front at +Y)
parts.append(box("case", (0, 0, H / 2), (W, D, H), mCase, 0.012, 3))
bm = bmesh.new()
f0 = [(-0.17, -D / 2, 0.04), (0.17, -D / 2, 0.04), (0.17, -D / 2, 0.34), (-0.17, -D / 2, 0.34)]
f1 = [(-0.09, -D / 2 - 0.16, 0.10), (0.09, -D / 2 - 0.16, 0.10), (0.09, -D / 2 - 0.16, 0.28), (-0.09, -D / 2 - 0.16, 0.28)]
v0 = [bm.verts.new(p) for p in f0]; v1 = [bm.verts.new(p) for p in f1]
for i in range(4):
    bm.faces.new([v0[i], v0[(i + 1) % 4], v1[(i + 1) % 4], v1[i]])
bm.faces.new(v1[::-1])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])   # the taper read hollow from behind (inward faces)
rear = mesh_obj("rear", bm); rear.data.materials.append(mCase); add_bevel(rear, 0.006, 2)
parts.append(rear)
# vents: grooves on the sides and top-rear
for s in (-1, 1):
    for k in range(9):
        parts.append(box(f"vent{s}{k}", (s * (W / 2 + 0.001), -0.06 + k * 0.016, 0.27), (0.004, 0.007, 0.07), mBez, 0.0))
for k in range(10):
    parts.append(box(f"tvent{k}", (-0.12 + k * 0.026, -0.08, H + 0.001), (0.012, 0.11, 0.004), mBez, 0.0))
# feet
for sx in (-1, 1):
    for sy in (-1, 1):
        parts.append(box(f"foot{sx}{sy}", (sx * 0.17, sy * 0.1, 0.006), (0.04, 0.03, 0.012), mBez, 0.003))
case = join(parts, "CRTCase")
bz = []
# bezel frame on the front (deep black plastic) with a recessed opening for the tube
BW, BH = 0.36, 0.28
cz = 0.215
bz.append(box("bzT", (0, D / 2 + 0.01, cz + BH / 2 + 0.025), (W - 0.01, 0.025, 0.05), mBez, 0.006))
bz.append(box("bzB", (0, D / 2 + 0.01, 0.045), (W - 0.01, 0.025, 0.09), mBez, 0.006))
bz.append(box("bzL", (-(BW / 2 + 0.02), D / 2 + 0.01, cz), (0.04 + (W - 0.01 - BW - 0.08) / 2 * 2, 0.025, BH), mBez, 0.006))
bz.append(box("bzR", ((BW / 2 + 0.02), D / 2 + 0.01, cz), (0.04 + (W - 0.01 - BW - 0.08) / 2 * 2, 0.025, BH), mBez, 0.006))
# knobs and a power button on the lower strip
for k, x in enumerate((-0.15, -0.11, -0.07, 0.10, 0.14)):
    bz.append(cyl(f"knob{k}", (x, D / 2 + 0.02, 0.05), (x, D / 2 + 0.04, 0.05), 0.011, mCase if k < 3 else mBez, 14))
bz.append(box("pwr", (0.03, D / 2 + 0.025, 0.05), (0.03, 0.012, 0.018), mCase, 0.002))
bz.append(box("plate", (-0.03, D / 2 + 0.0235, 0.05), (0.05, 0.002, 0.016), mCase, 0.0))
# cable out of the back, drooping to the shelf
pts = [Vector((0.05, -D / 2 - 0.15, 0.16)), Vector((0.06, -D / 2 - 0.22, 0.12)), Vector((0.05, -D / 2 - 0.27, 0.03)), Vector((0.0, -D / 2 - 0.30, 0.008))]
cd = bpy.data.curves.new("cable", 'CURVE'); cd.dimensions = '3D'; cd.bevel_depth = 0.004; cd.bevel_resolution = 2
sp = cd.splines.new('BEZIER'); sp.bezier_points.add(len(pts) - 1)
for bp, p in zip(sp.bezier_points, pts): bp.co = p; bp.handle_left_type = bp.handle_right_type = 'AUTO'
co = bpy.data.objects.new("cable", cd); sc.collection.objects.link(co)
with bpy.context.temp_override(object=co, active_object=co, selected_objects=[co], selected_editable_objects=[co]):
    bpy.ops.object.convert(target='MESH')
co = bpy.data.objects["cable"]; co.data.materials.append(mBez)
bz.append(co)
bezel = join(bz, "CRTBezel")
# curved screen: grid bulging forward, UV 0-1
nx, ny = 24, 18
bm = bmesh.new(); uvl = bm.loops.layers.uv.new()
vs = [[None] * (nx + 1) for _ in range(ny + 1)]
for j in range(ny + 1):
    for i in range(nx + 1):
        u, v = i / nx, j / ny
        x, z = (u - 0.5) * BW, cz + (v - 0.5) * BH
        r2 = ((u - 0.5) * 2) ** 2 + ((v - 0.5) * 2) ** 2
        vs[j][i] = bm.verts.new((x, D / 2 + 0.004 + 0.018 * (1 - r2 * 0.5), z))
for j in range(ny):
    for i in range(nx):
        f = bm.faces.new([vs[j][i], vs[j][i + 1], vs[j + 1][i + 1], vs[j + 1][i]])
        for l, (a, b) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))): l[uvl].uv = (a / nx, b / ny)
scr = mesh_obj("CCTVScreen", bm); scr.data.materials.append(mScr); smooth(scr)
def one_mat(o):
    for p in o.data.polygons: p.material_index = 0
    while len(o.data.materials) > 1: o.data.materials.pop(index=len(o.data.materials) - 1)
one_mat(case); one_mat(bezel)
uv_unwrap(case, 0.006, 60); uv_unwrap(bezel, 0.008, 60)
print("crt tris", tris(case), tris(bezel), tris(scr))

def wear(o, stem, base, rough, rng_seed, chips_col, hammer=False):
    ao = bake_ao(o, 1024, 48, 0.04)
    pos, nrm = bake_pos(o, 1024)
    n1 = tri_noise(pos, 11.0, rng_seed); n2 = tri_noise(pos, 37.0, rng_seed + 1); n3 = tri_noise(pos, 140.0, rng_seed + 2)
    top = np.clip(nrm[..., 2], 0, 1)
    scratches = np.clip((np.abs(tri_noise(pos * np.array([1, 1, 6]), 30.0, rng_seed + 3) - 0.5) < 0.006) * 1.0, 0, 1)
    chips = np.clip((n1 - 0.72) * 10, 0, 1) * np.clip((n2 - 0.45) * 5, 0, 1)
    col = np.array(base) * (0.92 + 0.12 * n2[..., None])
    if hammer: col *= (0.9 + 0.2 * n3[..., None])
    col = col * (1 - chips[..., None]) + np.array(chips_col) * chips[..., None]
    col = col * (1 - scratches[..., None] * 0.3) + 0.55 * scratches[..., None] * 0.3
    dirt = np.clip((1 - ao) * 1.7, 0, 1)[..., None]
    col = col * (1 - dirt * 0.6)
    col = col * (1 - top[..., None] * 0.3) + np.array([0.33, 0.32, 0.30]) * top[..., None] * 0.3   # dust on top
    h = (n3 * 0.6 if hammer else n3 * 0.2) - chips * 0.4 - scratches * 0.3
    save_png(f"{TEX}/T_{stem}_BaseColor.png", np.clip(col, 0, 1))
    save_png(f"{TEX}/T_{stem}_Normal.png", height_to_normal(h, 4.0))
    sm = np.clip(1 - rough - top * 0.2 - dirt[..., 0] * 0.2 + scratches * 0.2, 0, 1)
    save_png(f"{TEX}/T_{stem}_MS.png", np.stack([chips * 0.8, chips * 0, chips * 0, sm], -1))

wear(case, "CRTCase", (0.40, 0.39, 0.35), 0.55, 41, (0.5, 0.5, 0.5), True)
wear(bezel, "CRTBezel", (0.045, 0.045, 0.045), 0.5, 51, (0.18, 0.18, 0.18))
export_fbx(f"{OUT}/CRTMonitor.fbx", [case, bezel, scr])
print("done")
