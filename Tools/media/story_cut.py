"""Cut the self-playing simple story into per-beat clips with the on-screen text burned in.
Input: REC/<run>/f%05d.jpg + audio.wav + REC/<run>.log (NBHUD / NBBEAT lines), from Tools/media/record.sh story.
Output: REC/anim/anim_<beat>.mp4 (and anim_full_<run>.mp4).
Usage: python3 Tools/media/story_cut.py story [storylate]"""
import os, re, sys, subprocess, shutil, wave
from PIL import Image, ImageDraw, ImageFont

REC = os.path.expanduser('~/Документы/RecursiveImprovement/Recordings')
FONT = os.path.expanduser('~/Документы/RecursiveImprovement/Assets/NightBuild/Resources/NBMono.ttf')
FPS = 30
W, H = 1280, 720
f_obj = ImageFont.truetype(FONT, 22); f_sub = ImageFont.truetype(FONT, 26); f_card = ImageFont.truetype(FONT, 30); f_big = ImageFont.truetype(FONT, 44)


def parse(log):
    hud, beats = {}, []
    for line in open(log, encoding='utf-8', errors='ignore'):
        m = re.match(r'NBHUD (\d+) ?(.*)$', line.rstrip('\n'))
        if m:
            d = {}
            for part in m.group(2).split('|'):
                if '=' in part:
                    k, v = part.split('=', 1)
                    d.setdefault(k, []).append(v)
            hud[int(m.group(1))] = d
        m = re.match(r'NBBEAT (\d+) (.*)$', line.rstrip('\n'))
        if m: beats.append((int(m.group(1)), m.group(2).strip()))
    return hud, beats


def text_c(dr, y, s, font, fill, wrap=60):
    lines = []
    for para in s.split('\n'):
        cur = ''
        for w in para.split(' '):
            if len(cur) + len(w) + 1 > wrap and cur: lines.append(cur); cur = w
            else: cur = (cur + ' ' + w).strip()
        lines.append(cur)
    for i, l in enumerate(lines):
        tw = dr.textlength(l, font=font)
        x = (W - tw) / 2
        dr.text((x + 2, y + 2 + i * (font.size + 8)), l, font=font, fill=(0, 0, 0))
        dr.text((x, y + i * (font.size + 8)), l, font=font, fill=fill)


def burn(im, d):
    if not d: return im
    if 'BLACK' in d:
        a = float(d['BLACK'][0])
        im = Image.blend(im, Image.new('RGB', im.size, (0, 0, 0)), max(0.0, min(1.0, a)))
    dr = ImageDraw.Draw(im)
    if 'CARD' in d:
        im.paste((0, 0, 0), (0, 0, W, H)); dr = ImageDraw.Draw(im)
        text_c(dr, H * 0.42, d['CARD'][0], f_card, (235, 230, 220), 48)
    if 'END' in d:
        im.paste((0, 0, 0), (0, 0, W, H)); dr = ImageDraw.Draw(im)
        t, s = (d['END'][0].split('~') + [''])[:2]
        text_c(dr, H * 0.36, t, f_big, (230, 60, 50), 40)
        text_c(dr, H * 0.52, s, f_sub, (220, 215, 205), 50)
    if 'OBJ' in d:
        m = int(max(W, H) * 0.03)
        dr.text((m + 2, m + 2), '— ' + d['OBJ'][0], font=f_obj, fill=(0, 0, 0)); dr.text((m, m), '— ' + d['OBJ'][0], font=f_obj, fill=(235, 230, 218))
    if 'PROMPT' in d: text_c(dr, H * 0.7, d['PROMPT'][0], f_sub, (255, 255, 255))
    if 'CHOICE' in d:
        for i, c in enumerate(d['CHOICE'][0].split('~')): text_c(dr, H * 0.56 + i * 40, c, f_sub, (215, 255, 215))
    if 'TYPE' in d: text_c(dr, H * 0.8, d['TYPE'][0] + '_', f_card, (100, 255, 140))
    if 'SUB' in d:
        s = d['SUB'][-1]
        col = (100, 255, 140) if s.startswith('>') else (255, 90, 76) if s.startswith('UNIT-7') else (245, 240, 228)
        text_c(dr, H * 0.89 if 'TYPE' not in d else H * 0.92, s, f_sub, col)
    return im


def run(name):
    src = os.path.join(REC, name); log = src + '.log'
    hud, beats = parse(log)
    frames = sorted(f for f in os.listdir(src) if f.startswith('f') and f.endswith('.jpg'))
    n = len(frames)
    tmp = os.path.join(REC, 'anim_tmp_' + name); shutil.rmtree(tmp, ignore_errors=True); os.makedirs(tmp)
    cur = {}
    for i in range(n):
        if i in hud: cur = hud[i]
        im = Image.open(os.path.join(src, frames[i])).convert('RGB')
        burn(im, cur).save(os.path.join(tmp, 'o%05d.jpg' % i), quality=90)
    out = os.path.join(REC, 'anim'); os.makedirs(out, exist_ok=True)
    aud = os.path.join(src, 'audio.wav')
    full = os.path.join(out, 'anim_full_%s.mp4' % name)
    enc = ['-c:v', 'libx264', '-pix_fmt', 'yuv420p', '-crf', '21', '-preset', 'medium', '-c:a', 'aac', '-b:a', '160k']
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-framerate', str(FPS), '-i', os.path.join(tmp, 'o%05d.jpg'), '-i', aud, '-shortest'] + enc + [full], check=True)
    # one clip per beat
    marks = [(f, b) for f, b in beats if b]
    for j, (f0, b) in enumerate(marks):
        f1 = marks[j + 1][0] if j + 1 < len(marks) else n
        if name != 'story' and b != '7_breaker': continue   # the late run only adds its own ending
        tag = b if name == 'story' else b + '_late'
        if name == 'story' and b == '7_breaker': tag = b + '_switchedoff'
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-ss', '%.3f' % (f0 / FPS), '-t', '%.3f' % ((f1 - f0) / FPS), '-i', full] + enc + [os.path.join(out, 'anim_%s.mp4' % tag)], check=True)
        print('anim_%s.mp4  %.1fs' % (tag, (f1 - f0) / FPS))
    shutil.rmtree(tmp, ignore_errors=True)


for a in sys.argv[1:] or ['story']: run(a)
