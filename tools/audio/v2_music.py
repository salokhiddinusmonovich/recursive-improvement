#!/usr/bin/env python3
"""NightBuild music v2 ("music" agent).

Composes and renders every nb_mus_* cue from REAL instrument samples (CC0 / CC BY 4.0 only).
Run:  python3 -I tools/audio/v2_music.py [cue ...]      (no args = all cues)
Cues: menu explore hunt chase street radio1 radio2 radio3 tbc stinger

Sample sources (downloaded, see MANIFEST_music.md for exact files / commits / licences):
  /home/claude/dl_cc0/VCSL/repo            sgossner/VCSL           CC0
  /home/claude/dl_cc0/VSCO2/repo           sgossner/VSCO-2-CE      CC0
  /home/claude/dl_cc0/button-accordion-HN  freepats/button-accordion-HN  CC0
  /home/claude/dl_cc0/old-piano-FB         freepats/old-piano-FB   CC0
  /home/claude/dl_cc0/euterpea-harmonium   evanyerburgh/euterpea-harmonium CC0
  /home/claude/dl_cc0/copyist-celesta      Digital-Defiance/copyist-celesta (N. Bickford "A Sampled Celesta") CC0
  /home/claude/dl_cc0/epic-choir           thepok/epic-choir (VocalSet derived)  CC BY 4.0
  /home/claude/dl_cc0/CC0-Public-Domain-Sounds  Record Fuzzies (vinyl)  CC0
  /home/claude/dl_cc0/opengameart-sound-effect-8  "Radio Noise 1" (Kresiek)  CC0
Synthesis is used only for reverb impulse responses (filtered noise) and for filters/saturation.
"""
import os, re, sys, glob, json, subprocess, functools
from fractions import Fraction
import numpy as np
import soundfile as sf
from scipy import signal

SR = 48000
DL = '/home/claude/dl_cc0'
OUT_WAV = '/home/claude/audio_src/v2/music'
OUT_OGG = '/home/claude/repo/Assets/NightBuild/Audio/Music'
PNG = '/home/claude/audio_src/v2_png/music'
os.makedirs(OUT_WAV, exist_ok=True)
os.makedirs(PNG, exist_ok=True)

NOTE_IDX = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'B': 11}


def name2midi(s):
    """'A#3' / 'As3' / 'Bb2' / 'D4' -> midi (C4 = 60)."""
    m = re.match(r'([A-G])(#|s|b)?(-?\d)$', s)
    if not m:
        raise ValueError(s)
    n = NOTE_IDX[m.group(1)] + {'#': 1, 's': 1, 'b': -1, None: 0}[m.group(2)]
    return n + 12 * (int(m.group(3)) + 1)


def N(s):
    return name2midi(s)


def mtof(m):
    return 440.0 * 2 ** ((m - 69) / 12.0)


# ----------------------------------------------------------------------------- sample loading
@functools.lru_cache(maxsize=None)
def load(path):
    x, sr = sf.read(path, dtype='float32', always_2d=True)
    if x.shape[1] == 1:
        x = np.repeat(x, 2, axis=1)
    x = x[:, :2]
    if sr != SR:
        f = Fraction(SR, sr)
        x = signal.resample_poly(x, f.numerator, f.denominator, axis=0).astype(np.float32)
    # remove DC, trim leading silence (keep 2 ms before onset)
    x = x - x.mean(axis=0, keepdims=True)
    env = np.abs(x).max(axis=1)
    pk = env.max() + 1e-12
    on = np.argmax(env > pk * 0.01)
    st = max(0, on - int(0.002 * SR))
    TRIM[path] = st
    x = x[st:]
    return x


TRIM = {}


def resample_ratio(x, ratio):
    """Pitch-shift by playback-speed ratio (>1 = higher), polyphase quality."""
    if abs(ratio - 1) < 1e-4:
        return x
    f = Fraction(1.0 / ratio).limit_denominator(400)
    return signal.resample_poly(x, f.numerator, f.denominator, axis=0).astype(np.float32)


class Inst:
    """Multi-sample instrument. zones: list of (root_midi, layer, path, loop(start,end)|None)."""

    def __init__(self, name, zones, tune=0.0, sustain=False, gain=1.0):
        self.name = name
        self.zones = zones
        self.tune = tune
        self.sustain = sustain
        self.gain = gain
        self.layers = sorted(set(z[1] for z in zones))
        self.used = set()

    def pick(self, midi, layer=None):
        zs = self.zones
        if layer is not None and self.layers:
            # nearest available layer
            lay = min(self.layers, key=lambda l: abs(l - layer))
            zs = [z for z in zs if z[1] == lay]
        # prefer shifting down slightly over up (sounds more natural)
        return min(zs, key=lambda z: abs(z[0] - midi) + (0.3 if z[0] < midi else 0))

    def note(self, midi, dur=None, layer=None, cents=0.0, release=0.3, attack=0.0, start_off=0.0):
        root, lay, path, loop = self.pick(midi, layer)
        self.used.add(path)
        x = load(path)
        if loop is not None:
            loop = (loop[0], loop[1], TRIM.get(path, 0))
        if start_off > 0:
            x = x[int(start_off * SR):]
        ratio = 2 ** ((midi - root + (cents + self.tune) / 100.0) / 12.0)
        y = resample_ratio(x, ratio)
        if dur is not None:
            n = int(dur * SR)
            if n > len(y) * 0.7 and self.sustain:
                y = extend(y, n, loop, ratio)
            m = min(len(y), n + int(release * SR))
            y = y[:m].copy()
            if len(y) > n:  # release fade
                r = len(y) - n
                y[n:] *= (np.cos(np.linspace(0, np.pi / 2, r)) ** 2)[:, None]
        if attack > 0:
            a = min(len(y), int(attack * SR))
            y[:a] *= np.linspace(0, 1, a)[:, None] ** 1.5
        # tiny end fade, de-click
        e = min(len(y), 256)
        y[-e:] *= np.linspace(1, 0, e)[:, None]
        return y * self.gain


def extend(y, n, loop, ratio):
    """Extend a sustained sample to n samples by crossfaded looping of its sustain part."""
    if loop is not None:
        ls, le = int(loop[0] * SR / 44100 / ratio), int(loop[1] * SR / 44100 / ratio)
        ls -= int(loop[2] / ratio); le -= int(loop[2] / ratio)
    else:
        ls, le = int(len(y) * 0.3), int(len(y) * 0.68)
    ls = max(0, min(ls, len(y) - 2))
    le = max(ls + 2, min(le, len(y)))
    seg = y[ls:le]
    L = len(seg)
    xf = min(int(0.25 * L), int(0.4 * SR))
    if L < 2 * xf + 10 or xf < 16:
        out = np.zeros((n, 2), np.float32)
        out[:len(y)] = y[:n]
        return out
    out = [y[:le - xf]]
    total = le - xf
    w = np.sin(np.linspace(0, np.pi / 2, xf))[:, None]
    tail = y[le - xf:le]
    while total < n + SR:
        head = seg[:xf]
        out.append(tail * np.cos(np.linspace(0, np.pi / 2, xf))[:, None] + head * w)
        body = seg[xf:L - xf]
        out.append(body)
        tail = seg[L - xf:]
        total += xf + len(body)
    out.append(tail)
    return np.concatenate(out)[:n + int(2 * SR)]


# ----------------------------------------------------------------------------- instrument defs
def P(*a):
    return os.path.join(DL, *a)


def zones_by_regex(pattern, rx, layer_fn=lambda m: 0, midi_fn=None, loopmap=None, minsize=2000):
    zs = []
    for f in sorted(glob.glob(pattern)):
        if os.path.getsize(f) < minsize:
            continue
        m = re.search(rx, os.path.basename(f))
        if not m:
            continue
        midi = midi_fn(m) if midi_fn else name2midi(m.group('n'))
        zs.append((midi, layer_fn(m), f, loopmap.get(os.path.basename(f)) if loopmap else None))
    return zs


def accordion_loops():
    loops = {}
    sfz = open(P('button-accordion-HN/repo/PRESET Button Accordion HN tuned.sfz')).read()
    for m in re.finditer(r'sample=(.+?\.flac).*?tune=(-?\d+)\s+loop_start=(\d+) loop_end=(\d+)', sfz, re.S):
        loops[m.group(1).strip()] = (int(m.group(3)), int(m.group(4)), int(m.group(2)))
    return loops


# VCSL / VSCO-2 name middle C "C3": measured fundamentals are one octave above the file names.
OCT_FIX = {k: 12 for k in ('harmonium', 'harmonium_drone', 'handchimes', 'tubular', 'vibes_bowed', 'glass', 'psaltery',
                           'tuba', 'tuba_stac', 'trombone', 'horn', 'contrabass', 'harmonica', 'glock')}
AUTOTUNE = {'harmonium', 'harmonium_drone', 'vibes_bowed', 'glass', 'psaltery', 'tuba', 'trombone', 'horn',
            'contrabass', 'harmonica'}
TUNE_CACHE = os.path.join(OUT_WAV, 'tune_cache.json')


def lowpeak(x, thr=0.08):
    m = x.mean(axis=1)
    s = m[int(0.2 * SR):int(0.2 * SR) + int(0.8 * SR)]
    if len(s) < 8192:
        s = m[:int(0.8 * SR)]
    s = s * np.hanning(len(s))
    nf = 1 << 19
    S = np.abs(np.fft.rfft(s, nf))
    fr = np.fft.rfftfreq(nf, 1 / SR)
    S = S * ((fr > 25) & (fr < 5000))
    pk = signal.find_peaks(S, height=S.max() * thr, distance=int(15 / (SR / nf)))[0]
    return fr[pk[0]]


def autotune(zs):
    """Correct each zone root by its measured cents (keeps the octave from the name)."""
    try:
        cache = json.load(open(TUNE_CACHE))
    except Exception:
        cache = {}
    out = []
    for root, lay, path, lp in zs:
        if path not in cache:
            f = lowpeak(load(path))
            dev = 12 * np.log2(f / mtof(root))
            frac = dev - 12 * round(dev / 12)
            cache[path] = float(frac) if abs(frac) < 0.6 else 0.0
        out.append((root + cache[path], lay, path, lp))
    json.dump(cache, open(TUNE_CACHE, 'w'), indent=0)
    return out


@functools.lru_cache(maxsize=None)
def I(name):
    ins = _I(name)
    # level calibration: median RMS (first 1.5 s) of the top layer -> -20 dBFS
    top = max(ins.layers) if ins.layers else 0
    rms = []
    for z in ins.zones:
        if z[1] == top:
            x = load(z[2])[:int(1.5 * SR)]
            rms.append(np.sqrt((x ** 2).mean()) + 1e-9)
    ins.gain = db(-20) / float(np.median(rms))
    off = OCT_FIX.get(name, 0)
    if off:
        ins.zones = [(z[0] + off,) + tuple(z[1:]) for z in ins.zones]
    if name in AUTOTUNE:
        ins.zones = autotune(ins.zones)
    return ins


def _I(name):
    """Instrument factory (tunings checked by f0 analysis, see check_tuning())."""
    V = 'VCSL/repo'
    if name == 'accordion':
        loops = accordion_loops()
        zs = []
        for f in sorted(glob.glob(P('button-accordion-HN/repo/Button Accordion HN *.flac'))):
            b = os.path.basename(f)
            nm = b.replace('Button Accordion HN ', '').replace('.flac', '')
            lp = loops.get(b)
            zs.append((name2midi(nm) - 12, 0, f, lp[:2] if lp else None))
        return Inst(name, autotune(zs), sustain=True)
    if name == 'harmonium':
        zs = zones_by_regex(P('euterpea-harmonium/repo/euterpea harmonium/Samples/Harmonium_*.wav'),
                            r'^Harmonium_(?P<n>[A-G]#?\d)\.wav$')
        return Inst(name, zs, sustain=True)
    if name == 'harmonium_drone':
        zs = zones_by_regex(P('euterpea-harmonium/repo/euterpea harmonium/Samples/Harmonium_Drone_*.wav'),
                            r'^Harmonium_Drone_(?P<n>[A-G]#?\d)\.wav$')
        return Inst(name, zs, sustain=True)
    if name == 'piano':  # Francis Bacon player piano, honky-tonk, CC0
        zs = zones_by_regex(P('old-piano-FB/repo/samples/*.flac'), r'^(?P<n>[A-G]#?\d)\.flac$')
        return Inst(name, zs)
    if name == 'celesta':
        zs = zones_by_regex(P('copyist-celesta/repo/samples/*.wav'), r'^(?P<m>\d+)_',
                            midi_fn=lambda m: int(m.group('m')))
        return Inst(name, zs)
    if name == 'glock':
        lay = {'soft': 0, 'medium': 1, 'loud': 2}
        zs = zones_by_regex(P(V, 'Idiophones/Struck Idiophones/Glockenspiel/*.wav'),
                            r'^glock_(?P<l>soft|medium|loud)_(?P<n>[A-G]#?\d)_',
                            layer_fn=lambda m: lay[m.group('l')])
        return Inst(name, zs)
    if name == 'kalimba':
        zs = zones_by_regex(P(V, 'Idiophones/Plucked Idiophones/Kalimba, Kenya/*.wav'),
                            r'_(?P<n>[A-G]#?\d)_k\d+_vl(?P<v>\d)', layer_fn=lambda m: int(m.group('v')))
        return Inst(name, zs)
    if name == 'handchimes':
        zs = zones_by_regex(P(V, 'Idiophones/Struck Idiophones/Hand Chimes/*.wav'), r'^sus_(?P<n>[A-G]#?\d)_')
        return Inst(name, zs)
    if name == 'tubular':
        lay = {'pp': 0, 'p': 1, 'f': 2, 'ff': 3, 'fff': 4}
        zs = zones_by_regex(P(V, 'Idiophones/Struck Idiophones/Tubular Bells 1/*.wav'),
                            r'^chimes_(?P<n>[A-G]#?\d)_(?P<l>pp|p|f|ff|fff)_', layer_fn=lambda m: lay[m.group('l')])
        return Inst(name, zs)
    if name == 'vibes_bowed':
        zs = zones_by_regex(P(V, 'Idiophones/Struck Idiophones/Vibraphone/Bowed/*.wav'), r'_bowed_(?P<n>[A-G]#?\d)_')
        return Inst(name, zs, sustain=True)
    if name == 'glass':
        zs = zones_by_regex(P(V, 'Idiophones/Friction Idiophones/Wine Glasses/Sustains/Slow/*.wav'),
                            r'_(?P<n>[A-G]#?\d)_Slow')
        return Inst(name, zs, sustain=True)
    if name == 'psaltery':
        zs = zones_by_regex(P(V, 'Chordophones/Zithers/Psaltery, Bowed and Plucked/LongBow/*rr1.wav'),
                            r'_(?P<n>[A-G]#?\d)_Main')
        zs += zones_by_regex(P(V, 'Chordophones/Zithers/Psaltery, Bowed and Plucked/LongBow/*rr2.wav'),
                             r'_(?P<n>[A-G]#?\d)_Main')
        return Inst(name, zs, sustain=True)
    if name == 'tuba':
        zs = zones_by_regex(P('VSCO2/repo/Brass/Tuba/sus/*.wav'), r'_sus_(?P<n>[A-G]#?\d)_v(?P<v>\d)',
                            layer_fn=lambda m: int(m.group('v')))
        return Inst(name, zs, sustain=True)
    if name == 'tuba_stac':
        zs = zones_by_regex(P('VSCO2/repo/Brass/Tuba/stac/*rr1*.wav'), r'_stac_(?P<n>[A-G]#?\d)_v(?P<v>\d)',
                            layer_fn=lambda m: int(m.group('v')))
        return Inst(name, zs)
    if name == 'trombone':
        zs = zones_by_regex(P('VSCO2/repo/Brass/OldTrombone/Sustain/*_1.wav'),
                            r'_Sustain_(?P<n>[A-G]#?\d)_v(?P<v>\d)', layer_fn=lambda m: int(m.group('v')))
        return Inst(name, zs, sustain=True)
    if name == 'horn':
        zs = zones_by_regex(P('VSCO2/repo/Brass/F Horn/sus/*.wav'), r'_sus_(?P<n>[A-G]#?\d)_v(?P<v>\d)',
                            layer_fn=lambda m: int(m.group('v')))
        return Inst(name, zs, sustain=True)
    if name == 'contrabass':
        zs = zones_by_regex(P('VSCO2/repo/Strings/Solo Contrabass/SusNV/*.wav'),
                            r'_SusNV_(?P<n>[A-G]#?\d)_v(?P<v>\d)', layer_fn=lambda m: int(m.group('v')))
        return Inst(name, zs, sustain=True)
    if name.startswith('choir_'):  # choir_B_oo, choir_A_ah ...
        _, part, vow = name.split('_')
        lay = {'p': 0, 'mf': 1, 'f': 2}
        zs = zones_by_regex(P('epic-choir/rel/x/samples', part, '%s_%s_*.wav' % (part, vow)),
                            r'_(?P<l>p|mf|f)_(?P<n>[A-G]s?\d)\.wav$', layer_fn=lambda m: lay[m.group('l')])
        return Inst(name, zs, sustain=True)
    if name == 'harmonica':
        zs = zones_by_regex(P(V, 'Aerophones/Free Aerophones/Harmonica-Hohner-Super64/Sustains/Normal/*.wav'),
                            r'_(?P<n>[A-G]#?\d)\.wav$')
        return Inst(name, zs, sustain=True)
    raise KeyError(name)


# ----------------------------------------------------------------------------- unpitched one-shots
def F(rel):
    return P(rel)


PERC = {
    'bd_hit': [F('VCSL/repo/Membranophones/Struck Membranophones/Bass Drum 1/BDrumNew_hit_v%d_rr%d_Sum.wav' % (v, r))
               for v in (2, 3, 5, 7) for r in (1, 2)],
    'bd2': [F('VCSL/repo/Membranophones/Struck Membranophones/Bass Drum 2/bassdrum_hit_%s.wav' % s)
            for s in ('pp1', 'mp1', 'mp2', 'mf1', 'mf2', 'ff')],
    'bd_roll_cresc': [F('VCSL/repo/Membranophones/Struck Membranophones/Bass Drum 2/bassdrum_cresc_med.wav')],
    'vsco_bd': [F('VSCO2/repo/Percussion/BDrumNewhit_v%d_rr%d_Sum.wav' % (v, r)) for v in (3, 5, 6, 7) for r in (1, 2)],
    'frame': sorted(glob.glob(F('VCSL/repo/Membranophones/Struck Membranophones/Frame Drum/HDrumL_Hit_*.wav'))),
    'frame_muted': sorted(glob.glob(F('VCSL/repo/Membranophones/Struck Membranophones/Frame Drum/HDrumL_HitMuted_*.wav'))),
    'timp': sorted(glob.glob(F('VSCO2/repo/Percussion/Timpani/Timpani*_Hit_*.wav'))),
    'timp_roll': sorted(glob.glob(F('VSCO2/repo/Percussion/Timpani/Rolls/*.wav'))),
    'anvil': sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Anvil/*.wav'))),
    'brake': sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Brake Drum/BrakeDrum*_Hammer*.wav'))),
    'brake_yarn': sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Brake Drum/BrakeDrum1_YarnM*.wav'))),
    'brake_bowed': sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Brake Drum/*Bowed*.wav'))),
    'metal': sorted(glob.glob(F('VSCO2/repo/Miscellania Raw/Misc 1/metal_hit*.wav'))),
    'chain': [F('VSCO2/repo/Miscellania Raw/Misc 1/chain_grind.wav')],
    'gong': [F('VSCO2/repo/Percussion/gongHit_%s.wav' % s) for s in ('p', 'mf', 'f', 'fff')],
    'gong_scrape': [F('VSCO2/repo/Percussion/gongscrape_pp.wav'), F('VSCO2/repo/Percussion/gongscrape_mf.wav'),
                    F('VCSL/repo/Idiophones/Struck Idiophones/Gong 1/gong_scrape_mf.wav')],
    'cym_bow': sorted(glob.glob(F('VSCO2/repo/Percussion/susCymb1-bow-*.wav'))) +
               sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Suspended Cymbal 1/susCymb1_bow_*.wav'))),
    'cym_scrape': sorted(glob.glob(F('VSCO2/repo/Percussion/susCymb1-scrape*.wav'))),
    'cym_cresc': sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Suspended Cymbal 1/susCymb1_cresc_*.wav'))),
    'cym_bell': sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Suspended Cymbal 1/susCymb1_hit_bell_*.wav'))),
    'vibraring': sorted(glob.glob(F('VSCO2/repo/Percussion/vibraring*.wav'))),
    'bd_rub': sorted(glob.glob(F('VSCO2/repo/Percussion/bassdrum_rub*.wav'))),
    'nepal': sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Hand Bells, Nepalese/*.wav'))),
    'tubglock': sorted(glob.glob(F('VCSL/repo/Idiophones/Struck Idiophones/Tubular Glockenspiel/*_quiet1.wav'))),
    'vinyl': [F('CC0-Public-Domain-Sounds/files/Micro Pack - Record Fuzzies/Ambient Noise 1.wav'),
              F('CC0-Public-Domain-Sounds/files/Micro Pack - Record Fuzzies/Classic Record Fuzz.wav')],
    'radio_noise': [F('opengameart-sound-effect-8/files/radio-noise-1/radio_noise_loop.wav')],
}
USED_PERC = set()


def perc(kind, idx=None, rng=None, pitch=0.0, dur=None):
    lst = PERC[kind]
    if idx is None:
        idx = (rng or np.random).randint(len(lst))
    path = lst[idx % len(lst)]
    USED_PERC.add(path)
    x = load(path)
    x = x * (0.5 / (np.abs(x).max() + 1e-9))
    if pitch:
        x = resample_ratio(x, 2 ** (pitch / 12.0))
    if dur is not None:
        n = int(dur * SR)
        x = x[:n].copy()
        f = min(len(x), int(0.05 * SR))
        x[-f:] *= np.linspace(1, 0, f)[:, None]
    return x


# ----------------------------------------------------------------------------- DSP helpers
def db(x):
    return 10 ** (x / 20.0)


def bq(x, kind, f, q=0.707, gain_db=0.0):
    """RBJ biquad on (n,2) array."""
    w0 = 2 * np.pi * f / SR
    al = np.sin(w0) / (2 * q)
    A = 10 ** (gain_db / 40)
    c = np.cos(w0)
    if kind == 'lp':
        b = [(1 - c) / 2, 1 - c, (1 - c) / 2]; a = [1 + al, -2 * c, 1 - al]
    elif kind == 'hp':
        b = [(1 + c) / 2, -(1 + c), (1 + c) / 2]; a = [1 + al, -2 * c, 1 - al]
    elif kind == 'bp':
        b = [al, 0, -al]; a = [1 + al, -2 * c, 1 - al]
    elif kind == 'peak':
        b = [1 + al * A, -2 * c, 1 - al * A]; a = [1 + al / A, -2 * c, 1 - al / A]
    elif kind == 'lshelf':
        sq = 2 * np.sqrt(A) * al
        b = [A * ((A + 1) - (A - 1) * c + sq), 2 * A * ((A - 1) - (A + 1) * c), A * ((A + 1) - (A - 1) * c - sq)]
        a = [(A + 1) + (A - 1) * c + sq, -2 * ((A - 1) + (A + 1) * c), (A + 1) + (A - 1) * c - sq]
    elif kind == 'hshelf':
        sq = 2 * np.sqrt(A) * al
        b = [A * ((A + 1) + (A - 1) * c + sq), -2 * A * ((A - 1) + (A + 1) * c), A * ((A + 1) + (A - 1) * c - sq)]
        a = [(A + 1) - (A - 1) * c + sq, 2 * ((A - 1) - (A + 1) * c), (A + 1) - (A - 1) * c - sq]
    else:
        raise ValueError(kind)
    b = np.array(b) / a[0]; a = np.array(a) / a[0]
    return signal.lfilter(b, a, x, axis=0).astype(np.float32)


def pan(x, p):
    """p in [-1,1], constant power; keeps stereo width of stereo samples (balance)."""
    th = (p + 1) * np.pi / 4
    g = np.array([np.cos(th), np.sin(th)]) * np.sqrt(2)
    return x * g[None, :]


def width(x, w):
    m = (x[:, 0] + x[:, 1]) * 0.5
    s = (x[:, 0] - x[:, 1]) * 0.5 * w
    return np.stack([m + s, m - s], axis=1)


def sat(x, drive=1.5):
    return (np.tanh(x * drive) / np.tanh(drive)).astype(np.float32)


@functools.lru_cache(maxsize=None)
def make_ir(rt60=3.5, predelay=0.02, bright=6000.0, seed=1, er=True, damp_lo=1.0):
    """Synthetic stereo hall IR: decorrelated noise, frequency-dependent decay (3 bands), early reflections."""
    rng = np.random.RandomState(seed)
    n = int((rt60 * 1.25 + predelay) * SR)
    t = np.arange(n) / SR
    out = np.zeros((n, 2), np.float32)
    bands = [(0, 300, rt60 * 1.15 * damp_lo), (300, 3000, rt60), (3000, 20000, rt60 * 0.45)]
    for ch in range(2):
        noise = rng.randn(n).astype(np.float32)
        acc = np.zeros(n, np.float32)
        for lo, hi, rt in bands:
            if lo == 0:
                b, a = signal.butter(2, hi / (SR / 2), 'low')
            elif hi >= 20000:
                b, a = signal.butter(2, lo / (SR / 2), 'high')
            else:
                b, a = signal.butter(2, [lo / (SR / 2), hi / (SR / 2)], 'band')
            acc += signal.lfilter(b, a, noise) * np.exp(-6.91 * t / rt)
        # smooth onset (diffuse build-up)
        acc *= 1 - np.exp(-t / 0.012)
        out[:, ch] = acc
    out = bq(out, 'lp', bright, 0.6)
    pd = int(predelay * SR)
    out = np.concatenate([np.zeros((pd, 2), np.float32), out])[:n]
    if er:
        for k in range(14):
            d = int((predelay * 0.4 + rng.uniform(0.004, predelay + 0.06)) * SR)
            g = rng.uniform(0.15, 0.5) * np.exp(-k * 0.12)
            if d < n:
                out[d, k % 2] += g * np.max(np.abs(out)) * 0.6
    out /= np.sqrt((out ** 2).sum(axis=0).mean())
    return out


def reverb(x, rt60=3.5, predelay=0.02, bright=6000.0, seed=1, hp=120.0):
    ir = make_ir(rt60, predelay, bright, seed)
    xin = bq(x, 'hp', hp) if hp else x
    y = np.stack([signal.fftconvolve(xin[:, 0], ir[:, 0]), signal.fftconvolve(xin[:, 1], ir[:, 1])], axis=1)
    return y.astype(np.float32)


class Mix:
    """Circular multitrack: everything placed past the end wraps into the start (seamless loop)."""

    def __init__(self, length, loop=True):
        self.L = int(round(length * SR))
        self.loop = loop
        self.buses = {}

    def bus(self, name):
        if name not in self.buses:
            self.buses[name] = np.zeros((self.L + 30 * SR, 2), np.float32)
        return self.buses[name]

    def add(self, busname, x, t, gain=1.0, p=0.0):
        b = self.bus(busname)
        i = int(round(t * SR)) % self.L if self.loop else int(round(t * SR))
        if p:
            x = pan(x, p)
        x = x * gain
        n = len(x)
        if i + n > len(b):
            n = len(b) - i
        b[i:i + n] += x[:n]

    def fold(self, x):
        if not self.loop:
            return x
        y = x[:self.L].copy()
        rest = x[self.L:]
        k = 0
        while len(rest) > 0:
            m = min(len(rest), self.L)
            y[:m] += rest[:m]
            rest = rest[m:]
            k += 1
        return y

    def render(self, proc):
        """proc: dict bus -> function(x)->x (dry processing + reverb sends inside). returns folded stereo."""
        acc = None
        for name, x in self.buses.items():
            y = proc[name](x) if name in proc else x
            if acc is None:
                acc = np.zeros((max(len(y), self.L + 30 * SR), 2), np.float32)
            if len(y) > len(acc):
                acc = np.concatenate([acc, np.zeros((len(y) - len(acc), 2), np.float32)])
            acc[:len(y)] += y
        if self.loop:
            return self.fold(acc)
        # trim trailing silence
        env = np.abs(acc).max(axis=1)
        last = np.nonzero(env > 1e-5)[0]
        return acc[:last[-1] + 1] if len(last) else acc


def wetdry(x, dry=1.0, wet=0.5, **rv):
    w = reverb(x, **rv)
    out = np.zeros((max(len(x), len(w)), 2), np.float32)
    out[:len(x)] += x * dry
    out[:len(w)] += w * wet
    return out


# ----------------------------------------------------------------------------- loudness
def kweight(x, sr=SR):
    # BS.1770 pre-filter + RLB (coefficients for 48 kHz)
    b1 = [1.53512485958697, -2.69169618940638, 1.19839281085285]
    a1 = [1.0, -1.69065929318241, 0.73248077421585]
    b2 = [1.0, -2.0, 1.0]
    a2 = [1.0, -1.99004745483398, 0.99007225036621]
    return signal.lfilter(b2, a2, signal.lfilter(b1, a1, x, axis=0), axis=0)


def lufs_i(x):
    y = kweight(x.astype(np.float64))
    blk, hop = int(0.4 * SR), int(0.1 * SR)
    ms = []
    for i in range(0, len(y) - blk, hop):
        ms.append((y[i:i + blk] ** 2).mean(axis=0).sum())
    ms = np.array(ms) + 1e-15
    l = -0.691 + 10 * np.log10(ms)
    g = ms[l > -70]
    if len(g) == 0:
        return -99
    rel = -0.691 + 10 * np.log10(g.mean()) - 10
    g2 = ms[(l > -70) & (l > rel)]
    return -0.691 + 10 * np.log10(g2.mean())


def true_peak_db(x):
    y = signal.resample_poly(x, 4, 1, axis=0)
    return 20 * np.log10(np.abs(y).max() + 1e-12)


def master(x, target_lufs, tp_max=-1.2, loop=True, soft_ceiling=None):
    """Gain to target LUFS. If the true peak would pass tp_max, apply a gentle, slow peak *compressor*
    only on the few peaks (no brickwall); finally scale so TP <= tp_max even if LUFS ends up lower."""
    g = db(target_lufs - lufs_i(x))
    y = x * g
    tp = true_peak_db(y)
    if tp > tp_max:
        # soft knee peak taming: smooth gain envelope (5 ms attack, 250 ms release), max ~4 dB
        env = np.abs(y).max(axis=1)
        thr = db(tp_max - 3.0)
        need = np.maximum(env / thr, 1.0)
        gr = 1.0 / need ** 0.6
        gr = np.maximum(gr, db(-4.0))
        # smooth: min-filter then one-pole
        from scipy.ndimage import minimum_filter1d
        gr = minimum_filter1d(gr, int(0.005 * SR))
        a = np.exp(-1 / (0.25 * SR))
        gr = signal.lfilter([1 - a], [1, -a], gr[::-1])[::-1]
        gr = signal.lfilter([1 - a], [1, -a], gr)
        y = y * gr[:, None].astype(np.float32)
        y *= db(target_lufs - lufs_i(y))
        tp = true_peak_db(y)
        if tp > tp_max:
            y *= db(tp_max - tp)
    return y.astype(np.float32)


def write(name, x, loop):
    wav = os.path.join(OUT_WAV, name + '.wav')
    sf.write(wav, x, SR, subtype='FLOAT')
    ogg = os.path.join(OUT_OGG, name + '.ogg')
    subprocess.run(['ffmpeg', '-y', '-v', 'error', '-i', wav, '-c:a', 'libvorbis', '-q:a', '6', '-ar', str(SR), ogg],
                   check=True)
    return ogg


def ebur(path):
    r = subprocess.run(['ffmpeg', '-hide_banner', '-nostats', '-i', path, '-af', 'ebur128=peak=true', '-f', 'null', '-'],
                       capture_output=True, text=True).stderr
    I_ = float(re.findall(r'I:\s+(-?[\d.]+) LUFS', r)[-1])
    LRA = float(re.findall(r'LRA:\s+(-?[\d.]+) LU', r)[-1])
    TP = float(re.findall(r'Peak:\s+(-?[\d.inf]+) dBFS', r)[-1])
    st = [float(v) for v in re.findall(r'S:\s*(-?[\d.]+)', r)]
    return dict(I=I_, LRA=LRA, TP=TP, Smax=max(st) if st else None)


def seam_check(path, L_expected=None):
    """Decode OGG and compare the jump at the loop seam with typical sample-to-sample jumps."""
    x, sr = sf.read(path, always_2d=True)
    d = np.abs(np.diff(x, axis=0)).max(axis=1)
    seam = np.abs(x[0] - x[-1]).max()
    hf = lambda seg: np.sqrt((np.diff(seg, axis=0) ** 2).mean())
    w = int(0.01 * sr)
    ratio = hf(np.concatenate([x[-w:], x[:w]])) / (0.5 * (hf(x[-2 * w:]) + hf(x[:2 * w])) + 1e-12)
    return dict(seam_jump=float(seam), p99_jump=float(np.percentile(d, 99.9)), hf_ratio=float(ratio),
                dur=len(x) / sr)


def spectro(name, x):
    import matplotlib
    matplotlib.use('Agg')
    import matplotlib.pyplot as plt
    m = x.mean(axis=1)
    f, t, S = signal.spectrogram(m, SR, nperseg=4096, noverlap=3072)
    fig, ax = plt.subplots(2, 1, figsize=(14, 7), gridspec_kw={'height_ratios': [3, 1]})
    ax[0].pcolormesh(t, f, 10 * np.log10(S + 1e-14), vmin=-140, vmax=-40, shading='auto', cmap='magma')
    ax[0].set_yscale('symlog', linthresh=200); ax[0].set_ylim(30, 20000); ax[0].set_title(name)
    tt = np.arange(len(m)) / SR
    ax[1].plot(tt[::50], 20 * np.log10(np.abs(m[::50]) + 1e-6), lw=0.3); ax[1].set_ylim(-80, 0)
    fig.tight_layout(); fig.savefig(os.path.join(PNG, name + '.png'), dpi=70); plt.close(fig)


# ----------------------------------------------------------------------------- tuning diagnostics
def f0_est(x, fmin=25, fmax=2500):
    m = x.mean(axis=1)
    seg = m[int(0.15 * len(m)):int(0.15 * len(m)) + int(0.5 * SR)]
    if len(seg) < 4096:
        seg = m[:int(0.5 * SR)]
    seg = seg * np.hanning(len(seg))
    nfft = 1 << 20
    S = np.abs(np.fft.rfft(seg, nfft))
    fr = np.fft.rfftfreq(nfft, 1 / SR)
    # harmonic product spectrum
    hps = np.log(S + 1e-9)
    for h in (2, 3):
        dec = S[::h]
        hps[:len(dec)] += np.log(dec + 1e-9)
    sel = (fr > fmin) & (fr < fmax)
    return fr[sel][np.argmax(hps[sel])]


def check_tuning(names):
    for nm in names:
        ins = I(nm)
        devs = []
        for root, lay, path, lp in ins.zones[::max(1, len(ins.zones) // 6)]:
            f = f0_est(load(path))
            dev = 12 * np.log2(f / mtof(root))
            devs.append(round(dev, 2))
        print(nm, len(ins.zones), 'semitone deviation (est - named):', devs)




# ============================================================================= composition helpers
def circ(fn, x, loop, pre=3.0):
    """Apply a stateful filter chain to a circular (looping) signal without a seam."""
    if not loop:
        return fn(x)
    k = min(len(x), int(pre * SR))
    y = fn(np.concatenate([x[-k:], x]))
    return y[k:k + len(x)]


def envelope(points, n):
    """points: [(t_sec, gain_db), ...] -> per-sample linear gain (n samples)."""
    t = np.arange(n) / SR
    pts = np.array(points, dtype=float)
    return db(np.interp(t, pts[:, 0], pts[:, 1])).astype(np.float32)


def wow(x, L, depth_ms=0.5, cycles=(37, 3), flutter_ms=0.05, loop=True):
    """Tape wow/flutter as a modulated delay. Rates are whole cycles per loop (seamless)."""
    n = len(x)
    T = L / SR
    t = np.arange(n) / SR
    d = depth_ms * 1e-3 * SR * (0.6 * np.sin(2 * np.pi * cycles[1] * t / T) + 0.4 * np.sin(2 * np.pi * cycles[0] * t / T + 1.3))
    d += flutter_ms * 1e-3 * SR * np.sin(2 * np.pi * round(T * 6.3) * t / T)
    pos = np.arange(n) - d - depth_ms * 2e-3 * SR
    out = np.zeros_like(x)
    for c in range(2):
        if loop:
            out[:, c] = np.interp(pos % n, np.arange(n + 1), np.concatenate([x[:, c], x[:1, c]]))
        else:
            out[:, c] = np.interp(pos, np.arange(n), x[:, c], left=0, right=0)
    return out


class Song:
    def __init__(self, bpm, beats_per_bar, bars, loop=True, extra=0.0, seed=1):
        self.bpm, self.bpb, self.bars = bpm, beats_per_bar, bars
        self.spb = 60.0 / bpm
        self.length = bars * beats_per_bar * self.spb + extra
        self.mix = Mix(self.length, loop)
        self.loop = loop
        self.rng = np.random.RandomState(seed)

    def t(self, bar, beat=0.0):
        """bar is 1-based, beat 0-based."""
        return ((bar - 1) * self.bpb + beat) * self.spb

    def hum(self, ms=8):
        return self.rng.uniform(-ms, ms) * 1e-3

    def add(self, bus, x, t, gain_db=0.0, p=0.0):
        self.mix.add(bus, x, max(0.0, t) if not self.loop else t, db(gain_db), p)


def mbox(song, bus, midi, t, vel=0.0, p=0.0, detune=12.0, ring=2.5):
    """Music-box voice: celesta (N. Bickford, CC0) an octave up, plus a soft glockenspiel tine layer, detuned."""
    c = song.rng.uniform(-detune, detune)
    x = I('celesta').note(midi, dur=ring, cents=c, release=0.6)
    x = bq(x, 'hp', 400)
    song.add(bus, x, t + song.hum(6), vel, p)
    g = I('glock').note(midi, dur=ring * 0.6, layer=0, cents=c + song.rng.uniform(-6, 6), release=0.3)
    song.add(bus, g, t + song.hum(3), vel - 13, p)


def chord(song, bus, inst, notes, t, dur, gain_db=0.0, layer=None, attack=0.2, release=0.6, p=0.0, spread=0.6,
          cents=6.0, stagger=0.0):
    k = len(notes)
    for i, m in enumerate(notes):
        pp = p + (spread * (i / (k - 1) - 0.5) if k > 1 else 0)
        x = I(inst).note(m, dur=dur, layer=layer, attack=attack, release=release,
                         cents=song.rng.uniform(-cents, cents))
        song.add(bus, x, t + i * stagger + song.hum(10), gain_db - 2.5 * np.log2(k), pp)


def bellows(x, period, depth_db=2.5, phase=0.0):
    n = len(x)
    t = np.arange(n) / SR
    g = db(depth_db * 0.5 * (np.sin(2 * np.pi * t / period + phase) - 1))
    return x * g[:, None].astype(np.float32)


def finish(name, song_or_mix, proc, target, loop, tp=-1.2, png=True, maxlen=None):
    mix = song_or_mix.mix if hasattr(song_or_mix, 'mix') else song_or_mix
    if loop:
        # fold every bus to loop length first so circular processing is seamless
        for k in list(mix.buses):
            mix.buses[k] = mix.fold(mix.buses[k])
    if os.environ.get('STEMS'):
        for k, x in mix.buses.items():
            yk = proc[k](x) if k in proc else x
            print('   stem %-8s LUFS %.1f' % (k, lufs_i(yk[:mix.L] if loop else yk)))
    y = mix.render(proc)
    if loop:
        y = y[:mix.L]
    if maxlen and len(y) > int(maxlen * SR):
        y = y[:int(maxlen * SR)].copy()
        f = int(2.5 * SR)
        y[-f:] *= (np.linspace(1, 0, f) ** 2)[:, None]
    y = bq(y, 'hp', 28) if not loop else circ(lambda z: bq(z, 'hp', 28), y, True)
    y = master(y, target, tp)
    if not loop:
        f = min(len(y), int(0.02 * SR))
        y[-f:] *= np.linspace(1, 0, f)[:, None]
    ogg = write(name, y, loop)
    m = ebur(ogg)
    info = dict(name=name, dur=round(len(y) / SR, 2), loop=loop, **m)
    if loop:
        info.update(seam_check(ogg))
    if png:
        spectro(name, y)
    print(json.dumps(info))
    REPORT[name] = info
    return y


REPORT = {}

# ============================================================================= THEME (D minor)
# Signature motif A-D-E-F (kept from v1). Melody in (midi, beats) ; None = rest.
THEME_A = [  # 8 bars of 4/4
    ('A4', 1), ('D5', 1), ('E5', 1), ('F5', 1),
    ('E5', 1.5), ('D5', .5), ('C#5', 1), ('A4', 1),
    ('Bb4', 1), ('A4', 1), ('G4', 1), ('F4', 1),
    ('E4', 2), (None, 1), ('A4', 1),
    ('A4', 1), ('D5', 1), ('E5', 1), ('F5', 1),
    ('G5', 1.5), ('F5', .5), ('E5', 1), ('D5', 1),
    ('Bb4', 1.5), ('A4', .5), ('G4', 1), ('E4', 1),
    ('D4', 3), (None, 1),
]
THEME_B = [
    ('F5', 1), ('E5', 1), ('D5', 1), ('C5', 1),
    ('Bb4', 2), ('D5', 1), ('Bb4', 1),
    ('A4', 1), ('G4', 1), ('F4', 1), ('E4', 1),
    ('F4', 1), ('G4', 1), ('A4', 2),
    ('Bb4', 1), ('A4', 1), ('G4', 1), ('F4', 1),
    ('Eb5', 2), ('D5', 1), ('C#5', 1),
    ('D5', 1), ('A4', 1), ('F4', 1), ('E4', 1),
    ('D4', 3), (None, 1),
]
CH_A = [['D', 'F', 'A'], ['C#', 'E', 'A'], ['Bb', 'D', 'G'], ['C#', 'E', 'A'],
        ['D', 'F', 'A'], ['Bb', 'D', 'G'], ['G', 'Bb', 'E'], ['D', 'F', 'A']]
ROOT_A = ['D', 'A', 'G', 'A', 'D', 'G', 'A', 'D']
CH_B = [['Bb', 'D', 'F'], ['Bb', 'D', 'G'], ['A', 'D', 'F'], ['A', 'C', 'F'],
        ['Bb', 'D', 'G'], ['G', 'Bb', 'Eb'], ['A', 'D', 'F'], ['A', 'D', 'F']]
ROOT_B = ['Bb', 'G', 'F', 'F', 'G', 'Eb', 'A', 'D']


def pc(nm):
    return NOTE_IDX[nm[0]] + (1 if '#' in nm else -1 if (len(nm) > 1 and nm[1] == 'b') else 0)


def voicing(names, low=N('D4')):
    """Close voicing at or above `low`."""
    out = []
    prev = low - 1
    for nm in names:
        m = pc(nm) + 12 * ((prev + 1 - pc(nm) + 11) // 12)
        if m <= prev:
            m += 12
        out.append(m)
        prev = m
    return out


def root_at(nm, octave_low):
    m = pc(nm)
    while m < octave_low:
        m += 12
    return m


def melody_events(mel, start_bar, bpb=4):
    """-> list of (bar, beat, midi, dur_beats)"""
    ev = []
    pos = 0.0
    for nm, d in mel:
        if nm is not None:
            bar = start_bar + int(pos // bpb)
            ev.append((bar, pos % bpb, name2midi(nm.replace('Bb', 'A#').replace('Eb', 'D#')), d))
        pos += d
    return ev


# ============================================================================= CUES
def std_proc(song, specs):
    """specs: bus -> dict(hp, lp, wow, rt, wet, dry, pre, bright, width, sat)"""
    L = song.mix.L
    loop = song.loop

    def mk(sp):
        def f(x):
            def chain(z):
                if sp.get('hp'):
                    z = bq(z, 'hp', sp['hp'])
                if sp.get('lp'):
                    z = bq(z, 'lp', sp['lp'], 0.6)
                if sp.get('peak'):
                    for fr, g, q in sp['peak']:
                        z = bq(z, 'peak', fr, q, g)
                if sp.get('sat'):
                    z = sat(z, sp['sat'])
                return z
            y = circ(chain, x, loop) * db(sp.get('gain', 0.0))
            if sp.get('wow'):
                y = wow(y, L, depth_ms=sp['wow'], loop=loop)
            if sp.get('width') is not None:
                y = width(y, sp['width'])
            if sp.get('env') is not None:
                y = y * sp['env'][:len(y), None] if len(sp['env']) >= len(y) else y
            return wetdry(y, dry=sp.get('dry', 1.0), wet=sp.get('wet', 0.4), rt60=sp.get('rt', 3.5),
                          predelay=sp.get('pre', 0.03), bright=sp.get('bright', 6000), seed=sp.get('seed', 1),
                          hp=sp.get('rvhp', 150))
        return f
    return {k: mk(v) for k, v in specs.items()}


def vinyl_bed(song, bus, lufs=-46.0, idx=0):
    """Real vinyl surface noise (Record Fuzzies, CC0), tiled across the loop with crossfades."""
    x = perc('vinyl', 0)[int(1.5 * SR):int(13.5 * SR)]  # steady part only (skip needle drop)
    x = bq(bq(x, 'hp', 300), 'lp', 6000)
    x = x * db(lufs - lufs_i(x))
    gain_db = 0.0
    seg = len(x) - SR
    t = 0.0
    while t < song.length:
        y = x.copy()
        f = int(0.5 * SR)
        y[:f] *= np.linspace(0, 1, f)[:, None]
        y[-f:] *= np.linspace(1, 0, f)[:, None]
        song.add(bus, y, t, gain_db)
        t += (len(x) - f) / SR


def cue_menu():
    s = Song(63, 4, 36, loop=True, seed=11)
    T = s.t
    # --- harmonium drone D2 + A2 for the whole loop, breathing (bellows) per 2 bars
    for b in range(1, 37, 4):
        dur = 4 * 4 * s.spb
        for m, g in ((N('D2'), -6), (N('A2'), -10)):
            x = I('harmonium').note(m, dur=dur + 1.0, attack=1.2, release=1.5, cents=s.rng.uniform(-4, 4))
            x = bellows(x, 2 * 4 * s.spb, 3.0, s.rng.uniform(0, 6))
            s.add('drone', x, T(b) - 0.6, g, -0.15 if m == N('D2') else 0.2)
    # --- intro fragments (bars 1-4) on music box
    for bar, beat, nm in ((1, 0, 'A5'), (1, 1, 'D6'), (1, 2, 'E6'), (1, 3, 'F6'),
                          (3, 0, 'E6'), (3, 1.5, 'D6'), (3, 2, 'C#6'), (3, 3, 'A5'), (4, 2, 'D5')):
        mbox(s, 'mbox', N(nm), T(bar, beat), -2, p=0.25)
    s.add('fx', perc('vibraring', 0), T(1), -18, -0.4)
    # --- bars 5-12: theme A on music box (+12), accordion chords
    for bar, beat, m, d in melody_events(THEME_A, 5):
        mbox(s, 'mbox', m + 12, T(bar, beat), 0, p=0.2)
    for i, ch in enumerate(CH_A):
        b = 5 + i
        x_notes = voicing(ch, N('D4'))
        chord(s, 'acc', 'accordion', x_notes, T(b), 4 * s.spb - 0.1, -15, attack=0.35, release=0.8, p=-0.25)
        if i % 2 == 0:
            r = root_at(ROOT_A[i], N('D2'))
            s.add('piano', I('piano').note(r, dur=4 * s.spb, release=1.5), T(b) + s.hum(), -10, -0.3)
            s.add('piano', I('piano').note(r + 12, dur=4 * s.spb, release=1.5), T(b) + 0.03, -16, -0.3)
    # --- bars 13-20: theme B on accordion (melody), music box broken chords, choir + tuba roots
    for bar, beat, m, d in melody_events(THEME_B, 13):
        x = I('accordion').note(m, dur=d * s.spb * 0.95, attack=0.06, release=0.35, cents=s.rng.uniform(-4, 4))
        s.add('acc', x, T(bar, beat) + s.hum(), -3, 0.05)
    for i, ch in enumerate(CH_B):
        b = 13 + i
        v = voicing(ch, N('D5'))
        for k, beat in enumerate((0, 1.5, 3)):
            mbox(s, 'mbox', v[k % 3] + 12, T(b, beat), -9, p=0.45)
        r = root_at(ROOT_B[i], N('A2'))
        s.add('low', I('choir_B_oo').note(r, dur=4 * s.spb, layer=0, attack=0.8, release=1.2), T(b) - 0.2, -8, -0.1)
        s.add('low', I('tuba').note(r - 12, dur=4 * s.spb * 0.9, layer=1, attack=0.5, release=1.0), T(b), -12, 0.1)
    # --- bars 21-28: theme A on tuba (low, alone and sad), accordion pads, music box answers
    for bar, beat, m, d in melody_events(THEME_A, 21):
        x = I('tuba').note(m - 24, dur=d * s.spb * 0.92, layer=2, attack=0.04, release=0.5)
        s.add('low', x, T(bar, beat) + s.hum(), -3, 0.0)
    for i, ch in enumerate(CH_A):
        b = 21 + i
        chord(s, 'acc', 'accordion', voicing(ch, N('F4')), T(b), 4 * s.spb, -19, attack=0.8, release=1.0, p=0.3)
        if i in (1, 3, 5):
            frag = [m for (bar, beat, m, d) in melody_events(THEME_A, 21) if bar == b][:3]
            for k, m in enumerate(frag):
                mbox(s, 'mbox', m + 24, T(b, 2 + k * 0.5), -10, p=-0.5, detune=20)
    s.add('fx', perc('cym_bow', 1), T(21) - 1.0, -26, 0.5)
    for b in (21, 25):
        s.add('low', I('choir_A_oo').note(N('A4'), dur=8 * s.spb, layer=0, attack=2.0, release=2.0), T(b), -20, -0.4)
    # --- bars 29-36: theme B on music box solo over drone, thinning out
    ev = melody_events(THEME_B, 29)
    for j, (bar, beat, m, d) in enumerate(ev):
        mbox(s, 'mbox', m + 12, T(bar, beat), -1 - 4 * (bar >= 34), p=0.15, detune=16)
    for i, b in enumerate((29, 31, 33)):
        r = root_at(ROOT_B[2 * i], N('D2'))
        s.add('piano', I('piano').note(r + 12, dur=6 * s.spb, release=2.0), T(b), -14, -0.35)
    s.add('fx', perc('vibraring', 1), T(35), -20, 0.4)
    vinyl_bed(s, 'vinyl', -44)
    proc = std_proc(s, {
        'drone': dict(hp=50, lp=3500, rt=4.0, wet=0.45, dry=0.8, gain=-2),
        'mbox': dict(gain=-13, hp=350, lp=9000, wow=0.35, rt=4.8, wet=0.7, dry=0.75, pre=0.04, peak=[(2500, 2, 1)]),
        'acc': dict(hp=90, lp=6000, wow=0.2, rt=4.0, wet=0.5, dry=0.8, pre=0.03),
        'low': dict(gain=8, hp=35, lp=5000, rt=4.2, wet=0.5, dry=0.85),
        'piano': dict(gain=1, hp=40, lp=5000, wow=0.25, rt=4.5, wet=0.6, dry=0.7),
        'fx': dict(gain=6, hp=150, rt=5.0, wet=0.8, dry=0.5),
        'vinyl': dict(hp=300, lp=6000, rt=1.0, wet=0.0, dry=1.0, width=0.6),
    })
    proc['vinyl'] = lambda x: width(x, 0.6)
    return finish('nb_mus_menu', s, proc, -22.0, True)


def far_mbox(s, bus, notes, t0, step, vel=-4, p=0.0):
    for k, nm in enumerate(notes):
        if nm:
            mbox(s, bus, N(nm), t0 + k * step + s.rng.uniform(-0.05, 0.05), vel, p=p, detune=25, ring=3.0)


def cue_explore():
    s = Song(60, 4, 36, loop=True, seed=23)
    L = s.length
    # harmonium drone layers: long overlapping swells (D2 core, A1 / Eb2 colours)
    plan = [(0, N('D2'), 40, -4), (30, N('D2'), 44, -4), (64, N('D2'), 44, -4), (100, N('D2'), 50, -4),
            (12, N('A1'), 30, -9), (52, N('D#2'), 22, -12), (80, N('A1'), 26, -9), (118, N('D#2'), 20, -13),
            (20, N('D3'), 18, -16), (90, N('D3'), 16, -16)]
    for t0, m, d, g in plan:
        x = I('harmonium').note(m, dur=d, attack=6.0, release=8.0, cents=s.rng.uniform(-6, 6))
        x = bellows(x, s.rng.uniform(7, 11), 4.0, s.rng.uniform(0, 6))
        s.add('drone', x, t0, g, s.rng.uniform(-0.4, 0.4))
    # contrabass sustain, very low, sul tasto feeling (lowpassed)
    for t0 in (8, 70, 122):
        x = I('contrabass').note(N('D2'), dur=14, layer=1, attack=3.0, release=4.0)
        s.add('low', x, t0, -10, -0.2)
    # bowed metal: vibraphone bowed and wine glass, minor-second rub D/Eb
    for t0, nm, inst, g, p in ((18, 'D4', 'vibes_bowed', -12, -0.5), (21, 'D#4', 'vibes_bowed', -16, 0.5),
                               (58, 'A4', 'vibes_bowed', -14, 0.3), (96, 'D5', 'glass', -18, -0.6),
                               (99, 'D#5', 'glass', -22, 0.6), (128, 'E4', 'vibes_bowed', -16, 0.0),
                               (40, 'F5', 'psaltery', -22, 0.7)):
        x = I(inst).note(N(nm), dur=9, attack=2.5, release=4.0, cents=s.rng.uniform(-15, 15))
        s.add('metal', x, t0, g, p)
    # metal textures (real): bowed cymbal, bowed brake drum, gong scrape, chain grind - all far
    for t0, k, i, g, p in ((5, 'cym_bow', 0, -14, 0.6), (33, 'brake_bowed', 0, -12, -0.7), (47, 'gong_scrape', 0, -12, 0.2),
                           (76, 'cym_bow', 3, -15, -0.5), (88, 'chain', 0, -20, 0.8), (110, 'brake_bowed', 1, -13, 0.5),
                           (135, 'gong_scrape', 2, -16, -0.3)):
        s.add('fx', perc(k, i), t0, g, p)
    s.add('fx', perc('bd_rub', 0, pitch=-5), 62, -10, 0.0)
    s.add('fx', perc('bd_rub', 2, pitch=-5), 116, -12, 0.0)
    # music box very far away, motif fragments
    far_mbox(s, 'mbox', ['A5', 'D6', 'E6', 'F6'], 26.0, 1.1, -2, -0.3)
    far_mbox(s, 'mbox', ['E6', None, 'D6', 'C#6'], 68.0, 1.3, -6, 0.4)
    far_mbox(s, 'mbox', ['A5', 'D6', 'E6'], 104.0, 1.6, -4, 0.1)
    far_mbox(s, 'mbox', ['F6', None, None, 'E6', None, 'D#6'], 131.0, 0.9, -8, -0.5)
    # far wordless voices
    for t0, nm, g in ((44, 'A3', -14), (106, 'D3', -14)):
        x = I('choir_B_oo').note(N(nm), dur=10, layer=0, attack=3.5, release=4)
        s.add('voice', x, t0, g, 0.0)
    proc = std_proc(s, {
        'drone': dict(hp=40, lp=1800, rt=5.0, wet=0.5, dry=0.8,
                      env=envelope([(0, 0), (42, 0), (50, -11), (57, -11), (64, 0), (84, 0), (90, -13), (98, -13),
                                    (106, 0), (144, 0)], s.mix.L)),
        'low': dict(gain=10, hp=30, lp=700, rt=4.0, wet=0.4, dry=0.8),
        'metal': dict(hp=200, lp=7000, rt=6.0, wet=0.8, dry=0.5, pre=0.05),
        'fx': dict(gain=-8, hp=120, lp=6000, rt=6.5, wet=0.9, dry=0.35, pre=0.06, seed=3),
        'mbox': dict(gain=-14, hp=500, lp=4500, wow=0.5, rt=7.0, wet=1.0, dry=0.15, pre=0.08, seed=5),
        'voice': dict(gain=7, hp=150, lp=2500, rt=6.0, wet=0.9, dry=0.25, pre=0.06),
    })
    return finish('nb_mus_facility_explore', s, proc, -26.0, True)


def cue_hunt():
    s = Song(96, 4, 32, loop=True, seed=37)
    T, b4 = s.t, s.spb
    D1, D2 = N('D1'), N('D2')
    for bar in range(1, 33):
        sec = (bar - 1) // 8
        drop = bar >= 31
        # heartbeat ostinato: piano low octaves + tuba staccato + muted frame drum
        for beat, acc in ((0, 0), (0.75, -5), (2, -2), (2.75, -6)):
            m = D1 if not (bar % 4 == 0 and beat == 2.75) else N('D#1')
            t = T(bar, beat) + s.hum(4)
            s.add('pulse', I('piano').note(m, dur=0.35, release=0.25), t, -4 + acc, -0.1)
            s.add('pulse', I('piano').note(m + 12, dur=0.3, release=0.2), t + 0.004, -10 + acc, 0.1)
            if sec >= 1 and not drop:
                s.add('pulse', I('tuba_stac').note(m + 12, layer=1 + (acc == 0)), t, -6 + acc, 0.0)
            s.add('perc', perc('frame_muted', rng=s.rng), t, -12 + acc, 0.0)
        # ticking metal clock
        sub = 0.5 if sec < 2 or drop else 0.25
        k = 0
        for beat in np.arange(0, 4, sub):
            v = -22 if beat % 1 else -17
            if sec >= 2 and not drop and beat % 1 == 0.75:
                v = -15
            kind = 'brake_yarn' if (k % 4) else 'anvil'
            s.add('tick', perc(kind, rng=s.rng, pitch=s.rng.uniform(-0.3, 0.3)), T(bar, beat) + s.hum(3),
                  v + s.rng.uniform(-2, 2), 0.45 * (1 if k % 2 else -1))
            k += 1
        if sec >= 1 and not drop and bar % 2 == 1:
            s.add('perc', perc('bd2', rng=s.rng), T(bar), -6, 0.0)
    # tuba low pedal D (sustained) through sections 2-4
    for bar in (9, 13, 17, 21, 25):
        x = I('tuba').note(N('D2'), dur=4 * 4 * b4, layer=1, attack=1.5, release=1.5)
        s.add('brass', x, T(bar), -6, -0.1)
    # trombone swells: D3 -> Eb3 (phrygian) answer
    for bar, nm in ((10, 'D3'), (12, 'D#3'), (14, 'D3'), (16, 'C#3'), (18, 'F3'), (20, 'D#3'), (22, 'D3'), (24, 'D#3')):
        x = I('trombone').note(N(nm), dur=7 * b4, layer=2, attack=2.2, release=1.0)
        x = x * np.concatenate([np.linspace(0.3, 1, int(len(x) * 0.7)) ** 2, np.ones(len(x) - int(len(x) * 0.7))])[:, None]
        s.add('brass', x, T(bar, 0.5), -5, 0.25)
    for bar, nm in ((17, 'A3'), (19, 'A#3'), (21, 'A3'), (23, 'A#3'), (25, 'A3'), (27, 'A#3')):
        x = I('horn').note(N(nm), dur=6 * b4, layer=2, attack=1.8, release=1.2)
        s.add('brass', x, T(bar, 1), -11, -0.35)
    # accordion minor-second cluster, breathing, sections 3-4
    for bar in (17, 21, 25):
        for m, p in ((N('D4'), -0.4), (N('D#4'), 0.4)):
            x = I('accordion').note(m, dur=4 * 4 * b4, attack=2.0, release=1.5, cents=s.rng.uniform(-8, 8))
            s.add('acc', bellows(x, 2 * b4, 6.0, s.rng.uniform(0, 6)), T(bar), -16, p)
    # timpani roll crescendo into the peak, bowed cymbal
    s.add('perc', perc('timp_roll', 2), T(24, 0), -8, 0.0)
    s.add('perc', perc('cym_cresc', 1), T(28, 2) - 2.0, -12, 0.3)
    s.add('fx', perc('cym_bow', 2), T(9) - 1.0, -16, -0.5)
    s.add('fx', perc('gong', 0), T(25), -12, 0.0)
    # distorted theme fragment, high and detuned, over the peak
    for k, (nm, beat) in enumerate((('A6', 0), ('D7', 1), ('E7', 2), ('F7', 3), ('E7', 6), ('D#7', 7))):
        mbox(s, 'mbox', N(nm), T(25) + beat * b4 * 1.0, -4, p=0.5 * (-1) ** k, detune=35)
    proc = std_proc(s, {
        'pulse': dict(hp=30, lp=2500, rt=2.5, wet=0.3, dry=1.0, gain=-7),
        'perc': dict(hp=35, lp=6000, rt=3.0, wet=0.35, dry=0.9, gain=5),
        'tick': dict(hp=600, lp=9000, rt=2.8, wet=0.45, dry=0.8, gain=4, seed=4),
        'brass': dict(hp=40, lp=4000, rt=3.5, wet=0.5, dry=0.8, gain=9),
        'acc': dict(hp=150, lp=5000, rt=3.5, wet=0.6, dry=0.6, gain=3),
        'fx': dict(hp=100, rt=5.0, wet=0.8, dry=0.5, gain=-2),
        'mbox': dict(gain=-16, hp=600, lp=7000, wow=0.6, rt=5.0, wet=0.9, dry=0.4),
    })
    return finish('nb_mus_hunt', s, proc, -22.0, True)


def stab(inst, m, length, layer=None, cents=0.0):
    x = I(inst).note(m, dur=length, layer=layer, release=0.12, cents=cents)
    return x


def cue_chase():
    s = Song(140, 4, 32, loop=True, seed=51)
    T, b4 = s.t, s.spb
    D1 = N('D1')
    for bar in range(1, 33):
        brk = 13 <= bar <= 16
        full = 17 <= bar <= 28 or 5 <= bar <= 12
        build = bar >= 29
        # piano low ostinato, 8ths, with Eb/F turn at bar ends
        notes = [D1] * 8
        if bar % 2 == 0:
            notes[6], notes[7] = N('D#1'), N('F1')
        if not brk:
            for k, m in enumerate(notes):
                t = T(bar, k * 0.5) + s.hum(3)
                acc = 0 if k in (0, 3, 6) else -6
                s.add('ost', I('piano').note(m, dur=0.22, release=0.15), t, -4 + acc, -0.15)
                s.add('ost', I('piano').note(m + 12, dur=0.2, release=0.12), t + 0.003, -9 + acc, 0.15)
        # big drums ("taiko" role: orchestral bass drums + timpani)
        kpat = [0, 1.5, 2] if not brk else [0]
        if build:
            kpat = [0, 1, 1.5, 2, 3, 3.5]
        for beat in kpat:
            v = -2 if beat == 0 else -6
            s.add('drum', perc('bd_hit', rng=s.rng), T(bar, beat) + s.hum(3), v, s.rng.uniform(-0.1, 0.1))
            s.add('drum', perc('vsco_bd', rng=s.rng), T(bar, beat) + 0.002, v - 4, 0.0)
        if not brk:
            for k in range(8):
                s.add('drum', perc('frame', rng=s.rng), T(bar, k * 0.5) + s.hum(4), -14 if k % 2 else -9,
                      0.3 * (-1) ** k)
            if bar % 2 == 0:
                s.add('drum', perc('timp', rng=s.rng), T(bar, 3.5), -5, -0.2)
        # metal backbeat: brake drum on 2 and 4, anvil offbeats in the full sections
        if full or build:
            for beat in (1, 3):
                s.add('metal', perc('brake', rng=s.rng), T(bar, beat) + s.hum(2), -6, 0.35)
            if bar >= 17:
                for beat in (0.5, 2.5):
                    s.add('metal', perc('anvil', rng=s.rng), T(bar, beat) + s.hum(2), -14, -0.45)
            if bar % 4 == 0:
                s.add('metal', perc('metal', rng=s.rng), T(bar, 3.5), -8, 0.6 * s.rng.choice([-1, 1]))
        # low brass + bayan stabs (syncopated)
        if full:
            for beat, m in ((0, N('D2')), (1.5, N('D2')), (3, N('D#2') if bar % 2 else N('C2'))):
                s.add('stab', stab('trombone', m + 12, 0.3, layer=5), T(bar, beat), -4, 0.2)
                s.add('stab', stab('tuba_stac', m, None, layer=2), T(bar, beat), -5, -0.1)
            if bar % 2 == 0:
                for m in (N('D4'), N('D#4'), N('A4')):
                    s.add('stab', stab('accordion', m, 0.22, cents=s.rng.uniform(-10, 10)), T(bar, 3.5), -12, 0.0)
        if brk:
            # break: tension hold, gong, scraping metal, choir low
            pass
    s.add('fx', perc('gong', 3), T(13), -6, 0.0)
    s.add('fx', perc('cym_scrape', 0), T(14), -10, 0.5)
    s.add('fx', perc('chain', 0), T(15), -14, -0.5)
    for m, p in ((N('D3'), -0.2), (N('D#3'), 0.2)):
        s.add('brass', I('choir_B_ah').note(m, dur=4 * 4 * b4, layer=2, attack=0.6, release=1.0), T(13), -8, p)
    s.add('drum', perc('bd_roll_cresc', 0), T(15), -4, 0.0)
    s.add('drum', perc('timp_roll', 4), T(29), -4, 0.0)
    s.add('fx', perc('cym_cresc', 0), T(31, 2), -8, 0.0)
    # motif in horns + trombones (A-D-E-F), long notes
    for start in (9, 21, 25):
        for k, nm in enumerate(('A3', 'D4', 'E4', 'F4')):
            t = T(start + k)
            s.add('brass', I('horn').note(N(nm), dur=4 * b4 * 0.95, layer=3, attack=0.08, release=0.4), t, -3, -0.3)
            s.add('brass', I('trombone').note(N(nm) - 12, dur=4 * b4 * 0.95, layer=4, attack=0.06, release=0.4),
                  t, -6, 0.3)
    proc = std_proc(s, {
        'ost': dict(hp=30, lp=3000, rt=2.0, wet=0.25, dry=1.0, gain=-5),
        'drum': dict(hp=30, lp=8000, rt=2.6, wet=0.35, dry=1.0, gain=3),
        'metal': dict(hp=250, lp=10000, rt=2.4, wet=0.35, dry=0.9, gain=5, seed=4),
        'stab': dict(hp=40, lp=5000, rt=2.4, wet=0.35, dry=1.0, gain=0),
        'brass': dict(hp=40, lp=6000, rt=3.0, wet=0.4, dry=0.9, gain=0),
        'fx': dict(hp=60, rt=4.0, wet=0.6, dry=0.7, gain=0),
    })
    return finish('nb_mus_chase', s, proc, -18.0, True, tp=-1.2)


WALTZ = [  # 16 bars of 3/4, A minor (original)
    ('E5', 2), ('A4', 1), ('C5', 1), ('B4', 1), ('A4', 1), ('G#4', 2), ('B4', 1), ('E5', 3),
    ('D5', 2), ('C5', 1), ('B4', 1), ('C5', 1), ('D5', 1), ('C5', 2), ('B4', 1), ('A4', 3),
    ('A5', 2), ('G5', 1), ('F5', 1), ('E5', 1), ('D5', 1), ('E5', 2), ('C5', 1), ('A4', 3),
    ('D5', 2), ('F5', 1), ('E5', 1), ('D5', 1), ('C5', 1), ('B4', 1.5), ('C5', .5), ('B4', 1), ('A4', 3),
]
W_CH = [['A', 'C', 'E'], ['A', 'C', 'E'], ['G#', 'B', 'E'], ['G#', 'B', 'E'], ['A', 'D', 'F'], ['G', 'B', 'D'],
        ['A', 'C', 'E'], ['G#', 'B', 'E'], ['A', 'C', 'F'], ['A', 'D', 'F'], ['A', 'C', 'E'], ['A', 'C', 'E'],
        ['A', 'D', 'F'], ['A', 'C', 'E'], ['G#', 'B', 'D'], ['A', 'C', 'E']]
W_ROOT = ['A', 'E', 'E', 'B', 'D', 'G', 'A', 'E', 'F', 'D', 'A', 'E', 'D', 'A', 'E', 'A']  # bass alternates


def waltz_bar_accomp(s, bar, i, inst_bass, inst_ch, gb, gc, bus='acc', bass_bus='bass', low=N('E2')):
    T = s.t
    r = root_at(W_ROOT[i], low)
    s.add(bass_bus, I(inst_bass).note(r, dur=s.spb * 0.9, release=0.35, attack=0.02), T(bar, 0) + s.hum(6), gb, -0.1)
    v = voicing(W_CH[i], N('C4'))
    for beat in (1, 2):
        for k, m in enumerate(v):
            x = I(inst_ch).note(m, dur=s.spb * 0.55, release=0.25, attack=0.03, cents=s.rng.uniform(-6, 6))
            s.add(bus, x, T(bar, beat) + s.hum(8), gc - 4.8 - (2 if beat == 2 else 0), 0.25 * (k - 1))


def cue_street():
    s = Song(84, 3, 64, loop=True, seed=71)
    T = s.t
    for rep in range(4):
        b0 = 1 + rep * 16
        ev = melody_events(WALTZ, b0, bpb=3)
        for i in range(16):
            bar = b0 + i
            if rep == 0:      # far piano oom-pah-pah + music box melody
                waltz_bar_accomp(s, bar, i, 'piano', 'piano', -6, -12, bus='piano', bass_bus='piano')
            elif rep == 1:    # bayan: harmonium-like bass + accordion chords, accordion melody
                waltz_bar_accomp(s, bar, i, 'accordion', 'accordion', -5, -13, low=N('A2'))
            elif rep == 2:    # sustained bayan chords, swelling
                x_notes = voicing(W_CH[i], N('A3'))
                chord(s, 'acc', 'accordion', x_notes, T(bar), 3 * s.spb * 0.98, -14, attack=0.5, release=0.8)
                s.add('bass', I('harmonium').note(root_at(W_ROOT[i], N('A1')), dur=3 * s.spb, attack=0.3,
                                                  release=0.8), T(bar), -8, 0)
            else:             # music box melody over thinning bayan
                if i < 12:
                    waltz_bar_accomp(s, bar, i, 'accordion', 'accordion', -7, -16, low=N('A2'))
                elif i < 15:
                    s.add('bass', I('harmonium').note(root_at(W_ROOT[i], N('A1')), dur=3 * s.spb, attack=0.4,
                                                      release=1.0), T(bar), -10, 0)
        for bar, beat, m, d in ev:
            t = T(bar, beat)
            if rep == 0:
                mbox(s, 'mbox', m + 12, t, 0, p=0.2)
            elif rep == 1:
                x = I('accordion').note(m, dur=d * s.spb * 0.93, attack=0.05, release=0.3, cents=s.rng.uniform(-5, 5))
                s.add('acc', x, t + s.hum(10), -2, 0.0)
            elif rep == 2:
                s.add('piano', I('piano').note(m + 12, dur=d * s.spb + 0.8, release=1.0), t + s.hum(10), -6, 0.3)
                s.add('piano', I('piano').note(m, dur=d * s.spb + 0.8, release=1.0), t + 0.02, -14, 0.3)
            else:
                if bar < b0 + 15:
                    mbox(s, 'mbox', m + 12, t, -1 - 3 * (bar >= b0 + 12), p=-0.15, detune=18)
        if rep == 1:  # music box counter-line: long notes on beat 2 of every other bar
            for i in range(0, 16, 2):
                v = voicing(W_CH[i], N('E5'))
                mbox(s, 'mbox', v[1] + 12, T(b0 + i, 1), -10, p=0.5)
        if rep == 2:
            for k in (0, 8):
                s.add('voice', I('choir_A_oo').note(N('E5') if k == 0 else N('C5'), dur=7 * 3 * s.spb, layer=0,
                                                    attack=3.0, release=3.0), T(b0 + k), -16, -0.3)
    vinyl_bed(s, 'vinyl', -48, idx=1)
    fog = dict(lp=3200, wow=0.45, rt=5.5, pre=0.06)
    proc = std_proc(s, {
        'mbox': dict(gain=-10, hp=500, wet=0.9, dry=0.45, peak=[(2500, 2, 1)], **dict(fog, lp=6000)),
        'acc': dict(hp=120, wet=0.75, dry=0.55, gain=-3, **fog),
        'bass': dict(hp=45, wet=0.6, dry=0.65, gain=2, **dict(fog, lp=1800)),
        'piano': dict(hp=60, wet=0.8, dry=0.5, gain=1, **fog),
        'voice': dict(hp=200, wet=0.9, dry=0.3, gain=4, **dict(fog, lp=2500)),
    })
    proc['vinyl'] = lambda x: width(x, 0.5)
    return finish('nb_mus_street', s, proc, -24.0, True)


PERC['switch_off'] = [P('amb_Meta-open-sound/corpora/oculus-audio-pack/ogg/MECHSwtch_SwitchSmallOff_OS_01.ogg')]


def static_bed(n, rng, lufs=-30.0):
    x = perc('radio_noise', 0)
    out = np.zeros((n, 2), np.float32)
    t = 0
    f = int(0.3 * SR)
    while t < n:
        st = rng.randint(0, max(1, len(x) - SR * 2))
        seg = x[st:].copy()
        seg[:f] *= np.linspace(0, 1, f)[:, None]
        seg[-f:] *= np.linspace(1, 0, f)[:, None]
        m = min(len(seg), n - t)
        out[t:t + m] += seg[:m]
        t += max(SR, m - f)
    out = width(out, 0.0)
    return out * db(lufs - lufs_i(out))


def radio_fx(x, rng, qsb=0.0, drive=2.2):
    y = bq(bq(x, 'hp', 380, 0.8), 'hp', 300, 0.7)
    y = bq(y, 'lp', 3200, 0.9)
    y = bq(y, 'peak', 1300, 1.0, 4.0)
    y = width(y, 0.15)
    y = y / (np.abs(y).max() + 1e-9) * 0.7
    y = sat(y, drive)
    y = bq(y, 'lp', 3600, 0.7)
    if qsb:
        n = len(y)
        t = np.arange(n) / SR
        g = 1 - qsb * (0.5 + 0.5 * np.sin(2 * np.pi * 0.23 * t + rng.uniform(0, 6)) *
                       np.sin(2 * np.pi * 0.071 * t + rng.uniform(0, 6)))
        y = y * g[:, None]
    return y


def dry_render(s, specs):
    for k in list(s.mix.buses):
        pass
    proc = std_proc(s, specs)
    return s.mix.render(proc)


def place(n, x, t):
    out = np.zeros((n, 2), np.float32)
    i = int(t * SR)
    m = min(len(x), n - i)
    out[i:i + m] = x[:m]
    return out


def cue_radio1():
    n = int(15.0 * SR)
    rng = np.random.RandomState(101)
    s = Song(63, 4, 5, loop=False, seed=101)
    T = s.t
    for bar, beat, m, d in melody_events(THEME_A[:15], 1):
        mbox(s, 'mbox', m + 12, T(bar, beat), 0, p=0)
    for i, ch in enumerate(CH_A[:4]):
        chord(s, 'acc', 'accordion', voicing(ch, N('D4')), T(1 + i), 4 * s.spb, -9, attack=0.3, release=0.8)
        s.add('acc', I('harmonium').note(root_at(ROOT_A[i], N('D2')), dur=4 * s.spb, attack=0.2), T(1 + i), -8)
    music = dry_render(s, {'mbox': dict(gain=-12, hp=300, rt=1.6, wet=0.3), 'acc': dict(rt=1.6, wet=0.3)})
    music = place(n, music, 1.6)
    t = np.arange(n) / SR
    mg = np.interp(t, [0, 1.4, 3.0, 11.0, 14.5, 15], [0, 0, 1, 1, 0.05, 0])
    music = radio_fx(music, rng, qsb=0.35) * mg[:, None]
    st = static_bed(n, rng, -30)
    sg = db(np.interp(t, [0, 0.3, 2.0, 3.2, 10.5, 14.0, 15.0], [-40, 0, 0, -12, -12, 0, -30]))
    y = music * db(-6) + st * sg[:, None]
    return finish('nb_mus_radio_01', Mixed(y), {}, -20.0, False)


def cue_radio2():
    n = int(12.5 * SR)
    rng = np.random.RandomState(202)
    s = Song(66, 4, 4, loop=False, seed=202)
    T = s.t
    for bar, beat, m, d in melody_events(THEME_B[:14], 1):
        x = I('accordion').note(m, dur=d * s.spb * 0.93, attack=0.05, release=0.3)
        s.add('acc', x, T(bar, beat), -2)
    for i in range(4):
        r = root_at(ROOT_B[i], N('A1'))
        for beat in (0, 2):
            s.add('low', I('tuba_stac').note(r if beat == 0 else r + 7, layer=1), T(1 + i, beat), -4)
        for beat in (1, 3):
            chord(s, 'acc', 'accordion', voicing(CH_B[i], N('D4')), T(1 + i, beat), 0.35, -13, attack=0.02,
                  release=0.2)
    music = dry_render(s, {'acc': dict(rt=1.4, wet=0.3), 'low': dict(rt=1.4, wet=0.25)})
    music = place(n, music, 0.8)
    t = np.arange(n) / SR
    mg = np.interp(t, [0, 0.6, 1.4, 10.5, 12.3, 12.5], [0, 0, 1, 1, 0, 0])
    music = radio_fx(music, rng, qsb=0.7, drive=3.0) * mg[:, None]
    st = static_bed(n, rng, -29)
    sg = db(np.interp(t, [0, 0.2, 1.2, 2.0, 10.0, 12.0, 12.5], [-30, 0, 0, -9, -9, 0, -40]))
    y = music * db(-5) + st * sg[:, None]
    return finish('nb_mus_radio_02', Mixed(y), {}, -20.0, False)


def cue_radio3():
    n = int(18.0 * SR)
    rng = np.random.RandomState(303)
    s = Song(84, 3, 9, loop=False, seed=303)
    T = s.t
    for i in range(8):
        waltz_bar_accomp(s, 1 + i, i, 'accordion', 'accordion', -5, -13, low=N('A2'))
    for bar, beat, m, d in melody_events(WALTZ, 1, bpb=3):
        if bar <= 8:
            x = I('accordion').note(m, dur=d * s.spb * 0.93, attack=0.05, release=0.3)
            s.add('acc', x, T(bar, beat), -2)
    music = dry_render(s, {'acc': dict(rt=1.5, wet=0.3), 'bass': dict(rt=1.5, wet=0.3)})
    music = place(n, music, 0.5)
    t = np.arange(n) / SR
    off = 16.2
    mg = np.interp(t, [0, 0.4, 1.2, off - 0.01, off], [0, 0, 1, 1, 0])
    # interference bursts: music ducks and static rises
    bursts = [(5.2, 0.9), (9.8, 1.4), (13.5, 0.6)]
    ig = np.ones(n)
    for bt, bd in bursts:
        ig -= 0.8 * np.exp(-0.5 * ((t - bt - bd / 2) / (bd / 3)) ** 2)
    music = radio_fx(music, rng, qsb=0.3) * (mg * ig)[:, None]
    st = static_bed(n, rng, -27)
    sg = db(np.interp(t, [0, 0.3, 1.5, off - 0.01, off], [-30, -2, -11, -11, -80]))
    sg = sg * (1 + 3 * (1 - ig))
    y = music * db(-6) + st * sg[:, None]
    sw = perc('switch_off', 0)
    y += place(n, sw * 0.6, off - 0.01)
    # the speaker's tiny residual hum dies away with the switch
    return finish('nb_mus_radio_03', Mixed(y), {}, -20.0, False)


class Mixed:
    """Wrap a finished array so finish() can master/write it."""

    def __init__(self, y):
        self.mix = Mix(len(y) / SR, loop=False)
        self.mix.buses['all'] = y.astype(np.float32)


def cue_tbc():
    s = Song(54, 4, 4, loop=False, extra=8.0, seed=404)
    T = s.t
    # last, slowing statement of the motif on the music box, harmonium Dm -> Bb -> Eb -> Dm, low gong
    for k, (nm, tt) in enumerate((('A5', 0.0), ('D6', 0.95), ('E6', 2.0), ('F6', 3.3), ('E6', 5.2), ('D6', 7.0))):
        mbox(s, 'mbox', N(nm), tt + 0.3, 0 - k * 0.8, p=0.1, detune=10 + k * 4, ring=3.5)
    for (ch, t0, d) in ((['D3', 'F3', 'A3'], 0.0, 3.8), (['D3', 'F3', 'A#3'], 3.6, 2.8), (['D#3', 'G3', 'A#3'], 6.2, 2.6),
                        (['D3', 'F3', 'A3'], 8.6, 3.2)):
        for k, nm in enumerate(ch):
            x = I('harmonium').note(N(nm), dur=d, attack=0.8, release=2.5, cents=s.rng.uniform(-5, 5))
            s.add('acc', x, t0, -10, 0.3 * (k - 1))
        s.add('low', I('harmonium').note(N(ch[0]) - 12, dur=d, attack=0.8, release=2.5), t0, -8)
    s.add('low', I('tuba').note(N('D2'), dur=3.5, layer=1, attack=1.2, release=2.5), 8.6, -6)
    s.add('low', I('choir_B_oo').note(N('D3'), dur=3.5, layer=0, attack=1.5, release=2.5), 8.4, -10)
    s.add('fx', perc('gong', 0), 8.6, -6, 0.0)
    s.add('fx', perc('vibraring', 0), 9.8, -14, 0.4)
    proc = std_proc(s, {
        'mbox': dict(gain=-12, hp=400, lp=8000, wow=0.4, rt=5.0, wet=0.8, dry=0.6),
        'acc': dict(hp=80, lp=4000, rt=5.0, wet=0.6, dry=0.7),
        'low': dict(hp=30, lp=3000, rt=5.0, wet=0.5, dry=0.8),
        'fx': dict(hp=40, rt=5.5, wet=0.7, dry=0.6),
    })
    y = finish('nb_mus_tbc', s, proc, -20.0, False, maxlen=15.0)
    return y


def cue_stinger():
    s = Song(60, 4, 1, loop=False, extra=0.0, seed=505)
    # one hit: low piano cluster (D1 Eb1 A1 + D2), orchestral bass drum, gong, anvil, music-box cluster up high,
    # then bowed cymbal tail; everything decays naturally.
    for m, g in ((N('D1'), -2), (N('D#1'), -4), (N('A1'), -5), (N('D2'), -6), (N('D#2'), -8)):
        s.add('hit', I('piano').note(m, dur=3.5, layer=None, release=0.6), 0.0, g)
    s.add('hit', perc('bd2', 5), 0.0, 0)
    s.add('hit', perc('vsco_bd', 7), 0.0, -4)
    s.add('hit', perc('gong', 3), 0.01, -3)
    s.add('hit', perc('anvil', 2), 0.0, -9, 0.3)
    for m in (N('D7'), N('D#7'), N('A6')):
        mbox(s, 'mbox', m, 0.02, -4, detune=40, ring=3.0)
    s.add('tail', perc('cym_bow', 0), 0.15, -6, 0.0)
    s.add('tail', I('trombone').note(N('D#2'), dur=2.0, layer=5, release=1.2), 0.0, -4)
    s.add('tail', I('tuba').note(N('D1') + 12, dur=2.0, layer=3, release=1.2), 0.0, -4)
    proc = std_proc(s, {
        'hit': dict(hp=30, lp=12000, rt=3.0, wet=0.5, dry=1.0),
        'mbox': dict(gain=-12, hp=500, rt=3.5, wet=0.8, dry=0.6, wow=0.6),
        'tail': dict(hp=40, rt=3.5, wet=0.6, dry=0.8, gain=7),
    })
    mix = s.mix
    y = mix.render(proc)
    n = int(3.8 * SR)
    y = y[:n] if len(y) > n else np.concatenate([y, np.zeros((n - len(y), 2), np.float32)])
    t = np.arange(n) / SR
    y *= np.interp(t, [0, 2.6, 3.8], [1, 0.8, 0.0])[:, None] ** 1.5
    # peak to -1 dBTP (no limiter: one natural transient)
    y = bq(y, 'hp', 28)
    y *= db(-1.2 - true_peak_db(y))
    ogg = write('nb_mus_stinger_discovery', y, False)
    info = dict(name='nb_mus_stinger_discovery', dur=round(len(y) / SR, 2), loop=False, **ebur(ogg))
    print(json.dumps(info))
    REPORT['nb_mus_stinger_discovery'] = info
    spectro('nb_mus_stinger_discovery', y)
    return y


CUES = {'menu': cue_menu, 'explore': cue_explore, 'hunt': cue_hunt, 'chase': cue_chase, 'street': cue_street,
        'radio1': cue_radio1, 'radio2': cue_radio2, 'radio3': cue_radio3, 'tbc': cue_tbc, 'stinger': cue_stinger}

if __name__ == '__main__':
    if len(sys.argv) > 1 and sys.argv[1] == 'tune':
        check_tuning(sys.argv[2:])
        sys.exit(0)
    names = sys.argv[1:] or list(CUES)
    for n in names:
        CUES[n]()
    used = set(USED_PERC)
    for fn in [I]:
        pass
    for nm in ['accordion', 'harmonium', 'harmonium_drone', 'piano', 'celesta', 'glock', 'tuba', 'tuba_stac', 'trombone',
               'horn', 'contrabass', 'vibes_bowed', 'glass', 'psaltery', 'choir_B_oo', 'choir_B_ah', 'choir_A_oo']:
        used |= I(nm).used
    json.dump(sorted(used), open(os.path.join(OUT_WAV, 'used_samples_%s.json' % '_'.join(names)), 'w'), indent=0)
    json.dump(REPORT, open(os.path.join(OUT_WAV, 'report_%s.json' % '_'.join(names)), 'w'), indent=1)
