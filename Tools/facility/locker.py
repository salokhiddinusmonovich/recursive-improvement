# Soviet steel clothes locker (hide spot: hollow, real louver slits you can see out through) and a red wall fire-hose
# cabinet with a glass window, hose reel and an Uzbek label.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
from PIL import Image, ImageDraw, ImageFont
OUT = sys.argv[-1]; TEX = os.path.join(OUT, "Textures"); os.makedirs(TEX, exist_ok=True)
FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"

def paint_tex(o, stem, base, seed, label=None, label_box=None):
    ao = bake_ao(o, 1024, 32, 0.05); pos, nrm = bake_pos(o, 1024)
    n1 = tri_noise(pos, 5.0, seed); n2 = tri_noise(pos, 21.0, seed + 1); n3 = tri_noise(pos, 90.0, seed + 2)
    col = np.array(base) * (0.9 + 0.2 * n2[..., None])
    wear = np.clip((n2 - 0.64) * 7, 0, 1) * np.clip((n1 - 0.35) * 4, 0, 1)
    rust = np.clip((n3 - 0.72) * 6, 0, 1) * np.clip(0.35 - pos[..., 2], 0, 1) * 3 + wear * np.clip((n3 - 0.6) * 3, 0, 1)
    rust = np.clip(rust, 0, 1)
    col = col * (1 - wear[..., None]) + np.array([0.33, 0.32, 0.31]) * wear[..., None]
    col = col * (1 - rust[..., None]) + np.array([0.3, 0.14, 0.06]) * (0.8 + 0.4 * n2[..., None]) * rust[..., None]
    dirt = np.clip((1 - ao) * 1.6, 0, 1)[..., None]; col *= (1 - dirt * 0.6)
    top = np.clip(nrm[..., 2], 0, 1)[..., None]; col = col * (1 - top * 0.35) + 0.33 * top * 0.35
    h = n3 * 0.25 - wear * 0.3 + (tri_noise(pos, 2.0, seed + 5) - 0.5) * 0.8   # dents
    save_png(f"{TEX}/T_{stem}_BaseColor.png", np.clip(col, 0, 1))
    save_png(f"{TEX}/T_{stem}_Normal.png", height_to_normal(h, 3.0))
    save_png(f"{TEX}/T_{stem}_MS.png", np.stack([wear * 0.9, wear * 0, wear * 0, np.clip(0.38 + wear * 0.3 - top[..., 0] * 0.2 - rust * 0.3, 0, 1)], -1))

# =========================================================== LOCKER  (front = Blender +Y = Unity -Z ... rotated in code)
reset()
mL = mat("M_Locker", (0.32, 0.38, 0.33), 0.5)
W, H, D, T = 0.6, 1.9, 0.5, 0.012
p = []
p.append(box("back", (0, -D / 2 + T / 2, H / 2), (W, T, H), mL))
for s in (-1, 1): p.append(box(f"side{s}", (s * (W / 2 - T / 2), 0, H / 2), (T, D, H), mL))
p.append(box("top", (0, 0, H - T / 2), (W, D, T), mL, 0.004))
p.append(box("bottom", (0, 0, 0.06), (W - 2 * T, D - T, T), mL))
p.append(box("plinth", (0, 0.01, 0.03), (W - 0.02, D - 0.04, 0.06), mL, 0.003))
p.append(box("shelf", (0, 0, 1.6), (W - 2 * T, D - T, T), mL))
p.append(cyl("rail", (-W / 2 + T, 0, 1.52), (W / 2 - T, 0, 1.52), 0.008, mL, 8))
# door (closed) with a louver window: rails around a slotted area
DY = D / 2 - 0.008; dw = W - 0.03
p.append(box("doorL", (-dw / 2 + 0.03, DY, H / 2), (0.06, 0.02, H - 0.06), mL, 0.004))
p.append(box("doorR", (dw / 2 - 0.03, DY, H / 2), (0.06, 0.02, H - 0.06), mL, 0.004))
p.append(box("doorB", (0, DY, 0.75), (dw - 0.12, 0.02, 1.44), mL, 0.004))
p.append(box("doorT", (0, DY, 1.84), (dw - 0.12, 0.02, 0.06), mL, 0.004))
for k in range(8):   # louver blades with see-through gaps between them
    z = 1.5 + k * 0.04
    b = box(f"lv{k}", (0, 0, 0), (dw - 0.12, 0.004, 0.03), mL); b.rotation_euler = (math.radians(-35), 0, 0); b.location = (0, DY, z); p.append(b)
# handle, hasp with a padlock, number plate
p.append(box("handleBase", (dw / 2 - 0.07, DY + 0.013, 1.05), (0.03, 0.006, 0.14), mL, 0.002))
p.append(cyl("handle", (dw / 2 - 0.07, DY + 0.03, 0.99), (dw / 2 - 0.07, DY + 0.03, 1.11), 0.008, mL, 8))
p.append(box("hasp", (dw / 2 - 0.07, DY + 0.016, 0.9), (0.04, 0.008, 0.03), mL, 0.002))
p.append(box("lockBody", (dw / 2 - 0.07, DY + 0.03, 0.86), (0.04, 0.018, 0.035), mL, 0.004))
p.append(box("plate", (0, DY + 0.0115, 1.7 - 0.12), (0.08, 0.002, 0.04), mL))
for k in range(6):   # vent holes on the sides at the top
    for s in (-1, 1):
        p.append(box(f"sv{k}{s}", (s * (W / 2 + 0.0005), -0.1 + k * 0.04, 1.75), (0.002, 0.02, 0.006), mL))
loc = join(p, "Locker")
for poly in loc.data.polygons: poly.material_index = 0
loc.data.materials[0] = mL
uv_unwrap(loc, 0.005, 66)
print("locker tris", tris(loc))
paint_tex(loc, "Locker", (0.32, 0.38, 0.33), 131)
export_fbx(f"{OUT}/Locker.fbx", [loc])

# =========================================================== FIRE HOSE CABINET (wall mounted, back at y=0)
reset()
mR = mat("M_FireCab", (0.5, 0.06, 0.04), 0.45)
mG = mat("M_FireCabGlass", (0.8, 0.85, 0.85), 0.05)
mH = mat("M_FireHose", (0.75, 0.72, 0.62), 0.8)
CW, CH, CD = 0.6, 0.8, 0.22
p = []
p.append(box("back", (0, 0.006, CH / 2), (CW, 0.012, CH), mR))
for s in (-1, 1): p.append(box(f"side{s}", (s * (CW / 2 - 0.006), CD / 2, CH / 2), (0.012, CD, CH), mR, 0.003))
for z in (0.006, CH - 0.006): p.append(box(f"tb{z}", (0, CD / 2, z), (CW, CD, 0.012), mR, 0.003))
# door frame around a window
p.append(box("dT", (0, CD, CH - 0.06), (CW, 0.015, 0.12), mR, 0.003))
p.append(box("dB", (0, CD, 0.12), (CW, 0.015, 0.24), mR, 0.003))
for s in (-1, 1): p.append(box(f"dS{s}", (s * (CW / 2 - 0.05), CD, CH / 2), (0.1, 0.015, CH), mR, 0.003))
p.append(box("lock", (CW / 2 - 0.05, CD + 0.012, 0.45), (0.025, 0.01, 0.05), mR, 0.002))
cab = join(p, "FireCabinet")
for poly in cab.data.polygons: poly.material_index = 0
cab.data.materials[0] = mR
glass = box("FireCabGlass", (0, CD + 0.002, 0.43), (CW - 0.2, 0.004, 0.38), mG)
# hose rolled on a reel + valve inside
hp = [cyl("reel", (0, 0.05, 0.43), (0, 0.15, 0.43), 0.17, mH, 32)]
hp.append(cyl("hub", (0, 0.04, 0.43), (0, 0.17, 0.43), 0.05, mR, 16))
hp.append(cyl("valve", (-0.22, 0.06, 0.18), (-0.22, 0.14, 0.18), 0.03, mR, 12))
hp.append(cyl("nozzle", (0.2, 0.1, 0.62), (0.2, 0.1, 0.74), 0.018, mR, 10))
hose = join(hp, "FireHose")
uv_unwrap(cab, 0.008, 66); uv_unwrap(hose, 0.01); uv_unwrap(glass, 0.01)
# red paint with chips and the label "YONG'IN KRANI" painted in white on the lower door panel (drawn into the atlas
# where the lower door panel's front face lands: we stamp it via a planar projection of baked positions)
ao = bake_ao(cab, 1024, 32, 0.05); pos, nrm = bake_pos(cab, 1024)
n1 = tri_noise(pos, 6.0, 141); n2 = tri_noise(pos, 24.0, 142); n3 = tri_noise(pos, 90.0, 143)
col = np.array([0.5, 0.06, 0.04]) * (0.88 + 0.24 * n2[..., None])
wear = np.clip((n2 - 0.66) * 7, 0, 1) * np.clip((n1 - 0.35) * 4, 0, 1)
col = col * (1 - wear[..., None]) + np.array([0.34, 0.33, 0.32]) * wear[..., None]
# label stencil
lab = Image.new("L", (600, 240), 0); dr = ImageDraw.Draw(lab)
f = ImageFont.truetype(FONT, 46)
for i, line in enumerate(("YONG'IN", "KRANI", "YK-12")):
    tw = dr.textlength(line, font=f); dr.text(((600 - tw) / 2, 8 + i * 74), line, fill=255, font=f)
L = np.asarray(lab, np.float32) / 255
front = (nrm[..., 1] > 0.9) & (pos[..., 1] > CD - 0.002) & (pos[..., 2] < 0.235) & (np.abs(pos[..., 0]) < 0.2)
u = ((pos[..., 0] + 0.2) / 0.4 * 599).clip(0, 599).astype(int); v = ((0.235 - pos[..., 2]) / 0.235 * 239).clip(0, 239).astype(int)
stamp = np.where(front, L[v, u], 0) * (1 - wear) * (0.85 + 0.15 * n3)
col = col * (1 - stamp[..., None]) + np.array([0.82, 0.8, 0.74]) * stamp[..., None]
dirt = np.clip((1 - ao) * 1.6, 0, 1)[..., None]; col *= (1 - dirt * 0.6)
top = np.clip(nrm[..., 2], 0, 1)[..., None]; col = col * (1 - top * 0.35) + 0.33 * top * 0.35
save_png(f"{TEX}/T_FireCab_BaseColor.png", np.clip(col, 0, 1))
save_png(f"{TEX}/T_FireCab_Normal.png", height_to_normal(n3 * 0.25 - wear * 0.3, 3.0))
save_png(f"{TEX}/T_FireCab_MS.png", np.stack([wear * 0.9, wear * 0, wear * 0, np.clip(0.45 + wear * 0.2 - top[..., 0] * 0.25, 0, 1)], -1))
print("firecab tris", tris(cab), tris(hose))
export_fbx(f"{OUT}/FireCabinet.fbx", [cab, glass, hose])
print("done")
