# Procedural keyframed actions for the rigged ZARYA-UY (MakeHuman game_engine rig): Run (a jerky, too-fast sprint),
# Shove (forcing through a broken door), Hammer (both fists pounding on glass, head pressed forward), Idle.
# Called from zarya_mh.py in "rig" mode; exports zarya_rig.glb with the skinned mesh and all actions.
import bpy, math, os
from mathutils import Vector, Matrix, Quaternion

FPS = 24
SX = {"l": 1.0, "r": -1.0}


def build(rig, mesh, out_dir):
    scn = bpy.context.scene
    scn.render.fps = FPS
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True); bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='POSE')
    pbs = rig.pose.bones
    for pb in pbs: pb.rotation_mode = 'QUATERNION'

    def upd(): bpy.context.view_layer.update()

    def reset():
        for pb in pbs:
            pb.matrix_basis = Matrix.Identity(4)
        upd()

    def aim(n, d):
        pb = pbs[n]; upd()
        M = pb.matrix.copy()
        cur = (M.to_3x3() @ Vector((0, 1, 0))).normalized()
        q = cur.rotation_difference(Vector(d).normalized())
        h = M.translation
        pb.matrix = Matrix.Translation(h) @ q.to_matrix().to_4x4() @ Matrix.Translation(-h) @ M
        upd()

    def shift(n, dv):
        pb = pbs[n]; upd()
        M = pb.matrix.copy(); M.translation = M.translation + Vector(dv); pb.matrix = M; upd()

    def fist(k):
        for sx in ("l", "r"):
            for f in ("index", "middle", "ring", "pinky"):
                for j, a in (("01", 0.6), ("02", 1.0), ("03", 0.8)):
                    n = f"{f}_{j}_{sx}"
                    if n in pbs:
                        pbs[n].rotation_quaternion = Quaternion((1, 0, 0), math.radians(k * 80 * a))
            n = f"thumb_02_{sx}"
            if n in pbs: pbs[n].rotation_quaternion = Quaternion((1, 0, 0), math.radians(k * 35))
        upd()

    def key(frame):
        for pb in pbs:
            pb.keyframe_insert("rotation_quaternion", frame=frame)
            pb.keyframe_insert("location", frame=frame)

    def leg(sx, k, theta, beta):
        # theta: thigh swing from vertical (forward +), beta: knee bend
        aim("thigh_" + sx, (k * 0.05, -math.sin(theta), -math.cos(theta)))
        aim("calf_" + sx, (k * 0.02, -math.sin(theta - beta), -math.cos(theta - beta)))
        aim("foot_" + sx, (0, -math.cos(theta - beta - 0.2), -0.55 + 0.3 * math.sin(theta - beta)))

    def arm(sx, k, alpha, bend, out=0.16):
        aim("upperarm_" + sx, (k * out, -math.sin(alpha), -math.cos(alpha)))
        aim("lowerarm_" + sx, (k * 0.05, -math.sin(alpha + bend), -math.cos(alpha + bend)))

    def run_pose(ph, twitch=0.0):
        s = math.sin(2 * math.pi * ph)
        aim("spine_01", (0, -0.42, 1)); aim("spine_02", (0, -0.34, 1)); aim("spine_03", (0, -0.26, 1))
        aim("neck_01", (0, -0.12, 1)); aim("head", (twitch, -0.02, 1))
        for sx, k in SX.items():
            sg = s if sx == "l" else -s
            theta = 0.15 + 0.85 * sg
            beta = 0.35 + 1.25 * max(0.0, -sg) + 0.35 * max(0.0, sg)
            leg(sx, k, theta, beta)
            arm(sx, k, -0.95 * sg, 1.45)
        fist(1.0)
        shift("pelvis", (0, 0, -0.06 + 0.035 * abs(math.cos(2 * math.pi * ph))))

    def new_action(name):
        reset()
        act = bpy.data.actions.new(name)
        if rig.animation_data is None: rig.animation_data_create()
        rig.animation_data.action = act
        return act

    acts = []
    # ---- Run: 14-frame cycle (0.58 s), linear keys, a head twitch now and then
    act = new_action("Run")
    n = 14
    for f in range(n + 1):
        reset()
        tw = 0.18 if f in (5, 6) else (-0.12 if f == 11 else 0.0)
        run_pose(f / n, tw)
        key(f)
    acts.append(act)

    # ---- Shove: crouch, the arm forces through, the shoulder shoves, a stumble, into the run (1.6 s)
    act = new_action("Shove")
    def stand_pose():
        aim("neck_01", (0, -0.12, 1)); aim("head", (0, -0.03, 1))
        for sx, k in SX.items():
            arm(sx, k, 0.0, 0.12, 0.13)
            leg(sx, k, 0.0, 0.03)
    def crouch_pose():
        aim("spine_01", (0, -0.5, 1)); aim("spine_02", (0, -0.4, 1)); aim("spine_03", (0.15, -0.3, 1))
        aim("neck_01", (0, -0.4, 1)); aim("head", (0, -0.2, 1))
        leg("l", 1, 0.55, 0.9); leg("r", -1, -0.15, 0.5)
        arm("r", -1, 1.5, 0.05, 0.05)          # the arm comes through first
        arm("l", 1, 0.2, 1.2)
        fist(0.5)
        shift("pelvis", (0, 0, -0.14))
    def shove_pose():
        aim("spine_01", (-0.2, -0.55, 1)); aim("spine_02", (-0.25, -0.45, 1)); aim("spine_03", (-0.3, -0.35, 1))
        aim("neck_01", (0, -0.5, 1)); aim("head", (0.1, -0.25, 1))
        leg("l", 1, -0.3, 0.6); leg("r", -1, 0.8, 1.1)
        arm("l", 1, 0.6, 0.4, 0.4)              # shoulder and forearm shove the leaf aside
        arm("r", -1, 1.0, 0.6)
        fist(0.8)
        shift("pelvis", (0, -0.12, -0.16))
    def stumble_pose():
        aim("spine_01", (0.15, -0.6, 1)); aim("spine_02", (0.1, -0.5, 1)); aim("spine_03", (0.0, -0.4, 1))
        aim("neck_01", (0, -0.2, 1)); aim("head", (-0.2, 0.0, 1))
        leg("l", 1, 0.9, 1.4); leg("r", -1, -0.4, 0.3)
        arm("l", 1, -0.6, 0.9, 0.35); arm("r", -1, 0.9, 0.3, 0.35)
        fist(1.0)
        shift("pelvis", (0, -0.25, -0.12))
    for f, fn in ((0, stand_pose), (8, crouch_pose), (18, shove_pose), (28, stumble_pose), (38, lambda: run_pose(0.0))):
        reset(); fn(); key(f)
    acts.append(act)

    # ---- Hammer: both fists pounding on the glass, alternating, head pressed forward (0.9 s loop)
    act = new_action("Hammer")
    def hammer_pose(ph):
        aim("spine_01", (0, -0.2, 1)); aim("spine_02", (0, -0.25, 1)); aim("spine_03", (0, -0.3, 1))
        aim("neck_01", (0, -0.6, 1)); aim("head", (0, -0.35, 1))
        for sx, k in SX.items():
            p = (ph + (0.0 if sx == "l" else 0.5)) % 1.0
            strike = math.exp(-((p - 0.25) / 0.1) ** 2)       # a sharp hit, slow wind-up
            up = 1.0 - strike
            aim("upperarm_" + sx, (k * 0.22, -0.55 - 0.4 * strike, 0.5 * up - 0.05))
            aim("lowerarm_" + sx, (k * 0.08, -0.25 - 0.75 * strike, 0.85 * up + 0.05))
            leg(sx, k, 0.12 if sx == "l" else -0.1, 0.12)
        fist(1.0)
        shift("pelvis", (0, -0.05, -0.02))
    n = 22
    for f in range(0, n + 1, 2):
        reset(); hammer_pose(f / n); key(f)
    acts.append(act)

    # ---- Idle: standing, head tilted a little too far
    act = new_action("Idle")
    for f, tilt in ((0, 0.0), (36, 0.22), (60, 0.22), (72, 0.0)):
        reset(); stand_pose(); aim("head", (tilt, -0.03, 1)); key(f)
    acts.append(act)

    # every action becomes an NLA track so the exporter writes them all
    rig.animation_data.action = None
    for a in acts:
        tr = rig.animation_data.nla_tracks.new(); tr.name = a.name
        st = tr.strips.new(a.name, int(a.frame_range[0]), a)
        tr.mute = True
    for a in acts: a.use_fake_user = True
    reset()
    bpy.ops.object.mode_set(mode='OBJECT')
    mesh.name = mesh.data.name = "Body"
    bpy.ops.object.select_all(action='DESELECT')
    rig.select_set(True); mesh.select_set(True)
    path = os.path.join(out_dir, "zarya_rig.glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB', use_selection=True, export_yup=True,
                              export_animations=True, export_animation_mode='ACTIONS', export_skins=True,
                              export_apply=False, export_image_format='AUTO', export_force_sampling=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out_dir, "zarya_rig.blend"))
    print("NB export", path, [a.name for a in acts])
