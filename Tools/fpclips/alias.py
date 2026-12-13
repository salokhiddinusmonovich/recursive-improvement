import numpy as np
from ualfk import Rig
M={'Hips':'pelvis','Spine':'spine_01','Spine1':'spine_02','Spine2':'spine_03','Neck':'neck_01','Head':'Head'}
for s,S in (('l','Left'),('r','Right')):
    M.update({S+'Shoulder':'clavicle_'+s,S+'Arm':'upperarm_'+s,S+'ForeArm':'lowerarm_'+s,S+'Hand':'hand_'+s,S+'UpLeg':'thigh_'+s,S+'Leg':'calf_'+s,S+'Foot':'foot_'+s,S+'ToeBase':'ball_'+s})
    for f,F in (('thumb','Thumb'),('index','Index'),('middle','Middle'),('ring','Ring'),('pinky','Pinky')):
        for k in range(1,5): M[S+'Hand'+F+str(k)]='%s_%02d_%s'%(f,k,s) if k<4 else '%s_04_leaf_%s'%(f,s)
class AnyRig:
    """UAL or Mixamo rig with UAL-style bone names, meters, and a clip list."""
    def __init__(s,path):
        s.r=Rig(path); s.mix=any(n.startswith('mixamorig') for n in s.r.order)
        s.anims=s.r.anims; s.scale=1.0
        if s.mix:
            W=s.pose(list(s.anims)[0],0,raw=True)
            h=W['Head'][:3,3]-W['foot_l'][:3,3]; s.scale=1.0/100 if np.linalg.norm(h)>10 else 1.0
    def frames(s,a): return s.r.frames(a)
    def pose(s,a,t,raw=False):
        W=s.r.pose(a,t)
        if s.mix: W={M[n.split(':')[1]]:v for n,v in W.items() if ':' in n and '$' not in n and n.split(':')[1] in M}
        if not raw and s.scale!=1.0:
            W={k:np.vstack([np.hstack([v[:3,:3],v[:3,3:4]*s.scale]),[0,0,0,1]]) for k,v in W.items()}
        return W
