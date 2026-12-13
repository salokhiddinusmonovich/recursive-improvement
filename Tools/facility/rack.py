# Pallet rack: 2 m bay (upright frame at x=0, beams to x=2, plywood decks) and an end frame. Unity: bay runs along
# +x from its origin; depth 1 m centred on z; deck tops at 0.17, 1.32, 2.47, 3.62 (the fuse sits on 1.32).
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
OUT = sys.argv[-1]; TEX = os.path.join(OUT, "Textures"); os.makedirs(TEX, exist_ok=True)
DECKS = [0.17, 1.32, 2.47, 3.62]
def frame_parts(x, mU):
    p = []
    for s in (-1, 1):
        y = s * 0.46
        p.append(box(f"col{x}{s}", (x, y, 2.0), (0.09, 0.07, 4.0), mU, 0.004))
        p.append(box(f"fp{x}{s}", (x, y, 0.004), (0.15, 0.13, 0.008), mU, 0.002))
        for bx in (-0.045, 0.045):
            p.append(cyl(f"anch{x}{s}{bx}", (x + bx, y + s * 0.045, 0.008), (x + bx, y + s * 0.045, 0.03), 0.008, mU, 6))
    zs = np.linspace(0.15, 3.9, 6)
    for k in range(len(zs) - 1):   # zig-zag bracing between the two columns
        a = (x, -0.42, zs[k]); b = (x, 0.42, zs[k + 1])
        if k % 2: a, b = (x, 0.42, zs[k]), (x, -0.42, zs[k + 1])
        p.append(cyl(f"br{x}{k}", a, b, 0.015, mU, 6))
    p.append(box(f"hb{x}", (x, 0, 0.15), (0.04, 0.84, 0.04), mU, 0.002))
    p.append(box(f"ht{x}", (x, 0, 3.9), (0.04, 0.84, 0.04), mU, 0.002))
    return p

for name, bay in (("PalletRackBay", True), ("PalletRackEnd", False)):
    reset()
    mU = mat("M_RackUpright", (0.15, 0.22, 0.3), 0.5)
    mB = mat("M_RackBeam", (0.6, 0.25, 0.05), 0.5)
    mD = mat("M_RackDeck", (0.45, 0.36, 0.25), 0.8)
    up = join(frame_parts(0.0, mU), "Upright")
    objs = [up]
    if bay:
        bp = []
        for d in DECKS:
            for s in (-1, 1):
                bp.append(box(f"beam{d}{s}", (1.0, s * 0.46, d - 0.065), (1.91, 0.05, 0.11), mB, 0.006))
                for cx in (0.05, 1.95):   # connector plates
                    bp.append(box(f"con{d}{s}{cx}", (cx, s * 0.46, d - 0.065), (0.03, 0.06, 0.16), mB, 0.002))
            # deck support channels across the beams
            for sx in (0.35, 1.0, 1.65):
                bp.append(box(f"sup{d}{sx}", (sx, 0, d - 0.03), (0.04, 0.9, 0.025), mU, 0.002))
        beams = join(bp, "Beams")
        for p_ in beams.data.polygons: p_.material_index = 0
        while len(beams.data.materials) > 1: beams.data.materials.pop(index=len(beams.data.materials) - 1)
        beams.data.materials[0] = mB
        dp = [box(f"deck{d}", (1.0, 0, d - 0.009), (1.9, 0.98, 0.018), mD, 0.003) for d in DECKS]
        decks = join(dp, "Decks")
        objs += [beams, decks]
    for o in objs: uv_unwrap(o, 0.004, 66)
    print(name, [tris(o) for o in objs])
    # textures
    def paint(o, stem, base, seed, sticker=False, wood=False):
        ao = bake_ao(o, 1024, 24, 0.05); pos, nrm = bake_pos(o, 1024)
        n1 = tri_noise(pos, 4.0, seed); n2 = tri_noise(pos, 19.0, seed + 1); n3 = tri_noise(pos, 80.0, seed + 2)
        col = np.array(base) * (0.88 + 0.24 * n2[..., None])
        if wood:
            grain = np.sin(pos[..., 0] * 90 + n2 * 9) * 0.5 + 0.5
            col = col * (0.85 + 0.2 * grain[..., None])
            stain = np.clip((n1 - 0.55) * 4, 0, 1)
            col = col * (1 - stain[..., None] * 0.35)
            wear = np.zeros_like(n1)
        else:
            wear = np.clip((n2 - 0.62) * 7, 0, 1) * np.clip((n1 - 0.35) * 4, 0, 1)
            col = col * (1 - wear[..., None]) + np.array([0.34, 0.33, 0.32]) * wear[..., None]
            rust = np.clip((n3 - 0.75) * 6, 0, 1) * wear
            col = col * (1 - rust[..., None]) + np.array([0.3, 0.15, 0.06]) * rust[..., None]
        dirt = np.clip((1 - ao) * 1.6, 0, 1)[..., None]; col *= (1 - dirt * 0.55)
        top = np.clip(nrm[..., 2], 0, 1)[..., None]; col = col * (1 - top * 0.35) + 0.34 * top * 0.35
        save_png(f"{TEX}/T_{stem}_BaseColor.png", np.clip(col, 0, 1))
        save_png(f"{TEX}/T_{stem}_Normal.png", height_to_normal(n3 * 0.3 - wear * 0.3, 4.0))
        save_png(f"{TEX}/T_{stem}_MS.png", np.stack([wear * 0.9, wear * 0, wear * 0, np.clip(0.3 + wear * 0.3 - top[..., 0] * 0.2, 0, 1)], -1))
    if bay:
        paint(up, "RackUpright", (0.15, 0.22, 0.3), 101)
        paint(beams, "RackBeam", (0.6, 0.25, 0.05), 111)
        paint(decks, "RackDeck", (0.45, 0.36, 0.25), 121, wood=True)
    export_fbx(f"{OUT}/{name}.fbx", objs)
print("done")
