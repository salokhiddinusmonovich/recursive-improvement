"""Place ElevenLabs clips from ~/Загрузки named <who>_<lang>__<key>.mp3.
player -> Voice/<lang>/player/<key>.mp3 ; robot -> Voice/<lang>/<key>.wav (robot effect). Same-key old files removed.
Originals stay in ~/Загрузки (copied, not moved)."""
import os, re, shutil, importlib.util
HERE=os.path.dirname(os.path.abspath(__file__))
import sys
DL=sys.argv[1] if len(sys.argv)>1 else os.path.expanduser('~/Загрузки')
V=os.path.expanduser('~/Документы/RecursiveImprovement/Assets/NightBuild/Resources/Voice')
spec=importlib.util.spec_from_file_location('rb',os.path.join(HERE,'rbfx.py')); rb=importlib.util.module_from_spec(spec); spec.loader.exec_module(rb)
pat=re.compile(r'^(player|robot)_(en|ru|uz)__([A-Za-z0-9_]+)\.mp3$')
done={'player':0,'robot':0}; skipped=[]
for f in sorted(os.listdir(DL)):
    m=pat.match(f)
    if not m or f=='robot_en__m0_q.mp3': continue
    who,lang,key=m.groups(); src=os.path.join(DL,f)
    d=os.path.join(V,lang,'player') if who=='player' else os.path.join(V,lang)
    if not os.path.isdir(d): skipped.append(f); continue
    for ext in ('.wav','.ogg','.mp3'):
        for old in (os.path.join(d,key+ext),os.path.join(d,key+ext+'.meta')):
            if os.path.exists(old): os.remove(old)
    if who=='player': shutil.copy2(src,os.path.join(d,key+'.mp3'))
    else: rb.save(os.path.join(d,key+'.wav'),rb.fx(rb.load(src)))
    done[who]+=1
print('placed',done,'skipped',skipped)
