#!/usr/bin/env python3
"""Audio v2 "core": real-recording replacements for the procedural clips in NBAudio.cs.

Every public static AudioClip method of NBAudio (Beep, KeyClick, Servo, Buzz, Hum, RoomTone,
Heartbeat, Footstep, PowerDown, Scream, Glitch, FingerTaps, Whisper, Sting, Breathing) gets
2-6 variants built from real recordings (CC0 / PD / CC BY 4.0), written to
  Assets/NightBuild/Resources/Audio/Core/nb_core_<method>_NN.ogg
so NBRealAudio.Get("<method>") can load them through Resources.

Levels: the call sites were tuned for procedural clips normalised to 0.9 peak, and several
play them at very low AudioSource volumes (hum 0.05, room tone 0.035). Each method therefore
has a level target that keeps the in-game loudness close to the original (minus the harshness),
capped at true peak -1 dBTP. Gain only: no limiter, no compressor.

Re-runnable:  python3 -I tools/audio/v2_core.py   (needs numpy, scipy, soundfile, matplotlib, ffmpeg)
WAV masters -> /home/claude/audio_src/v2/core/wav, spectrograms -> /home/claude/audio_src/v2_png/core
"""
import os, re, io, sys, json, glob, subprocess
import numpy as np
import soundfile as sf
from scipy import signal

SR = 48000
DL = '/home/claude/dl_cc0'
AUD = '/home/claude/repo/Assets/NightBuild/Audio'
V2 = '/home/claude/audio_src/v2'
OUT = '/home/claude/repo/Assets/NightBuild/Resources/Audio/Core'
WAVD = V2 + '/core/wav'
PNG = '/home/claude/audio_src/v2_png/core'
for d in (OUT, WAVD, PNG):
    os.makedirs(d, exist_ok=True)
rng = np.random.default_rng(20261213)

OCU = 'https://github.com/facebookincubator/Meta-open-sound/blob/514c926efecdb3c7812bf00eedf8e5c8d61dd681/corpora/oculus-audio-pack/ogg/'
OCU_AUTH = 'Oculus VR, LLC (Meta), "Oculus Audio Pack 01"'
OCU_LIC = 'CC BY 4.0'
def oga(n, sha, p):
    return 'https://github.com/zuujis-cc0/opengameart-sound-effect-%d/blob/%s/%s' % (n, sha, p.replace(' ', '%20'))
OGA3, OGA9, OGA10, OGA11, OGA12 = ('3b62423ed6c29b2a5e173209edb3686f8dff6c18', '4c8ca812745b12d1bc4322097e7869a861de629e',
                                   '4e1ae3c0e08f0be5286bda943d45a87d8ee20cb3', 'a9b33a0416afc42cff1f4fbbe86b80396819818d',
                                   'd599dc24f1c1be92bf43dd92205bcab18a6b9e3d')
KB = 'keyboard-soundpack-1-typing-and-single-keystrokes/unicae_games_keyboard_soundpack_1_0/Single Keys/'
MC = '7-mechanical-clicks-and-buzzes/mechanical/mechanical/'

# key -> (local path, url, author, license)
SRC = {}
def reg(key, path, url, author, lic):
    SRC[key] = dict(path=path, url=url, author=author, license=lic)
def reg_ocu(key, f, base=DL + '/Meta-open-sound/files/corpora/oculus-audio-pack/ogg/'):
    if not os.path.exists(base + f):
        base = DL + '/amb_Meta-open-sound/corpora/oculus-audio-pack/ogg/'
    reg(key, base + f, OCU + f, OCU_AUTH, OCU_LIC)

for i in range(1, 33):
    k = 'keypress-%03d.wav' % i
    reg('kb%02d' % i, DL + '/core_oga9/' + KB + k, oga(9, OGA9, KB + k),
        'unicaegames (OpenGameArt "Keyboard Soundpack #1", Cherry KC 1000 recorded with SM7B)', 'CC0 1.0')
for i in range(1, 9):
    reg('tw%d' % i, DL + '/core_oga_misc/oga3/typewriter-sounds/typewriter%d.wav' % i,
        oga(3, OGA3, 'typewriter-sounds/typewriter%d.wav' % i), 'Cassie-OrbitGames (OpenGameArt "Typewriter sounds")', 'CC0 1.0')
reg('piezo', DL + '/core_oga_misc/oga11/beep-tone-sound-sfx/beep.wav', oga(11, OGA11, 'beep-tone-sound-sfx/beep.wav'),
    'qubodup (OpenGameArt "Beep Tone Sound SFX")', 'CC0 1.0')
reg('static', DL + '/core_oga_misc/oga11/static/ScatterNoise1.mp3', oga(11, OGA11, 'static/ScatterNoise1.mp3'),
    'xhunterko (OpenGameArt "Static")', 'CC0 1.0')
reg('radiodeath', DL + '/core_oga_misc/oga11/radio-death-sound/radio_death.wav', oga(11, OGA11, 'radio-death-sound/radio_death.wav'),
    'Vinrax (OpenGameArt "Radio Death Sound")', 'CC0 1.0')
reg('heart', DL + '/opengameart-sound-effect-12/files/heartbeat-single-sound/heartbeat.mp3_.flac',
    oga(12, OGA12, 'heartbeat-single-sound/heartbeat.mp3_.flac'), 'qubodup (OpenGameArt "Heartbeat (single sound)")', 'CC0 1.0')
for n in (1, 3, 5):
    reg('mclick%d' % n, DL + '/opengameart-sound-effect-12/files/' + MC + 'mechanical_clicks-0%d.flac' % n,
        oga(12, OGA12, MC + 'mechanical_clicks-0%d.flac' % n), 'qubodup (OpenGameArt "7 mechanical clicks and buzzes")', 'CC0 1.0')
reg('buzzer', DL + '/opengameart-sound-effect-12/files/' + MC + 'buzzerr-01.flac', oga(12, OGA12, MC + 'buzzerr-01.flac'),
    'qubodup (OpenGameArt "7 mechanical clicks and buzzes")', 'CC0 1.0')
reg('ebuzz', DL + '/opengameart-sound-effect-9/files/electric-buzz/buzz_0.ogg', oga(9, OGA9, 'electric-buzz/buzz_0.ogg'),
    'themightyglider (OpenGameArt "Electric Buzz")', 'CC0 1.0')
reg('spark', DL + '/amb_opengameart-sound-effect-9/electricity-sound-effects-0/spark.wav',
    oga(9, OGA9, 'electricity-sound-effects-0/spark.wav'), 'BMacZero (OpenGameArt "Electricity Sound Effects")', 'CC0 1.0')
reg('cspark', DL + '/amb_opengameart-sound-effect-9/electricity-sound-effects-0/continuousspark.wav',
    oga(9, OGA9, 'electricity-sound-effects-0/continuousspark.wav'), 'BMacZero (OpenGameArt "Electricity Sound Effects")', 'CC0 1.0')
reg('poweroff', DL + '/robot_extra/oga-10/machine-shutting-down/MachinePowerOff.ogg',
    oga(10, OGA10, 'machine-shutting-down/MachinePowerOff.ogg'), 'Cough-E (OpenGameArt "Machine shutting down")', 'CC0 1.0')
reg('bdrum', DL + '/amb_VSCO-2-CE/Percussion/BDrumNewhit_v5_rr1_Sum.wav',
    'https://github.com/sgossner/VSCO-2-CE/blob/440300901dfe9275fd84e0b7763af1f8443ae62e/Percussion/BDrumNewhit_v5_rr1_Sum.wav',
    'Sam Gossner and contributors (VSCO 2 Community Edition)', 'CC0 1.0')
reg('crt', DL + '/CC0-Public-Domain-Sounds/files/Micro Pack - NazdyNate - Electromagnetic Sounds/NazdyNate - Computer Monitor 1.wav',
    'https://github.com/lavenderdotpet/CC0-Public-Domain-Sounds/blob/f2b6264f9ab89fabc266914c3654685d68c5a39b/'
    'Micro%20Pack%20-%20NazdyNate%20-%20Electromagnetic%20Sounds/NazdyNate%20-%20Computer%20Monitor%201.wav',
    'NazdyNate (lavenderdotpet CC0-Public-Domain-Sounds)', 'CC0 1.0')
reg('ir_bedroom', DL + '/_trees/andigamesandmusic_Reverb.js/Library/EmptyApartmentBedroom.wav',
    'https://github.com/andigamesandmusic/Reverb.js/blob/6ad21a43346af80ca43b39762f0634ee6226ffe5/Library/EmptyApartmentBedroom.wav',
    'OpenAirLib impulse response "empty apartment bedroom" (via andigamesandmusic/Reverb.js)', 'Public Domain')
for k, f in [('metalhit1', 'METLImpt_MetalHitSurface_OS_01.ogg'), ('metalhit3', 'METLImpt_MetalHitSurface_OS_03.ogg'),
             ('metalhit5', 'METLImpt_MetalHitSurface_OS_05.ogg'), ('servo1', 'MOTRSrvo_Servo_OS_01.ogg'),
             ('servo2', 'MOTRSrvo_Servo_OS_02.ogg'), ('scream2', 'VOXScrm_MaleScream_OS_02.ogg'),
             ('scream3', 'VOXScrm_MaleScream_OS_03.ogg'), ('mscratch1', 'METLFric_ScratchCreepy_OS_01.ogg'),
             ('mscratch2', 'METLFric_ScratchCreepy_OS_02.ogg'), ('creature2', 'CREAMnstr_CreatureCreepy_OS_02.ogg'),
             ('roomtone_mach', 'AMBInd_RoomToneMachineRoom_LOOP_01.ogg'), ('lever1', 'MECHLvr_LeverPull_OS_01.ogg'),
             ('swon', 'MECHSwtch_SwitchSmallOn_OS_01.ogg'), ('swoff', 'MECHSwtch_SwitchSmallOff_OS_01.ogg'),
             ('ebox', 'METLHndl_ElectricBoxOpen_OS_01.ogg')]:
    reg_ocu(k, f)

# ---------------------------------------------------------------- v2 pack files reused (sources from their manifests)
def manifest_rows():
    rows = []
    for m in glob.glob(AUD + '/*/MANIFEST*.md'):
        for line in open(m, encoding='utf-8'):
            if line.startswith('|'):
                cells = [c.strip() for c in line.strip().strip('|').split('|')]
                rows.append((os.path.relpath(m, AUD), cells))
    return rows
MROWS = manifest_rows()
def reused_sources(fname):
    """Source text of a v2 pack file, expanded through the manifest's source table."""
    base = os.path.basename(fname)
    for m, cells in MROWS:
        if cells and cells[0].strip('`').split('/')[-1] in (base, base[:-4]):
            src = cells[-1]
            toks = [t.strip().strip('`') for t in src.split(',')]
            if all(re.fullmatch(r'[A-Za-z0-9_]+', t) for t in toks if t):
                out = []
                for t in toks:
                    hit = [c for mm, c in MROWS if c and c[0].strip('`') == t]
                    out.append('%s = %s' % (t, ' | '.join(hit[0][1:]) if hit else '(see %s)' % m))
                return m, out
            return m, [src]
    return None, ['(not found in v2 manifests)']

def v2master(rel):
    """Prefer the WAV master of a v2 pack file, fall back to the shipped OGG."""
    name = os.path.basename(rel)[:-4] + '.wav'
    for d in ('robot', 'ambience', 'foley', 'street'):
        p = '%s/%s/%s' % (V2, d, name)
        if os.path.exists(p):
            return p
    return AUD + '/' + rel

# ---------------------------------------------------------------- DSP helpers
def load(path, mono=True):
    try:
        x, sr = sf.read(path, always_2d=True, dtype='float64')
    except Exception:
        raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-f', 'wav', '-acodec', 'pcm_f32le', '-'],
                             capture_output=True, check=True).stdout
        x, sr = sf.read(io.BytesIO(raw), always_2d=True, dtype='float64')
    if sr != SR:
        from math import gcd
        g = gcd(SR, sr)
        x = signal.resample_poly(x, SR // g, sr // g, axis=0)
    if mono:
        return x.mean(1)
    if x.shape[1] == 1:
        x = np.repeat(x, 2, 1)
    return x[:, :2]

def S(key, mono=True):
    return load(SRC[key]['path'], mono)

def sec(x, a, b=None):
    ai = int(round(a * SR)); b = len(x) if b is None else ai + int(round((b - a) * SR)); a = ai
    return x[a:b].copy()

def fade(x, fi=0.002, fo=0.02):
    x = x.copy(); n = len(x)
    i = min(int(fi * SR), n // 2); o = min(int(fo * SR), n // 2)
    if i > 0: x[:i] *= (np.sin(np.linspace(0, np.pi / 2, i)) ** 2)[:, None] if x.ndim == 2 else np.sin(np.linspace(0, np.pi / 2, i)) ** 2
    if o > 0: x[-o:] *= (np.cos(np.linspace(0, np.pi / 2, o)) ** 2)[:, None] if x.ndim == 2 else np.cos(np.linspace(0, np.pi / 2, o)) ** 2
    return x

def filt(x, kind, f, order=2):
    sos = signal.butter(order, f, btype=kind, fs=SR, output='sos')
    return signal.sosfiltfilt(sos, x, axis=0)

def peq(x, f0, gain_db, q=1.0):
    A = 10 ** (gain_db / 40); w = 2 * np.pi * f0 / SR; al = np.sin(w) / (2 * q)
    b = [1 + al * A, -2 * np.cos(w), 1 - al * A]; a = [1 + al / A, -2 * np.cos(w), 1 - al / A]
    return signal.lfilter(b, a, x, axis=0)

def speed(x, ratio):
    """Varispeed (tape-style pitch+time) by resampling: ratio > 1 = higher/shorter."""
    from fractions import Fraction
    fr = Fraction(1 / ratio).limit_denominator(200)
    return signal.resample_poly(x, fr.numerator, fr.denominator, axis=0)

def varispeed(x, rate):
    """Time-varying playback rate (array per output sample)."""
    idx = np.cumsum(rate); idx = idx[idx < len(x) - 2]
    return np.interp(idx, np.arange(len(x)), x)

def onset(x, thr_db=-30):
    env = np.abs(x); pk = env.max()
    i = np.argmax(env > pk * 10 ** (thr_db / 20))
    return max(0, i - int(0.002 * SR))

def place(dst, src, t, gain=1.0, wrap=False):
    i = int(t * SR); n = len(src)
    if wrap:
        idx = (np.arange(n) + i) % len(dst); np.add.at(dst, idx, src * gain)
    else:
        e = min(len(dst), i + n)
        if e > i: dst[i:e] += src[:e - i] * gain
    return dst

def db(x): return 10 ** (x / 20)

_IR = {}
def room(x, key='ir_bedroom', wet=0.1, hp=200, tail=0.6):
    if key not in _IR:
        ir = S(key); ir = ir[onset(ir, -20):]; ir = ir[:int(tail * SR)] * np.linspace(1, 0, int(tail * SR)) ** 2
        _IR[key] = filt(ir / np.sqrt((ir ** 2).sum()), 'high', hp)
    ir = _IR[key]
    if x.ndim == 2:
        w = np.stack([signal.fftconvolve(x[:, c], ir)[:len(x)] for c in range(2)], 1)
    else:
        w = signal.fftconvolve(x, ir)[:len(x)]
    return x + wet * w * (np.abs(x).max() / (np.abs(w).max() + 1e-12))

def loopify(seg, L, X):
    """seg must be >= L+X samples. Returns L samples whose end flows into the start."""
    seg = seg[:L + X].copy(); out = seg[:L].copy()
    w = np.sin(np.linspace(0, np.pi / 2, X)); wi, wo = w ** 2, np.cos(np.linspace(0, np.pi / 2, X)) ** 2
    if seg.ndim == 2: wi, wo = wi[:, None], wo[:, None]
    out[:X] = seg[:X] * np.sqrt(wi) + seg[L:L + X] * np.sqrt(wo)  # equal-power, uncorrelated material
    return out

def quiet_start(x, win=0.4, step=0.05, length=8.0):
    """Start time of the calmest window (lowest crest factor) for loop cutting."""
    m = x.mean(1) if x.ndim == 2 else x
    best, bt = 1e9, 0
    for t in np.arange(0, len(m) / SR - length - 1, step * 10):
        s = m[int(t * SR):int((t + length) * SR)]
        cr = np.abs(s).max() / (np.sqrt((s ** 2).mean()) + 1e-12)
        if cr < best: best, bt = cr, t
    return bt

def tp_db(x):
    """True peak estimate (4x oversampled)."""
    y = signal.resample_poly(x, 4, 1, axis=0)
    return 20 * np.log10(np.abs(y).max() + 1e-12)

def ebur(path):
    # padded with 0.6 s of silence so short clips still get momentary windows over their whole length
    r = subprocess.run(['ffmpeg', '-nostats', '-loglevel', 'verbose', '-i', path, '-af', 'apad=pad_dur=0.6,ebur128=peak=true', '-f', 'null', '-'],
                       capture_output=True, text=True).stderr
    M = [float(v) for v in re.findall(r'\bM:\s*(-?[\d.]+)', r)]
    Sv = [float(v) for v in re.findall(r'\bS:\s*(-?[\d.]+)', r)]
    summ = r[r.rfind('Summary:'):]
    I = float(re.search(r'I:\s*(-?[\d.]+)', summ).group(1))
    tp = re.search(r'True peak:\s*Peak:\s*(-?[\d.inf]+)', summ, re.S)
    TP = float(tp.group(1)) if tp else float('nan')
    return dict(I=I, Mmax=max(M) if M else -70.0, Smax=max(Sv) if Sv else -70.0, TP=TP)

def encode(x, path_wav, path_ogg):
    sf.write(path_wav, x.astype(np.float32), SR, subtype='FLOAT')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', path_wav, '-c:a', 'libvorbis', '-q:a', '6', '-ar', str(SR), path_ogg], check=True)

def seam_check(path_ogg):
    x = load(path_ogg, mono=False).mean(1)
    d = np.abs(np.diff(x)); jump = abs(x[0] - x[-1])
    return float(jump / (np.percentile(d, 99) + 1e-12))

# ---------------------------------------------------------------- per-method level targets
# ('M', v): max momentary loudness target; ('I', v): integrated; ('TP', v): true-peak target for clicks < 0.4 s.
# All capped at -1.2 dBTP measured on the OGG. Comments: call-site volume -> effective level in game.
TARGET = {
    'keyclick': ('TP', -4.0),     # played at 0.25-1.0 (terminal, menu, flashlight, robot typing)
    'beep': ('TP', -7.0),         # 0.5-0.6
    'buzz': ('TP', -3.0),         # 0.5-0.7, lamp switching on / blackout
    'hum': ('I', -18.0),          # 2D at 0.05 -> about -44 LUFS (NightManager); 3D lamp buzz on street
    'roomtone': ('I', -24.0),     # 2D at 0.035 -> about -53 LUFS
    'heartbeat': ('M', -18.0),    # 0.15-0.6
    'footstep': ('TP', -3.0),
    'powerdown': ('M', -12.0),    # 0.9
    'servo': ('M', -17.0),        # 0.3-1.0, 3D on the robot
    'scream': ('M', -8.0),        # 1.0, kill
    'glitch': ('M', -13.0),       # 0.35-0.6 robot, street lamp pop
    'fingertaps': ('M', -21.0),   # 0.55-0.9, looped in cinematics
    'whisper': ('M', -16.0),      # 0.8 PlayClipAtPoint
    'sting': ('M', -11.0),        # 1.0, scare hit (2D / at camera)
    'breathing': ('M', -18.0),    # player loop 0..0.55
}
LOOPED = {'hum', 'roomtone', 'fingertaps', 'breathing'}

# ---------------------------------------------------------------- builders: each returns list of (audio, desc, [source keys or reused files])
def b_keyclick():
    out = []
    for k in ['kb01', 'kb04', 'kb06', 'kb13', 'kb17', 'kb19', 'kb27', 'kb30'][:6]:
        x = S(k); x = x[onset(x, -26):]
        x = filt(x[:int(0.12 * SR)], 'high', 110)
        x = peq(x, 3500, 2.0, 0.8)       # a touch more click definition
        x = room(fade(x, 0.0005, 0.045), wet=0.05, tail=0.25)
        out.append((x, 'Real mechanical keyboard keystroke (Cherry KC 1000), trimmed to 120 ms, HP 110 Hz, faint small-room', [k, 'ir_bedroom']))
    return out

def b_beep():
    p = S('piezo'); body = sec(p, 0.024, 0.066)        # steady part of a real piezo beeper
    def tone(dur, ratio):
        g = speed(body, ratio)                           # varispeed: lower and longer
        # granular sustain: 24 ms Hann grains from random spots of the steady part, 50 % overlap
        gl = int(0.024 * SR); hop = gl // 2; w = np.hanning(gl); n = int(dur * SR)
        y = np.zeros(n + gl)
        for pos in range(0, n, hop):
            a = rng.integers(0, len(g) - gl); y[pos:pos + gl] += g[a:a + gl] * w
        return fade(y[:n], 0.003, 0.008)
    clk = S('mclick5'); clk = filt(clk[onset(clk):][:int(0.03 * SR)], 'high', 800) * 0.12
    crt = S('crt'); hiss = filt(sec(crt, 2.0, 2.6), 'band', [300, 6000]) * 0.03
    out = []
    for i, (pattern, ratio, desc) in enumerate([
            ([(0.0, 0.12), (0.20, 0.12)], 0.55, 'double beep (like the original), ~3 kHz'),
            ([(0.0, 0.16)], 0.48, 'single longer beep, ~2.6 kHz'),
            ([(0.0, 0.08), (0.13, 0.08), (0.26, 0.08)], 0.62, 'triple short beep, ~3.4 kHz'),
            ([(0.0, 0.11), (0.19, 0.11)], 0.42, 'low double beep, ~2.3 kHz')]):
        L = pattern[-1][0] + pattern[-1][1] + 0.12
        y = np.zeros(int(L * SR)); y = place(y, hiss[:len(y)], 0, 1.0)
        for t, d in pattern:
            place(y, tone(d, ratio), t)
        place(y, clk, 0.0)
        y = filt(y, 'band', [350, 9000])
        y = room(fade(y, 0.001, 0.05), wet=0.12, tail=0.35)
        out.append((y, 'Terminal beep: a real piezo beeper recording varispeeded and sustained by overlap; %s; faint real CRT hiss and relay tick, small room' % desc,
                    ['piezo', 'mclick5', 'crt', 'ir_bedroom']))
    return out

def b_buzz():
    eb = S('ebuzz'); tube = load(v2master('Ambience/nb_src_fluorescent_tube.ogg'))
    sw = S('swon'); sw = sw[onset(sw):][:int(0.08 * SR)]
    sp = S('spark'); sp = sp[onset(sp):]
    bz = S('buzzer')
    out = []
    # 1: switch tick + electric buzz burst
    y = np.zeros(int(0.6 * SR)); place(y, sw, 0, 0.6); place(y, fade(sec(eb, 0.30, 0.82), 0.004, 0.12), 0.015, 0.9)
    out.append((y, 'Lamp kicks on: real small switch + real electric buzz burst', ['swon', 'ebuzz']))
    # 2: spark crack + buzz from another region
    y = np.zeros(int(0.55 * SR)); place(y, fade(sp[:int(0.12 * SR)], 0.0005, 0.05), 0, 0.8); place(y, fade(sec(eb, 0.05, 0.45), 0.01, 0.15), 0.02, 0.8)
    out.append((y, 'Lamp arcs: real spark crack into real electric buzz', ['spark', 'ebuzz']))
    # 3: fluorescent tube gated in a stutter (starter flicker)
    t = sec(tube, 3.0, 3.8); gate = np.zeros(len(t))
    for a, b in [(0.0, 0.07), (0.11, 0.16), (0.22, 0.60)]:
        gate[int(a * SR):int(b * SR)] = 1
    gate = signal.lfilter([0.02], [1, -0.98], gate)
    y = t * gate * 4.0; y = place(y, sw * 0.5, 0.0); y = place(y, fade(sp[:int(0.05 * SR)], 0.0005, 0.02), 0.11, 0.35)
    out.append((fade(y, 0.001, 0.12), 'Fluorescent tube starter flicker: real tube buzz gated on/off/on + switch tick + small arc', ['swon', 'spark', 'reuse:Ambience/nb_src_fluorescent_tube.ogg']))
    # 4: mechanical buzzer + tube tail
    y = np.zeros(int(0.5 * SR)); place(y, fade(bz, 0.001, 0.03), 0, 0.5); place(y, fade(sec(tube, 7.0, 7.35), 0.02, 0.15) * 3.0, 0.12)
    out.append((y, 'Contactor buzz then the tube hum settling: real mechanical buzzer + real tube buzz', ['buzzer', 'reuse:Ambience/nb_src_fluorescent_tube.ogg']))
    return [(filt(a, 'high', 70), d, s) for a, d, s in out]

def b_hum():
    out = []
    for rel, desc in [('Ambience/nb_src_fluorescent_tube.ogg', 'fluorescent tube fixture buzz + 50 Hz EM hum'),
                      ('Ambience/nb_src_transformer.ogg', 'transformer / substation 50-100 Hz magnetostriction hum'),
                      ('Ambience/nb_src_sodium_lamp_buzz.ogg', 'sodium lamp ballast hum, soft buzz')]:
        x = load(v2master(rel)); t0 = quiet_start(x, length=7.0)
        y = loopify(sec(x, t0, t0 + 7.6), int(7.0 * SR), int(0.5 * SR))
        out.append((y, 'Electrical hum loop (7.0 s, seamless): real %s, re-cut from the v2 ambience master' % desc, ['reuse:' + rel]))
    return out

def b_roomtone():
    out = []
    x = load(v2master('Ambience/nb_amb_room_silence.ogg'), mono=False)
    starts = []
    m = x.mean(1)
    # two calm 10 s windows far apart
    cands = []
    hop = int(0.05 * SR); fr = m[:len(m) // hop * hop].reshape(-1, hop); rms = np.sqrt((fr ** 2).mean(1)) + 1e-12
    for t in np.arange(0, len(m) / SR - 11, 0.5):
        r = rms[int(t / 0.05):int((t + 10.6) / 0.05)]
        cands.append((r.max() / np.median(r), t))   # no settling ticks inside a 10 s loop (they would repeat audibly)
    cands.sort()
    for cr, t in cands:
        if all(abs(t - u) > 20 for u in starts):
            starts.append(t)
        if len(starts) == 2: break
    for t in starts:
        y = loopify(sec(x, t, t + 10.6), int(10 * SR), int(0.6 * SR))
        out.append((y, 'Quiet interior room tone loop (10 s, stereo, seamless): real room tones (50 Hz grid), cut from the calmest part of the v2 room-silence bed', ['reuse:Ambience/nb_amb_room_silence.ogg']))
    r = S('roomtone_mach', mono=False); t0 = 12.0
    y = filt(sec(r, t0, t0 + 10.6), 'low', 2500)
    y = loopify(y, int(10 * SR), int(0.6 * SR))
    out.append((y, 'Room tone loop (10 s, stereo, seamless): real machine-room tone, low-passed 2.5 kHz so it reads as a far plant room behind walls', ['roomtone_mach']))
    return out

def b_heartbeat():
    h = S('heart'); h = h[onset(h, -14):]
    beat = sec(h, 0, 0.9)
    bd = S('bdrum'); bd = filt(bd[onset(bd):][:int(0.5 * SR)], 'low', 110, 4)
    out = []
    for i, (ratio, thump, desc) in enumerate([(1.0, 0.0, 'as recorded'), (0.9, 0.25, 'slightly slower/deeper, chest thump'),
                                              (1.07, 0.0, 'tighter, slightly higher'), (0.82, 0.35, 'deep, heavy, felt in the chest')]):
        y = speed(beat, ratio)[:int(0.95 * SR)]
        y = filt(y, 'low', 900); y = filt(y, 'high', 25)
        if thump:
            y = place(y, bd * thump * np.abs(y).max() / (np.abs(bd).max() + 1e-12), 0.004)
        out.append((fade(y, 0.002, 0.12), 'Single heartbeat lub-dub from a real heartbeat recording, %s' % desc, ['heart'] + (['bdrum'] if thump else [])))
    return out

def b_footstep():
    out = []
    for i in range(1, 5):
        rel = 'Player/nb_pl_step_concrete_walk_%02d.ogg' % i
        out.append((load(v2master(rel)), 'Real shoe on concrete, walking (v2 player foley)', ['reuse:' + rel]))
    return out

def b_powerdown():
    out = []
    p = S('poweroff'); p = filt(p, 'high', 50)
    out.append((fade(p[onset(p, -20):], 0.003, 0.4), 'Machine shutting down: real machine spin-down', ['poweroff']))
    po = load(v2master('Ambience/nb_os_power_out.ogg'))
    o = onset(po, -25) / SR
    out.append((fade(sec(po, max(0, o - 0.02), o + 2.6), 0.003, 0.9), 'Power cut: relay clunk and hum collapsing (cut of the v2 power-out one-shot, tail shortened)', ['reuse:Ambience/nb_os_power_out.ogg']))
    # hum dying: real tube buzz on a falling varispeed after a real breaker clunk
    tube = load(v2master('Ambience/nb_src_fluorescent_tube.ogg'))
    n = int(2.2 * SR); tt = np.arange(n) / SR
    rate = 0.18 + 0.82 * np.exp(-tt / 0.55)
    y = varispeed(sec(tube, 2.0, 8.0), rate)[:n] * 4.0
    y = y * np.exp(-tt[:len(y)] / 0.9)
    lv = S('lever1'); lv = lv[onset(lv):][:int(0.6 * SR)]
    ebx = S('ebox'); ebx = ebx[onset(ebx):][:int(0.4 * SR)]
    z = np.zeros(n); place(z, fade(lv, 0.001, 0.2), 0, 0.7); place(z, y, 0.03); place(z, fade(ebx, 0.001, 0.2), 1.25, 0.12)
    out.append((fade(filt(z, 'high', 40), 0.001, 0.4), 'Breaker trips: real lever clunk, real tube hum dragged down in pitch (varispeed) as it dies, faint metal settle', ['lever1', 'reuse:Ambience/nb_src_fluorescent_tube.ogg', 'ebox']))
    return out

def b_servo():
    out = []
    for i in range(1, 5):
        rel = 'Robot/nb_robot_servo_short_%02d.ogg' % i
        out.append((load(v2master(rel)), 'Robot servo move: real servo, gear ticks, stop clunk (v2 robot pack)', ['reuse:' + rel]))
    s = S('servo1'); o = onset(s, -30) / SR
    y = fade(sec(s, o, o + 1.4), 0.004, 0.25)
    mh = S('metalhit3'); mh = filt(mh[onset(mh):][:int(0.25 * SR)], 'high', 150)
    place(y, fade(mh, 0.0005, 0.12), 1.12, 0.25)
    out.append((y, 'Robot servo move: real servo motor run (1.4 s) ending on a soft real metal stop', ['servo1', 'metalhit3']))
    return out

def b_scream():
    out = []
    k = load(v2master('Scare/nb_scare_kill.ogg'), mono=False).mean(1)
    out.append((k, 'Robot kill scream: servo snap, jaw creak, roar, jaw slam + crunch, metal tail (v2 kill sting, mono fold)', ['reuse:Scare/nb_scare_kill.ogg']))
    for i, (vox, scr, cre, ratio) in enumerate([('scream3', 'mscratch1', None, 0.84), ('scream2', 'mscratch2', 'creature2', 0.78)]):
        v = S(vox); v = speed(v[onset(v):], ratio)
        m = S(scr); m = filt(m[onset(m):], 'high', 600)
        n = int(1.9 * SR); y = np.zeros(n)
        place(y, fade(v, 0.002, 0.3), 0.03, 1.0)
        place(y, fade(m, 0.002, 0.4), 0.0, 0.55)
        sv = S('servo2'); sv = speed(sv[onset(sv):], 1.6)
        place(y, fade(sv[:int(0.5 * SR)], 0.001, 0.2), 0.0, 0.4)
        if cre:
            c = S(cre); c = speed(c[onset(c):], 0.85); place(y, fade(c, 0.003, 0.4), 0.05, 0.45)
        mh = S('metalhit1'); place(y, fade(mh[onset(mh):][:int(0.5 * SR)], 0.0005, 0.3), 0.0, 0.6)
        # gentle tape-style saturation on the sum, not a limiter
        y = np.tanh(y * 1.4) / 1.4
        y = filt(y, 'high', 60)
        y = fade(y, 0.001, 0.35)
        out.append((y, 'Robot kill scream: real male scream varispeeded down, real metal screech, servo whine, metal impact; light saturation',
                    [vox, scr, 'servo2', 'metalhit1'] + ([cre] if cre else [])))
    return out

def b_glitch():
    out = []
    cs = S('cspark'); sp = S('spark'); sp = sp[onset(sp):]
    mc5 = S('mclick5'); mc1 = S('mclick1')
    st = S('static'); rd = S('radiodeath'); bz = S('buzzer')
    # 1: relay click + continuous spark + spark tail
    y = np.zeros(int(0.5 * SR)); place(y, fade(mc5[onset(mc5):][:int(0.05 * SR)], 0.0005, 0.02), 0, 0.5)
    place(y, fade(cs, 0.001, 0.03), 0.03, 0.8); place(y, fade(sp[:int(0.25 * SR)], 0.001, 0.15), 0.24, 0.6)
    out.append((y, 'Electrical glitch: relay click, real arcing spark chatter, spark tail', ['mclick5', 'cspark', 'spark']))
    # 2: static stutter through a small speaker
    y = np.zeros(int(0.5 * SR)); t = 0.0
    while t < 0.45:
        d = rng.uniform(0.015, 0.06); a = rng.uniform(1, 28)
        if rng.random() < 0.8: place(y, fade(sec(st, a, a + d), 0.001, 0.003), t, rng.uniform(0.4, 1.0))
        t += d + rng.uniform(0.0, 0.02)
    y = filt(y, 'band', [350, 5000], 3); place(y, fade(sp[:int(0.06 * SR)], 0.0005, 0.03), 0, 0.12)
    out.append((y, 'Signal glitch: real radio static chopped into an irregular stutter, small-speaker band, spark at the head', ['static', 'spark']))
    # 3: dying radio fragment, gated
    seg = sec(rd, 4.25, 4.85); g = np.ones(len(seg))
    for a, b in [(0.08, 0.12), (0.21, 0.24), (0.33, 0.40)]:
        g[int(a * SR):int(b * SR)] = 0.05
    y = filt(seg * signal.lfilter([0.15], [1, -0.85], g), 'band', [250, 7000])
    out.append((fade(y, 0.001, 0.12), 'Signal glitch: real dying-radio burst with drop-outs', ['radiodeath']))
    # 4: buzzer + double relay + spark
    y = np.zeros(int(0.45 * SR)); place(y, fade(bz, 0.001, 0.02), 0.02, 0.6)
    c = mc1[onset(mc1):][:int(0.04 * SR)]; place(y, c, 0, 0.6); place(y, c, 0.27, 0.45)
    place(y, fade(sp[:int(0.15 * SR)], 0.0005, 0.1), 0.28, 0.5)
    out.append((y, 'Electrical glitch: real contactor buzz between two relay clicks, spark', ['buzzer', 'mclick1', 'spark']))
    return [(filt(a, 'high', 90), d, s) for a, d, s in out]

def tap_pool():
    """Short hard taps: metal type-slug hits (typewriter) + bright metal-on-surface transients."""
    taps = []
    for i in range(1, 9):
        x = S('tw%d' % i); env = np.abs(signal.hilbert(x)); env = signal.lfilter([0.01], [1, -0.99], env)
        pk, _ = signal.find_peaks(env, height=env.max() * 0.35, distance=int(0.06 * SR))
        for p in pk[:3]:
            a = max(0, p - int(0.004 * SR)); s = x[a:a + int(0.07 * SR)]
            s = s * np.exp(-np.arange(len(s)) / (0.016 * SR))
            taps.append(('tw%d' % i, filt(s, 'high', 250)))
    metal = []
    for k in ('metalhit1', 'metalhit5'):
        x = S(k); x = x[onset(x, -20):][:int(0.06 * SR)]
        metal.append((k, filt(x * np.exp(-np.arange(len(x)) / (0.010 * SR)), 'high', 1200)))
    return taps, metal

def b_fingertaps():
    taps, metal = tap_pool()
    out = []
    def tapsound(j, vel):
        k, t = taps[j % len(taps)]; mk, m = metal[j % len(metal)]
        n = max(len(t), len(m)); t = np.pad(t, (0, n - len(t))); m = np.pad(m, (0, n - len(m)))
        s = t / (np.abs(t).max() + 1e-12) + 0.35 * m / (np.abs(m).max() + 1e-12)
        s = peq(s, 260, 5, 1.2)          # desk-top body
        return s * vel, {k, mk}
    designs = [
        ('roll', 0.85, 3, [0, 0.075, 0.15, 0.23], 'impatient drumming roll (pinky to index), 3 rolls'),
        ('roll', 0.95, 3, [0, 0.09, 0.18, 0.27], 'slower drumming roll, 3 rolls'),
        ('roll2', 0.80, 3, [0, 0.07, 0.14, 0.21, 0.42], 'roll + an extra index tap'),
        ('single', 0.30, 8, [0], 'single metal fingertip tapping, steady'),
    ]
    for di, (kind, period, groups, offs, desc) in enumerate(designs):
        L = period * groups; y = np.zeros(int(L * SR)); used = set(); j = di * 5
        for g in range(groups):
            for oi, o in enumerate(offs):
                vel = (0.55 + 0.45 * (oi + 1) / len(offs)) if kind != 'single' else rng.uniform(0.7, 1.0)
                vel *= rng.uniform(0.85, 1.05)
                s, u = tapsound(j, vel); used |= u; j += 1
                place(y, s, g * period + o + rng.uniform(-0.006, 0.006), 1.0, wrap=True)
        n0 = len(y); y = room(np.concatenate([y, y]), wet=0.10, tail=0.4)[n0:]   # circular: reverb tail wraps into the loop start
        out.append((y, 'Robot metal fingertips drumming on the desk (%s): real typewriter slug hits + real metal-on-surface transients, desk body EQ, small room; seamless loop %.2f s' % (desc, L),
                    sorted(used) + ['ir_bedroom']))
    return out

def b_whisper():
    out = []
    for i in range(1, 5):
        rel = 'Scare/nb_whisper_%02d.ogg' % i
        out.append((load(v2master(rel)), 'Unintelligible creepy whisper (v2 scare pack)', ['reuse:' + rel]))
    return out

def b_sting():
    out = []
    for i in range(1, 4):
        rel = 'Scare/nb_scare_sting_%02d.ogg' % i
        out.append((load(v2master(rel), mono=False), 'Scare sting (v2 scare pack, stereo, natural decay)', ['reuse:' + rel]))
    return out

def b_breathing():
    out = []
    pan = load(v2master('Scare/nb_breath_panic_loop.ogg'))
    env = signal.lfilter([0.002], [1, -0.998], np.abs(pan))
    # cut at breath gaps (envelope minima) so every loop holds whole breaths
    mins, _ = signal.find_peaks(-env, distance=int(0.5 * SR))
    mins = [m for m in mins if env[m] < np.percentile(env, 30)]
    picks = []
    for a in mins:
        for b in mins:
            if 2.6 * SR < b - a < 3.6 * SR and all(abs(a - p) > 6 * SR for p, _ in picks):
                picks.append((a, b)); break
        if len(picks) == 2: break
    X = int(0.2 * SR)
    for a, b in picks:
        seg = pan[a:b + X]
        out.append((loopify(seg, b - a, X), 'Ragged frightened breathing loop (%.2f s, seamless, whole breaths): cut at breath gaps from the v2 panic-breathing master' % ((b - a) / SR),
                    ['reuse:Scare/nb_breath_panic_loop.ogg']))
    ex = load(v2master('Player/nb_pl_breath_exhausted_01.ogg'))
    L = len(ex) - X
    out.append((loopify(ex, L, X), 'Exhausted breathing loop (%.2f s, seamless): real male breathing (v2 player foley)' % (L / SR), ['reuse:Player/nb_pl_breath_exhausted_01.ogg']))
    return out

BUILD = [('keyclick', b_keyclick), ('beep', b_beep), ('buzz', b_buzz), ('hum', b_hum), ('roomtone', b_roomtone),
         ('heartbeat', b_heartbeat), ('footstep', b_footstep), ('powerdown', b_powerdown), ('servo', b_servo),
         ('scream', b_scream), ('glitch', b_glitch), ('fingertaps', b_fingertaps), ('whisper', b_whisper),
         ('sting', b_sting), ('breathing', b_breathing)]
USE = {
    'keyclick': 'Laptop terminal typing (NBLaptopTerm, NBRobotTyper, NBInstGame), menu hover/press tick (NBMenu), flashlight switch (NBFlashlight), robot "clicks" in story beats (NBStoryV1, NBCinematics)',
    'beep': 'Terminal beep (NBNightManager.PlayBeep, laptop events)',
    'buzz': 'Desk lamp switching on, blackout flicker (NBNightManager), lamp cine beat (NBCinePacing)',
    'hum': 'Electrical room hum loop, 2D at 0.05 (NBNightManager); street lamp buzz, 3D loop (NBStreetAudio)',
    'roomtone': 'Room tone loop, 2D at 0.035 (NBNightManager)',
    'heartbeat': 'Heartbeat one-shot when the robot is close (NBNightManager)',
    'footstep': 'Generic footstep (no current callers)',
    'powerdown': 'Power runs out / lights die (NBNightManager)',
    'servo': 'Robot moving / head turns / gate motor (NBRobot, NBHunt, NBCinePacing, NBCineSimple, NBInstGame, NBStreetAudio)',
    'scream': 'Robot kill scream (NBRobot.Kill)',
    'glitch': 'Robot glitch while watched (NBRobot); street lamp dying crack (NBStreetAudio.lampPop)',
    'fingertaps': 'Robot tapping its fingers on the desk, looped in cinematics (NBCinePacing, NBCineSimple) and one-shot (NBScares)',
    'whisper': 'Whisper from the laptop speakers (NBScares)',
    'sting': 'Scare sting (NBScares, NBStreetAudio)',
    'breathing': 'Player breathing loop by stamina (NBPlayer, currently muted in code)',
}

def main():
    only = set(sys.argv[1:])
    for f in glob.glob(OUT + '/nb_core_*.ogg'):
        if not only or f.split('nb_core_')[1].rsplit('_', 1)[0] in only:
            os.remove(f)
    report = {}
    for meth, fn in BUILD:
        if only and meth not in only: continue
        variants = fn()
        kind, tgt = TARGET[meth]
        rows = []
        for i, (x, desc, srcs) in enumerate(variants, 1):
            name = 'nb_core_%s_%02d' % (meth, i)
            x = np.asarray(x, dtype=np.float64)
            x = x - (x.mean(0) if meth not in LOOPED else 0)
            if meth not in LOOPED:
                x = fade(x, 0.0, 0.01) if meth != 'keyclick' else x
            wav, ogg = '%s/%s.wav' % (WAVD, name), '%s/%s.ogg' % (OUT, name)
            # gain: start from true peak, refine on the encoded OGG
            g = db(-6.0 - tp_db(x)); y = x * g
            for it in range(3):
                encode(y, wav, ogg); m = ebur(ogg)
                if kind == 'TP': delta = tgt - m['TP']
                elif kind == 'I': delta = tgt - (m['I'] if m['I'] > -69 else m['Mmax'])
                else: delta = tgt - m['Mmax']
                delta = min(delta, -1.25 - m['TP'])
                if abs(delta) < 0.3 and m['TP'] <= -1.1: break
                if m['TP'] > -1.1: delta = min(delta, -1.3 - m['TP'])
                y = y * db(delta)
            m = ebur(ogg)
            seam = seam_check(ogg) if meth in LOOPED else None
            ch = 1 if y.ndim == 1 else y.shape[1]
            rows.append(dict(file=name + '.ogg', desc=desc, srcs=srcs, dur=len(y) / SR, ch=ch, loop=meth in LOOPED, seam=seam, **m))
            print('%-24s %5.2fs ch%d I%6.1f M%6.1f S%6.1f TP%5.1f %s' % (name, len(y) / SR, ch, m['I'], m['Mmax'], m['Smax'], m['TP'],
                                                                     '' if seam is None else 'seam%.2f' % seam))
        report[meth] = rows
        spectro(meth, [r['file'] for r in rows])
    old = {}
    jp = V2 + '/core/report.json'
    if only and os.path.exists(jp):
        old = json.load(open(jp))
    old.update(report)
    json.dump(old, open(jp, 'w'), indent=1)
    write_manifest(old)

def spectro(meth, files):
    import matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
    n = len(files); fig, ax = plt.subplots(n, 2, figsize=(13, 1.7 * n), squeeze=False)
    for i, f in enumerate(files):
        x = load(OUT + '/' + f, mono=False).mean(1); t = np.arange(len(x)) / SR
        ax[i, 0].plot(t, x, lw=0.4); ax[i, 0].set_ylim(-1, 1); ax[i, 0].set_title(f, fontsize=7)
        ax[i, 1].specgram(x + 1e-9, NFFT=1024, Fs=SR, noverlap=768, cmap='magma', vmin=-140); ax[i, 1].set_ylim(0, 16000)
    plt.tight_layout(); plt.savefig('%s/%s.png' % (PNG, meth), dpi=55); plt.close()

def src_lines(srcs):
    out = []
    for s in srcs:
        if s.startswith('reuse:'):
            rel = s[6:]; m, lines = reused_sources(rel)
            out.append('derived from v2 pack `Audio/%s` (manifest `%s`); its sources: %s' % (rel, m, '; '.join(lines)))
        else:
            d = SRC[s]
            out.append('`%s` [%s](%s) %s, %s' % (os.path.basename(d['path']), s, d['url'], d['author'], d['license']))
    return out

def write_manifest(report):
    L = ['# Audio/Core MANIFEST (v2 core): real-recording replacements for NBAudio procedural clips', '',
         'Loaded at runtime by `NBRealAudio.Get("<method>")` (Resources path `Audio/Core/nb_core_<method>_NN`).',
         'NBAudio.<Method>() returns a random variant (never the same twice in a row) and falls back to the old procedural code only if no file exists.', '',
         'Levels are matched to the existing call-site volumes (which were tuned for 0.9-peak procedural clips), capped at -1 dBTP, gain only (no limiter/compressor).',
         'LUFS = integrated (ffmpeg ebur128 on the final OGG; for clips < 0.4 s integrated is not defined, see M max). M max = max momentary loudness. TP = true peak.',
         'All files: OGG Vorbis q6, 48 kHz. Generator: `tools/audio/v2_core.py`. WAV masters: `/home/claude/audio_src/v2/core/wav/`.', '']
    for meth, _ in BUILD:
        if meth not in report: continue
        rows = report[meth]
        L += ['## %s  (NBAudio.%s)' % (meth, [m for m in METHODS if m.lower() == meth][0]), '',
              '*Use:* ' + USE[meth], '',
              '| file | description | dur s | ch | loop | LUFS I | M max | TP dBTP | sources (file, repo URL, author, license) |',
              '|---|---|---|---|---|---|---|---|---|']
        for r in rows:
            lp = 'yes (seam ratio %.2f)' % r['seam'] if r['loop'] else 'no'
            I = '%.1f' % r['I'] if r['I'] > -69 else 'n/a'
            L.append('| %s | %s | %.2f | %s | %s | %s | %.1f | %.1f | %s |' % (r['file'], r['desc'], r['dur'], 'stereo' if r['ch'] == 2 else 'mono', lp, I, r['Mmax'], r['TP'],
                                                                         '<br>'.join(src_lines(r['srcs'])).replace('|', '/')))
        L.append('')
    L += ['## License notes', '',
          '- CC0 1.0 / Public Domain sources need no attribution (credited above anyway).',
          '- Everything derived from the Oculus Audio Pack 01 (facebookincubator/Meta-open-sound) is CC BY 4.0: credit is REQUIRED, lines are in `/home/claude/audio_src/v2/CC_BY_CREDITS_core.txt`.',
          '- Files marked "derived from v2 pack" inherit the sources listed in that pack\'s manifest (CC BY credits for those are already in the other teams\' credit files and repeated in ours).', '']
    open(OUT + '/MANIFEST_core.md', 'w').write('\n'.join(L))
    # CC BY credits
    cc = set()
    for meth, rows in report.items():
        for r in rows:
            for s in r['srcs']:
                if s.startswith('reuse:'):
                    _, lines = reused_sources(s[6:])
                    for ln in lines:
                        if 'CC BY' in ln and 'oculus' in ln.lower():
                            f = re.search(r'([A-Za-z]+_[A-Za-z0-9]+_(?:OS|LOOP)_\d+\.ogg)', ln)
                            if f: cc.add(f.group(1))
                elif SRC[s]['license'].startswith('CC BY'):
                    cc.add(os.path.basename(SRC[s]['path']))
    C = ['CC BY credits for Audio/Core (v2 core). Required attribution:', '',
         '"Oculus Audio Pack 01" by Oculus VR, LLC (Meta), https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/ ,',
         'mirrored at https://github.com/facebookincubator/Meta-open-sound (corpora/oculus-audio-pack), licensed under CC BY 4.0',
         '(https://creativecommons.org/licenses/by/4.0/). Modified: trimmed, varispeeded, filtered, layered, re-encoded.', '',
         'Files used (directly or via reused v2 pack files) in Resources/Audio/Core:']
    C += ['  - ' + f for f in sorted(cc)]
    open(V2 + '/CC_BY_CREDITS_core.txt', 'w').write('\n'.join(C) + '\n')

METHODS = ['Beep', 'KeyClick', 'Servo', 'Buzz', 'Hum', 'RoomTone', 'Heartbeat', 'Footstep', 'PowerDown', 'Scream', 'Glitch',
           'FingerTaps', 'Whisper', 'Sting', 'Breathing']

if __name__ == '__main__':
    main()
