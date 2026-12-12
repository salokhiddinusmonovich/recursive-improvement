"""Teaser v4 editor.
Inputs (in REC, default ~/Документы/RecursiveImprovement/Recordings):
  clip/ + clip.log   from the player with -batchmode -nbClip REC/clip   (gameplay scenes, NBSUB subtitles)
  tz4/  + tz4.log    from the player with -batchmode -nbTeaser2 REC/tz4 (trailer shots, NBSHOT ranges)
Output: REC/v5frames/o%05d.jpg + REC/v5audio.wav  (then ffmpeg them together)."""
import os, subprocess, wave, shutil, random, re
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageChops, ImageEnhance
S=os.environ.get('REC',os.path.expanduser('~/Документы/RecursiveImprovement/Recordings'))
SRC=S+'/tz4'; OUT=S+'/v5frames'
VOICE=os.path.expanduser('~/Документы/RecursiveImprovement/Assets/NightBuild/Resources/Voice/en/')
FONT=os.path.expanduser('~/Документы/RecursiveImprovement/Assets/NightBuild/Resources/NBMono.ttf')
FPS=30; SR=48000; SPF=SR//FPS; W,H=1280,720
random.seed(7)
shutil.rmtree(OUT,ignore_errors=True); os.makedirs(OUT)

def dec(path):
    raw=subprocess.run(['ffmpeg','-v','quiet','-i',path,'-ac','1','-ar',str(SR),'-f','s16le','-'],capture_output=True,check=True).stdout
    return np.frombuffer(raw,np.int16).astype(np.float32)/32768
def readwav(p):
    w=wave.open(p); ch=w.getnchannels(); a=np.frombuffer(w.readframes(w.getnframes()),np.int16).astype(np.float32).reshape(-1,ch).mean(1)/32768
    if w.getframerate()!=SR: a=np.interp(np.linspace(0,len(a)-1,int(len(a)*SR/w.getframerate())),np.arange(len(a)),a).astype(np.float32)
    return a
game=readwav(SRC+'/audio.wav')
CLIP=S+'/clip'
cgame=readwav(CLIP+'/audio.wav')
subs={}
for line in open(S+'/clip.log',encoding='utf-8',errors='ignore'):
    m=re.match(r'NBSUB (\d+) ?(.*)$',line.rstrip('\n'))
    if m: subs[int(m.group(1))]=m.group(2) or None
_keys=sorted(subs)
def sub_at(k):
    v=None
    for kk in _keys:
        if kk<=k: v=subs[kk]
        else: break
    return v
frames=[]; gamea=[]; events=[]
def T(): return len(frames)/FPS
def shot(a,b,shake=0,gain=1.0):
    for k in range(a,b):
        frames.append(('shot',(k,shake if k-a<8 else 0))); gamea.append((k,gain))
def cshot(a,b,gain=1.0,shake=0):
    for k in range(a,b):
        frames.append(('cshot',(k,shake if k-a<8 else 0,True))); gamea.append(('c',k,gain))
def card(text,sec,sub=None):
    n=int(sec*FPS)
    for i in range(n): frames.append(('card',(text,sub,i,n))); gamea.append(None)
def black(sec):
    for i in range(int(sec*FPS)): frames.append(('black',None)); gamea.append(None)
def flash(n=2):
    for i in range(n): frames.append(('flash',i)); gamea.append(None)
def ev(kind,arg=None,dt=0.0): events.append((T()+dt,kind,arg))

# ---------------- edit ----------------
SH={}
for line in open(S+'/tz4.log',encoding='utf-8',errors='ignore'):
    m=re.match(r'NBSHOT (\S+) (\d+) (\d+)',line)
    if m: SH[m.group(1)]=(int(m.group(2)),int(m.group(3)))
CS={}
for line in open(S+'/clip.log',encoding='utf-8',errors='ignore'):
    m=re.match(r'NBSHOT (\S+) (\d+) (\d+)',line)
    if m: CS[m.group(1)]=(int(m.group(2)),int(m.group(3)))
def at_sub(text,after=0):
    for k in _keys:
        if k>=after and subs[k] and subs[k].startswith(text): return k
    raise KeyError(text)
def hitshot(name,n,card_text=None,card_sec=1.6,gain=1.0,sh=10,off=0.4):
    a0,b0=SH[name]; a=a0+int((b0-a0-n)*off)
    ev('braam',gain); flash(1); shot(a,a+n,shake=sh,gain=0.0)
    if card_text: black(0.35); card(card_text,card_sec)
    else: black(0.25)
def chit(k,n,card_text,card_sec=1.6,gain=1.0,sh=10):
    ev('braam',gain); flash(1)
    for j in range(k,k+n): frames.append(('cshot',(j,sh if j-k<8 else 0,False))); gamea.append(None)
    black(0.35); card(card_text,card_sec)
def dip(sec=0.35): black(sec)
# ===== part 1: the scenes, with the engineer's voice =====
black(0.8)
i0=CS['intro'][0]
k_glance=at_sub('Still there'); k_watch=at_sub('> watch --until 06:00'); k_look=at_sub("It's looking")
cshot(i0+40, at_sub('> boot unit-7 --core recursive_v0.1')+30)             # seated at the desk, types the boot line
dip(0.3)
cshot(k_glance-12, k_glance+95)                                             # glance back at the robot
dip(0.3)
cshot(k_watch+20, k_look+70)                                                # hello, creator. it's looking at you.
ev('hit',0.8); dip(0.5)
t0,t1=CS['torch_short']; cshot(t0+30, t1)                                   # the flashlight dies; it's closer
ev('hit',0.8); dip(0.5)
n0,n1=CS['noise_behind']; cshot(n0, n1-5)                                   # a noise behind
ev('riser',2.2,0.0); black(0.9)
# ===== part 2: the trailer hits =====
chit(at_sub('> watch --until 0')+10,26,'ONE ENGINEER.')
hitshot('intro',24,'ONE NIGHT.',off=0.5)
hitshot('torch_robot',28,'ONE MACHINE.')
ev('riser',3.2,0.2)
hitshot('eyes',26,'IT LEARNS.',1.4)
hitshot('owl',22,None,gain=1.0,off=0.4)
ev('riser',2.6,0.0)
hitshot('awaken',16,None,gain=0.9,sh=14,off=0.55)
hitshot('empty',14,None,gain=0.9,sh=14)
hitshot('behind',13,None,gain=1.0,sh=16,off=0.5)
hitshot('headsnap',12,None,gain=1.0,sh=16,off=0.45)
hitshot('crawl',12,None,gain=1.0,sh=18)
ev('silence_until',1.4,1.4)
black(1.4)
ev('post_voice','v_thereyouare',-1.1)
la,lb=SH['lunge']; ev('sting'); flash(2); shot(la+7,lb,shake=22,gain=0.0)
black(0.6)
ev('braam',0.8); ev('hb_start',None,0.8); card('RECURSIVE IMPROVEMENT',2.4)
ev('braam',0.6); card('17.12',1.8)
card('RECURSIVE IMPROVEMENT',2.4,'Developed by Usmonov Saloxiddin')
card('COMING SOON',1.6,'СКОРО')
ev('hb_stop')
black(1.0)
# post-credit: total dark, its eyes light up, a whisper
ev('voice','amb1',1.4)
ea,eb=SH['eyes']; shot(ea+16,eb,gain=0.0)
black(0.5)
for k,(nm,n) in enumerate([('lunge',8),('owl',8),('headsnap',8)]):
    a0,b0=SH[nm]; a=a0+(b0-a0)//2
    ev('boom'); flash(1); shot(a,a+n,shake=14,gain=0.0); black(0.55 if k<2 else 0.25)
ev('boom',1.3)
card('TO BE CONTINUED...',2.4)
black(0.8)

# ---------------- render frames ----------------
f_big=ImageFont.truetype(FONT,60); f_sub=ImageFont.truetype(FONT,34); f_term=ImageFont.truetype(FONT,30); f_cap=ImageFont.truetype(FONT,30)
def grade(im):
    im=ImageEnhance.Brightness(im).enhance(1.18); im=ImageEnhance.Contrast(im).enhance(1.12)
    return im
def rgbsplit(im,d):
    r,g,b=im.split(); r=ImageChops.offset(r,d,0); b=ImageChops.offset(b,-d,0); return Image.merge('RGB',(r,g,b))
def jolt(im,sh):
    dx,dy=random.randint(-sh,sh),random.randint(-sh,sh)
    im=im.crop((40+dx,22+dy,W-40+dx,H-22+dy)).resize((W,H)); return rgbsplit(im,sh//3+2)
for i,(kind,data) in enumerate(frames):
    if kind=='shot':
        k,sh=data
        im=grade(Image.open(f'{SRC}/f{k:05d}.jpg').convert('RGB').resize((W,H)))
        if sh: im=jolt(im,sh)
    elif kind=='cshot':
        k,sh,caps=data
        im=grade(Image.open(f'{CLIP}/f{k:05d}.jpg').convert('RGB').resize((W,H)))
        if sh: im=jolt(im,sh)
        st=sub_at(k) if caps else None
        if st:
            d=ImageDraw.Draw(im); col=(120,255,150) if st.startswith('>') else ((255,110,100) if st.startswith('UNIT') else (235,232,225))
            tw=d.textlength(st,font=f_cap)
            d.text(((W-tw)/2+2,H-118+2),st,font=f_cap,fill=(0,0,0)); d.text(((W-tw)/2,H-118),st,font=f_cap,fill=col)
    elif kind=='card':
        text,sub,j,n=data
        im=Image.new('RGB',(W,H)); d=ImageDraw.Draw(im)
        a=min(1,j/8)*min(1,(n-j)/8) if sub is None or text!='RECURSIVE IMPROVEMENT' else 1.0
        if text=='RECURSIVE IMPROVEMENT' and sub is None: a=min(1,j/3)
        c=int(255*a); tw=d.textlength(text,font=f_big)
        jit=random.randint(-3,3) if j<6 else 0
        d.text(((W-tw)/2+jit,H/2-50),text,font=f_big,fill=(c,c,c))
        if sub:
            b=min(1,j/18)*min(1,(n-j)/10); cc=int(200*b); sw=d.textlength(sub,font=f_sub)
            d.text(((W-sw)/2,H/2+40),sub,font=f_sub,fill=(cc,cc,cc))
            d.text(((W-tw)/2,H/2-50),text,font=f_big,fill=(255,255,255))
        if j<4 and text=='RECURSIVE IMPROVEMENT' and sub is None: im=rgbsplit(im,12)
    elif kind=='black': im=Image.new('RGB',(W,H))
    else: im=Image.new('RGB',(W,H),(235,235,235) if data==0 else (40,40,40))
    d=ImageDraw.Draw(im); d.rectangle((0,0,W,79),fill=0); d.rectangle((0,H-80,W,H),fill=0)   # letterbox
    im.save(f'{OUT}/o{i:05d}.jpg',quality=93)
N=len(frames); dur=N/FPS; L=N*SPF
print('frames',N,'dur',dur)

# ---------------- audio ----------------
t=np.arange(L)/SR
mix=np.zeros(L,np.float32)
g=np.zeros(L,np.float32)
for i,ga in enumerate(gamea):
    if ga is None: continue
    if ga[0]=='c':
        _,k,gain=ga; s=k*SPF; seg=cgame[s:s+SPF]; g[i*SPF:i*SPF+len(seg)]=seg*gain; continue
    k,gain=ga; s=k*SPF; seg=game[s:s+SPF]
    g[i*SPF:i*SPF+len(seg)]=seg*gain
mix+=g*0.9
def at(sec): return int(sec*SR)
def add(sig,sec,gain=1.0):
    s=at(sec)
    if s>=L: return
    e=min(L,s+len(sig)); mix[s:e]+=sig[:e-s]*gain
def env(n,a,r):
    e=np.ones(n,np.float32); a=int(a*SR); r=int(r*SR)
    if a: e[:a]=np.linspace(0,1,a)
    if r: e[-r:]=np.linspace(1,0,r)
    return e
rng=np.random.default_rng(1)
def braam(dur=3.0):
    n=int(dur*SR); tt=np.arange(n)/SR
    f=np.array([36.7,55,73.4,110])
    s=sum(((tt*fr)%1*2-1)*(0.5 if fr<60 else 0.3) for fr in f).astype(np.float32)
    s=np.tanh(s*1.6)
    s=np.convolve(s,np.ones(24)/24,'same').astype(np.float32)
    sub=np.sin(2*np.pi*(32*tt+8*np.exp(-tt*6)))*np.exp(-tt*1.4)
    return (s*np.exp(-tt*1.1)*0.55+sub*0.5).astype(np.float32)*env(n,0.005,0.4)
def hb(sec,amp):
    def thump(f0):
        n=int(0.18*SR); tt=np.arange(n)/SR
        return (np.sin(2*np.pi*(f0*tt-25*tt*tt))*np.exp(-tt*22)).astype(np.float32)
    add(thump(62),sec,amp); add(thump(55),sec+0.22,amp*0.7)
def riser(dur):
    n=int(dur*SR); tt=np.arange(n)/SR
    noise=rng.standard_normal(n).astype(np.float32)
    k=(tt/dur)**2
    tone=np.sin(2*np.pi*np.cumsum(200+1400*k)/SR).astype(np.float32)*0.15
    return (noise*0.05*k+tone*k)*1.0
def hit():
    n=int(1.2*SR); tt=np.arange(n)/SR
    return (np.sin(2*np.pi*(48*tt))*np.exp(-tt*5)+rng.standard_normal(n)*np.exp(-tt*18)*0.6).astype(np.float32)*0.9
def voicefile(key):
    for ext in ('.wav','.mp3','.ogg'):
        if os.path.exists(VOICE+key+ext): return VOICE+key+ext
    raise FileNotFoundError(key)
silence=[]
hb0=hb1=None
for (sec,kind,arg) in events:
    if kind=='braam': add(braam(), sec, arg or 1.0)
    elif kind=='hit': add(hit(), sec, arg or 1.0)
    elif kind=='boom': add(hit(), sec, 1.4*(arg or 1.0)); add(braam(1.6), sec, 0.9*(arg or 1.0))
    elif kind=='sting': add(hit(), sec, 1.3); add(braam(2.5), sec, 1.2)
    elif kind=='riser': add(riser(arg), sec, 1.0)
    elif kind=='voice': add(dec(voicefile(arg)), sec, 1.25)
    elif kind=='hb_start': hb0=sec
    elif kind=='hb_stop': hb1=sec
    elif kind=='silence_until': silence.append((sec,arg))
s=hb0
while hb0 is not None and s<hb1-0.3:            # heartbeat accelerating
    p=(s-hb0)/(hb1-hb0); hb(s,0.5+0.5*p); s+=1.0-0.62*p
drone=(np.sin(2*np.pi*41*t)*0.06+np.sin(2*np.pi*61.7*t)*0.035).astype(np.float32)
nz=np.convolve(rng.standard_normal(L).astype(np.float32),np.ones(200)/200,'same')*0.5
drone=(drone+nz)*(0.6+0.4*np.sin(2*np.pi*t/9))
mix+=drone
for (sec,d) in silence:                          # total silence before the lunge
    a=at(sec-d); b=at(sec)
    fade=np.linspace(1,0,int(0.08*SR))
    mix[a:a+len(fade)]*=fade; mix[a+len(fade):b]=0
for (sec,kind,arg) in events:
    if kind=='post_voice':
        v=dec(voicefile(arg))[int(0.3*SR):int(1.35*SR)]; v*=env(len(v),0.02,0.15); add(v, sec, 1.0)
mix[-at(1.5):]*=np.linspace(1,0,at(1.5))
mix=np.tanh(mix*1.1)/np.tanh(1.1)
mix/=max(1e-4,np.abs(mix).max()); mix*=0.95
with wave.open(S+'/v5audio.wav','wb') as wv:
    wv.setnchannels(1); wv.setsampwidth(2); wv.setframerate(SR); wv.writeframes((mix*32767).astype(np.int16).tobytes())
print('audio ok')
