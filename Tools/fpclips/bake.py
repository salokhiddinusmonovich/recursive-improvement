import sys, json, numpy as np
sys.path.insert(0,'/tmp/fpbake')
from alias import AnyRig
FING=['index','middle','ring','pinky','thumb']
def unit(v): n=np.linalg.norm(v); return v/n if n>1e-9 else v
def ang(a,b): return np.degrees(np.arccos(np.clip(np.dot(unit(a),unit(b)),-1,1)))
def body(W,U):
    r=W['thigh_r'][:3,3]-W['thigh_l'][:3,3]; r=unit(r-U*np.dot(r,U)); f=np.cross(U,r)
    # forward = toes side: decide sign once per frame from the feet
    return r,f
def bake(path,clip,name,mirror=False,t0=None,t1=None):
    rig=AnyRig(path); clip=clip if clip in rig.anims else list(rig.anims)[0]
    T,tps=rig.frames(clip); W0=rig.pose(clip,0)
    h=W0['Head'][:3,3]-W0['foot_l'][:3,3]; U=np.zeros(3); k=np.argmax(abs(h)); U[k]=np.sign(h[k])
    P=lambda W,b:W[b][:3,3]
    arm=np.linalg.norm(P(W0,'lowerarm_r')-P(W0,'upperarm_r'))+np.linalg.norm(P(W0,'hand_r')-P(W0,'lowerarm_r'))
    R0,F0=body(W0,U)
    eye0=P(W0,'Head')+U*0.07*arm/0.55+F0*0.09*arm/0.55
    f0=int(t0*tps) if t0 is not None else 0; f1=int(t1*tps) if t1 is not None else T
    out={'name':name,'fps':float(tps),'frames':f1-f0+1,'src':path.split('/')[-1],'mirror':mirror,'L':{},'R':{},'eye':[],'pitch':[],'yaw':[]}
    for s in 'LR': out[s]={'p':[],'a':[],'n':[],'c':[]}
    for fr in range(f0,f1+1):
        W=rig.pose(clip,fr); Rb,Fb=body(W,U)
        C=lambda v:np.array([np.dot(v,Rb),np.dot(v,U),np.dot(v,Fb)])
        eye=P(W,'Head')+(W['Head'][:3,:3]@np.linalg.inv(W0['Head'][:3,:3])@(U*0.07+F0*0.09))*arm/0.55
        e=C(eye-eye0)/arm
        hf=C(W['Head'][:3,:3]@np.linalg.inv(W0['Head'][:3,:3])@F0)
        pitch=np.degrees(np.arcsin(np.clip(hf[1],-1,1))); yaw=np.degrees(np.arctan2(hf[0],hf[2]))
        for s,sx in (('L','l'),('R','r')):
            hand=P(W,'hand_'+sx); mid=P(W,'middle_01_'+sx)
            a=C(unit(mid-hand)); t=C(P(W,'index_01_'+sx)-P(W,'pinky_01_'+sx))
            n=unit(np.cross(a,t) if sx=='r' else np.cross(t,a))
            grip=hand+unit(mid-hand)*np.linalg.norm(mid-hand)*0.95
            p=C(grip-eye)/arm
            c=[]
            for f in FING:
                ch=[P(W,'hand_'+sx)]+[P(W,'%s_%02d_%s'%(f,k,sx)) for k in (1,2,3)]+[P(W,'%s_04_leaf_%s'%(f,sx))] if '%s_04_leaf_%s'%(f,sx) in W else None
                if ch is None: c.append(20.0); continue
                segs=[ch[i+1]-ch[i] for i in range(len(ch)-1)]
                tot=sum(ang(segs[i],segs[i+1]) for i in range(1 if f!='thumb' else 1,len(segs)-1))
                c.append(float(tot/(2.7 if f!='thumb' else 1.9)))
            out[s]['p'].append(p); out[s]['a'].append(a); out[s]['n'].append(n); out[s]['c'].append(c)
        out['eye'].append(e); out['pitch'].append(pitch); out['yaw'].append(yaw)
    if mirror:
        out['L'],out['R']=out['R'],out['L']
        for s in 'LR':
            for key in 'pan': out[s][key]=[np.array([-v[0],v[1],v[2]]) for v in out[s][key]]
        out['eye']=[np.array([-v[0],v[1],v[2]]) for v in out['eye']]; out['yaw']=[-y for y in out['yaw']]
    return out
def ser(o):
    r={k:v for k,v in o.items() if k not in ('L','R','eye','pitch','yaw')}
    for s in 'LR': r[s]={k:[round(float(x),4) for v in o[s][k] for x in np.atleast_1d(v)] for k in o[s]}
    r['eye']=[round(float(x),4) for v in o['eye'] for x in v]; r['pitch']=[round(float(x),2) for x in o['pitch']]; r['yaw']=[round(float(x),2) for x in o['yaw']]
    return r
def report(o):
    print('==',o['name'],o['frames'],'f')
    for s in 'LR':
        p=np.array(o[s]['p']); sp=np.r_[0,np.linalg.norm(np.diff(p,axis=0),axis=1)]*o['fps']
        print(' ',s,'x[%.2f %.2f] y[%.2f %.2f] z[%.2f %.2f] maxspd %.2f'%(p[:,0].min(),p[:,0].max(),p[:,1].min(),p[:,1].max(),p[:,2].min(),p[:,2].max(),sp.max()))
        idx=list(range(0,o['frames'],max(1,o['frames']//10)))
        print('   z ',' '.join('%d:%.2f'%(i,p[i,2]) for i in idx)); print('   y ',' '.join('%d:%.2f'%(i,p[i,1]) for i in idx))
        print('   curl idx',' '.join('%d:%.0f'%(i,o[s]['c'][i][0]) for i in idx))
    print('  pitch',' '.join('%.0f'%o['pitch'][i] for i in range(0,o['frames'],max(1,o['frames']//10))),' eye y',' '.join('%.2f'%o['eye'][i][1] for i in range(0,o['frames'],max(1,o['frames']//10))))
