"""Engineer voice lines: edge-tts (Andrew/Dmitry/Sardor, slower, lower) -> humanroom chain -> Voice/<lang>/player/<key>.wav
Usage: .venv_tts/bin/python Tools/media/nv.py key "EN text" "RU text" "UZ text" [key ...]"""
import sys, os, subprocess, tempfile, importlib.util
HERE=os.path.dirname(os.path.abspath(__file__))
V=os.path.expanduser('~/Документы/RecursiveImprovement/Assets/NightBuild/Resources/Voice')
VOICES={'en':'en-US-AndrewNeural','ru':'ru-RU-DmitryNeural','uz':'uz-UZ-SardorNeural'}
spec=importlib.util.spec_from_file_location('hr',os.path.join(HERE,'humanroom_fx.py')); hr=importlib.util.module_from_spec(spec); spec.loader.exec_module(hr)
a=[x for x in sys.argv[1:] if x!='--force']
for i in range(0,len(a),4):
    key=a[i]
    for lang,text in zip(('en','ru','uz'),a[i+1:i+4]):
        tmp=tempfile.mktemp(suffix='.mp3')
        out=os.path.join(V,lang,'player',key+'.wav')
        if os.path.exists(out) and '--force' not in sys.argv: print(lang,key,'exists'); continue
        for attempt in range(6):
            r=subprocess.run([sys.executable,'-m','edge_tts','--voice',VOICES[lang],'--rate=-10%','--pitch=-4Hz','--text',text,'--write-media',tmp],capture_output=True)
            if r.returncode==0 and os.path.exists(tmp) and os.path.getsize(tmp)>1000: break
            import time; time.sleep(5+attempt*5)
        else:
            print(lang,key,'FAILED'); continue
        out=os.path.join(V,lang,'player',key+'.wav')
        hr.save(out,hr.fx(hr.load(tmp))); os.remove(tmp)
        print(lang,key,'ok')
