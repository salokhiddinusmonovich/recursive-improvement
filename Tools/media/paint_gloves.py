"""Paints engineer_gloves.png (+_normal) from faces.json: sleeves on the arms, leather fingerless gloves, bare fingertips.
Usage: python3 paint_gloves.py faces.json"""
import json, sys, numpy as np
from PIL import Image, ImageDraw, ImageFilter
N=2048
T='/home/salokhiddin/Документы/RecursiveImprovement/Assets/NightBuild/ThirdParty/Engineer/Textures/'
skin=np.asarray(Image.open(T+'young_lightskinned_male_diffuse3.png').convert('RGB')).astype(np.float32)/255
faces=json.load(open(sys.argv[1]))
lay={k:Image.new('L',(N,N),0) for k in ('sleeve','leather','skin')}
dr={k:ImageDraw.Draw(v) for k,v in lay.items()}
for ob,b,uv,w in faces:
    if ob!='Engineer.body': continue
    pts=[(u*N,(1-v)*N) for u,v in uv]
    base=b.rsplit('_',1)[0]
    if base=='clavicle': continue
    if base in('upperarm','lowerarm'): k='sleeve'
    elif base=='hand':
        k='sleeve' if sum(x for n,x in w.items() if 'lowerarm' in n)>0.9 else 'leather'
    elif base in('thumb_01','thumb_02') or base.endswith('_01'):
        tip=sum(x for n,x in w.items() if n.endswith(('_02_l','_02_r'))) if base!='thumb_02' else sum(x for n,x in w.items() if 'thumb_03' in n)
        own=sum(x for n,x in w.items() if n.startswith(base)); hw=sum(x for n,x in w.items() if n.startswith('hand'))
        k='leather' if (base.startswith('thumb') and base!='thumb_02') or hw+own*0.35>tip else 'skin'
    else: k='skin'
    if k=='skin': k='leather'   # full-finger work gloves (bare fingertips read as pale stubs on camera)
    dr[k].polygon(pts,fill=255)
def m(k,grow=3): return np.asarray(lay[k].filter(ImageFilter.MaxFilter(2*grow+1))).astype(np.float32)/255
S,L,K=m('sleeve',8),m('leather',4),m('skin',2)
L=L*(1-K); S=S*(1-L)*(1-K)
rng=np.random.default_rng(7)
def noise(scale,oct=4):
    acc=np.zeros((N,N),np.float32); a=1;tot=0
    for o in range(oct):
        s=max(2,int(N/scale*2**o))
        n=rng.random((s,s)).astype(np.float32)
        acc+=a*np.asarray(Image.fromarray((n*255).astype(np.uint8)).resize((N,N),Image.BICUBIC)).astype(np.float32)/255
        tot+=a;a*=0.5
    return acc/tot
yy,xx=np.mgrid[0:N,0:N].astype(np.float32)
weave=(np.sin(xx*2.6)*np.sin(yy*2.6))*0.5
n1=noise(300); n2=noise(60)
folds=(np.sin(xx/9.0+n1*14)*0.5+0.5)**3
clothH=0.35*weave*0.2+0.6*folds+0.3*n2
clothC=np.array([0.115,0.112,0.105])[None,None,:]*(0.75+0.5*n2[...,None])*(0.85+0.3*(1-folds[...,None]))
wear=np.clip((noise(120)-0.62)*4,0,1)[...,None]
clothC=clothC*(1-wear*0.35)+np.array([0.2,0.19,0.17])*wear*0.35
g=noise(5,2); gr=noise(400); gl=noise(40,2)
crease=np.clip(1-np.abs(np.sin(yy/23+gr*9))*12,0,1)*0.5
leatherH=0.12*g+0.08*gl+crease
LEATHER=np.array([0.12,0.095,0.075])
leatherC=LEATHER[None,None,:]*(0.92+0.1*g[...,None]+0.06*gl[...,None]-0.15*crease[...,None])
scuff=np.clip((noise(80)-0.66)*2,0,1)[...,None]*0.6
leatherC=leatherC*(1-scuff*0.4)+np.array([0.17,0.13,0.1])*scuff*0.4
edge=np.clip(np.asarray(Image.fromarray((L*255).astype(np.uint8)).filter(ImageFilter.FIND_EDGES).filter(ImageFilter.MaxFilter(9)).filter(ImageFilter.GaussianBlur(2))).astype(np.float32)/255*2,0,1)
stitch=((np.sin(xx*1.4)+np.sin(yy*1.4))>1.2).astype(np.float32)
leatherC=leatherC*(1-0.5*edge[...,None])+np.array([0.3,0.27,0.22])*(edge*stitch*0.6)[...,None]
leatherH=leatherH+edge*0.8
skinC=skin*(0.92+0.08*noise(50)[...,None])*np.array([0.86,0.72,0.62])
col=clothC*S[...,None]+leatherC*L[...,None]+skinC*np.clip(1-S-L,0,1)[...,None]
smooth=0.12*S+0.4*L*(0.85+0.15*g)+0.22*np.clip(1-S-L,0,1)
H=clothH*S+leatherH*L+noise(25,2)*0.15*np.clip(1-S-L,0,1)
H=np.asarray(Image.fromarray((np.clip(H,0,1)*255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.8))).astype(np.float32)/255
dx=np.roll(H,-1,1)-np.roll(H,1,1); dy=np.roll(H,-1,0)-np.roll(H,1,0)
st=0.9
nx,ny,nz=-dx*st,dy*st,np.ones_like(H); l=np.sqrt(nx*nx+ny*ny+nz*nz)
nrm=np.stack([nx/l,ny/l,nz/l],-1)*0.5+0.5
rgba=np.concatenate([np.clip(col,0,1),np.clip(smooth,0,1)[...,None]],-1)
Image.fromarray((rgba*255).astype(np.uint8),'RGBA').save(T+'engineer_gloves.png')
Image.fromarray((nrm*255).astype(np.uint8)).save(T+'engineer_gloves_normal.png')
print('ok')
