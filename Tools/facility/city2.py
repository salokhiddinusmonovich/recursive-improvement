# Night city for the NII windows, v2: real 3D Soviet panel blocks (9/12/16-storey series) with loggias, glazed and
# broken balconies, panel seams, AC units, dishes, laundry, a burnt flat; moonlit cloudy sky, sodium street lamps,
# distance haze, the TV tower and the Tashkent City towers far off. Lit with Cycles (not flat emission).
# Output: ext_far.png (everything past ~60 m, opaque). The near layer (fence, trees) still comes from city.py.
# Run: bpyenv/bin/python -I city2.py OUTDIR [RESX]
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix

OUT = sys.argv[-2] if len(sys.argv) > 2 and sys.argv[-1].isdigit() else sys.argv[-1]
RESX = int(sys.argv[-1]) if sys.argv[-1].isdigit() else 4096
os.makedirs(OUT, exist_ok=True)
R = random.Random(2040)
FOG = (0.034, 0.037, 0.046)    # haze colour (linear), matches the sky at the horizon
DENS = 0.0016                  # per metre: 100 m 15 %, 400 m 47 %, 1500 m 91 %

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'
sc.cycles.samples = int(os.environ.get("SAMPLES", "96")); sc.cycles.use_denoising = True
sc.cycles.max_bounces = 4; sc.cycles.diffuse_bounces = 2; sc.cycles.glossy_bounces = 2
sc.render.resolution_x, sc.render.resolution_y = RESX, RESX // 2
sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_depth = '16'
sc.view_settings.view_transform = 'AgX'; sc.view_settings.exposure = float(os.environ.get("EXPO", "1.6"))
cam_d = bpy.data.cameras.new("cam"); cam_d.lens_unit = 'FOV'; cam_d.angle = math.radians(110); cam_d.clip_end = 6000
cam = bpy.data.objects.new("cam", cam_d); sc.collection.objects.link(cam); sc.camera = cam
cam.location = (0, 0, 7.0); cam.rotation_euler = (math.radians(91.5), 0, 0)      # same framing as city.py / the shader

# ------------------------------------------------------------------ materials (all fade into haze by camera distance)
def fogged(name, build):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; N = nt.nodes; L = nt.links; N.clear()
    out = N.new("ShaderNodeOutputMaterial")
    surf = build(nt)
    camd = N.new("ShaderNodeCameraData")
    mul = N.new("ShaderNodeMath"); mul.operation = 'MULTIPLY'; mul.inputs[1].default_value = -DENS
    ex = N.new("ShaderNodeMath"); ex.operation = 'EXPONENT'
    inv = N.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1.0
    L.new(camd.outputs["View Distance"], mul.inputs[0]); L.new(mul.outputs[0], ex.inputs[0]); L.new(ex.outputs[0], inv.inputs[1])
    fe = N.new("ShaderNodeEmission"); fe.inputs[0].default_value = (*FOG, 1); fe.inputs[1].default_value = 1.0
    mx = N.new("ShaderNodeMixShader"); L.new(inv.outputs[0], mx.inputs[0]); L.new(surf, mx.inputs[1]); L.new(fe.outputs[0], mx.inputs[2])
    L.new(mx.outputs[0], out.inputs[0])
    return m

def concrete(base, rust=0.5, rough=0.92, scale=1.0):
    def b(nt):
        N, L = nt.nodes, nt.links
        tc = N.new("ShaderNodeTexCoord")
        n1 = N.new("ShaderNodeTexNoise"); n1.inputs["Scale"].default_value = 0.35 * scale; n1.inputs["Detail"].default_value = 6
        L.new(tc.outputs["Object"], n1.inputs[0])
        r1 = N.new("ShaderNodeValToRGB"); r1.color_ramp.elements[0].color = (*[c * 0.62 for c in base], 1); r1.color_ramp.elements[1].color = (*[c * 1.12 for c in base], 1)
        r1.color_ramp.elements[0].position = 0.3; r1.color_ramp.elements[1].position = 0.7
        L.new(n1.outputs["Fac"], r1.inputs[0])
        col = r1.outputs[0]
        if rust > 0:   # rust / water streaks running down from every joint and sill
            mp = N.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (2.2, 2.2, 0.08)
            L.new(tc.outputs["Object"], mp.inputs[0])
            n2 = N.new("ShaderNodeTexNoise"); n2.inputs["Scale"].default_value = 6.0; n2.inputs["Detail"].default_value = 3
            L.new(mp.outputs[0], n2.inputs[0])
            r2 = N.new("ShaderNodeValToRGB"); r2.color_ramp.elements[0].position = 0.52; r2.color_ramp.elements[1].position = 0.68
            r2.color_ramp.elements[0].color = (0, 0, 0, 1); r2.color_ramp.elements[1].color = (1, 1, 1, 1)
            L.new(n2.outputs["Fac"], r2.inputs[0])
            mr = N.new("ShaderNodeMath"); mr.operation = 'MULTIPLY'; mr.inputs[1].default_value = rust
            L.new(r2.outputs[0], mr.inputs[0])
            mix = N.new("ShaderNodeMix"); mix.data_type = 'RGBA'
            L.new(mr.outputs[0], mix.inputs[0]); L.new(col, mix.inputs[6]); mix.inputs[7].default_value = (0.09, 0.06, 0.04, 1)
            col = mix.outputs[2]
        bs = N.new("ShaderNodeBsdfPrincipled"); bs.inputs["Roughness"].default_value = rough
        L.new(col, bs.inputs["Base Color"])
        bump = N.new("ShaderNodeBump"); bump.inputs["Strength"].default_value = 0.15
        L.new(n1.outputs["Fac"], bump.inputs["Height"]); L.new(bump.outputs[0], bs.inputs["Normal"])
        return bs.outputs[0]
    return b

def plain(col, rough=0.6, metal=0.0):
    def b(nt):
        bs = nt.nodes.new("ShaderNodeBsdfPrincipled"); bs.inputs["Base Color"].default_value = (*col, 1)
        bs.inputs["Roughness"].default_value = rough; bs.inputs["Metallic"].default_value = metal
        return bs.outputs[0]
    return b

def glass_dark():
    def b(nt):
        bs = nt.nodes.new("ShaderNodeBsdfPrincipled"); bs.inputs["Base Color"].default_value = (0.006, 0.007, 0.009, 1)
        bs.inputs["Roughness"].default_value = 0.08; bs.inputs["Specular IOR Level"].default_value = 0.6
        return bs.outputs[0]
    return b

def lit(col, k):
    def b(nt):
        N, L = nt.nodes, nt.links
        # a room behind a curtain: brighter middle, darker edges (object-space noise breaks up identical squares)
        tc = N.new("ShaderNodeTexCoord"); n = N.new("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = 1.6
        L.new(tc.outputs["Object"], n.inputs[0])
        r = N.new("ShaderNodeMapRange"); r.inputs[3].default_value = 0.45; r.inputs[4].default_value = 1.25
        L.new(n.outputs["Fac"], r.inputs[0])
        m = N.new("ShaderNodeMath"); m.operation = 'MULTIPLY'; m.inputs[1].default_value = k
        L.new(r.outputs[0], m.inputs[0])
        e = N.new("ShaderNodeEmission"); e.inputs[0].default_value = (*col, 1); L.new(m.outputs[0], e.inputs[1])
        return e.outputs[0]
    return b

def glow(col, k):
    def b(nt):
        e = nt.nodes.new("ShaderNodeEmission"); e.inputs[0].default_value = (*col, 1); e.inputs[1].default_value = k
        return e.outputs[0]
    return b

MATS = [
    fogged("panel", concrete((0.30, 0.295, 0.28), 0.55)),        # 0 facade panels
    fogged("body", concrete((0.12, 0.118, 0.112), 0.2)),         # 1 body / seams (dark)
    fogged("frame", plain((0.20, 0.19, 0.17), 0.8)),             # 2 window frames (old paint)
    fogged("glass", glass_dark()),                               # 3 dark glass (reflects the sky)
    fogged("litWarm", lit((1.0, 0.55, 0.22), 2.2)),              # 4
    fogged("litDim", lit((1.0, 0.68, 0.35), 0.9)),               # 5
    fogged("litTV", lit((0.45, 0.6, 1.0), 1.1)),                 # 6
    fogged("litCurtain", lit((0.9, 0.3, 0.12), 1.2)),            # 7
    fogged("rustMetal", plain((0.12, 0.07, 0.045), 0.75, 0.3)),  # 8 parapets, dishes, AC
    fogged("cloth", plain((0.35, 0.33, 0.30), 0.9)),             # 9 laundry
    fogged("soot", plain((0.012, 0.011, 0.010), 0.95)),          # 10 burnt
    fogged("loggia", concrete((0.24, 0.235, 0.22), 0.35, scale=2.0)),  # 11 balcony slabs and parapets
    fogged("hole", plain((0.004, 0.004, 0.004), 1.0)),           # 12 broken / unlit opening
    fogged("glassTower", plain((0.01, 0.014, 0.02), 0.05, 0.6)), # 13 glass skyscrapers
    fogged("red", glow((1.0, 0.04, 0.02), 40)),                  # 14 aviation lights
    fogged("asphalt", concrete((0.035, 0.035, 0.036), 0, 0.5, 0.3)),  # 15 ground (a little wet)
    fogged("sodium", glow((1.0, 0.5, 0.15), 60)),                # 16 lamp heads
    fogged("pole", plain((0.03, 0.03, 0.03), 0.6, 0.5)),         # 17
]
LITS = [4, 4, 5, 5, 6, 7]

# ------------------------------------------------------------------ geometry
def new_obj(name):
    me = bpy.data.meshes.new(name); o = bpy.data.objects.new(name, me); sc.collection.objects.link(o)
    for m in MATS: me.materials.append(m)
    return o, bmesh.new()

def box(bm, M, c, s, mi):
    r = bmesh.ops.create_cube(bm, size=1.0, matrix=M @ Matrix.Translation(c) @ Matrix.Diagonal((*s, 1.0)))
    fs = {f for v in r["verts"] for f in v.link_faces}
    for f in fs: f.material_index = mi

def cyl(bm, M, c, rad, h, mi, seg=10):
    r = bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=rad, radius2=rad, depth=h, matrix=M @ Matrix.Translation(c))
    for f in {f for v in r["verts"] for f in v.link_faces}: f.material_index = mi

def finish(o, bm):
    bm.normal_update(); bm.to_mesh(o.data); bm.free()
    for p in o.data.polygons: p.use_smooth = False

def block(x, y, yaw, cols, floors, depth=12.0, detail=2, burnt=False, lit_p=0.08):
    """panel block centred at (x, y); its front (local -Y) is turned by yaw. detail 2 = near/mid, 1 = far."""
    o, bm = new_obj("block")
    M = Matrix.Translation((x, y, 0)) @ Matrix.Rotation(yaw, 4, 'Z')
    CW, FH, PL = 3.2, 2.8, 0.9
    W = cols * CW; H = PL + floors * FH
    box(bm, M, (0, 0, H / 2), (W, depth, H), 1)
    box(bm, M, (0, 0, H + 0.45), (W + 0.1, depth + 0.1, 0.9), 11)                      # roof parapet band
    for k in range(R.randint(1, 3)):                                                   # lift machine rooms
        box(bm, M, (R.uniform(-W * 0.35, W * 0.35), R.uniform(-1, 1), H + 1.6), (R.uniform(3.5, 6), R.uniform(4, 6), 2.6), 1)
    if detail >= 2:
        for k in range(R.randint(2, 6)):                                               # TV aerials
            ax = R.uniform(-W * 0.45, W * 0.45); cyl(bm, M, (ax, R.uniform(-4, 4), H + 2.5), 0.03, 3.2, 8, 5)
            box(bm, M, (ax, 0, H + 3.6), (1.4, 0.04, 0.04), 8)
    fy = -depth / 2
    loggia_col = [(c % 4 in (1, 2)) for c in range(cols)]
    burn_c, burn_f = R.randrange(cols), R.randrange(2, max(3, floors - 2))
    for f in range(floors):
        z0 = PL + f * FH
        for c in range(cols):
            x0 = -W / 2 + c * CW; xc = x0 + CW / 2
            soot = burnt and abs(c - burn_c) <= 1 and burn_f <= f <= burn_f + 2
            if loggia_col[c] and f > 0:
                # loggia: slab + parapet + side fins, door and window behind; some glazed, some with broken glazing
                d = 1.25
                box(bm, M, (xc, fy - d / 2, z0 + 0.08), (CW - 0.06, d, 0.16), 11)
                pm = 10 if soot else (11 if R.random() < 0.7 else 8)
                box(bm, M, (xc, fy - d + 0.04, z0 + 0.16 + 0.5), (CW - 0.06, 0.08, 1.0), pm)
                if c % 4 == 1: box(bm, M, (x0 + 0.06, fy - d / 2, z0 + FH / 2), (0.12, d, FH), 11)
                else: box(bm, M, (x0 + CW - 0.06, fy - d / 2, z0 + FH / 2), (0.12, d, FH), 11)
                r = R.random()
                gm = 12 if soot else (R.choice(LITS) if r < lit_p else 3)
                box(bm, M, (xc - 0.55, fy - 0.02, z0 + 1.1), (0.8, 0.04, 2.1), gm)            # balcony door
                box(bm, M, (xc + 0.55, fy - 0.02, z0 + 1.45), (1.1, 0.04, 1.4), gm)           # window
                if detail >= 2:
                    rr = R.random()
                    if rr < 0.45 and not soot:   # glazed loggia: thin frames over the parapet, panes, a few broken
                        zt, zb = z0 + FH - 0.12, z0 + 1.16
                        box(bm, M, (xc, fy - d + 0.05, zt), (CW - 0.1, 0.06, 0.06), 2)
                        for k in range(5):
                            px = x0 + 0.08 + k * (CW - 0.16) / 4
                            box(bm, M, (px, fy - d + 0.05, (zt + zb) / 2), (0.05, 0.06, zt - zb), 2)
                            if k < 4:
                                broken = R.random() < 0.12
                                box(bm, M, (px + (CW - 0.16) / 8, fy - d + 0.06, (zt + zb) / 2), ((CW - 0.16) / 4 - 0.05, 0.01, zt - zb - 0.04), 12 if broken else 3)
                    elif rr < 0.6 and not soot:   # laundry line
                        box(bm, M, (xc, fy - d + 0.3, z0 + 2.2), (CW - 0.3, 0.01, 0.01), 2)
                        for k in range(R.randint(2, 5)):
                            box(bm, M, (x0 + 0.4 + R.uniform(0, CW - 0.8), fy - d + 0.3, z0 + 2.2 - 0.3), (R.uniform(0.25, 0.6), 0.01, R.uniform(0.3, 0.6)), 9)
                    if R.random() < 0.1:   # satellite dish on the parapet
                        cyl(bm, M, (xc + R.uniform(-1, 1), fy - d - 0.15, z0 + 1.3), 0.3, 0.06, 8, 12)
            else:
                # window panel: four pieces around a real recess, frame cross, glass (lit or dark)
                ww, wh, sill = (1.5 if c % 2 else 1.8), 1.45, z0 + 0.85
                t = 0.1; yy = fy - t / 2
                pm = 10 if soot else 0
                box(bm, M, (xc, yy, (z0 + 0.02 + sill) / 2), (CW - 0.04, t, sill - z0 - 0.02), pm)
                box(bm, M, (xc, yy, (sill + wh + z0 + FH - 0.02) / 2), (CW - 0.04, t, z0 + FH - 0.02 - sill - wh), 10 if soot else pm)
                sw = (CW - 0.04 - ww) / 2
                box(bm, M, (x0 + 0.02 + sw / 2, yy, sill + wh / 2), (sw, t, wh), pm)
                box(bm, M, (x0 + CW - 0.02 - sw / 2, yy, sill + wh / 2), (sw, t, wh), pm)
                r = R.random()
                gm = 12 if soot else (R.choice(LITS) if r < lit_p else (12 if r > 0.985 else 3))
                box(bm, M, (xc, fy + 0.02, sill + wh / 2), (ww, 0.02, wh), gm)
                if detail >= 2:
                    box(bm, M, (xc, fy - 0.02, sill + wh / 2), (0.06, 0.05, wh), 2)
                    box(bm, M, (xc, fy - 0.02, sill + wh * 0.72), (ww, 0.05, 0.05), 2)
                    box(bm, M, (xc, fy - 0.16, sill - 0.02), (ww + 0.1, 0.22, 0.04), 8)          # tin sill
                    if R.random() < 0.07 and f > 0:   # AC unit under the window
                        box(bm, M, (xc + R.choice([-1, 1]) * 0.5, fy - 0.3, sill - 0.35), (0.8, 0.3, 0.5), 8)
        if f == 0 and detail >= 2:   # entrances: canopies over the stair doors
            for e in range(0, cols, 4):
                ex = -W / 2 + (e + 0.5) * CW
                box(bm, M, (ex, fy - 0.8, PL + 2.4), (2.2, 1.6, 0.15), 11)
                box(bm, M, (ex, fy + 0.02, PL + 1.1), (1.2, 0.04, 2.1), R.choice([3, 5]))
    if soot_any := burnt:   # soot plume up the facade above the burnt flat
        sx = -W / 2 + (burn_c + 0.5) * CW
        for k in range(3):
            box(bm, M, (sx + R.uniform(-0.6, 0.6), fy - 0.11, PL + (burn_f + 3 + k) * FH), (R.uniform(1.4, 2.6), 0.01, FH), 10)
    # end walls: blank panels with seams
    for side in (-1, 1):
        for f in range(floors):
            for k in range(int(depth // 3)):
                box(bm, M, (side * (W / 2 + 0.04), -depth / 2 + 1.5 + k * 3.0, PL + f * FH + FH / 2), (0.08, 2.96, FH - 0.04), 0)
    finish(o, bm)
    return o

# ------------------------------------------------------------------ the city
def facing(x, y): return -math.atan2(x, y)

# near-mid blocks across the yard, the ones a window really reads (70-160 m)
NEAR = [(-70, 95, 14, 9, False), (12, 120, 20, 9, True), (85, 100, 12, 12, False), (-150, 150, 18, 16, False), (150, 160, 16, 9, False)]
for (x, y, cols, fl, burnt) in NEAR:
    block(x, y, facing(x, y) + math.radians(R.uniform(-8, 8)), cols, fl, burnt=burnt)
for i in range(40):   # mid ring 180-450 m
    a = math.radians(R.uniform(-62, 62)); d = R.uniform(190, 450)
    x, y = math.sin(a) * d, math.cos(a) * d
    block(x, y, facing(x, y) + math.radians(R.uniform(-20, 20)), R.randint(8, 22), R.choice([9, 9, 12, 16, 5]), detail=2 if d < 300 else 1, lit_p=0.06)
for i in range(95):   # far 500-1400 m
    a = math.radians(R.uniform(-64, 64)); d = R.uniform(500, 1400)
    x, y = math.sin(a) * d, math.cos(a) * d
    block(x, y, facing(x, y) + math.radians(R.uniform(-30, 30)), R.randint(8, 30), R.choice([9, 9, 12, 16, 16, 5]), detail=1, lit_p=0.05)

# the yard: rows of rusty garages, parked cars, bare trees (40-60 m, behind the near layer's fence)
o, bm = new_obj("yard"); I0 = Matrix()
for row, (gy, gx0, n) in enumerate(((48, -60, 14), (55, 20, 10))):
    for k in range(n):
        gx = gx0 + k * 3.4
        box(bm, I0, (gx, gy, 1.25), (3.3, 6.0, 2.5), 1)
        box(bm, I0, (gx, gy - 3.02, 1.05), (2.6, 0.05, 2.1), 8 if R.random() < 0.8 else 12)
    box(bm, I0, (gx0 + n * 1.7 - 1.7, gy, 2.55), (n * 3.4, 6.2, 0.1), 8)
for k in range(14):
    cx, cy = R.uniform(-80, 90), R.uniform(64, 72)
    yawc = math.radians(R.choice([0, 0, 90]) + R.uniform(-8, 8)); Mc = Matrix.Translation((cx, cy, 0)) @ Matrix.Rotation(yawc, 4, 'Z')
    box(bm, Mc, (0, 0, 0.55), (1.65, 4.1, 0.75), R.choice([1, 8, 11, 2]))
    box(bm, Mc, (0, -0.2, 1.15), (1.4, 2.0, 0.5), 3)
def tree(x, y, h):
    def br(p, d, ln, rad, lvl):
        q = p + d * ln
        mid = (p + q) / 2; v = q - p
        M2 = Matrix.Translation(mid) @ v.to_track_quat('Z', 'Y').to_matrix().to_4x4()
        cyl(bm, M2, (0, 0, 0), rad, ln, 17, 5)
        if lvl < 3:
            for k in range(R.randint(2, 3)):
                nd = (d + Vector((R.uniform(-0.9, 0.9), R.uniform(-0.9, 0.9), R.uniform(0.1, 0.6)))).normalized()
                br(q, nd, ln * R.uniform(0.55, 0.75), rad * 0.6, lvl + 1)
    br(Vector((x, y, 0)), Vector((0, 0, 1)), h * 0.4, 0.18, 0)
for k in range(22): tree(R.uniform(-140, 140), R.uniform(62, 90), R.uniform(8, 14))
finish(o, bm)

# ground, roads, sodium lamps (they light the block bases)
o, bm = new_obj("ground"); box(bm, Matrix(), (0, 1500, -0.05), (6000, 3000, 0.1), 15); finish(o, bm)
o, bm = new_obj("lamps")
for i in range(-9, 10):
    lx, ly = i * 30 + R.uniform(-3, 3), 62 + i * 2.5
    if R.random() < 0.25: continue   # dead lamps
    cyl(bm, Matrix(), (lx, ly, 4.5), 0.12, 9, 17, 6); box(bm, Matrix(), (lx, ly - 0.9, 9.0), (0.15, 1.8, 0.12), 17)
    box(bm, Matrix(), (lx, ly - 1.7, 8.9), (0.35, 0.5, 0.12), 16)
    L = bpy.data.lights.new("sod", 'SPOT'); L.energy = 2500; L.color = (1.0, 0.55, 0.2); L.spot_size = math.radians(120); L.spot_blend = 0.6
    lo = bpy.data.objects.new("sod", L); sc.collection.objects.link(lo); lo.location = (lx, ly - 1.7, 8.7)
finish(o, bm)

# TV tower (Tashkent-like, simplified) and the Tashkent City glass towers, far in the haze
o, bm = new_obj("tower"); TX, TY = -260.0, 1150.0; I = Matrix()
for k in range(3):
    ang = k * 2.094
    leg = Matrix.Translation((TX + math.cos(ang) * 22, TY + math.sin(ang) * 22, 60)) @ Matrix.Rotation(math.sin(ang) * 0.2, 4, 'X') @ Matrix.Rotation(-math.cos(ang) * 0.2, 4, 'Y')
    cyl(bm, leg, (0, 0, 0), 3.0, 125, 1, 8)
cyl(bm, I, (TX, TY, 175), 5.0, 230, 1, 12); cyl(bm, I, (TX, TY, 105), 15, 10, 1, 20); cyl(bm, I, (TX, TY, 236), 12, 14, 1, 20)
cyl(bm, I, (TX, TY, 236), 12.2, 2, 5, 20)   # a ring of dim windows on the upper pod
cyl(bm, I, (TX, TY, 322), 1.6, 110, 1, 8)
for z in (112, 246, 300, 376): box(bm, I, (TX, TY - 6, z), (2.5, 2.5, 2.5), 14)
for k in range(6):   # Tashkent City: glass towers 120-200 m, a few lit floors, red lights on top
    tx, ty, th = 320 + k * 55 + R.uniform(-10, 10), 1500 + R.uniform(-80, 80), R.uniform(120, 200)
    box(bm, I, (tx, ty, th / 2), (34, 34, th), 13)
    for fl in range(int(th // 3.6)):
        if R.random() < 0.12: box(bm, I, (tx, ty - 17.1, fl * 3.6 + 1.8), (R.uniform(6, 30), 0.2, 2.0), R.choice([5, 4, 6]))
    box(bm, I, (tx, ty - 17.5, th + 1), (2, 2, 2), 14)
for i in range(4):   # heating plant chimneys
    cx = -600 + i * 32; cyl(bm, I, (cx, 980, 60), 5, 120, 1, 10); box(bm, I, (cx, 975, 121), (1.8, 1.8, 1.8), 14)
finish(o, bm)

# ------------------------------------------------------------------ sky: low overcast lit from below by the city, a moon breaking through
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
N = w.node_tree.nodes; L = w.node_tree.links; N.clear()
wo = N.new("ShaderNodeOutputWorld"); bg = N.new("ShaderNodeBackground"); L.new(bg.outputs[0], wo.inputs[0])
tc = N.new("ShaderNodeTexCoord"); sep = N.new("ShaderNodeSeparateXYZ"); L.new(tc.outputs["Generated"], sep.inputs[0])
zc = N.new("ShaderNodeMath"); zc.operation = 'MAXIMUM'; zc.inputs[1].default_value = 0.04; L.new(sep.outputs[2], zc.inputs[0])
cmb = N.new("ShaderNodeCombineXYZ"); dvx = N.new("ShaderNodeMath"); dvx.operation = 'DIVIDE'; dvy = N.new("ShaderNodeMath"); dvy.operation = 'DIVIDE'
L.new(sep.outputs[0], dvx.inputs[0]); L.new(zc.outputs[0], dvx.inputs[1]); L.new(sep.outputs[1], dvy.inputs[0]); L.new(zc.outputs[0], dvy.inputs[1])
L.new(dvx.outputs[0], cmb.inputs[0]); L.new(dvy.outputs[0], cmb.inputs[1])
cn = N.new("ShaderNodeTexNoise"); cn.inputs["Scale"].default_value = 0.8; cn.inputs["Detail"].default_value = 8; cn.inputs["Roughness"].default_value = 0.62
L.new(cmb.outputs[0], cn.inputs[0])
cr = N.new("ShaderNodeValToRGB"); cr.color_ramp.elements[0].position = 0.3; cr.color_ramp.elements[1].position = 0.78
cr.color_ramp.elements[0].color = (0.016, 0.018, 0.024, 1); cr.color_ramp.elements[1].color = (0.040, 0.041, 0.048, 1)
L.new(cn.outputs["Fac"], cr.inputs[0])
# horizon: warm sodium skyglow under the cloud deck, fading up into the haze colour
hz = N.new("ShaderNodeValToRGB"); L.new(sep.outputs[2], hz.inputs[0])
hz.color_ramp.elements[0].position = 0.0; hz.color_ramp.elements[0].color = (0.075, 0.058, 0.046, 1)
hz.color_ramp.elements[1].position = 0.22; hz.color_ramp.elements[1].color = (0.0, 0.0, 0.0, 1)
add = N.new("ShaderNodeMix"); add.data_type = 'RGBA'; add.blend_type = 'ADD'; add.inputs[0].default_value = 1.0
L.new(cr.outputs[0], add.inputs[6]); L.new(hz.outputs[0], add.inputs[7])
# moon glow through thin cloud, upper left of the view
md = Vector((-0.45, 0.75, 0.48)).normalized()
dot = N.new("ShaderNodeVectorMath"); dot.operation = 'DOT_PRODUCT'; dot.inputs[1].default_value = md
nrm = N.new("ShaderNodeVectorMath"); nrm.operation = 'NORMALIZE'; L.new(tc.outputs["Generated"], nrm.inputs[0]); L.new(nrm.outputs[0], dot.inputs[0])
pw = N.new("ShaderNodeMath"); pw.operation = 'POWER'; pw.inputs[1].default_value = 140; L.new(dot.outputs["Value"], pw.inputs[0])
pw2 = N.new("ShaderNodeMath"); pw2.operation = 'MULTIPLY'; pw2.inputs[1].default_value = 0.2; L.new(pw.outputs[0], pw2.inputs[0])
add2 = N.new("ShaderNodeMix"); add2.data_type = 'RGBA'; add2.blend_type = 'ADD'
L.new(pw2.outputs[0], add2.inputs[0]); L.new(add.outputs[2], add2.inputs[6]); add2.inputs[7].default_value = (0.55, 0.6, 0.7, 1)
L.new(add2.outputs[2], bg.inputs[0]); bg.inputs[1].default_value = 1.0
# the moon itself as weak key light (cold), from the same side
sun = bpy.data.lights.new("moon", 'SUN'); sun.energy = 0.06; sun.color = (0.7, 0.8, 1.0); sun.angle = math.radians(3)
so = bpy.data.objects.new("moon", sun); sc.collection.objects.link(so)
so.rotation_euler = (-md).to_track_quat('-Z', 'Y').to_euler()

# ------------------------------------------------------------------ NEAR layer (18-45 m): its own transparent render, so the
# Unity shader can give it parallax: the school-yard fence, bare trees, one lamp post, a transformer box
far_objs = [ob for ob in sc.objects if ob.type in ('MESH', 'LIGHT') and ob.name != "moon"]
o, bm = new_obj("near"); I1 = Matrix()
for i in range(-44, 45):
    fx = i * 1.25; fy = 26 + abs(fx) * 0.02
    cyl(bm, I1, (fx, fy, 1.0), 0.025, 2.0, 17, 5)
for zr in (0.25, 1.85):
    for seg in range(-4, 4):
        box(bm, I1, (seg * 13.75 + 6.875, 26 + abs(seg * 13.75 + 6.875) * 0.02, zr), (13.75, 0.04, 0.04), 17)
for k, (tx, ty, th) in enumerate(((-22, 21, 11), (-9, 33, 9), (14, 24, 12), (30, 38, 10), (-38, 40, 13), (44, 22, 9))):
    R.seed(900 + k); tree(tx, ty, th)
cyl(bm, I1, (7, 31, 4.5), 0.12, 9, 17, 6); box(bm, I1, (7, 30.1, 9.0), (0.15, 1.8, 0.12), 17); box(bm, I1, (7, 29.3, 8.9), (0.35, 0.5, 0.12), 16)
box(bm, I1, (24, 42, 1.3), (3.0, 2.0, 2.6), 8); box(bm, I1, (24, 42, 2.7), (3.3, 2.3, 0.15), 11)
finish(o, bm)
Ln = bpy.data.lights.new("sodN", 'SPOT'); Ln.energy = 2000; Ln.color = (1.0, 0.55, 0.2); Ln.spot_size = math.radians(120); Ln.spot_blend = 0.6
ln = bpy.data.objects.new("sodN", Ln); sc.collection.objects.link(ln); ln.location = (7, 29.3, 8.7)
near_objs = [o]

for ob in near_objs: ob.hide_render = True
sc.render.film_transparent = False
sc.render.filepath = os.path.join(OUT, "ext_far.png")
bpy.ops.render.render(write_still=True)
for ob in near_objs: ob.hide_render = False
for ob in far_objs: ob.hide_render = True
for ob in (bpy.data.objects["sodN"],): ob.hide_render = False
sc.render.film_transparent = True
sc.render.image_settings.color_mode = 'RGBA'
sc.render.filepath = os.path.join(OUT, "ext_near.png")
bpy.ops.render.render(write_still=True)
print("done")
