#!/usr/bin/env python3
"""
v2_interact.py  --  Recursive Improvement / NightBuild, audio v2, agent "interact".

First-person interaction foley built ONLY from real CC0 / CC BY 4.0 recordings
(Oculus Audio Pack 01, Ben Burnes CC0 packs, rubberduck CC0 packs, Kenney CC0,
OpenGameArt CC0 entries mirrored by zuujis-cc0).  No synthesis as an audible
element (the camera-flash whine is a granular re-pitch of a REAL recorded
flash whine).  Dry, close, tight start, no limiter: every file is gain-scaled
only, true peak <= -1 dBTP verified on the final OGG.

Re-runnable:  python3 -I tools/audio/v2_interact.py [name_filter]
Needs: numpy, scipy, soundfile, matplotlib, ffmpeg (libvorbis).
Inputs : /home/claude/dl_cc0/...    (downloaded sources, untouched)
Outputs: Assets/NightBuild/Resources/Audio/Interact/*.ogg + MANIFEST_interact.md
WAV masters: /home/claude/audio_src/v2/interact/
"""
import os, sys, io, re, json, subprocess, hashlib
import numpy as np
import soundfile as sf
from scipy import signal

DL = '/home/claude/dl_cc0'
OUT = '/home/claude/repo/Assets/NightBuild/Resources/Audio/Interact'
WAV = '/home/claude/audio_src/v2/interact'
PNG = '/home/claude/audio_src/v2_png/interact'
CREDITS = '/home/claude/audio_src/v2/CC_BY_CREDITS_interact.txt'
SR = 48000
RNG = np.random.default_rng(7)

# ----------------------------------------------------------------- sources
O = 'Meta-open-sound/files/corpora/oculus-audio-pack/ogg/'
OX = 'oculus_ix/'
FO = 'foley_oculus/'
BBT = 'lav_ix/bb - Toolbox Rummaging (Sept 2021)/'
BBK = 'lav_ix/bb - Keyboard Sounds (Mar 2021)/'
BBS = 'lav_ix/bb - Smol Mechanisms (May 2021)/'
BBB = 'lav_ix/bb - Books, Paper, Writing (Jan 2021)/'
BBR = 'lav_ix/BB_Retail Therapy Sample Pack/'
MPC = 'lav_ix/Micro Pack - Paper Cutter/'
MSC = 'lav_ix/Micro Pack - Small Can/'
MKK = 'lav_ix/Micro Pack - Kitchen Knives/'
RD = 'lav_ix/100-CC0-wood-metal-SFX/'
RD1 = 'lav_ix/100-CC0-SFX/'
RPG = 'lav_ix/80-CC0-RPG-SFX/'
KEN = 'lav_ix/kenney_rpgaudio/Audio/'
OW = 'oga_ix/oga-10/sound-effects-pack/Owlish Media Sound Effects/'
UNI = 'oga_ix/oga-9/keyboard-soundpack-1-typing-and-single-keystrokes/unicae_games_keyboard_soundpack_1_0/'
CB = 'oga_ix/oga-10/sfx-circuit-breaker/Circuit Breaker/'
DLS = 'oga_ix/oga-10/door-lock-sounds/DoorLockSounds/DoorLockSounds/'
CAM = 'oga_ix/oga-10/camera/photo.ogg'
CLIP1 = 'oga_ix/oga-9/gun-reload-sound-effects/clipload1.wav'
CLIP2 = 'oga_ix/oga-9/gun-reload-sound-effects/clipload2.wav'
WINCH = 'oga_ix/oga-11/chain-winch-sounds/winch/winch - Marker #2.wav'
CREAK_OPEN = 'oga_street/various-sound-effects_sounds_8_door_creak_open.wav'
HINGE_SPOOKY = 'oga_street/creaky-door-hinge-spooky_creaky_door_hinge.wav'

OCULUS_COMMIT = '514c926efecdb3c7812bf00eedf8e5c8d61dd681'
LAV_COMMIT = 'f2b6264f9ab89fabc266914c3654685d68c5a39b'
OGA_COMMITS = {'3': '3b62423ed6c29b2a5e173209edb3686f8dff6c18', '8': 'f6a6985c6e6afd51e6219e77f01a789f82cc0c66',
               '9': '4c8ca812745b12d1bc4322097e7869a861de629e', '10': '4e1ae3c0e08f0be5286bda943d45a87d8ee20cb3',
               '11': 'a9b33a0416afc42cff1f4fbbe86b80396819818d', '12': 'd599dc24f1c1be92bf43dd92205bcab18a6b9e3d'}
OGA_AUTHORS = {'keyboard-soundpack-1-typing-and-single-keystrokes': 'unicaegames ("Keyboard Soundpack #1")',
               'sfx-circuit-breaker': 'CleytonKauffman ("SFX - Circuit breaker")',
               'door-lock-sounds': 'Cough-E ("Door Lock Sounds")',
               'camera': 'themightyglider ("Camera")',
               'gun-reload-sound-effects': 'BMacZero ("Gun Reload Sound Effects")',
               'chain-winch-sounds': 'bart ("Chain winch sounds")',
               'sound-effects-pack': 'OwlishMedia ("Sound Effects Pack")',
               'various-sound-effects': 'laleksic ("Various Sound Effects")',
               'creaky-door-hinge-spooky': 'w.forster ("Creaky Door Hinge Spooky")'}


def meta(rel):
    """-> dict(repo, commit, path, author, license) for a source path relative to DL."""
    if rel.startswith((O, OX, FO)):
        f = rel.split('/')[-1]
        return dict(repo='facebookincubator/Meta-open-sound', commit=OCULUS_COMMIT,
                    path='corpora/oculus-audio-pack/ogg/' + f, author='Oculus VR, LLC ("Oculus Audio Pack 01")',
                    license='CC BY 4.0')
    if rel.startswith('lav_ix/'):
        p = rel[len('lav_ix/'):]
        if p.startswith(('bb - ', 'BB_', 'Micro Pack')):
            a = 'Ben Burnes / Abstraction (pack "%s")' % p.split('/')[0]
        elif p.startswith(('100-CC0', '80-CC0')):
            a = 'rubberduck (OpenGameArt, "%s")' % p.split('/')[0]
        elif p.startswith('kenney'):
            a = 'Kenney (kenney.nl, "RPG Audio")'
        else:
            a = '?'
        return dict(repo='lavenderdotpet/CC0-Public-Domain-Sounds', commit=LAV_COMMIT, path=p, author=a,
                    license='CC0 1.0')
    if rel.startswith('oga_ix/oga-'):
        n, p = rel[len('oga_ix/oga-'):].split('/', 1)
        return dict(repo='zuujis-cc0/opengameart-sound-effect-' + n, commit=OGA_COMMITS[n], path=p,
                    author=OGA_AUTHORS.get(p.split('/')[0], '?') + ' via OpenGameArt', license='CC0 1.0')
    if rel == CREAK_OPEN:
        return dict(repo='zuujis-cc0/opengameart-sound-effect-8', commit=OGA_COMMITS['8'],
                    path='various-sound-effects/sounds_8/door_creak_open.wav',
                    author=OGA_AUTHORS['various-sound-effects'] + ' via OpenGameArt', license='CC0 1.0')
    if rel == HINGE_SPOOKY:
        return dict(repo='zuujis-cc0/opengameart-sound-effect-3', commit=OGA_COMMITS['3'],
                    path='creaky-door-hinge-spooky/creaky_door_hinge.wav',
                    author=OGA_AUTHORS['creaky-door-hinge-spooky'] + ' via OpenGameArt', license='CC0 1.0')
    raise ValueError('no metadata for ' + rel)


# ----------------------------------------------------------------- DSP
_cache = {}


def load(rel):
    if rel in _cache:
        return _cache[rel]
    p = os.path.join(DL, rel)
    try:
        x, sr = sf.read(p, always_2d=True, dtype='float64')
    except Exception:
        raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', p, '-f', 'wav', '-acodec', 'pcm_f32le', '-'],
                             capture_output=True, check=True).stdout
        x, sr = sf.read(io.BytesIO(raw), always_2d=True, dtype='float64')
    x = x.mean(1)
    if sr != SR:
        g = np.gcd(sr, SR)
        x = signal.resample_poly(x, SR // g, sr // g)
    x = x - np.mean(x[:min(len(x), 2048)]) * 0  # keep; DC handled by HP
    _cache[rel] = x
    return x


def bq_hp(x, f, order=2):
    sos = signal.butter(order, f, 'highpass', fs=SR, output='sos')
    return signal.sosfilt(sos, x)


def bq_lp(x, f, order=2):
    sos = signal.butter(order, min(f, SR / 2 - 100), 'lowpass', fs=SR, output='sos')
    return signal.sosfilt(sos, x)


def peq(x, f, gain_db, q=1.0):
    A = 10 ** (gain_db / 40); w = 2 * np.pi * f / SR; al = np.sin(w) / (2 * q)
    b = [1 + al * A, -2 * np.cos(w), 1 - al * A]; a = [1 + al / A, -2 * np.cos(w), 1 - al / A]
    return signal.lfilter(np.array(b) / a[0], np.array(a) / a[0], x)


def pitch(x, st):
    """varispeed (pitch+time), natural for foley variation"""
    if abs(st) < 1e-3:
        return x
    r = 2 ** (st / 12.0)
    n = int(round(len(x) / r))
    up, down = 1000, int(round(1000 * r))
    g = np.gcd(up, down)
    return signal.resample_poly(x, up // g, down // g)[:n]


def denoise(x, red_db=14.0):
    """gentle spectral gate: noise profile = 15th percentile of frame magnitudes"""
    f, t, Z = signal.stft(x, SR, nperseg=1024, noverlap=768)
    mag = np.abs(Z)
    prof = np.percentile(mag, 15, axis=1, keepdims=True)
    floor = 10 ** (-red_db / 20)
    g = np.clip((mag - 1.8 * prof) / (mag + 1e-12), floor, 1.0)
    g = signal.medfilt2d(g, (3, 5))
    _, y = signal.istft(Z * g, SR, nperseg=1024, noverlap=768)
    return y[:len(x)]


def fades(x, fi, fo):
    n = len(x)
    a = int(fi * SR); b = int(fo * SR)
    if a > 0:
        x[:a] *= np.sin(np.linspace(0, np.pi / 2, a)) ** 2
    if b > 0:
        b = min(b, n)
        x[n - b:] *= np.cos(np.linspace(0, np.pi / 2, b)) ** 2
    return x


def granular_whine(rel, t0, t1, dur, r0, r1, grain=0.05):
    """granular re-pitch of a REAL recorded tonal whine: rate r0->r1 over dur s"""
    src = load(rel)[int(t0 * SR):int(t1 * SR)]
    n = int(dur * SR); y = np.zeros(n + SR)
    hop = int(grain * SR / 4); gl = int(grain * SR); win = np.hanning(gl)
    pos = 0
    while pos < n:
        r = r0 + (r1 - r0) * (pos / n) ** 0.6
        need = int(gl * r) + 2
        st = RNG.integers(0, max(1, len(src) - need))
        seg = src[st:st + need]
        g = signal.resample(seg, gl) * win
        y[pos:pos + gl] += g
        pos += hop
    return y[:n] / 2.0


class Layer:
    def __init__(self, src, t0=0.0, t1=None, at=0.0, g=0.0, st=0.0, hp=None, lp=None, label=None,
                 fi=0.002, fo=0.015, dn=False, rev=False, mark=None, eq=None, arr=None):
        self.__dict__.update(locals()); del self.__dict__['self']

    def render(self):
        if self.arr is not None:
            x = self.arr.copy()
        else:
            x = load(self.src)
            a = int(self.t0 * SR); b = len(x) if self.t1 is None else int(self.t1 * SR)
            cut = b < len(load(self.src)) - int(0.01 * SR)
            x = x[a:b].copy()
            if cut and self.fo == 0.015:
                self.fo = max(0.015, min(0.15, 0.35 * len(x) / SR))   # truncated mid-sound: fade, don't chop
        if self.dn:
            x = denoise(x)
        if self.rev:
            x = x[::-1].copy()
        x = pitch(x, self.st)
        if self.hp:
            x = bq_hp(x, self.hp)
        if self.lp:
            x = bq_lp(x, self.lp)
        if self.eq:
            for (f, gdb, q) in self.eq:
                x = peq(x, f, gdb, q)
        fo = self.fo
        nz = np.where(np.abs(x) > 10 ** (-75 / 20))[0]
        if len(nz):
            x = x[:nz[-1] + 1]                 # drop trailing digital silence so the fade lands on sound
        if self.src and self.src.startswith((RD, RD1, RPG)):
            fo = max(fo, 0.4 * len(x) / SR)   # rubberduck files are hard-cut at the end
        x = fades(x, self.fi, fo)
        return x * 10 ** (self.g / 20)


def L(*a, **k):
    return Layer(*a, **k)


# ----------------------------------------------------------------- loudness
KB1 = ([1.53512485958697, -2.69169618940638, 1.19839281085285], [1, -1.69065929318241, 0.73248077421585])
KB2 = ([1.0, -2.0, 1.0], [1, -1.99004745483398, 0.99007225036621])


def mom_max(x):
    y = np.concatenate([np.zeros(int(0.2 * SR)), x, np.zeros(int(0.45 * SR))])
    y = signal.lfilter(*KB1, y); y = signal.lfilter(*KB2, y)
    w = int(0.4 * SR); h = int(0.1 * SR)
    c = np.concatenate([[0], np.cumsum(y * y)])
    ms = [(c[i + w] - c[i]) / w for i in range(0, len(y) - w, h)]
    return -0.691 + 10 * np.log10(max(ms) + 1e-20)


def true_peak(x):
    return 20 * np.log10(np.abs(signal.resample_poly(x, 4, 1)).max() + 1e-12)


def ffmpeg_measure(path):
    """decode OGG, pad, run ebur128 peak=true -> (M max, S max, TP)"""
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-f', 'wav', '-acodec', 'pcm_f32le', '-'],
                         capture_output=True, check=True).stdout
    x, sr = sf.read(io.BytesIO(raw), dtype='float64')
    pad = np.concatenate([np.zeros(int(0.2 * sr)), x, np.zeros(int(0.5 * sr))])
    tmp = '/tmp/_ix_meas.wav'; sf.write(tmp, pad, sr, subtype='FLOAT')
    r = subprocess.run(['ffmpeg', '-nostats', '-v', 'verbose', '-i', tmp, '-af', 'ebur128=peak=true:framelog=verbose', '-f', 'null', '-'],
                       capture_output=True, text=True).stderr
    M = [float(v) for v in re.findall(r'M:\s*(-?[\d.]+)', r)]
    S = [float(v) for v in re.findall(r'S:\s*(-?[\d.]+)', r)]
    tp = re.findall(r'True peak:\s*\n\s*Peak:\s*(-?[\d.]+|-inf)', r)
    return max(M), max(S), float(tp[-1]) if tp else float('nan'), len(x) / sr


# ----------------------------------------------------------------- build
def build(rec):
    rendered = []
    total = 0
    for ly in rec['layers']:
        x = ly.render()
        s = int(ly.at * SR)
        rendered.append((ly, s, x))
        total = max(total, s + len(x))
    y = np.zeros(total + 10)
    for ly, s, x in rendered:
        y[s:s + len(x)] += x
    y = bq_hp(y, rec.get('hp', 45), 2)
    # tight start / clean end
    pk = np.abs(y).max()
    above = np.where(np.abs(y) > pk * 10 ** (-42 / 20))[0]
    a = max(0, above[0] - int(0.003 * SR))
    hop = int(0.005 * SR)
    env = np.array([np.abs(y[i:i + hop]).max() for i in range(0, len(y), hop)])
    last = np.where(env > pk * 10 ** (-58 / 20))[0][-1]
    b = min(len(y), (last + 1) * hop + int(0.02 * SR))
    y = y[a:b]
    y = fades(y, 0.0015, min(0.04, len(y) / SR / 4))
    # sync points from labelled layers
    syncs = []
    for ly, s, x in rendered:
        if not ly.label:
            continue
        e = np.abs(x); lp = e.max() + 1e-12
        hop = int(0.002 * SR)
        en = np.array([e[i:i + hop].max() for i in range(0, len(e), hop)])
        on = np.where(en > lp * 10 ** (-15 / 20))[0]
        off = np.where(en > lp * 10 ** (-28 / 20))[0]
        t_on = (s + on[0] * hop - a) / SR
        t_off = (s + off[-1] * hop - a) / SR
        pk_t = (s + np.argmax(e) - a) / SR
        mark = ly.mark or ('hit' if t_off - t_on < 0.16 else 'span')
        if mark == 'span':
            on24 = np.where(en > lp * 10 ** (-24 / 20))[0]
            t_on = (s + on24[0] * hop - a) / SR
        if mark == 'hit':
            syncs.append((max(0, t_on), '%s %.2f' % (ly.label, max(0, t_on))))
        elif mark == 'peak':
            syncs.append((max(0, pk_t), '%s %.2f' % (ly.label, max(0, pk_t))))
        else:
            syncs.append((max(0, t_on), '%s %.2f-%.2f' % (ly.label, max(0, t_on), min(t_off, len(y) / SR))))
    syncs.sort()
    # gain to target loudness (momentary max), then TP ceiling by gain only
    m = mom_max(y)
    y = y * 10 ** ((rec['lufs'] - m) / 20)
    tp = true_peak(y)
    if tp > -1.6:
        y = y * 10 ** ((-1.6 - tp) / 20)
    return y, [t for _, t in syncs]


def encode(y, name):
    os.makedirs(OUT, exist_ok=True); os.makedirs(WAV, exist_ok=True)
    wav = os.path.join(WAV, name + '.wav')
    sf.write(wav, y.astype(np.float32), SR, subtype='FLOAT')
    ogg = os.path.join(OUT, name + '.ogg')
    for _ in range(4):
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-ac', '1', '-ar', str(SR), '-c:a', 'libvorbis',
                        '-q:a', '6', ogg], check=True)
        M, S, TP, dur = ffmpeg_measure(ogg)
        if TP <= -1.0:
            break
        y = y * 10 ** ((-1.25 - TP) / 20)
        sf.write(wav, y.astype(np.float32), SR, subtype='FLOAT')
    return M, S, TP, dur, y


# ----------------------------------------------------------------- recipes
R = []


def rec(name, action, lufs, layers, note=''):
    R.append(dict(name=name, action=action, lufs=lufs, layers=layers, note=note))


CL1, CL2, CL3, CL4 = [FO + 'CLOTHMvmt_ClothingMovement_OS_0%d.ogg' % i for i in (1, 2, 3, 4)]
GR1, GR2, GR3, GR4 = [FO + 'CLOTHMvmt_MovementWithGear_OS_0%d.ogg' % i for i in (1, 2, 3, 4)]

# ---------------- TABLET (rugged tablet: rubber bumpers + glass face)
rec('nb_ix_tablet_pickup_01', 'grab rugged tablet off desk: slide, grip, lift', -26, [
    L(CL2, 0, 0.45, at=0.0, g=-9, hp=120, label='reach rustle'),
    L(BBR + 'Pushing Plastic 3.wav', 0.04, 0.42, at=0.06, g=0, hp=150, lp=9000, label='desk slide'),
    L(BBR + 'Plastic Case 2.wav', 0.04, 0.34, at=0.30, g=-3, hp=200, label='grip/edge click'),
    L(CL1, 0.05, 0.7, at=0.36, g=-10, hp=150, label='lift rustle')])
rec('nb_ix_tablet_pickup_02', 'grab rugged tablet off desk: slide, grip, lift', -26, [
    L(BBR + 'Pushing Plastic 1.wav', 0.74, 1.18, at=0.0, g=0, hp=150, lp=9000, label='desk slide'),
    L(BBR + 'Plastic Thump 9.wav', 0, 0.24, at=0.26, g=-4, hp=180, label='grip contact'),
    L(CL3, 0.0, 0.8, at=0.28, g=-11, hp=150, label='lift rustle')])
rec('nb_ix_tablet_pickup_03', 'grab rugged tablet off desk: slide, grip, lift', -26, [
    L(KEN + 'cloth1.ogg', 0, 0.5, at=0.0, g=-10, hp=150, label='reach rustle'),
    L(BBR + 'Plastic Fidgeting 2.wav', 0.22, 0.62, at=0.08, g=0, hp=150, label='slide + grip'),
    L(BBR + 'Plastic Case 3.wav', 0, 0.24, at=0.40, g=-5, hp=200, label='bumper tick'),
    L(CL4, 0.05, 0.8, at=0.42, g=-12, hp=150, label='lift rustle')])
rec('nb_ix_tablet_putdown_01', 'set rugged tablet down on desk', -26, [
    L(CL2, 0, 0.35, at=0.0, g=-12, hp=150, label='lower rustle'),
    L(BBR + 'Plastic Thump 5.wav', 0.07, 0.47, at=0.16, g=0, hp=90, label='set-down impact', mark='hit'),
    L(OX + 'PLASImpt_PlasticObjOnMetalDrop_OS_01.ogg', 0.16, 0.7, at=0.16, g=-12, lp=6000, label=None)])
rec('nb_ix_tablet_putdown_02', 'set rugged tablet down on desk', -26, [
    L(BBR + 'Plastic Thump 2.wav', 0.09, 0.6, at=0.0, g=0, hp=90, label='set-down impact', mark='hit'),
    L(BBR + 'Pushing Plastic 2.wav', 0.04, 0.3, at=0.10, g=-10, hp=200, label='settle slide'),
    L(CL4, 0.1, 0.6, at=0.16, g=-14, hp=150, label='hand away rustle')])
for i, (src, t0, t1, st) in enumerate([(BBR + 'Plastic Thump 3.wav', 0, 0.19, 3),
                                        (BBR + 'Plastic Thump 10.wav', 0, 0.20, 2),
                                        (BBB + 'Softcover Tap 2.wav', 0, 0.23, 4),
                                        (BBR + 'Plastic Thump 9.wav', 0, 0.24, 5)], 1):
    rec('nb_ix_tablet_tap_%02d' % i, 'finger tap on tablet glass', -31, [
        L(src, t0, t1, at=0, g=0, st=st, hp=450, lp=8000, fo=0.05, label='fingertip contact', mark='hit')])
rec('nb_ix_tablet_handle_01', 'shift tablet in hands', -28, [
    L(BBR + 'Plastic Fidgeting 2.wav', 0.22, 1.12, at=0.0, g=0, hp=150, label='plastic shift'),
    L(CL1, 0, 0.7, at=0.1, g=-10, hp=150, label='sleeve rustle')])
rec('nb_ix_tablet_handle_02', 'shift tablet in hands', -28, [
    L(BBR + 'Plastic Fidgeting 3.wav', 0.42, 1.3, at=0.0, g=0, hp=150, label='plastic shift'),
    L(CL3, 0, 0.9, at=0.05, g=-11, hp=150, label='sleeve rustle')])

# ---------------- KEYS
KD1, KD2 = OX + 'OBJKey_KeyDrop_OS_01.ogg', OX + 'OBJKey_KeyDrop_OS_02.ogg'
rec('nb_ix_keys_pickup_01', 'grab key ring: jingle', -25, [
    L(CL2, 0, 0.4, at=0.0, g=-12, hp=150, label='reach rustle'),
    L(RD + 'keys_01.ogg', 0, 0.27, at=0.05, g=0, hp=300, fo=0.04, label='grab jingle'),
    L(KD1, 0.16, 0.9, at=0.24, g=-9, hp=400, fo=0.2, label='ring settle jingle')])
rec('nb_ix_keys_pickup_02', 'grab key ring: jingle', -25, [
    L(RPG + 'chain_01.ogg', 0, 0.45, at=0.0, g=-14, hp=600, label=None),
    L(RD + 'keys_03.ogg', 0, 0.45, at=0.02, g=0, hp=300, fo=0.06, label='grab jingle'),
    L(KD2, 0.36, 1.05, at=0.30, g=-9, hp=400, fo=0.2, label='ring settle jingle'),
    L(CL3, 0.1, 0.8, at=0.10, g=-14, hp=150, label='lift rustle')])
rec('nb_ix_keys_pickup_03', 'grab key ring: jingle', -25, [
    L(CL4, 0, 0.4, at=0.0, g=-12, hp=150, label='reach rustle'),
    L(RD + 'keys_02.ogg', 0, 0.46, at=0.06, g=-1, hp=300, fo=0.05, label='grab jingle'),
    L(RD + 'keys_04.ogg', 0, 0.38, at=0.24, g=-7, st=-1, hp=300, fo=0.05, label='second jingle')])
rec('nb_ix_key_insert_01', 'key slides into lock cylinder', -26, [
    L(OX + 'MECHLock_DoorUnlockKey_OS_02.ogg', 0.15, 0.62, at=0, hp=150, label='tip contact + pin rasp')])
rec('nb_ix_key_insert_02', 'key slides into lock cylinder', -26, [
    L(OX + 'MECHLock_DoorLockKey_OS_01.ogg', 0.0, 0.56, at=0, hp=150, label='tip contact + pin rasp')])
rec('nb_ix_key_turn_unlock_01', 'key turns, lock bolt retracts', -23, [
    L(OX + 'MECHLock_DoorUnlockKey_OS_02.ogg', 0.66, 0.92, at=0, hp=120, label='cam engage click', mark='hit'),
    L(OX + 'MECHLock_DoorUnlockKey_OS_02.ogg', 0.92, 2.05, at=0.26, hp=120, label='bolt clack', mark='peak'),
    L(BBT + 'Good Thunk.wav', 0, 0.6, at=0.66, g=-14, lp=700, label=None)])
rec('nb_ix_key_turn_unlock_02', 'key turns, lock bolt retracts', -23, [
    L(OX + 'MECHLock_DoorLockKey_OS_01.ogg', 0.56, 0.78, at=0, hp=120, label='cam engage click', mark='hit'),
    L(OX + 'MECHLock_DoorLockKey_OS_01.ogg', 0.78, 1.40, at=0.22, hp=120, label='bolt clack', mark='peak'),
    L(BBR + 'Metal Thunk 1.wav', 0, 0.5, at=0.29, g=-14, lp=900, label=None)])
JIG = DLS + 'LockedDoorHandleJiggle.wav'
rec('nb_ix_lock_rattle_locked_01', 'try a locked door: handle rattles, bolt knocks', -22, [
    L(OX + 'DOORHdwr_OfficeDoorKnob_OS_01.ogg', 0, 0.7, at=0, label='handle turn'),
    L(JIG, 0.03, 0.93, at=0.05, g=-1, hp=100, label='rattle against bolt'),
    L(OX + 'DOORHdwr_OfficeDoorLock_OS_01.ogg', 0.03, 0.41, at=0.52, g=-8, label='bolt knock', mark='hit')])
rec('nb_ix_lock_rattle_locked_02', 'try a locked door: handle rattles, bolt knocks', -22, [
    L(OX + 'DOORHdwr_FrontDoorKnob_OS_01.ogg', 0, 0.84, at=0, label='handle turn'),
    L(JIG, 0.03, 0.93, at=0.02, g=-3, st=-2, hp=100, label='rattle against bolt'),
    L(JIG, 0.03, 0.70, at=0.72, g=-5, st=-1, hp=100, label='second try rattle'),
    L(OX + 'DOORHdwr_GlassDoorLock_OS_01.ogg', 0.04, 0.46, at=1.0, g=-9, label='bolt knock', mark='hit')])

# ---------------- FUSES
rec('nb_ix_fuse_pickup_01', 'pick up small ceramic cartridge fuse', -27, [
    L(KEN + 'cloth2.ogg', 0, 0.42, at=0, g=-8, hp=150, label='reach rustle'),
    L(OX + 'CERMImpt_CeramicSmallImpact_OS_01.ogg', 0.26, 0.62, at=0.12, g=0, st=5, hp=700, label='ceramic tick', mark='hit'),
    L(BBT + 'Shake Nail Box 3.wav', 0, 0.3, at=0.15, g=-10, hp=1200, label='end-cap rattle')])
rec('nb_ix_fuse_pickup_02', 'pick up small glass/ceramic fuse', -27, [
    L(CL4, 0, 0.45, at=0, g=-10, hp=150, label='reach rustle'),
    L(BBR + 'Rattle 1.wav', 0, 0.34, at=0.10, g=-2, hp=900, label='fuse rattle in fingers')])
rec('nb_ix_fuse_pickup_03', 'pick up Soviet porcelain plug fuse', -27, [
    L(CL1, 0, 0.5, at=0, g=-11, hp=150, label='reach rustle'),
    L(BBR + 'Ceramic Bowl 2.wav', 0.2, 0.55, at=0.12, g=0, st=9, hp=600, label='porcelain knock', mark='hit'),
    L(KEN + 'metalClick.ogg', 0.05, 0.45, at=0.16, g=-12, hp=800, label='brass contact tick')])
rec('nb_ix_fuse_insert_01', 'push cartridge fuse into holder: friction, clip snap', -25, [
    L(MKK + 'Small Knife - Scrape 1.wav', 0.10, 0.34, at=0, g=-9, hp=700, lp=7000, label='metal cap slide'),
    L(KEN + 'metalLatch.ogg', 0, 0.26, at=0.17, g=-3, hp=200, label='clip snap', mark='hit'),
    L(BBR + 'Plastic Thump 9.wav', 0, 0.24, at=0.17, g=-8, lp=2500, label=None)])
rec('nb_ix_fuse_insert_02', 'push cartridge fuse into holder: friction, clip snap', -25, [
    L(MKK + 'Small Knife - Unsheath 1.wav', 0.0, 0.26, at=0, g=-11, hp=700, label='metal cap slide'),
    L(MPC + 'Lid Snap.wav', 0, 0.28, at=0.20, g=-2, hp=150, label='clip snap', mark='hit'),
    L(BBS + 'Click Button 2.wav', 0.10, 0.45, at=0.18, g=-9, hp=300, label=None)])
rec('nb_ix_fuse_insert_03', 'screw Soviet plug fuse into socket: thread rasp, seat', -25, [
    L(BBS + 'Pipe Wrench 1.wav', 0.0, 0.57, at=0, g=-8, hp=900, lp=9000, label='thread rasp'),
    L(BBS + 'Spring Loaded Plastic 4.wav', 0, 0.23, at=0.50, g=-3, hp=200, label='seated click', mark='hit'),
    L(OX + 'CERMImpt_CeramicSmallImpact_OS_01.ogg', 0.26, 0.5, at=0.50, g=-12, st=3, hp=500, label=None)])
rec('nb_ix_fuse_remove_01', 'pull fuse out of clips', -26, [
    L(KEN + 'metalClick.ogg', 0.05, 0.45, at=0, g=0, hp=300, label='clip release click', mark='hit'),
    L(MKK + 'Small Knife - Scrape 3.wav', 0.10, 0.36, at=0.07, g=-12, hp=800, label='slide out')])
rec('nb_ix_fuse_remove_02', 'pull fuse out of clips', -26, [
    L(BBS + 'Spring Loaded Plastic 2.wav', 0.06, 0.40, at=0, g=0, hp=250, label='clip release click', mark='hit'),
    L(MKK + 'Small Knife - Unsheath 2.wav', 0.30, 0.70, at=0.10, g=-10, hp=800, label='slide out')])
LV = O + 'MECHLvr_LeverPull_OS_0%d.ogg'
rec('nb_ix_breaker_lever_01', 'heavy knife-switch / breaker lever throw: spring, thunk', -20, [
    L(LV % 4, 0, 0.9, at=0, g=0, hp=60, label='lever travel'),
    L(CB + 'switch on.wav', 0.45, 0.93, at=0.52, g=-2, hp=60, label='contact thunk', mark='hit'),
    L(RD + 'metal_spring_01.ogg', 0, 0.59, at=0.53, g=-13, hp=500, label='spring ring'),
    L(BBT + 'Good Thunk.wav', 0, 0.66, at=0.53, g=-6, lp=600, label=None)])
rec('nb_ix_breaker_lever_02', 'heavy knife-switch / breaker lever throw: spring, thunk', -20, [
    L(LV % 2, 0, 1.14, at=0, g=0, hp=60, label='lever travel'),
    L(CB + 'switch off.wav', 0.42, 0.88, at=0.735, g=-2, hp=60, label='contact thunk', mark='hit'),
    L(RD + 'metal_spring_02.ogg', 0.15, 0.47, at=0.62, g=-12, hp=500, label='spring stretch'),
    L(BBT + 'Big Thump.wav', 0.44, 1.29, at=0.74, g=-8, lp=500, label=None)])
rec('nb_ix_fusebox_open_01', 'open sheet-metal fuse box door (latch, hinge)', -21, [
    L(O + 'METLHndl_ElectricBoxOpen_OS_01.ogg', 0, 1.16, at=0, g=0, hp=60, label='latch + door swing'),
    L(BBT + 'Metal Hinge 2.wav', 0.04, 0.6, at=0.30, g=-12, hp=400, label='hinge squeak')])
rec('nb_ix_fusebox_close_01', 'close sheet-metal fuse box door (slam, latch)', -21, [
    L(BBT + 'Metal Hinge 2.wav', 1.46, 2.05, at=0.0, g=-13, hp=400, label='hinge squeak'),
    L(RD + 'metal_close_01.ogg', 0.03, 0.64, at=0.26, g=0, hp=60, label='door slam', mark='hit'),
    L(BBR + 'Metal Lid 1.wav', 0.30, 1.1, at=0.27, g=-9, hp=100, label=None),
    L(KEN + 'metalLatch.ogg', 0, 0.26, at=0.36, g=-9, hp=300, label='latch click', mark='hit')])

# ---------------- LAPTOP (chiclet keys: Cherry KC1000 membrane takes, sped up/brightened)
UK = [UNI + 'Single Keys/keypress-0%02d.wav' % i for i in range(1, 33)]
key_pick = [4, 1, 6, 15, 18, 20, 29, 30, 10, 3, 12, 25]
for i, k in enumerate(key_pick, 1):
    st = [2.0, 2.5, 1.5, 3.0, 2.2, 1.8, 2.8, 2.0, 1.6, 2.4, 3.2, 1.9][i - 1]
    rec('nb_ix_laptop_key_%02d' % i, 'single chiclet laptop key press', -31, [
        L(UK[k - 1], 0, 0.20, at=0, g=0, st=st, hp=280, lp=11000, eq=[(180, -3, 0.8)], fo=0.06,
          label='key bottom-out', mark='hit')])
for i, (k, k2) in enumerate([(5, 13), (22, 9), (17, 27)], 1):
    rec('nb_ix_laptop_space_%02d' % i, 'laptop space bar press (wider key, stabiliser)', -29, [
        L(UK[k - 1], 0, 0.22, at=0, g=0, st=0.0, hp=180, lp=8000, fo=0.06, label='bar bottom-out', mark='hit'),
        L(UK[k2 - 1], 0, 0.18, at=0.012, g=-10, st=-2, hp=600, lp=6000, fo=0.05, label=None)])
for i, (k, bb) in enumerate([(2, 'Keyboard - Key 1.wav'), (19, 'Keyboard - Key 2.wav'), (24, 'Keyboard - Key 4.wav')], 1):
    rec('nb_ix_laptop_enter_%02d' % i, 'laptop enter key (firmer press)', -28, [
        L(UK[k - 1], 0, 0.22, at=0, g=0, st=1.0, hp=220, lp=10000, fo=0.06, label='key bottom-out', mark='hit'),
        L(BBK + bb, 0.04, 0.3, at=0.0, g=-11, st=2, hp=500, lp=7000, fo=0.06, label=None)])
for i, (f, t0, t1) in enumerate([('001', 0.20, 1.85), ('003', 0.0, 1.45), ('005', 0.05, 1.75), ('007', 0.12, 1.42)], 1):
    rec('nb_ix_laptop_typing_burst_%02d' % i, 'short burst of laptop typing', -28, [
        L(UNI + 'Human Typing/human_vel-%s.wav' % f, t0, t1, at=0, g=0, st=2.0, hp=260, lp=11000,
          eq=[(180, -3, 0.8)], fi=0.003, fo=0.08, label='typing')])
rec('nb_ix_laptop_lid_open_01', 'open laptop lid: release, hinge friction, settle', -29, [
    L(BBR + 'Plastic Case 2.wav', 0.04, 0.34, at=0, g=0, hp=200, label='lid release tick', mark='hit'),
    L(MPC + 'Open Close 3.wav', 0.0, 0.22, at=0.07, g=-5, hp=300, fi=0.03, fo=0.06, label='hinge friction'),
    L(BBR + 'Plastic Case 3.wav', 0, 0.24, at=0.40, g=-9, hp=250, label='hinge stop tick', mark='hit'),
    L(CL2, 0, 0.4, at=0.0, g=-16, hp=200, label=None)])
rec('nb_ix_laptop_lid_close_01', 'close laptop lid: hinge, soft clap', -26, [
    L(MPC + 'Open Close 3.wav', 0.0, 0.2, at=0.0, g=-9, hp=300, fi=0.02, fo=0.05, label='hinge friction'),
    L(MPC + 'Open Close 3.wav', 0.745, 1.25, at=0.20, g=0, hp=120, lp=6000, label='lid clap', mark='hit'),
    L(BBR + 'Plastic Thump 5.wav', 0.07, 0.47, at=0.20, g=-9, lp=2500, label=None)])
MC = OW + 'Technology/mouse-clicks-scrolls.wav'
for i, (t0, t1) in enumerate([(0.56, 0.72), (2.48, 2.62), (2.75, 2.92)], 1):
    rec('nb_ix_trackpad_click_%02d' % i, 'trackpad physical click (press + release)', -31, [
        L(MC, t0, t1, at=0, g=0, st=-2, hp=250, lp=5500, fo=0.04, label='press click', mark='hit')])

# ---------------- ROBOT ASSEMBLY
rec('nb_ix_robot_arm_pickup_01', 'lift heavy robot arm: metal contact, cables jiggle, effort cloth', -23, [
    L(RD + 'tools_07.ogg', 0, 0.39, at=0, g=-4, lp=4000, label='grab contact', mark='hit'),
    L(GR1, 0, 0.89, at=0.04, g=-5, hp=100, label='body/gear movement'),
    L(BBR + 'Metal Rattling 1.wav', 1.05, 1.85, at=0.12, g=-3, hp=150, label='metal joints rattle'),
    L(BBS + 'Cable Coiler 1.wav', 0.08, 0.82, at=0.16, g=-7, hp=300, label='cables jiggle')])
rec('nb_ix_robot_arm_pickup_02', 'lift heavy robot arm: metal contact, cables jiggle, effort cloth', -23, [
    L(RD + 'tools_01.ogg', 0, 0.59, at=0, g=-4, lp=4000, label='grab contact', mark='hit'),
    L(GR3, 0, 0.97, at=0.03, g=-5, hp=100, label='body/gear movement'),
    L(BBR + 'Metal Rattling 2.wav', 0.2, 1.2, at=0.10, g=-4, hp=150, label='metal joints rattle'),
    L(BBS + 'Cable Coiler 3.wav', 0.06, 1.0, at=0.20, g=-8, hp=300, label='cables jiggle')])
HS = O + 'METLImpt_MetalHitSurface_OS_0%d.ogg'
rec('nb_ix_robot_arm_mount_01', 'seat robot arm into shoulder socket: slide, clank, lock click', -21, [
    L(MKK + 'Big Knife - Scrape 4.wav', 0.15, 0.62, at=0, g=-6, st=-4, lp=6000, hp=150, label='socket slide'),
    L(HS % 2, 0, None, at=0.40, g=-2, hp=60, label='seat clank', mark='hit'),
    L(BBT + 'Good Thunk.wav', 0, 0.66, at=0.40, g=-9, lp=500, label=None),
    L(CLIP1, 0.0, 0.25, at=0.62, g=-4, hp=200, label='lock click', mark='peak')])
rec('nb_ix_robot_arm_mount_02', 'seat robot arm into shoulder socket: slide, clank, lock click', -21, [
    L(MKK + 'Unpleasant Scraping 1.wav', 0.1, 0.5, at=0, g=-7, st=-5, lp=5000, hp=150, label='socket slide'),
    L(RD + 'metal_hit_03.ogg', 0, 0.4, at=0.36, g=-2, hp=60, label='seat clank', mark='hit'),
    L(BBR + 'Metal Thunk 3.wav', 0, 0.72, at=0.36, g=-8, lp=900, label=None),
    L(KEN + 'metalLatch.ogg', 0, 0.26, at=0.58, g=-6, hp=200, label='lock click', mark='hit')])
rec('nb_ix_robot_arm_mount_03', 'seat robot arm (misaligned knock, slide, lock)', -21, [
    L(RD + 'metal_hit_05.ogg', 0, 0.33, at=0, g=-8, hp=100, label='misaligned knock', mark='hit'),
    L(MKK + 'Big Knife - Scrape 7.wav', 0.3, 0.75, at=0.20, g=-7, st=-4, lp=6000, hp=150, label='socket slide'),
    L(HS % 4, 0, None, at=0.58, g=-2, hp=60, label='seat clank', mark='hit'),
    L(CLIP2, 0.0, 0.25, at=0.80, g=-4, hp=200, label='lock click', mark='peak')])
rec('nb_ix_bolt_ratchet_01', 'ratchet tightening a bolt', -24, [
    L(BBS + 'Ratchet Harsh 1.wav', 0.0, 1.8, at=0, g=0, hp=150, lp=12000, label='ratchet strokes')])
rec('nb_ix_bolt_ratchet_02', 'ratchet tightening a bolt (muted, close)', -24, [
    L(BBS + 'Ratchet Muted 3.wav', 0.0, 1.42, at=0, g=0, hp=150, label='ratchet strokes')])
rec('nb_ix_bolt_ratchet_03', 'ratchet tightening, final seat', -24, [
    L(BBS + 'Ratchet Harsh 2.wav', 0.1, 1.95, at=0, g=0, hp=150, lp=12000, label='ratchet strokes'),
    L(RD + 'tools_10.ogg', 0, 0.57, at=1.86, g=-9, lp=5000, label='bolt seats', mark='hit')])
rec('nb_ix_connector_plug_01', 'multi-pin connector plugged in: pin scrape, latch click', -25, [
    L(MKK + 'Small Knife - Scrape 6.wav', 0.08, 0.26, at=0, g=-14, hp=1500, label='pins scrape'),
    L(BBS + 'Click Button 1.wav', 0.12, 0.35, at=0.14, g=0, hp=250, label='latch click', mark='hit'),
    L(BBR + 'Plastic Case 3.wav', 0, 0.24, at=0.14, g=-7, hp=150, label=None)])
rec('nb_ix_connector_plug_02', 'multi-pin connector plugged in: friction, latch click', -25, [
    L(OW + 'Technology/plugpull.wav', 0.0, 0.2, at=0, g=-12, hp=600, rev=True, fi=0.04, label='friction push'),
    L(BBS + 'Spring Loaded Plastic 4.wav', 0, 0.23, at=0.19, g=0, hp=250, label='latch click', mark='hit'),
    L(BBS + 'Click Button 3.wav', 0.12, 0.35, at=0.18, g=-9, hp=300, label=None)])
rec('nb_ix_connector_plug_03', 'round metal connector: push, locking-ring click', -25, [
    L(MKK + 'Small Knife - Scrape 5.wav', 0.08, 0.3, at=0, g=-13, hp=1500, label='pins scrape'),
    L(KEN + 'metalClick.ogg', 0.05, 0.45, at=0.16, g=0, hp=250, label='locking ring click', mark='hit'),
    L(BBS + 'Click Button 4.wav', 0.12, 0.36, at=0.17, g=-8, hp=300, label=None)])
SV1, SV2 = O + 'MOTRSrvo_Servo_OS_01.ogg', O + 'MOTRSrvo_Servo_OS_02.ogg'
rec('nb_ix_robot_eye_mount_01', 'optical module clicks into socket + tiny servo focus whirr', -27, [
    L(BBS + 'Click Button 2.wav', 0.12, 0.45, at=0, g=0, hp=300, label='module click', mark='hit'),
    L(SV1, 0.62, 0.98, at=0.14, g=-16, st=7, hp=1500, fi=0.03, fo=0.08, label='focus whirr'),
    L(SV1, 1.60, 1.78, at=0.40, g=-19, st=9, hp=1800, fi=0.02, fo=0.06, label='focus settle whirr')])
rec('nb_ix_robot_eye_mount_02', 'optical module clicks into socket + tiny servo focus whirr', -27, [
    L(BBK + 'Model D - Switch 6.wav', 0.12, 0.42, at=0, g=0, st=3, hp=300, label='module click', mark='hit'),
    L(SV2, 1.0, 1.42, at=0.14, g=-16, st=6, hp=1500, fi=0.03, fo=0.1, label='focus whirr')])
rec('nb_ix_robot_eye_mount_03', 'optical module clicks into socket + tiny servo focus whirr', -27, [
    L(BBB + 'Pen Cap Clicks 1.wav', 0.0, 0.3, at=0, g=-5, hp=300, label='module click', mark='hit'),
    L(KEN + 'metalClick.ogg', 0.05, 0.3, at=0.0, g=-10, hp=1000, label=None),
    L(SV1, 2.0, 2.3, at=0.16, g=-16, st=8, hp=1500, fi=0.02, fo=0.07, label='focus whirr'),
    L(SV2, 2.5, 2.7, at=0.40, g=-19, st=10, hp=1800, fi=0.02, fo=0.06, label='focus settle whirr')])
rec('nb_ix_robot_part_putdown_01', 'set metal robot part on workbench', -23, [
    L(O + 'METLImpt_MetalObjDrop_OS_01.ogg', 0.17, 0.73, at=0.04, g=0, hp=70, label='bench impact', mark='hit'),
    L(BBR + 'Metal Thunk 1.wav', 0, 0.6, at=0.04, g=-6, lp=1500, label=None),
    L(CL2, 0.0, 0.3, at=0.0, g=-14, hp=150, label='lower rustle')])
rec('nb_ix_robot_part_putdown_02', 'set metal robot part on workbench, cables settle', -23, [
    L(O + 'METLImpt_MetalObjDrop_OS_03.ogg', 0.15, 0.9, at=0.0, g=0, hp=70, label='bench impact', mark='hit'),
    L(BBR + 'Metal Thunk 3.wav', 0, 0.6, at=0.0, g=-7, lp=1500, label=None),
    L(BBS + 'Cable Coiler 5.wav', 0.06, 0.6, at=0.08, g=-12, hp=400, label='cables settle')])

# ---------------- DOORS & GATES
rec('nb_ix_door_handle_01', 'press/turn door handle (latch retracts)', -23, [
    L(OX + 'DOORHdwr_OfficeDoorKnob_OS_01.ogg', 0, 0.70, at=0, label='handle turn + latch')])
rec('nb_ix_door_handle_02', 'press/turn door handle (latch retracts)', -23, [
    L(OX + 'DOORHdwr_FrontDoorKnob_OS_01.ogg', 0, 0.84, at=0, label='handle turn + latch')])
rec('nb_ix_door_handle_03', 'press/turn door handle (latch retracts)', -23, [
    L(OX + 'DOORHdwr_GlassDoorKnob_OS_01.ogg', 0, 0.60, at=0, label='handle turn + latch')])
rec('nb_ix_door_open_creak_01', 'wooden door unlatches and swings open, long creak', -21, [
    L(OX + 'DOORWood_FrontDoorOpen_OS_01.ogg', 0, 0.59, at=0, g=0, hp=60, label='unlatch + swing start'),
    L(O + 'WOODFric_CreaksCreepy_OS_01.ogg', 0.02, 1.7, at=0.22, g=-5, hp=120, fi=0.06, fo=0.45, label='hinge creak')])
rec('nb_ix_door_open_creak_02', 'wooden door unlatches and swings open, creak', -21, [
    L(OX + 'DOORHdwr_OfficeDoorLock_OS_01.ogg', 0, 0.41, at=0, g=-3, label='latch release', mark='hit'),
    L(CREAK_OPEN, 0.1, 0.9, at=0.10, g=0, hp=100, fo=0.25, label='hinge creak'),
    L(KEN + 'creak2.ogg', 0, 0.83, at=0.62, g=-9, st=-3, hp=150, fo=0.2, label='second creak')])
rec('nb_ix_door_close_01', 'wooden door shuts, latch catches', -19, [
    L(OX + 'DOORWood_FrontDoorClose_OS_01.ogg', 0, 0.55, at=0, g=0, hp=50, label='door slam', mark='hit'),
    L(BBT + 'Good Thunk.wav', 0, 0.66, at=0.0, g=-4, lp=350, label=None),
    L(OX + 'DOORHdwr_OfficeDoorLock_OS_01.ogg', 0.03, 0.41, at=0.10, g=-12, label='latch catch', mark='hit')])
rec('nb_ix_door_close_02', 'wooden door swings shut (short creak, thump)', -19, [
    L(KEN + 'creak3.ogg', 0, 0.34, at=0, g=-10, st=-3, hp=150, label='hinge creak'),
    L(OX + 'DOORWood_OfficeDoorClose_OS_01.ogg', 0.18, 0.71, at=0.20, g=0, hp=50, label='door slam', mark='hit'),
    L(BBT + 'Good Thunk.wav', 0, 0.66, at=0.24, g=-10, lp=350, label=None)])
MH1, MH2 = BBT + 'Metal Hinge 1.wav', BBT + 'Metal Hinge 2.wav'
rec('nb_ix_metal_door_open_01', 'heavy steel door: latch, groaning hinge, swing', -19, [
    L(KEN + 'metalLatch.ogg', 0, 0.26, at=0, g=-6, hp=200, label='latch', mark='hit'),
    L(O + 'DOORMetl_HatchOpen_OS_01.ogg', 0, 1.6, at=0.04, g=0, hp=50, label='steel door swing'),
    L(MH1, 1.65, 2.75, at=0.30, g=-8, st=-4, hp=150, fi=0.05, fo=0.3, label='hinge groan')])
rec('nb_ix_metal_door_open_02', 'heavy steel door: latch, hinge squeal, swing', -19, [
    L(RD + 'metal_open_01.ogg', 0.03, 1.15, at=0, g=0, hp=50, label='latch + swing start', mark='hit'),
    L(MH2, 0.04, 0.62, at=0.16, g=-6, st=-4, hp=150, fo=0.15, label='hinge squeal'),
    L(BBT + 'Big Thump.wav', 0.44, 1.29, at=0.0, g=-12, lp=300, label=None)])
rec('nb_ix_metal_door_close_01', 'heavy steel door slams shut, latch', -18, [
    L(O + 'DOORMetl_HatchClose_OS_01.ogg', 0, 2.2, at=0, g=0, hp=45, label='steel slam', mark='peak'),
    L(BBT + 'Big Thump.wav', 0.44, 1.29, at=0.06, g=-7, lp=300, label=None),
    L(KEN + 'metalLatch.ogg', 0, 0.26, at=0.17, g=-12, hp=300, label='latch catch', mark='hit')])
rec('nb_ix_metal_door_close_02', 'heavy steel door: hinge squeal, slam', -18, [
    L(MH2, 0.04, 0.42, at=0, g=-11, st=-4, hp=150, label='hinge squeal'),
    L(RD + 'metal_slam_01.ogg', 0.02, 0.57, at=0.30, g=0, hp=45, label='steel slam', mark='hit'),
    L(RD + 'metal_close_01.ogg', 0.03, 0.64, at=0.32, g=-7, st=-3, hp=60, label=None),
    L(BBT + 'Big Thump.wav', 0.44, 1.29, at=0.30, g=-6, lp=300, label=None)])
rec('nb_ix_gate_chain_unlock_01', 'unlock padlock, pull chain off gate bars, chain drops', -21, [
    L(RD + 'lock_open_01.ogg', 0.03, 0.74, at=0, g=0, hp=150, label='padlock key turn + shackle pop'),
    L(O + 'CHAINMvmt_ChainsCreepy_OS_02.ogg', 0.20, 1.55, at=0.62, g=-3, hp=120, fi=0.05, fo=0.2, label='chain pulled through bars'),
    L(RPG + 'chain_03.ogg', 0, 0.93, at=1.88, g=-2, hp=100, label='chain drops', mark='hit'),
    L(RD + 'metal_hit_03.ogg', 0, 0.4, at=2.02, g=-11, st=2, hp=300, label='padlock knocks bar', mark='hit')])
rec('nb_ix_gate_open_01', 'big iron gate swings open: long hinge squeal, stop clank', -19, [
    L(RD + 'metal_hit_04.ogg', 0, 0.37, at=0, g=-7, hp=80, st=-3, label='gate unlatch clank', mark='hit'),
    L(MH1, 1.60, 3.90, at=0.10, g=0, st=-2, hp=150, fi=0.08, fo=0.4, label='hinge squeal'),
    L(O + 'METLFric_ScratchCreepy_OS_01.ogg', 0.10, 2.3, at=0.15, g=-9, lp=4000, hp=80, fi=0.1, fo=0.4, label='frame groan'),
    L(RD + 'metal_sheet_06.ogg', 0, 0.62, at=2.30, g=-5, st=-4, hp=80, label='stop clank', mark='hit')])
rec('nb_ix_gate_open_02', 'big iron gate swings open: low hinge squeal, rattle, stop', -19, [
    L(RPG + 'chain_02.ogg', 0, 0.49, at=0, g=-8, st=-3, hp=150, label='gate rattle', mark='hit'),
    L(HINGE_SPOOKY, 0.28, 3.2, at=0.08, g=0, st=-5, hp=120, fi=0.03, fo=0.4, label='hinge squeal'),
    L(MH2, 1.46, 2.05, at=1.2, g=-9, st=-3, hp=200, label='second squeak'),
    L(RD + 'metal_hit_01.ogg', 0, 0.27, at=3.30, g=-5, st=-5, hp=80, label='stop clank', mark='hit')])
rec('nb_ix_shutter_roll_up_01', 'rolling steel shutter / loading-dock door hauled up', -19, [
    L(KEN + 'metalLatch.ogg', 0, 0.26, at=0, g=-4, st=-3, hp=150, label='bottom latch', mark='hit'),
    L(O + 'DOORMetl_GarageDoorOpen_OS_01.ogg', 0.0, 5.4, at=0.10, g=0, hp=45, fi=0.04, fo=0.9, label='shutter rolls up'),
    L(WINCH, 0.15, 1.8, at=0.4, g=-12, hp=200, fo=0.4, label='chain hoist rattle'),
    L(RD + 'metal_hit_02.ogg', 0, 0.43, at=5.25, g=-6, st=-4, hp=60, label='top stop clank', mark='hit'),
    L(BBT + 'Big Thump.wav', 0.44, 1.29, at=5.25, g=-9, lp=300, label=None)])
rec('nb_ix_crowbar_pry_01', 'crowbar levers a door: bar bite, strain creak, metal pop', -19, [
    L(RD + 'tools_04.ogg', 0, 0.81, at=0, g=-5, hp=150, label='bar bites into gap', mark='hit'),
    L(O + 'WOODFric_CreaksCreepy_OS_02.ogg', 0.0, 1.25, at=0.18, g=-6, hp=100, fi=0.15, fo=0.05, label='strain creak'),
    L(O + 'METLFric_ScratchCreepy_OS_02.ogg', 0.2, 1.2, at=0.40, g=-13, hp=200, fi=0.2, fo=0.05, label='metal stress'),
    L(RD + 'wood_breaking_02.ogg', 0, 0.57, at=1.40, g=0, hp=60, label='pop / give', mark='hit'),
    L(RD + 'metal_hit_03.ogg', 0, 0.4, at=1.42, g=-7, st=-3, hp=80, label=None),
    L(BBT + 'Big Thump.wav', 0.44, 1.29, at=1.40, g=-9, lp=300, label=None)])
rec('nb_ix_crowbar_pry_02', 'crowbar levers a door: bar bite, rising strain, crack and clank', -19, [
    L(RD + 'tools_09.ogg', 0.1, 0.59, at=0, g=-5, hp=150, label='bar bites into gap', mark='hit'),
    L(O + 'WOODFric_CreaksCreepy_OS_01.ogg', 2.2, 3.15, at=0.20, g=-6, hp=100, fi=0.15, fo=0.03, label='rising strain creak'),
    L(O + 'METLFric_ScratchCreepy_OS_01.ogg', 0.2, 1.1, at=0.30, g=-13, hp=200, fi=0.2, fo=0.05, label='metal stress'),
    L(RD + 'wood_cracking_03.ogg', 0, 0.31, at=1.08, g=-2, hp=60, label='crack', mark='hit'),
    L(RD + 'wood_breaking_01.ogg', 0, 0.56, at=1.16, g=-3, hp=60, label='pop / give', mark='hit'),
    L(RD + 'metal_sheet_06.ogg', 0, 0.62, at=1.20, g=-8, st=-3, hp=80, label='metal clank', mark='hit')])

# ---------------- MISC
rec('nb_ix_paper_pickup_01', 'pick up a note / sheet of paper', -29, [
    L(OW + 'Paper/pageturn1.wav', 0.0, 0.59, at=0.0, g=0, hp=200, label='paper lift rustle'),
    L(CL2, 0, 0.35, at=0.0, g=-14, hp=150, label=None)])
rec('nb_ix_paper_pickup_02', 'pick up a note / sheet of paper', -29, [
    L(BBB + 'Page Turn 3.wav', 0.68, 1.5, at=0, g=0, hp=200, dn=True, label='paper lift rustle')])
rec('nb_ix_paper_pickup_03', 'pick up a note / sheet of paper (floppy)', -29, [
    L(MPC + 'Floppy Paper.wav', 0.04, 0.72, at=0, g=0, hp=200, dn=True, label='paper lift + flex')])
rec('nb_ix_paper_putdown_01', 'lay paper down on desk', -30, [
    L(MPC + 'Paper Flutter 3.wav', 0.15, 0.75, at=0, g=0, hp=200, dn=True, label='paper flutter'),
    L(BBB + 'Softcover Tap 1.wav', 0, 0.4, at=0.30, g=-12, lp=3000, label='paper settles', mark='hit')])
rec('nb_ix_drawer_open_01', 'pull wooden desk drawer open', -24, [
    L(OX + 'DRWRWood_DrawerOpen_OS_01.ogg', 0, 1.86, at=0, g=0, hp=60, label='drawer slide out')])
rec('nb_ix_drawer_open_02', 'pull metal cabinet drawer open (rattling contents)', -24, [
    L(BBT + 'Drawer Move.wav', 0.35, 1.30, at=0, g=0, hp=80, dn=True, fo=0.12, label='metal drawer slide')])
rec('nb_ix_drawer_close_01', 'push wooden drawer shut', -24, [
    L(OX + 'DRWRWood_DrawerClose_OS_01.ogg', 0, 1.71, at=0, g=0, hp=60, label='slide in + shut knock')])
rec('nb_ix_drawer_close_02', 'push metal drawer shut', -24, [
    L(BBT + 'Close Drawer 1.wav', 0.85, 1.205, at=0, g=0, hp=60, dn=True, fi=0.04, fo=0.004, label='slide in'),
    L(BBT + 'Close Drawer 1.wav', 1.20, 2.1, at=0.35, g=0, hp=60, dn=True, fi=0.004, fo=0.2, label='shut clank', mark='hit')])
FL1, FL2 = BBT + 'Flashlight Clicky 1.wav', BBT + 'Flashlight Clicky 2.wav'
rec('nb_ix_flashlight_on_01', 'metal flashlight tail switch click ON (press+release)', -27, [
    L(FL1, 0.69, 1.02, at=0, g=0, hp=300, dn=True, fo=0.05, label='switch press', mark='hit'),
    L(KEN + 'metalClick.ogg', 0.06, 0.3, at=0.03, g=-15, hp=1500, label=None)])
rec('nb_ix_flashlight_on_02', 'metal flashlight tail switch click ON (press+release)', -27, [
    L(FL2, 0.64, 0.97, at=0, g=0, hp=300, dn=True, fo=0.05, label='switch press', mark='hit'),
    L(KEN + 'metalClick.ogg', 0.06, 0.3, at=0.03, g=-15, st=-2, hp=1500, label=None)])
rec('nb_ix_flashlight_off_01', 'metal flashlight switch click OFF', -27, [
    L(FL1, 0.10, 0.42, at=0, g=0, hp=300, dn=True, fo=0.05, label='switch click', mark='hit'),
    L(KEN + 'metalClick.ogg', 0.06, 0.3, at=0.0, g=-16, st=1, hp=1500, label=None)])
rec('nb_ix_flashlight_off_02', 'metal flashlight switch click OFF', -27, [
    L(FL2, 0.10, 0.42, at=0, g=0, hp=300, dn=True, fo=0.05, label='switch click', mark='hit'),
    L(KEN + 'metalClick.ogg', 0.06, 0.3, at=0.0, g=-16, st=-1, hp=1500, label=None)])
WH = granular_whine(CAM, 0.53, 0.84, 2.4, 0.55, 1.22)
rec('nb_ix_cam_flash_charge_01', 'old camera flash charging whine (rising), ready tick', -30, [
    L(BBK + 'Button - Push 3.wav', 0.06, 0.25, at=0, g=-2, hp=300, label='power switch click', mark='hit'),
    L(None, arr=WH, at=0.06, g=0, hp=1200, lp=12000, fi=0.25, fo=0.35, label='charge whine'),
    L(BBS + 'Click Button 4.wav', 0.12, 0.36, at=2.30, g=-12, hp=1500, label='ready tick', mark='hit')])
rec('nb_ix_cam_flash_fire_01', 'old camera shutter + flash discharge', -23, [
    L(CAM, 0.10, 0.32, at=0, g=0, hp=150, label='shutter + flash pop', mark='hit'),
    L(MSC + 'Small Can - Flick.wav', 0, 0.29, at=0.0, g=-10, hp=2500, label=None),
    L(None, arr=granular_whine(CAM, 0.53, 0.84, 0.6, 0.5, 0.6), at=0.25, g=-18, hp=1200, fi=0.1, fo=0.25,
      label='recharge begins')])
for i, src in enumerate([CL1, CL3, CL4], 1):
    rec('nb_ix_hand_grab_cloth_%02d' % i, 'generic hand/sleeve reach movement', -30, [
        L(src, 0, None, at=0, g=0, hp=120, fo=0.08, label='sleeve rustle')])
for i, (knock, kt0, kt1, kst, cl) in enumerate([(BBB + 'Hardcover Tap 2.wav', 0, 0.23, 0, CL2),
                                                 (RD + 'wood_misc_02.ogg', 0, 0.34, 2, KEN + 'cloth3.ogg'),
                                                 (BBR + 'Plastic Thump 9.wav', 0, 0.24, -2, CL1)], 1):
    rec('nb_ix_item_generic_pickup_%02d' % i, 'generic small item picked up (contact + lift rustle)', -27, [
        L(cl, 0, 0.5, at=0.0, g=-8, hp=150, label='reach rustle'),
        L(knock, kt0, kt1, at=0.12, g=0, st=kst, hp=150, lp=7000, label='pick contact', mark='hit')])
rec('nb_ix_cable_unplug_01', 'yank cable plug out of socket', -26, [
    L(OW + 'Technology/plugpull.wav', 0, 0.41, at=0, g=0, hp=150, label='plug release', mark='peak'),
    L(BBS + 'Cable Coiler 2.wav', 0.08, 0.6, at=0.10, g=-13, hp=400, label='cable swing')])
rec('nb_ix_cable_unplug_02', 'pull cable plug out of socket', -26, [
    L(OW + 'Technology/plugpull2.wav', 0.15, 0.62, at=0, g=0, hp=150, label='plug release', mark='peak'),
    L(KEN + 'beltHandle1.ogg', 0, 0.28, at=0.12, g=-12, hp=300, label='cable flop')])


# ----------------------------------------------------------------- run
def spectro_sheet(names, out):
    import matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
    fig, axs = plt.subplots(len(names), 1, figsize=(12, 1.6 * len(names)))
    for ax, n in zip(axs, names):
        x, sr = sf.read(os.path.join(WAV, n + '.wav'))
        f, t, S = signal.spectrogram(x, sr, nperseg=1024, noverlap=768)
        ax.pcolormesh(t, f, 10 * np.log10(S + 1e-14), shading='auto', vmin=-140, vmax=-40, cmap='magma')
        ax.set_yscale('symlog', linthresh=500); ax.set_ylim(40, 24000)
        ax.set_title(n, fontsize=7, loc='left'); ax.tick_params(labelsize=6)
    plt.tight_layout(); plt.savefig(out, dpi=70); plt.close()


def main():
    flt = sys.argv[1] if len(sys.argv) > 1 else ''
    os.makedirs(PNG, exist_ok=True)
    res_path = os.path.join(WAV, '_results.json')
    results = json.load(open(res_path)) if os.path.exists(res_path) else {}
    for r in R:
        if flt and flt not in r['name']:
            continue
        y, syncs = build(r)
        M, S, TP, dur, y = encode(y, r['name'])
        crest = 20 * np.log10(np.abs(y).max() + 1e-12) - M
        srcs = []
        for ly in r['layers']:
            if ly.src and ly.g > -59:
                srcs.append(ly.src)
        results[r['name']] = dict(action=r['action'], dur=round(dur, 2), M=round(M, 1), S=round(S, 1),
                                  TP=round(TP, 1), crest=round(crest, 1), syncs=syncs,
                                  srcs=list(dict.fromkeys(srcs)), target=r['lufs'])
        print('%-34s %5.2fs  M%6.1f  TP%5.1f  crest%5.1f  %s' % (r['name'], dur, M, TP, crest, '; '.join(syncs)))
    json.dump(results, open(res_path, 'w'), indent=1)
    write_manifest(results)


def write_manifest(results):
    used = {}
    lines = ['# MANIFEST_interact (audio v2) — first-person interaction foley', '',
             'Folder: `Assets/NightBuild/Resources/Audio/Interact/` (load with `Resources.Load<AudioClip>("Audio/Interact/<name>")`).',
             'All files: OGG Vorbis q6, 48 kHz, **mono**, one-shot (no loops), dry (no room reverb baked in: route through the room/reverb mix group).',
             'Built by `tools/audio/v2_interact.py` from **real recordings only** (layered, trimmed, EQ, varispeed; gentle spectral de-noise on a few Ben Burnes takes). No limiter or compressor anywhere: gain only.',
             '', '**Level columns** (measured with ffmpeg `ebur128=peak=true` on the final OGG, padded with silence):',
             '- `LUFS@peak` = maximum momentary loudness (400 ms window) = loudness at the loudest moment. Guide: small hand items -25..-31, keys/locks -23..-26, doors/levers/gates -18..-22.',
             '- `TP` = true peak dBTP (all <= -1.0). `crest` = sample peak minus LUFS@peak (large = transient kept).',
             '- **Sync points** are seconds from file start, derived from the actual layer envelopes (hit = onset at -15 dB of that layer\'s peak; span = -24 dB onset to -28 dB end; peak = loudest sample of that layer). Use them to align animation events (hand contact, latch, impact).',
             '', '| file | action | dur s | sync points (s) | LUFS@peak | TP | crest | sources |', '|---|---|---|---|---|---|---|---|']
    for r in R:
        n = r['name']
        if n not in results:
            continue
        d = results[n]
        tags = []
        for s in d['srcs']:
            m = meta(s)
            key = (m['repo'], m['path'])
            if key not in used:
                used[key] = (len(used) + 1, m)
            tags.append('[%d]' % used[key][0])
        lines.append('| `%s` | %s | %.2f | %s | %.1f | %.1f | %.1f | %s |' % (
            n, d['action'], d['dur'], '; '.join(d['syncs']), d['M'], d['TP'], d['crest'], ' '.join(tags)))
    lines += ['', '## Sources', '', 'Every source file, exact repo + commit. `CC BY 4.0` rows need the credit line in the game credits (see bottom).', '',
              '| # | source file | repo @ commit | author | license |', '|---|---|---|---|---|']
    for (repo, path), (i, m) in sorted(used.items(), key=lambda kv: kv[1][0]):
        url = 'https://github.com/%s/blob/%s/%s' % (repo, m['commit'], path.replace(' ', '%20').replace('#', '%23'))
        lines.append('| %d | [`%s`](%s) | %s@%s | %s | %s |' % (i, path, url, repo, m['commit'][:10], m['author'], m['license']))
    lines += ['', '## Licenses / attribution', '',
              '- **CC BY 4.0** — Oculus Audio Pack 01 (facebookincubator/Meta-open-sound). Required credit line:',
              '  > "Oculus Audio Pack 01" by Oculus VR, LLC (https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/), licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Sounds were trimmed, layered, filtered, re-pitched and re-encoded.',
              '- **CC0 1.0** — Ben Burnes / Abstraction packs and rubberduck packs and Kenney RPG Audio (via lavenderdotpet/CC0-Public-Domain-Sounds); OpenGameArt CC0 entries by unicaegames, CleytonKauffman, Cough-E, themightyglider, BMacZero, bart, OwlishMedia, laleksic, w.forster (via zuujis-cc0 mirrors). No attribution required (credited above anyway).',
              '', '## Honest weak spots', '', WEAK]
    open(os.path.join(OUT, 'MANIFEST_interact.md'), 'w').write('\n'.join(lines) + '\n')
    oc = sorted({m['path'] for (_, _), (_, m) in used.items() if m['license'].startswith('CC BY')})
    with open(CREDITS, 'w') as f:
        f.write('CC BY attributions required by audio v2 / Interact (Assets/NightBuild/Resources/Audio/Interact)\n\n')
        f.write('"Oculus Audio Pack 01" by Oculus VR, LLC (https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/), '
                'licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Sounds were trimmed, layered, filtered, re-pitched and re-encoded.\n')
        f.write('Source: https://github.com/facebookincubator/Meta-open-sound @ %s, corpora/oculus-audio-pack/ogg/:\n' % OCULUS_COMMIT)
        for p in oc:
            f.write('  - %s\n' % p.split('/')[-1])


WEAK = """- Laptop keys/typing come from a full-size membrane office keyboard (Cherry KC1000) sped up ~2 semitones, high-passed and shortened to read as low-travel chiclet keys. Close, but a real laptop has a slightly hollower, plasticky body tone.
- Key-ring pickups: the rubberduck key jingles are short (0.3-0.5 s, two are hard-cut at the end); the tail is borrowed from the Oculus key-drop recording. Believable but not a single continuous scoop of keys.
- Tablet: no real rugged-tablet recording exists in the CC0/CC BY pool; built from plastic case / plastic thump / pushing-plastic takes + cloth. Glass taps are short plastic/softcover taps re-pitched and band-limited: reads as fingertip-on-hard-surface, not specifically glass.
- Camera flash charge: no recorded flash-charge whine was found; the whine is a granular re-pitch (2.3 -> 5.2 kHz) of the REAL 0.3 s whine inside themightyglider's "Camera" recording. Plausible but the least "organic" file here.
- Robot eye focus whirr = Oculus servo recording sped up ~7-10 semitones. Arm pickup/mount are composites (tool clinks, toolbox metal rattles, knife-scrape slowed for the socket slide, a gun-clip insert click for the lock).
- Shutter roll-up uses the first 5.4 s of the Oculus garage-door take (fades out) + a stop clank; the take itself is dense, slightly washy.
- Fuse items: no real fuse/fuse-holder recording; built from small ceramic/metal clicks, latches and scrapes (sound right in scale, not a literal fuse).
- Spectral de-noise was used on the Ben Burnes flashlight/paper/drawer takes (their room tone sits ~-50 dB under peak); tails may sound slightly "gated".
- Level: transient-heavy files (key turns, lock_rattle_02, door_handle_02/03, door_open_creak_02 -24, door_close_01 -23, fusebox_open_01 -25, robot eye mounts) sit 1-4 LU under their nominal target because the -1 dBTP ceiling was respected by gain only (no limiter). Raise their AudioSource volume / mixer send if they feel small in game.
- Nothing was auditioned by ear (no listening possible here); all checks are envelope/spectrogram/loudness analysis."""

if __name__ == '__main__':
    main()
