# Generic self-check: import FBXs from D (args: D OUT fbx1 fbx2 ...), textures by material name, render 2 views.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from common import *
args = sys.argv[sys.argv.index("--") + 1:]
D, OUTP, files = args[0], args[1], args[2:]
sc = reset(); sc.cycles.samples = 40; sc.cycles.use_denoising = True
sc.render.resolution_x, sc.render.resolution_y = 1100, 700; sc.view_settings.view_transform = 'AgX'
def load_tex(m, stem):
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    def T(suffix, cs):
        p = f"{D}/Textures/T_{stem}_{suffix}.png"
        if not os.path.exists(p): return None
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(p); n.image.colorspace_settings.name = cs; return n
    bc = T("BaseColor", "sRGB"); ms = T("MS", "Non-Color"); nm = T("Normal", "Non-Color")
    if bc: nt.links.new(bc.outputs[0], b.inputs["Base Color"])
    if ms:
        inv = nt.nodes.new("ShaderNodeMath"); inv.operation = 'SUBTRACT'; inv.inputs[0].default_value = 1
        nt.links.new(ms.outputs["Alpha"], inv.inputs[1]); nt.links.new(inv.outputs[0], b.inputs["Roughness"])
        sep = nt.nodes.new("ShaderNodeSeparateColor"); nt.links.new(ms.outputs[0], sep.inputs[0]); nt.links.new(sep.outputs[0], b.inputs["Metallic"])
    if nm:
        nn = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(nm.outputs[0], nn.inputs["Color"]); nt.links.new(nn.outputs[0], b.inputs["Normal"])
placed = []
for k, f in enumerate(files):
    name, *xyz = f.split("@")
    loc = Vector([float(c) for c in xyz[0].split(",")]) if xyz else Vector((0, 0, 0))
    rotz = float(xyz[1]) if len(xyz) > 1 else 0
    before = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=f"{D}/{name}.fbx")
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        if o.parent is None:
            o.location = Vector(o.location) + loc; o.rotation_euler.z += math.radians(rotz)
    placed += new
seen = set()
for o in placed:
    if o.type != 'MESH': continue
    for m in o.data.materials:
        if m.name in seen: continue
        seen.add(m.name); stem = m.name.split(".")[0][2:]
        if "Screen" in stem:
            nt = m.node_tree; b = nt.nodes["Principled BSDF"]
            b.inputs["Emission Color"].default_value = (0.5, 0.52, 0.5, 1); b.inputs["Emission Strength"].default_value = 0.6
            b.inputs["Roughness"].default_value = 0.15
        else: load_tex(m, stem)
fm = mat("floor", (0.18, 0.17, 0.15), 0.7); box("floor", (0, 0, -0.05), (12, 12, 0.1), fm)
box("wall", (0, -1.2, 1.5), (12, 0.2, 3), mat("wall", (0.5, 0.48, 0.42), 0.85))
L = bpy.data.lights.new("k", 'AREA'); L.energy = 60; L.size = 1.0; L.color = (0.95, 0.95, 1)
lo = bpy.data.objects.new("k", L); sc.collection.objects.link(lo); lo.location = (1.5, 2.5, 2.8)
lo.rotation_euler = (Vector((0, 0, 0.6)) - lo.location).to_track_quat('-Z', 'Y').to_euler()
L2 = bpy.data.lights.new("f", 'POINT'); L2.energy = 15; l2 = bpy.data.objects.new("f", L2); sc.collection.objects.link(l2); l2.location = (-2, 1.5, 1.5)
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[1].default_value = 0.05
cams = [((0.9, 1.4, 1.0), (0, 0, 0.35)), ((-1.0, -0.3, 0.9), (0, -0.1, 0.3))]
if len(args) > 0 and os.environ.get("CAMS"): cams = eval(os.environ["CAMS"])
for i, (loc, tgt) in enumerate(cams):
    cd = bpy.data.cameras.new("c"); cd.lens = 35; c = bpy.data.objects.new("c", cd); sc.collection.objects.link(c)
    c.location = loc; c.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); sc.camera = c
    sc.render.filepath = f"{OUTP}_{i}.png"; bpy.ops.render.render(write_still=True)
