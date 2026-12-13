# Self-check render: wall with an opening, the window + radiator, the city behind, a dim corridor light.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
D = sys.argv[-2]; OUTP = sys.argv[-1]
sc = reset()
sc.cycles.samples = 48; sc.cycles.use_denoising = True
sc.render.resolution_x, sc.render.resolution_y = 1280, 720
sc.view_settings.view_transform = 'AgX'; sc.view_settings.look = 'None'

def load_tex(m, stem):
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    def T(suffix, cs):
        p = f"{D}/Textures/T_{stem}_{suffix}.png"
        if not os.path.exists(p): return None
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(p); n.image.colorspace_settings.name = cs; return n
    bc = T("BaseColor", "sRGB");  ms = T("MS", "Non-Color"); nm = T("Normal", "Non-Color")
    if bc: nt.links.new(bc.outputs[0], b.inputs["Base Color"])
    if ms:
        inv = nt.nodes.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1
        nt.links.new(ms.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs["Roughness"])
    if nm:
        nn = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(nm.outputs[0], nn.inputs["Color"]); nt.links.new(nn.outputs[0], b.inputs["Normal"])

def imp(path, loc):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        if o.parent is None: o.location = Vector(o.location) + Vector(loc)
    return new

win = imp(f"{D}/SovietWindow.fbx", (0, 0, 1.1))
rad = imp(f"{D}/Radiator_MS140.fbx", (0, 0.1, 0.12))
for o in win + rad:
    for m in o.data.materials if o.type == 'MESH' else []:
        stem = m.name.split(".")[0][2:]
        if stem == "WinGlass":
            nt = m.node_tree; b = nt.nodes["Principled BSDF"]
            img = nt.nodes.new("ShaderNodeTexImage"); img.image = bpy.data.images.load(f"{D}/Textures/T_WinGlass_Grime.png")
            tr = nt.nodes.new("ShaderNodeBsdfTransparent"); mix = nt.nodes.new("ShaderNodeMixShader")
            b.inputs["Roughness"].default_value = 0.05; b.inputs["Base Color"].default_value = (0.6, 0.6, 0.6, 1)
            nt.links.new(img.outputs["Alpha"], mix.inputs[0]); nt.links.new(tr.outputs[0], mix.inputs[1])
            p2 = nt.nodes.new("ShaderNodeBsdfPrincipled"); nt.links.new(img.outputs[0], p2.inputs["Base Color"]); p2.inputs["Roughness"].default_value = 0.7
            nt.links.new(p2.outputs[0], mix.inputs[2])
            out = nt.nodes["Material Output"]; nt.links.new(mix.outputs[0], out.inputs[0])
        else:
            load_tex(m, stem)
# wall (y from -0.1 to 0.1) with the opening x -0.75..0.75, z 1.1..2.5; room on +y
wm = mat("wall", (0.55, 0.52, 0.45), 0.85); dado = mat("dado", (0.06, 0.13, 0.1), 0.5)
for (cx, cz, sx, sz, m) in [(-2.4, 1.5, 3.3, 3.0, wm), (2.4, 1.5, 3.3, 3.0, wm), (0, 2.75, 1.5, 0.5, wm), (0, 0.55, 1.5, 1.1, wm)]:
    box("w", (cx, 0, cz), (sx, 0.2, sz), m)
box("dadoL", (-2.4, 0.101, 0.7), (3.3, 0.002, 1.4), dado); box("dadoR", (2.4, 0.101, 0.7), (3.3, 0.002, 1.4), dado)
box("dadoM", (0, 0.101, 0.55), (1.5, 0.002, 1.1), dado)
box("floor", (0, 1.5, -0.05), (8, 3, 0.1), mat("floor", (0.2, 0.19, 0.17), 0.6))
box("ceil", (0, 1.5, 3.05), (8, 3, 0.1), wm)
# exterior card 0.5 m behind the wall, emission of the composite
ext = bpy.data.images.load(f"{D}/../out_tex/comp.png")
em = bpy.data.materials.new("ext"); em.use_nodes = True; nt = em.node_tree
e = nt.nodes.new("ShaderNodeEmission"); t = nt.nodes.new("ShaderNodeTexImage"); t.image = ext
nt.links.new(t.outputs[0], e.inputs[0]); e.inputs[1].default_value = 1.6
nt.links.new(e.outputs[0], nt.nodes["Material Output"].inputs[0])
bm = bmesh.new(); vs = [bm.verts.new(p) for p in ((-3, -0.7, -0.3), (3, -0.7, -0.3), (3, -0.7, 3.6), (-3, -0.7, 3.6))]
f = bm.faces.new(vs); uv = bm.loops.layers.uv.new()
for l, (u, v) in zip(f.loops, ((0, 0.25), (1, 0.25), (1, 0.75), (0, 0.75))): l[uv].uv = (u, v)
o = mesh_obj("ext", bm); o.data.materials.append(em)
# cold moonlight through the window + a dim warm corridor bulb
L = bpy.data.lights.new("moon", 'SPOT'); L.energy = 120; L.color = (0.6, 0.7, 0.9); L.spot_size = 1.2; L.shadow_soft_size = 0.3
lo = bpy.data.objects.new("moon", L); sc.collection.objects.link(lo); lo.location = (0.5, -0.6, 3.2)
lo.rotation_euler = (Vector((0, 2.2, 0)) - Vector(lo.location)).to_track_quat('-Z', 'Y').to_euler()
L2 = bpy.data.lights.new("bulb", 'POINT'); L2.energy = 25; L2.color = (1, 0.8, 0.6)
l2 = bpy.data.objects.new("bulb", L2); sc.collection.objects.link(l2); l2.location = (-1.5, 2.2, 2.7)
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[1].default_value = 0.0
for i, (loc, tgt) in enumerate((((0.9, 2.6, 1.65), (0, 0, 1.5)), ((-1.2, 1.2, 1.6), (0, 0, 1.2)), ((0.25, 0.75, 1.3), (0, 0, 1.75)))):
    cd = bpy.data.cameras.new("c"); cd.lens = 24; c = bpy.data.objects.new("c", cd); sc.collection.objects.link(c)
    c.location = loc; c.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); sc.camera = c
    sc.render.filepath = f"{OUTP}_{i}.png"; bpy.ops.render.render(write_still=True)
