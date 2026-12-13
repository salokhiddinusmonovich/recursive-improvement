# Half-built UNIT-7 frames for the assembly hall, cut from the real UNIT-7 model (same atlas material), decimated
# for the GTX 1060; plus an electric hoist block with hook and an assembly stand (floor jig).
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
OUT = sys.argv[-1]; TEX = os.path.join(OUT, "Textures"); os.makedirs(TEX, exist_ok=True)
SRC = "/home/claude/ri/Assets/NightBuild/ThirdParty/UNIT7/UNIT7.fbx"
L_ARM = {"ShoulderL", "ElbowL", "WristL", "ThumbL"} | {f"Finger{i}L" for i in range(4)} | {f"Knuckle{i}L" for i in range(4)}
R_ARM = {n.replace("L", "R") if n.endswith("L") else n for n in L_ARM}
LEGS = {"HipL", "KneeL", "AnkleL", "HipR", "KneeR", "AnkleR"}
SHINS = {"KneeL", "AnkleL", "KneeR", "AnkleR"}
HEAD = {"Head", "Jaw", "EyeL"}
VARIANTS = {
    "RobotFrame_Headless": HEAD | LEGS,                 # hangs by the neck stub, arms dangling
    "RobotFrame_OneArm": L_ARM | LEGS,                  # head on, left arm missing
    "RobotFrame_Torso": HEAD | L_ARM | R_ARM | LEGS | {"Neck"},   # bare chest/torso/hips frame
    "RobotFrame_NoShins": SHINS | R_ARM,                # lies on a conveyor, legs cut at the knee
}
TARGET = 14000

for name, remove in VARIANTS.items():
    reset()
    bpy.ops.import_scene.fbx(filepath=SRC)
    body = bpy.data.objects["UNIT7_Body"]; arm = bpy.data.objects["UNIT7"]
    # bake rest pose into the mesh and drop the skin
    for m in list(body.modifiers): body.modifiers.remove(m)
    mw = body.matrix_world.copy(); body.parent = None; body.matrix_world = mw
    bpy.data.objects.remove(arm)
    with bpy.context.temp_override(object=body, active_object=body, selected_objects=[body], selected_editable_objects=[body]):
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    me = body.data
    gname = {g.index: g.name for g in body.vertex_groups}
    bm = bmesh.new(); bm.from_mesh(me)
    dl = bm.verts.layers.deform.active
    kill = [v for v in bm.verts if dl and v[dl] and gname[max(v[dl].items(), key=lambda kv: kv[1])[0]] in remove]
    bmesh.ops.delete(bm, geom=kill, context='VERTS')
    bm.to_mesh(me); bm.free()
    body.vertex_groups.clear()
    n0 = tris(body)
    d = body.modifiers.new("dec", 'DECIMATE'); d.ratio = min(1.0, TARGET / max(n0, 1)); d.use_collapse_triangulate = True
    apply_all(body)
    body.name = name; body.data.name = name
    for m in body.data.materials: m.name = "UNIT7_Atlas"
    print(name, n0, "->", tris(body), tuple(round(x, 3) for x in body.dimensions))
    export_fbx(f"{OUT}/{name}.fbx", [body])

# ------------------------------------------------------------ hoist block + hook + 1 m rope (scaled in Unity)
reset()
mY = mat("M_HoistYellow", (0.55, 0.42, 0.06), 0.5)
mS = mat("M_HoistSteel", (0.25, 0.25, 0.25), 0.35, 1.0)
p = []
p.append(box("housing", (0, 0, 0.0), (0.16, 0.30, 0.20), mY, 0.02, 3))       # block body, origin at rope attach (top)
p[-1].location = (0, 0, -0.10)
for s in (-1, 1): p.append(box(f"cheek{s}", (s * 0.085, 0, -0.10), (0.012, 0.24, 0.17), mY, 0.006))
p.append(cyl("axle", (-0.1, 0, -0.10), (0.1, 0, -0.10), 0.02, mS, 12))
p.append(cyl("shank", (0, 0, -0.20), (0, 0, -0.26), 0.018, mS, 12))
# hook: swept circle along a J curve
cd = bpy.data.curves.new("hook", 'CURVE'); cd.dimensions = '3D'; cd.bevel_depth = 0.016; cd.bevel_resolution = 2
sp = cd.splines.new('BEZIER'); pts = [(0, 0, -0.26), (0, 0, -0.33), (0, 0.06, -0.40), (0, 0.10, -0.34), (0, 0.075, -0.30)]
sp.bezier_points.add(len(pts) - 1)
for bp, q in zip(sp.bezier_points, pts): bp.co = q; bp.handle_left_type = bp.handle_right_type = 'AUTO'
ho = bpy.data.objects.new("hookc", cd); bpy.context.scene.collection.objects.link(ho)
with bpy.context.temp_override(object=ho, active_object=ho, selected_objects=[ho], selected_editable_objects=[ho]):
    bpy.ops.object.convert(target='MESH')
ho = bpy.data.objects["hookc"]; ho.data.materials.append(mS); p.append(ho)
p.append(box("latch", (0, 0.045, -0.29), (0.006, 0.05, 0.004), mS))
block = join(p, "HoistBlock"); uv_unwrap(block, 0.01)
rope = cyl("HoistRope", (0, 0, 0), (0, 0, 1.0), 0.006, mS, 8)
print("hoist tris", tris(block))
export_fbx(f"{OUT}/HoistBlock.fbx", [block, rope])

# ------------------------------------------------------------ assembly stand (floor jig), top clamp at 1.15 m
reset()
mFrame = mat("M_StandPaint", (0.12, 0.2, 0.16), 0.5)      # Soviet machine green
mHaz = mat("M_StandHazard", (0.6, 0.5, 0.05), 0.6)
mSt = mat("M_StandSteel", (0.3, 0.3, 0.3), 0.35, 1.0)
p = []
p.append(box("base", (0, 0, 0.025), (0.9, 0.7, 0.05), mHaz, 0.006))
p.append(box("plinth", (0, 0, 0.09), (0.3, 0.3, 0.08), mFrame, 0.01))
p.append(box("column", (0, 0, 0.6), (0.14, 0.14, 0.95), mFrame, 0.008))
for s in (-1, 1):   # gussets
    p.append(box(f"gus{s}", (s * 0.12, 0, 0.22), (0.1, 0.012, 0.2), mFrame, 0.002))
    p.append(box(f"gusy{s}", (0, s * 0.12, 0.22), (0.012, 0.1, 0.2), mFrame, 0.002))
p.append(cyl("turntable", (0, 0, 1.08), (0, 0, 1.11), 0.2, mSt, 32))
p.append(box("yoke", (0, 0, 1.13), (0.46, 0.08, 0.04), mFrame, 0.006))
for s in (-1, 1):
    p.append(box(f"arm{s}", (s * 0.21, 0, 1.25), (0.04, 0.08, 0.24), mFrame, 0.006))
    p.append(cyl(f"screw{s}", (s * 0.24, 0, 1.3), (s * 0.15, 0, 1.3), 0.012, mSt, 10))
    p.append(cyl(f"handle{s}", (s * 0.26, -0.06, 1.3), (s * 0.26, 0.06, 1.3), 0.007, mSt, 8))
    p.append(cyl(f"pad{s}", (s * 0.15, 0, 1.3), (s * 0.135, 0, 1.3), 0.03, mSt, 14))
for (x, y) in ((-0.4, -0.3), (0.4, -0.3), (-0.4, 0.3), (0.4, 0.3)):
    p.append(cyl(f"bolt{x}{y}", (x, y, 0.05), (x, y, 0.065), 0.015, mSt, 6))
stand = join(p, "AssemblyStand")
for poly in stand.data.polygons: pass
uv_unwrap(stand, 0.01)
print("stand tris", tris(stand))

def tex_paint(o, stem, base, seed, hazard=False):
    ao = bake_ao(o, 1024, 32, 0.05)
    pos, nrm = bake_pos(o, 1024)
    n1 = tri_noise(pos, 8.0, seed); n2 = tri_noise(pos, 30.0, seed + 1); n3 = tri_noise(pos, 120.0, seed + 2)
    col = np.array(base) * (0.9 + 0.2 * n2[..., None])
    if hazard:   # yellow/black diagonal stripes in world space
        stripe = ((pos[..., 0] + pos[..., 1]) * 6) % 1.0 < 0.5
        hz = np.where(stripe[..., None], np.array([0.62, 0.48, 0.05]) * (0.9 + 0.2 * n2[..., None]), np.array([0.03, 0.03, 0.03]))
        col = np.where((pos[..., 2] < 0.052)[..., None], hz, col)
    wear = np.clip((n1 - 0.62) * 8, 0, 1) * np.clip((n2 - 0.4) * 4, 0, 1)
    col = col * (1 - wear[..., None]) + np.array([0.32, 0.31, 0.3]) * (0.8 + 0.4 * n3[..., None]) * wear[..., None]
    rust = np.clip((n2 - 0.78) * 8, 0, 1) * np.clip(0.3 - pos[..., 2], 0, 1) * 3
    col = col * (1 - np.clip(rust, 0, 1)[..., None]) + np.array([0.28, 0.14, 0.06]) * np.clip(rust, 0, 1)[..., None]
    dirt = np.clip((1 - ao) * 1.6, 0, 1)[..., None]; col *= (1 - dirt * 0.6)
    top = np.clip(nrm[..., 2], 0, 1)[..., None]; col = col * (1 - top * 0.25) + 0.3 * top * 0.25
    save_png(f"{TEX}/T_{stem}_BaseColor.png", np.clip(col, 0, 1))
    save_png(f"{TEX}/T_{stem}_Normal.png", height_to_normal(n3 * 0.3 - wear * 0.3, 4.0))
    save_png(f"{TEX}/T_{stem}_MS.png", np.stack([wear * 0.9, wear * 0, wear * 0, np.clip(0.35 + wear * 0.3 - top[..., 0] * 0.2, 0, 1)], -1))

# one texture set for the whole stand (merge its materials into M_StandPaint, hazard drawn by position)
for poly in stand.data.polygons: poly.material_index = 0
stand.data.materials[0] = mFrame
while len(stand.data.materials) > 1: stand.data.materials.pop(index=len(stand.data.materials) - 1)
tex_paint(stand, "StandPaint", (0.12, 0.2, 0.16), 71, True)
export_fbx(f"{OUT}/AssemblyStand.fbx", [stand])
print("done")
