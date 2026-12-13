import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "look_generic.py")).read().split("fm = mat(\"floor\"")[0])
def U(x, y, z): return Vector((-x, -z, y))
def ubox(name, c, s, m): return box(name, tuple(U(*c)), (s[0], s[2], s[1]), m)
fl = mat("fl", (0.25, 0.26, 0.28), 0.6); wl = mat("wl", (0.45, 0.45, 0.42), 0.85); rk = mat("rk", (0.03, 0.03, 0.035), 0.5)
ubox("floor", (63, -0.05, -2), (18, 0.1, 14), fl); ubox("ceil", (63, 4.55, -2), (18, 0.1, 14), wl)
ubox("wE", (72.1, 2.25, -2), (0.2, 4.5, 14), wl); ubox("wN", (63, 2.25, 5.1), (18, 4.5, 0.2), wl)
for rx in (58, 61.5, 65, 68.5):
    n = 8 if rx == 68.5 else 12
    ubox("rack", (rx, 1.05, -6 + n * 0.3), (0.9, 2.1, n * 0.6), rk)
    ubox("tray", (rx, 4.2, -2), (0.4, 0.06, 8.5), rk)
glow = mat("glow", (0, 0, 0), 1); b = glow.node_tree.nodes["Principled BSDF"]; b.inputs["Emission Color"].default_value = (0.3, 0.5, 1, 1); b.inputs["Emission Strength"].default_value = 20
bpy.ops.mesh.primitive_uv_sphere_add(radius=0.12, location=tuple(U(70.2, 0.4, 3.2))); bpy.context.active_object.data.materials.append(glow)
for p, e, c in (((70, 1.4, 3), 40, (0.4, 0.6, 1)), ((63, 4.2, -1), 120, (0.5, 0.65, 0.9)), ((66, 4.2, 0), 80, (0.5, 0.65, 0.9))):
    L = bpy.data.lights.new("l", 'POINT'); L.energy = e; L.color = c; lo = bpy.data.objects.new("l", L); sc.collection.objects.link(lo); lo.location = U(*p)
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[1].default_value = 0.02
for i, (loc, tgt) in enumerate((((66.8, 1.7, 0.2), (70.2, 0.3, 3.2)), ((62.8, 1.65, -3.2), (66, 2.8, 1)))):
    cd = bpy.data.cameras.new("c"); cd.lens = 22; c = bpy.data.objects.new("c", cd); sc.collection.objects.link(c)
    c.location = U(*loc); c.rotation_euler = (U(*tgt) - U(*loc)).to_track_quat('-Z', 'Y').to_euler(); sc.camera = c
    sc.render.filepath = f"{OUTP}_{i}.png"; bpy.ops.render.render(write_still=True)
