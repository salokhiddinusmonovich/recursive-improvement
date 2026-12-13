# Soviet institute window (double wooden sashes, fortochka, painted sill, tin drip) + MS-140 cast-iron radiator.
# Usage: bpyenv/bin/python -I window.py OUTDIR
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *

OUT = sys.argv[-1]; TEX = os.path.join(OUT, "Textures"); os.makedirs(TEX, exist_ok=True)
RES = 1024

# =====================================================================================  WINDOW
sc = reset()
mPaint = mat("M_WinPaint", (0.75, 0.74, 0.68), 0.55)
mGlass = mat("M_WinGlass", (0.8, 0.85, 0.85), 0.05)
mMetal = mat("M_WinMetal", (0.45, 0.45, 0.43), 0.45, 1.0)

W, H = 1.5, 1.4            # opening
K = 0.06                   # box frame member
parts = []
# box frame (korobka) inside the opening, through the wall depth
parts += [box("kT", (0, 0, H - K / 2), (W, 0.17, K), mPaint, 0.004),
          box("kB", (0, 0, 0.035 + K / 2), (W, 0.17, K), mPaint, 0.004),
          box("kL", (-W / 2 + K / 2, 0, (0.035 + H) / 2), (K, 0.17, H - 0.035 - 2 * K + 0.002), mPaint, 0.004),
          box("kR", (W / 2 - K / 2, 0, (0.035 + H) / 2), (K, 0.17, H - 0.035 - 2 * K + 0.002), mPaint, 0.004)]
x0, x1, z0, z1 = -W / 2 + K, W / 2 - K, 0.035 + K, H - K
TR = 1.0                   # transom height
panes = []

def sash(tag, xa, xb, za, zb, yc, depth=0.045, m=0.05, glass_y=0.0, pane_name="Glass"):
    """rectangular sash: 4 members + a pane inside; returns members"""
    out = [box(tag + "t", ((xa + xb) / 2, yc, zb - m / 2), (xb - xa, depth, m), mPaint, 0.005),
           box(tag + "b", ((xa + xb) / 2, yc, za + m / 2), (xb - xa, depth, m * 1.25), mPaint, 0.005),
           box(tag + "l", (xa + m / 2, yc, (za + m * 1.25 + zb - m) / 2), (m, depth * 0.98, zb - za - m * 2.25 + 0.002), mPaint, 0.005),
           box(tag + "r", (xb - m / 2, yc, (za + m * 1.25 + zb - m) / 2), (m, depth * 0.98, zb - za - m * 2.25 + 0.002), mPaint, 0.005)]
    # glazing bead (putty line) slightly proud on the room side of the sash
    gx0, gx1, gz0, gz1 = xa + m, xb - m, za + m * 1.25, zb - m
    bm = bmesh.new()
    vs = [bm.verts.new((x, yc + glass_y, z)) for (x, z) in ((gx0, gz0), (gx1, gz0), (gx1, gz1), (gx0, gz1))]
    f = bm.faces.new(vs)
    uv = bm.loops.layers.uv.new()
    for l, (u, v) in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): l[uv].uv = (u, v)
    g = mesh_obj(pane_name, bm); g.data.materials.append(mGlass)
    panes.append(g)
    return out

for plane, yc in (("Out", -0.062), ("In", 0.052)):
    gy = 0.0
    # lower casements (two leaves meeting at the centre) and the upper pair (fortochka left, fixed right)
    parts += sash(plane + "LL", x0, 0.0, z0, TR - 0.02, yc, pane_name=f"Glass_{plane}_LL")
    parts += sash(plane + "LR", 0.0, x1, z0, TR - 0.02, yc, pane_name=f"Glass_{plane}_LR")
    parts += sash(plane + "UL", x0, 0.0, TR + 0.02, z1, yc, pane_name=f"Glass_{plane}_UL")
    parts += sash(plane + "UR", 0.0, x1, TR + 0.02, z1, yc, pane_name=f"Glass_{plane}_UR")
    # transom bar of the box frame between the two levels
    parts.append(box(plane + "Tr", (0, yc, TR), (x1 - x0, 0.05, 0.05), mPaint, 0.004))
    # astragal strip over the meeting stiles
    parts.append(box(plane + "Ast", (0, yc + (0.026 if plane == "In" else -0.026), (z0 + TR) / 2), (0.035, 0.008, TR - z0 - 0.04), mPaint, 0.002))
# room-side sill board, rounded nose, and a tin drip outside
parts.append(box("Sill", (0, 0.17, 0.015), (1.72, 0.29, 0.04), mPaint, 0.012, 3))
parts.append(box("SillNose", (0, 0.315, 0.0), (1.72, 0.012, 0.03), mPaint, 0.004))
hw = []
for side in (-1, 1):   # lever handles on the inner leaves, small latch on the fortochka
    hx = side * 0.045
    hw.append(box(f"HandleBase{side}", (hx, 0.082, 0.56), (0.022, 0.008, 0.07), mMetal, 0.002))
    hw.append(cyl(f"HandleLever{side}", (hx, 0.088, 0.585), (hx, 0.088, 0.50), 0.007, mMetal, 10))
for z in (0.25, 0.85):   # hinges on the outer stiles
    for side in (-1, 1):
        hw.append(cyl(f"Hinge{side}{z}", (side * (x1 - 0.004), 0.08, z), (side * (x1 - 0.004), 0.08, z + 0.07), 0.006, mMetal, 8))
hw.append(box("FortLatch", (-0.045, 0.082, TR + 0.12), (0.03, 0.01, 0.018), mMetal, 0.002))
# tin drip outside, sloped
bm = bmesh.new()
pts = [(-0.735, -0.085, 0.04), (0.735, -0.085, 0.04), (0.735, -0.2, 0.005), (-0.735, -0.2, 0.005)]   # inside the 1.5 m opening
f = bm.faces.new([bm.verts.new(p) for p in pts])
drip = mesh_obj("Drip", bm); drip.data.materials.append(mMetal)
sol = drip.modifiers.new("s", 'SOLIDIFY'); sol.thickness = 0.002
hw.append(drip)

frame = join(parts, "WindowFrame")
uv_unwrap(frame, 0.004, 66)
hardware = join(hw, "WindowHardware")
uv_unwrap(hardware, 0.01)
print("window tris", tris(frame), tris(hardware), "panes", len(panes))

# ---- textures for the paint: chipped old enamel over grey wood, grime in corners (AO), dust on top faces ----
ao = bake_ao(frame, RES, 64, 0.06)
from scipy.ndimage import gaussian_filter as _gf
ao = _gf(ao, 2.5)   # 64-sample AO bake is grainy; unblurred, the dirt term turned it into dark speckles
pos, nrm = bake_pos(frame, RES)
n1 = tri_noise(pos, 7.0, 11); n2 = tri_noise(pos, 23.0, 12); n3 = tri_noise(pos, 61.0, 13)
chips = np.clip((n1 - 0.70) * 7, 0, 1) * np.clip((n2 - 0.45) * 4, 0, 1)   # rare, larger flaked patches (no speckle)
chips = np.maximum(chips, np.clip((n3 - 0.78) * 15, 0, 1) * (nrm[..., 2] < -0.3) * 0)
crack = np.zeros_like(n1)   # the iso-line "craquelure" came out as single-texel dots (speckle): dropped
top = np.clip(nrm[..., 2], 0, 1)
paint = np.array([0.68, 0.67, 0.61]) * (0.93 + 0.08 * n3[..., None])     # dirty off-white enamel, smoke-greyed (not clean white)
paint = paint * (1 - 0.22 * np.clip(pos[..., 2:3] < 0.15, 0, 1))         # bottom rail dirtier
n4 = tri_noise(pos * np.array([1.0, 1.0, 0.12]), 19.0, 14)                # long vertical run-down streaks
streak = np.clip((n4 - 0.45) * 2.2, 0, 1)[..., None]
paint = paint * (1 - streak * 0.28)
wood = np.array([0.33, 0.31, 0.28]) * (0.85 + 0.3 * n2[..., None])      # weathered grey wood under the chips
col = paint * (1 - chips[..., None]) + wood * chips[..., None]
col *= (1 - crack[..., None] * 0.45)
dirt = np.clip((1 - ao) * 2.0, 0, 1)[..., None]
col = col * (1 - dirt * 0.45) + np.array([0.12, 0.115, 0.10]) * dirt * 0.25
col = col * (1 - top[..., None] * 0.25) + np.array([0.33, 0.31, 0.28]) * top[..., None] * 0.25   # grey dust on top faces
basecol = lin2srgb(col) if False else col   # baked values are treated as sRGB albedo
h = (1 - chips) * 0.6 + n3 * 0.15 - crack * 0.3
nm = height_to_normal(h * 1.0, 6.0)
smooth_ = 0.42 * (1 - chips) + 0.12 * chips - dirt[..., 0] * 0.15
alpha = np.ones_like(ao)
save_png(f"{TEX}/T_WinPaint_BaseColor.png", np.concatenate([np.clip(basecol, 0, 1), alpha[..., None]], -1)[..., :3])
save_png(f"{TEX}/T_WinPaint_Normal.png", nm)
save_png(f"{TEX}/T_WinPaint_MS.png", np.stack([np.zeros_like(ao), np.zeros_like(ao), np.zeros_like(ao), np.clip(smooth_, 0, 1)], -1))

# ---- glass grime: dust settles low, rain streaks, a handprint near the handle; and a cracked variant ----
G = 1024
yy, xx = np.mgrid[0:G, 0:G] / G
dust = vnoise((G, G), 6, 31, 5)
streak = vnoise((G, 48), 4, 32, 3)[:, (xx[0] * 47).astype(int)]
streak = np.clip((vnoise((G, G), 3, 33, 2) * 0.5 + 0.5) * np.abs(np.sin(xx * 61 + dust * 7)) ** 6, 0, 1)
edge = np.clip(1 - np.minimum.reduce([xx, 1 - xx, yy, 1 - yy]) * 14, 0, 1)
lines = vnoise((64, G), 3, 34, 3)[(yy * 63).astype(int), (xx * (G - 1)).astype(int)]
fine = vnoise((G, G), 40, 35, 2)
streak = np.clip((vnoise((8, G), 60, 36, 1)[(yy * 7).astype(int), (xx * (G - 1)).astype(int)] - 0.7) * 4, 0, 1) * np.clip(1.2 - yy, 0, 1)
a = 0.03 + 0.13 * (1 - yy) ** 3 + 0.05 * dust + 0.07 * fine * dust + 0.12 * edge + 0.06 * streak
a = np.clip(a, 0, 0.5)
rgb = np.stack([0.42 + 0.05 * dust, 0.40 + 0.04 * dust, 0.35 + 0.03 * dust], -1)
save_png(f"{TEX}/T_WinGlass_Grime.png", np.concatenate([rgb, a[..., None]], -1)[::-1])
# cracks: a few radial lines from an impact point, plus a ring
img = np.zeros((G, G), np.float32)
rng = np.random.default_rng(7)
cx, cy = 0.68, 0.38
for k in range(13):
    ang = rng.uniform(0, 2 * math.pi); L = rng.uniform(0.25, 0.8); x, y = cx, cy
    for s in range(400):
        ang += rng.normal(0, 0.05); x += math.cos(ang) * L / 400; y += math.sin(ang) * L / 400
        if not (0 < x < 1 and 0 < y < 1): break
        ix, iy = int(x * (G - 1)), int(y * (G - 1))
        img[max(0, iy - 1):iy + 2, max(0, ix - 1):ix + 2] = 1
for r in (0.05, 0.11):
    t = np.linspace(0, 2 * math.pi, 900)
    for tt in t:
        rr = r * (1 + 0.15 * math.sin(tt * 7))
        ix, iy = int((cx + math.cos(tt) * rr) * (G - 1)), int((cy + math.sin(tt) * rr) * (G - 1))
        if 0 <= ix < G and 0 <= iy < G: img[iy, ix] = 1
from scipy.ndimage import gaussian_filter
cr = np.clip(gaussian_filter(img, 0.8) * 2.2, 0, 1)
a2 = np.clip(a + cr * 0.75, 0, 1)
rgb2 = rgb * (1 - cr[..., None]) + np.array([0.85, 0.88, 0.9]) * cr[..., None]
save_png(f"{TEX}/T_WinGlass_Cracked.png", np.concatenate([rgb2, a2[..., None]], -1)[::-1])

export_fbx(f"{OUT}/SovietWindow.fbx", [frame, hardware] + panes)

# =====================================================================================  RADIATOR MS-140
sc = reset()
mRad = mat("M_RadPaint", (0.78, 0.77, 0.72), 0.5)
mPipe = mat("M_RadPipe", (0.6, 0.6, 0.57), 0.5)
N, P = 8, 0.108
pieces = []
xs = [(-(N - 1) / 2 + i) * P for i in range(N)]
YB = 0.11                                  # column centre-plane distance from the wall
for i, x in enumerate(xs):
    for yc in (YB - 0.035, YB + 0.035):
        c = cyl(f"col{i}{yc}", (x, yc, 0.11), (x, yc, 0.60), 0.03, mRad, 14)
        c.scale = (1.3, 1.0, 1.0)
        bpy.context.view_layer.objects.active = c
        pieces.append(c)
        for z in (0.11, 0.60):
            s = bpy.data.objects.new("cap", None)
            sp = cyl(f"cap{i}{yc}{z}", (x, yc, z - 0.012), (x, yc, z + 0.012), 0.03, mRad, 14); sp.scale = (1.3, 1, 1)
            pieces.append(sp)
    pieces.append(box(f"web{i}", (x, YB, 0.355), (0.012, 0.06, 0.46), mRad, 0.003))
    pieces.append(box(f"rib{i}", (x, YB, 0.355), (0.05, 0.012, 0.36), mRad, 0.003))
for z in (0.11, 0.60):   # hubs: continuous horizontal nipples through every section
    pieces.append(cyl(f"hub{z}", (xs[0] - 0.05, YB, z), (xs[-1] + 0.05, YB, z), 0.034, mRad, 16))
    for side in (-1, 1):  # end plugs with a square nut
        ex = (xs[-1] + 0.06) * side
        pieces.append(cyl(f"plug{z}{side}", (ex - side * 0.01, YB, z), (ex + side * 0.012, YB, z), 0.026, mRad, 12))
        pieces.append(box(f"nut{z}{side}", (ex + side * 0.018, YB, z), (0.012, 0.03, 0.03), mRad, 0.002))
rad = join(pieces, "Radiator")
pp = []
# supply (top) and return (bottom) from the left end: short run, elbow, into the wall
L = xs[0] - 0.08
for z in (0.60, 0.11):
    pp.append(cyl(f"p1{z}", (xs[0] - 0.06, YB, z), (L - 0.1, YB, z), 0.0135, mPipe, 12))
    pp.append(cyl(f"p2{z}", (L - 0.1, YB, z), (L - 0.1, 0.0, z), 0.0135, mPipe, 12))
    pp.append(cyl(f"coupler{z}", (L - 0.02, YB, z), (L - 0.05, YB, z), 0.018, mPipe, 12))
    pp.append(cyl(f"esc{z}", (L - 0.1, 0.004, z), (L - 0.1, 0.0, z), 0.03, mPipe, 14))   # wall escutcheon
for bx in (xs[1], xs[-2]):   # wall brackets (hooks) under the top hub
    pp.append(box(f"brk{bx}", (bx, 0.04, 0.56), (0.02, 0.08, 0.012), mPipe, 0.002))
pipes = join(pp, "RadPipes")
uv_unwrap(rad, 0.005, 60); uv_unwrap(pipes, 0.01)
print("radiator tris", tris(rad), tris(pipes))
ao = bake_ao(rad, RES, 64, 0.05)
pos, nrm = bake_pos(rad, RES)
n1 = tri_noise(pos, 9.0, 21); n2 = tri_noise(pos, 31.0, 22); n3 = tri_noise(pos, 80.0, 23)
drips = np.clip((tri_noise(pos * np.array([1, 1, 0.08]), 40.0, 24) - 0.62) * 8, 0, 1) * (np.abs(nrm[..., 2]) < 0.5)
rust = np.clip((n1 - 0.6) * 6, 0, 1) * np.clip((0.3 - pos[..., 2]) * 5, 0, 1) + np.clip((n2 - 0.8) * 10, 0, 1) * 0.6
top = np.clip(nrm[..., 2], 0, 1)
paint = np.array([0.76, 0.75, 0.70]) * (0.94 + 0.08 * n3[..., None])
col = paint * (1 - rust[..., None]) + np.array([0.30, 0.16, 0.08]) * (0.7 + 0.5 * n2[..., None]) * rust[..., None]
dirt = np.clip((1 - ao) * 1.8, 0, 1)[..., None]
col = col * (1 - dirt * 0.6) + np.array([0.12, 0.1, 0.08]) * dirt * 0.3
col = col * (1 - top[..., None] * 0.35) + np.array([0.36, 0.34, 0.31]) * top[..., None] * 0.35   # thick grey dust on top
h = drips * 0.6 + n3 * 0.3 - rust * 0.25
save_png(f"{TEX}/T_RadPaint_BaseColor.png", np.clip(col, 0, 1))
save_png(f"{TEX}/T_RadPaint_Normal.png", height_to_normal(h, 5.0))
save_png(f"{TEX}/T_RadPaint_MS.png", np.stack([np.zeros_like(ao)] * 3 + [np.clip(0.45 - rust * 0.35 - top * 0.25 - dirt[..., 0] * 0.2, 0, 1)], -1))
export_fbx(f"{OUT}/Radiator_MS140.fbx", [rad, pipes])

# quick look renders for self-check
def lookdev(objs, path, cam_loc, target):
    for o in bpy.context.scene.objects: o.hide_render = o not in objs
    cd = bpy.data.cameras.new("c"); c = bpy.data.objects.new("c", cd); bpy.context.scene.collection.objects.link(c)
    c.location = cam_loc; d = Vector(target) - Vector(cam_loc); c.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    bpy.context.scene.camera = c
print("done")
