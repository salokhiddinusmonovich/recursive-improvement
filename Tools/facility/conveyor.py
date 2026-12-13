# 10 m belt conveyor (Soviet machine-green C-channel frame, black rubber belt round end drums, idlers, legs with
# bracing and feet, motor + gearbox drive with chain guard, yellow guide rails). Runs along Blender X
# (Unity -X), belt top at 0.86 m, frame width 0.9 m. Origin: floor point under the centre.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
OUT = sys.argv[-1]; TEX = os.path.join(OUT, "Textures"); os.makedirs(TEX, exist_ok=True)
sc = reset()
mF = mat("M_ConvFrame", (0.12, 0.19, 0.16), 0.5)
mB = mat("M_ConvBelt", (0.03, 0.03, 0.03), 0.8)
L, Wd, BT = 10.0, 0.9, 0.86
fr = []
for s in (-1, 1):
    y = s * 0.42
    fr.append(box(f"web{s}", (0, y, 0.77), (L, 0.006 * 2, 0.16), mF, 0.002))
    for zz in (0.695, 0.845):
        fr.append(box(f"flange{s}{zz}", (0, y - s * 0.025, zz), (L, 0.05, 0.008), mF, 0.002))
    # yellow guide rail on posts
    fr.append(box(f"rail{s}", (0, y, 0.99), (L - 0.3, 0.03, 0.05), mF, 0.006))
    for x in np.arange(-L / 2 + 0.5, L / 2 - 0.3, 1.5):
        fr.append(box(f"post{s}{x}", (x, y, 0.91), (0.025, 0.025, 0.12), mF, 0.002))
# legs every 2.5 m: two square tubes, a cross bar and diagonal brace, foot plates
for x in np.arange(-L / 2 + 0.35, L / 2, 2.43):
    for s in (-1, 1):
        fr.append(box(f"leg{x}{s}", (x, s * 0.38, 0.35), (0.06, 0.06, 0.68), mF, 0.004))
        fr.append(box(f"foot{x}{s}", (x, s * 0.38, 0.006), (0.14, 0.14, 0.012), mF, 0.002))
    fr.append(box(f"cross{x}", (x, 0, 0.2), (0.05, 0.76, 0.05), mF, 0.003))
    d = cyl(f"diag{x}", (x, -0.36, 0.22), (x, 0.36, 0.62), 0.014, mF, 8); fr.append(d)
# drive end: motor + gearbox + guard on a bracket at +X end (Blender) under the belt
ex = L / 2 - 0.25
fr.append(box("dbracket", (ex, 0.55, 0.45), (0.4, 0.22, 0.03), mF, 0.004))
fr.append(box("gearbox", (ex, 0.56, 0.58), (0.26, 0.2, 0.24), mF, 0.015, 3))
fr.append(cyl("motor", (ex - 0.12, 0.6, 0.58), (ex - 0.5, 0.6, 0.58), 0.11, mF, 24))
for k in range(10):   # cooling fins
    a = k / 10 * 2 * math.pi
    fr.append(box(f"fin{k}", (ex - 0.31, 0.6 + math.cos(a) * 0.115, 0.58 + math.sin(a) * 0.115), (0.34, 0.012, 0.012), mF, 0.0))
fr.append(cyl("fancap", (ex - 0.5, 0.6, 0.58), (ex - 0.56, 0.6, 0.58), 0.1, mF, 24))
fr.append(box("termbox", (ex - 0.3, 0.6, 0.72), (0.12, 0.1, 0.06), mF, 0.006))
fr.append(box("guard", (ex + 0.02, 0.45, 0.72), (0.18, 0.04, 0.3), mF, 0.01))
frame = join(fr, "ConvFrame")
# belt: top, return, and half-tube ends around drums (r 0.06) at the frame ends
bl = []
R0 = 0.06; zc = BT - R0
bl.append(box("beltTop", (0, 0, BT - 0.004), (L - 0.12, 0.76, 0.008), mB))
bl.append(box("beltRet", (0, 0, zc - R0 + 0.004), (L - 0.12, 0.76, 0.008), mB))
for s in (-1, 1):
    bm = bmesh.new(); seg = 12; ring = []
    for k in range(seg + 1):
        a = -math.pi / 2 + math.pi * k / seg
        for yy in (-0.38, 0.38):
            ring.append(bm.verts.new((s * ((L - 0.12) / 2 + math.cos(a) * R0), yy, zc + math.sin(a) * R0)))
    for k in range(seg):
        a, b, c, d = ring[2 * k], ring[2 * k + 1], ring[2 * k + 3], ring[2 * k + 2]
        bm.faces.new([a, b, c, d] if s > 0 else [a, d, c, b])
    o = mesh_obj(f"bend{s}", bm); o.data.materials.append(mB); sol = o.modifiers.new("s", 'SOLIDIFY'); sol.thickness = 0.008
    bl.append(o)
belt = join(bl, "ConvBelt")
rl = []
for s in (-1, 1):   # drums
    rl.append(cyl(f"drum{s}", (s * (L - 0.12) / 2, -0.4, zc), (s * (L - 0.12) / 2, 0.4, zc), R0 - 0.006, mF, 20))
for x in np.arange(-L / 2 + 0.6, L / 2 - 0.4, 0.5):   # carrying idlers right under the belt
    rl.append(cyl(f"idl{x}", (x, -0.39, BT - 0.04), (x, 0.39, BT - 0.04), 0.03, mF, 12))
rollers = join(rl, "ConvRollers")
for o in (frame, rollers):
    for p in o.data.polygons: p.material_index = 0
    while len(o.data.materials) > 1: o.data.materials.pop(index=len(o.data.materials) - 1)
rollers.data.materials[0] = mat("M_ConvRoller", (0.3, 0.3, 0.29), 0.45, 1.0)
uv_unwrap(frame, 0.003, 66); uv_unwrap(belt, 0.01, 66); uv_unwrap(rollers, 0.005, 66)
print("conveyor tris", tris(frame), tris(belt), tris(rollers))

# frame paint: machine green, worn to steel on edges/top of rails, rails painted yellow (by height), oil grime low
ao = bake_ao(frame, 2048, 32, 0.05)
pos, nrm = bake_pos(frame, 2048)
n1 = tri_noise(pos, 3.0, 81); n2 = tri_noise(pos, 17.0, 82); n3 = tri_noise(pos, 90.0, 83)
green = np.array([0.13, 0.2, 0.17]) * (0.88 + 0.24 * n2[..., None])
yellow = np.array([0.62, 0.47, 0.06]) * (0.85 + 0.25 * n2[..., None])
col = np.where((pos[..., 2] > 0.95)[..., None], yellow, green)
wear = np.clip((n2 - 0.6) * 7, 0, 1) * np.clip((n1 - 0.35) * 4, 0, 1)
wear = np.maximum(wear, np.clip((n3 - 0.7) * 6, 0, 1) * (nrm[..., 2] > 0.7) * (pos[..., 2] > 0.95))   # hands on the rail
col = col * (1 - wear[..., None]) + np.array([0.35, 0.34, 0.33]) * wear[..., None]
oil = np.clip((n1 - 0.5) * 3, 0, 1) * np.clip(0.4 - pos[..., 2], 0, 1) * 2.5
col = col * (1 - np.clip(oil, 0, 0.8)[..., None] * 0.7)
dirt = np.clip((1 - ao) * 1.5, 0, 1)[..., None]; col *= (1 - dirt * 0.55)
top = np.clip(nrm[..., 2], 0, 1)[..., None]; col = col * (1 - top * 0.22) + 0.32 * top * 0.22
save_png(f"{TEX}/T_ConvFrame_BaseColor.png", np.clip(col, 0, 1))
save_png(f"{TEX}/T_ConvFrame_Normal.png", height_to_normal(n3 * 0.3 - wear * 0.25, 4.0))
save_png(f"{TEX}/T_ConvFrame_MS.png", np.stack([wear * 0.9, wear * 0, wear * 0, np.clip(0.32 + wear * 0.35 + oil * 0.2 - top[..., 0] * 0.15, 0, 1)], -1))
# belt rubber: lengthwise scuffs and dust
pos, nrm = bake_pos(belt, 1024); n1 = tri_noise(pos * np.array([0.15, 4, 4]), 20.0, 91); n2 = tri_noise(pos, 40.0, 92)
col = np.array([0.04, 0.04, 0.04]) * (0.8 + 0.4 * n2[..., None]) + 0.06 * np.clip((n1 - 0.6) * 4, 0, 1)[..., None]
save_png(f"{TEX}/T_ConvBelt_BaseColor.png", np.clip(col, 0, 1))
save_png(f"{TEX}/T_ConvBelt_Normal.png", height_to_normal(n1 * 0.3 + n2 * 0.2, 3.0))
save_png(f"{TEX}/T_ConvBelt_MS.png", np.stack([np.zeros_like(n1)] * 3 + [0.25 + 0.15 * n1], -1))
export_fbx(f"{OUT}/BeltConveyor10.fbx", [frame, belt, rollers])
print("done")
