# Shared helpers for the headless-Blender street models (run with: blender -b -noaudio --python <script> -- <out>)
import bpy, bmesh, math, os
from mathutils import Matrix, Vector, Euler


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def M(t=(0, 0, 0), rot=(0, 0, 0)):
    """Translation then rotation (degrees, XYZ)."""
    return Matrix.Translation(Vector(t)) @ Euler([math.radians(a) for a in rot], 'XYZ').to_matrix().to_4x4()


_mats = {}


def mat(name, color=(0.8, 0.8, 0.8), rough=0.6, metal=0.0, emit=None, emit_strength=1.0, alpha=1.0):
    if name in _mats:
        return _mats[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = m.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value = (*color, 1)
    p.inputs["Roughness"].default_value = rough
    p.inputs["Metallic"].default_value = metal
    if emit is not None:
        p.inputs["Emission Color"].default_value = (*emit, 1)
        p.inputs["Emission Strength"].default_value = emit_strength
    if alpha < 1:
        p.inputs["Alpha"].default_value = alpha
        m.surface_render_method = 'BLENDED'
    _mats[name] = m
    return m


def new_obj(name, bm, material, matrix=None, smooth=True):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    me.materials.append(material)
    o = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(o)
    if matrix is not None:
        o.matrix_world = matrix
    return o


def pill(length, r0, r1=None, sx=1.0, sy=1.0, segs=20, rings=14, cap=0.35, profile=None, axis=-1):
    """Smooth tapered capsule along Z from the origin (axis=-1: down to -length, +1: up). Elliptic section (sx, sy).
    cap: fraction of the radius used for the rounded ends. profile(t)->radius multiplier for a custom silhouette."""
    r1 = r0 if r1 is None else r1
    bm = bmesh.new()
    rows = []
    n = rings
    for i in range(n + 1):
        t = i / n
        z = axis * length * t
        r = r0 + (r1 - r0) * t
        if profile:
            r *= profile(t)
        # round the ends
        e = min(t, 1 - t) * length / max(1e-4, cap * max(r0, r1) * 2)
        if e < 1:
            r *= math.sqrt(max(0.0, 1 - (1 - e) ** 2))
        ring = []
        for j in range(segs):
            a = 2 * math.pi * j / segs
            ring.append(bm.verts.new((math.cos(a) * r * sx, math.sin(a) * r * sy, z)))
        rows.append(ring)
    for i in range(n):
        for j in range(segs):
            a, b = rows[i][j], rows[i][(j + 1) % segs]
            c, d = rows[i + 1][(j + 1) % segs], rows[i + 1][j]
            f = bm.faces.new((a, b, c, d) if axis < 0 else (a, d, c, b))
    # close the ends with fans
    for ring, top in ((rows[0], True), (rows[-1], False)):
        cv = bm.verts.new(Vector((0, 0, ring[0].co.z)))
        for j in range(segs):
            a, b = ring[j], ring[(j + 1) % segs]
            if (top and axis < 0) or (not top and axis > 0):
                bm.faces.new((cv, b, a))
            else:
                bm.faces.new((cv, a, b))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def ellipsoid(rx, ry, rz, segs=24, rings=16):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=rings, radius=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * rx, v.co.y * ry, v.co.z * rz))
    return bm


def rounded_box(sx, sy, sz, bevel=0.02, segs=3):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co = Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segs, affect='EDGES', profile=0.5)
    return bm


def tube_between(p0, p1, r, segs=10):
    p0, p1 = Vector(p0), Vector(p1)
    d = p1 - p0
    bm = pill(d.length, r, r, segs=segs, rings=6, cap=0.2, axis=1)
    rot = Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    return bm, Matrix.Translation(p0) @ rot


def curve_tube(name, pts, radius, material, segs=8):
    cu = bpy.data.curves.new(name, 'CURVE')
    cu.dimensions = '3D'
    cu.bevel_depth = radius
    cu.bevel_resolution = 2
    sp = cu.splines.new('BEZIER')
    sp.bezier_points.add(len(pts) - 1)
    for bp, p in zip(sp.bezier_points, pts):
        bp.co = Vector(p)
        bp.handle_left_type = bp.handle_right_type = 'AUTO'
    o = bpy.data.objects.new(name, cu)
    bpy.context.scene.collection.objects.link(o)
    o.data.materials.append(material)
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    bpy.ops.object.convert(target='MESH')
    o = bpy.context.view_layer.objects.active
    o.select_set(False)
    return o


def join(objs, name):
    objs = [o for o in objs if o is not None]
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o.data.name = name
    return o


def set_origin(o, world_point):
    """Move the object's origin to world_point without moving the geometry."""
    wp = Vector(world_point)
    inv = o.matrix_world.inverted()
    local = inv @ wp
    o.data.transform(Matrix.Translation(-local))
    o.matrix_world = o.matrix_world @ Matrix.Translation(local)


def bake_material(objs, material_name, size, build_nodes, out_png, samples=24, margin=8):
    """Bake an EMIT pass of a procedural node setup into an image and make it the material's base colour.
    build_nodes(nt, uvnode) -> socket of the colour. Only faces with that material end up in the image."""
    scn = bpy.context.scene
    scn.render.engine = 'CYCLES'
    scn.cycles.device = 'CPU'
    scn.cycles.samples = samples
    m = bpy.data.materials[material_name]
    nt = m.node_tree
    img = bpy.data.images.new(material_name + "_bake", size, size, alpha=False)
    # procedural setup -> emission (keep the principled for later)
    princ = nt.nodes.get("Principled BSDF")
    out = nt.nodes.get("Material Output")
    emis = nt.nodes.new("ShaderNodeEmission")
    col = build_nodes(nt)
    nt.links.new(col, emis.inputs["Color"])
    nt.links.new(emis.outputs["Emission"], out.inputs["Surface"])
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = img
    nt.nodes.active = tex
    # every other material on these objects needs an active image node too (they bake black into unused space)
    temps = []
    for o in objs:
        for slot in o.material_slots:
            om = slot.material
            if om is None or om == m or any(om == t[0] for t in temps):
                continue
            tn = om.node_tree.nodes.new("ShaderNodeTexImage")
            tn.image = bpy.data.images.new("tmp_" + om.name, 8, 8)
            om.node_tree.nodes.active = tn
            temps.append((om, tn))
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    scn.render.bake.margin = margin
    bpy.ops.object.bake(type='EMIT')
    img.filepath_raw = out_png
    img.file_format = 'PNG'
    img.save()
    # rewire: texture -> principled base colour
    nt.links.new(princ.outputs["BSDF"], out.inputs["Surface"])
    nt.links.new(tex.outputs["Color"], princ.inputs["Base Color"])
    nt.nodes.remove(emis)
    for om, tn in temps:
        om.node_tree.nodes.remove(tn)
    return img


def smart_uv(o, angle=66, margin=0.006):
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=margin)
    bpy.ops.object.mode_set(mode='OBJECT')


def export_glb(path, objs=None):
    bpy.ops.object.select_all(action='DESELECT')
    if objs:
        for o in objs:
            o.select_set(True)
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=bool(objs), export_apply=True,
                              export_yup=True, export_image_format='AUTO')
    print("NB export", path)
