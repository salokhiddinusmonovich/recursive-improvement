# Shared helpers for the facility props (Blender 5.3 bpy, run headless). 1 unit = 1 m, Z up.
# Export: FBX, -Z forward, Y up, apply transform -> Unity (x,y,z) = (-bx, bz, -by).
import bpy, bmesh, math, os, random
import numpy as np
from mathutils import Vector, Matrix

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'
    return sc

def link(o, coll=None):
    for c in list(o.users_collection): c.objects.unlink(o)
    (coll or bpy.context.scene.collection).objects.link(o)
    return o

def mesh_obj(name, bm):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    return o

def box(name, center, size, mat=None, bevel=0.0, segs=2):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2])) + Vector(center)
    o = mesh_obj(name, bm)
    if mat: o.data.materials.append(mat)
    if bevel > 0: add_bevel(o, bevel, segs)
    return o

def cyl(name, a, b, r, mat=None, verts=16, cap=True):
    a, b = Vector(a), Vector(b)
    d = b - a
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=cap, segments=verts, radius1=r, radius2=r, depth=d.length)
    q = d.normalized().to_track_quat('Z', 'Y')
    bmesh.ops.transform(bm, matrix=Matrix.Translation((a + b) / 2) @ q.to_matrix().to_4x4(), verts=bm.verts)
    o = mesh_obj(name, bm)
    if mat: o.data.materials.append(mat)
    smooth(o)
    return o

def add_bevel(o, w, segs=2):
    m = o.modifiers.new("bev", 'BEVEL'); m.width = w; m.segments = segs; m.limit_method = 'ANGLE'; m.harden_normals = False
    return m

def smooth(o, angle=40):
    for p in o.data.polygons: p.use_smooth = True
    try:
        o.modifiers.new("ws", 'WEIGHTED_NORMAL')
    except Exception: pass

def apply_all(o):
    bpy.context.view_layer.objects.active = o
    for m in list(o.modifiers):
        try:
            with bpy.context.temp_override(object=o, active_object=o):
                bpy.ops.object.modifier_apply(modifier=m.name)
        except Exception as e:
            print("modifier", o.name, m.name, e)

def join(objs, name):
    objs = [o for o in objs if o]
    for o in objs: apply_all(o)
    ctx = {"object": objs[0], "active_object": objs[0], "selected_objects": objs, "selected_editable_objects": objs}
    with bpy.context.temp_override(**ctx):
        bpy.ops.object.join()
    objs[0].name = name; objs[0].data.name = name
    return objs[0]

def mat(name, color=(0.5, 0.5, 0.5), rough=0.6, metal=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*color, 1); b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    return m

def uv_unwrap(o, margin=0.01, angle=60):
    bpy.context.view_layer.objects.active = o
    for ob in bpy.context.scene.objects: ob.select_set(ob == o)
    with bpy.context.temp_override(object=o, active_object=o, selected_objects=[o], selected_editable_objects=[o]):
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=margin, scale_to_bounds=False)
        bpy.ops.object.mode_set(mode='OBJECT')

def bake_ao(o, res=1024, samples=48, dist=0.08):
    """Bakes ambient occlusion of o (with the whole scene as occluder) into a float array HxW."""
    sc = bpy.context.scene
    sc.cycles.samples = samples; sc.render.bake.margin = 6
    img = bpy.data.images.new(o.name + "_AO", res, res, float_buffer=True)
    for m in o.data.materials:
        nt = m.node_tree; n = nt.nodes.new("ShaderNodeTexImage"); n.image = img
        nt.nodes.active = n
    sc.world = sc.world or bpy.data.worlds.new("w")
    sc.world.light_settings.distance = dist
    for ob in sc.objects: ob.select_set(ob == o)
    bpy.context.view_layer.objects.active = o
    with bpy.context.temp_override(object=o, active_object=o, selected_objects=[o]):
        bpy.ops.object.bake(type='AO')
    a = np.array(img.pixels[:], np.float32).reshape(res, res, 4)[..., 0]
    for m in o.data.materials:
        nt = m.node_tree
        for n in list(nt.nodes):
            if n.bl_idname == "ShaderNodeTexImage" and n.image == img: nt.nodes.remove(n)
    return a

def bake_pos(o, res=1024):
    """Object-space position and normal per texel (emission bakes), for procedural wear (top dust, edge chips)."""
    sc = bpy.context.scene; sc.cycles.samples = 1
    out = {}
    for kind in ("Position", "Normal"):
        img = bpy.data.images.new(o.name + kind, res, res, float_buffer=True)
        saved = []
        for m in o.data.materials:
            nt = m.node_tree; N = nt.nodes
            geo = N.new("ShaderNodeNewGeometry"); em = N.new("ShaderNodeEmission")
            nt.links.new(geo.outputs[kind], em.inputs[0])
            outn = [n for n in N if n.bl_idname == "ShaderNodeOutputMaterial"][0]
            old = outn.inputs[0].links[0].from_socket if outn.inputs[0].links else None
            nt.links.new(em.outputs[0], outn.inputs[0])
            t = N.new("ShaderNodeTexImage"); t.image = img; N.active = t
            saved.append((m, geo, em, t, outn, old))
        for ob in sc.objects: ob.select_set(ob == o)
        bpy.context.view_layer.objects.active = o
        with bpy.context.temp_override(object=o, active_object=o, selected_objects=[o]):
            bpy.ops.object.bake(type='EMIT')
        out[kind] = np.array(img.pixels[:], np.float32).reshape(res, res, 4)[..., :3]
        for (m, geo, em, t, outn, old) in saved:
            nt = m.node_tree
            if old: nt.links.new(old, outn.inputs[0])
            for n in (geo, em, t): nt.nodes.remove(n)
    return out["Position"], out["Normal"]

# ---------------- procedural noise (numpy) ----------------
def vnoise(shape, scale, seed, octaves=4):
    rng = np.random.default_rng(seed)
    H, W = shape; acc = np.zeros(shape, np.float32); amp = 1.0; tot = 0
    for o in range(octaves):
        s = max(2, int(scale * (2 ** o)))
        g = rng.random((s + 1, s + 1)).astype(np.float32)
        ys = np.linspace(0, s, H, endpoint=False); xs = np.linspace(0, s, W, endpoint=False)
        y0 = ys.astype(int); x0 = xs.astype(int); fy = ys - y0; fx = xs - x0
        fy = fy * fy * (3 - 2 * fy); fx = fx * fx * (3 - 2 * fx)
        a = g[y0][:, x0]; b = g[y0][:, x0 + 1]; c = g[y0 + 1][:, x0]; d = g[y0 + 1][:, x0 + 1]
        v = (a * (1 - fx) + b * fx) * (1 - fy)[:, None] + (c * (1 - fx) + d * fx) * fy[:, None]
        acc += v * amp; tot += amp; amp *= 0.5
    return acc / tot

def tri_noise(pos, scale, seed):
    """3D-ish noise from baked object-space positions: sum of 3 planar noises (no seams across islands)."""
    H, W, _ = pos.shape
    rng = np.random.default_rng(seed)
    res = 256
    tabs = [vnoise((res, res), 8, seed + k, 4) for k in range(3)]
    out = np.zeros((H, W), np.float32)
    for k, (i, j) in enumerate(((0, 1), (1, 2), (0, 2))):
        u = (pos[..., i] * scale) % 1.0; v = (pos[..., j] * scale) % 1.0
        out += tabs[k][(v * (res - 1)).astype(int), (u * (res - 1)).astype(int)]
    return out / 3

def height_to_normal(h, strength=2.0):
    gy, gx = np.gradient(h)
    n = np.stack([-gx * strength, gy * strength, np.ones_like(h)], -1)   # OpenGL (Unity) convention: +Y up
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5

def save_png(path, arr, mode=None):
    from PIL import Image
    a = np.clip(arr, 0, 1)
    if a.ndim == 2: img = Image.fromarray((a * 255 + 0.5).astype(np.uint8), "L")
    else: img = Image.fromarray((a * 255 + 0.5).astype(np.uint8), "RGBA" if a.shape[2] == 4 else "RGB")
    img = img.transpose(Image.FLIP_TOP_BOTTOM)   # Blender pixel rows start at the bottom
    img.save(path)

def lin2srgb(c):
    c = np.clip(c, 0, 1)
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055)

def export_fbx(path, objs):
    for ob in bpy.context.scene.objects: ob.select_set(ob in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_space_transform=True, mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, add_leaf_bones=False, path_mode='STRIP', embed_textures=False)

def tris(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)
