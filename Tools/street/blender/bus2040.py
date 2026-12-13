# 2040 driverless electric city bus, Tashkent (original, unbranded). Shell, glass, interior, wheels.
# Functional parts (LED face, route displays, folding doors, lamp strips, lights, seat points) are added in Unity
# (NBStreetBus.cs) at the same coordinates.
# Coordinates below are written in the bus's Unity frame (x right = door side, y up, z front) and mapped with U().
# blender -b -noaudio --python bus2040.py -- <out_dir>
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
from mathutils import Vector, Matrix
from common import *
import nodes as N

OUT = sys.argv[sys.argv.index("--") + 1:][0]
reset()


def U(x, y, z):
    """Unity bus frame -> Blender (glTF export + glTFast's X flip bring it back)."""
    return Vector((-x, -z, y))


def Ux(v):
    """Blender -> Unity bus frame."""
    return (-v.x, v.z, -v.y)


L, W, FL, WIN0, WIN1, ROOF = 12.0, 2.55, 0.38, 1.02, 2.5, 2.95
HW, ZB, ZF = W / 2, -L / 2, L / 2
D0, D1 = 1.95, 3.2
WHEELS = [(-1.05, 4.3), (1.05, 4.3), (-1.05, -3.5), (1.05, -3.5)]
ARCH_Z = [4.3, -3.5]


def over_wheel(z, pad=0.65):
    return any(abs(z - wz) < pad for wz in ARCH_Z)
ARCH_R = 0.6

PAINT = mat("Paint", (0.8, 0.8, 0.78), rough=0.45)
GLASS = mat("Glass", (0.05, 0.07, 0.08), rough=0.08, metal=0.0, alpha=0.32)
TRIM = mat("Trim", (0.03, 0.03, 0.033), rough=0.5)
LINING = mat("Lining", (0.55, 0.57, 0.58), rough=0.6)
FLOOR = mat("Floor", (0.2, 0.2, 0.2), rough=0.85)
SEAT = mat("Seat", (0.2, 0.3, 0.5), rough=0.4)
POLE = mat("Pole", (0.85, 0.65, 0.05), rough=0.35, metal=0.4)
TYRE = mat("Tyre", (0.025, 0.025, 0.025), rough=0.8)
RIM = mat("Rim", (0.35, 0.36, 0.37), rough=0.4, metal=0.7)
BUTTON = mat("Button", (0.5, 0.05, 0.04), rough=0.4, emit=(1.0, 0.08, 0.05), emit_strength=1.5)
SCREEN = mat("Screen", (0.01, 0.012, 0.014), rough=0.15)
STRAP = mat("Strap", (0.06, 0.06, 0.065), rough=0.7)

objs = {"shell": [], "glass": [], "inside": [], "wheels": []}


def place(group, bm, material, at=(0, 0, 0), rot=(0, 0, 0), name="p"):
    """at/rot in the Unity frame (rot: degrees about Unity x, y, z)."""
    o = new_obj(name, bm, material, Matrix.Translation(U(*at)) @ M((0, 0, 0), (rot[0], -rot[2], rot[1])))
    objs[group].append(o)
    return o


def box(group, material, c, size, bevel=0.01, segs=2, name="box"):
    # size in Unity axes -> Blender axes (x, z, y)
    return place(group, rounded_box(size[0], size[2], size[1], bevel, segs), material, c, name=name)


def tube(group, material, a, b, r, segs=12, name="tube"):
    bm, m = tube_between(U(*a), U(*b), r, segs)
    o = new_obj(name, bm, material, m)
    objs[group].append(o)
    return o


# ======================= the shell =======================
bm = bmesh.new()
bmesh.ops.create_cube(bm, size=1.0)
for v in bm.verts:   # Blender: x width, y length, z height
    v.co = Vector((v.co.x * W, v.co.y * L, 0.32 + (v.co.z + 0.5) * (ROOF - 0.32)))
bm.edges.ensure_lookup_table()
vert_edges = [e for e in bm.edges if abs(e.verts[0].co.z - e.verts[1].co.z) > 1]
bmesh.ops.bevel(bm, geom=vert_edges, offset=0.36, segments=6, affect='EDGES', profile=0.5)
top_edges = [e for e in bm.edges if e.verts[0].co.z > ROOF - 0.01 and e.verts[1].co.z > ROOF - 0.01 and (e.verts[0].co - e.verts[1].co).length > 0.001
             and not (abs(e.verts[0].co.x) < HW - 0.5 and abs(e.verts[1].co.x) < HW - 0.5 and abs(e.verts[0].co.y) < L / 2 - 0.5)]
top_edges = [e for e in bm.edges if all(v.co.z > ROOF - 0.01 for v in e.verts) and e.is_boundary is False and len(e.link_faces) == 2
             and any(f.normal.z < 0.5 for f in e.link_faces)]
bmesh.ops.bevel(bm, geom=top_edges, offset=0.26, segments=5, affect='EDGES', profile=0.5)
bot_edges = [e for e in bm.edges if all(v.co.z < 0.33 for v in e.verts) and any(f.normal.z > -0.5 for f in e.link_faces)]
bmesh.ops.bevel(bm, geom=bot_edges, offset=0.05, segments=2, affect='EDGES', profile=0.5)
# cut planes so windows, pillars, door and arches get clean edges
cuts_z = [0.38, 0.62, 0.86, 0.98, WIN0, 1.1, WIN1, 2.32]
cuts_y = []
zs = []
z = ZB + 1.6
while z < ZF - 0.8:
    zs.append(z)
    z += 1.6
for zc in zs:
    cuts_y += [zc - 0.06, zc + 0.06]
cuts_y += [D0 - 0.12, D0, D1, D1 + 0.12, ZF - 0.36, ZB + 0.36]
for _, wz in WHEELS[::2]:
    for k in range(-7, 8):
        cuts_y.append(wz + k * 0.1)
for _, wz in WHEELS[::2]:
    for k in range(1, 12):
        cuts_z.append(0.32 + k * 0.07)
for cz in sorted(set(cuts_z)):
    g = bm.verts[:] + bm.edges[:] + bm.faces[:]
    bmesh.ops.bisect_plane(bm, geom=g, plane_co=(0, 0, cz), plane_no=(0, 0, 1))
for cy in sorted(set(cuts_y)):
    g = bm.verts[:] + bm.edges[:] + bm.faces[:]
    bmesh.ops.bisect_plane(bm, geom=g, plane_co=(0, -cy, 0), plane_no=(0, 1, 0))
# raked windscreen: pull the upper front back
for v in bm.verts:
    uz = -v.co.y
    if uz > ZF - 0.9 and v.co.z > 1.0:
        k = (v.co.z - 1.0) / (ROOF - 1.0)
        v.co.y += 0.3 * k * k * max(0.0, (uz - (ZF - 0.9)) / 0.9)
bm.faces.ensure_lookup_table()
kill, glass_faces = [], []
for f in bm.faces:
    c = f.calc_center_median()
    ux, uy, uz = -c.x, c.z, -c.y
    side = abs(f.normal.x) > 0.6
    front = f.normal.y < -0.6 or (uz > ZF - 0.5 and f.normal.y < -0.2)
    rear = f.normal.y > 0.6
    # door opening (right side = Unity +X = Blender -X)
    if side and ux > 0 and D0 < uz < D1 and uy < 2.32:
        kill.append(f); continue
    # wheel arches
    if side and any(abs(uz - wz) < ARCH_R + 0.03 and math.hypot(uz - wz, uy - 0.48) < ARCH_R for _, wz in WHEELS):
        kill.append(f); continue
    if side and WIN0 < uy < WIN1 and ZB + 0.36 < uz < ZF - 0.36:
        pillar = any(abs(uz - zc) < 0.06 for zc in zs) or (ux > 0 and (D0 - 0.12 < uz < D0 or D1 < uz < D1 + 0.12))
        if not pillar:
            glass_faces.append(f)
    elif front and 0.98 < uy < ROOF - 0.08:
        glass_faces.append(f)
    elif rear and 1.2 < uy < 2.4 and abs(ux) < HW - 0.3:
        glass_faces.append(f)
    elif not side and not front and not rear and f.normal.z < -0.5:
        kill.append(f)            # the underside: not needed
gl = bmesh.new()
# copy glass faces into their own mesh
vmap = {}
for f in glass_faces:
    vs = []
    for v in f.verts:
        if v not in vmap:
            vmap[v] = gl.verts.new(v.co)
        vs.append(vmap[v])
    gl.faces.new(vs)
bmesh.ops.delete(bm, geom=list(set(kill + glass_faces)), context='FACES')
shell = new_obj("Shell", bm, PAINT)
objs["shell"].append(shell)
glass = new_obj("Glass", gl, GLASS)
objs["glass"].append(glass)
for p in shell.data.polygons:
    p.use_smooth = True
# panel thickness so the cut edges (door, arches) don't look paper-thin
so = shell.modifiers.new("solid", 'SOLIDIFY')
so.thickness = 0.035
so.offset = -1

# arch liners and trims
for x, wz in WHEELS:
    sx = 1 if x > 0 else -1
    bmA = bmesh.new()
    for i in range(17):
        a = math.pi * i / 16
        for r, dx in ((ARCH_R, 0.0), (ARCH_R + 0.06, 0.0), (ARCH_R + 0.06, -0.02), (ARCH_R, -0.02)):
            pass
    # liner: half-tube inside the arch
    segs = 18
    rows = []
    for i in range(segs + 1):
        a = math.pi * i / segs
        ring = []
        for dx in (HW + 0.01, HW - 0.45):
            ring.append(bmA.verts.new(U(sx * dx, 0.48 + math.sin(a) * ARCH_R, wz + math.cos(a) * ARCH_R)))
        rows.append(ring)
    for i in range(segs):
        bmA.faces.new((rows[i][0], rows[i + 1][0], rows[i + 1][1], rows[i][1]))
    bmesh.ops.recalc_face_normals(bmA, faces=bmA.faces)
    for f in bmA.faces:
        f.normal_flip()
    o = new_obj("ArchLiner", bmA, TRIM)
    o.modifiers.new("s", 'SOLIDIFY').thickness = 0.02
    objs["shell"].append(o)
    # rubber lip around the arch
    pts = [U(sx * (HW + 0.02), 0.48 + math.sin(math.pi * i / 12) * (ARCH_R + 0.03), wz + math.cos(math.pi * i / 12) * (ARCH_R + 0.03)) for i in range(13)]
    objs["shell"].append(curve_tube("ArchLip", [tuple(p) for p in pts], 0.03, TRIM))

# bumpers, skirt, window rubber, pillars
box("shell", TRIM, (0, 0.4, ZF + 0.03), (W - 0.5, 0.2, 0.12), 0.04, 3, "BumperF")
box("shell", TRIM, (0, 0.4, ZB - 0.03), (W - 0.5, 0.2, 0.12), 0.04, 3, "BumperR")
for sx in (1, -1):
    box("shell", TRIM, (sx * (HW + 0.005), WIN0 - 0.015, 0), (0.03, 0.03, L - 0.9), 0.008, 1, "Rubber")
    box("shell", TRIM, (sx * (HW + 0.005), WIN1 + 0.015, 0), (0.03, 0.03, L - 0.9), 0.008, 1, "Rubber")
    for zc in zs:
        if not (sx > 0 and D0 - 0.3 < zc < D1 + 0.3):
            box("shell", TRIM, (sx * (HW + 0.008), (WIN0 + WIN1) / 2, zc), (0.025, WIN1 - WIN0, 0.11), 0.008, 1, "Pillar")
# roof battery pod, AC unit, front camera stalks (no mirrors)
box("shell", PAINT, (0, ROOF + 0.13, -0.3), (W - 0.75, 0.26, 5.6), 0.11, 4, "BatteryPod")
box("shell", TRIM, (0, ROOF + 0.27, -0.3), (W - 1.0, 0.02, 5.2), 0.01, 1, "PodVent")
box("shell", PAINT, (0, ROOF + 0.1, -4.6), (1.5, 0.2, 1.2), 0.08, 3, "AC")
for sx in (1, -1):
    a = (sx * (HW - 0.12), 2.3, ZF - 0.35)
    b = (sx * (HW + 0.32), 2.18, ZF - 0.05)
    tube("shell", TRIM, a, b, 0.025, 10, "CamStalk")
    box("shell", TRIM, (b[0], b[1] - 0.04, b[2] + 0.02), (0.09, 0.08, 0.16), 0.025, 3, "CamHead")
    box("shell", SCREEN, (b[0], b[1] - 0.04, b[2] + 0.105), (0.05, 0.04, 0.01), 0.004, 1, "CamLens")
    # sensor pods on the front corners (lidar)
    box("shell", TRIM, (sx * (HW - 0.3), ROOF - 0.05, ZF - 0.42), (0.18, 0.08, 0.18), 0.04, 3, "Lidar")
# under-window front: grille slats where a diesel bus would have one (battery cooling)
for k in range(4):
    box("shell", TRIM, (0, 0.55 + k * 0.05, ZF + 0.005), (1.0, 0.012, 0.02), 0.004, 1, "Slat")

# ======================= wheels =======================
for x, wz in WHEELS:
    sx = 1 if x > 0 else -1
    t = place("wheels", pill(0.3, 0.48, 0.48, segs=32, rings=8, cap=0.35, axis=1), TYRE, (sx * (HW - 0.02), 0.48, wz), (0, 0, -90 * sx), "Tyre")
    place("wheels", pill(0.04, 0.31, 0.31, segs=24, rings=3, cap=0.3, axis=1), RIM, (sx * (HW + 0.012), 0.48, wz), (0, 0, -90 * sx), "Rim")
    place("wheels", pill(0.05, 0.1, 0.1, segs=16, rings=3, cap=0.4, axis=1), TRIM, (sx * (HW + 0.04), 0.48, wz), (0, 0, -90 * sx), "Hub")
    for k in range(6):
        a = k * math.pi / 3
        box("wheels", TRIM, (sx * (HW + 0.02), 0.48 + math.sin(a) * 0.19, wz + math.cos(a) * 0.19), (0.02, 0.07, 0.07), 0.01, 1, "Hole")

# ======================= interior =======================
box("inside", FLOOR, (0, FL - 0.01, 0), (W - 0.12, 0.02, L - 0.2), 0.0, 0, "Floor")
box("inside", FLOOR, (HW - 0.4, 0.27, (D0 + D1) / 2), (0.7, 0.02, D1 - D0), 0.0, 0, "StepWell")
box("inside", TRIM, (HW - 0.06, 0.3, (D0 + D1) / 2), (0.02, 0.12, D1 - D0), 0.0, 0, "StepEdge")
# lining: lower walls (facing in), upper band and ceiling, rear wall
for sx in (1, -1):
    segs_z = [(ZB + 0.3, D0 - 0.12), (D1 + 0.12, ZF - 0.5)] if sx > 0 else [(ZB + 0.3, ZF - 0.5)]
    cut = []
    for z0, z1 in segs_z:
        a = z0
        for wz in sorted(ARCH_Z):
            if z0 < wz - 0.66 < z1:
                cut.append((a, wz - 0.66)); a = wz + 0.66
        cut.append((a, z1))
    for z0, z1 in cut:
        if z1 - z0 < 0.05:
            continue
        box("inside", LINING, (sx * (HW - 0.08), (FL + WIN0) / 2, (z0 + z1) / 2), (0.03, WIN0 - FL, z1 - z0), 0.0, 0, "LowerWall")
        box("inside", TRIM, (sx * (HW - 0.12), WIN0 + 0.01, (z0 + z1) / 2), (0.1, 0.03, z1 - z0), 0.01, 1, "Sill")
    for wz in ARCH_Z:   # wheel houses: dark boxes the arches open into
        box("inside", TRIM, (sx * (HW - 0.27), 0.7, wz), (0.5, 0.8, 1.34), 0.05, 3, "WheelHouse")
    box("inside", LINING, (sx * (HW - 0.12), 2.48, -0.2), (0.12, 0.1, L - 1.0), 0.03, 2, "UpperBand")
box("inside", LINING, (0, 2.55, -0.2), (W - 0.3, 0.03, L - 1.0), 0.0, 0, "Ceiling")
box("inside", LINING, (0, 0.8, ZB + 0.12), (W - 0.4, 0.84, 0.03), 0.0, 0, "RearWall")
# driver-less console (front left), a dead info screen hanging from the ceiling
box("inside", TRIM, (-HW + 0.75, 0.7, ZF - 0.85), (1.0, 0.64, 0.9), 0.06, 3, "Console")
box("inside", TRIM, (0.2, 2.38, ZF - 1.6), (0.75, 0.32, 0.06), 0.02, 2, "InfoBox")
box("inside", SCREEN, (0.2, 2.38, ZF - 1.636), (0.66, 0.24, 0.01), 0.004, 1, "InfoScreen")
tube("inside", POLE, (0.0, 2.54, ZF - 1.6), (0.0, 2.53, ZF - 1.6), 0.015, 8, "InfoMount")

# moulded seats: a curved shell (pan + back in one piece), on a pedestal, with a grab handle on top
def seat_mesh(width):
    prof = [(0.22, 0.47), (0.20, 0.5), (0.0, 0.505), (-0.17, 0.49), (-0.24, 0.55), (-0.26, 0.8), (-0.27, 1.05), (-0.25, 1.17)]
    bm = bmesh.new()
    nx = 6
    rows = []
    for i in range(nx + 1):
        x = -width / 2 + width * i / nx
        cup = 0.012 * math.cos((i / nx - 0.5) * math.pi) ** 2   # a slight dish across the seat
        rows.append([bm.verts.new(U(x, y - cup if k < 4 else y, z + (cup if k >= 4 else 0))) for k, (z, y) in enumerate(prof)])
    for i in range(nx):
        for k in range(len(prof) - 1):
            bm.faces.new((rows[i][k], rows[i][k + 1], rows[i + 1][k + 1], rows[i + 1][k]))
    return bm


rows_z = []
z = ZB + 0.8
while z < ZF - 1.8:
    rows_z.append(z)
    z += 0.85
seat_objs = []
for z in rows_z:
    pairs = [(-HW + 0.535, True)]
    if z < D0 - 0.6:
        pairs.append((HW - 0.535, False))
    for cx, left in pairs:
        if over_wheel(z, 0.75):
            continue
        for dx in (-0.21, 0.21):
            o = new_obj("SeatShell", seat_mesh(0.4), SEAT, Matrix.Translation(U(cx + dx, FL - 0.0, z)))
            o.modifiers.new("s", 'SOLIDIFY').thickness = 0.022
            sub = o.modifiers.new("sub", 'SUBSURF')
            sub.levels = 1
            sub.render_levels = 1
            objs["inside"].append(o)
            seat_objs.append(o)
        # pedestal on the aisle side, frame under the pan
        px = cx + (0.3 if left else -0.3)
        tube("inside", TRIM, (px, FL, z), (px, FL + 0.46, z), 0.03, 10, "Pedestal")
        box("inside", TRIM, (cx, FL + 0.44, z - 0.02), (0.82, 0.03, 0.3), 0.01, 1, "SeatFrame")
        # grab handle on the aisle corner of the backrest
        hx = cx + (0.36 if left else -0.36)
        pts = [U(hx, FL + 1.12, z - 0.27), U(hx, FL + 1.24, z - 0.24), U(hx, FL + 1.24, z - 0.16), U(hx, FL + 1.13, z - 0.14)]
        objs["inside"].append(curve_tube("GrabHandle", [tuple(p) for p in pts], 0.016, POLE))
# poles, rails, hanging straps, stop buttons
pole_z = [-3.5, -1.0, 1.65, 3.6]
for pz in pole_z:
    tube("inside", POLE, (0.12, FL, pz), (0.12, 2.54, pz), 0.02, 12, "Pole")
for z in rows_z:
    if z < D0 - 0.6:
        tube("inside", POLE, (HW - 1.0, FL, z + 0.2), (HW - 1.0, 2.54, z + 0.2), 0.02, 12, "Pole")
for pz in (D0 + 0.08, D1 - 0.08):
    tube("inside", POLE, (HW - 0.5, FL + 0.1, pz), (HW - 0.5, 2.3, pz), 0.022, 12, "DoorPole")
    tube("inside", POLE, (HW - 0.5, 2.3, pz), (HW - 0.2, 2.42, pz), 0.02, 10, "DoorPoleTop")
for x in (-0.45, 0.62):
    tube("inside", POLE, (x, 2.28, ZB + 0.5), (x, 2.28, ZF - 0.8), 0.016, 10, "Rail")
    for k in range(int((L - 1.6) / 0.5)):
        z = ZB + 0.8 + k * 0.5
        if abs(z - 0.75) < 0.2 or abs(z - (-0.1)) < 0.2:
            continue     # keep the view past the player's seat and the unit's seat clear
        sw = math.sin(k * 1.7) * 3
        box("inside", STRAP, (x, 2.17, z), (0.025, 0.2, 0.01), 0.004, 1, "Strap")
        pts = [U(x, 2.075, z), U(x, 1.99, z - 0.06), U(x, 1.985, z + 0.06), U(x, 2.075, z + 0.004)]
        objs["inside"].append(curve_tube("Ring", [tuple(p) for p in pts], 0.011, STRAP))
for pz in pole_z + [D0 + 0.08]:
    px = 0.12 if pz in pole_z else HW - 0.5
    box("inside", BUTTON, (px, 1.42, pz - 0.03), (0.05, 0.08, 0.03), 0.01, 2, "StopButton")
for z in rows_z[::2]:
    box("inside", BUTTON, (-HW + 0.11, 1.5, z), (0.012, 0.05, 0.05), 0.008, 1, "StopButtonWall")

# ======================= bakes =======================
def apply_mods(o):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    for m in list(o.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)


for g in objs.values():
    for o in g:
        if o.modifiers:
            apply_mods(o)

shellj = join(objs["shell"], "BusShell")
smart_uv(shellj, 60, 0.003)


def paint_nodes(nt):
    pos = N.position(nt)
    xyz = N.sep_z(nt, pos)
    bz = xyz[2]          # height
    by = xyz[1]          # -length
    white = (0.74, 0.74, 0.71)
    blue = (0.10, 0.27, 0.42)
    teal = (0.12, 0.45, 0.47)
    skirt = (0.2, 0.21, 0.22)
    # livery: faded blue band under the windows with a thin teal pin-stripe, dark skirt
    band = N.math_(nt, 'MULTIPLY', N.ramp(nt, bz, 0.5, 0.53), N.ramp(nt, bz, 0.95, 0.92))
    pin = N.math_(nt, 'MULTIPLY', N.ramp(nt, bz, 0.965, 0.975), N.ramp(nt, bz, 1.005, 0.995))
    low = N.ramp(nt, bz, 0.42, 0.38)
    fade = N.noise(nt, pos, 2.5, 4, 0.5)
    bandc = N.mix(nt, N.math_(nt, 'MULTIPLY', fade, 0.6), blue, (0.32, 0.45, 0.55))     # sun-faded patches
    c = N.mix(nt, band, white, bandc)
    c = N.mix(nt, pin, c, teal)
    c = N.mix(nt, low, c, skirt)
    # panel lines: every 1.6 m along the body below the windows, and a seam under the band
    fr = N.math_(nt, 'FRACT', N.math_(nt, 'DIVIDE', N.math_(nt, 'ADD', by, 0.0, False), 1.6, False), 0.0)
    line = N.ramp(nt, N.math_(nt, 'ABSOLUTE', N.math_(nt, 'SUBTRACT', fr, 0.5, False)), 0.497, 0.4995)
    line = N.math_(nt, 'MULTIPLY', line, N.ramp(nt, bz, 1.0, 0.98))
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', line, 0.8), c, (0.05, 0.05, 0.05))
    # grime: AO, streaks running down from the windows and the roof, road dirt from below
    occ = N.ao(nt, 0.25, 16)
    cav = N.math_(nt, 'MULTIPLY', N.math_(nt, 'SUBTRACT', 1.0, occ), 1.6)
    streak = N.ramp(nt, N.noise(nt, pos, 6.0, 5, 0.55, stretch=(1.0, 1.0, 0.08)), 0.5, 0.75)
    grime = (0.24, 0.22, 0.19)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', streak, 0.45), c, grime)
    road = N.math_(nt, 'MULTIPLY', N.ramp(nt, bz, 1.1, 0.35), N.ramp(nt, N.noise(nt, pos, 4.0, 6, 0.6), 0.35, 0.65))
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', road, 0.8), c, (0.33, 0.29, 0.23))
    dust = N.ramp(nt, bz, 2.8, 3.1)                     # dust on the roof
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', dust, 0.5), c, (0.45, 0.42, 0.36))
    c = N.mix(nt, cav, c, (0.08, 0.08, 0.07))
    return c


bake_material([shellj], "Paint", 2048, paint_nodes, os.path.join(OUT, "bus2040_paint.png"), samples=12)

inside = join(objs["inside"], "BusInterior")
smart_uv(inside, 60, 0.002)


def floor_nodes(nt):
    pos = N.position(nt)
    # rubber studs (a grid of dots), worn paths and dirt
    xyz = N.sep_z(nt, pos)
    gx = N.math_(nt, 'ABSOLUTE', N.math_(nt, 'SUBTRACT', N.math_(nt, 'FRACT', N.math_(nt, 'MULTIPLY', xyz[0], 22.0, False)), 0.5, False))
    gy = N.math_(nt, 'ABSOLUTE', N.math_(nt, 'SUBTRACT', N.math_(nt, 'FRACT', N.math_(nt, 'MULTIPLY', xyz[1], 22.0, False)), 0.5, False))
    d = N.math_(nt, 'ADD', N.math_(nt, 'MULTIPLY', gx, gx), N.math_(nt, 'MULTIPLY', gy, gy))
    stud = N.ramp(nt, d, 0.06, 0.04)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', stud, 0.6), (0.12, 0.12, 0.12), (0.2, 0.2, 0.2))
    aisle = N.ramp(nt, N.math_(nt, 'ABSOLUTE', xyz[0]), 0.5, 0.1)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', aisle, 0.4), c, (0.24, 0.23, 0.21))
    dirt = N.ramp(nt, N.noise(nt, pos, 3.0, 8, 0.65), 0.45, 0.7)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', dirt, 0.7), c, (0.2, 0.17, 0.13))
    leaves = N.ramp(nt, N.noise(nt, pos, 25.0, 2, 0.5), 0.72, 0.76)
    c = N.mix(nt, leaves, c, (0.32, 0.22, 0.1))
    occ = N.ao(nt, 0.2, 12)
    return N.mix(nt, N.math_(nt, 'MULTIPLY', N.math_(nt, 'SUBTRACT', 1.0, occ), 1.4), c, (0.02, 0.02, 0.02))


def seat_nodes(nt):
    pos = N.position(nt)
    occ = N.ao(nt, 0.15, 12)
    worn = N.ramp(nt, N.noise(nt, pos, 9.0, 6, 0.6), 0.5, 0.75)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', worn, 0.5), (0.11, 0.2, 0.36), (0.22, 0.28, 0.36))
    scratch = N.ramp(nt, N.noise(nt, pos, 60.0, 3, 0.5, stretch=(1.0, 6.0, 1.0)), 0.7, 0.78)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', scratch, 0.4), c, (0.4, 0.42, 0.45))
    return N.mix(nt, N.math_(nt, 'MULTIPLY', N.math_(nt, 'SUBTRACT', 1.0, occ), 1.5), c, (0.03, 0.04, 0.05))


def lining_nodes(nt):
    pos = N.position(nt)
    occ = N.ao(nt, 0.3, 12)
    stain = N.ramp(nt, N.noise(nt, pos, 4.0, 7, 0.6), 0.5, 0.72)
    c = N.mix(nt, N.math_(nt, 'MULTIPLY', stain, 0.5), (0.5, 0.52, 0.52), (0.33, 0.31, 0.27))
    return N.mix(nt, N.math_(nt, 'MULTIPLY', N.math_(nt, 'SUBTRACT', 1.0, occ), 1.3), c, (0.05, 0.05, 0.05))


bake_material([inside], "Floor", 2048, floor_nodes, os.path.join(OUT, "bus2040_floor.png"), samples=8)
bake_material([inside], "Seat", 2048, seat_nodes, os.path.join(OUT, "bus2040_seat.png"), samples=8)
bake_material([inside], "Lining", 2048, lining_nodes, os.path.join(OUT, "bus2040_lining.png"), samples=8)

wheels = join(objs["wheels"], "BusWheels")
# door side marker and front marker (Unity checks the import orientation with them)
mk = new_obj("Marker_DoorFront", ellipsoid(0.01, 0.01, 0.01, 6, 4), TRIM, Matrix.Translation(U(HW, 0.1, ZF)))
export_glb(os.path.join(OUT, "bus_2040.glb"), [shellj, glass, inside, wheels, mk])
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "bus_2040.blend"))
