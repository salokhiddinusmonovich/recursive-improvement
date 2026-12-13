# ZARYA-UY home robot (NII "ZARYA", 2040). Original design for this project.
# Human-proportioned (1.75 m), smooth matte off-white shell panels over dark joints and cables, a slim oval faceplate
# with one soft sensor, arms a little too long, articulated fingers. Worn after three days outside.
# blender -b -noaudio --python zarya.py -- <out_dir> <stand|sit>
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from mathutils import Vector, Matrix
from common import *
import nodes as N

argv = sys.argv[sys.argv.index("--") + 1:]
OUT, POSE = argv[0], argv[1]
reset()

SHELL = mat("Shell", (0.72, 0.71, 0.67), rough=0.62)
JOINT = mat("Joint", (0.035, 0.035, 0.04), rough=0.45, metal=0.3)
CABLE = mat("Cable", (0.015, 0.015, 0.017), rough=0.55)
FACE = mat("Face", (0.012, 0.014, 0.016), rough=0.32, metal=0.1)
SENSOR = mat("Sensor", (0.75, 0.8, 0.85), rough=0.3, emit=(0.85, 0.92, 1.0), emit_strength=2.2)   # faint cold white slit
PLATE = mat("Faceplate", (0.5, 0.5, 0.48), rough=0.85)                                         # flat matte, a shade greyer than the shell

sit = POSE == "sit"

# ---- pose (degrees). Bones point down (-Z) for limbs, up (+Z) for the spine. Forward is -Y.
P = dict(
    pelvis=(0, 0, 0), spine=(0, 0, 0), chest=(0, 0, 0), neck=(3, 0, 0), head=(5, 4, 0),
    sh=(-4, -5, 0), el=(-10, 0, 0), wr=(-6, 0, 80), fing=(14, 18, 16), thumb=(10, 15),
    hip=(0, 0, 0), knee=(0, 0, 0), ank=(0, 0, 0),
)
if sit:
    P.update(spine=(5, 0, 0), chest=(6, 0, 0), neck=(4, 0, 0), head=(16, 3, 0),
             sh=(18, 7, 0), el=(-80, 0, 0), wr=(-12, 0, 180), fing=(30, 34, 26), thumb=(18, 20),
             hip=(-88, 0, 0), knee=(86, 0, 0), ank=(2, 0, 0))

THIGH, SHIN, ANKLE_H = 0.43, 0.42, 0.085
UPPER, FORE, PALM = 0.32, 0.30, 0.095
hipZ = ANKLE_H + SHIN + THIGH + 0.05
if sit:
    hipZ = 0.555
root = M((0, 0, hipZ), P["pelvis"])

parts = {"body": [], "head": []}


def add(group, bm, material, world, local=None, name="part"):
    o = new_obj(name, bm, material, world @ (local or Matrix()))
    parts[group].append(o)
    return o


def shell_limb(world, length, r0, r1, sx=1.0, sy=1.0, inset=0.035):
    """A shell segment over a dark core: the shell stops short of both joints so the joints show."""
    add("body", pill(length - 2 * inset, r0, r1, sx, sy, cap=0.5), SHELL, world, M((0, 0, -inset)), "shell")
    add("body", pill(length, r0 * 0.55, r1 * 0.55, segs=12, rings=4, cap=0.2), JOINT, world, None, "core")


def joint(world, r, length=None, axis_x=True, group="body"):
    length = length or r * 1.6
    rot = (0, 90, 0) if axis_x else (0, 0, 0)
    add(group, pill(length, r, r, segs=16, rings=6, cap=0.45), JOINT, world, M((length / 2 if axis_x else 0, 0, 0), rot) if axis_x else M((0, 0, length / 2)), "joint")


# ---- spine
spine = root @ M((0, 0, 0.10), P["spine"])
chest = spine @ M((0, 0, 0.22), P["chest"])
neck = chest @ M((0, 0, 0.205), P["neck"])
head = neck @ M((0, 0, 0.115), P["head"])   # a slightly too-long neck

# pelvis shell (wide, flattened front-back), abdomen of dark rings, chest shell (waisted, flat back)
add("body", pill(0.17, 0.152, 0.112, 1.0, 0.66, cap=0.3, profile=lambda t: 1.0 - 0.15 * t * t, axis=-1), SHELL, root, M((0, 0, 0.07)), "pelvis")
for i in range(4):
    add("body", pill(0.035, 0.088 - i * 0.004, 0.088 - i * 0.004, 1.0, 0.78, segs=18, rings=4, cap=0.5, axis=1), JOINT, root, M((0, 0, 0.075 + i * 0.04)), "abs")
chest_prof = lambda t: 0.78 + 0.30 * min(1.0, t * 1.6) - 0.06 * max(0.0, t - 0.8) * 5
add("body", pill(0.33, 0.13, 0.17, 1.0, 0.62, cap=0.22, profile=chest_prof, axis=1), SHELL, spine, M((0, 0.006, 0.03)), "chest")
# collarbone plate and a sternum ridge (no lines that read as a face)
add("body", rounded_box(0.22, 0.12, 0.05, 0.022, 3), SHELL, chest, M((0, 0.004, 0.125)), "collar")
# a chest seam and a small status window, a back battery panel
add("body", rounded_box(0.022, 0.006, 0.008, 0.002, 2), FACE, chest, M((0.075, -0.104, 0.12)), "status")
add("body", rounded_box(0.17, 0.03, 0.2, 0.012, 3), SHELL, chest, M((0, 0.10, 0.06)), "pack")
# neck: dark column with exposed cables
add("body", pill(0.15, 0.024, 0.021, segs=14, rings=8, cap=0.2, axis=1), JOINT, neck, M((0, 0, -0.03)), "neck")
# exposed cable bundles around the thin spine of the neck, front and sides
for k, (x, y, r) in enumerate([(0.026, 0.0, 0.006), (-0.026, 0.0, 0.006), (0.016, -0.02, 0.0045), (-0.016, -0.02, 0.0045), (0.0, 0.026, 0.0065), (0.008, -0.026, 0.0035)]):
    pts = [neck @ Vector((x * 1.5, y * 1.3 + 0.01, -0.05)), neck @ Vector((x * 1.25, y * 1.1, 0.04)), head @ Vector((x * 0.9, y * 0.9 + 0.012, -0.02)), head @ Vector((x * 0.7, y * 0.6 + 0.02, 0.02))]
    parts["body"].append(curve_tube("cable", [tuple(p) for p in pts], r, CABLE))

# ---- head: slim vertical oval, smooth; a dark faceplate oval in front, one soft sensor
# ---- head: small, narrow, elongated like a human skull; a flat matte faceplate; one thin horizontal slit
add("head", ellipsoid(0.066, 0.088, 0.112, 32, 22), SHELL, head, M((0, 0.01, 0.112)), "cranium")
add("head", ellipsoid(0.054, 0.07, 0.07, 28, 16), SHELL, head, M((0, -0.004, 0.06)), "jaw")              # narrower lower face
PC, PR = (0.0, -0.038, 0.098), (0.05, 0.05, 0.088)                                                   # faceplate: a curved face surface, flush
add("head", ellipsoid(PR[0], PR[1], PR[2], 36, 22), PLATE, head, M(PC), "faceplate")
def on_plate(x, z, lift=0.0006):
    q = 1.0 - (x / PR[0]) ** 2 - ((z - PC[2]) / PR[2]) ** 2
    return (x, PC[1] - PR[1] * math.sqrt(max(q, 0.0)) - lift, z)
sy = on_plate(0.0, 0.122)[1]
add("head", rounded_box(0.07, 0.008, 0.011, 0.003, 2), FACE, head, M((0, sy + 0.001, 0.122)), "slit_recess")
add("head", rounded_box(0.06, 0.004, 0.0032, 0.0012, 1), SENSOR, head, M((0, sy - 0.0015, 0.122)), "slit")
add("head", pill(0.03, 0.022, 0.026, segs=14, rings=4, cap=0.3, axis=1), JOINT, head, M((0, 0.008, -0.012)), "jaw_joint")
# a cracked faceplate panel: a dark split from the slit down the right cheek, a branch, a chip
crack = [on_plate(x, z) for x, z in [(0.01, 0.116), (0.017, 0.104), (0.013, 0.093), (0.024, 0.079), (0.03, 0.064), (0.028, 0.05)]]
parts["head"].append(curve_tube("crack", [tuple(head @ Vector(p)) for p in crack], 0.0015, CABLE))
branch = [on_plate(x, z) for x, z in [(0.017, 0.104), (0.03, 0.1), (0.039, 0.092)]]
parts["head"].append(curve_tube("crack2", [tuple(head @ Vector(p)) for p in branch], 0.0011, CABLE))
add("head", ellipsoid(0.008, 0.003, 0.006, 10, 6), FACE, head, M(on_plate(0.026, 0.07, 0.0)), "chip")
# seam where the faceplate meets the skull
for sx in (1, -1):
    add("head", pill(0.006, 0.012, 0.012, segs=12, rings=2, cap=0.5), JOINT, head, M((sx * 0.065, 0.006, 0.11), (0, sx * 90, 0)), "ear")

# ---- arms
for s in (1, -1):
    sh = chest @ M((s * 0.205, 0.0, 0.19), (P["sh"][0], s * P["sh"][1], P["sh"][2]))
    add("body", ellipsoid(0.062, 0.068, 0.048, 20, 14), SHELL, sh, M((s * 0.006, 0, 0.022)), "shoulder")
    add("body", ellipsoid(0.045, 0.045, 0.045, 16, 10), JOINT, sh, None, "shoulder_j")
    shell_limb(sh, UPPER, 0.046, 0.04, 1.0, 0.92)
    el = sh @ M((0, 0, -UPPER), P["el"])
    add("body", ellipsoid(0.037, 0.04, 0.037, 16, 10), JOINT, el, None, "elbow")
    # elbow cables (outside of the joint)
    pts = [sh @ Vector((s * 0.03, 0.02, -UPPER + 0.07)), el @ Vector((s * 0.045, 0.03, 0)), el @ Vector((s * 0.03, 0.015, -0.08))]
    parts["body"].append(curve_tube("ecable", [tuple(p) for p in pts], 0.0048, CABLE))
    shell_limb(el, FORE, 0.039, 0.03, 1.0, 0.85)
    wr = el @ M((0, 0, -FORE), (P["wr"][0], 0, P["wr"][2] if sit else -s * P["wr"][2]))
    add("body", ellipsoid(0.026, 0.024, 0.024, 14, 10), JOINT, wr, None, "wrist")
    # palm: thin rounded block, back of the hand is shell
    add("body", rounded_box(0.07, 0.026, PALM, 0.011, 3), SHELL, wr, M((0, 0, -0.016 - PALM / 2)), "palm")
    for i, (fx, flen) in enumerate([(0.026, 0.92), (0.009, 1.0), (-0.009, 0.97), (-0.025, 0.82)]):
        f = wr @ M((fx * s, 0, -0.016 - PALM), (0, 0, 0))
        segl = [0.042 * flen, 0.031 * flen, 0.024 * flen]
        for k in range(3):
            f = f @ M((0, 0, 0), (-P["fing"][k] * (1 if k else 0.8), 0, 0))
            add("body", ellipsoid(0.0085, 0.0085, 0.0085, 10, 6), JOINT, f, None, "knuckle")
            add("body", pill(segl[k] - 0.006, 0.0078, 0.0068 if k < 2 else 0.006, segs=10, rings=5, cap=0.6), SHELL, f, M((0, 0, -0.003)), "phalanx")
            f = f @ M((0, 0, -segl[k]))
    # thumb: from the side of the palm, angled in
    t = wr @ M((s * 0.034, -0.012, -0.03), (-25, s * 35, 0))
    for k, l in enumerate([0.038, 0.03]):
        t = t @ M((0, 0, 0), (-P["thumb"][k], 0, 0))
        add("body", ellipsoid(0.009, 0.009, 0.009, 10, 6), JOINT, t, None, "tknuckle")
        add("body", pill(l - 0.006, 0.0085, 0.007, segs=10, rings=5, cap=0.6), SHELL, t, M((0, 0, -0.003)), "tphal")
        t = t @ M((0, 0, -l))

# ---- legs
for s in (1, -1):
    hp = root @ M((s * 0.098, 0, -0.045), P["hip"])
    add("body", ellipsoid(0.055, 0.055, 0.055, 16, 10), JOINT, hp, None, "hip_j")
    shell_limb(hp, THIGH, 0.074, 0.056, 1.0, 0.9, inset=0.04)
    kn = hp @ M((0, 0, -THIGH), P["knee"])
    add("body", ellipsoid(0.046, 0.048, 0.046, 16, 10), JOINT, kn, None, "knee_j")
    add("body", ellipsoid(0.042, 0.022, 0.05, 16, 10), SHELL, kn, M((0, -0.04, 0.0)), "kneecap")
    shell_limb(kn, SHIN, 0.056, 0.04, 1.0, 0.95, inset=0.035)
    an = kn @ M((0, 0, -SHIN), P["ank"])
    add("body", ellipsoid(0.032, 0.032, 0.032, 14, 8), JOINT, an, None, "ankle")
    # foot: long, slim, rounded; a dark sole
    add("body", rounded_box(0.085, 0.235, 0.06, 0.025, 3), SHELL, an, M((0, -0.05, -0.05)), "foot")
    add("body", rounded_box(0.088, 0.24, 0.016, 0.006, 2), JOINT, an, M((0, -0.05, -0.077)), "sole")

# ---- merge, UV, bake the worn shell, split head off
for o in parts["head"]:
    vg = o.vertex_groups.new(name="HEAD")
    vg.add(list(range(len(o.data.vertices))), 1.0, 'REPLACE')
allp = parts["body"] + parts["head"]
body = join(allp, "ZaryaUY")
smart_uv(body, 60, 0.004)


def shell_nodes(nt):
    pos = N.position(nt)
    z = N.sep_z(nt, pos)[2]
    base = (0.66, 0.65, 0.61)
    grime_c = (0.29, 0.26, 0.21)
    dust_c = (0.42, 0.38, 0.31)
    occ = N.ao(nt, 0.08, 16)
    # cavity grime: where AO is low
    cav = N.math_(nt, 'SUBTRACT', 1.0, occ)
    cav = N.math_(nt, 'MULTIPLY', cav, 2.2)
    big = N.noise(nt, pos, 7.0, 8, 0.62)
    blotch = N.ramp(nt, big, 0.52, 0.72)
    streak = N.noise(nt, pos, 9.0, 4, 0.5, stretch=(1.0, 1.0, 0.12))
    streak = N.ramp(nt, streak, 0.55, 0.75)
    low = N.ramp(nt, z, 0.55, 0.0)                     # dust from the feet up
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', blotch, 0.62), base, grime_c)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', streak, 0.35), c, grime_c)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', low, 0.75), c, dust_c)
    c = N.mix(nt, cav, c, (0.12, 0.11, 0.1))
    fine = N.noise(nt, pos, 140.0, 2, 0.5)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', N.ramp(nt, fine, 0.62, 0.8), 0.25), c, (0.85, 0.84, 0.8))   # tiny scuffs
    # scuffs: thin dark scratch strokes and rubbed-bare patches
    scr = N.noise(nt, pos, 60.0, 2, 0.5, stretch=(1.0, 0.08, 1.0))
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', N.ramp(nt, scr, 0.7, 0.78), 0.55), c, (0.2, 0.19, 0.17))
    return c


tex_png = os.path.join(OUT, f"zarya_{POSE}_shell.png")
bake_material([body], "Shell", 2048, shell_nodes, tex_png, samples=16)

bpy.ops.object.select_all(action='DESELECT')
body.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.mode_set(mode='EDIT')
bpy.ops.mesh.select_all(action='DESELECT')
body.vertex_groups.active_index = body.vertex_groups["HEAD"].index
bpy.ops.object.vertex_group_select()
bpy.ops.mesh.separate(type='SELECTED')
bpy.ops.object.mode_set(mode='OBJECT')
headobj = [o for o in bpy.context.scene.objects if o.type == 'MESH' and o != body][0]
headobj.name = "Head"
headobj.data.name = "Head"
body.name = "Body"
set_origin(headobj, head.translation)
for o in (body, headobj):
    o.vertex_groups.clear()
# glTF: forward -Y (Blender) becomes +Z
export_glb(os.path.join(OUT, f"zarya_{POSE}.glb"), [body, headobj])
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, f"zarya_{POSE}.blend"))
