# Night exterior for the NII windows: a grey dead city in fog (Tashkent 2040), rendered as 3 parallax layers.
# Run: bpyenv/bin/python -I city.py OUTDIR
import bpy, math, random, sys, os
import numpy as np

OUT = sys.argv[-1]
os.makedirs(OUT, exist_ok=True)
R = random.Random(1979)
FOG = (0.06, 0.064, 0.072)     # grey-blue fog, linear
DENS = 0.0033                   # fog density per metre (mid blocks keep their window grids, 800 m+ mostly grey)

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'
sc.cycles.device = 'CPU'
sc.cycles.samples = 24   # emission-only scene: converges fast
sc.cycles.use_denoising = False   # the denoiser smeared the window grids into mush
sc.render.resolution_x, sc.render.resolution_y = 4096, 2048   # ~37 px per degree: crisp through a 1.5 m window
sc.render.image_settings.file_format = 'PNG'
sc.render.image_settings.color_mode = 'RGBA'
sc.render.image_settings.color_depth = '16'
sc.view_settings.view_transform = 'Standard'
sc.render.film_transparent = True

cam_d = bpy.data.cameras.new("cam"); cam_d.lens_unit = 'FOV'; cam_d.angle = math.radians(110); cam_d.clip_end = 5000
cam = bpy.data.objects.new("cam", cam_d); sc.collection.objects.link(cam); sc.camera = cam
cam.location = (0, 0, 7.0); cam.rotation_euler = (math.radians(91.5), 0, 0)   # looks +Y, slightly down

def coll(name):
    c = bpy.data.collections.new(name); sc.collection.children.link(c); return c
C_FAR, C_MID, C_NEAR = coll("far"), coll("mid"), coll("near")

# ---------- material: emissive surface whose colour fades into fog by camera distance ----------
def fogmat(name, base, tex=None, height_glow=0.0, emis_tex=None, emis_k=1.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; N = nt.nodes; L = nt.links; N.clear()
    out = N.new("ShaderNodeOutputMaterial")
    em = N.new("ShaderNodeEmission")
    camd = N.new("ShaderNodeCameraData")
    # fog factor = 1 - exp(-d * dens)
    mul = N.new("ShaderNodeMath"); mul.operation = 'MULTIPLY'; mul.inputs[1].default_value = -DENS
    ex = N.new("ShaderNodeMath"); ex.operation = 'EXPONENT'
    inv = N.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0
    L.new(camd.outputs["View Distance"], mul.inputs[0]); L.new(mul.outputs[0], ex.inputs[0]); L.new(ex.outputs[0], inv.inputs[1])
    col = N.new("ShaderNodeRGB"); col.outputs[0].default_value = (*base, 1)
    surf = col.outputs[0]
    if tex:
        it = N.new("ShaderNodeTexImage"); it.image = tex; it.interpolation = 'Closest'
        uv = N.new("ShaderNodeTexCoord")
        L.new(uv.outputs["UV"], it.inputs[0])
        mm = N.new("ShaderNodeMix"); mm.data_type = 'RGBA'; mm.blend_type = 'MULTIPLY'; mm.inputs[0].default_value = 1.0
        L.new(surf, mm.inputs[6]); L.new(it.outputs[0], mm.inputs[7]); surf = mm.outputs[2]
    if height_glow > 0:   # sodium city glow from below: brighter low on the facade
        geo = N.new("ShaderNodeNewGeometry"); sep = N.new("ShaderNodeSeparateXYZ"); L.new(geo.outputs["Position"], sep.inputs[0])
        mr = N.new("ShaderNodeMapRange"); mr.inputs[1].default_value = 0; mr.inputs[2].default_value = 22; mr.inputs[3].default_value = height_glow; mr.inputs[4].default_value = 0
        L.new(sep.outputs[2], mr.inputs[0])
        add = N.new("ShaderNodeMix"); add.data_type = 'RGBA'; add.blend_type = 'ADD'
        L.new(mr.outputs[0], add.inputs[0]); L.new(surf, add.inputs[6]); add.inputs[7].default_value = (0.014, 0.008, 0.0035, 1); surf = add.outputs[2]
    if emis_tex:
        it2 = N.new("ShaderNodeTexImage"); it2.image = emis_tex; it2.interpolation = 'Closest'
        uv2 = N.new("ShaderNodeTexCoord"); L.new(uv2.outputs["UV"], it2.inputs[0])
        sc2 = N.new("ShaderNodeMix"); sc2.data_type = 'RGBA'; sc2.blend_type = 'ADD'; sc2.inputs[0].default_value = emis_k
        L.new(surf, sc2.inputs[6]); L.new(it2.outputs[0], sc2.inputs[7]); surf = sc2.outputs[2]
    fm = N.new("ShaderNodeMix"); fm.data_type = 'RGBA'
    L.new(inv.outputs[0], fm.inputs[0]); L.new(surf, fm.inputs[6]); fm.inputs[7].default_value = (*FOG, 1)
    L.new(fm.outputs[2], em.inputs[0]); L.new(em.outputs[0], out.inputs[0])
    return m

# ---------- facade textures: panel blocks, mostly dark windows, a few lit ----------
def facade_imgs(floors, cols, seed):
    rr = np.random.default_rng(seed)
    cw, ch = 8, 8
    W, H = cols * cw, floors * ch
    base = np.full((H, W, 4), 1.0, np.float32)
    emis = np.zeros((H, W, 4), np.float32); emis[..., 3] = 1
    panel = 0.85 + 0.15 * rr.random((floors, cols))
    for f in range(floors):
        for c in range(cols):
            y0, x0 = f * ch, c * cw
            base[y0:y0 + ch, x0:x0 + cw, :3] = panel[f, c]
            # window hole 4x3 px in the panel, dark glass
            base[y0 + 2:y0 + 6, x0 + 2:x0 + 6, :3] = 0.25
            r = rr.random()
            if f > 0 and r < 0.07:   # few people left: warm lamps, a TV-blue room here and there, readable through the fog
                k = rr.choice([np.array([1.0, 0.62, 0.3]), np.array([1.0, 0.62, 0.3]), np.array([0.55, 0.65, 1.0]), np.array([0.9, 0.85, 0.7])])
                emis[y0 + 2:y0 + 6, x0 + 2:x0 + 6, :3] = k * (0.3 + 0.45 * rr.random())
            if c % 4 == 1 and f > 0:   # loggia: dark recess with a lighter rail slab
                base[y0 + 1:y0 + 7, x0:x0 + cw, :3] = 0.35
                base[y0 + 1:y0 + 3, x0:x0 + cw, :3] = panel[f, c] * 0.8
        # horizontal panel joint line
        base[f * ch, :, :3] *= 0.6
    base = base[::-1].copy(); emis = emis[::-1].copy()
    def mk(name, arr):
        im = bpy.data.images.new(name, W, H, alpha=True, float_buffer=True)
        im.pixels.foreach_set(arr.ravel()); return im
    return mk(f"fac{seed}", base), mk(f"facE{seed}", emis)

def block(c, x, y, w, d, floors, yaw, seed, glow, ek=1.0):
    bpy.ops.mesh.primitive_cube_add(size=1)
    o = bpy.context.active_object
    for cc in o.users_collection: cc.objects.unlink(o)
    c.objects.link(o)
    h = floors * 2.9
    o.scale = (w, d, h); o.location = (x, y, h / 2); o.rotation_euler = (0, 0, math.radians(yaw))
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    # simple UV: each side maps the whole facade
    me = o.data
    while len(me.uv_layers): me.uv_layers.remove(me.uv_layers[0])   # the cube's own UVMap was the one rendered: 1/4 of the facade per side, giant windows
    uvl = me.uv_layers.new()
    for poly in me.polygons:
        n = poly.normal
        for li in poly.loop_indices:
            v = me.vertices[me.loops[li].vertex_index].co
            if abs(n.z) > 0.5: uvl.data[li].uv = (0.1, 0.1)
            elif abs(n.x) > 0.5: uvl.data[li].uv = ((v.y / d) + 0.5, (v.z / h) + 0.5)
            else: uvl.data[li].uv = ((v.x / w) + 0.5, (v.z / h) + 0.5)
    cols = max(4, int(w / 3.2))
    b, e = facade_imgs(floors, cols, seed)
    tone = 0.009 + 0.008 * R.random()
    o.data.materials.append(fogmat(f"blk{seed}", (tone, tone * 1.02, tone * 1.06), b, glow, e, ek))
    rm = fogmat(f"roof{seed}", (tone * 0.8, tone * 0.8, tone * 0.85))
    import mathutils
    rot = mathutils.Matrix.Rotation(math.radians(yaw), 3, 'Z')
    for k in range(R.randint(1, 3)):   # lift machine rooms
        off = rot @ mathutils.Vector((R.uniform(-w * 0.35, w * 0.35), 0, 0))
        boxobj(c, (x + off.x, y + off.y, h + 1.4), (R.uniform(3, 6), R.uniform(4, 6), 2.8), rm, (0, 0, math.radians(yaw)))
    for k in range(R.randint(0, 4)):   # TV antennas
        off = rot @ mathutils.Vector((R.uniform(-w * 0.45, w * 0.45), R.uniform(-d * 0.3, d * 0.3), 0))
        cyl(c, (x + off.x, y + off.y, h + 2.0), 0.06 if dist_ok(x, y) else 0.3, 4.0, rm, 5)
    return o

def dist_ok(x, y): return math.hypot(x, y) < 400

def boxobj(c, loc, size, mat, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1)
    o = bpy.context.active_object
    for cc in o.users_collection: cc.objects.unlink(o)
    c.objects.link(o); o.location = loc; o.scale = size; o.rotation_euler = rot
    o.data.materials.append(mat); return o

def cyl(c, loc, r, h, mat, verts=12, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=h)
    o = bpy.context.active_object
    for cc in o.users_collection: cc.objects.unlink(o)
    c.objects.link(o); o.location = loc; o.rotation_euler = rot
    o.data.materials.append(mat); return o

def light_dot(c, loc, r, color, k):
    m = bpy.data.materials.new("dot"); m.use_nodes = True
    em = m.node_tree.nodes["Principled BSDF"]
    em.inputs["Emission Color"].default_value = (*color, 1); em.inputs["Emission Strength"].default_value = k
    em.inputs["Base Color"].default_value = (0, 0, 0, 1)
    bpy.ops.mesh.primitive_uv_sphere_add(radius=r, segments=10, ring_count=6)
    o = bpy.context.active_object
    for cc in o.users_collection: cc.objects.unlink(o)
    c.objects.link(o); o.location = loc; o.data.materials.append(m); return o

# ---------- FAR: blocks 350-1400 m, the TV tower, sky ----------
for i in range(70):
    a = math.radians(R.uniform(-62, 62)); dist = R.uniform(380, 1400)
    x, y = math.sin(a) * dist, math.cos(a) * dist
    fl = R.choice([9, 9, 12, 16, 5])
    block(C_FAR, x, y, R.uniform(25, 110), R.uniform(12, 16), fl, R.uniform(-30, 30) + math.degrees(a), 100 + i, 0.5, 0.8)
# TV tower: tripod legs, shaft, two pods, spire, red aviation lights (Tashkent-like, simplified)
tw = fogmat("tower", (0.012, 0.012, 0.014), height_glow=0.0)
TX, TY = -260.0, 1150.0
for k in range(3):
    ang = k * 2.094
    leg = cyl(C_FAR, (TX + math.cos(ang) * 28, TY + math.sin(ang) * 28, 55), 3.2, 125, tw, 8)
    leg.rotation_euler = (math.sin(ang) * 0.22, -math.cos(ang) * 0.22, 0)
cyl(C_FAR, (TX, TY, 170), 5.0, 230, tw, 12)
cyl(C_FAR, (TX, TY, 105), 16, 10, tw, 20)
cyl(C_FAR, (TX, TY, 235), 13, 14, tw, 20)
cyl(C_FAR, (TX, TY, 320), 1.6, 110, tw, 8)
for z in (115, 245, 300, 372):
    light_dot(C_FAR, (TX, TY - 6, z), 2.4, (1.0, 0.05, 0.02), 60)
for i in range(5):   # chimneys of a heating plant with red lights
    cx = 420 + i * 35
    cyl(C_FAR, (cx, 980, 60), 5, 120, tw, 10); light_dot(C_FAR, (cx, 975, 121), 1.8, (1, 0.05, 0.02), 50)

# ---------- MID: blocks 110-340 m with street lamps below ----------
for i in range(34):
    a = math.radians(R.uniform(-60, 60)); dist = R.uniform(115, 330)
    x, y = math.sin(a) * dist, math.cos(a) * dist
    fl = R.choice([5, 9, 9, 12])
    block(C_MID, x, y, R.uniform(20, 70), R.uniform(11, 14), fl, R.uniform(-15, 15) + math.degrees(a) * 0.6, 300 + i, 1.0, 1.4)
# sodium lamps along a road that crosses at ~85 m
pole = fogmat("pole", (0.03, 0.03, 0.032))
for i in range(-7, 8):
    x = i * 32 + R.uniform(-3, 3); y = 85 + i * 4
    if R.random() < 0.25: continue          # dead lamps
    cyl(C_MID, (x, y, 5), 0.13, 10, pole, 6)
    boxobj(C_MID, (x, y - 1.0, 10), (0.15, 2.0, 0.15), pole)
    warm = R.random() < 0.8
    light_dot(C_MID, (x, y - 1.9, 9.85), 0.35, (1.0, 0.55, 0.18) if warm else (0.75, 0.85, 1.0), 40 if warm else 25)

# ---------- NEAR: yard fence, bare trees, an old lamp post, transformer box (18-60 m) ----------
dark = fogmat("near", (0.022, 0.022, 0.024))
for i in range(-40, 41):
    x = i * 1.25
    cyl(C_NEAR, (x, 26 + abs(x) * 0.02, 1.0), 0.03, 2.0, dark, 5)
for z in (0.25, 1.8):
    for i in range(-10, 10):
        boxobj(C_NEAR, (i * 5 + 2.5, 26 + abs(i * 5 + 2.5) * 0.02, z), (5.0, 0.04, 0.05), dark)

def branch(c, p, d, length, r, depth):
    if depth == 0 or length < 0.4: return
    q = (p[0] + d[0] * length, p[1] + d[1] * length, p[2] + d[2] * length)
    mid = ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, (p[2] + q[2]) / 2)
    o = cyl(c, mid, r, length, dark, 5)
    # orient along d
    import mathutils
    o.rotation_euler = mathutils.Vector(d).to_track_quat('Z', 'Y').to_euler()
    n = 2 if depth > 2 else 3
    for k in range(n):
        nd = mathutils.Vector((d[0] + R.uniform(-0.9, 0.9), d[1] + R.uniform(-0.5, 0.5), d[2] + R.uniform(-0.1, 0.6))).normalized()
        branch(c, q, tuple(nd), length * R.uniform(0.55, 0.75), r * 0.62, depth - 1)

for (tx, ty, s) in [(-14, 34, 1.0), (9, 40, 1.15), (31, 31, 0.9), (-36, 45, 1.2), (52, 52, 1.0), (-58, 38, 0.85), (22, 58, 1.1)]:
    branch(C_NEAR, (tx, ty, 0), (0, 0, 1), 4.2 * s, 0.22 * s, 6)
# old lamp post in the yard, dim and flickering-looking warm
cyl(C_NEAR, (-6, 30, 3.5), 0.09, 7, dark, 6)
boxobj(C_NEAR, (-6, 29.5, 7), (0.1, 1.0, 0.1), dark)
light_dot(C_NEAR, (-6, 29.05, 6.9), 0.22, (1.0, 0.6, 0.25), 25)
boxobj(C_NEAR, (17, 30, 1.2), (3.0, 2.0, 2.4), dark)   # transformer kiosk
# ground: wet asphalt plane far to horizon (near layer, so it hides under the fog)
gm = fogmat("ground", (0.018, 0.018, 0.02))
bpy.ops.mesh.primitive_plane_add(size=1); g = bpy.context.active_object
for cc in g.users_collection: cc.objects.unlink(g)
C_FAR.objects.link(g); g.scale = (6000, 6000, 1); g.location = (0, 2900, 0); g.data.materials.append(gm)

# ---------- world: overcast night, orange city glow low, fog colour at horizon ----------
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
N = w.node_tree.nodes; L = w.node_tree.links
bg = N["Background"]; tc = N.new("ShaderNodeTexCoord"); sep = N.new("ShaderNodeSeparateXYZ")
L.new(tc.outputs["Generated"], sep.inputs[0])
ramp = N.new("ShaderNodeValToRGB"); L.new(sep.outputs[2], ramp.inputs[0])
ramp.color_ramp.elements[0].position = 0.0; ramp.color_ramp.elements[0].color = (0.11, 0.095, 0.085, 1)
ramp.color_ramp.elements[1].position = 0.35; ramp.color_ramp.elements[1].color = (0.022, 0.025, 0.031, 1)
e = ramp.color_ramp.elements.new(0.12); e.color = (*FOG, 1)
L.new(ramp.outputs[0], bg.inputs[0]); bg.inputs[1].default_value = 1.0

def render(layer, transparent):
    for cname, c in (("far", C_FAR), ("mid", C_MID), ("near", C_NEAR)):
        c.hide_render = cname != layer
    sc.render.film_transparent = transparent
    sc.render.filepath = os.path.join(OUT, f"ext_{layer}.png")
    bpy.ops.render.render(write_still=True)

render("far", False)
render("mid", True)
render("near", True)
print("done")
