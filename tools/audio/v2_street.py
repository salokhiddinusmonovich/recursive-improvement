#!/usr/bin/env python3
"""Audio v2, agent "street": finale street extras (animals, sheet metal, swing, porch door, rats, bus 2040).

Re-runnable, fixed seeds. Real recordings (CC0 / public domain / CC BY) are the material; synthesis is
only a quiet tonal layer (bus inverter "singing") and synthetic reverb impulse responses.
No limiter or compressor: one linear gain per file, true peak checked (<= -1 dBTP).

    python3 -I tools/audio/v2_street.py            # build everything
    python3 -I tools/audio/v2_street.py crow bus   # build only assets whose name contains a word

Inputs : /home/claude/dl_cc0/... (downloaded CC0 / CC BY material, see SRC below)
Outputs: Assets/NightBuild/Audio/Ambience/*.ogg  (OGG Vorbis q6, 48 kHz)
Masters: /home/claude/audio_src/v2/street/*.wav
"""
import os, sys, subprocess, json, re
from fractions import Fraction
import numpy as np
import soundfile as sf
from scipy import signal, ndimage

SR = 48000
DL = '/home/claude/dl_cc0'
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, '..', '..', 'Assets', 'NightBuild', 'Audio', 'Ambience'))
WAVD = '/home/claude/audio_src/v2/street'
PNGD = '/home/claude/audio_src/v2_png/street'
os.makedirs(WAVD, exist_ok=True); os.makedirs(PNGD, exist_ok=True)

# ----------------------------------------------------------------------------------------
# sources (every one checked against its repository licence / per-file licence note)
# ----------------------------------------------------------------------------------------
META = ('facebookincubator/Meta-open-sound', '514c926efecdb3c7812bf00eedf8e5c8d61dd681')
OGA = {'': 'ab006b44403a6a01cd85bfe149f324e6bd4c8a3f', '-3': '3b62423ed6c29b2a5e173209edb3686f8dff6c18',
       '-6': 'b76336673acf60555705512a96937609958984ed', '-8': 'f6a6985c6e6afd51e6219e77f01a789f82cc0c66',
       '-9': '4c8ca812745b12d1bc4322097e7869a861de629e', '-11': 'a9b33a0416afc42cff1f4fbbe86b80396819818d',
       '-12': 'd599dc24f1c1be92bf43dd92205bcab18a6b9e3d'}
LAV = ('lavenderdotpet/CC0-Public-Domain-Sounds', 'f2b6264f9ab89fabc266914c3654685d68c5a39b')
STEN = ('arianne/stendhal', '95f3971e9974d74b3e2cb4ad877400309fb1284e')
ZDAY = ('spencerlepine/z-day', '891a409826b5cb637a3a99e4b025ad05af3cf410')
ANIM = ('Steveaaaaa/Animania-Reborn', '54aeace3b93868f7de8b71f68ef9642615835de7')
FSFX = ('EternityForest/Free-SFX', '73c6ab9fb2b6afb2b4c02f89c3c5a31e6a399c8f')
VCSL = ('sgossner/VCSL', 'c1ea7bcc3c7309650ab0da9d15c9cd1fbc4a4c7e')
CCBY4 = 'CC BY 4.0'; CC0 = 'CC0 1.0'
OCULUS = 'Oculus VR, LLC (Oculus Audio Pack 01)'

SRC = {}
def _src(key, local, repo, path, author, lic, note=''):
    SRC[key] = dict(local=local, repo=repo[0], commit=repo[1], path=path, author=author, license=lic, note=note)
def _meta(key, fn, local_dir='Meta-open-sound/files/corpora/oculus-audio-pack/ogg'):
    _src(key, f'{local_dir}/{fn}', META, f'corpora/oculus-audio-pack/ogg/{fn}', OCULUS, CCBY4)
def _oga(key, n, p, local, author, entry):
    _src(key, local, ('zuujis-cc0/opengameart-sound-effect' + n, OGA[n]), p,
         f'{author} (OpenGameArt "{entry}", mirrored by zuujis-cc0)', CC0)
def _sten(key, fn, author, lic, orig, ext='flac'):
    sub = 'lossless_sources/' if ext == 'flac' else ''
    _src(key, f'stendhal_sfx/{fn}.{ext}', STEN, f'data/sounds/{sub}{fn}.{ext}', author, lic,
         f'original: {orig}; licence per doc/sources/audio-sfx.txt of the repo')
def _zday(key, p, author, lic, title, orig):
    _src(key, f'zday_animania/zday_{p.replace("/", "_")}.ogg', ZDAY, f'content/audio/{p}.ogg', author, lic,
         f'"{title}", original: {orig}; licence per {p.split("/")[-1]}-license.txt next to the file')

# animals
_sten('crow_ij', 'bird-crow-01', 'Jonathan Shaw (InspectorJ)', 'CC BY 3.0', 'https://freesound.org/people/InspectorJ/sounds/418262/')
_sten('crow_st', 'bird-crow-02', 'Samuel Stragefors (straget)', CC0, 'https://freesound.org/people/straget/sounds/404687/')
_sten('raven', 'bird-raven-01', 'dauser', CC0, 'https://freesound.org/people/dauser/sounds/328846/')
_sten('pigeonflap', 'bird-pigeon-flap-1', 'winsx87', CC0, 'https://freesound.org/people/winsx87/sounds/152024/')
_sten('bigwings', 'wings-flap-large-1', 'dave.des', CC0, 'https://freesound.org/people/dave.des/sounds/127197/')
_sten('ratsq1', 'rat-squeak-01', 'toefur', CC0, 'https://freesound.org/people/toefur/sounds/288941/')
_sten('ratsq2', 'rat-squeak-02', 'shyguy014', CC0, 'https://freesound.org/people/shyguy014/sounds/463789/')
_sten('ratsq3', 'rat-squeak-03', 'JoseAgudelo', CC0, 'https://freesound.org/people/JoseAgudelo/sounds/472399/')
_sten('creak_door', 'creak-2', 'stephan (soundbible.com)', 'Public Domain', 'https://soundbible.com/1717-Creaking-Door-Spooky.html')
_sten('glass2', 'glass-break-2', 'martinimeniscus', CC0, 'https://freesound.org/people/martinimeniscus/sounds/164462/')
_zday('crowfar', 'ambient/oneshots/crow-far', 'nigelcoop', CC0, 'crow.wav', 'https://freesound.org/people/nigelcoop/sounds/75162/')
_zday('pigeonaway', 'sfx/voice/crow/wing-flap', 'Kinoton', CC0, 'Pigeon, Flies Away, Flapping Wings', 'https://freesound.org/people/Kinoton/sounds/689998/')
_zday('whimper', 'sfx/voice/dog/whimper', 'qubodup', CC0, 'Malinois Dog Whining', 'https://freesound.org/people/qubodup/sounds/752093/')
_zday('scurry', 'sfx/voice/rat/scurry', 'Alex Kingsley (@alexyquest)', CCBY4, 'Rat Scurry', 'https://freesound.org/people/alexyquest42/sounds/630473/')
_zday('ratty', 'sfx/voice/rat/squeak', 'Reitanna', CC0, 'ratty squeaks.wav', 'https://freesound.org/people/Reitanna/sounds/217767/')
_zday('doorsqueak', 'ambient/oneshots/door-creak-far', 'NachtmahrTV', CC0, 'Opening Door squeak', 'https://freesound.org/people/NachtmahrTV/sounds/553250/')
_zday('crank', 'ambient/oneshots/metal-creak', 'kyles', CC0, 'metal crank groan.flac', 'https://freesound.org/people/kyles/sounds/453333/')
_src('dogwhine', 'zday_animania/anim_dogs_whine1.ogg', ANIM, 'src/main/resources/assets/animania/sounds/external/dogs/whine1.ogg',
     'jedg', CC0, '"dog whine 2.wav", original: https://freesound.org/people/jedg/sounds/505828/; licence per AUDIO_CREDITS.md of the repo')
_src('howl', 'zday_animania/anim_wolves_howl1.ogg', ANIM, 'src/main/resources/assets/animania/sounds/external/wolves/howl1.ogg',
     'betchkal', CC0, '"Cooper Creek ... solitary wolf howl very clear.wav", original: https://freesound.org/people/betchkal/sounds/500646/; licence per AUDIO_CREDITS.md')
_oga('rustle1', '-12', '20-rustles-dry-leaves/qubodup-rustle/rustle/rustle01.flac', 'oga_street/rustle01.flac', 'qubodup', '20 Rustles of dry leaves')
_oga('rustle2', '-12', '20-rustles-dry-leaves/qubodup-rustle/rustle/rustle02.flac', 'oga_street/rustle02.flac', 'qubodup', '20 Rustles of dry leaves')
_oga('rustle3', '-12', '20-rustles-dry-leaves/qubodup-rustle/rustle/rustle03.flac', 'oga_street/rustle03.flac', 'qubodup', '20 Rustles of dry leaves')
# metal / glass / wood
for i in range(1, 7):
    _src(f'msheet{i}', f'CC0-Public-Domain-Sounds/files/100-CC0-wood-metal-SFX/metal_sheet_0{i}.ogg', LAV,
         f'100-CC0-wood-metal-SFX/metal_sheet_0{i}.ogg', 'rubberduck (OpenGameArt "100 CC0 metal and wood SFX")', CC0)
for i in (1, 3, 4, 6):
    _src(f'gbreak{i}', f'lav_street/bfh1_glass_breaking_0{i}.ogg', LAV, f'75-cc0-breaking-falling-hit-sfx/bfh1_glass_breaking_0{i}.ogg',
         'rubberduck (OpenGameArt "75 CC0 breaking / falling / hit sfx")', CC0)
for i in (1, 2):
    _src(f'mrattle{i}', f'lav_street/metal_rattling_{i}.wav', LAV, f'BB_Retail Therapy Sample Pack/Metal Rattling {i}.wav',
         'Benjamin Burnes / Abstraction ("Retail Therapy Sample Pack")', CC0)
_src('wind_metal', 'Free-SFX/files/Freesound/Nature/557188__julien-matthey__jm_natural-elements_wind-01-tornado-inside-a-metalic-squeaking-building.opus',
     FSFX, 'Freesound/Nature/557188__julien-matthey__jm_natural-elements_wind-01-tornado-inside-a-metalic-squeaking-building.opus',
     'Julien Matthey (Freesound #557188)', CC0)
_oga('doorhinge', '-3', 'creaky-door-hinge-spooky/creaky_door_hinge.wav', 'oga_street/creaky-door-hinge-spooky_creaky_door_hinge.wav',
     'w.forster', 'Creaky Door Hinge Spooky')
_oga('creak_open', '-8', 'various-sound-effects/sounds_8/door_creak_open.wav', 'oga_street/various-sound-effects_sounds_8_door_creak_open.wav',
     'laleksic', 'Various Sound Effects')
_meta('garage_close', 'DOORMetl_GarageDoorClose_OS_01.ogg'); _meta('garage_open', 'DOORMetl_GarageDoorOpen_OS_01.ogg')
for i in range(1, 6): _meta(f'mhit{i}', f'METLImpt_MetalHitSurface_OS_0{i}.ogg')
_meta('chains', 'CHAINMvmt_ChainsCreepy_OS_01.ogg')
_meta('woodcreak1', 'WOODFric_CreaksCreepy_OS_01.ogg'); _meta('woodcreak2', 'WOODFric_CreaksCreepy_OS_02.ogg')
_meta('pane', 'GLASBrk_WindowPaneSmallBreak_OS_01.ogg', 'meta_street')
_meta('bottle', 'GLASBrk_GlassBottleBreak_OS_01.ogg', 'meta_street')
_meta('frontdoor_close', 'DOORWood_FrontDoorClose_OS_01.ogg', 'meta_street')
# bus 2040
_meta('subway_in', 'TRNSbwy_SubwayPassbyEnter_OS_01.ogg'); _meta('subway_out', 'TRNSbwy_SubwayPassbyExit_OS_01.ogg')
_meta('traindoor_open', 'TRNDoor_TrainDoorsOpen_OS_01.ogg'); _meta('traindoor_close', 'TRNDoor_TrainDoorsClose_OS_01.ogg')
_meta('slide_open', 'DOORSlid_SlidingDoorOpen_OS_01.ogg', 'meta_street'); _meta('slide_close', 'DOORSlid_SlidingDoorClose_OS_01.ogg', 'meta_street')
_meta('servo1', 'MOTRSrvo_Servo_OS_01.ogg'); _meta('servo2', 'MOTRSrvo_Servo_OS_02.ogg')
_meta('hydraulic', 'MACHInd_Hydraulic_OS_01.ogg')
_meta('hvac', 'MACHHvac_HVAC_LOOP_01.ogg'); _meta('machhum1', 'MACHMisc_MachineHum_LOOP_01.ogg')
_meta('powertool', 'TOOLPowr_PowerTool_OS_01.ogg', 'meta_street')
_meta('cardoor', 'VEHDoor_CarDoorClose_OS_01.ogg', 'meta_street')
_meta('cityrain', 'RAIN_CityRain_LOOP_01.ogg')
_oga('highway', '-9', '100-cc0-sfx-2/sfx_100_v2/sfx100v2_loop_highway.ogg', 'oga_street/100-cc0-sfx-2_sfx_100_v2_sfx100v2_loop_highway.ogg',
     'rubberduck', '100 CC0 SFX #2')
for i in (1, 3, 4):
    _oga(f'steam{i}', '-12', f'steam-release-sounds/steam_hisses/steam hisses - Marker #{i}.wav',
         f'oga_street/steam-release-sounds_steam_hisses_steam_hisses_-_Marker_#{i}.wav', 'bart', 'Steam release sounds')
_oga('gasleak', '-3', 'compressed-gas-leak-sfx/compressed_gas_leak_0.ogg', 'oga_street/compressed-gas-leak-sfx_compressed_gas_leak_0.ogg',
     '0new4y', 'Compressed Gas Leak SFX')
_oga('elevdoor', '-9', 'elevatordoor/elevator_door.wav', 'oga_street/elevatordoor_elevator_door.wav', 'PagDev', 'Elevator_Door')
_src('glock_c6', 'VCSL/repo/Idiophones/Struck Idiophones/Glockenspiel/glock_soft_C6_01.wav', VCSL,
     'Idiophones/Struck Idiophones/Glockenspiel/glock_soft_C6_01.wav', 'Versilian Studios / Sam Gossner (VCSL)', CC0)
_src('glock_g5', 'VCSL/repo/Idiophones/Struck Idiophones/Glockenspiel/glock_soft_G5_01.wav', VCSL,
     'Idiophones/Struck Idiophones/Glockenspiel/glock_soft_G5_01.wav', 'Versilian Studios / Sam Gossner (VCSL)', CC0)
_src('glock_c5', 'VCSL/repo/Idiophones/Struck Idiophones/Glockenspiel/glock_soft_C5_02.wav', VCSL,
     'Idiophones/Struck Idiophones/Glockenspiel/glock_soft_C5_02.wav', 'Versilian Studios / Sam Gossner (VCSL)', CC0)
_src('vib_e5', 'VCSL/repo/Idiophones/Struck Idiophones/Vibraphone/Bowed/Vibes_bowed_E5_rr1_Main.wav', VCSL,
     'Idiophones/Struck Idiophones/Vibraphone/Bowed/Vibes_bowed_E5_rr1_Main.wav', 'Versilian Studios / Sam Gossner (VCSL)', CC0)

USED = {}
CUR = [None]

# ----------------------------------------------------------------------------------------
# basic DSP
# ----------------------------------------------------------------------------------------
_cache = {}
def load(key, ss=None, t=None):
    """decode a registered source to float64 mono at 48 kHz (DC removed)"""
    if CUR[0]: USED.setdefault(CUR[0], set()).add(key)
    ck = (key, ss, t)
    if ck in _cache: return _cache[ck].copy()
    p = os.path.join(DL, SRC[key]['local'])
    cmd = ['ffmpeg', '-v', 'error']
    if ss is not None: cmd += ['-ss', str(ss)]
    if t is not None: cmd += ['-t', str(t)]
    cmd += ['-i', p, '-f', 'f32le', '-ac', '1', '-ar', str(SR), '-']
    raw = subprocess.run(cmd, capture_output=True, check=True).stdout
    x = np.frombuffer(raw, dtype=np.float32).astype(np.float64)
    x = x - x.mean()
    _cache[ck] = x
    return x.copy()

def mono(x): return x.mean(1) if x.ndim == 2 else x
def st(x): return np.stack([x, x], 1) if x.ndim == 1 else x
def sec(n): return int(round(n * SR))
def db(v): return 10 ** (v / 20)
def seg(x, a, b=None): return x[sec(a): (sec(b) if b is not None else None)].copy()

def _sos(kind, f, o=2):
    if kind == 'bp': return signal.butter(o, [f[0] / (SR / 2), f[1] / (SR / 2)], 'bandpass', output='sos')
    return signal.butter(o, f / (SR / 2), kind, output='sos')
def filt(x, sos, circ=False):
    if circ:
        pad = min(len(x) - 1, sec(3))
        y = signal.sosfilt(sos, np.concatenate([x[-pad:], x], 0), axis=0)
        return y[pad:]
    return signal.sosfilt(sos, x, axis=0)
def hp(x, f, o=2, circ=False): return filt(x, _sos('highpass', f, o), circ)
def lp(x, f, o=2, circ=False): return filt(x, _sos('lowpass', f, o), circ)
def bp(x, lo, hi, o=2, circ=False): return filt(x, _sos('bp', (lo, hi), o), circ)

def biquad(kind, f, gain_db=0.0, q=0.707):
    A = 10 ** (gain_db / 40); w = 2 * np.pi * f / SR; al = np.sin(w) / (2 * q); c = np.cos(w)
    if kind == 'peak':
        b = [1 + al * A, -2 * c, 1 - al * A]; a = [1 + al / A, -2 * c, 1 - al / A]
    elif kind == 'lowshelf':
        sq = 2 * np.sqrt(A) * al
        b = [A * ((A + 1) - (A - 1) * c + sq), 2 * A * ((A - 1) - (A + 1) * c), A * ((A + 1) - (A - 1) * c - sq)]
        a = [(A + 1) + (A - 1) * c + sq, -2 * ((A - 1) + (A + 1) * c), (A + 1) + (A - 1) * c - sq]
    elif kind == 'highshelf':
        sq = 2 * np.sqrt(A) * al
        b = [A * ((A + 1) + (A - 1) * c + sq), -2 * A * ((A - 1) + (A + 1) * c), A * ((A + 1) + (A - 1) * c - sq)]
        a = [(A + 1) - (A - 1) * c + sq, 2 * ((A - 1) - (A + 1) * c), (A + 1) - (A - 1) * c - sq]
    b = np.array(b) / a[0]; a = np.array(a) / a[0]
    return signal.tf2sos(b, a)
def eq(x, kind, f, g, q=0.707, circ=False): return filt(x, biquad(kind, f, g, q), circ)

def speed(x, r):
    """varispeed: play at rate r (r<1: slower and lower)"""
    if abs(r - 1) < 1e-6: return x.copy()
    fr = Fraction(1 / r).limit_denominator(400)
    return signal.resample_poly(x, fr.numerator, fr.denominator, axis=0)

def fades(x, fi=0.005, fo=0.05):
    x = x.copy(); n = len(x)
    a = min(sec(fi), n // 2); b = min(sec(fo), n // 2)
    if a > 0:
        w = np.sin(np.linspace(0, np.pi / 2, a)) ** 2
        x[:a] *= w[:, None] if x.ndim == 2 else w
    if b > 0:
        w = np.cos(np.linspace(0, np.pi / 2, b)) ** 2
        x[-b:] *= w[:, None] if x.ndim == 2 else w
    return x

def trim(x, thr_db=-50, pre=0.01, post=0.3):
    m = np.abs(mono(x)); pk = m.max() + 1e-12
    idx = np.where(m > pk * db(thr_db))[0]
    if len(idx) == 0: return x
    a = max(0, idx[0] - sec(pre)); b = min(len(x), idx[-1] + sec(post))
    return x[a:b]

def declip(x, thr=0.985):
    """repair flat-topped / overshooting runs by cubic interpolation over neighbours"""
    x = x.copy(); m = np.abs(x) >= thr * np.abs(x).max()
    if m.sum() == 0: return x
    idx = np.where(~m)[0]
    from scipy.interpolate import CubicSpline
    bad = np.where(m)[0]
    # only use good samples near bad runs
    keep = idx[(np.searchsorted(bad, idx) > 0) | True]
    cs = CubicSpline(keep, x[keep])
    x[bad] = cs(bad)
    return x

def declick(x, thr=6.0):
    x = x.copy(); v = x
    d = np.abs(np.diff(v, 2)); med = np.median(d) + 1e-9
    bad = np.where(d > thr * 20 * med)[0] + 1
    for i in bad:
        if 2 <= i < len(v) - 3: v[i] = 0.5 * (v[i - 2] + v[i + 2])
    return x

def addm(y, x, i):
    """add x into y at sample index i (both mono or both stereo)"""
    if i < 0: x = x[-i:]; i = 0
    n = min(len(x), len(y) - i)
    if n > 0: y[i:i + n] += x[:n]
    return y

def norm(x, p=-1.0): return x * db(p) / (np.abs(x).max() + 1e-12)

def pan(x, p, width_itd=0.00045):
    """mono -> stereo, equal power + small ITD (headphones)"""
    x = mono(x); th = (p + 1) * np.pi / 4
    gl, gr = np.cos(th), np.sin(th)
    d = int(round(abs(p) * width_itd * SR))
    l = x * gl; r = x * gr
    if d > 0:
        if p > 0: l = np.concatenate([np.zeros(d), l])[:len(x)]
        else: r = np.concatenate([np.zeros(d), r])[:len(x)]
    return np.stack([l, r], 1)

def pan_dyn(x, p):
    """mono -> stereo with a time-varying pan curve p (array, -1..1), equal power"""
    th = (np.clip(p, -1, 1) + 1) * np.pi / 4
    return np.stack([x * np.cos(th), x * np.sin(th)], 1)

def tv_lp(x, fc, nseg=None):
    """time-varying low-pass: crossfade between a bank of fixed low-passes along cutoff curve fc (Hz)"""
    bank = np.geomspace(500, 16000, 12)
    ys = np.stack([lp(x, f, 2) for f in bank], 0)
    pos = np.interp(np.log(np.clip(fc, bank[0], bank[-1])), np.log(bank), np.arange(len(bank)))
    i0 = np.floor(pos).astype(int); i1 = np.minimum(i0 + 1, len(bank) - 1); fr = pos - i0
    n = np.arange(len(x))
    return ys[i0, n] * (1 - fr) + ys[i1, n] * fr

def hpss(x, nfft=4096, hop=1024, kh=41, kp=31, power=2.0):
    """harmonic / percussive separation (median filtering, soft masks)"""
    f, t, Z = signal.stft(x, SR, nperseg=nfft, noverlap=nfft - hop)
    S = np.abs(Z)
    H = ndimage.median_filter(S, size=(1, kh)); P = ndimage.median_filter(S, size=(kp, 1))
    mh = H ** power / (H ** power + P ** power + 1e-20)
    _, xh = signal.istft(Z * mh, SR, nperseg=nfft, noverlap=nfft - hop)
    _, xp = signal.istft(Z * (1 - mh), SR, nperseg=nfft, noverlap=nfft - hop)
    return xh[:len(x)], xp[:len(x)]

# ----------------------------------------------------------------------------------------
# reverb
# ----------------------------------------------------------------------------------------
def synth_ir(rt, dur=None, pre=0.012, seed=1, hf=7000, lf_rt=None, hf_rt=None, er=(), width=1.0, density=1.0):
    """stereo IR: band-split exponential noise (frequency dependent RT60) + early reflections"""
    rng = np.random.default_rng(seed)
    dur = dur or rt * 1.3
    n = sec(dur); t = np.arange(n) / SR
    lf_rt = lf_rt or rt * 1.15; hf_rt = hf_rt or rt * 0.45
    bands = [((20, 200), lf_rt), ((200, 1000), rt), ((1000, 4000), rt * 0.8), ((4000, 16000), hf_rt)]
    ir = np.zeros((n, 2))
    for ch in range(2):
        nz = rng.standard_normal(n)
        if density < 1.0: nz *= (rng.random(n) < density) / np.sqrt(density)
        acc = np.zeros(n)
        for (lo, hi), r in bands:
            acc += signal.sosfilt(_sos('bp', (lo, min(hi, SR / 2 - 100)), 2), nz) * 10 ** (-3 * t / r)
        ir[:, ch] = acc
    m = ir.mean(1, keepdims=True); ir = m + (ir - m) * width
    ir = lp(ir, hf, 1)
    for (te, g, p) in er:
        i = sec(te)
        if i < n:
            ir[i, 0] += g * np.cos((p + 1) * np.pi / 4) * 3; ir[i, 1] += g * np.sin((p + 1) * np.pi / 4) * 3
    att = sec(0.004); ir[:att] *= np.linspace(0, 1, att)[:, None]
    ir = np.concatenate([np.zeros((sec(pre), 2)), ir])
    return ir / np.sqrt((ir ** 2).sum() / 2)

_ir = {}
def IR(name):
    if name in _ir: return _ir[name]
    if name == 'street':      # panel-block street: slap echoes 90-370 ms + sparse diffuse night tail
        v = synth_ir(1.7, dur=2.8, seed=17, hf=4500, density=0.25,
                     er=[(0.093, 0.35, -0.7), (0.141, 0.3, 0.6), (0.197, 0.22, -0.2), (0.262, 0.18, 0.8), (0.37, 0.1, -0.5)])
    elif name == 'street_far':  # long canyon between 9-storey blocks: later, stronger slaps
        v = synth_ir(2.6, dur=3.8, seed=21, hf=3800, density=0.2,
                     er=[(0.121, 0.4, -0.6), (0.233, 0.33, 0.7), (0.318, 0.25, -0.1), (0.452, 0.2, 0.5), (0.61, 0.12, -0.7)])
    elif name == 'yard':       # courtyard between blocks (swing, rats): short slaps + 1.2 s
        v = synth_ir(1.2, dur=2.0, seed=23, hf=5500, density=0.3,
                     er=[(0.041, 0.35, -0.5), (0.077, 0.28, 0.6), (0.133, 0.2, 0.0)])
    elif name == 'porch':      # concrete entrance vestibule (pod'ezd): 0.9 s, boxy flutter
        v = synth_ir(0.9, dur=1.4, seed=25, hf=6000, er=[(0.006, 0.45, -0.3), (0.011, 0.4, 0.4), (0.019, 0.3, 0.0), (0.027, 0.2, 0.2)])
    elif name == 'cabin':      # bus interior: small, absorptive with glass reflections
        v = synth_ir(0.35, dur=0.6, seed=27, hf=8000, er=[(0.003, 0.4, -0.6), (0.005, 0.35, 0.6), (0.009, 0.2, 0.0)])
    else: raise KeyError(name)
    _ir[name] = v
    return v

def conv(x, ir):
    x = st(x)
    return np.stack([signal.fftconvolve(x[:, 0], ir[:, 0]), signal.fftconvolve(x[:, 1], ir[:, 1])], 1)

def verb(x, ir, wet=0.5, dry=1.0):
    x = st(x); y = conv(x, ir) * wet
    y[:len(x)] += x * dry
    return y

def wrap(y, L):
    out = np.zeros((L,) + y.shape[1:])
    for s in range(0, len(y), L):
        sg = y[s:s + L]; out[:len(sg)] += sg
    return out

def conv_circ(x, ir, wet=1.0, dry=0.0):
    L = len(x); y = wrap(conv(x, ir) * wet, L)
    return y + st(x) * dry

def place(buf, ev, t):
    """add event into circular buffer buf (mono or stereo, same ndim) at time t (wraps)"""
    L = len(buf); p = sec(t) % L; i = 0
    while i < len(ev):
        n = min(L - p, len(ev) - i)
        buf[p:p + n] += ev[i:i + n]
        i += n; p = 0

def texture(src, L, grain=2.0, seed=0, rate_jit=0.0):
    """circular granular re-weave of a mono recording into a periodic loop of L samples"""
    rng = np.random.default_rng(seed)
    N = max(2, int(round(L / (grain * SR / 2)))); hop = L / N; gl = int(2 * hop)
    w = np.sin(np.pi * (np.arange(gl) + 0.5) / gl)
    out = np.zeros(L)
    for k in range(N):
        r = 1.0 + rng.uniform(-rate_jit, rate_jit) if rate_jit else 1.0
        need = int(gl * r) + 4
        s = rng.integers(0, max(1, len(src) - need))
        ch = src[s:s + need]
        if r != 1.0: ch = speed(ch, r)
        ch = ch[:gl]
        if len(ch) < gl: ch = np.pad(ch, (0, gl - len(ch)))
        place(out, ch * w, int(round(k * hop)) / SR)
    return out

def periodic_noise_curve(L, cutoff_hz, seed):
    """smooth random curve, exactly periodic in L samples (band-limited in the FFT domain)"""
    rng = np.random.default_rng(seed)
    F = np.zeros(L // 2 + 1, complex)
    k = int(cutoff_hz * L / SR) + 1
    F[1:k] = rng.standard_normal(k - 1) + 1j * rng.standard_normal(k - 1)
    c = np.fft.irfft(F, L)
    return c / (np.abs(c).max() + 1e-12)

# ----------------------------------------------------------------------------------------
# loudness (BS.1770-4), true peak
# ----------------------------------------------------------------------------------------
_K1 = signal.tf2sos([1.53512485958697, -2.69169618940638, 1.19839281085285], [1, -1.69065929318241, 0.73248077421585])
_K2 = signal.tf2sos([1, -2, 1], [1, -1.99004745483398, 0.99007225036621])
def kweight(x):
    x = x[:, None] if x.ndim == 1 else x
    return signal.sosfilt(_K2, signal.sosfilt(_K1, x, axis=0), axis=0)
def _blocks(x, bl_s):
    y = kweight(x); bl = sec(bl_s); hop = sec(0.1)
    if len(y) < bl: y = np.pad(y, ((0, bl - len(y)), (0, 0)))
    return np.array([np.mean(y[i:i + bl] ** 2, 0).sum() for i in range(0, len(y) - bl + 1, hop)])
def lufs_i(x, circ=False):
    if circ: x = np.concatenate([x, x[:sec(1)]])
    ms = _blocks(x, 0.4); l = -0.691 + 10 * np.log10(ms + 1e-20)
    g = ms[l > -70]
    if len(g) == 0: return -99
    rel = -0.691 + 10 * np.log10(g.mean()) - 10
    return -0.691 + 10 * np.log10(ms[(l > -70) & (l > rel)].mean())
def lufs_s_max(x): return -0.691 + 10 * np.log10(_blocks(x, 3.0).max() + 1e-20)
def lufs_m_max(x): return -0.691 + 10 * np.log10(_blocks(x, 0.4).max() + 1e-20)
def true_peak(x): return 20 * np.log10(np.abs(signal.resample_poly(st(x), 4, 1, axis=0)).max() + 1e-12)

# ----------------------------------------------------------------------------------------
# output
# ----------------------------------------------------------------------------------------
REPORT = {}
def finish(name, x, kind, target, desc, loop=False, ch=1, tp_max=-1.0, use=''):
    """kind: 'I' integrated, 'S' short-term max (3 s), 'M' momentary max (0.4 s)"""
    x = np.asarray(x, dtype=np.float64)
    x = mono(x) if ch == 1 else st(x)
    lv = {'I': lambda v: lufs_i(v, circ=loop), 'S': lufs_s_max, 'M': lufs_m_max}[kind](x)
    x = x * db(target - lv)
    tp = true_peak(x)
    if loop: tp = max(tp, true_peak(np.concatenate([st(x)[-sec(0.1):], st(x)[:sec(0.1)]])))
    note = ''
    if tp > tp_max - 0.3:
        x *= db(tp_max - 0.3 - tp); note = f'gain reduced {tp - tp_max + 0.3:.1f} dB for true peak'
    if not loop:
        m = np.abs(mono(x)); idx = np.where(m > m.max() * db(-72))[0]
        x = x[:min(len(x), idx[-1] + sec(0.05))]          # drop silent reverb padding
        x = fades(x, 0.002, 0.03)
    wav = os.path.join(WAVD, name + '.wav')
    sf.write(wav, x.astype(np.float32), SR, subtype='FLOAT')
    ogg = os.path.join(OUT, name + '.ogg')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '6', '-ar', str(SR), ogg], check=True)
    REPORT[name] = dict(desc=desc, loop=loop, kind=kind, target=target, use=use, ch=ch,
                        dur=len(x) / SR, sources=sorted(USED.get(name, set())), note=note)
    print(f'  wrote {name}: {len(x)/SR:.1f}s ch={ch} {note}', flush=True)
    return x

ASSETS = {}
def asset(fn):
    ASSETS[fn.__name__] = fn
    return fn

# ========================================================================================
# building blocks
# ========================================================================================
def cut_calls(x, thr_db=-30, min_gap=0.06, pad=0.03, hold=0.12):
    """split a recording of repeated calls (caws, squeaks) into separate call segments"""
    env = np.abs(hilbert_env(bp(x, 400, 8000, 2)))
    env = ndimage.maximum_filter1d(env, sec(0.02))
    thr = env.max() * db(thr_db)
    on = env > thr
    on = ndimage.binary_closing(on, structure=np.ones(sec(min_gap)))
    lab, n = ndimage.label(on)
    calls = []
    for k in range(1, n + 1):
        idx = np.where(lab == k)[0]
        if len(idx) < sec(0.04): continue
        a = max(0, idx[0] - sec(pad)); b = min(len(x), idx[-1] + sec(hold))
        calls.append(fades(x[a:b], 0.004, 0.06))
    return calls

def hilbert_env(x):
    return np.abs(signal.hilbert(x))

def distant(x, dist=0.5, ir='street', hp_hz=220, lp_hi=7000, lp_lo=2600, wet=None, dry=None, eq_mid=True):
    """mono event -> distance: air absorption, panel-block slaps, diffuse tail (returns mono)"""
    x = hp(x, hp_hz, 2)
    x = lp(x, lp_hi - (lp_hi - lp_lo) * dist, 2)
    if eq_mid: x = eq(x, 'peak', 1100, 2, 1.0)
    w = (0.45 + 0.7 * dist) if wet is None else wet
    d = db(-2 - 9 * dist) if dry is None else dry
    return mono(verb(x, IR(ir), wet=w, dry=d))

# ========================================================================================
# ANIMALS
# ========================================================================================
def crow_calls():
    """all clean single caws, (source key, segment)"""
    out = []
    for k, thr in (('crow_st', -24), ('crow_ij', -24), ('raven', -24), ('crowfar', -30)):
        x = load(k)
        x = hp(x, 150, 2)
        for c in cut_calls(x, thr_db=thr): out.append((k, c))
    return out

@asset
def nb_os_crow_caw_01():
    x = hp(load('crow_st'), 150, 2)             # Samuel Stragefors, real carrion crow
    x = seg(x, 0.0, 2.33)                       # three caws, natural spacing
    y = distant(fades(x, 0.003, 0.08), dist=0.45)
    return finish('nb_os_crow_caw_01', y, 'M', -25, 'Real crow, three caws, a little distant (panel-block slaps, night air).',
                  use='3D on roofs / wires / trees, min 8 max 120 m')

@asset
def nb_os_crow_caw_02():
    x = trim(hp(load('crowfar'), 150, 2), -45, 0.01, 0.15)   # nigelcoop: one long caw
    b = np.zeros(sec(4.2))
    addm(b, x, 0)
    addm(b, speed(x, 1.025) * db(-2.5), sec(1.85))           # same bird answers itself
    y = distant(b, dist=0.6)
    return finish('nb_os_crow_caw_02', y, 'M', -25, 'Real crow, two long drawn caws, farther away.',
                  use='3D on roofs / trees, min 8 max 150 m')

@asset
def nb_os_crow_caw_03():
    x = hp(load('crow_ij'), 150, 2)             # InspectorJ (CC BY 3.0)
    y = distant(fades(x, 0.003, 0.08), dist=0.35)
    return finish('nb_os_crow_caw_03', y, 'M', -25, 'Real crow, three quick caws, mid distance.',
                  use='3D on roofs / wires, min 8 max 120 m')

@asset
def nb_os_crow_caw_04():
    x = hp(load('raven'), 150, 2)               # dauser: deep corvid croaks
    calls = cut_calls(x, -24)
    b = np.zeros(sec(4.0)); t = 0.0
    for i, c in enumerate(calls[:4]):
        c = speed(c, 0.93 + 0.02 * (i % 2))     # a touch deeper: big old crow / raven
        addm(b, c * db(-1.5 * i), sec(t)); t += len(c) / SR + 0.2 + 0.07 * i
    b = b[:sec(t + 0.3)]
    y = distant(b, dist=0.75)
    return finish('nb_os_crow_caw_04', y, 'M', -26, 'Real raven/crow, four hoarse croaks, far across the yard.',
                  use='3D far (60-200 m)')

def flock(seed, n_birds, dur, n_caws, burst=0.55):
    rng = np.random.default_rng(seed)
    L = sec(dur)
    out = np.zeros((L, 2))
    pf = hp(load('pigeonflap'), 90, 2)
    pa = hp(load('pigeonaway'), 90, 2)
    big = hp(load('bigwings'), 60, 2)
    bigflaps = cut_calls(big, -30, min_gap=0.1, hold=0.2)
    for i in range(n_birds):
        t0 = float(rng.exponential(burst / 3)) if i else 0.0
        t0 = min(t0, burst)
        r = rng.uniform(0.78, 0.95)                   # crows: bigger, slower wings than pigeons
        p0 = rng.uniform(-0.75, 0.75); p1 = np.clip(p0 + rng.choice([-1, 1]) * rng.uniform(0.2, 0.5), -0.95, 0.95)
        length = rng.uniform(1.6, 2.6)
        src = pf if rng.random() < 0.65 else pa
        if len(src) / SR < length + 0.1: src = np.concatenate([src, src[::-1]])
        s0 = rng.uniform(0, max(0.01, len(src) / SR - length / r - 0.05))
        w = speed(seg(src, s0, s0 + length / r), r)
        w = fades(w, 0.01, 0.4)
        # take-off thump: one big flap at the start
        bf = speed(bigflaps[rng.integers(len(bigflaps))], rng.uniform(0.85, 1.05)) * db(rng.uniform(-6, -2))
        ev = np.zeros(len(w) + len(bf))
        addm(ev, bf, 0); addm(ev, w * db(rng.uniform(-3, 0)), sec(0.08))
        # flying away: fading + darker
        tt = np.arange(len(ev)) / SR
        g = np.exp(-tt / rng.uniform(0.9, 1.6))
        ev = tv_lp(ev, 9000 * np.exp(-tt / 1.4) + 1500) * g
        pc = np.linspace(p0, p1, len(ev))
        addm(out, pan_dyn(ev, pc), sec(t0))
    calls = crow_calls()
    order = rng.permutation(len(calls))
    for j in range(n_caws):
        k, c = calls[order[j % len(calls)]]
        t = rng.uniform(0.15, dur - 1.2)
        d = min(1.0, 0.25 + t / dur)
        c = speed(c, rng.uniform(0.95, 1.05))
        c = distant(c, dist=d * 0.6, wet=0.25, dry=db(-2)) * db(rng.uniform(-6, -1) - 5 * d)
        addm(out, pan(c, rng.uniform(-0.8, 0.8)), sec(t))
    # leaves / roof grit shaken off at take-off
    ru = hp(load('rustle2'), 400, 2) * db(-16)
    addm(out, pan(fades(seg(ru, 0, 0.6), 0.005, 0.3), rng.uniform(-0.3, 0.3)), sec(0.02))
    out = verb(out, IR('street'), wet=0.35, dry=1.0)[:L + sec(1.2)]
    return out

@asset
def nb_os_crows_takeoff_01():
    y = flock(seed=101, n_birds=7, dur=5.0, n_caws=4)
    return finish('nb_os_crows_takeoff_01', y, 'S', -25, 'Flock of crows bursts off a roof: real wing flaps (several birds, staggered, flying away), alarm caws, street echo.',
                  ch=2, use='2D stereo (or 3D with spread 120) when the player startles birds')

@asset
def nb_os_crows_takeoff_02():
    y = flock(seed=202, n_birds=11, dur=6.0, n_caws=6, burst=0.8)
    return finish('nb_os_crows_takeoff_02', y, 'S', -25, 'Bigger flock take-off, longer, more caws trailing away.',
                  ch=2, use='2D stereo / 3D spread 120')

def dog_far(x, dist):
    x = hp(x, 260, 2); x = lp(x, 3400 - 1400 * dist, 2); x = lp(x, 5500, 1)
    x = eq(x, 'peak', 900, 3, 1.2)
    return mono(verb(x, IR('street_far'), wet=0.9 + 0.5 * dist, dry=db(-6 - 8 * dist)))

@asset
def nb_os_dog_whine_far_01():
    w = hp(load('dogwhine'), 200, 2)             # jedg: real dog whine
    wp = hp(load('whimper'), 200, 2)             # qubodup: Malinois whining
    b = np.zeros(sec(6.0))
    addm(b, fades(w, 0.01, 0.15), 0)
    addm(b, fades(speed(wp, 0.96), 0.01, 0.1) * db(-3), sec(2.55))
    addm(b, fades(speed(seg(w, 0.25, 1.25), 1.04), 0.02, 0.2) * db(-4), sec(3.55))
    b = b[:sec(5.0)]
    y = dog_far(b, 0.75)
    return finish('nb_os_dog_whine_far_01', y, 'M', -28, 'Stray dog whining somewhere between the blocks: real whine + whimper, far.',
                  use='3D 60-200 m')

@asset
def nb_os_dog_whine_far_02():
    h = hp(load('howl'), 150, 2)                 # betchkal: real solitary howl (wild canid)
    h = speed(h, 1.12)                           # a little higher and shorter: dog-sized
    h = trim(h, -40, 0.02, 0.5)
    wp = hp(load('whimper'), 200, 2)
    b = np.zeros(len(h) + sec(1.0))
    addm(b, fades(wp, 0.01, 0.1) * db(-6), 0)
    addm(b, fades(h, 0.05, 0.6), sec(0.75))
    y = dog_far(b, 0.95)
    return finish('nb_os_dog_whine_far_02', y, 'M', -29, 'Very far howl (real canid howl pitched up a little), short whimper before it; long street echo.',
                  use='3D 120-300 m, rare (every 3-6 min)')

@asset
def nb_os_rats_scurry_01(): return rats(301, 2.6, 'nb_os_rats_scurry_01')
@asset
def nb_os_rats_scurry_02(): return rats(302, 3.2, 'nb_os_rats_scurry_02', n_runs=3)
@asset
def nb_os_rats_scurry_03(): return rats(303, 2.2, 'nb_os_rats_scurry_03', n_runs=1, squeaks=3)

def rats(seed, dur, name, n_runs=2, squeaks=2):
    rng = np.random.default_rng(seed)
    L = sec(dur); out = np.zeros(L)
    sc = hp(load('scurry'), 300, 2)                       # real rat scurry
    leaves = np.concatenate([hp(load('rustle1'), 1500, 2), hp(load('rustle3'), 1500, 2)])
    # claw ticks: short grains of the real scurry and of dry-leaf debris
    t = rng.uniform(0.0, 0.25)
    for r in range(n_runs):
        run = rng.uniform(0.35, 0.8); end = min(dur - 0.3, t + run)
        while t < end:
            if rng.random() < 0.55:
                g0 = rng.uniform(0, len(sc) / SR - 0.06); gl = rng.uniform(0.02, 0.05)
                gr = seg(sc, g0, g0 + gl) * db(rng.uniform(-4, 0))
            else:
                g0 = rng.uniform(0, len(leaves) / SR - 0.05); gl = rng.uniform(0.012, 0.03)
                gr = seg(leaves, g0, g0 + gl) * db(rng.uniform(-14, -8))
            gr = fades(speed(gr, rng.uniform(0.9, 1.25)), 0.002, 0.008)
            addm(out, gr, sec(t))
            t += rng.uniform(0.025, 0.07)                 # 15-40 ticks per second
        t = end + rng.uniform(0.25, 0.6)                  # stop, listen
    # one stretch of the original scurry for body
    s = fades(sc, 0.01, 0.1) * db(-3)
    addm(out, s, sec(rng.uniform(0.0, max(0.01, dur - len(s) / SR - 0.2))))
    # squeaks
    sq = []
    for k in ('ratsq2', 'ratsq2', 'ratty', 'ratsq3'):
        x = hp(load(k), 900, 2)
        sq += cut_calls(x, -22, min_gap=0.04, hold=0.02)
    sq = [c for c in sq if 0.05 < len(c) / SR < 0.32]
    for j in range(squeaks):
        c = sq[rng.integers(len(sq))]
        c = speed(c, rng.uniform(0.92, 1.12)) * db(rng.uniform(-9, -4))
        addm(out, c, sec(rng.uniform(0.1, dur - 0.5)))
    out = lp(out, 11000, 2)
    y = mono(verb(out, IR('yard'), wet=0.18, dry=1.0))
    return finish(name, y, 'M', -30, 'Rats scurrying in debris (real scurry + claw ticks, stop-and-go) and squeaking; close but quiet.',
                  use='3D close (min 0.5 max 12 m), near bins, basements, walls')

# ========================================================================================
# SHEET METAL / GLASS / SWING / DOOR
# ========================================================================================
def sheet_hits():
    hits = []
    for i in range(1, 7):
        x = load(f'msheet{i}')
        x = declip(x, 0.98)
        hits.append(fades(hp(x, 60, 2), 0.001, 0.05))
    return hits

def rattle_src():
    a = hp(load('garage_open'), 120, 2); b = hp(load('garage_close', 0.0, 8.7), 120, 2)
    c = hp(declip(load('mrattle2'), 0.98), 150, 2); d = hp(load('mrattle1'), 150, 2)
    return np.concatenate([a, b, c * db(3), d * db(6)])

@asset
def nb_src_sheet_metal_flap():
    L = sec(26.0); rng = np.random.default_rng(401)
    T = L / SR
    # gust envelope: periodic in L
    g = 0.55 * periodic_noise_curve(L, 0.12, 402) + 0.25 * periodic_noise_curve(L, 0.5, 403)
    g = (g - g.min()) / (g.max() - g.min()); g = g ** 1.6
    out = np.zeros(L)
    # 1) continuous loose-panel rattle (real corrugated door / metal rattles), flutter modulated
    rt = texture(rattle_src(), L, grain=0.9, seed=404, rate_jit=0.08)
    ph = np.cumsum(2 * np.pi * (7 + 7 * g) / SR)
    ph *= (np.round(ph[-1] / (2 * np.pi)) * 2 * np.pi) / ph[-1]          # periodic
    flutter = 0.55 + 0.45 * np.abs(np.sin(ph / 2)) ** 3
    out += hp(rt, 150, 2, circ=True) * (0.08 + 0.92 * g) * flutter * db(-6)
    # 2) discrete flaps: panel lifts and slaps back (real sheet-metal hits pitched down = bigger sheet)
    hits = sheet_hits()
    t = 0.0
    while t < T:
        gi = g[sec(t) % L]
        rate = 0.25 + 2.6 * gi ** 1.5
        t += rng.exponential(1 / rate)
        if t >= T: break
        gi = g[sec(t) % L]
        h = hits[rng.integers(len(hits))]
        r = rng.uniform(0.5, 0.78)
        e = speed(h, r) * db(-14 + 14 * gi + rng.uniform(-3, 1))
        e = lp(e, 2500 + 7000 * gi, 2)
        place(out, e, t)
        if rng.random() < 0.45:          # slap back
            h2 = hits[rng.integers(len(hits))]
            place(out, lp(speed(h2, r * rng.uniform(1.05, 1.2)), 3000 + 5000 * gi, 2) * db(-20 + 12 * gi), t + rng.uniform(0.06, 0.16))
    # 3) a few heavy flaps on the strongest gusts (real metal hits on a surface)
    peaks = signal.find_peaks(np.concatenate([g, g]), height=0.7, distance=sec(5))[0]
    peaks = sorted(set(int(p) % L for p in peaks))
    for k, p in enumerate(peaks):
        h = load(f'mhit{(k % 5) + 1}')
        place(out, lp(speed(h, 0.62), 4500, 2) * db(-6), p / SR + rng.uniform(-0.1, 0.1))
    # 4) a little air around it (wind in a metal building, low and soft)
    w = texture(load('wind_metal'), L, grain=4.0, seed=405)
    out += lp(hp(w, 120, 2, circ=True), 2200, 2, circ=True) * (0.3 + 0.7 * g) * db(-17)
    out = hp(out, 70, 2, circ=True)
    y = mono(conv_circ(out, IR('yard'), wet=0.22, dry=1.0))
    return finish('nb_src_sheet_metal_flap', y, 'I', -31, 'Loose roof/fence sheet-metal panel rattling and flapping irregularly in the wind (gusty, quiet stretches between). Seamless.',
                  loop=True, use='3D on a roof edge / fence / kiosk, min 3 max 50 m; randomise start time')

def gust_bang(seed, n_slaps, pre, name, desc):
    rng = np.random.default_rng(seed)
    hits = sheet_hits(); rs = rattle_src()
    L = sec(pre + 4.5); out = np.zeros(L)
    # build-up: rattle swelling with the gust
    s0 = rng.uniform(0, len(rs) / SR - pre - 0.5)
    r = seg(rs, s0, s0 + pre + 0.3)
    env = np.linspace(0, 1, len(r)) ** 2
    addm(out, r * env * db(-8), 0)
    # big bang: panel lifted and slammed (layered real sheet hits low + garage door slam + surface hit)
    tb = pre
    slam = hp(load('garage_close', 8.85, 1.2), 50, 2)
    addm(out, speed(slam, rng.uniform(0.82, 0.92)) * db(-2), sec(tb))
    addm(out, speed(hits[rng.integers(6)], 0.5) * db(0), sec(tb + 0.004))
    addm(out, speed(load(f'mhit{rng.integers(1, 6)}'), rng.uniform(0.55, 0.7)) * db(-4), sec(tb + 0.01))
    # slap-backs and wobbling decay
    t = tb + rng.uniform(0.12, 0.2)
    for k in range(n_slaps):
        addm(out, lp(speed(hits[rng.integers(6)], rng.uniform(0.55, 0.8)), 6000 - 800 * k, 2) * db(-6 - 4 * k), sec(t))
        t += rng.uniform(0.09, 0.22) * (1 + 0.3 * k)
    s1 = rng.uniform(0, len(rs) / SR - 2.0)
    tail = seg(rs, s1, s1 + 1.8); tail *= np.exp(-np.arange(len(tail)) / SR / 0.5)
    addm(out, tail * db(-9), sec(tb + 0.05))
    out = eq(hp(out, 45, 2), 'lowshelf', 160, 3)
    y = mono(verb(out, IR('street'), wet=0.5, dry=1.0))
    y = trim(y, -60, 0.0, 0.2)
    return finish(name, y, 'M', -17, desc, use='3D on the same panel as nb_src_sheet_metal_flap (or any roof), triggered with a wind gust, min 4 max 80 m')

@asset
def nb_os_sheet_metal_gust_01(): return gust_bang(501, 3, 0.7, 'nb_os_sheet_metal_gust_01', 'Gust lifts the loose sheet: rattle swells, big metal bang, two-three slap-backs, ringing rattle decay, street echo.')
@asset
def nb_os_sheet_metal_gust_02(): return gust_bang(502, 4, 1.1, 'nb_os_sheet_metal_gust_02', 'Longer build-up, heavier bang and wobbling slap-backs.')
@asset
def nb_os_sheet_metal_gust_03(): return gust_bang(503, 2, 0.45, 'nb_os_sheet_metal_gust_03', 'Sudden short bang with a quick double slap (good jump-scare candidate, keep it rare).')

@asset
def nb_os_glass_shatter_far():
    L = sec(2.5); b = np.zeros(L)
    addm(b, speed(hp(load('pane'), 150, 2), 0.9), 0)                # window pane breaking
    addm(b, hp(load('gbreak6'), 150, 2) * db(-3), sec(0.012))
    addm(b, hp(load('gbreak3'), 150, 2) * db(-5), sec(0.03))
    addm(b, hp(declip(load('glass2'), 0.98), 150, 2) * db(-6), sec(0.02))
    # shards raining onto the pavement below
    addm(b, lp(hp(load('gbreak1'), 300, 2), 7000, 2) * db(-9), sec(0.42))
    addm(b, lp(hp(load('gbreak4'), 300, 2), 6000, 2) * db(-12), sec(0.7))
    addm(b, lp(seg(hp(load('bottle'), 300, 2), 0.25), 6000, 2) * db(-14), sec(0.95))
    b = lp(hp(b, 300, 2), 5200, 2); b = eq(b, 'peak', 2500, 2, 1.0)
    y = mono(verb(b, IR('street_far'), wet=0.95, dry=db(-3)))
    y = trim(y, -65, 0.0, 0.2)
    return finish('nb_os_glass_shatter_far', y, 'M', -24, 'A window breaks somewhere up a panel block: real pane + glass breaks, shards falling, long reverberant street echo.',
                  use='3D far (40-150 m), rare; or scripted tension beat')

@asset
def nb_src_swing_creak():
    period = 2.85; n = 7; L = sec(period * n)
    rng = np.random.default_rng(601)
    out = np.zeros(L)
    hinge = hp(load('doorhinge'), 250, 2)          # tonal rusty hinge
    crank = hp(load('crank'), 120, 2)              # metal crank groan
    sq = hp(load('doorsqueak'), 250, 2)
    chains = hp(load('chains'), 400, 2)
    amp = 0.75 + 0.25 * np.cos(2 * np.pi * np.arange(n) / n + 1.0)   # swing slowly loses / gains energy (periodic)
    for k in range(n):
        t0 = k * period
        # forward: high rusty squeal (hinge slice, slowed)
        s = rng.uniform(0.45, 1.5)
        a = speed(seg(hinge, s, s + 0.62), rng.uniform(0.78, 0.84))
        a = a * np.sin(np.linspace(0, np.pi, len(a))) ** 1.5
        place(out, a * db(-1 + 4 * (amp[k] - 1) + rng.uniform(-1, 1)), t0 + 0.30 + rng.uniform(-0.03, 0.03))
        # back: lower groan (crank groan, slight pitch up) + a little squeak
        s = rng.uniform(0.05, 0.35)
        b = speed(seg(crank, s, s + 0.8), rng.uniform(1.12, 1.2))
        b = b * np.sin(np.linspace(0, np.pi, len(b))) ** 1.2
        place(out, b * db(-5 + 4 * (amp[k] - 1) + rng.uniform(-1, 1)), t0 + period / 2 + 0.25 + rng.uniform(-0.03, 0.03))
        if rng.random() < 0.5:
            s = rng.uniform(0.6, 1.0)
            c = speed(seg(sq, s, s + 0.35), rng.uniform(0.9, 1.0)); c *= np.sin(np.linspace(0, np.pi, len(c)))
            place(out, c * db(-14), t0 + period / 2 + 0.45)
        # chain links at the turning points
        for tt in (t0 + 0.02, t0 + period / 2 + 0.02):
            s = rng.uniform(0.2, len(chains) / SR - 0.3)
            ch = lp(fades(seg(chains, s, s + 0.18), 0.005, 0.08), 7000, 2)
            place(out, ch * db(-27 + rng.uniform(-3, 2)), tt + rng.uniform(-0.04, 0.04))
    out = hp(out, 150, 2, circ=True); out = lp(out, 9000, 2, circ=True)
    y = mono(conv_circ(out, IR('yard'), wet=0.3, dry=1.0))
    return finish('nb_src_swing_creak', y, 'I', -31, 'Rusty playground swing moving by itself: slow two-way creak (high squeal forward, low groan back), chain clinks, yard slap. Seamless.',
                  loop=True, use='3D on the swing, min 2 max 35 m; can pitch 0.95-1.0 for slower motion')

def porch_creak(slow, seed):
    rng = np.random.default_rng(seed)
    a = hp(load('creak_door'), 120, 2)              # real creaking door
    a = speed(a, slow)
    w = hp(load('woodcreak1'), 120, 2)              # heavy wood stress underneath
    w = speed(seg(w, 0.2, 3.2), 0.7)
    o = hp(load('creak_open'), 150, 2)              # second door creak for the start
    b = np.zeros(len(a) + sec(1.0))
    addm(b, speed(seg(o, 0.1, 0.8), 0.8) * db(-6), 0)
    addm(b, a, sec(0.35))
    addm(b, w[:len(b)] * db(-13), sec(0.2))
    return b

@asset
def nb_os_porch_door_creak_01():
    b = porch_creak(0.72, 701)
    b = eq(b, 'peak', 700, 2.5, 1.0)
    y = mono(verb(b, IR('porch'), wet=0.45, dry=1.0))
    y = mono(verb(y, IR('street'), wet=0.25, dry=1.0))
    y = trim(y, -60, 0, 0.3)
    return finish('nb_os_porch_door_creak_01', y, 'M', -25, 'Old entrance door (pod\'ezd) opening slowly by itself: long dry creak, concrete vestibule + street.',
                  use='3D on the entrance door, min 1.5 max 30 m')

@asset
def nb_os_porch_door_creak_02():
    b = porch_creak(0.85, 702)
    th = np.zeros(sec(2.5))
    d = hp(load('frontdoor_close'), 40, 2)
    d = speed(d, 0.78)                                 # heavier door
    d = eq(d, 'lowshelf', 150, 5)
    addm(th, d, 0)
    s = sheet_hits()[3]
    addm(th, lp(speed(s, 0.7), 3000, 2) * db(-16), sec(0.01))   # loose letterbox / frame rattle
    out = np.zeros(len(b) + len(th))
    addm(out, b, 0); addm(out, th * db(3), len(b) - sec(0.55))
    out = eq(out, 'peak', 700, 2.5, 1.0)
    y = mono(verb(out, IR('porch'), wet=0.5, dry=1.0))
    y = mono(verb(y, IR('street'), wet=0.25, dry=1.0))
    y = trim(y, -60, 0, 0.3)
    return finish('nb_os_porch_door_creak_02', y, 'M', -21, 'Entrance door creaks and swings shut with a heavy wooden slam and frame rattle, vestibule echo.',
                  use='3D on the entrance door, min 1.5 max 40 m')

# ========================================================================================
# BUS 2040
# ========================================================================================
_bus = {}
def motor_harmonic(key):
    """motor whine + body rumble of an electric subway pass-by, rail clacks removed (HPSS)"""
    if CUR[0]: USED.setdefault(CUR[0], set()).add(key)
    if key in _bus: return _bus[key].copy()
    x = load(key)
    h, p = hpss(x)
    h, p = hpss(h, kh=31, kp=21)              # second pass: cleaner
    _bus[key] = h
    return h.copy()

def track_line(x, lo, hi, smooth=31):
    """dominant tonal line (Hz) in band [lo,hi], one value per sample"""
    f, t, Z = signal.stft(x, SR, nperseg=8192, noverlap=8192 - 1024)
    S = np.abs(Z); band = (f >= lo) & (f <= hi)
    pk = f[band][np.argmax(S[band], 0)]
    pk = signal.medfilt(pk, smooth)
    return np.interp(np.arange(len(x)) / SR, t, pk)

def sing_layer(fline, ratios=(1.0, 1.335, 1.782), amp_curve=None, seed=0):
    """quiet synthetic inverter 'singing': phase-continuous tones that follow the real motor line"""
    rng = np.random.default_rng(seed)
    y = np.zeros(len(fline))
    for i, r in enumerate(ratios):
        ph = np.cumsum(2 * np.pi * fline * r / SR) + rng.uniform(0, 6.28)
        y += np.sin(ph) * db(-4 * i)
    if amp_curve is not None: y *= amp_curve
    return y

def wet_tyres(L, vel, seed):
    """tyre hiss on wet asphalt: real road/traffic noise + real city rain spray, scaled by speed"""
    rng = np.random.default_rng(seed)
    hw = load('highway'); rn = load('cityrain')
    a = texture(hw, L, grain=1.5, seed=seed); b = texture(rn, L, grain=1.2, seed=seed + 1)
    a = bp(a, 250, 9000, 2); b = hp(b, 1500, 2)
    spray = (np.abs(np.convolve(rng.standard_normal(L), np.ones(480) / 480, 'same')) * 8).clip(0, 2)
    y = a * vel ** 1.4 + b * (vel ** 1.8) * (0.6 + 0.4 * spray) * db(-2)
    # brighter at speed
    return tv_lp(y, 2500 + 9000 * vel)

def bus_move(L, x_pos, vel, whine, sing, tyres, extra=None):
    """place a moving source: x_pos (m, along the street, listener at 0, 6 m to the side), returns stereo"""
    lateral = 6.0
    r = np.sqrt(x_pos ** 2 + lateral ** 2)
    g = (lateral / r)                               # 1/r, 0 dB when abeam
    air = 16000 * np.clip(lateral / r, 0.12, 1.0) ** 0.8
    p = np.clip(x_pos / r, -1, 1) * 0.9
    sig = whine + sing + tyres
    if extra is not None: sig = sig + extra
    sig = tv_lp(sig, air) * g
    return pan_dyn(sig, p)

def flatten(x, win=0.8, floor=0.08):
    """remove a recording's own slow level envelope (pass-by swell) so the motion model controls level"""
    e = np.sqrt(np.maximum(lp(x ** 2, 1.0 / win, 2), 0)) + 1e-9
    e = np.maximum(e, e.max() * floor)
    return x / e * np.median(e)

def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)

@asset
def nb_os_bus2040_arrive():
    dur = 16.0; L = sec(dur); t = np.arange(L) / SR
    t_stop = 13.6
    # velocity: cruising (11 m/s), braking from 6 s, stop at t_stop
    v = 11.0 * (1 - smoothstep(5.5, t_stop, t))
    x_pos = -np.cumsum(v[::-1])[::-1] / SR           # position relative to the stop point (0 at t_stop)
    x_pos = x_pos - 2.0                              # stops 2 m before abeam (doors in front of the player)
    vel = v / 11.0
    # motor: real decelerating subway whine (7-25 s), sped up 1.25 (higher = modern inverter)
    h = motor_harmonic('subway_in')
    mw = speed(seg(h, 7.0, 25.5), 1.25)
    mw = hp(mw, 140, 2); mw = eq(mw, 'peak', 220, -4, 0.8)
    mw = flatten(mw)
    whine = np.zeros(L); addm(whine, fades(mw, 0.05, 1.8), sec(t_stop - len(mw) / SR + 0.6))
    whine *= (0.3 + 0.7 * vel) * (0.25 + 0.75 * smoothstep(0, 2.5, t))
    fl = track_line(whine + 1e-9, 300, 1400)
    sing = sing_layer(fl * 2.0, amp_curve=(vel ** 0.7) * db(-39) * smoothstep(0, 3, t), seed=1)
    tyres = wet_tyres(L, vel, 801) * db(1)
    out = bus_move(L, x_pos, vel, whine, sing, tyres)
    # stop: brakes hold - short air pssh, suspension settles
    ps = hp(seg(load('steam1'), 0.0, 0.8), 300, 2); ps = speed(ps, 0.7)
    ps = tv_lp(ps, np.geomspace(4500, 1200, len(ps))) * np.exp(-np.arange(len(ps)) / SR / 0.35) * db(-20)
    addm(out, pan(fades(ps, 0.02, 0.2), -0.25), sec(t_stop + 0.35))
    cl = lp(load('cardoor'), 300, 2) * db(-30)
    addm(out, pan(cl, -0.25), sec(t_stop + 0.05))
    hv = lp(hp(seg(load('hvac'), 2.0, 6.0), 120, 2), 2500, 2)              # standing: roof HVAC heard from outside
    addm(out, pan(fades(hv, 1.2, 2.2), -0.25) * db(-34), sec(t_stop - 1.2))
    out = verb(out, IR('street'), wet=0.3, dry=1.0)[:L]
    out = hp(out, 30, 2)
    return finish('nb_os_bus2040_arrive', out, 'S', -22, 'Driverless electric bus "2040" arrives: inverter whine from far (real electric train motor, clacks removed, pitched up) with a faint synthetic tonal "singing", wet tyre hiss, decelerating whine, stops 2 m before abeam with an air "pssh". Approaches from the left.',
                  ch=2, use='2D stereo (scripted), or 3D on the bus with spatialBlend ~0.7 (it already pans left->centre)')

@asset
def nb_os_bus2040_depart():
    dur = 13.0; L = sec(dur); t = np.arange(L) / SR
    t_go = 1.1
    a = 1.6                                          # m/s^2, gentle
    v = np.clip(a * (t - t_go), 0, 14.0) * smoothstep(t_go, t_go + 1.0, t)
    x_pos = np.cumsum(v) / SR - 2.0
    vel = v / 11.0
    h = motor_harmonic('subway_out')
    mw = speed(seg(h, 4.5, 22.0), 1.25)
    mw = hp(mw, 140, 2); mw = eq(mw, 'peak', 220, -4, 0.8)
    mw = flatten(mw)
    whine = np.zeros(L); addm(whine, fades(mw, 1.0, 0.5), sec(t_go - 0.4))
    whine *= 0.35 + 0.65 * np.clip(vel, 0, 1)
    fl = track_line(whine + 1e-9, 300, 1400)
    sing = sing_layer(fl * 2.0, amp_curve=np.clip(vel, 0, 1) ** 0.7 * db(-39), seed=2)
    tyres = wet_tyres(L, np.clip(vel, 0, 1.3), 811) * db(1)
    out = bus_move(L, x_pos, vel, whine, sing, tyres)
    ps = hp(seg(load('steam3'), 0.0, 0.7), 300, 2); ps = speed(ps, 0.72)
    ps = tv_lp(ps, np.geomspace(4000, 1200, len(ps))) * np.exp(-np.arange(len(ps)) / SR / 0.3) * db(-20)
    addm(out, pan(fades(ps, 0.02, 0.25), -0.25), sec(0.2))       # brake release
    out = verb(out, IR('street'), wet=0.3, dry=1.0)[:L]
    out = hp(out, 30, 2)
    out = fades(out, 0.001, 2.0)
    return finish('nb_os_bus2040_depart', out, 'S', -22, 'Bus 2040 leaves: brake-release pssh, rising inverter whine (real accelerating electric train, clacks removed), wet tyres, recedes to the right.',
                  ch=2, use='2D stereo (scripted) / 3D spatialBlend ~0.7')

@asset
def nb_os_bus2040_kneel():
    L = sec(3.6); out = np.zeros(L)
    s1 = hp(load('steam1'), 250, 2); s4 = hp(load('steam4'), 250, 2)
    a1 = fades(seg(s1, 0, 0.85), 0.005, 0.25); a4 = fades(seg(s4, 0.05, 0.85), 0.2, 0.3)
    h1 = np.zeros(sec(1.45)); addm(h1, a1, 0); addm(h1, a4 * db(-2), sec(0.6))   # real air release, two valves overlapping
    h1 = speed(h1, 0.62)                                                 # bigger bellows
    n = len(h1); tt = np.arange(n) / SR
    h1 = tv_lp(h1, 5200 * np.exp(-tt / 1.3) + 900)                       # pressure drops: darker
    env = np.minimum(1, tt / 0.04) * np.exp(-tt / 1.5)
    addm(out, h1 * env, sec(0.05))
    gl = hp(load('gasleak'), 400, 2); gl = lp(speed(gl, 0.7), 5000, 2)
    addm(out, fades(gl, 0.2, 0.8) * db(-12), sec(0.3))
    hy = hp(seg(load('hydraulic'), 2.6, 4.4), 80, 2)                     # mechanical body of the system
    addm(out, fades(hy, 0.05, 0.4) * db(-15), sec(0.6))
    sv = hp(seg(load('servo2'), 1.0, 3.0), 200, 2)
    addm(out, fades(speed(sv, 0.8), 0.3, 0.5) * db(-20), sec(0.2))
    cl = lp(load('cardoor'), 300, 2)                                     # body settles on the stops
    addm(out, cl * db(-10), sec(2.55))
    y = mono(verb(out, IR('street'), wet=0.2, dry=1.0))
    y = trim(y, -60, 0.0, 0.3)
    return finish('nb_os_bus2040_kneel', y, 'M', -24, 'Air-suspension kneel: real air release (two valves, slowed), compressor/hydraulic body, soft settle thud.',
                  use='3D on the bus (door side), right after stopping')

def door_build(open_):
    out = np.zeros(sec(3.6))
    if open_:
        td = hp(load('traindoor_open'), 80, 2)
        sl = hp(load('slide_open'), 120, 2)
        ps = hp(seg(load('steam3'), 0.0, 0.5), 400, 2)
        addm(out, lp(speed(ps, 0.9), 7000, 2) * db(-12) * np.linspace(1, 0.2, len(speed(ps, 0.9))), 0)
        addm(out, td * db(0), sec(0.1))
        addm(out, lp(sl, 9000, 2) * db(-9), sec(0.45))
        sv = hp(seg(load('servo1'), 0.6, 2.2), 250, 2)
        addm(out, fades(sv, 0.15, 0.3) * db(-13), sec(0.35))       # electric drive under the panels
    else:
        td = hp(load('traindoor_close'), 80, 2)
        sl = hp(load('slide_close'), 120, 2)
        addm(out, td, 0)
        addm(out, lp(seg(sl, 0.0, 2.2), 9000, 2) * db(-10), sec(0.05))
        sv = hp(seg(load('servo1'), 0.6, 1.8), 250, 2)
        addm(out, fades(sv, 0.1, 0.3) * db(-13), sec(0.15))
        th = lp(load('cardoor'), 900, 2)                             # rubber seal thump
        addm(out, eq(th, 'lowshelf', 120, 4) * db(-3), sec(1.18))
    out = eq(out, 'peak', 3500, -2, 0.8)
    y = mono(verb(out, IR('street'), wet=0.2, dry=1.0))
    return trim(y, -60, 0.0, 0.25)

@asset
def nb_os_bus2040_door_open():
    return finish('nb_os_bus2040_door_open', door_build(True), 'M', -22, 'Modern folding/plug doors open: valve tss, real train-door mechanism + sliding panels, electric drive whir, soft end stop.',
                  use='3D on the bus doors, min 1.5 max 30 m')

@asset
def nb_os_bus2040_door_close():
    return finish('nb_os_bus2040_door_close', door_build(False), 'M', -22, 'Doors close: real train-door close + sliding panels, drive whir, rubber seal thump and lock.',
                  use='3D on the bus doors, min 1.5 max 30 m')

@asset
def nb_src_bus2040_interior():
    L = sec(24.0); out = np.zeros((L, 2))
    for ch, sd in ((0, 11), (1, 12)):
        hv = texture(load('hvac'), L, grain=3.0, seed=900 + sd)
        hv = lp(hp(hv, 90, 2, circ=True), 5500, 2, circ=True)
        mh = texture(load('machhum1'), L, grain=3.0, seed=910 + sd)
        mh = lp(hp(mh, 60, 2, circ=True), 900, 2, circ=True)
        out[:, ch] += hv * db(-2) + mh * db(-12)
    # auxiliary compressor / inverter whine: steady part of a real motor tone, pitched down, very quiet
    pt = seg(load('powertool'), 0.45, 2.05)
    pt = speed(pt, 0.62)
    tw = texture(pt, L, grain=0.8, seed=920)
    tw = bp(tw, 400, 4000, 2, circ=True)
    out += pan(tw, 0.2) * db(-23)
    # faint electronics: a quiet coil whine (synthetic, periodic) + inverter line
    T = L / SR; tt = np.arange(L) / SR
    f1 = round(7350 * T) / T; f2 = round(2*487.5 * T) / T
    coil = np.sin(2 * np.pi * f1 * tt) * (0.6 + 0.4 * np.sin(2 * np.pi * 3 * tt / T)) * db(-52)
    inv = np.sin(2 * np.pi * f2 * tt) * db(-44)
    out += pan(coil + inv, -0.3)
    out = conv_circ(out, IR('cabin'), wet=0.25, dry=1.0)
    return finish('nb_src_bus2040_interior', out, 'I', -36, 'Inside the empty driverless bus: real HVAC air, low body hum, a quiet steady auxiliary motor whine, very faint electronic coil tone. Seamless.',
                  loop=True, ch=2, use='2D stereo while the player is inside the bus (crossfade 1.5 s)')

@asset
def nb_os_bus2040_chime():
    c6 = load('glock_c6'); g5 = load('glock_g5'); c5 = load('glock_c5'); vb = load('vib_e5')
    cents = lambda c: 2 ** (c / 1200)
    n1 = c6                                   # C6
    n2 = g5                                   # G5
    n3 = speed(c5, 2 ** (4 / 12) * cents(-38))  # E5, 38 cents flat: slightly wrong
    out = np.zeros(sec(4.5))
    for i, (n, t, g) in enumerate(((n1, 0.0, 0), (n2, 0.42, -1), (n3, 0.84, 0))):
        n = lp(hp(n, 300, 2), 7000, 2)       # soft mallet, no click
        n = fades(trim(n, -60, 0.002, 2.5), 0.004, 0.6)
        addm(out, n * db(g), sec(t))
    pad = speed(hp(vb, 200, 2), cents(-38))  # bowed vibraphone E5 under the last note, same detune
    pad = fades(seg(pad, 0.3, 3.4), 0.6, 1.4)
    addm(out, pad * db(-15), sec(0.9))
    out = bp(out, 350, 9000, 2)              # through a small cabin loudspeaker
    out = eq(out, 'peak', 2400, 2.5, 1.0)
    y = mono(verb(out, IR('cabin'), wet=0.3, dry=1.0))
    y = mono(verb(y, IR('street'), wet=0.15, dry=1.0))
    y = trim(y, -65, 0.0, 0.2)
    return finish('nb_os_bus2040_chime', y, 'M', -24, 'Soft clean three-note announcement chime (real glockenspiel C6-G5-E5, the last note 38 cents flat with a bowed-vibraphone shadow): friendly, slightly wrong.',
                  use='3D on the bus loudspeaker (or 2D inside), before doors open / close')

# ========================================================================================
# verification
# ========================================================================================
def ebur(path):
    r = subprocess.run(['ffmpeg', '-nostats', '-i', path, '-af', 'ebur128=peak=true', '-f', 'null', '-'], capture_output=True, text=True).stderr
    I = float(re.findall(r'I:\s+(-?[\d.]+) LUFS', r)[-1])
    tp = float(re.findall(r'Peak:\s+(-?[\d.]+) dBFS', r)[-1])
    S = [float(v) for v in re.findall(r'S:\s*(-?[\d.]+)', r)]
    M = [float(v) for v in re.findall(r'M:\s*(-?[\d.]+)', r)]
    return I, (max(S) if S else None), (max(M) if M else None), tp

def decode(path):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-f', 'f32le', '-ar', str(SR), '-'], capture_output=True).stdout
    ch = int(subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'stream=channels', '-of', 'csv=p=0', path], capture_output=True, text=True).stdout.strip())
    return np.frombuffer(raw, np.float32).reshape(-1, ch).astype(np.float64)

def seam_check(path):
    """high-passed energy in 10 ms across the loop seam vs 99th percentile elsewhere (dB margin; <= 0 passes)"""
    x = decode(path).mean(1)
    j = np.concatenate([x[-sec(0.5):], x[:sec(0.5)]])
    hpj = hp(j, 4000, 4); hpx = hp(np.concatenate([x, x[:sec(0.5)]]), 4000, 4)
    w = sec(0.01)
    e_seam = np.sqrt(np.mean(hpj[sec(0.5) - w // 2: sec(0.5) + w // 2] ** 2))
    frames = hpx[:len(hpx) // w * w].reshape(-1, w); e = np.sqrt((frames ** 2).mean(1))
    return 20 * np.log10((e_seam + 1e-12) / (np.percentile(e, 99) + 1e-12))

def spectro(names, png):
    import matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
    fig, axs = plt.subplots(len(names), 1, figsize=(14, 2.3 * len(names)))
    axs = np.atleast_1d(axs)
    for ax, n in zip(axs, names):
        x = decode(os.path.join(OUT, n + '.ogg')).mean(1)
        Pxx, f, t, im = ax.specgram(x + 1e-10, NFFT=2048, Fs=SR, noverlap=1536, cmap='magma')
        d = 10 * np.log10(Pxx + 1e-20); im.set_clim(d.max() - 80, d.max())
        ax.set_ylim(0, 16000); ax.set_title(n, fontsize=8)
    plt.tight_layout(); plt.savefig(png, dpi=60); plt.close()

def main():
    sel = sys.argv[1:]
    names = [n for n in ASSETS if not sel or any(s in n for s in sel)]
    for n in names:
        CUR[0] = n
        print(n, flush=True)
        ASSETS[n]()
    CUR[0] = None
    res = {}
    for n in names:
        p = os.path.join(OUT, n + '.ogg')
        I, S, M, tp = ebur(p)
        r = REPORT[n]; r.update(I=I, S=S, M=M, TP=tp)
        if r['loop']: r['seam_db'] = seam_check(p)
        res[n] = r
        print(f'{n:32s} I {I:6.1f}  Smax {S if S is not None else float("nan"):6.1f}  Mmax {M:6.1f}  TP {tp:6.1f}' + (f"  seam {r['seam_db']:+.1f} dB" if r['loop'] else ''))
    # merge with previous runs (partial rebuilds)
    jp = os.path.join(WAVD, 'report.json')
    old = json.load(open(jp)) if os.path.exists(jp) else {}
    old.update(res)
    json.dump(old, open(jp, 'w'), indent=1)
    json.dump({k: v for k, v in SRC.items()}, open(os.path.join(WAVD, 'sources.json'), 'w'), indent=1)

if __name__ == '__main__':
    main()
