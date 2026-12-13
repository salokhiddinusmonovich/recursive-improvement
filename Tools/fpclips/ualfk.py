import json, numpy as np
def qmat(q):
    w,x,y,z=q; n=np.sqrt(w*w+x*x+y*y+z*z); w,x,y,z=w/n,x/n,y/n,z/n
    return np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
def slerp(a,b,t):
    a=np.array(a,float); b=np.array(b,float)
    d=np.dot(a,b)
    if d<0: b=-b; d=-d
    if d>0.9995: r=a+(b-a)*t; return r/np.linalg.norm(r)
    th=np.arccos(d); return (np.sin((1-t)*th)*a+np.sin(t*th)*b)/np.sin(th)
def samp(keys,t,isq):
    if len(keys)==1 or t<=keys[0][0]: return np.array(keys[0][1],float)
    if t>=keys[-1][0]: return np.array(keys[-1][1],float)
    lo,hi=0,len(keys)-1
    while hi-lo>1:
        m=(lo+hi)//2
        if keys[m][0]<=t: lo=m
        else: hi=m
    t0,v0=keys[lo]; t1,v1=keys[hi]; u=(t-t0)/(t1-t0) if t1>t0 else 0
    return slerp(v0,v1,u) if isq else np.array(v0)+(np.array(v1)-np.array(v0))*u
class Rig:
    def __init__(s,path):
        d=json.load(open(path)); s.nodes={}; s.parent={}; s.local0={}; s.order=[]
        def walk(n,p):
            s.order.append(n['name']); s.parent[n['name']]=p; s.local0[n['name']]=np.array(n['transformation'],float).reshape(4,4)
            for c in n.get('children',[]): walk(c,n['name'])
        walk(d['rootnode'],None)
        s.anims={a['name'].split('|')[-1]:a for a in d['animations']}
    def pose(s,anim,tick):
        a=s.anims[anim]; ch={c['name']:c for c in a['channels']}; W={}
        for n in s.order:
            if n in ch:
                c=ch[n]; M=np.eye(4)
                sc=samp(c['scalingkeys'],tick,False); M[:3,:3]=qmat(samp(c['rotationkeys'],tick,True))*sc; M[:3,3]=samp(c['positionkeys'],tick,False)
            elif '$AssimpFbx$' in n and n.split('_$')[0] in ch: M=np.eye(4)
            else: M=s.local0[n]
            p=s.parent[n]; W[n]=M if p is None else W[p]@M
        return W
    def frames(s,anim): a=s.anims[anim]; return int(a['duration']), a['tickspersecond']
