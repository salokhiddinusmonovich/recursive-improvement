#!/usr/bin/env python3
"""Audio v2 - ROBOT + SCARE sounds built from real CC0 / CC BY recordings.

Re-runnable:  python3 -I tools/audio/v2_robot.py [name_filter]
Sources live in /home/claude/dl_cc0 (see SRC table at the bottom / MANIFEST).
WAV masters -> /home/claude/audio_src/v2/robot/, OGG -> Assets/NightBuild/Audio/{Robot,Scare}/
Synthesis is used only as quiet sub weight (sine thumps) and the reverb IRs (decaying noise).
"""
import os, sys, subprocess, json, re, hashlib
from fractions import Fraction
import numpy as np
import soundfile as sf
from scipy import signal

SR = 48000
D = '/home/claude/dl_cc0'
OC = D + '/Meta-open-sound/files/corpora/oculus-audio-pack/ogg/'
O3 = D + '/opengameart-sound-effect-3/files/'
O8 = D + '/opengameart-sound-effect-8/files/'
O9 = D + '/opengameart-sound-effect-9/files/'
O10 = D + '/opengameart-sound-effect-10/files/'
O11 = D + '/opengameart-sound-effect-11/files/'
O12 = D + '/opengameart-sound-effect-12/files/'
LV = D + '/CC0-Public-Domain-Sounds/files/'
RX = D + '/robot_extra/'
LX = RX + 'lavender/'
M27 = O9 + '27-metal-audio-samples-sfx/27-Metal-Audio-Samples-blacklodgegames.com_/27-Metal-Audio-Samples-blacklodgegames.com/'

MASTER = '/home/claude/audio_src/v2/robot/'
CACHE = MASTER + '_cache/'
PNG = '/home/claude/audio_src/v2_png/robot/'
OUT_ROBOT = '/home/claude/repo/Assets/NightBuild/Audio/Robot/'
OUT_SCARE = '/home/claude/repo/Assets/NightBuild/Audio/Scare/'
for d in (MASTER, CACHE, PNG):
    os.makedirs(d, exist_ok=True)

USED = {}          # output name -> set of source paths
_cur = [None]


# ----------------------------------------------------------------- I/O
def load(path):
    """Decode any file to mono float32 @48k (cached)."""
    if _cur[0]:
        USED.setdefault(_cur[0], set()).add(path)
    key = CACHE + hashlib.md5(path.encode()).hexdigest() + '.npy'
    if os.path.exists(key):
        return np.load(key)
    r = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-f', 'f32le', '-ac', '1',
                        '-ar', str(SR), '-'], capture_output=True)
    x = np.frombuffer(r.stdout, dtype=np.float32).astype(np.float64)
    if len(x) == 0:
        raise RuntimeError('cannot decode ' + path)
    x = x - np.mean(x)
    np.save(key, x)
    return x


def sec(t):
    return int(round(t * SR))


def seg(x, t0, t1=None, fi=0.003, fo=0.01):
    a = sec(t0)
    b = len(x) if t1 is None else min(len(x), sec(t1))
    y = x[a:b].copy()
    return fade(y, fi, fo)


def fade(y, fi=0.003, fo=0.01):
    y = y.copy()
    ni, no = min(len(y), sec(fi)), min(len(y), sec(fo))
    sh = (lambda e: e[:, None]) if y.ndim == 2 else (lambda e: e)
    if ni > 0:
        y[:ni] *= sh(np.sin(np.linspace(0, np.pi / 2, ni)) ** 2)
    if no > 0:
        y[-no:] *= sh(np.cos(np.linspace(0, np.pi / 2, no)) ** 2)
    return y


def norm(y, peak=1.0):
    m = np.max(np.abs(y)) + 1e-12
    return y * (peak / m)


def db(g):
    return 10 ** (g / 20.0)


# ----------------------------------------------------------------- DSP
def _sos(kind, f, order=2):
    if kind == 'bp':
        return signal.butter(order, [f[0] / (SR / 2), min(0.999, f[1] / (SR / 2))], 'bandpass', output='sos')
    return signal.butter(order, min(0.999, f / (SR / 2)), kind, output='sos')


def hp(x, f, order=2):
    return signal.sosfilt(_sos('highpass', f, order), x, axis=0)


def lp(x, f, order=2):
    return signal.sosfilt(_sos('lowpass', f, order), x, axis=0)


def bp(x, f0, f1, order=2):
    return signal.sosfilt(_sos('bp', (f0, f1), order), x, axis=0)


def peq(x, f, gain_db, q=1.0):
    """RBJ peaking EQ."""
    A = 10 ** (gain_db / 40); w = 2 * np.pi * f / SR; al = np.sin(w) / (2 * q)
    b = [1 + al * A, -2 * np.cos(w), 1 - al * A]; a = [1 + al / A, -2 * np.cos(w), 1 - al / A]
    return signal.lfilter(np.array(b) / a[0], np.array(a) / a[0], x, axis=0)


def pitch(x, r):
    """Varispeed by constant ratio r (r<1 = lower and longer), tape style."""
    if abs(r - 1) < 1e-4:
        return x.copy()
    fr = Fraction(r).limit_denominator(200)
    return signal.resample_poly(x, fr.denominator, fr.numerator)


def varispeed(x, rate):
    """rate: array of playback speed per OUTPUT sample (or callable of t)."""
    idx = np.cumsum(rate)
    idx = idx[idx < len(x) - 2]
    return np.interp(idx, np.arange(len(x)), x)


def ramp(n, a, b, curve=1.0):
    t = np.linspace(0, 1, n) ** curve
    return a + (b - a) * t


def smooth_noise(n, rate_hz, rng):
    k = max(4, int(n / SR * rate_hz) + 4)
    pts = rng.uniform(-1, 1, k)
    return np.interp(np.linspace(0, k - 3, n), np.arange(k), pts)


def comb(x, f, g):
    D_ = max(1, int(SR / f))
    a = np.zeros(D_ + 1); a[0] = 1; a[-1] = -g
    return signal.lfilter([1 - g], a, x)


def onset(x, thr=0.3):
    m = np.max(np.abs(x)) + 1e-12
    return int(np.argmax(np.abs(x) > thr * m))


def loudest(x, dur):
    n = sec(dur)
    if len(x) <= n:
        return 0.0
    e = np.convolve(x ** 2, np.ones(sec(0.02)), 'same')
    c = np.cumsum(e); w = c[n:] - c[:-n]
    return int(np.argmax(w)) / SR


def place(out, x, t, g_db=0.0, align=False, pan=None):
    """Mix x into out at time t (s). align=True aligns x's transient to t.
    out may be mono (N,) or stereo (N,2); pan in [-1,1] for stereo."""
    a = sec(t) - (onset(x) if align else 0)
    if a < 0:
        x = x[-a:]; a = 0
    n = min(len(x), len(out) - a)
    if n <= 0:
        return out
    y = x[:n] * db(g_db)
    if out.ndim == 2:
        if y.ndim == 1:
            p = 0.0 if pan is None else pan
            gl, gr = np.cos((p + 1) * np.pi / 4), np.sin((p + 1) * np.pi / 4)
            out[a:a + n, 0] += y * gl * np.sqrt(2)
            out[a:a + n, 1] += y * gr * np.sqrt(2)
        else:
            out[a:a + n] += y
    else:
        out[a:a + n] += y if y.ndim == 1 else y.mean(1)
    return out


def sub_thump(dur, f0, f1, decay, rng=None):
    """Quiet synthetic sub-weight glue (sine sweep with exp decay)."""
    n = sec(dur); t = np.arange(n) / SR
    f = f1 + (f0 - f1) * np.exp(-t / 0.08)
    ph = 2 * np.pi * np.cumsum(f) / SR
    env = np.exp(-t / decay) * (1 - np.exp(-t / 0.002))
    return np.sin(ph) * env


def make_ir(rt_lo, rt_mid, rt_hi, length=None, predelay=0.01, stereo=False, er=8, er_span=0.05,
            seed=1, bright=1.0):
    """Synthetic room IR: band-split decaying noise + sparse early reflections."""
    rng = np.random.default_rng(seed)
    L = length or max(rt_lo, rt_mid) * 1.1
    n = sec(L); t = np.arange(n) / SR
    chans = []
    for c in range(2 if stereo else 1):
        nz = rng.standard_normal(n)
        lo = lp(nz, 400, 2); hi = hp(nz, 3500, 2) * bright; mid = nz - lo - hp(nz, 3500, 2)
        y = (lo * np.exp(-6.91 * t / rt_lo) + mid * np.exp(-6.91 * t / rt_mid) +
             hi * np.exp(-6.91 * t / rt_hi))
        y *= 1 - np.exp(-t / 0.012)  # soft onset of the diffuse tail
        for k in range(er):
            tk = predelay + rng.uniform(0.003, er_span)
            if sec(tk) < n:
                y[sec(tk)] += rng.choice([-1, 1]) * rng.uniform(0.6, 2.5) * np.exp(-tk / 0.06) * 8
        pd = np.zeros(sec(predelay))
        y = np.concatenate([pd, y])[:n]
        chans.append(y / np.sqrt(np.sum(y ** 2)))
    return np.stack(chans, 1) if stereo else chans[0]


def reverb(x, ir, wet_db, dry=1.0):
    """Convolve (mono x with mono/stereo IR). Returns same length + tail."""
    if ir.ndim == 1:
        w = signal.fftconvolve(x if x.ndim == 1 else x.mean(1), ir)
        out = np.zeros(len(w)); out[:len(x)] += (x if x.ndim == 1 else x.mean(1)) * dry
        return out + w * db(wet_db)
    xm = x if x.ndim == 1 else x
    if xm.ndim == 1:
        wl = signal.fftconvolve(xm, ir[:, 0]); wr = signal.fftconvolve(xm, ir[:, 1])
        out = np.zeros((len(wl), 2)); out[:len(xm), 0] += xm * dry; out[:len(xm), 1] += xm * dry
    else:
        wl = signal.fftconvolve(xm[:, 0], ir[:, 0]); wr = signal.fftconvolve(xm[:, 1], ir[:, 1])
        out = np.zeros((len(wl), 2)); out[:len(xm)] += xm * dry
    out[:, 0] += wl * db(wet_db); out[:, 1] += wr * db(wet_db)
    return out


def body(x, amount=0.25, src=None):
    """Colour a sound with a REAL metal resonance (convolution with the decay of a recorded
    dull metal collision) = 'inside the robot's chassis'."""
    src = src or (M27 + 'dull_metal_collision_07_44k_32bit_stereo.wav')
    r = load(src)
    o = onset(r, 0.5)
    ir = fade(r[o + sec(0.004): o + sec(0.35)], 0.002, 0.15)
    ir = hp(ir, 150) / (np.sqrt(np.sum(ir ** 2)) + 1e-12)
    w = signal.fftconvolve(x, ir)[:len(x)]
    w = w * (np.sqrt(np.mean(x ** 2)) / (np.sqrt(np.mean(w ** 2)) + 1e-12))
    return x * (1 - amount) + w * amount


def decay(x, tau, hold=0.0):
    t = np.arange(len(x)) / SR
    return x * np.where(t < hold, 1.0, np.exp(-(t - hold) / tau))


def fit(x, dur):
    n = sec(dur)
    if x.ndim == 1:
        y = np.zeros(n); y[:min(n, len(x))] = x[:n]
    else:
        y = np.zeros((n, x.shape[1])); y[:min(n, len(x))] = x[:n]
    return y


def make_loop(x, dur, xf):
    """x must be >= dur+xf long. Crossfade tail [dur:dur+xf] into head -> seamless."""
    n, f = sec(dur), sec(xf)
    y = x[:n].copy()
    t = np.linspace(0, np.pi / 2, f)
    fin, fout = np.sin(t), np.cos(t)
    if y.ndim == 2:
        fin, fout = fin[:, None], fout[:, None]
    y[:f] = y[:f] * fin + x[n:n + f] * fout
    return y


# ----------------------------------------------------------------- loudness
_KB1 = ([1.53512485958697, -2.69169618940638, 1.19839281085285], [1, -1.69065929318241, 0.73248077421585])
_KB2 = ([1.0, -2.0, 1.0], [1, -1.99004745483398, 0.99007225036621])


def kweight(x):
    y = signal.lfilter(*_KB1, x, axis=0)
    return signal.lfilter(*_KB2, y, axis=0)


def momentary_max(x, win=0.4):
    y = kweight(x)
    p = y ** 2 if y.ndim == 1 else (y ** 2).sum(1)
    n = sec(win)
    if len(p) < n:
        p = np.concatenate([p, np.zeros(n - len(p))])
    c = np.concatenate([[0], np.cumsum(p)])
    w = (c[n:] - c[:-n]) / n
    return -0.691 + 10 * np.log10(np.max(w[::sec(0.01)]) + 1e-12)


def integrated(x):
    y = kweight(x)
    p = y ** 2 if y.ndim == 1 else (y ** 2).sum(1)
    n, h = sec(0.4), sec(0.1)
    blocks = np.array([p[i:i + n].mean() for i in range(0, max(1, len(p) - n), h)])
    l = -0.691 + 10 * np.log10(blocks + 1e-12)
    blocks = blocks[l > -70]
    rel = -0.691 + 10 * np.log10(blocks.mean()) - 10
    l = -0.691 + 10 * np.log10(blocks + 1e-12)
    return -0.691 + 10 * np.log10(blocks[l > rel].mean())


def true_peak(x):
    y = signal.resample_poly(x, 4, 1, axis=0)
    return 20 * np.log10(np.max(np.abs(y)) + 1e-12)


# ----------------------------------------------------------------- render
RESULTS = {}


def finish(name, x, folder, target=None, mode='M', tp=-1.0, stereo=False, desc='', loop=False):
    """Gain-stage (no limiter, no compression), write WAV master + OGG, measure OGG."""
    x = np.asarray(x, dtype=np.float64)
    if stereo and x.ndim == 1:
        x = np.stack([x, x], 1)
    if not stereo and x.ndim == 2:
        x = x.mean(1)
    x = hp(x, 22, 2) if not loop else x    # rumble/DC guard (loops: keep seam intact)
    if target is not None:
        cur = momentary_max(x) if mode == 'M' else integrated(x)
        x = x * db(target - cur)
    g = 0.0
    tpk = true_peak(x)
    if tpk > tp - 0.3:
        x = x * db(tp - 0.3 - tpk)
    wav = MASTER + name + '.wav'
    out = (OUT_ROBOT if folder == 'Robot' else OUT_SCARE) + name + '.ogg'
    for attempt in range(6):
        y = x * db(g)
        sf.write(wav, y.astype(np.float32), SR, subtype='FLOAT')
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '6',
                        '-ar', str(SR), out], check=True)
        m = measure(out)
        if m['tp'] <= tp:
            break
        g -= (m['tp'] - tp) + 0.15
    m['dur'] = len(x) / SR; m['ch'] = 2 if stereo else 1; m['desc'] = desc; m['loop'] = loop
    m['folder'] = folder
    if loop:
        m['seam'] = seam_check(out)
    RESULTS[name] = m
    print(f"{folder}/{name:28s} {m['dur']:5.2f}s ch{m['ch']} I{m['I']:6.1f} Mmax{m['Mmax']:6.1f} "
          f"Smax{m['Smax']:6.1f} TP{m['tp']:5.1f}" + (f" seam{m['seam']:.3f}" if loop else ''))
    return m


def measure(path):
    """ffmpeg ebur128 on the final OGG. I and true peak from the plain file; M/S maxima from a copy
    padded with 0.4 s silence before and 3 s after, so short one-shots get full windows."""
    def run(af):
        r = subprocess.run(['ffmpeg', '-nostats', '-v', 'verbose', '-i', path, '-af', af, '-f', 'null', '-'],
                           capture_output=True, text=True)
        return r.stderr
    t = run('ebur128=peak=true:framelog=verbose')
    tp_ = run('adelay=400:all=1,apad=pad_dur=3,ebur128=peak=true:framelog=verbose')
    Ms = [float(v) for v in re.findall(r'M:\s*(-?[\d.]+)', tp_)]
    Ss = [float(v) for v in re.findall(r'S:\s*(-?[\d.]+)', tp_)]
    I = re.findall(r'I:\s*(-?[\d.]+) LUFS', t)
    tp = re.findall(r'Peak:\s*(-?[\d.inf]+) dBFS', t)
    def f(v):
        try:
            return float(v)
        except ValueError:
            return -99.0
    return {'I': f(I[-1]) if I else -99, 'Mmax': max(Ms) if Ms else -99, 'Smax': max(Ss) if Ss else -99,
            'tp': f(tp[-1]) if tp else -99}


def seam_check(path):
    """Decode OGG; compare sample jump across the loop point with typical sample diffs."""
    r = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-f', 'f32le', '-ac', '1', '-'], capture_output=True)
    y = np.frombuffer(r.stdout, dtype=np.float32)
    d = np.abs(np.diff(y)); jump = abs(float(y[0]) - float(y[-1]))
    return float(jump / (np.percentile(d, 99) + 1e-9))


def spectro(name, x):
    import matplotlib
    matplotlib.use('Agg')
    import matplotlib.pyplot as plt
    xm = x if x.ndim == 1 else x.mean(1)
    fig, ax = plt.subplots(2, 1, figsize=(10, 5), sharex=True)
    t = np.arange(len(xm)) / SR
    ax[0].plot(t, xm, lw=0.4); ax[0].set_ylim(-1, 1); ax[0].set_title(name)
    ax[1].specgram(xm + 1e-9, NFFT=2048, Fs=SR, noverlap=1536, cmap='magma', vmin=-130)
    ax[1].set_ylim(0, 16000)
    fig.tight_layout(); fig.savefig(PNG + name + '.png', dpi=80); plt.close(fig)


# ----------------------------------------------------------------- sources
SERVO1 = OC + 'MOTRSrvo_Servo_OS_01.ogg'
SERVO2 = OC + 'MOTRSrvo_Servo_OS_02.ogg'
HYDR = OC + 'MACHInd_Hydraulic_OS_01.ogg'
STEPS_M = O8 + 'metal-footsteps-on-concrete/metal_steps_48k24b/metal_steps_%02d.wav'
SHOE_W = OC + 'FEETHmn_ShoeConcreteWalk_OS_%02d.ogg'
SHOE_R = OC + 'FEETHmn_ShoeConcreteRun_OS_%02d.ogg'
SHOE_M = OC + 'FEETHmn_ShoeMetalWalk_OS_%02d.ogg'
DROP = OC + 'METLImpt_MetalObjDrop_OS_%02d.ogg'
HIT = OC + 'METLImpt_MetalHitSurface_OS_%02d.ogg'
ANVIL = OC + 'METLImpt_HammerAnvil_OS_01.ogg'
LEVER = OC + 'MECHLvr_LeverPull_OS_%02d.ogg'
HATCH_C = OC + 'DOORMetl_HatchClose_OS_01.ogg'
HATCH_O = OC + 'DOORMetl_HatchOpen_OS_01.ogg'
GARAGE_O = OC + 'DOORMetl_GarageDoorOpen_OS_01.ogg'
SCRATCH = OC + 'METLFric_ScratchCreepy_OS_%02d.ogg'
SCRATCH_R = OC + 'METLFric_ScratchCreepyReverb_OS_%02d.ogg'
CREAK_W = OC + 'WOODFric_CreaksCreepy_OS_%02d.ogg'
CHAINS = OC + 'CHAINMvmt_ChainsCreepy_OS_%02d.ogg'
CREATURE = OC + 'CREAMnstr_CreatureCreepy_OS_%02d.ogg'
SCREAM = OC + 'VOXScrm_MaleScream_OS_%02d.ogg'
BREATH_M = OC + 'HMNBrth_MaleBreathing_OS_01.ogg'
WHISPER = OC + 'VOXWhsp_WhispersCreepy_OS_01.ogg'
VALVE = OC + 'WATRPlmb_ValveTurn_OS_01.ogg'
EBOX = OC + 'METLHndl_ElectricBoxOpen_OS_01.ogg'
HUM = OC + 'MACHMisc_MachineHum_LOOP_01.ogg'
DCOLL = M27 + 'dull_metal_collision_%02d_44k_32bit_stereo.wav'
GRIT = M27 + 'metal_grit_%02d_44k_32bit_stereo.wav'
RAPID = M27 + 'rapid_clangs_01_44k_32bit_stereo.wav'
WOBBLE = M27 + 'wobble_%02d_44k_32bit_stereo.wav'
MECH = O9 + 'mechanical-sounds/'
MIMP = O9 + 'metal-impact-sounds/'
SCRAPE = O10 + 'scrapes/scrapes/scrape-%d.wav'
CLICKS = O12 + '7-mechanical-clicks-and-buzzes/mechanical/mechanical/mechanical_clicks-%02d.flac'
MBUTTON = O12 + '7-mechanical-clicks-and-buzzes/mechanical/mechanical/mechanical_button-01.flac'
STEAM = O12 + 'steam-release-sounds/steam_hisses/steam hisses - Marker #%d.wav'
DEFECT = O12 + 'defect-motor-loop/fan_interval.wav'
HEART = O12 + 'heartbeat-single-sound/heartbeat.mp3_.flac'
BUZZ = O9 + 'electric-buzz/buzz_0.ogg'
WM = LV + '100-CC0-wood-metal-SFX/'
LOOPS30 = LV + '30-cc0-sfx-loops/'
HINGE = LV + 'bb - Toolbox Rummaging (Sept 2021)/Metal Hinge %d.wav'
BRUSH = LV + 'bb - Toolbox Rummaging (Sept 2021)/Big Metal Brush %d.wav'
CREAKY_DOOR = O3 + 'creaky-door-hinge-spooky/creaky_door_hinge.wav'
SNARL = RX + 'oga-10/monster-snarls/'
PWROFF = RX + 'oga-10/machine-shutting-down/MachinePowerOff.ogg'
ENGINE = RX + 'oga-10/enginemechanic-working-sound/loop.flac'
MEXPL = RX + 'oga-8/mechanical-explosion/mechanical_explosion.wav'
FISH = RX + 'oga-8/monster-ripping-into-fish/monstereatingfish_0.mp3'
TOAST = RX + 'oga-8/crunch-sounds-burnt-toast/crunch_%d.ogg'
GAS = RX + 'oga-3/compressed-gas-leak-sfx/compressed_gas_leak_0.ogg'
BITE = RX + 'oga-3/crunchy-bite/crunchybite_0.ogg'
CAN = LX + 'Micro Pack - Small Can/'
KNIFE = LX + 'Micro Pack - Kitchen Knives/'
SAW = LX + 'bb - Japanese Pull Saw (Oct 2021)/'


def transient_x(x, pre=0.002, dur=0.4, thr=0.3):
    o = onset(x, thr)
    return fade(x[max(0, o - sec(pre)): o + sec(dur)], 0.001, min(0.1, dur / 3))


def transient(path, pre=0.002, dur=0.4, thr=0.3):
    x = load(path); o = onset(x, thr)
    return fade(x[max(0, o - sec(pre)): o + sec(dur)], 0.001, min(0.1, dur / 3))


# ===================================================================== ROBOT
IR_TILE = make_ir(1.3, 1.5, 0.9, predelay=0.012, er=10, er_span=0.04, seed=11, bright=1.2)
IR_CONC = make_ir(1.0, 1.1, 0.6, predelay=0.010, er=8, er_span=0.05, seed=12)
IR_OUT = make_ir(0.5, 0.45, 0.25, length=0.8, predelay=0.03, er=4, er_span=0.15, seed=13, bright=0.6)
IR_SMALL = make_ir(0.6, 0.7, 0.4, predelay=0.006, er=8, er_span=0.03, seed=14)
IR_HALL_ST = make_ir(2.6, 2.3, 1.2, predelay=0.02, stereo=True, er=12, er_span=0.08, seed=15)
IR_BIG_ST = make_ir(3.2, 2.8, 1.4, predelay=0.03, stereo=True, er=14, er_span=0.1, seed=16)
IR_ROOM_ST = make_ir(1.1, 1.0, 0.6, predelay=0.012, stereo=True, er=10, er_span=0.05, seed=17)
IR_FAR = make_ir(3.5, 3.0, 1.0, predelay=0.06, er=10, er_span=0.2, seed=18, bright=0.5)


def servo_piece(src, t0, dur, r, glide=None, lo=None):
    x = load(src)
    raw = seg(x, t0, t0 + dur * r * (1.3 if glide else 1.0) + 0.05, 0.002, 0.002)
    if glide is not None:
        n = sec(dur)
        y = varispeed(raw, ramp(n, r * glide[0], r * glide[1]))
    else:
        y = pitch(raw, r)[:sec(dur)]
    if lo:
        y = lp(y, lo)
    return y


def whine(dur, r, glide=(1.0, 1.0), t0=0.15):
    """Tonal pump/servo whine from the real hydraulic recording (0.1-2.7 s has harmonic lines)."""
    h = load(HYDR)[sec(0.1):sec(2.7)]
    h = np.concatenate([h, h[::-1], h])
    a = sec(t0)
    y = varispeed(h[a:], ramp(sec(dur), r * glide[0], r * glide[1]))
    return hp(y, 120)


def robot_steps():
    rng = np.random.default_rng(7)
    picks = {'tile': [6, 14, 21, 22], 'concrete': [1, 5, 16, 20], 'asphalt': [4, 8, 13, 15]}
    shoe = {'tile': [3, 1, 4, 2], 'concrete': [2, 5, 1, 4], 'asphalt': [1, 3, 4, 5]}
    clank = [DCOLL % 13, WM + 'metal_sheet_06.ogg', DCOLL % 9, WM + 'metal_hit_03.ogg']
    for surf in ('tile', 'concrete', 'asphalt'):
        for i in range(4):
            name = f'nb_robot_step_{surf}_{i + 1:02d}'; _cur[0] = name
            L = 0.65 if surf == 'asphalt' else 0.8
            out = np.zeros(sec(L))
            # 1 metal foot (real metal footsteps on concrete), pitched down for mass
            m = transient(STEPS_M % picks[surf][i], dur=0.25)
            m = pitch(m, rng.uniform(0.72, 0.82))
            place(out, m, 0.01, -4, align=True)
            # 2 surface body
            if surf == 'asphalt':
                s = pitch(transient(SHOE_R % shoe[surf][i], dur=0.2), 0.75)
                s = lp(s, 5000)
                grit = pitch(seg(load(TOAST % (7 if i % 2 else 9)), 0, 0.25, 0.001, 0.08), 0.55)
                place(out, lp(hp(grit, 300), 4500), 0.012, -16, align=True)
            elif surf == 'tile':
                s = hp(pitch(transient(SHOE_W % shoe[surf][i], dur=0.2), 0.9), 400)
            else:
                s = pitch(transient(SHOE_W % shoe[surf][i], dur=0.2), 0.72)
                s = lp(s, 6000)
            place(out, s, 0.01, -9 if surf == 'tile' else -8, align=True)
            # 3 chassis clank (real metal hit), pitched low
            c = hp(pitch(transient(clank[i], dur=0.35), rng.uniform(0.55, 0.7)), 150)
            place(out, c, 0.016, -11, align=True)
            # 4 low thud: heavy metal object drop, pitched way down + quiet sub glue
            ths = [(DROP % 4, 0.55), (WOBBLE % 5, 0.6), (DROP % 4, 0.47), (WOBBLE % 1, 0.5)]
            ts, tr = ths[(i + {'tile': 0, 'concrete': 1, 'asphalt': 2}[surf]) % 4]
            th = decay(lp(pitch(transient(ts, dur=0.5), tr * rng.uniform(0.95, 1.05)), 260), 0.06, 0.02)
            th = th * (np.sqrt(np.mean(m ** 2)) / (np.sqrt(np.mean(th[:len(m)] ** 2)) + 1e-9)) * 0.8
            place(out, th, 0.01, 0, align=True)
            place(out, sub_thump(0.25, rng.uniform(80, 110), rng.uniform(38, 50), 0.07), 0.01, -16)
            # 5 joint squeak tail on some variants
            if i in (1, 3):
                sq = load(MECH + ('squeakyclick1.wav' if i == 1 else 'squeakyclick2.wav'))
                sq = hp(pitch(fade(sq[onset(sq):onset(sq) + sec(0.3)], 0.002, 0.08), rng.uniform(0.8, 0.95)), 500)
                place(out, sq, 0.16 + 0.03 * i, -13)
            out = peq(out, 2800, -2, 0.8)
            ir, wet = {'tile': (IR_TILE, -17), 'concrete': (IR_CONC, -20), 'asphalt': (IR_OUT, -24)}[surf]
            out = fade(fit(reverb(out, ir, wet), L), 0.0005, 0.12)
            finish(name, out, 'Robot', target=-21, desc=f'UNIT-7 heavy metal footstep on {surf}, take {i + 1}' +
                   (' (joint squeak tail)' if i in (1, 3) else ''))
            if surf == 'tile' and i == 0:
                spectro(name, out)


def robot_run():
    rng = np.random.default_rng(8)
    picks = [17, 18, 6, 21]
    for i in range(4):
        name = f'nb_robot_run_{i + 1:02d}'; _cur[0] = name
        L = 0.6; out = np.zeros(sec(L))
        m = pitch(transient(STEPS_M % picks[i], dur=0.25), rng.uniform(0.8, 0.88))
        place(out, m, 0.008, -4, align=True)
        s = lp(pitch(transient(SHOE_R % (i + 1), dur=0.18), 0.7), 6000)
        place(out, s, 0.008, -7, align=True)
        ts = [DROP % 4, WOBBLE % 5, WOBBLE % 1, DROP % 4][i]
        th = decay(lp(pitch(transient(ts, dur=0.45), [0.6, 0.62, 0.52, 0.5][i]), 300), 0.05, 0.02)
        th = th * (np.sqrt(np.mean(m ** 2)) / (np.sqrt(np.mean(th[:len(m)] ** 2)) + 1e-9)) * 0.8
        place(out, th, 0.008, 0, align=True)
        place(out, sub_thump(0.2, 100, 45, 0.05), 0.008, -14)
        sk = seg(load(SCRAPE % (1 + i % 2)), 0.05 + 0.1 * i, 0.25 + 0.1 * i, 0.005, 0.08)
        place(out, lp(pitch(sk, 0.85), 5000), 0.03, -12)
        ch = seg(load(CHAINS % (1 + i % 2)), 0.5 + 0.7 * i, 0.75 + 0.7 * i, 0.005, 0.1)
        place(out, hp(ch, 800), 0.05, -16)
        c = hp(pitch(transient(DCOLL % (3 + i), dur=0.25), 0.6), 200)
        place(out, c, 0.012, -10, align=True)
        out = fade(fit(reverb(out, IR_CONC, -21), L), 0.0005, 0.1)
        finish(name, out, 'Robot', target=-19, desc=f'UNIT-7 running (charging) footstep, take {i + 1}: heavier, skid + chain rattle')


def robot_servos():
    rng = np.random.default_rng(9)
    cfg = [(SERVO2, 0.3, 0.55, 0.72, (1.0, 1.12)), (SERVO2, 1.6, 0.65, 0.85, (1.1, 0.92)),
           (SERVO1, 0.25, 0.8, 0.62, (0.9, 1.15)), (SERVO2, 4.6, 0.45, 0.95, (1.15, 0.95))]
    ends = [MECH + 'lightclunk1.wav', CLICKS % 5, MECH + 'clank1.wav', CLICKS % 1]
    for i, (src, t0, dur, r, gl) in enumerate(cfg):
        name = f'nb_robot_servo_short_{i + 1:02d}'; _cur[0] = name
        out = np.zeros(sec(dur + 0.35))
        lo = servo_piece(src, t0, dur, r, glide=gl)
        hi = servo_piece(src, t0 + 0.4, dur, r * 1.5, glide=gl)
        wh = whine(dur, [0.8, 1.0, 0.7, 1.1][i], gl, 0.2 + 0.4 * i)
        core = lo + 0.3 * hp(hi, 1500)
        core[:len(wh)] += wh * db(-4) * np.sqrt(np.mean(lo ** 2)) / (np.sqrt(np.mean(wh ** 2)) + 1e-9)
        core = fade(core, 0.012, 0.05)
        place(out, core, 0.0, 0)
        tick = seg(load(CLICKS % 3), 0.1 + 0.2 * i, 0.1 + 0.2 * i + dur, 0.005, 0.03)
        place(out, pitch(tick, 0.8), 0.02, -12)
        e = transient(ends[i], dur=0.25)
        place(out, pitch(e, 0.8), dur - 0.02, -6, align=True)
        out = body(out, 0.3)
        out = fade(fit(reverb(out, IR_SMALL, -22), dur + 0.35), 0.002, 0.1)
        finish(name, out, 'Robot', target=-21, desc=f'Servo move one-shot {i + 1}: real servo, pitched/glided, gear ticks, stop clunk')
        if i == 0:
            spectro(name, out)


def robot_servo_loop():
    name = 'nb_robot_servo_loop'; _cur[0] = name
    rng = np.random.default_rng(10)
    dur, xf = 15.0, 1.0
    N = sec(dur + xf + 0.5)
    s2 = load(SERVO2)
    core = s2[sec(0.2):sec(6.3)]
    src = core
    while len(src) < N * 1.4:  # make a long source by crossfaded repeats
        f = sec(0.3); t = np.linspace(0, np.pi / 2, f)
        src = np.concatenate([src[:-f], src[-f:] * np.cos(t) + core[:f] * np.sin(t), core[f:]])
    # irregular motion: slow drift + jerky moves
    rate = 0.62 + 0.08 * smooth_noise(N, 0.7, rng)
    amp = 0.35 + 0.1 * smooth_noise(N, 1.3, rng)
    t = 0.2
    while t < dur + xf:
        L = rng.uniform(0.25, 0.9); a, b = sec(t), min(N, sec(t + L))
        up = rng.uniform(0.15, 0.4) * rng.choice([1, -0.6])
        env = np.sin(np.linspace(0, np.pi, b - a)) ** 0.7
        rate[a:b] += up * env
        amp[a:b] += 0.65 * env
        t += L + rng.uniform(0.15, 1.1)
    y = varispeed(src, rate)[:N]
    y = y * amp[:len(y)]
    hi = hp(varispeed(src[sec(1):], rate * 1.6)[:len(y)], 1800) * amp[:len(y)] * 0.25
    y = y + hi[:len(y)]
    h = load(HYDR)[sec(0.1):sec(2.7)]
    hsrc = np.concatenate([h, h[::-1]] * 12)
    wh = hp(varispeed(hsrc, rate * 1.25)[:len(y)], 120) * amp[:len(y)]
    wh = wh * db(-6) * np.sqrt(np.mean(y ** 2)) / (np.sqrt(np.mean(wh ** 2)) + 1e-9)
    y = y + wh
    hum = lp(pitch(load(ENGINE), 0.8), 600)
    while len(hum) < N:
        hum = np.concatenate([hum, hum])
    out = np.zeros(N)
    out[:len(y)] += y
    out += hum[:N] * 0.12
    # gear ticks / ratchets at irregular intervals
    ticks = [CLICKS % 1, CLICKS % 2, CLICKS % 4, CLICKS % 5, MECH + 'typewriter.wav', MECH + 'squeakyclick1.wav']
    t = 0.1
    while t < dur + xf:
        tk = transient(ticks[rng.integers(len(ticks))], dur=0.15)
        place(out, pitch(tk, rng.uniform(0.7, 1.1)), t, rng.uniform(-22, -14))
        t += rng.uniform(0.18, 1.2)
    out = body(out, 0.25)
    out = reverb(out, IR_SMALL, -24)[:N]
    out = hp(out, 30)
    loop = make_loop(out, dur, xf)
    finish(name, loop, 'Robot', target=-22, mode='I', desc='Servo loop while UNIT-7 moves: real servo, irregular speed + jerks, gear ticks, low motor hum', loop=True)
    spectro(name, loop)


def robot_head_snap():
    for i in range(2):
        name = f'nb_robot_head_snap_{i + 1:02d}'; _cur[0] = name
        L = 0.6; out = np.zeros(sec(L))
        whip = servo_piece(SERVO1 if i == 0 else SERVO2, 0.3 + i, 0.2, 1.0, glide=(1.7, 0.8) if i == 0 else (1.4, 0.7))
        place(out, fade(whip, 0.004, 0.03), 0.0, -2)
        place(out, fade(whine(0.2, 1.2, (1.6, 0.9)), 0.004, 0.03), 0.0, -8)
        rat = seg(load(CLICKS % 3), 0.2 + 0.3 * i, 0.4 + 0.3 * i, 0.002, 0.02)
        place(out, pitch(rat, 1.3), 0.02, -9)
        stop = transient(LEVER % (5 if i == 0 else 6), dur=0.3)
        place(out, stop, 0.19, 0, align=True)
        k = pitch(transient(WM + 'metal_hit_03.ogg' if i == 0 else MECH + 'clank1.wav', dur=0.3), 0.7)
        place(out, k, 0.19, -5, align=True)
        place(out, sub_thump(0.15, 120, 60, 0.04), 0.19, -18)
        out = body(out, 0.3)
        out = fade(fit(reverb(out, IR_SMALL, -20), L), 0.001, 0.1)
        finish(name, out, 'Robot', target=-16, desc=f'Quick head turn {i + 1}: servo whip + ratchet + hard mechanical stop')


def robot_freeze_lock():
    name = 'nb_robot_freeze_lock'; _cur[0] = name
    L = 1.1; out = np.zeros(sec(L))
    # servo still turning -> spins down very fast (cut) as it locks
    x = load(SERVO2)
    raw = x[sec(2.0):sec(2.6)]
    sd = varispeed(raw, ramp(sec(0.13), 0.8, 0.25, 0.6))
    place(out, fade(sd, 0.02, 0.01), 0.0, -3)
    # the clunk-stop: hatch latch transient + low weight + tiny tick
    t0 = 0.12
    place(out, decay(pitch(transient(HATCH_C, dur=0.2), 0.8), 0.035, 0.01), t0, -3, align=True)
    hy = load(HYDR)[sec(2.8):]
    place(out, decay(pitch(transient_x(hy, dur=0.3), 0.85), 0.06, 0.015), t0, -1, align=True)
    place(out, fade(whine(0.13, 0.9, (1.0, 0.4)), 0.02, 0.01), 0.0, -8)
    place(out, decay(lp(pitch(transient(DROP % 4, dur=0.5), 0.7), 400), 0.08, 0.01), t0, -3, align=True)
    place(out, hp(transient(MECH + 'typewriter.wav', dur=0.1), 1000), t0 - 0.004, -12, align=True)
    # creepy faint ring after the lock (real struck metal, pitched way down)
    ring = lp(pitch(transient(MIMP + 'bing1.wav', dur=0.7), 0.5), 2500)
    place(out, fade(ring, 0.01, 0.4), t0 + 0.02, -22, align=True)
    out = body(out, 0.25)
    out = fade(fit(reverb(out, IR_SMALL, -21), L), 0.001, 0.25)
    finish(name, out, 'Robot', target=-23, desc='Freeze lock (every time it is seen): servo spin-down cut + latch clunk + faint metallic ring. Satisfying, not loud')
    spectro(name, out)


def robot_jaw():
    name = 'nb_robot_jaw_open'; _cur[0] = name
    L = 1.2; out = np.zeros(sec(L))
    h = load(HINGE % 1); t0 = loudest(h, 0.6)
    cr = lp(pitch(seg(h, t0, t0 + 0.6, 0.05, 0.1), 0.62), 6000)
    place(out, fade(cr[:sec(0.95)], 0.05, 0.12), 0.0, 0)
    place(out, fade(servo_piece(SERVO2, 2.5, 0.95, 0.5, glide=(0.9, 1.05)), 0.05, 0.1), 0.0, -9)
    place(out, transient(MBUTTON, dur=0.3), 0.93, -3, align=True)
    out = body(out, 0.3)
    out = fade(fit(reverb(out, IR_SMALL, -20), L), 0.01, 0.12)
    finish(name, out, 'Robot', target=-20, desc='Jaw opening: slow creaky metal hinge (pitched down) + servo + latch click')

    name = 'nb_robot_jaw_close'; _cur[0] = name
    L = 0.75; out = np.zeros(sec(L))
    place(out, transient(WM + 'metal_slam_01.ogg', dur=0.5), 0.01, 0, align=True)
    place(out, pitch(transient(HATCH_C, dur=0.4), 0.9), 0.01, -5, align=True)
    place(out, lp(pitch(transient(DROP % 4, dur=0.4), 0.6), 300), 0.01, -5, align=True)
    cl = seg(load(RAPID), 0.0, 0.35, 0.002, 0.1)
    place(out, hp(pitch(cl, 1.25), 600), 0.06, -12)
    out = body(out, 0.2)
    out = fade(fit(reverb(out, IR_SMALL, -20), L), 0.0005, 0.12)
    finish(name, out, 'Robot', target=-17, desc='Jaw slamming shut: metal slam + hatch clunk + teeth clatter')


def robot_chair():
    for i in range(2):
        name = f'nb_robot_chair_creak_{i + 1:02d}'; _cur[0] = name
        L = 1.4; out = np.zeros(sec(L))
        w = load(CREAK_W % (i + 1)); t0 = loudest(w, 1.0)
        place(out, fade(pitch(seg(w, t0, t0 + 1.0), 0.82), 0.04, 0.2), 0.0, 0)
        sp = pitch(transient(WM + ('metal_spring_01.ogg' if i == 0 else 'metal_spring_02.ogg'), dur=0.5), 0.7)
        place(out, lp(sp, 5000), 0.25 + 0.2 * i, -10)
        place(out, lp(pitch(transient(DROP % 4, dur=0.3), 0.6), 300), 0.02, -14, align=True)
        out = fade(fit(reverb(out, IR_SMALL, -20), L), 0.01, 0.2)
        finish(name, out, 'Robot', target=-24, desc=f'Chair creaking under the robot\'s weight {i + 1}: wood creak + metal spring')


def robot_power():
    rng = np.random.default_rng(12)
    name = 'nb_robot_power_on'; _cur[0] = name
    L = 3.3; out = np.zeros(sec(L))
    place(out, transient(EBOX, dur=0.4), 0.02, -2, align=True)
    place(out, transient(MBUTTON, dur=0.3), 0.03, -4, align=True)
    bz = lp(seg(load(BUZZ), 0, 2.0, 0.3, 0.4), 3000)
    env = ramp(len(bz), 0.0, 1.0, 0.5)
    place(out, bz * env, 0.1, -20)
    mot = load(DEFECT)
    while len(mot) < sec(8):
        mot = np.concatenate([mot, mot])
    spin = varispeed(mot, ramp(sec(2.4), 0.2, 0.9, 0.6))
    spin = lp(spin, 3500) * ramp(len(spin), 0.2, 1.0, 0.5)
    place(out, fade(spin, 0.2, 0.4), 0.15, -14)
    for k, (t, r) in enumerate([(1.35, 0.8), (1.75, 1.0), (2.05, 0.7)]):
        sv = servo_piece(SERVO2, 1.0 + k, 0.22, r, glide=(0.9, 1.15))
        place(out, fade(sv, 0.01, 0.04), t, -8)
        place(out, transient(CLICKS % (k + 1), dur=0.12), t + 0.2, -12)
    place(out, pitch(transient(HATCH_C, dur=0.35), 0.85), 2.5, -4, align=True)
    place(out, lp(pitch(transient(DROP % 4, dur=0.4), 0.65), 300), 2.5, -6, align=True)
    out = body(out, 0.2)
    out = fade(fit(reverb(out, IR_CONC, -20), L), 0.001, 0.3)
    finish(name, out, 'Robot', target=-20, desc='Power on: relay clunk, electric buzz swell, motor spin-up, servo calibration twitches, lock')

    name = 'nb_robot_power_down'; _cur[0] = name
    L = 3.4; out = np.zeros(sec(L))
    po = norm(load(PWROFF), 0.5)
    place(out, po, 0.0, -10)
    s = load(SERVO2)[sec(0.2):sec(6.3)]
    down = varispeed(s, ramp(sec(2.6), 0.8, 0.12, 0.5))
    n = len(down)
    lpd = np.concatenate([lp(down[:n // 2], 4000), lp(down[n // 2:], 900)])
    lpd = lpd * ramp(n, 1.0, 0.0, 1.5)
    place(out, fade(lpd, 0.01, 0.3), 0.0, -4)
    place(out, transient(LEVER % 1, dur=0.35), 0.0, -6, align=True)
    place(out, lp(pitch(transient(HATCH_C, dur=0.4), 0.7), 3000), 2.55, -5, align=True)
    place(out, lp(pitch(transient(DROP % 4, dur=0.5), 0.55), 250), 2.55, -5, align=True)
    place(out, seg(load(MECH + 'rattle1.wav'), 0, 0.78, 0.005, 0.2) * 3, 2.62, -6)
    out = body(out, 0.2)
    out = fade(fit(reverb(out, IR_CONC, -20), L), 0.001, 0.3)
    finish(name, out, 'Robot', target=-21, desc='Power down: motor spin-down with closing filter, final heavy clunk, parts rattling to rest')


def robot_breath():
    """Mechanical 'breathing' when searching close: valve click, intake hiss (reversed steam),
    exhale steam/gas release, human breath pitched down through a tube-like comb, pump motor."""
    rng = np.random.default_rng(13)
    pairs = [((0.05, 0.45), (0.5, 0.95)), ((1.05, 1.5), (1.55, 2.1)), ((2.15, 2.62), (2.65, 3.2))]
    for i in range(3):
        name = f'nb_robot_breath_close_{i + 1:02d}'; _cur[0] = name
        br = load(BREATH_M)
        L = 4.2; out = np.zeros(sec(L))
        tin, tout = 0.05, 1.55 + 0.1 * i
        # intake: reversed steam hiss pitched down, low-passed to an airy rush
        st = load(STEAM % (i + 1)); o = onset(st)
        hs = st[o:o + sec(0.9)]
        inh = lp(pitch(fade(hs, 0.005, 0.2)[::-1], 0.62), 5000)
        place(out, fade(inh, 0.15, 0.05), tin, 0)
        # human breath (inhale part), pitched down + tube resonance
        a, b = pairs[i][0]
        hb = pitch(seg(br, a, b, 0.05, 0.08), 0.6)
        hb = comb(hp(hb, 120), 95 + 15 * i, 0.55)
        place(out, fade(hb, 0.1, 0.1), tin + 0.15, -4)
        # pump motor rising
        mot = servo_piece(SERVO2, 2.0 + i, 1.4, 0.38, glide=(0.85, 1.15), lo=1500)
        place(out, fade(mot, 0.3, 0.2), tin, -12)
        # valve flips
        place(out, pitch(transient(VALVE, dur=0.2), 0.8), tout - 0.04, -10, align=True)
        place(out, transient(CLICKS % (i + 2), dur=0.08), tout - 0.02, -16, align=True)
        # exhale: steam release + gas leak + human exhale + motor falling
        st2 = load(STEAM % (i + 3)); o2 = onset(st2)
        exh = lp(pitch(st2[o2:o2 + sec(1.0)], 0.7), 7000)
        place(out, fade(exh, 0.005, 0.4), tout, -1)
        gs = lp(pitch(load(GAS), 0.75), 6000)
        place(out, fade(gs[:sec(1.6)], 0.02, 0.6), tout + 0.02, -9)
        a, b = pairs[i][1]
        hb2 = comb(hp(pitch(seg(br, a, b, 0.02, 0.1), 0.55), 120), 90 + 12 * i, 0.55)
        place(out, fade(hb2, 0.02, 0.2), tout, -3)
        mot2 = servo_piece(SERVO2, 3.5 + i, 1.6, 0.4, glide=(1.15, 0.7), lo=1300)
        place(out, fade(mot2, 0.05, 0.6), tout, -12)
        out = body(out, 0.2)
        out = fade(fit(reverb(out, IR_SMALL, -22), L), 0.05, 0.4)
        finish(name, out, 'Robot', target=-20, desc=f'Robot "breathing" close-by while searching, cycle {i + 1}: pneumatic intake + steam exhale + tube-filtered breath + pump motor')
        if i == 0:
            spectro(name, out)


def robot_scrape():
    rng = np.random.default_rng(14)
    # 01: dry creepy scratch + wall scrape + plaster grit
    name = 'nb_robot_scrape_wall_01'; _cur[0] = name
    L = 2.8; out = np.zeros(sec(L))
    place(out, fade(seg(load(SCRATCH % 1), 0.0, 2.47), 0.03, 0.3), 0.0, 0)
    place(out, fade(lp(pitch(seg(load(SCRAPE % 1), 0, 1.14), 0.8), 6000), 0.05, 0.3), 0.15, -5)
    place(out, fade(bp(seg(load(BRUSH % 1), 0.3, 2.6), 800, 6000), 0.2, 0.4), 0.05, -12)
    out = fade(fit(reverb(out, IR_SMALL, -18), L), 0.02, 0.3)
    finish(name, out, 'Robot', target=-20, desc='Metal fingers dragging along a wall #1: long scratch with plaster grit')
    spectro(name, out)
    # 02: three fingers (three scrape takes, offset and detuned)
    name = 'nb_robot_scrape_wall_02'; _cur[0] = name
    L = 2.0; out = np.zeros(sec(L))
    for k, (n_, r, dt, g) in enumerate([(4, 0.85, 0.0, 0), (5, 1.0, 0.035, -3), (7, 1.12, 0.07, -5)]):
        place(out, fade(pitch(seg(load(SCRAPE % n_), 0, 1.4), r), 0.02, 0.25), dt, g)
    place(out, fade(lp(seg(load(GRIT % 1), 0, 1.1), 5000), 0.05, 0.3), 0.05, -8)
    out = fade(fit(reverb(out, IR_SMALL, -18), L), 0.02, 0.3)
    finish(name, out, 'Robot', target=-20, desc='Metal fingers dragging #2: three detuned finger scrapes + gritty metal')
    # 03: screechy knife-on-metal scrape + heavy scratch
    name = 'nb_robot_scrape_wall_03'; _cur[0] = name
    L = 2.6; out = np.zeros(sec(L))
    place(out, fade(seg(load(SCRATCH % 2), 0.0, 2.1), 0.03, 0.3), 0.0, -1)
    k = load(KNIFE + 'Unpleasant Scraping 3.wav'); t0 = loudest(k, 1.8)
    place(out, fade(lp(pitch(seg(k, t0, t0 + 1.5), 0.75), 7000), 0.1, 0.4), 0.2, -9)
    place(out, fade(lp(pitch(seg(load(SCRAPE % 2), 0, 1.28), 0.7), 5000), 0.05, 0.3), 0.05, -5)
    out = fade(fit(reverb(out, IR_SMALL, -18), L), 0.02, 0.3)
    finish(name, out, 'Robot', target=-20, desc='Metal fingers dragging #3: heavy scratch + unpleasant screech')


def robot_search_loop():
    name = 'nb_robot_search_loop'; _cur[0] = name
    rng = np.random.default_rng(15)
    dur, xf = 15.0, 1.5
    N = sec(dur + xf + 0.5)
    out = np.zeros(N)
    s2 = load(SERVO2)[sec(0.2):sec(6.3)]
    src = np.concatenate([s2, s2[::-1], s2, s2[::-1], s2])
    rate = 0.4 + 0.05 * smooth_noise(N, 0.3, rng)
    idle = lp(varispeed(src, rate)[:N], 1400)
    amp = 0.5 + 0.35 * smooth_noise(len(idle), 0.25, rng)
    out[:len(idle)] += idle * amp * 0.5
    hum = lp(pitch(load(HUM)[:sec(20)], 0.5), 350)
    out += hum[:N] * 0.35
    # slow pneumatic breaths every ~5 s
    for k, t in enumerate([0.8, 5.9, 10.7, 15.8]):
        st = load(STEAM % (k % 5 + 1)); o = onset(st)
        h = st[o:o + sec(0.9)]
        inh = lp(pitch(fade(h, 0.005, 0.2)[::-1], 0.5), 3000)
        place(out, fade(inh, 0.3, 0.05), t, -8)
        exh = lp(pitch(h, 0.55), 3500)
        place(out, fade(exh, 0.01, 0.6), t + len(inh) / SR + 0.1, -6)
        place(out, pitch(transient(VALVE, dur=0.15), 0.7), t + len(inh) / SR + 0.08, -20, align=True)
    t = 0.4
    while t < dur + xf:
        tk = transient([CLICKS % 1, CLICKS % 4, MECH + 'typewriter.wav'][rng.integers(3)], dur=0.12)
        place(out, lp(pitch(tk, rng.uniform(0.6, 0.85)), 4000), t, rng.uniform(-28, -20))
        t += rng.uniform(0.9, 2.8)
    out = body(out, 0.2)
    out = reverb(out, IR_SMALL, -22)[:N]
    loop = make_loop(out, dur, xf)
    finish(name, loop, 'Robot', target=-30, mode='I', desc='Robot near but player hidden: low slow servo idle, pneumatic hiss breaths, faint ticks (seamless)', loop=True)


def robot_twitch():
    rng = np.random.default_rng(16)
    for i in range(4):
        name = f'nb_robot_twitch_{i + 1:02d}'; _cur[0] = name
        L = 0.45; out = np.zeros(sec(L))
        t = 0.0
        for k in range(2 + i % 2):
            d = rng.uniform(0.05, 0.11)
            sv = servo_piece(SERVO1 if (i + k) % 2 else SERVO2, rng.uniform(0.5, 3.0), d, rng.uniform(0.7, 1.3),
                             glide=(rng.uniform(0.8, 1.3), rng.uniform(0.8, 1.3)))
            place(out, fade(sv, 0.003, 0.01), t, -1 - 3 * k)
            place(out, fade(whine(d, rng.uniform(0.8, 1.4), (1.0, rng.uniform(0.7, 1.4)), rng.uniform(0.1, 2.0)), 0.003, 0.01), t, -7 - 3 * k)
            tk = transient([CLICKS % 1, CLICKS % 5, MECH + 'squeakyclick1.wav', MECH + 'lightclunk1.wav'][(i + k) % 4], dur=0.1)
            place(out, tk, t + d, -6, align=True)
            t += d + rng.uniform(0.02, 0.07)
        out = body(out, 0.3)
        out = fade(fit(reverb(out, IR_SMALL, -22), L), 0.001, 0.08)
        finish(name, out, 'Robot', target=-22, desc=f'Small jerky servo tic {i + 1}')


# ===================================================================== SCARE
def boom(dur=1.5, r=0.45):
    b = lp(pitch(transient(DROP % 4, dur=0.42), r), 200)
    return decay(b, 0.3, 0.05)


def crash_layer(seed):
    rng = np.random.default_rng(seed)
    out = np.zeros(sec(2.0))
    place(out, transient(ANVIL, dur=1.2), 0.0, 0, align=True)
    place(out, pitch(transient(WM + 'metal_falling_02.ogg', dur=0.9), 0.85), 0.0, -3, align=True)
    place(out, pitch(transient(DCOLL % 11, dur=1.1), 0.7), 0.0, -3, align=True)
    return out


def sting_env(n, hold=0.12, drop_to=-9.0, drop_t=0.35):
    t = np.arange(n) / SR
    g = np.ones(n)
    m = t > hold
    g[m] = db(drop_to * np.clip((t[m] - hold) / (drop_t - hold), 0, 1))
    return g


def scare_stings():
    L = 2.8
    # --- 01 screech-metal
    name = 'nb_scare_sting_01'; _cur[0] = name
    out = np.zeros((sec(L), 2))
    t0 = 0.004
    place(out, crash_layer(1), t0, 0, align=True, pan=0.0)
    sc = seg(load(SCRATCH % 2), 0.0, 1.2, 0.002, 0.4)
    place(out, sc * sting_env(len(sc), 0.15, -12, 0.6), t0, -3, pan=-0.35)
    place(out, pitch(sc, 1.41) * sting_env(len(pitch(sc, 1.41)), 0.12, -14, 0.5), t0 + 0.01, -7, pan=0.4)
    cr = pitch(seg(load(CREATURE % 3), 0.05, 1.2, 0.002, 0.3), 0.8)
    place(out, cr * sting_env(len(cr), 0.2, -12, 0.7), t0 + 0.02, -6, pan=0.15)
    s3 = pitch(seg(load(SCRAPE % 3), 0, 0.8, 0.002, 0.3), 1.2)
    place(out, hp(s3, 1500), t0, -8, pan=-0.1)
    wb = lp(seg(load(SAW + 'Wobble 04.wav'), loudest(load(SAW + 'Wobble 04.wav'), 1.5), None, 0.01, 0.3)[:sec(2.0)], 4000)
    place(out, fade(pitch(wb, 0.94), 0.005, 0.8), t0 + 0.05, -9, pan=0.0)
    place(out, boom(), t0, 0, align=True)
    place(out, sub_thump(1.2, 70, 34, 0.35), t0, -9)
    out = reverb(out, IR_HALL_ST, -9)
    out = fade(fit(out, L), 0.0, 0.5)
    finish(name, out, 'Scare', tp=-1.0, stereo=True, desc='Scare sting #1 (screech-metal): anvil/metal crash, screeching scrapes a tritone apart, creature shriek, saw wobble, low boom, hall tail')
    spectro(name, out)
    # --- 02 crunch-mechanical
    name = 'nb_scare_sting_02'; _cur[0] = name
    out = np.zeros((sec(L), 2))
    place(out, decay(transient(MEXPL, dur=1.3), 0.35, 0.25), t0, 0, align=True, pan=0.0)
    place(out, pitch(transient(DCOLL % 8, dur=0.8), 0.6), t0, -3, align=True, pan=-0.2)
    rc = seg(load(RAPID), 0, 1.0, 0.002, 0.3)
    place(out, rc * sting_env(len(rc), 0.2, -10, 0.6), t0 + 0.02, -6, pan=0.35)
    cru = pitch(transient(TOAST % 7, dur=0.8), 0.5)
    place(out, cru, t0 + 0.01, -5, align=True, pan=-0.3)
    place(out, decay(pitch(transient(CAN + 'Small Can - Crush 1.wav', dur=0.45), 0.5), 0.2, 0.1), t0 + 0.03, -7, align=True, pan=0.25)
    sv = servo_piece(SERVO1, 0.25, 0.7, 1.3, glide=(0.8, 1.9))
    place(out, sv * sting_env(len(sv), 0.15, -12, 0.55), t0, -4, pan=0.1)
    place(out, boom(r=0.5), t0, 0, align=True)
    place(out, sub_thump(1.0, 80, 38, 0.3), t0, -9)
    out = reverb(out, IR_HALL_ST, -10)
    out = fade(fit(out, L), 0.0, 0.5)
    finish(name, out, 'Scare', tp=-1.0, stereo=True, desc='Scare sting #2 (crunch-mechanical): mechanical crash, rapid clangs, crunching metal, screaming servo, boom')
    spectro(name, out)
    # --- 03 roar
    name = 'nb_scare_sting_03'; _cur[0] = name
    L3 = 3.0
    out = np.zeros((sec(L3), 2))
    place(out, crash_layer(3), t0, -2, align=True)
    sn = load(SNARL + 'monster-snarl-attack.ogg')
    ro = pitch(seg(sn, 10.75, 11.75, 0.003, 0.3), 0.78)
    place(out, ro * sting_env(len(ro), 0.3, -8, 0.9), t0 + 0.005, 0, pan=0.0)
    ro2 = pitch(seg(load(SNARL + 'monster-snarl-5.ogg'), 4.0, 5.6, 0.003, 0.4), 0.62)
    place(out, ro2 * sting_env(len(ro2), 0.3, -10, 1.0), t0 + 0.02, -6, pan=-0.3)
    vs = pitch(seg(load(SCREAM % 3), 0.0, 1.4, 0.003, 0.3), 0.6)
    place(out, lp(vs, 5000) * sting_env(len(vs), 0.25, -12, 0.8), t0 + 0.01, -9, pan=0.3)
    place(out, boom(r=0.42), t0, 0, align=True)
    place(out, sub_thump(1.3, 65, 32, 0.4), t0, -9)
    out = reverb(out, IR_HALL_ST, -10)
    out = fade(fit(out, L3), 0.0, 0.6)
    finish(name, out, 'Scare', tp=-1.0, stereo=True, desc='Scare sting #3 (roar): metal crash + huge pitched-down monster roar + low human scream layer + boom')
    spectro(name, out)


def scare_kill():
    name = 'nb_scare_kill'; _cur[0] = name
    L = 1.85; out = np.zeros((sec(L), 2))
    whip = servo_piece(SERVO1, 0.3, 0.16, 1.0, glide=(1.8, 0.9))
    place(out, fade(whip, 0.002, 0.02), 0.0, -3)
    place(out, transient(LEVER % 5, dur=0.25), 0.15, -2, align=True)
    h = load(HINGE % 1); t0 = loudest(h, 0.5)
    place(out, fade(pitch(seg(h, t0, t0 + 0.4), 0.85), 0.01, 0.08), 0.12, -6, pan=0.2)
    sn = load(SNARL + 'monster-snarl-attack.ogg')
    ro = pitch(seg(sn, 13.0, 13.7, 0.005, 0.15), 0.8)
    place(out, ro, 0.22, 0, pan=0.0)
    place(out, pitch(seg(load(SCREAM % 2), 0.05, 0.9, 0.005, 0.15), 0.62), 0.24, -10, pan=-0.2)
    tc = 0.62
    place(out, transient(WM + 'metal_slam_01.ogg', dur=0.4), tc, 0, align=True)
    place(out, pitch(transient(BITE, dur=0.3), 0.6), tc, -2, align=True)
    place(out, pitch(transient(TOAST % 7, dur=0.6), 0.55), tc + 0.01, -4, align=True, pan=0.2)
    f = load(FISH); tf = loudest(f, 0.5)
    place(out, lp(pitch(seg(f, tf, tf + 0.5, 0.005, 0.2), 0.8), 6000), tc + 0.02, -8, pan=-0.2)
    place(out, boom(r=0.5), tc, -2, align=True)
    place(out, sub_thump(0.8, 80, 36, 0.2), tc, -10)
    ring = lp(pitch(transient(MIMP + 'bong1.wav', dur=1.6), 0.6), 1800)
    place(out, fade(ring, 0.02, 0.5), tc + 0.08, -8)
    out = reverb(out, IR_ROOM_ST, -12)
    out = fade(fit(out, L), 0.0, 0.35)
    finish(name, out, 'Scare', tp=-1.0, stereo=True, desc='Kill: servo snap, jaw creak, roar, jaw slam + crunch, then dull ringing metal tail')
    spectro(name, out)


def scare_false():
    name = 'nb_scare_false_01'; _cur[0] = name
    L = 3.8; out = np.zeros(sec(L))
    place(out, lp(pitch(transient(DCOLL % 12, dur=1.0), 0.8), 2500), 0.05, 0, align=True)
    place(out, lp(pitch(transient(DCOLL % 10, dur=1.3), 0.7), 2000), 0.42, -8, align=True)
    out = reverb(out, IR_FAR, -2, dry=0.35)
    out = fade(fit(out, L), 0.0, 0.5)
    finish(name, out, 'Scare', target=-31, desc='False alarm: distant heavy metal clank (+ small second knock) in a big concrete hall')

    name = 'nb_scare_false_02'; _cur[0] = name
    L = 3.6; out = np.zeros(sec(L))
    c = load(CREAKY_DOOR); t0 = loudest(c, 2.8)
    place(out, fade(lp(seg(c, t0, t0 + 2.8), 5000), 0.2, 0.5), 0.0, 0)
    out = reverb(out, IR_CONC, -8, dry=0.7)
    out = fade(fit(out, L), 0.05, 0.4)
    finish(name, out, 'Scare', target=-31, desc='False alarm: slow door creak somewhere nearby')

    name = 'nb_scare_false_03'; _cur[0] = name
    L = 3.8; out = np.zeros(sec(L))
    place(out, transient(DROP % 1, dur=0.7), 0.05, 0, align=True)
    place(out, transient(DROP % 2, dur=0.5), 0.36, -6, align=True)
    place(out, transient(DROP % 3, dur=0.6), 0.58, -11, align=True)
    rl = load(CAN + 'Small Can - Roll on Tile 2.wav')
    place(out, fade(pitch(rl, 0.7), 0.1, 0.6), 0.7, 2)
    out = lp(out, 6000)
    out = reverb(out, IR_FAR, -8, dry=0.6)
    out = fade(fit(out, L), 0.0, 0.5)
    finish(name, out, 'Scare', target=-31, desc='False alarm: metal object falls, bounces and rolls away (offscreen, reverberant)')


def scare_chase():
    name = 'nb_chase_start'; _cur[0] = name
    L = 2.9; out = np.zeros((sec(L), 2))
    place(out, crash_layer(5), 0.004, -2, align=True)
    place(out, boom(r=0.5), 0.004, 0, align=True)
    place(out, sub_thump(0.9, 75, 36, 0.25), 0.004, -10)
    n = sec(2.4)
    g1 = load(GRIT % 1); g2 = load(GRIT % 2); go = load(GARAGE_O)
    src = np.concatenate([g1, g2, g1[::-1], g2[::-1]])
    rise = varispeed(src, ramp(n, 0.45, 1.35, 1.3))
    rise = lp(rise, 7000) * ramp(len(rise), 0.15, 1.0, 1.8)
    place(out, rise, 0.15, -3, pan=-0.3)
    gr = varispeed(go[sec(1):], ramp(n, 0.5, 1.4, 1.3)) * ramp(n, 0.1, 1.0, 1.8)[:len(varispeed(go[sec(1):], ramp(n, 0.5, 1.4, 1.3)))]
    place(out, gr, 0.15, -6, pan=0.3)
    s = load(SERVO2)[sec(0.2):sec(6.3)]
    sv = varispeed(np.concatenate([s, s]), ramp(n, 0.4, 1.3, 1.2)) * ramp(n, 0.1, 1.0, 2.0)
    place(out, sv, 0.15, -8, pan=0.0)
    out = reverb(out, IR_ROOM_ST, -14)
    out = fade(fit(out, L), 0.0, 0.08)
    finish(name, out, 'Scare', tp=-1.0, stereo=True, desc='Chase start: metal crash + boom, then a rising metal grind / door roller / servo (2.9 s)')
    spectro(name, out)

    name = 'nb_chase_end'; _cur[0] = name
    L = 4.6; out = np.zeros((sec(L), 2))
    place(out, lp(pitch(transient(DROP % 4, dur=0.6), 0.6), 400), 0.02, -6, align=True)
    hs = np.concatenate([load(STEAM % k)[onset(load(STEAM % k)):][:sec(0.9)] for k in (1, 3, 5)])
    hs = pitch(hs, 0.5)
    n = len(hs)
    hs_f = np.concatenate([lp(hs[i:i + sec(0.25)], 7000 * (1 - i / n) + 600) for i in range(0, n, sec(0.25))])
    place(out, fade(hs_f, 0.05, 1.2), 0.05, 0, pan=-0.1)
    place(out, fade(lp(pitch(load(GAS), 0.5), 3000), 0.05, 1.5), 0.1, -8, pan=0.2)
    br = load(BREATH_M)
    ex = comb(hp(pitch(seg(br, 0.5, 0.95, 0.02, 0.2), 0.5), 100), 85, 0.5)
    place(out, fade(ex, 0.02, 0.4), 0.15, -4)
    s = load(SERVO2)[sec(0.2):sec(6.3)]
    down = lp(varispeed(s, ramp(sec(3.0), 0.6, 0.12, 0.6)), 1200) * ramp(sec(3.0), 1.0, 0.0, 1.2)[:len(varispeed(s, ramp(sec(3.0), 0.6, 0.12, 0.6)))]
    place(out, down, 0.05, -10)
    out = reverb(out, IR_BIG_ST, -12)
    out = fade(fit(out, L), 0.005, 0.8)
    finish(name, out, 'Scare', target=-20, stereo=True, desc='Chase end: exhale-like release - long descending steam/gas hiss, pitched-down breath, servo winding down')


def scare_heart():
    rng = np.random.default_rng(20)
    for name, bpm, dur, r, target in (('nb_heartbeat_slow_loop', 60, 4.0, 1.0, -26),
                                      ('nb_heartbeat_fast_loop', 130, 6.0, 1.12, -23)):
        _cur[0] = name
        h = load(HEART)
        o = onset(h, 0.2)
        beat = lp(fade(h[max(0, o - sec(0.01)): o + sec(0.75)], 0.003, 0.15), 900)
        N = sec(dur); out = np.zeros(N + sec(1))
        b = pitch(beat, r)
        per = 60.0 / bpm
        k = 0
        while k * per < dur - 1e-6:
            bb = b * db(rng.uniform(-1.2, 0.6))
            place(out, bb, k * per + rng.uniform(-0.004, 0.004), 0)
            k += 1
        loop = out[:N].copy(); loop[:sec(1)] += out[N:N + sec(1)]   # wrap the tail -> seamless
        finish(name, np.stack([loop, loop], 1), 'Scare', target=target, mode='I', stereo=True, loop=True,
               desc=f'Heartbeat loop {bpm} bpm from a real heartbeat recording (seamless, subtle)')


def scare_whisper():
    cfg = [('nb_whisper_01', (0.25, 2.45), False, 1.0), ('nb_whisper_02', (0.9, 2.6), True, 1.0),
           ('nb_whisper_03', None, None, None), ('nb_whisper_04', (1.0, 3.4), True, 0.8)]
    for name, rg, rev, r in cfg:
        _cur[0] = name
        w = load(WHISPER)
        if rg is None:
            a = seg(w, 2.7, 4.6, 0.05, 0.2)
            b = pitch(seg(w, 0.3, 2.2, 0.05, 0.2)[::-1], 0.92)
            n = max(len(a), len(b)); out = np.zeros(n + sec(0.6))
            place(out, a, 0.0, 0); place(out, b, 0.08, -4)
        else:
            x = seg(w, rg[0], rg[1], 0.05, 0.2)
            if rev:
                x = x[::-1]
            x = pitch(x, r)
            if r < 1:
                x = lp(x, 6000)
            out = np.zeros(len(x) + sec(0.6)); place(out, fade(x, 0.08, 0.2), 0, 0)
        out = reverb(hp(out, 150), IR_SMALL, -16)
        out = fade(out, 0.01, 0.4)
        finish(name, out, 'Scare', target=-22, desc='Unintelligible creepy whisper (' + (
            'two takes layered, one reversed' if rg is None else ('reversed' if rev else 'forward') + (', slowed' if r < 1 else '')) + ')')


# ===================================================================== MANIFEST
OGA_COMMITS = {3: '3b62423ed6c29b2a5e173209edb3686f8dff6c18', 8: 'f6a6985c6e6afd51e6219e77f01a789f82cc0c66',
               9: '4c8ca812745b12d1bc4322097e7869a861de629e', 10: '4e1ae3c0e08f0be5286bda943d45a87d8ee20cb3',
               11: 'a9b33a0416afc42cff1f4fbbe86b80396819818d', 12: 'd599dc24f1c1be92bf43dd92205bcab18a6b9e3d'}
META_COMMIT = '514c926efecdb3c7812bf00eedf8e5c8d61dd681'
LAV_COMMIT = 'f2b6264f9ab89fabc266914c3654685d68c5a39b'
OCULUS_ATTR = ('"Oculus Audio Pack 01" by Oculus VR, LLC (https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/), '
               'licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Modified: trimmed, pitched, filtered, layered, re-encoded.')


def _oga_meta():
    meta = {}
    for f in os.listdir(D + '/zz_meta'):
        if f.startswith('oga') and f.endswith('.md'):
            for m in re.finditer(r'<a href="([^"]+)">([^<]*)</a></b><br><sub>by ([^\u00b7<]+?) \u00b7', open(D + '/zz_meta/' + f).read()):
                meta[m.group(1)] = (m.group(2).replace('&amp;', '&'), m.group(3).strip())
    return meta


def src_info(path):
    from urllib.parse import quote
    if '/Meta-open-sound/' in path:
        rel = 'corpora/oculus-audio-pack/ogg/' + os.path.basename(path)
        return dict(file=rel, url=f'https://github.com/facebookincubator/Meta-open-sound/blob/{META_COMMIT}/{rel}',
                    author='Oculus VR, LLC (Meta)', lic='CC BY 4.0', attr='REQUIRED: ' + OCULUS_ATTR)
    m = re.search(r'opengameart-sound-effect-(\d+)/files/(.*)$', path) or re.search(r'robot_extra/oga-(\d+)/(.*)$', path)
    if m:
        n, rel = int(m.group(1)), m.group(2)
        slug = rel.split('/')[0]
        title, author = OGA.get(slug, (slug, 'see OpenGameArt page'))
        return dict(file=rel, url=f'https://github.com/zuujis-cc0/opengameart-sound-effect-{n}/blob/{OGA_COMMITS[n]}/{quote(rel)}',
                    author=f'{author} (OpenGameArt "{title}", https://opengameart.org/content/{slug})', lic='CC0 1.0',
                    attr=f'No attribution required (CC0). Optional credit: "{title}" by {author} (OpenGameArt).')
    m = re.search(r'(?:CC0-Public-Domain-Sounds/files|robot_extra/lavender)/(.*)$', path)
    if m:
        rel = m.group(1)
        pack = rel.split('/')[0]
        author = 'rubberduck (OpenGameArt "100 CC0 metal and wood SFX")' if pack.startswith('100-CC0') else \
            'Benjamin Burnes (abstractionmusic.com); pack _README.txt: "These sounds are public domain (Creative Commons 0)"'
        return dict(file=rel, url=f'https://github.com/lavenderdotpet/CC0-Public-Domain-Sounds/blob/{LAV_COMMIT}/{quote(rel)}',
                    author=author, lic='CC0 1.0', attr='No attribution required (CC0).')
    return dict(file=path, url='', author='?', lic='?', attr='?')


def write_manifest():
    global OGA
    OGA = _oga_meta()
    R = json.load(open(MASTER + '_results.json'))
    srcs = sorted({p for v in R.values() for p in v.get('src', [])})
    ids = {p: f'S{i + 1:02d}' for i, p in enumerate(srcs)}
    L = ['# Scare + Robot SFX manifest (v2)', '',
         'v2 rebuilds the ROBOT sounds and SCARE stings from REAL recordings (metal impacts, scrapes, servo/motor, hydraulics, '
         'steam/gas hiss, chains, creaks, human breath, monster snarls), layered and processed in the Little Nightmares direction: '
         'heavy, close, physical, big dynamics. Synthesis is used only for quiet sub-weight sine thumps under impacts and for the '
         'reverb impulse responses (decaying filtered noise). No limiter, no compression: gain is set by a loudness target and capped '
         'by true peak.', '',
         'Generator: `tools/audio/v2_robot.py` (re-runnable, fixed seeds). WAV masters: `/home/claude/audio_src/v2/robot/`. '
         'All files OGG Vorbis q6, 48 kHz. Loudness measured with ffmpeg ebur128 on the final OGG: I = integrated, '
         'Mmax/Smax = max momentary / short-term (file padded with silence so short one-shots get full windows), TP = true peak dBTP. '
         'Loops verified seamless on the decoded OGG (seam = |last-first sample| / 99th-pct sample step, < 1 is click-free).', '',
         '`nb_breath_*` in Scare/ belong to another agent and are not covered here. `nb_tinnitus.ogg` is v1, kept (quiet sine ring).', '',
         '| File | Purpose | Dur (s) | Ch | Loop | I LUFS | Mmax | Smax | TP dBTP | Sources (see table below) |',
         '|---|---|---|---|---|---|---|---|---|---|']
    order = sorted(R, key=lambda k: (R[k].get('folder', 'Scare') != 'Robot', k))
    for k in order:
        v = R[k]
        sid = ', '.join(ids[p] for p in v.get('src', [])) or 'v1 synthesized (gen_scare.py), CC0 by project'
        loop = 'yes' + (f" (seam {v['seam']:.2f})" if 'seam' in v else '') if v.get('loop') else 'no'
        L.append(f"| {v.get('folder', 'Scare')}/{k}.ogg | {v.get('desc', '')} | {v.get('dur', 0):.2f} | "
                 f"{'stereo' if v.get('ch') == 2 else 'mono'} | {loop} | {v['I']:.1f} | {v['Mmax']:.1f} | {v['Smax']:.1f} | {v['tp']:.1f} | {sid} |")
    L += ['', '## Sources', '',
          'Every recording below was checked at the listed commit. Licences: CC0 1.0 or CC BY 4.0 only.', '',
          '| ID | File (path in repo) | Repo link (commit) | Author / origin | Licence | Attribution |', '|---|---|---|---|---|---|']
    for p in srcs:
        s_ = src_info(p)
        L.append(f"| {ids[p]} | `{s_['file']}` | [link]({s_['url']}) | {s_['author']} | {s_['lic']} | {s_['attr']} |")
    L += ['', '## Repository licence notes', '',
          f'- facebookincubator/Meta-open-sound @ {META_COMMIT}: `corpora/oculus-audio-pack/LICENSE` is CC BY 4.0; credit line above is REQUIRED in the game credits.',
          '- zuujis-cc0/opengameart-sound-effect-3/-8/-9/-10/-12 (commits in links): mirrors of OpenGameArt entries offered under CC0; repo LICENSE CC0 1.0, each entry links its OpenGameArt page.',
          f'- lavenderdotpet/CC0-Public-Domain-Sounds @ {LAV_COMMIT}: repo LICENSE CC0 1.0; Benjamin Burnes packs carry a _README.txt stating CC0.', '']
    open(OUT_SCARE + 'MANIFEST_scare_robot.md', 'w').write('\n'.join(L))
    cc = ['CC BY 4.0 credits - robot/scare v2 (tools/audio/v2_robot.py)', '', OCULUS_ATTR, '', 'Oculus Audio Pack files used:']
    for p in srcs:
        if '/Meta-open-sound/' in p:
            users = sorted(k for k, v in R.items() if p in v.get('src', []))
            cc.append(f'- {os.path.basename(p)} -> ' + ', '.join(users))
    open('/home/claude/audio_src/v2/CC_BY_CREDITS_robot.txt', 'w').write('\n'.join(cc) + '\n')
    print('manifest:', len(R), 'files,', len(srcs), 'sources')


ALL = [robot_steps, robot_run, robot_servos, robot_servo_loop, robot_head_snap, robot_freeze_lock, robot_jaw,
       robot_chair, robot_power, robot_breath, robot_scrape, robot_search_loop, robot_twitch,
       scare_stings, scare_kill, scare_false, scare_chase, scare_heart, scare_whisper]

if __name__ == '__main__':
    flt = sys.argv[1] if len(sys.argv) > 1 else ''
    if flt == 'manifest':
        write_manifest(); sys.exit(0)
    for fn in ALL:
        if flt in fn.__name__:
            fn()
    # tinnitus: v1 kept (measure only)
    if not flt or 'tinn' in flt:
        m = measure(OUT_SCARE + 'nb_tinnitus.ogg'); m.update(dur=3.0, ch=2, desc='Tinnitus ear ring after a scare (v1 kept, quiet)', loop=False, folder='Scare')
        RESULTS['nb_tinnitus'] = m
    resf = MASTER + '_results.json'
    old = json.load(open(resf)) if os.path.exists(resf) else {}
    for k, v in USED.items():
        RESULTS.setdefault(k, {})
        if k in RESULTS:
            RESULTS[k]['src'] = sorted(v)
    for k in RESULTS:
        if 'src' not in RESULTS[k]:
            RESULTS[k]['src'] = sorted(USED.get(k, []))
    old.update(RESULTS)
    json.dump(old, open(resf, 'w'), indent=1)
    write_manifest()
