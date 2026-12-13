# ZARYA-UY home robot, version 3: built from a realistic adult human base (MakeHuman via the MPFB add-on, CC0 assets).
# The body is smoothed into a mannequin, cut into hard off-white shell panels with dark recessed gaps, dark mechanical
# joints at shoulders, elbows, wrists, hips, knees, ankles and finger knuckles; the face becomes a featureless matte
# mask (brow, nose bridge and cheekbones only hinted) with one thin glowing slit at eye level and a crack on one cheek.
# Usage: blender -b -noaudio --python zarya_mh.py -- <out_dir> <stand|sit>
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from common import *
import nodes as N

argv = sys.argv[sys.argv.index("--") + 1:]
OUT, POSE = argv[0], (argv[1] if len(argv) > 1 else "stand")
SIT = POSE == "sit"
RIG = POSE == "rig"          # skinned + animated (run / shove / hammer / idle) for the chase
HEIGHT = 1.70
reset()

SHELL = mat("Shell", (0.5, 0.48, 0.44), rough=0.5)     # hard plastic/ceramic: a dull sheen, never skin
JOINT = mat("Joint", (0.03, 0.03, 0.034), rough=0.42, metal=0.35)
FACE = mat("Face", (0.01, 0.011, 0.012), rough=0.4)
SENSOR = mat("Sensor", (0.8, 0.85, 0.9), rough=0.3, emit=(0.85, 0.92, 1.0), emit_strength=1.6)


def sel(o):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o


# ---------------- the human base ----------------
from bl_ext.user_default.mpfb.services.humanservice import HumanService
info = HumanService._create_default_human_info_dict()
info["phenotype"].update({"gender": 0.78, "age": 0.5, "muscle": 0.42, "weight": 0.36, "height": 0.55, "proportions": 0.85})
info.update({"rig": "game_engine", "eyes": "", "eyebrows": "", "eyelashes": "", "teeth": "", "tongue": "", "hair": "",
             "proxy": "", "clothes": [], "name": "Zarya"})
st = HumanService.get_default_deserialization_settings(); st["subdiv_levels"] = 0
HumanService.deserialize_from_dict(info, st)
rig = bpy.data.objects["Zarya"]
body = bpy.data.objects["Zarya.body"]
sel(body)
if body.data.shape_keys:
    bpy.ops.object.shape_key_remove(all=True, apply_mix=True)
for m in list(body.modifiers):
    if m.type != 'ARMATURE':
        bpy.ops.object.modifier_apply(modifier=m.name)
s = HEIGHT / body.dimensions.z
rig.scale = (s, s, s)
bpy.ops.object.select_all(action='DESELECT')
rig.select_set(True); body.select_set(True); bpy.context.view_layer.objects.active = rig
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
body.data.materials.clear()
for m in (SHELL, JOINT): body.data.materials.append(m)

B = {b.name: b for b in rig.data.bones}
def bh(n): return B[n].head_local.copy()
def bt(n): return B[n].tail_local.copy()

# ---------------- mannequin surface: close the eye holes, smooth the face into a mask, soften the body ----------------
bm = bmesh.new(); bm.from_mesh(body.data)
bm.verts.ensure_lookup_table()
bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
dl = bm.verts.layers.deform.active
gi = {g.name: g.index for g in body.vertex_groups}
def w(v, name):
    i = gi.get(name)
    return v[dl].get(i, 0.0) if i is not None else 0.0
hand_names = [n for n in gi if any(k in n for k in ("hand_", "thumb", "index", "middle", "ring_", "pinky"))]
orig = {v: v.co.copy() for v in bm.verts}
headw = {v: w(v, "head") for v in bm.verts}
handw = {v: min(1.0, sum(w(v, n) for n in hand_names)) for v in bm.verts}
footw = {v: min(1.0, sum(w(v, n) for n in ("foot_l", "foot_r", "ball_l", "ball_r"))) for v in bm.verts}
for it in range(10):
    bmesh.ops.smooth_vert(bm, verts=bm.verts[:], factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
light = {v: v.co.copy() for v in bm.verts}
for v in bm.verts: v.co = orig[v].lerp(light[v], 0.45 * (1.0 - handw[v]))
head_c = (bh("head") + bt("head")) * 0.5
bm.normal_update()
bm.to_mesh(body.data); bm.free()
sel(body)
sd = body.modifiers.new("sub", 'SUBSURF'); sd.levels = 1; sd.render_levels = 1
bpy.ops.object.modifier_apply(modifier="sub")      # finer faces: clean panel edges

def vg_weight(o, vi, name):
    g = o.vertex_groups.get(name)
    if g is None: return 0.0
    for x in o.data.vertices[vi].groups:
        if x.group == g.index: return x.weight
    return 0.0

def faces_where(o, pred):
    """indices of faces whose mean vertex 'head'/'foot' weights pass pred"""
    return [p.index for p in o.data.polygons if pred(p)]

def dup(o, name):
    d = o.copy(); d.data = o.data.copy(); d.name = name; bpy.context.scene.collection.objects.link(d); d.modifiers.clear(); return d

def keep_faces(o, keep):
    bm2 = bmesh.new(); bm2.from_mesh(o.data); bm2.faces.ensure_lookup_table()
    bmesh.ops.delete(bm2, geom=[f for f in bm2.faces if not keep(f)], context='FACES')
    bmesh.ops.delete(bm2, geom=[v for v in bm2.verts if not v.link_faces], context='VERTS')
    bm2.to_mesh(o.data); bm2.free()

def mean_w(o, bmf, names):
    dlx = None
    return 0.0

# ---- the face mask: an even sphere shrink-wrapped onto the human head, then smoothed (skull kept, face only hinted)
hidx = body.vertex_groups["head"].index
def fw_head(f, dlx): return sum(v[dlx].get(hidx, 0.0) for v in f.verts) / len(f.verts)
tgt = dup(body, "HeadTarget")
bm2 = bmesh.new(); bm2.from_mesh(tgt.data); dlx = bm2.verts.layers.deform.active
bmesh.ops.delete(bm2, geom=[f for f in bm2.faces if fw_head(f, dlx) < 0.3], context='FACES'); bm2.to_mesh(tgt.data); bm2.free()
neck_cut = min(v.co.z for v in tgt.data.vertices)
pbm = bmesh.new(); bmesh.ops.create_icosphere(pbm, subdivisions=6, radius=0.16)
for v in pbm.verts: v.co += head_c
pm = bpy.data.meshes.new("HeadMask"); pbm.to_mesh(pm); pbm.free()
mask = bpy.data.objects.new("HeadMask", pm); bpy.context.scene.collection.objects.link(mask)
sel(mask)
m = mask.modifiers.new("wrap", 'SHRINKWRAP'); m.target = tgt; m.wrap_method = 'NEAREST_SURFACEPOINT'
bpy.ops.object.modifier_apply(modifier="wrap")
m = mask.modifiers.new("sm", 'SMOOTH'); m.factor = 0.7; m.iterations = 24
bpy.ops.object.modifier_apply(modifier="sm")
m = mask.modifiers.new("wrap2", 'SHRINKWRAP'); m.target = tgt; m.wrap_method = 'NEAREST_SURFACEPOINT'; m.wrap_mode = 'OUTSIDE_SURFACE'
bpy.ops.object.modifier_apply(modifier="wrap2")      # never sink inside the skull; the face hollows stay bridged
m = mask.modifiers.new("sm2", 'SMOOTH'); m.factor = 0.5; m.iterations = 4
bpy.ops.object.modifier_apply(modifier="sm2")
keep_faces(mask, lambda f: f.calc_center_median().z > neck_cut + 0.03)
_b = bmesh.new(); _b.from_mesh(mask.data)
bmesh.ops.dissolve_degenerate(_b, dist=0.0008, edges=_b.edges[:])
bmesh.ops.remove_doubles(_b, verts=_b.verts[:], dist=0.0006)
_b.to_mesh(mask.data); _b.free()
bpy.data.objects.remove(tgt, do_unlink=True)
mask.data.materials.append(SHELL); mask.data.materials.append(JOINT)
g = mask.vertex_groups.new(name="head"); g.add(list(range(len(mask.data.vertices))), 1.0, 'REPLACE')

# ---- moulded feet: the convex hull of each foot, subdivided (no toes)
feet = []
for sx in ("l", "r"):
    ids = [body.vertex_groups[n].index for n in ("foot_" + sx, "ball_" + sx)]
    pts = [v.co.copy() for v in body.data.vertices if sum(x.weight for x in v.groups if x.group in ids) > 0.55]
    fb = bmesh.new()
    for p in pts: fb.verts.new(p)
    hull = bmesh.ops.convex_hull(fb, input=fb.verts[:])
    bmesh.ops.delete(fb, geom=[v for v in fb.verts if not v.link_faces], context='VERTS')
    fm = bpy.data.meshes.new("Foot" + sx); fb.to_mesh(fm); fb.free()
    fo = bpy.data.objects.new("Foot" + sx, fm); bpy.context.scene.collection.objects.link(fo)
    sel(fo); sm_ = fo.modifiers.new("sub", 'SUBSURF'); sm_.levels = 2; bpy.ops.object.modifier_apply(modifier="sub")
    fo.data.materials.append(SHELL); fo.data.materials.append(JOINT)
    g = fo.vertex_groups.new(name="foot_" + sx); g.add(list(range(len(fo.data.vertices))), 1.0, 'REPLACE')
    feet.append(fo)

# ---- cut the human head and feet away, join the mask and the moulded feet in
fidx = [body.vertex_groups[n].index for n in ("foot_l", "foot_r", "ball_l", "ball_r")]
bm2 = bmesh.new(); bm2.from_mesh(body.data); dlx = bm2.verts.layers.deform.active
def fw_foot(f): return sum(sum(v[dlx].get(i, 0.0) for i in fidx) for v in f.verts) / len(f.verts)
bmesh.ops.delete(bm2, geom=[f for f in bm2.faces if fw_head(f, dlx) > 0.5 or fw_foot(f) > 0.6], context='FACES')
bm2.to_mesh(body.data); bm2.free()
arm_mod = [m_ for m_ in body.modifiers if m_.type == 'ARMATURE']
body.modifiers.clear()
bpy.ops.object.select_all(action='DESELECT')
for o in [mask] + feet: o.select_set(True)
body.select_set(True); bpy.context.view_layer.objects.active = body
bpy.ops.object.join()
am = body.modifiers.new("Armature", 'ARMATURE'); am.object = rig
print("NB mask/feet joined; verts", len(body.data.vertices))
if "stop1" in argv:
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "stage1.blend")); raise SystemExit

bm = bmesh.new(); bm.from_mesh(body.data); bm.verts.ensure_lookup_table()
dl = bm.verts.layers.deform.active
gi = {g.name: g.index for g in body.vertex_groups}
headw = {v: w(v, "head") for v in bm.verts}

# ---------------- panel layout: joints (dark, sunk) and seams (thin dark gaps) ----------------
def band(c, centre, axis, half_w, radius):
    d = c - centre
    along = d.dot(axis)
    return abs(along) < half_w and (d - axis * along).length < radius

bands = []   # (centre, axis, half width, radius)
for sx in ("l", "r"):
    ua = (bt("upperarm_" + sx) - bh("upperarm_" + sx)).normalized()
    la = (bt("lowerarm_" + sx) - bh("lowerarm_" + sx)).normalized()
    ha = (bt("hand_" + sx) - bh("hand_" + sx)).normalized()
    ta = (bt("thigh_" + sx) - bh("thigh_" + sx)).normalized()
    ca = (bt("calf_" + sx) - bh("calf_" + sx)).normalized()
    fa = (bt("foot_" + sx) - bh("foot_" + sx)).normalized()
    bands += [(bh("upperarm_" + sx) + ua * 0.035, ua, 0.016, 0.075),     # shoulder ring
              (bh("lowerarm_" + sx), la, 0.026, 0.06),                    # elbow
              (bh("hand_" + sx) - la * 0.004, la, 0.012, 0.045),          # wrist
              (bh("thigh_" + sx) + ta * 0.085, ta, 0.016, 0.11),          # hip ring
              (bh("calf_" + sx), ca, 0.032, 0.075),                       # knee
              (bh("foot_" + sx) + Vector((0, 0, 0.012)), ca, 0.013, 0.07)]  # ankle
    for f in ("index", "middle", "ring", "pinky", "thumb"):
        for k in ("02", "03"):
            n = f"{f}_{k}_{sx}"
            if n in B:
                bands.append((bh(n), (bt(n) - bh(n)).normalized(), 0.0035, 0.014))
seams = []
z_ab = bh("spine_02").z; z_ch = bh("spine_03").z + 0.02
for z in (z_ab, z_ch, bh("spine_01").z - 0.02, (z_ab + z_ch) * 0.5 + 0.035):
    seams.append((Vector((0, 0, z)), Vector((0, 0, 1)), 0.006, 0.24))
# lengthwise seams: sternum and the panel lines either side of it (front), the spine channel (back);
# shoulder-cap seams where the chest plate meets the shoulder; these cut the body into plates, not skin
vseams = []   # (centre, axis, half width, radius, predicate on the face centre)
z_mid = (bh("pelvis").z + bh("neck_01").z) * 0.5
front = lambda c: c.y < -0.02 and torso(c)
backp = lambda c: c.y > 0.03 and torso(c)
vseams.append((Vector((0, 0, z_mid)), Vector((1, 0, 0)), 0.005, 0.5, front))
for sx in (-1, 1):
    vseams.append((Vector((sx * 0.105, 0, z_mid)), Vector((1, 0, 0)), 0.0045, 0.5, lambda c: front(c) and c.z < z_ch - 0.01))
    vseams.append((Vector((sx * 0.155, 0, z_mid)), Vector((1, 0, 0)), 0.0045, 0.5, lambda c: torso(c) and c.z > z_ch - 0.06))
SPINE_HW = 0.017
# the neck is a dark mechanical collar: one clean ring band from the shoulders up under the head
NECK_LO, NECK_HI = bh("neck_01").z + 0.004, bh("head").z + 0.012
neck_c = Vector((0, (bh("neck_01").y + bh("head").y) * 0.5 + 0.01, (NECK_LO + NECK_HI) * 0.5))
bands.append((neck_c, Vector((0, 0, 1)), (NECK_HI - NECK_LO) * 0.5, 0.072))
for sx in ("l", "r"):   # a lengthwise seam down the outer side of each upper arm and thigh: panels, not a sleeve
    pass

# the face slot for the sensor, and a piece broken out of the right cheek
top0 = max(v.co.z for v in bm.verts)
EYE_Z = top0 - 0.118
HOLE = Vector((-0.036, 0, EYE_Z - 0.05))
def face_front(c): return c.y < head_c.y - 0.03 and c.z > bh("head").z
def torso(c): return abs(c.x) < 0.2 and bh("pelvis").z - 0.05 < c.z < bh("neck_01").z
def is_joint(c): return any(band(c, *b) for b in bands)
def faceplate(c): return c.z > bh("head").z + 0.01
FP_Y = head_c.y - 0.012          # the plane where the faceplate meets the skull
def is_seam(c, f):
    if torso(c) and any(band(c, *b) for b in seams): return True
    if any(band(c, ce, ax, hw, R) and pr(c) for (ce, ax, hw, R, pr) in vseams): return True
    if faceplate(c) and abs(c.y - FP_Y) < 0.0035: return True                 # faceplate / skull seam
    if backp(c) and abs(c.x) < SPINE_HW: return True                            # dark mechanical spine channel
    hw = sum(headw.get(v, 0.0) for v in f.verts) / len(f.verts)
    if faceplate(c) and c.y > FP_Y and abs(c.x) < 0.0032: return True        # a seam over the skull, front to back
    if faceplate(c) and abs(c.x) > 0.062 and abs(c.z - (head_c.z - 0.012)) < 0.03 and abs(c.y - (head_c.y + 0.01)) < 0.03: return True   # ears become dark sensor pucks
    # vertical seams: sternum line and the spine line, short side seams under the arms
    return False
bad = []
# cut every joint ring and seam with real planes first, so their edges run straight and clean
def near(f, centre, axis, hw, R, torso_only):
    c = f.calc_center_median(); d = c - centre; a = d.dot(axis)
    return abs(a) < hw + 0.03 and (d - axis * a).length < R and (not torso_only or torso(c))
def vg_w(v, name):
    i = gi.get(name)
    return v[dl].get(i, 0.0) if i is not None else 0.0
for (ce, ax, hw, R, pr) in vseams:
    for sg in (-1.0, 1.0):
        fs = [f for f in bm.faces if band(f.calc_center_median(), ce, ax, hw + 0.03, R) and pr(f.calc_center_median())]
        if not fs: continue
        geom = list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}) + fs
        bmesh.ops.bisect_plane(bm, geom=geom, plane_co=ce + ax * hw * sg, plane_no=ax, dist=0.0002)
for sg in (-1.0, 1.0):
    fs = [f for f in bm.faces if faceplate(f.calc_center_median()) and abs(f.calc_center_median().y - FP_Y) < 0.03]
    geom = list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}) + fs
    if fs: bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector((0, FP_Y + 0.0035 * sg, 0)), plane_no=Vector((0, 1, 0)), dist=0.0002)
    fs = [f for f in bm.faces if faceplate(f.calc_center_median()) and f.calc_center_median().y > FP_Y and abs(f.calc_center_median().x) < 0.03]
    geom = list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}) + fs
    if fs: bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector((0.0032 * sg, 0, 0)), plane_no=Vector((1, 0, 0)), dist=0.0002)
    fs = [f for f in bm.faces if backp(f.calc_center_median()) and abs(f.calc_center_median().x) < SPINE_HW + 0.03]
    geom = list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}) + fs
    if fs: bmesh.ops.bisect_plane(bm, geom=geom, plane_co=Vector((SPINE_HW * sg, 0, 0)), plane_no=Vector((1, 0, 0)), dist=0.0002)
for lst, tor in ((bands, False), (seams, True)):
    for (centre, axis, hw, R) in lst:
        fs = [f for f in bm.faces if near(f, centre, axis, hw, R, tor)]
        if not fs: continue
        for sg in (-1.0, 1.0):
            geom = list({e for f in fs for e in f.edges}) + list({v for f in fs for v in f.verts}) + fs
            bmesh.ops.bisect_plane(bm, geom=geom, plane_co=centre + axis * hw * sg, plane_no=axis, dist=0.0002)
            fs = [f for f in bm.faces if near(f, centre, axis, hw, R, tor)]
bm.faces.ensure_lookup_table()
for f in bm.faces:
    c = f.calc_center_median()
    if c.y < head_c.y - 0.02 and c.z > neck_cut + 0.04 and Vector((c.x - HOLE.x, 0, c.z - HOLE.z)).length < 0.019:
        bad.append(f); continue
    f.material_index = 1 if (is_joint(c) or is_seam(c, f)) else 0
bmesh.ops.delete(bm, geom=bad, context='FACES')
print("NB broken faces", len(bad))
bm.to_mesh(body.data); bm.free()

# ---------------- sensor slit and cheek crack: placed on the rest-pose face, carried by the head bone ----------------
bvh = BVHTree.FromObject(body, bpy.context.evaluated_depsgraph_get())
top = max(v.co.z for v in body.data.vertices)
eye_z = EYE_Z
def on_face(x, z, lift=0.0062):
    hit = bvh.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0)))
    return (hit[0] + Vector((0, -lift, 0))) if hit[0] is not None else None
slit = [p for p in (on_face(x, eye_z, 0.0072) for x in [i * 0.0062 - 0.031 for i in range(11)]) if p]
recess = [p for p in (on_face(x, eye_z, 0.0058) for x in [i * 0.0068 - 0.034 for i in range(11)]) if p]
crack = [p for p in (on_face(x, z) for x, z in [(-0.012, eye_z - 0.006), (-0.02, eye_z - 0.016), (-0.016, eye_z - 0.025),
                                                 (-0.026, eye_z - 0.034)]) if p]
crack3 = [p for p in (on_face(x, z) for x, z in [(-0.05, eye_z - 0.045), (-0.058, eye_z - 0.052), (-0.056, eye_z - 0.066)]) if p]
branch = [p for p in (on_face(x, z) for x, z in [(-0.03, eye_z - 0.068), (-0.022, eye_z - 0.08), (-0.026, eye_z - 0.094)]) if p]
print("NB face points", len(slit), len(crack), "eye z", round(eye_z, 3))

# ---------------- split into shell and joint objects; raise the panels, sink the joints ----------------
sel(body)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.mesh.separate(type='MATERIAL'); bpy.ops.object.mode_set(mode='OBJECT')
parts = [o for o in bpy.data.objects if o.type == 'MESH']
shell = [o for o in parts if o.data.materials and o.material_slots and any(p.material_index == 0 for p in o.data.polygons[:1])]
for o in parts:
    idx = o.data.polygons[0].material_index if len(o.data.polygons) else 0
    if idx == 0:
        m = o.modifiers.new("panel", 'SOLIDIFY'); m.thickness = 0.0055; m.offset = 1.0; m.use_rim = True; m.use_even_offset = False; m.use_quality_normals = True
        o.name = "ShellPart"
    else:
        m = o.modifiers.new("sink", 'DISPLACE'); m.direction = 'NORMAL'; m.mid_level = 0.0; m.strength = -0.0035
        o.name = "JointPart"

# ---------------- pose ----------------
def upd(): bpy.context.view_layer.update()
def pmat(n): return rig.pose.bones[n].matrix.copy()
def aim(n, d):
    pb = rig.pose.bones[n]; upd()
    M = pb.matrix.copy()
    cur = (M.to_3x3() @ Vector((0, 1, 0))).normalized()
    q = cur.rotation_difference(Vector(d).normalized())
    h = M.translation
    pb.matrix = Matrix.Translation(h) @ q.to_matrix().to_4x4() @ Matrix.Translation(-h) @ M
    upd()
def twist_to(n, across_from, across_to, want):
    """Roll bone n about its own axis so the vector between two child heads points along `want`."""
    pb = rig.pose.bones[n]; upd()
    M = pb.matrix.copy(); ax = (M.to_3x3() @ Vector((0, 1, 0))).normalized()
    a = rig.pose.bones[across_to].head - rig.pose.bones[across_from].head
    a = (a - ax * a.dot(ax)).normalized(); t = Vector(want); t = (t - ax * t.dot(ax)).normalized()
    ang = a.angle(t);
    if a.cross(t).dot(ax) < 0: ang = -ang
    h = M.translation
    from mathutils import Quaternion
    pb.matrix = Matrix.Translation(h) @ Quaternion(ax, ang).to_matrix().to_4x4() @ Matrix.Translation(-h) @ M
    upd()
def curl(n, deg):
    pb = rig.pose.bones[n]; pb.rotation_mode = 'XYZ'; pb.rotation_euler.x = math.radians(deg); upd()

rig.data.pose_position = 'POSE'
SX = {"l": 1.0, "r": -1.0}
if RIG:
    pass
elif SIT:
    aim("spine_01", (0, -0.06, 1)); aim("spine_02", (0, -0.1, 1)); aim("spine_03", (0, -0.14, 1))
    aim("neck_01", (0, -0.3, 1)); aim("head", (0, -0.1, 1))
    for sx, k in SX.items():
        aim("thigh_" + sx, (k * 0.07, -1, -0.03)); aim("calf_" + sx, (k * 0.015, 0.1, -1))
        aim("foot_" + sx, (0, -0.85, -0.5)); aim("ball_" + sx, (0, -1, 0.02))
    for sx, k in SX.items():
        S = rig.pose.bones["upperarm_" + sx].head.copy()
        knee = rig.pose.bones["calf_" + sx].head.copy()
        T = knee + Vector((-k * 0.012, 0.075, 0.07))
        l1 = B["upperarm_" + sx].length; l2 = B["lowerarm_" + sx].length
        dvec = T - S; d = min(dvec.length, l1 + l2 - 1e-3); dn = dvec.normalized()
        a = (l1 * l1 - l2 * l2 + d * d) / (2 * d); h = math.sqrt(max(l1 * l1 - a * a, 0))
        pole = Vector((k * 0.55, 0.7, -0.1)); pole = (pole - dn * pole.dot(dn)).normalized()
        E = S + dn * a + pole * h
        aim("upperarm_" + sx, E - S); aim("lowerarm_" + sx, T - E)
        aim("hand_" + sx, (k * 0.05, -1, -0.55))
        twist_to("hand_" + sx, "index_01_" + sx, "pinky_01_" + sx, (k, 0, 0))
        for f in ("index", "middle", "ring", "pinky"):
            curl(f"{f}_02_{sx}", 22); curl(f"{f}_03_{sx}", 16)
else:
    aim("neck_01", (0, -0.12, 1)); aim("head", (0, -0.03, 1))
    for sx, k in SX.items():
        aim("upperarm_" + sx, (k * 0.13, 0.02, -1)); aim("lowerarm_" + sx, (k * 0.05, -0.16, -1))
        aim("hand_" + sx, (k * 0.02, -0.06, -1))
        twist_to("hand_" + sx, "index_01_" + sx, "pinky_01_" + sx, (0, 1, 0))
        for f in ("index", "middle", "ring", "pinky"):
            curl(f"{f}_02_{sx}", 12); curl(f"{f}_03_{sx}", 10)
        aim("thigh_" + sx, (k * 0.035, 0.0, -1)); aim("calf_" + sx, (0, 0.015, -1))
upd()
head_rest = B["head"].matrix_local.copy()
head_pose = rig.pose.bones["head"].matrix.copy()
HEAD_DELTA = head_pose @ head_rest.inverted()
head_pivot = rig.pose.bones["head"].head.copy()

for o in [o for o in bpy.data.objects if o.type == 'MESH']:
    sel(o)
    for m in list(o.modifiers):
        if RIG and m.type == 'ARMATURE': continue
        bpy.ops.object.modifier_apply(modifier=m.name)
    if not RIG: o.parent = None

# face details, carried into the posed head; they belong to the head group
deco = []
def tube(name, pts, r, material):
    pts = [tuple(HEAD_DELTA @ p) for p in pts]
    o = curve_tube(name, pts, r, material)
    vg = o.vertex_groups.new(name="head"); vg.add(list(range(len(o.data.vertices))), 1.0, 'REPLACE')
    deco.append(o)
if len(recess) > 2: tube("slit_recess", recess, 0.0042, FACE)
if len(slit) > 2: tube("slit", slit, 0.0019, SENSOR)
if len(crack) > 2: tube("crack", crack, 0.0013, FACE)
if len(branch) > 2: tube("crack2", branch, 0.0011, FACE)
if len(crack3) > 2: tube("crack3", crack3, 0.001, FACE)
# dark mechanics behind the broken-out piece: an inner skull, an actuator, a few wires
core = new_obj("core", None, JOINT) if False else None
cbm = bmesh.new(); bmesh.ops.create_uvsphere(cbm, u_segments=24, v_segments=16, radius=1.0)
for v in cbm.verts: v.co = Vector((v.co.x * 0.048, v.co.y * 0.06, v.co.z * 0.06)) + head_c + Vector((0, 0.0, -0.01))
cm = bpy.data.meshes.new("core"); cbm.to_mesh(cm); cbm.free()
co = bpy.data.objects.new("core", cm); bpy.context.scene.collection.objects.link(co); co.data.materials.append(JOINT)
co.matrix_world = HEAD_DELTA
vg = co.vertex_groups.new(name="head"); vg.add(list(range(len(cm.vertices))), 1.0, 'REPLACE'); deco.append(co)
hp = on_face(HOLE.x, HOLE.z + 0.03, 0.0)
if hp is not None: hp = hp + Vector((0, 0.01, -0.03))     # just behind the broken-out piece
if hp is not None:
    for k, (dx, dz) in enumerate([(0.006, 0.004), (-0.005, -0.003), (0.0, -0.008)]):
        a = hp + Vector((dx, -0.004, dz)); b = hp + Vector((dx * 0.4, 0.03, dz + 0.01))
        tube(f"wire{k}", [a, (a + b) * 0.5 + Vector((0, 0, 0.003)), b], 0.0016, JOINT)

mesh_objs = [o for o in bpy.data.objects if o.type == 'MESH']
robot = join(mesh_objs, "ZaryaUY")
if not RIG: bpy.data.objects.remove(rig, do_unlink=True)

# drop anything loose, then ground it: feet on the floor, pelvis over the origin
_b = bmesh.new(); _b.from_mesh(robot.data)
bmesh.ops.delete(_b, geom=[v for v in _b.verts if not v.link_faces], context='VERTS'); _b.to_mesh(robot.data); _b.free()
mn_z = min((robot.matrix_world @ v.co).z for v in robot.data.vertices)
pel = Vector((0, 0, 0))
off = Vector((-pel.x, 0.0, -mn_z)) if not RIG else Vector((0, 0, 0))
if SIT:
    pass
robot.location += off; head_pivot += off
sel(robot); bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
print("NB robot dims", tuple(round(v, 3) for v in robot.dimensions), "head pivot", tuple(round(v, 3) for v in head_pivot))

smart_uv(robot, 60, 0.003)


def shell_nodes(nt):
    pos = N.position(nt)
    z = N.sep_z(nt, pos)[2]
    base = (0.5, 0.49, 0.45)           # off-white grey ceramic, yellowed; never clean white
    grime_c = (0.24, 0.21, 0.16)
    dust_c = (0.4, 0.36, 0.29)
    occ = N.ao(nt, 0.05, 16)
    cav = N.math_(nt, 'MULTIPLY', N.math_(nt, 'SUBTRACT', 1.0, occ), 2.6)      # grime in the crevices and panel gaps
    big = N.noise(nt, pos, 6.0, 8, 0.62)
    blotch = N.ramp(nt, big, 0.52, 0.74)
    streak = N.noise(nt, pos, 9.0, 4, 0.5, stretch=(1.0, 1.0, 0.12))
    streak = N.ramp(nt, streak, 0.56, 0.76)
    low = N.ramp(nt, z, 0.5, 0.0)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', blotch, 0.5), base, grime_c)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', streak, 0.3), c, grime_c)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', low, 0.7), c, dust_c)
    c = N.mix(nt, cav, c, (0.13, 0.12, 0.1))
    scr = N.noise(nt, pos, 70.0, 2, 0.5, stretch=(1.0, 0.08, 1.0))
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', N.ramp(nt, scr, 0.71, 0.78), 0.5), c, (0.22, 0.21, 0.19))
    soot = N.ramp(nt, N.noise(nt, pos, 3.5, 6, 0.6), 0.55, 0.7)                  # soot patches
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', soot, 0.55), c, (0.08, 0.075, 0.07))
    oil = N.ramp(nt, N.noise(nt, pos, 12.0, 3, 0.55, stretch=(1.0, 1.0, 0.35)), 0.66, 0.72)   # oily runs
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', oil, 0.6), c, (0.12, 0.1, 0.07))
    fine = N.noise(nt, pos, 150.0, 2, 0.5)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', N.ramp(nt, fine, 0.63, 0.8), 0.22), c, (0.86, 0.85, 0.81))
    return c


bake_material([robot], "Shell", 2048, shell_nodes, os.path.join(OUT, f"zarya_{POSE}_shell.png"), samples=16)

if RIG:
    import zarya_anim
    zarya_anim.build(rig, robot, OUT)
    raise SystemExit
# split the head off at the collar seam
sel(robot)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='DESELECT'); bpy.ops.object.mode_set(mode='OBJECT')
hg = robot.vertex_groups["head"].index
for v in robot.data.vertices:
    v.select = any(g.group == hg and g.weight > 0.5 for g in v.groups)
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_mode(type='VERT'); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
headobj = [o for o in bpy.context.scene.objects if o.type == 'MESH' and o != robot][0]
headobj.name = headobj.data.name = "Head"
robot.name = robot.data.name = "Body"
set_origin(headobj, head_pivot)
for o in (robot, headobj):
    o.vertex_groups.clear()
    sel(o); bpy.ops.object.shade_smooth()
export_glb(os.path.join(OUT, f"zarya_{POSE}.glb"), [robot, headobj])
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, f"zarya_{POSE}.blend"))
print("NB done", POSE)
