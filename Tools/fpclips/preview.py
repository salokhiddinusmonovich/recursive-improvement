import sys, numpy as np, matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
from ualfk import *
from alias import AnyRig
CH=[('pelvis','spine_01','spine_02','spine_03','neck_01','Head'),('spine_03','clavicle_l','upperarm_l','lowerarm_l','hand_l','middle_01_l'),('spine_03','clavicle_r','upperarm_r','lowerarm_r','hand_r','middle_01_r'),('pelvis','thigh_l','calf_l','foot_l','ball_l'),('pelvis','thigh_r','calf_r','foot_r','ball_r')]
FING=['thumb','index','middle','ring','pinky']
def frame(W0):
    right=W0['thigh_r'][:3,3]-W0['thigh_l'][:3,3]
    h=W0['Head'][:3,3]-W0['foot_l'][:3,3]; up=np.zeros(3); up[np.argmax(abs(h))]=np.sign(h[np.argmax(abs(h))])
    right=right-up*np.dot(right,up); right/=np.linalg.norm(right); fwd=np.cross(up,right)
    toe=W0['ball_l'][:3,3]-W0['foot_l'][:3,3]
    if np.dot(toe,fwd)<0: fwd=-fwd
    return right,up,fwd
def run(rigf,clip,out,n=8):
    r=AnyRig(rigf); clip=clip if clip in r.anims else list(r.anims)[0]; T,fps=r.frames(clip); W0=r.pose(clip,0)
    R,U,F=frame(r.pose('A_TPose',0) if 'A_TPose' in r.anims else W0)
    o=W0['root'][:3,3] if 'root' in W0 else W0['pelvis'][:3,3]-U*np.dot(W0['pelvis'][:3,3]-W0['foot_l'][:3,3],U)
    fig,ax=plt.subplots(2,n,figsize=(n*2.2,5))
    for i in range(n):
        t=T*i/(n-1); W=r.pose(clip,t)
        P=lambda b:(W[b][:3,3]-o)
        a=ax[0,i]; a.set_title('%s %d'%(clip[:14],round(t)),fontsize=7)
        for c in CH:
            pts=np.array([[np.dot(P(b),F),np.dot(P(b),U)] for b in c if b in W]); a.plot(pts[:,0],pts[:,1],'-',color='k' if c[1]!='clavicle_r' else 'r',lw=1)
        a.set_xlim(-0.8,0.9); a.set_ylim(0,1.9); a.set_aspect('equal'); a.axis('off')
        # FP: camera at head+eyes, body yaw, pitched down 20
        eye=P('Head')+U*0.08+F*0.1; pit=np.radians(20)
        cf=F*np.cos(pit)-U*np.sin(pit); cu=U*np.cos(pit)+F*np.sin(pit); cr=R
        b=ax[1,i]
        for c in CH[1:3]:
            pts=[]
            for bn in c[2:]:
                v=P(bn)-eye; z=np.dot(v,cf)
                if z>0.05: pts.append([np.dot(v,cr)/z,np.dot(v,cu)/z])
            if pts: pts=np.array(pts); b.plot(pts[:,0],pts[:,1],'o-',color='k' if 'l' in c[1][-1] else 'r',ms=2,lw=1.5)
            side=c[1][-1]
            for f in FING:
                pts=[]
                for k in ['01','02','03']:
                    bn='%s_%s_%s'%(f,k,side)
                    if bn in W:
                        v=P(bn)-eye; z=np.dot(v,cf)
                        if z>0.05: pts.append([np.dot(v,cr)/z,np.dot(v,cu)/z])
                if len(pts)>1: pts=np.array(pts); b.plot(pts[:,0],pts[:,1],'-',color='b',lw=0.7)
        b.set_xlim(-1.2,1.2); b.set_ylim(-0.7,0.7); b.set_aspect('equal'); b.set_xticks([]); b.set_yticks([])
    plt.tight_layout(); plt.savefig(out,dpi=70); plt.close()
if __name__=='__main__':
    run(sys.argv[1],sys.argv[2],sys.argv[3])
