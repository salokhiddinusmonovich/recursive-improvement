# Transcribe every Uzbek clip with language detection; flag ones that sound Russian/English. Writes Screenshots/uz_voice_check.txt
import glob, os, re, sys
from faster_whisper import WhisperModel
root = os.path.join(os.path.dirname(__file__), '../..')
loc = open(os.path.join(root, 'Assets/NightBuild/Scripts/NBLoc.cs'), encoding='utf-8').read()
def uz_text(k):
    m = re.search(r'\["' + re.escape(k) + r'"\]\s*=\s*new\[\]\s*\{\s*"((?:[^"\\]|\\.)*)"\s*,\s*"((?:[^"\\]|\\.)*)"\s*,\s*"((?:[^"\\]|\\.)*)"', loc, re.S)
    return m.group(3) if m else '?'
model = WhisperModel('small', device='cpu', compute_type='int8', download_root=os.path.join(root, 'Tools/.venv_whisper/models'))
files = sorted(glob.glob(os.path.join(root, 'Assets/NightBuild/Resources/Voice/uz/player/*.mp3'))) + sorted(glob.glob(os.path.join(root, 'Assets/NightBuild/Resources/Voice/uz/*.wav')))
out = []; flagged = []
for f in files:
    k = os.path.splitext(os.path.basename(f))[0]
    import subprocess, numpy as np
    raw = subprocess.run(['ffmpeg','-v','quiet','-i',f,'-ac','1','-ar','16000','-f','f32le','-'], capture_output=True).stdout
    segs, info = model.transcribe(np.frombuffer(raw, np.float32), beam_size=1, vad_filter=False)
    txt = ' '.join(s.text.strip() for s in segs)
    probs = dict(info.all_language_probs or [])
    ru, en, uz = probs.get('ru', 0), probs.get('en', 0), probs.get('uz', 0)
    flag = (ru > 0.5 or en > 0.5)
    line = f"{'FLAG ' if flag else '     '}{('player/' if 'player' in f else 'robot/') + k:28s} det={info.language}:{info.language_probability:.2f} uz={uz:.2f} ru={ru:.2f} en={en:.2f} | heard: {txt} | expected: {uz_text(k)}"
    out.append(line); print(line, flush=True)
    if flag: flagged.append(line)
open(os.path.join(root, 'Screenshots/uz_voice_check.txt'), 'w', encoding='utf-8').write(f"{len(flagged)} flagged of {len(files)}\n\n" + '\n'.join(flagged) + '\n\n--- all ---\n' + '\n'.join(out) + '\n')
print('DONE', len(flagged), len(files))
