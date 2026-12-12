# blender -b --python dump_arm_faces.py -- faces.json : arm/hand faces of the engineer with UVs and bone weights
import bpy, json, sys
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath="/home/salokhiddin/Документы/RecursiveImprovement/Assets/NightBuild/ThirdParty/Engineer/Engineer.fbx")
out=[]
for ob in bpy.data.objects:
    if ob.type!='MESH' or not ob.data.uv_layers: continue
    me=ob.data; uv=me.uv_layers.active.data
    gn={g.index:g.name for g in ob.vertex_groups}
    if not any(n.startswith('hand') or 'lowerarm' in n for n in gn.values()): continue
    for p in me.polygons:
        w={}
        for vi in p.vertices:
            for g in me.vertices[vi].groups:
                n=gn.get(g.group)
                if n: w[n]=w.get(n,0)+g.weight
        if not w: continue
        best=max(w,key=w.get)
        if not any(k in best for k in ('upperarm','lowerarm','hand','index','middle','ring','pinky','thumb','clavicle')): continue
        out.append([ob.name,best,[[uv[li].uv[0],uv[li].uv[1]] for li in p.loop_indices], {k:round(v,3) for k,v in w.items()}])
json.dump(out,open(sys.argv[-1],'w'))
print("FACES",len(out))
