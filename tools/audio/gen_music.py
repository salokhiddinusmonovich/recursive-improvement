#!/usr/bin/env python3
"""
gen_music.py -- original music for "Recursive Improvement" (NightBuild).

Everything here is composed and synthesized from scratch (no samples):
detuned polyBLEP supersaw pads through time-varying resonant low-pass filters,
additive formant "choir", Polivoks-style glide lead, additive celesta / music
box / felt piano, FM bells, ANS-like microtonal sine clouds, synthesized drums
and metal, tape wow/flutter, saturation, radio band-limiting and a 16-line
feedback-delay-network reverb (rendered to an impulse response, then FFT
convolved).

Loops are rendered circularly: every note tail and the reverb tail at the end
of the loop is wrapped into the start, and every modulator (wow, noise beds,
filters) is periodic over the loop, so the loop point is sample-continuous.

Usage:  python3 gen_music.py            # render everything
        python3 gen_music.py menu hunt  # render a subset
Fixed seeds -> deterministic output.
"""
import os
import sys
import re
import subprocess
from concurrent.futures import ProcessPoolExecutor

import numpy as np
import soundfile as sf
from scipy import signal
from scipy import fft as sfft
from scipy.ndimage import minimum_filter1d, uniform_filter1d

SR = 48000
HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, '..', '..'))
OGG_DIR = os.path.join(REPO, 'Assets', 'NightBuild', 'Audio', 'Music')
WAV_DIR = os.environ.get('NB_MUSIC_WAV', '/home/claude/audio_src/music')
PNG_DIR = os.environ.get('NB_MUSIC_PNG', '/home/claude/audio_src/music_png')
TAU = 2 * np.pi

# ----------------------------------------------------------------------------
# pitch helpers
# ----------------------------------------------------------------------------
_NI = {'C': 0, 'D': 2, 'E': 4, 'F': 5, 'G': 7, 'A': 9, 'B': 11}


def m(name):
    """'C#4' -> 61 (MIDI). Numbers pass through."""
    if name is None:
        return None
    if isinstance(name, (int, float, np.integer, np.floating)):
        return float(name)
    n = _NI[name[0]]
    i = 1
    while i < len(name) and name[i] in '#b':
        n += 1 if name[i] == '#' else -1
        i += 1
    return float(n + 12 * (int(name[i:]) + 1))


def ch(*names):
    return [m(x) for x in names]


def hz(mi):
    return 440.0 * 2.0 ** ((np.asarray(mi, float) - 69.0) / 12.0)


def seq_notes(seq, start_beat, spb, transpose=0, vel=1.0):
    """[(note|None, beats), ...] -> [(t, dur, midi, vel)]"""
    out = []
    b = start_beat
    for item in seq:
        name, beats = item[0], item[1]
        v = item[2] if len(item) > 2 else vel
        if name is not None:
            out.append((b * spb, beats * spb, m(name) + transpose, v))
        b += beats
    return out


# ----------------------------------------------------------------------------
# envelopes / modulators
# ----------------------------------------------------------------------------
def adsr(dur, a=0.01, d=0.1, s=0.8, r=0.3):
    ng = max(1, int(dur * SR))
    nr = max(1, int(r * SR))
    na = max(1, int(a * SR))
    nd = max(1, int(d * SR))
    t = np.arange(ng, dtype=float)
    att = np.sin(0.5 * np.pi * np.minimum(t / na, 1.0))
    dec = s + (1 - s) * np.exp(-np.maximum(t - na, 0) / (nd / 3.0))
    body = np.where(t < na, att, dec)
    last = body[-1]
    k = np.arange(nr, dtype=float)
    rel = last * np.exp(-k / (nr / 4.0)) * (1 - k / nr)
    return np.concatenate([body, rel])


def smooth_random(n, rng, rate=0.2, circular=False, k=4):
    """sum of k slow sines, roughly in [-1, 1]; periodic over n if circular."""
    t = np.arange(n) / SR
    y = np.zeros(n)
    Ls = n / SR
    for _ in range(k):
        f = rng.uniform(0.3, 1.0) * rate
        if circular:
            f = max(1, round(f * Ls)) / Ls
        y += np.sin(TAU * f * t + rng.uniform(0, TAU))
    return y / np.sqrt(k) / 1.2


def fft_noise(n, rng, lo=20.0, hi=20000.0, tilt=0.0):
    """circular (periodic over n) coloured noise, unit RMS. tilt in dB/oct."""
    f = sfft.rfftfreq(n, 1.0 / SR)
    spec = rng.standard_normal(len(f)) + 1j * rng.standard_normal(len(f))
    fs = np.maximum(f, 1.0)
    w = 1.0 / (1.0 + (lo / fs) ** 4) / (1.0 + (fs / hi) ** 4)
    if tilt:
        w = w * (fs / 1000.0) ** (tilt / 6.02)
    w[0] = 0
    x = sfft.irfft(spec * w, n=n, workers=4)
    return x / (np.sqrt(np.mean(x ** 2)) + 1e-12)


def fft_filter(x, func):
    """circular zero-phase filter in frequency domain; func(freqs)->gain"""
    n = x.shape[-1]
    f = sfft.rfftfreq(n, 1.0 / SR)
    return sfft.irfft(sfft.rfft(x, axis=-1, workers=4) * func(np.maximum(f, 1e-3)),
                      n=n, axis=-1, workers=4)


# ----------------------------------------------------------------------------
# oscillators
# ----------------------------------------------------------------------------
def _phase(freq, n, ph0=0.0):
    inc = np.broadcast_to(np.asarray(freq, float) / SR, (n,))
    ph = (ph0 + np.cumsum(inc)) % 1.0
    return ph, np.minimum(inc, 0.5)


def _saw_ph(t, dt):
    y = 2.0 * t - 1.0
    mk = t < dt
    x = t[mk] / dt[mk]
    y[mk] -= x + x - x * x - 1.0
    mk = t > 1.0 - dt
    x = (t[mk] - 1.0) / dt[mk]
    y[mk] -= x * x + x + x + 1.0
    return y


def saw(freq, n, ph0=0.0):
    t, dt = _phase(freq, n, ph0)
    return _saw_ph(t, dt)


def pulse(freq, n, pw=0.5, ph0=0.0):
    t, dt = _phase(freq, n, ph0)
    return _saw_ph(t, dt) - _saw_ph((t + pw) % 1.0, dt) + (2 * pw - 1)


def sine(freq, n, ph0=0.0):
    if np.isscalar(freq):
        return np.sin(TAU * (freq * np.arange(n) / SR + ph0))
    return np.sin(TAU * (ph0 + np.cumsum(np.asarray(freq) / SR)))


def drift_ratio(n, rng, cents=4.0, rate=0.25):
    return 2.0 ** (cents * smooth_random(n, rng, rate, k=3) / 1200.0)


# ----------------------------------------------------------------------------
# filters
# ----------------------------------------------------------------------------
def _rbj_lp(fc, q):
    w0 = TAU * fc / SR
    c = np.cos(w0)
    al = np.sin(w0) / (2 * q)
    a0 = 1 + al
    return np.array([(1 - c) / 2 / a0, (1 - c) / a0, (1 - c) / 2 / a0, 1.0, -2 * c / a0, (1 - al) / a0])


def _rbj_bp(fc, q):
    w0 = TAU * fc / SR
    c = np.cos(w0)
    al = np.sin(w0) / (2 * q)
    a0 = 1 + al
    return np.array([[al / a0, 0.0, -al / a0, 1.0, -2 * c / a0, (1 - al) / a0]])


def tv_lowpass(x, fc, q=0.707, poles=2, block=128):
    """time-varying resonant low-pass (cascaded biquads, block-updated)."""
    x = np.asarray(x, float)
    n = x.shape[-1]
    fc = np.broadcast_to(np.asarray(fc, float), (n,))
    nsec = max(1, poles // 2)
    qs = [q] + [0.54] * (nsec - 1)
    zi = np.zeros((nsec,) + x.shape[:-1] + (2,))
    y = np.empty_like(x)
    for s in range(0, n, block):
        e = min(s + block, n)
        f = float(min(max(fc[(s + e) // 2], 25.0), SR * 0.45))
        sos = np.stack([_rbj_lp(f, qq) for qq in qs])
        y[..., s:e], zi = signal.sosfilt(sos, x[..., s:e], axis=-1, zi=zi)
    return y


def F(x, kind, fc, order=2, circ=False):
    """static butterworth filter; circ=True pre-rolls the end to avoid a start transient."""
    sos = signal.butter(order, fc, btype=kind, fs=SR, output='sos')
    if not circ:
        return signal.sosfilt(sos, x, axis=-1)
    n = x.shape[-1]
    pad = min(n, SR * 2)
    xx = np.concatenate([x[..., -pad:], x], axis=-1)
    return signal.sosfilt(sos, xx, axis=-1)[..., pad:]


def peaking(x, fc, gain_db, q=1.0, circ=False):
    A = 10 ** (gain_db / 40)
    w0 = TAU * fc / SR
    al = np.sin(w0) / (2 * q)
    c = np.cos(w0)
    b = np.array([1 + al * A, -2 * c, 1 - al * A])
    a = np.array([1 + al / A, -2 * c, 1 - al / A])
    sos = np.concatenate([b / a[0], a / a[0]])[None, :]
    if not circ:
        return signal.sosfilt(sos, x, axis=-1)
    n = x.shape[-1]
    pad = min(n, SR * 2)
    xx = np.concatenate([x[..., -pad:], x], axis=-1)
    return signal.sosfilt(sos, xx, axis=-1)[..., pad:]


# ----------------------------------------------------------------------------
# reverb: 16-line FDN -> impulse response, FFT convolution
# ----------------------------------------------------------------------------
def _hadamard(n):
    H = np.array([[1.0]])
    while H.shape[0] < n:
        H = np.block([[H, H], [H, -H]])
    return H / np.sqrt(n)


_IR = {}


def fdn_ir(rt60=3.0, size=1.0, damp=6000.0, predelay=0.02, seed=7, er=0.6, hp=120.0):
    key = (rt60, size, damp, predelay, seed, er, hp)
    if key in _IR:
        return _IR[key]
    rng = np.random.default_rng(seed)
    N = 16
    base = np.array([1031, 1123, 1201, 1291, 1373, 1459, 1553, 1621,
                     1709, 1801, 1889, 1979, 2069, 2153, 2251, 2339], float)
    lens = np.maximum((base * size * rng.uniform(0.97, 1.03, N)).astype(int), 300)
    B = 256
    total = int(rt60 * 1.5 * SR)
    M = int(lens.max()) + 1
    D = np.zeros((N, total + M + B))
    H = _hadamard(N)
    g = 10 ** (-3.0 * lens / (SR * rt60))
    a = np.exp(-TAU * damp / SR)
    zi = np.zeros(N)
    # diffuse injection: short decaying noise bursts, different per line
    burst = int(0.004 * SR)
    inj = rng.standard_normal((N, burst)) * np.exp(-np.arange(burst) / (burst / 3.0))
    D[:, M:M + burst] += inj
    cL = rng.choice([-1.0, 1.0], N)
    cR = rng.choice([-1.0, 1.0], N)
    outL = np.zeros(total)
    outR = np.zeros(total)
    bq = np.array([1 - a])
    aq = np.array([1.0, -a])
    for t0 in range(0, total, B):
        t1 = min(t0 + B, total)
        rd = np.stack([D[i, M + t0 - lens[i]:M + t1 - lens[i]] for i in range(N)])
        outL[t0:t1] = cL @ rd
        outR[t0:t1] = cR @ rd
        fl = np.empty_like(rd)
        for i in range(N):
            fl[i], zf = signal.lfilter(bq, aq, rd[i] * g[i], zi=[zi[i]])
            zi[i] = zf[0]
        D[:, M + t0:M + t1] += H @ fl
    pre = int(predelay * SR)
    ir = np.zeros((2, pre + total))
    ir[0, pre:] = outL
    ir[1, pre:] = outR
    # early reflections
    for c in range(2):
        for _ in range(14):
            tt = rng.uniform(0.004, 0.07) * size
            idx = pre // 2 + int(tt * SR)
            ir[c, idx] += er * rng.choice([-1, 1]) * np.exp(-tt / 0.05) * 3.0
    ir = F(ir, 'highpass', hp, 2)
    ir = F(ir, 'lowpass', 11000, 2)
    fade = np.ones(ir.shape[1])
    nf = int(0.15 * ir.shape[1])
    fade[-nf:] = np.linspace(1, 0, nf) ** 2
    ir *= fade
    ir /= np.sqrt(np.sum(ir ** 2, axis=1, keepdims=True)) + 1e-12
    _IR[key] = ir
    return ir


def apply_ir(x, ir, circ):
    n = x.shape[1]
    if circ:
        irw = np.zeros((2, n))
        for k in range(0, ir.shape[1], n):
            seg = ir[:, k:k + n]
            irw[:, :seg.shape[1]] += seg
        X = sfft.rfft(x, axis=1, workers=4)
        I = sfft.rfft(irw, axis=1, workers=4)
        return sfft.irfft(X * I, n=n, axis=1, workers=4)
    return np.stack([signal.oaconvolve(x[c], ir[c])[:n] for c in range(2)])


# ----------------------------------------------------------------------------
# effects
# ----------------------------------------------------------------------------
def pan_st(x, pan=0.0):
    a = (np.clip(pan, -1, 1) + 1) * np.pi / 4
    return np.stack([x * np.cos(a), x * np.sin(a)]) * np.sqrt(2)


def wow_flutter(x, circ, wow_ms=1.0, wow_hz=0.45, flut_ms=0.07, flut_hz=6.3, drift_ms=0.5, seed=0):
    rng = np.random.default_rng(seed)
    n = x.shape[1]
    Ls = n / SR
    t = np.arange(n) / SR

    def snap(f):
        return max(1, round(f * Ls)) / Ls if circ else f

    d = (wow_ms * 0.5 * (1 + np.sin(TAU * snap(wow_hz) * t))
         + flut_ms * 0.5 * (1 + np.sin(TAU * snap(flut_hz) * t + 1.0))
         + drift_ms * 0.5 * (1 + smooth_random(n, rng, 0.15, circular=circ)))
    out = np.empty_like(x)
    xp = np.arange(n, dtype=float)
    for c in range(x.shape[0]):
        dc = d + (0.03 * c) * np.sin(TAU * snap(flut_hz * 1.13) * t)
        idx = xp - (dc / 1000.0 * SR + 2.0)
        if circ:
            out[c] = np.interp(idx, xp, x[c], period=n)
        else:
            out[c] = np.interp(idx, xp, x[c])
    return out


def tape_sat(x, drive=1.4):
    return np.tanh(drive * x) / np.tanh(drive)


def chorus(x, circ, depth_ms=2.5, rate=0.35, mix=0.5, seed=3):
    rng = np.random.default_rng(seed)
    n = x.shape[1]
    Ls = n / SR
    t = np.arange(n) / SR
    xp = np.arange(n, dtype=float)
    out = x.copy()
    for c in range(2):
        f = rate * (1 + 0.17 * c)
        if circ:
            f = max(1, round(f * Ls)) / Ls
        d = (7.0 + depth_ms * (1 + np.sin(TAU * f * t + rng.uniform(0, TAU)))) / 1000 * SR
        src = x[c]
        out[c] = (1 - mix) * src + mix * (np.interp(xp - d, xp, src, period=n) if circ else np.interp(xp - d, xp, src))
    return out


def echo(x, circ, delay=0.34, fb=0.35, taps=6, lp=3000.0, pingpong=True, mix=1.0):
    n = x.shape[1]
    d = int(delay * SR)
    out = x.copy()
    cur = x.copy()
    for k in range(1, taps + 1):
        cur = F(cur, 'lowpass', lp, 1, circ) * fb
        if pingpong:
            cur = cur[::-1].copy()
        out_shift = np.zeros_like(cur)
        if circ:
            out_shift = np.roll(cur, d * k, axis=1)
        elif d * k < n:
            out_shift[:, d * k:] = cur[:, :n - d * k]
        out += out_shift * mix
    return out


def crackle(n, rng, density=6.0, level=0.05, circ=True):
    cnt = rng.poisson(density * n / SR)
    imp = np.zeros(n)
    pos = rng.integers(0, n, cnt)
    amp = (rng.pareto(2.5, cnt) + 0.2) * rng.choice([-1, 1], cnt)
    np.add.at(imp, pos, amp)
    k = int(0.0008 * SR)
    ker = rng.standard_normal(k) * np.exp(-np.arange(k) / (k / 4))
    y = np.convolve(imp, ker)
    if circ:
        y[:len(ker) - 1] += y[n:]
    y = y[:n]
    y = fft_filter(y, lambda f: 1 / (1 + (900 / f) ** 2) / (1 + (f / 9000) ** 2))
    return y / (np.max(np.abs(y)) + 1e-9) * level


def radio_fx(x, rng, circ, band=(330, 3200), drive=2.2, fade=0.45, static=0.05, whistle=0.006, crack=0.05):
    mono = x.mean(axis=0)
    n = mono.shape[0]
    y = F(mono, 'bandpass', band, 3, circ)
    pk = np.max(np.abs(y)) + 1e-9
    y = np.tanh(drive * y / pk) / np.tanh(drive) * pk
    g = 1 - fade * (0.5 + 0.5 * smooth_random(n, rng, 0.25, circular=circ)) ** 2
    y = y * g
    rms = np.sqrt(np.mean(y ** 2)) + 1e-9
    st = fft_noise(n, rng, 400, 5000) * static * rms * 6 * (0.7 + 0.3 * smooth_random(n, rng, 0.6, circular=circ))
    wf = 1500 + 500 * smooth_random(n, rng, 0.08, circular=circ)
    wh = sine(wf, n) * whistle * rms * 6 * (0.5 + 0.5 * smooth_random(n, rng, 0.2, circular=circ))
    cr = crackle(n, rng, 10, crack * rms * 8, circ)
    y = y + st + wh + cr
    return np.stack([y, y * 0.96])


def limiter(x, ceiling_db=-1.5, look=0.004, circ=False):
    ceil = 10 ** (ceiling_db / 20)
    pk = np.max(np.abs(x), axis=0)
    g = np.minimum(1.0, ceil / np.maximum(pk, 1e-9))
    w = int(look * SR) * 2 + 1
    mode = 'wrap' if circ else 'nearest'
    g = minimum_filter1d(g, w, mode=mode)
    g = uniform_filter1d(g, w, mode=mode)
    # slower release layer
    w2 = int(0.05 * SR) * 2 + 1
    g2 = uniform_filter1d(minimum_filter1d(g, w2, mode=mode), w2, mode=mode)
    g = np.minimum(g, 0.5 * (g + g2))
    y = x * g
    return np.clip(y, -ceil, ceil)


# ----------------------------------------------------------------------------
# loudness (ITU-R BS.1770-4, 48 kHz coefficients)
# ----------------------------------------------------------------------------
def lufs(x):
    b1 = [1.53512485958697, -2.69169618940638, 1.19839281085285]
    a1 = [1.0, -1.69065929318241, 0.73248077421585]
    b2 = [1.0, -2.0, 1.0]
    a2 = [1.0, -1.99004745483398, 0.99007225036621]
    y = signal.lfilter(b2, a2, signal.lfilter(b1, a1, x, axis=-1), axis=-1)
    blk = int(0.4 * SR)
    hop = int(0.1 * SR)
    n = y.shape[1]
    if n < blk:
        blk = n
    starts = np.arange(0, n - blk + 1, hop)
    cs = np.concatenate([np.zeros((y.shape[0], 1)), np.cumsum(y ** 2, axis=1)], axis=1)
    z = (cs[:, starts + blk] - cs[:, starts]) / blk
    zs = z.sum(axis=0)
    lk = -0.691 + 10 * np.log10(zs + 1e-20)
    gate = lk > -70
    if not gate.any():
        return -99.0
    rel = -0.691 + 10 * np.log10(zs[gate].mean()) - 10
    g2 = gate & (lk > rel)
    return -0.691 + 10 * np.log10(zs[g2].mean())


def master(x, target, circ, ceiling=-1.5):
    y = x.copy()
    for _ in range(4):
        cur = lufs(y)
        y = y * 10 ** ((target - cur) / 20)
        y = limiter(y, ceiling, circ=circ)
        if abs(lufs(y) - target) < 0.15:
            break
    return y


# ----------------------------------------------------------------------------
# instruments (return mono (n,) or stereo (2, n))
# ----------------------------------------------------------------------------
def supersaw_pad(midis, dur, rng, a=1.5, d=1.0, s=0.85, r=2.5, detune=0.12, nv=5,
                 cut_lo=350, cut_hi=2200, q=0.8, vib=0.0, poles=4, wave='saw'):
    n = int((dur + r) * SR)
    L = np.zeros(n)
    R = np.zeros(n)
    offs = np.linspace(-1, 1, nv) * detune if nv > 1 else np.zeros(1)
    t = np.arange(n) / SR
    for mi in midis:
        for k, o in enumerate(offs):
            f = hz(mi + o + rng.normal(0, 0.01)) * drift_ratio(n, rng, 4, 0.3)
            if vib:
                vr = rng.uniform(4.6, 5.6)
                ramp = np.minimum(t / 1.5, 1)
                f = f * 2 ** (vib * ramp * np.sin(TAU * vr * t + rng.uniform(0, TAU)) / 1200)
            if wave == 'saw':
                sgl = saw(f, n, rng.random())
            else:
                sgl = pulse(f, n, 0.5, rng.random())
            p = (k / (nv - 1)) * 2 - 1 if nv > 1 else 0
            if k % 2:
                p = -p
            L += sgl * (0.5 - 0.42 * p)
            R += sgl * (0.5 + 0.42 * p)
    env = adsr(dur, a, d, s, r)[:n]
    if len(env) < n:
        env = np.pad(env, (0, n - len(env)))
    fc = cut_lo * (cut_hi / cut_lo) ** (env / max(env.max(), 1e-9))
    st = tv_lowpass(np.stack([L, R]), fc, q, poles=poles, block=256)
    return st * env / np.sqrt(len(midis) * nv) * 0.6


VOWELS = {
    'a': [(780, 90, 1.0), (1180, 100, 0.45), (2700, 140, 0.16), (3600, 160, 0.07), (4900, 200, 0.025)],
    'o': [(480, 70, 1.0), (820, 90, 0.4), (2750, 120, 0.08), (3500, 150, 0.04)],
    'u': [(330, 55, 1.0), (720, 70, 0.18), (2500, 150, 0.035), (3400, 180, 0.015)],
    'e': [(520, 70, 1.0), (1750, 110, 0.35), (2550, 140, 0.18), (3500, 160, 0.06)],
}


def formants(x, vowel, shift=1.0):
    y = np.zeros_like(x)
    for f, bw, gn in VOWELS[vowel]:
        y += gn * signal.sosfilt(_rbj_bp(f * shift, f / bw), x, axis=-1)
    return y


def choir(midis, dur, rng, vowel='a', a=1.5, d=1.0, s=1.0, r=3.0, vpn=3, det=10.0, vib=22.0, breath=0.05,
          bend=None):
    n = int((dur + r) * SR)
    t = np.arange(n) / SR
    src = np.zeros((2, n))
    for mi in midis:
        for v in range(vpn):
            cents = rng.normal(0, det)
            vr = rng.uniform(4.5, 5.8)
            ramp = np.clip((t - rng.uniform(0.2, 0.8)) / 0.8, 0, 1)
            vb = vib * rng.uniform(0.6, 1.2) * ramp * np.sin(TAU * vr * t + rng.uniform(0, TAU))
            cents_t = cents + vb + 6 * smooth_random(n, rng, 0.4, k=3)
            if bend is not None:
                cents_t = cents_t + bend[:n] if len(bend) >= n else cents_t + np.pad(bend, (0, n - len(bend)), mode='edge')
            f = hz(mi) * 2 ** (cents_t / 1200)
            x = saw(f, n, rng.random())
            x *= 1 + 0.12 * smooth_random(n, rng, 1.2, k=2)
            p = rng.uniform(-0.8, 0.8)
            src += pan_st(x, p)
    src /= np.sqrt(len(midis) * vpn)
    noise = rng.standard_normal((2, n)) * breath
    shift = 1.0 if np.mean(midis) < 62 else 1.06
    y = formants(src + noise, vowel, shift) * 2.2 + 0.18 * F(src, 'lowpass', 450, 2)
    env = adsr(dur, a, d, s, r)[:n]
    if len(env) < n:
        env = np.pad(env, (0, n - len(env)))
    return y * env


def lead_phrase(notes, rng, glide=0.06, detune=7.0, vib=16.0, vib_hz=5.3, vib_delay=0.35,
                a=0.03, r=0.4, cut=800.0, cut_env=2200.0, cut_dec=0.5, q=1.4, sub=0.25,
                drive=1.3, tail=1.0, wave='saw'):
    notes = sorted(notes)
    t_end = max(t + d for t, d, _, _ in notes) + r + tail
    n = int(t_end * SR)
    T = np.arange(n) / SR
    target = np.full(n, notes[0][2])
    amp = np.zeros(n)
    fenv = np.zeros(n)
    vr = np.zeros(n)
    for (t0, d, mi, vel) in notes:
        i0 = int(t0 * SR)
        target[i0:] = mi
        e = adsr(d, a, 0.25, 0.8, r) * vel
        i1 = min(n, i0 + len(e))
        amp[i0:i1] = np.maximum(amp[i0:i1], e[:i1 - i0])
        k = np.arange(i1 - i0) / SR
        fenv[i0:i1] = np.maximum(fenv[i0:i1], vel * np.exp(-k / cut_dec))
        ramp = np.clip((k - vib_delay) / 0.5, 0, 1) * (k < d + r)
        vr[i0:i1] = np.maximum(vr[i0:i1], ramp)
    al = np.exp(-1.0 / (glide * SR))
    pitch = signal.lfilter([1 - al], [1, -al], target, zi=[target[0] * al])[0]
    pitch = pitch + vib / 100 * vr * np.sin(TAU * vib_hz * T) + 0.04 * smooth_random(n, rng, 0.3)
    f = hz(pitch)
    if wave == 'saw':
        osc = saw(f * 2 ** (detune / 1200), n, rng.random()) + saw(f * 2 ** (-detune / 1200), n, rng.random())
    else:
        osc = pulse(f * 2 ** (detune / 1200), n, 0.42, rng.random()) + saw(f * 2 ** (-detune / 1200), n, rng.random())
    if sub:
        osc += sub * pulse(f / 2, n, 0.5, rng.random())
    fc = cut + cut_env * fenv
    y = tv_lowpass(osc * 0.5, fc, q, poles=4)
    y = np.tanh(drive * y) / drive
    return y * amp


def celesta(mi, vel=1.0, dur=None, rng=None, length=None):
    f = float(hz(mi))
    sc = (440.0 / f) ** 0.35
    length = length or 4.0 * sc
    n = int(length * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)
    for ratio, am, dec in [(1, 1.0, 2.4), (2, 0.16, 0.9), (3, 0.04, 0.45), (4.02, 0.11, 0.32), (6.1, 0.03, 0.12)]:
        if f * ratio > 16000:
            continue
        y += am * np.sin(TAU * f * ratio * t) * np.exp(-t / (dec * sc))
    y += 0.25 * np.sin(TAU * f * t + 1.5 * np.exp(-t / 0.012) * np.sin(TAU * f * 7 * t)) * np.exp(-t / 0.02)
    y *= 1 - np.exp(-t / 0.0015)
    if dur is not None:
        y *= np.where(t > dur, np.exp(-(t - dur) / 0.35), 1.0)
    return y * vel * 0.5


def music_box(mi, vel=1.0, rng=None):
    f = float(hz(mi))
    sc = (523.0 / f) ** 0.3
    n = int(3.0 * sc * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)
    for ratio, am, dec in [(1, 1.0, 1.7), (1.0018, 0.35, 1.5), (2.0, 0.22, 0.7), (4.95, 0.2, 0.2), (9.2, 0.1, 0.05), (13.6, 0.06, 0.02)]:
        if f * ratio > 18000:
            continue
        y += am * np.sin(TAU * f * ratio * t + 0.3 * ratio) * np.exp(-t / (dec * sc))
    y *= 1 - np.exp(-t / 0.0008)
    return y * vel * 0.45


def fm_bell(mi, vel=1.0, dec=5.0, ratio=1.4, index=2.5):
    f = float(hz(mi))
    n = int(dec * 1.6 * SR)
    t = np.arange(n) / SR
    I = index * np.exp(-t / 0.9) + 0.25
    y = np.sin(TAU * f * t + I * np.sin(TAU * f * ratio * t)) * np.exp(-t / dec)
    y += 0.35 * np.sin(TAU * f * 2.76 * t) * np.exp(-t / (dec * 0.3))
    y += 0.2 * np.sin(TAU * f * 5.4 * t) * np.exp(-t / (dec * 0.1))
    y *= 1 - np.exp(-t / 0.002)
    return y * vel * 0.4


def felt_piano(mi, dur, vel=0.7, rng=None, rel=0.35, bright=0.5):
    f = float(hz(mi))
    total = dur + rel + 0.05
    sus = 3.8 * (220 / f) ** 0.45
    n = int(min(total, sus * 2.5 + 0.1) * SR) if dur > sus * 2.5 else int(total * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)
    Bc = 0.00035
    for k in range(1, 17):
        fk = k * f * np.sqrt(1 + Bc * k * k)
        if fk > 11000:
            break
        am = (1.0 / k ** 1.25) * np.exp(-(k - 1) * (0.55 - 0.35 * bright * vel))
        dk = sus / (1 + 0.3 * (k - 1))
        y += am * 0.5 * (np.sin(TAU * fk * 1.0006 * t) + np.sin(TAU * fk * 0.9994 * t + 0.4)) * np.exp(-t / dk)
    hl = int(0.012 * SR)
    if rng is not None and hl < n:
        y[:hl] += F(rng.standard_normal(hl), 'lowpass', 1200, 2) * np.exp(-np.arange(hl) / (hl / 4)) * 0.15
    y *= 1 - np.exp(-t / (0.006 - 0.003 * vel))
    y *= np.where(t > dur, np.exp(-(t - dur) / (rel / 4)), 1.0)
    return y * vel * 0.35


def analog_pluck(mi, dur, vel, rng, cut=500, env=3000, dec=0.15, q=1.3, r=0.15, drive=1.0, detune=6.0, adec=0.5,
                 sus=0.0):
    n = int((dur + r) * SR)
    t = np.arange(n) / SR
    f = float(hz(mi))
    osc = saw(f * 2 ** (detune / 1200), n, rng.random()) + saw(f * 2 ** (-detune / 1200), n, rng.random())
    fc = cut + env * vel * np.exp(-t / dec)
    y = tv_lowpass(osc * 0.5, fc, q, poles=4, block=64)
    if drive > 1:
        y = np.tanh(drive * y) / np.tanh(drive)
    a_env = (1 - np.exp(-t / 0.002)) * (sus + (1 - sus) * np.exp(-t / adec))
    a_env *= np.where(t > dur, np.exp(-(t - dur) / (r / 4)), 1.0)
    return y * a_env * vel


def dist_bass(mi, dur, vel, rng, cut=180, env=2200, dec=0.09, drive=4.0, r=0.06):
    n = int((dur + r) * SR)
    t = np.arange(n) / SR
    f = float(hz(mi))
    osc = saw(f * 1.004, n, rng.random()) + saw(f * 0.996, n, rng.random()) + 0.35 * pulse(f / 2, n, 0.5, rng.random())
    fc = cut + env * vel * np.exp(-t / dec)
    y = tv_lowpass(osc * 0.4, fc, 2.2, poles=4, block=64)
    y = np.tanh(drive * y)
    y = F(y, 'lowpass', 3500, 2)
    y += 0.3 * np.sin(TAU * f * t)
    a_env = (1 - np.exp(-t / 0.002)) * np.where(t > dur, np.exp(-(t - dur) / (r / 4)), 1.0)
    return y * a_env * vel


def sub_note(mi, dur, vel=1.0, a=0.3, r=1.0, h2=0.15):
    n = int((dur + r) * SR)
    f = float(hz(mi))
    t = np.arange(n) / SR
    y = np.sin(TAU * f * t) + h2 * np.sin(TAU * 2 * f * t + 0.3) + 0.05 * np.sin(TAU * 3 * f * t)
    e = adsr(dur, a, 0.5, 1.0, r)[:n]
    return y[:len(e)] * e * vel


# --- percussion -------------------------------------------------------------
def kick(vel=1.0, f0=150, f1=44, pdec=0.045, adec=0.32, click=0.25, drive=1.6, rng=None):
    n = int(0.9 * SR)
    t = np.arange(n) / SR
    f = f1 + (f0 - f1) * np.exp(-t / pdec)
    y = np.sin(TAU * np.cumsum(f) / SR) * np.exp(-t / adec)
    r = rng if rng is not None else np.random.default_rng(1)
    y += click * F(r.standard_normal(n), 'highpass', 2000, 2) * np.exp(-t / 0.003)
    return np.tanh(drive * y) / np.tanh(drive) * vel


def snare(vel, rng, body=185, dec=0.16):
    n = int(0.6 * SR)
    t = np.arange(n) / SR
    y = 0.7 * (np.sin(TAU * body * t) + 0.5 * np.sin(TAU * body * 1.78 * t)) * np.exp(-t / 0.06)
    y += F(rng.standard_normal(n), 'bandpass', (1200, 9000), 2) * np.exp(-t / dec)
    return np.tanh(1.5 * y) * vel * 0.8


def metal_hit(base, rng, dec=1.0, vel=1.0, drive=2.0, noise=0.4):
    n = int(dec * 3 * SR)
    t = np.arange(n) / SR
    y = np.zeros(n)
    for ratio in [1, 1.58, 2.31, 2.76, 3.41, 4.07, 5.4, 6.8, 8.9]:
        rr = ratio * rng.uniform(0.98, 1.02)
        if base * rr > 15000:
            continue
        y += rng.uniform(0.3, 1.0) / ratio ** 0.5 * np.sin(TAU * base * rr * t + rng.uniform(0, TAU)) \
            * np.exp(-t / (dec * rng.uniform(0.3, 1.0) / ratio ** 0.3))
    y += noise * F(rng.standard_normal(n), 'bandpass', (800, 8000), 2) * np.exp(-t / 0.03)
    y *= 1 - np.exp(-t / 0.0007)
    y = np.tanh(drive * y / (np.max(np.abs(y)) + 1e-9))
    return y * vel


def tick(freq=3200, vel=1.0, rng=None):
    n = int(0.03 * SR)
    t = np.arange(n) / SR
    y = np.sin(TAU * freq * t) * np.exp(-t / 0.0035)
    y += 0.6 * np.sin(TAU * freq * 2.3 * t) * np.exp(-t / 0.002)
    return y * vel


def hat(vel, rng, dec=0.035):
    n = int(max(0.2, dec * 6) * SR)
    t = np.arange(n) / SR
    sq = np.zeros(n)
    for fr in [263, 400, 421, 474, 587, 845]:
        sq += np.sign(np.sin(TAU * fr * 1.9 * t + rng.uniform(0, TAU)))
    y = 0.5 * sq / 6 + rng.standard_normal(n)
    y = F(y, 'highpass', 7000, 4) * np.exp(-t / dec)
    return y * vel * 0.6


def tom(f0, vel, rng):
    n = int(0.7 * SR)
    t = np.arange(n) / SR
    f = f0 * (1 + 0.6 * np.exp(-t / 0.04))
    y = np.sin(TAU * np.cumsum(f) / SR) * np.exp(-t / 0.25)
    y += 0.2 * F(rng.standard_normal(n), 'bandpass', (300, 3000), 2) * np.exp(-t / 0.05)
    return np.tanh(1.8 * y) * vel


def boom(vel, rng, dur=4.0, f=38):
    n = int(dur * SR)
    t = np.arange(n) / SR
    ff = f * (1 + 0.8 * np.exp(-t / 0.08))
    y = np.sin(TAU * np.cumsum(ff) / SR) * np.exp(-t / (dur / 4))
    y += 0.5 * F(rng.standard_normal(n), 'lowpass', 180, 2) * np.exp(-t / (dur / 5))
    y += 0.3 * F(rng.standard_normal(n), 'bandpass', (200, 2500), 2) * np.exp(-t / 0.05)
    y *= 1 - np.exp(-t / 0.002)
    return np.tanh(1.4 * y) * vel


def riser(dur, rng, f0=200, f1=6000, vel=1.0):
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = rng.standard_normal((2, n))
    fc = f0 * (f1 / f0) ** (t / dur) ** 1.5
    y = tv_lowpass(x, fc, 3.0, poles=2, block=128)
    y += 0.3 * pan_st(saw(fc / 8, n) * 0.3, 0)
    return y * (t / dur) ** 2 * vel


def bowed_metal(dur, rng, base=180, vel=1.0):
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = rng.standard_normal(n) * (0.6 + 0.4 * smooth_random(n, rng, 3.0))
    y = np.zeros(n)
    for ratio in [1, 2.41, 3.87, 5.13, 7.2]:
        fr = base * ratio * rng.uniform(0.98, 1.02)
        q = 150 * rng.uniform(0.7, 1.3)
        y += signal.sosfilt(_rbj_bp(fr, q), x) / ratio ** 0.4
    env = np.sin(np.pi * np.clip(t / dur, 0, 1)) ** 1.5
    y = y * env * (0.8 + 0.2 * smooth_random(n, rng, 0.8))
    return y / (np.max(np.abs(y)) + 1e-9) * vel


def ans_cloud(dur, pitches, rng, count=24, spread=0.45, glide=0.35, a=3.0, r=4.0, octs=(0, 0, 12, 24),
              rate=0.12, noise_am=0.25):
    n = int((dur + r) * SR)
    t = np.arange(n) / SR
    y = np.zeros((2, n))
    am_noise = F(rng.standard_normal(n + SR), 'lowpass', 40, 2)
    am_noise /= np.std(am_noise) + 1e-9
    for k in range(count):
        base = rng.choice(pitches) + rng.choice(octs) + rng.uniform(-spread, spread)
        p = base + glide * smooth_random(n, rng, rate, k=2)
        x = sine(hz(p), n, rng.random())
        off = rng.integers(0, SR)
        x *= 1 + noise_am * am_noise[off:off + n]
        sw = (0.5 + 0.5 * np.sin(TAU * rng.uniform(0.03, 0.12) * t + rng.uniform(0, TAU))) ** 2
        y += pan_st(x * sw / (1 + (base - 60) / 24 if base > 60 else 1), rng.uniform(-0.9, 0.9))
    env = adsr(dur, a, 1.0, 1.0, r)[:n]
    if len(env) < n:
        env = np.pad(env, (0, n - len(env)))
    return y * env / np.sqrt(count)


# ----------------------------------------------------------------------------
# mixer
# ----------------------------------------------------------------------------
class Mix:
    def __init__(self, length, loop=True, tail=24.0):
        self.L = int(round(length * SR))
        self.loop = loop
        self.N = self.L + int(tail * SR)
        self.buses = {}

    def add(self, bus, sig, t, gain=1.0, pan=0.0):
        if sig.ndim == 1:
            sig = pan_st(sig, pan)
        elif pan:
            sig = sig * np.array([[np.sqrt(1 - pan) if pan > 0 else 1.0], [np.sqrt(1 + pan) if pan < 0 else 1.0]])
        b = self.buses.setdefault(bus, np.zeros((2, self.N)))
        i0 = int(round(t * SR))
        if self.loop:
            i0 %= self.L
        elif i0 < 0:
            sig = sig[:, -i0:]
            i0 = 0
        self._place(b, sig * gain, i0)

    def _place(self, b, sig, i0):
        n = sig.shape[1]
        room = self.N - i0
        if n <= room:
            b[:, i0:i0 + n] += sig
            return
        b[:, i0:] += sig[:, :room]
        if self.loop:
            self._place(b, sig[:, room:], self.N - self.L)

    def render(self, irs, sends, busfx=None, busgain=None, masterfx=None):
        busfx = busfx or {}
        busgain = busgain or {}
        circ = self.loop
        n = self.L if circ else self.N
        out = np.zeros((2, n))
        rin = {}
        for name, x in self.buses.items():
            if circ:
                y = x[:, :self.L].copy()
                y[:, :self.N - self.L] += x[:, self.L:]
            else:
                y = x
            for fn in busfx.get(name, []):
                y = fn(y, circ)
            y = y * busgain.get(name, 1.0)
            if os.environ.get('NB_DEBUG'):
                print(f'   bus {name:10s} rms {20*np.log10(np.sqrt(np.mean(y**2))+1e-12):6.1f} dB  peak {20*np.log10(np.max(np.abs(y))+1e-12):6.1f}')
            out += y
            for rn, amt in sends.get(name, {}).items():
                rin[rn] = rin.get(rn, 0) + y * amt
        for rn, xin in rin.items():
            w = apply_ir(xin, irs[rn], circ)
            if os.environ.get('NB_DEBUG'):
                print(f'   rev {rn:10s} rms {20*np.log10(np.sqrt(np.mean(w**2))+1e-12):6.1f} dB')
            out += w
        for fn in (masterfx or []):
            out = fn(out, circ)
        return out


# ----------------------------------------------------------------------------
# output helpers
# ----------------------------------------------------------------------------
def save(name, x, circ, target, ceiling=-1.5, fade_out=None):
    os.makedirs(WAV_DIR, exist_ok=True)
    os.makedirs(OGG_DIR, exist_ok=True)
    x = x - np.mean(x, axis=1, keepdims=True) if circ else x
    if fade_out:
        nf = int(fade_out * SR)
        x[:, -nf:] *= np.linspace(1, 0, nf) ** 2
    y = master(x, target, circ, ceiling)
    if not circ:
        # trim trailing silence below -80 dBFS, keep tiny fade
        a = np.max(np.abs(y), axis=0)
        nz = np.nonzero(a > 10 ** (-80 / 20))[0]
        end = min(y.shape[1], (nz[-1] + int(0.05 * SR)) if len(nz) else y.shape[1])
        y = y[:, :end]
        nf = min(int(0.02 * SR), y.shape[1])
        y[:, -nf:] *= np.linspace(1, 0, nf)
    wav = os.path.join(WAV_DIR, name + '.wav')
    sf.write(wav, y.T.astype(np.float32), SR, subtype='FLOAT')
    ogg = os.path.join(OGG_DIR, name + '.ogg')
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', '-i', wav, '-c:a', 'libvorbis', '-q:a', '6',
                    '-ar', str(SR), '-ac', '2', ogg], check=True)
    seam = None
    if circ:
        d = np.abs(np.diff(y, axis=1))
        seam = float(np.max(np.abs(y[:, 0] - y[:, -1])) / (np.percentile(d, 99.9) + 1e-12))
    spectro(name, y)
    return dict(name=name, dur=y.shape[1] / SR, lufs_internal=lufs(y), peak=20 * np.log10(np.max(np.abs(y))),
                seam=seam)


def spectro(name, y):
    try:
        import matplotlib
        matplotlib.use('Agg')
        import matplotlib.pyplot as plt
    except Exception:
        return
    os.makedirs(PNG_DIR, exist_ok=True)
    mono = y.mean(axis=0)
    f, t, S = signal.spectrogram(mono, SR, nperseg=4096, noverlap=2048)
    fig, ax = plt.subplots(2, 1, figsize=(14, 7), gridspec_kw={'height_ratios': [3, 1]})
    ax[0].pcolormesh(t, f, 10 * np.log10(S + 1e-14), shading='auto', vmin=-130, vmax=-40, cmap='magma')
    ax[0].set_yscale('symlog', linthresh=200)
    ax[0].set_ylim(30, 20000)
    ax[0].set_title(name)
    hop = SR // 20
    env = np.sqrt(uniform_filter1d(mono ** 2, hop))[::hop]
    ax[1].plot(np.arange(len(env)) * hop / SR, 20 * np.log10(env + 1e-9))
    ax[1].set_ylim(-70, 0)
    ax[1].set_xlim(0, len(mono) / SR)
    fig.tight_layout()
    fig.savefig(os.path.join(PNG_DIR, name + '.png'), dpi=70)
    plt.close(fig)


# ============================================================================
# COMPOSITIONS
# ============================================================================
def merge_chords(prog, bar):
    """[(chord, bass), ...] per bar -> [(start_bar, n_bars, chord, bass)] merging repeats"""
    out = []
    for i, (c, b) in enumerate(prog):
        if out and out[-1][2] == c and out[-1][3] == b:
            out[-1][1] += 1
        else:
            out.append([i, 1, c, b])
    return out


# --- shared signature motif (D minor) ---------------------------------------
THEME_A = [('A4', 2), ('D5', 1), ('E5', 1), ('F5', 3), ('E5', .5), ('D5', .5),
           ('D5', 2), ('Bb4', 1), ('G4', 1), ('A4', 3), (None, 1),
           ('A4', 2), ('D5', 1), ('E5', 1), ('G5', 3), ('F5', .5), ('Eb5', .5),
           ('D5', 1.5), ('C5', .5), ('Bb4', 1), ('A4', 1), ('E4', 1), ('G4', 1), ('C#5', 2)]
THEME_A_END2 = [('E5', 1), ('C#5', 1), ('A4', 2)]
THEME_B = [('C5', 1), ('F5', 1), ('A5', 2), ('G5', 2), ('E5', 1), ('C5', 1),
           ('F5', 3), ('E5', .5), ('D5', .5), ('E5', 4),
           ('D5', 1), ('F5', 1), ('Bb5', 2), ('A5', 2), ('G5', 1), ('F5', 1),
           ('F5', 2), ('D5', 1), ('Bb4', 1), ('C#5', 2), ('E5', 1), ('C#5', 1)]

A_CH = [ch('A3', 'D4', 'F4'), ch('Bb3', 'D4', 'F4'), ch('Bb3', 'D4', 'G4'), ch('A3', 'C#4', 'E4'),
        ch('A3', 'D4', 'F4'), ch('Bb3', 'Eb4', 'G4'), ch('Bb3', 'D4', 'G4'), ch('A3', 'C#4', 'E4', 'G4')]
A_BASS = ch('D2', 'Bb1', 'G1', 'A1', 'D2', 'Eb2', 'Bb1', 'A1')
B_CH = [ch('A3', 'C4', 'F4'), ch('G3', 'C4', 'E4'), ch('A3', 'D4', 'F4'), ch('A3', 'C4', 'E4'),
        ch('Bb3', 'D4', 'F4'), ch('A3', 'C4', 'F4'), ch('G3', 'Bb3', 'D4', 'F4'), ch('A3', 'C#4', 'E4', 'G4')]
B_BASS = ch('F2', 'E2', 'D2', 'A1', 'Bb1', 'A1', 'G1', 'A1')


def piece_menu():
    rng = np.random.default_rng(1001)
    bpm, bpb = 66.0, 4
    spb = 60 / bpm
    bar = bpb * spb
    nb = 40
    mix = Mix(nb * bar, loop=True, tail=22)

    def T(b, beat=0.0):
        return (b * bpb + beat) * spb

    intro = [(A_CH[0], A_BASS[0]), (A_CH[0], A_BASS[0]), (A_CH[1], A_BASS[1]), (A_CH[3], A_BASS[3])]
    secA = list(zip(A_CH, A_BASS))
    secB = list(zip(B_CH, B_BASS))
    outro = [(A_CH[0], A_BASS[0]), (A_CH[1], A_BASS[1]), (A_CH[5], A_BASS[5]), (A_CH[7], A_BASS[7])]
    prog = intro + secA + secA + secB + secA + outro
    sect = ['intro'] * 4 + ['A1'] * 8 + ['A2'] * 8 + ['B'] * 8 + ['A3'] * 8 + ['outro'] * 4
    lvl = {'intro': 0.55, 'A1': 0.8, 'A2': 0.85, 'B': 0.95, 'A3': 1.0, 'outro': 0.6}
    bright = {'intro': 1200, 'A1': 2000, 'A2': 2300, 'B': 3000, 'A3': 3300, 'outro': 1400}

    # pads: per bar (so section dynamics follow), long overlaps
    for i, (c, b) in enumerate(prog):
        s = sect[i]
        p = supersaw_pad(c, bar + 0.25, rng, a=1.4 if i == 0 or prog[i - 1][0] != c else 0.6, d=1.5, s=0.85,
                         r=2.2, detune=0.13, nv=5, cut_lo=320, cut_hi=bright[s], q=0.9)
        mix.add('pad', p, T(i), gain=lvl[s])
        # sub bass
        mix.add('bass', sub_note(b, bar - 0.1, 0.9, a=0.25, r=0.8, h2=0.35), T(i), gain=lvl[s] * (0.6 if s == 'intro' else 1))
        # low strings (root + fifth) from A2 on
        if s in ('A2', 'B', 'A3'):
            ls = supersaw_pad([b + 12, b + 19], bar + 0.2, rng, a=1.0, r=1.8, detune=0.08, nv=3,
                              cut_lo=250, cut_hi=1100, q=0.7, vib=10)
            mix.add('strings', ls, T(i), gain=0.55)
        # arpeggio (8ths)
        if s in ('A1', 'A2', 'B', 'A3') or (s == 'outro' and i < 38):
            tones = sorted(c)[:3]
            tones = tones + [tones[0] + 12]
            pat = [0, 1, 2, 3, 2, 1, 2, 3]
            av = {'A1': 0.5, 'A2': 0.6, 'B': 0.7, 'A3': 0.75, 'outro': 0.4}[s]
            if s == 'outro':
                av *= (39 - i) / 3
            for k in range(8):
                v = av * (1.0 if k % 2 == 0 else 0.75) * rng.uniform(0.9, 1.05)
                nn = analog_pluck(tones[pat[k]], spb * 0.45, v, rng, cut=600, env=3200, dec=0.12, q=1.1, adec=0.35)
                mix.add('arp', nn, T(i, k * 0.5), pan=0.35 if k % 2 else -0.35)

    # lead melody
    notes = []
    notes += seq_notes(THEME_A, 4 * bpb, spb, vel=0.85)
    a2 = THEME_A[:-3] + THEME_A_END2
    notes += seq_notes(a2, 12 * bpb, spb, vel=0.9)
    notes += seq_notes(THEME_B, 20 * bpb, spb, vel=0.95)
    notes += seq_notes(THEME_A, 28 * bpb, spb, vel=1.0)
    ld = lead_phrase(notes, rng, glide=0.07, detune=6, vib=18, cut=950, cut_env=2600, cut_dec=0.6, q=1.3, sub=0.2)
    mix.add('lead', ld, 0.0, gain=0.9)
    # celesta doubling (A2 an octave up quietly, A3 louder)
    for (t, d, mi, v) in seq_notes(a2, 12 * bpb, spb):
        mix.add('cel', celesta(mi + 12, 0.35, rng=rng), t, pan=0.2)
    for (t, d, mi, v) in seq_notes(THEME_A, 28 * bpb, spb):
        mix.add('cel', celesta(mi + 12, 0.55, rng=rng), t, pan=0.2)
    # outro celesta: motif fragment, slow
    outro_mel = [('A4', 2), ('D5', 2), ('E5', 2), ('F5', 4), ('E5', 2), (None, 4)]
    for (t, d, mi, v) in seq_notes(outro_mel, 36 * bpb, spb):
        mix.add('cel', celesta(mi + 12, 0.6, rng=rng), t, pan=-0.15)
        mix.add('cel', celesta(mi, 0.35, rng=rng), t + 0.01, pan=0.15)
    # intro: music box motif heard through a radio
    intro_mel = [('A4', 2), ('D5', 1), ('E5', 1), ('F5', 3), ('E5', .5), ('D5', .5), ('C#5', 4), (None, 4)]
    for (t, d, mi, v) in seq_notes(intro_mel, 0.5, spb):
        mix.add('radio', music_box(mi + 12, 0.9, rng=rng), t)
        mix.add('radio', music_box(mi, 0.4, rng=rng), t + 0.005)
    # radio static bed in the intro only (periodic envelope inside the loop)
    nstat = int(T(5) * SR)
    stat = rng.standard_normal(nstat) * 0.02
    stat *= np.sin(np.pi * np.clip(np.arange(nstat) / nstat, 0, 1)) ** 2
    mix.add('radio', stat, T(-0.5))

    # choir
    for st, nbars, c, b in merge_chords(prog, bar):
        s = sect[st]
        if s == 'A2':
            mix.add('choir', choir(c, nbars * bar, rng, 'u', a=1.8, r=2.5, vpn=3), T(st), gain=0.55)
        elif s == 'B':
            mix.add('choir', choir(c, nbars * bar, rng, 'a', a=1.2, r=2.5, vpn=3), T(st), gain=0.6)
            mix.add('choir', choir([c[-1] + 12], nbars * bar, rng, 'o', a=1.5, r=2.5, vpn=4), T(st), gain=0.3)
        elif s == 'A3':
            mix.add('choir', choir(c, nbars * bar, rng, 'a', a=1.0, r=2.5, vpn=3), T(st), gain=0.6)
        elif s == 'outro' or s == 'intro':
            mix.add('choir', choir(c, nbars * bar, rng, 'u', a=2.5, r=3.0, vpn=2), T(st), gain=0.35)

    # deep tower bell at section starts
    for b_ in (4, 20, 36):
        mix.add('bell', fm_bell(m('D3'), 0.6, dec=5, ratio=1.41, index=2.0), T(b_), pan=-0.3)
        mix.add('bell', fm_bell(m('A3'), 0.25, dec=4, ratio=1.41, index=1.5), T(b_) + 0.02, pan=0.3)

    # noise beds (circular)
    n = mix.L
    hiss = fft_noise(n, rng, 2000, 14000) * 0.0025
    cr = crackle(n, rng, 5, 0.03, True)
    mix.add('noise', np.stack([hiss + cr, hiss * 0.9 + np.roll(cr, 9000)]), 0.0)

    irs = {'hall': fdn_ir(4.2, 1.3, 5500, 0.03, seed=11), 'room': fdn_ir(1.2, 0.6, 7000, 0.01, seed=12)}
    sends = {'pad': {'hall': 0.12}, 'strings': {'hall': 0.15}, 'arp': {'hall': 0.18}, 'lead': {'hall': 0.18},
             'cel': {'hall': 0.3}, 'choir': {'hall': 0.25}, 'bell': {'hall': 0.45}, 'radio': {'room': 0.2},
             'bass': {'room': 0.03}}
    rrng = np.random.default_rng(55)
    busfx = {
        'pad': [lambda x, c: chorus(x, c, 2.5, 0.3, 0.4)],
        'arp': [lambda x, c: echo(x, c, spb * 0.75, 0.38, 5, 2500, True, 0.6)],
        'lead': [lambda x, c: chorus(x, c, 1.5, 0.5, 0.35), lambda x, c: echo(x, c, spb * 1.5, 0.3, 4, 2200, True, 0.5)],
        'radio': [lambda x, c: radio_fx(x, rrng, c, static=0.08, whistle=0.008)],
    }
    busgain = {'pad': 0.8, 'bass': 0.14, 'strings': 0.45, 'arp': 0.36, 'lead': 0.8, 'cel': 0.5, 'choir': 0.55,
               'bell': 0.5, 'radio': 0.45, 'noise': 1.0}
    masterfx = [lambda x, c: wow_flutter(x, c, 1.1, 0.4, 0.06, 6.1, 0.6, seed=4),
                lambda x, c: peaking(x, 4500, 3.0, 0.5, c),
                lambda x, c: tape_sat(x / (np.max(np.abs(x)) + 1e-9) * 0.9, 1.3),
                lambda x, c: F(x, 'lowpass', 13000, 2, c), lambda x, c: F(x, 'highpass', 28, 2, c)]
    out = mix.render(irs, sends, busfx, busgain, masterfx)
    return save('nb_mus_menu', out, True, -18.0)


def snapf(f, n):
    Ls = n / SR
    return max(1, round(f * Ls)) / Ls


def circ_tvlp(x, fc, q=0.7, poles=2):
    n = x.shape[-1]
    pad = min(n, 2 * SR)
    xx = np.concatenate([x[..., -pad:], x], axis=-1)
    ff = np.concatenate([fc[-pad:], fc])
    return tv_lowpass(xx, ff, q, poles, block=256)[..., pad:]


def loop_drone(n, rng, mi, voices=3, det_c=9.0, cut=300.0, cut_mod=150.0, q=0.9, sub=0.6):
    """periodic (seamless) detuned saw drone of exactly n samples"""
    t = np.arange(n) / SR
    st = np.zeros((2, n))
    for k in range(voices):
        f = snapf(float(hz(mi)) * 2 ** ((k - (voices - 1) / 2) * det_c / 1200), n)
        x = saw(f, n, rng.random())
        st += pan_st(x, (k / max(voices - 1, 1)) * 1.4 - 0.7)
    fc = cut + cut_mod * smooth_random(n, rng, 0.05, circular=True)
    st = circ_tvlp(st / voices, fc, q, 4)
    fs = snapf(float(hz(mi)) / 2, n)
    st += sub * np.sin(TAU * fs * t)[None, :] * 0.5
    return st


def piece_explore():
    rng = np.random.default_rng(2002)
    bar = 4.0
    nb = 36
    mix = Mix(nb * bar, loop=True, tail=26)
    n = mix.L
    t = np.arange(n) / SR
    # base drone D (periodic), slow breathing
    dr = loop_drone(n, rng, m('D2'), 3, 7, 300, 140, 1.2, 0.35)
    breath = 0.75 + 0.25 * smooth_random(n, rng, 0.04, circular=True)
    mix.add('drone', dr * breath, 0.0, gain=0.8)
    # tritone shadow drone (A1 + Eb2) fading in and out
    sh = loop_drone(n, rng, m('Eb2'), 2, 12, 400, 200, 2.0, 0.0) + loop_drone(n, rng, m('A1'), 2, 6, 300, 100, 1.0, 0.0)
    shenv = (0.5 + 0.5 * np.sin(TAU * snapf(1 / 72.0, n) * t - 1.0)) ** 3
    mix.add('drone', sh * shenv, 0.0, gain=0.35)
    # choir swells
    swells = [(1, ch('D3', 'A3', 'Eb4'), 'u'), (7, ch('Bb2', 'F3', 'A3'), 'o'), (12, ch('C3', 'G3', 'Db4'), 'u'),
              (18, ch('D3', 'F3', 'Ab3', 'C4'), 'o'), (24, ch('Eb3', 'Bb3', 'D4'), 'u'), (30, ch('D3', 'A3', 'E4'), 'u')]
    for b, c, v in swells:
        dur = rng.uniform(12, 16)
        mix.add('choir', choir(c, dur, rng, v, a=5.0, d=3.0, s=0.7, r=7.0, vpn=3, vib=14), b * bar, gain=0.6)
    # ANS-like microtonal clouds
    for b, pitches in [(0, [62, 63, 69]), (11, [65, 69, 74, 75]), (20, [62, 68, 69]), (28, [63, 70, 74])]:
        cl = ans_cloud(rng.uniform(26, 34), pitches, rng, count=18, spread=0.35, glide=0.4, a=8, r=8, octs=(0, 12, 12, 24))
        mix.add('ans', cl, b * bar + rng.uniform(0, 2), gain=0.5)
    # sparse detuned motif fragments (celesta / music box / bell)
    frags = [(4, ['A4', 'D5', 'E5', 'F5'], 1.9, 'cel'), (10, ['F5', 'E5', 'D5'], 2.6, 'box'),
             (16, ['G4', None, 'A4'], 2.2, 'bell'), (21, ['D5', 'C#5', None, 'Eb5'], 2.4, 'cel'),
             (27, ['A4', 'D5', 'E5', 'Eb5'], 2.0, 'box'), (33, ['F5', None, 'E5'], 3.0, 'cel')]
    for b, notes_, step, kind in frags:
        tt = b * bar + rng.uniform(0, 1.5)
        for nm in notes_:
            if nm is not None:
                mi = m(nm) + rng.uniform(-0.3, 0.3)
                if kind == 'cel':
                    sg = celesta(mi, 0.5)
                elif kind == 'box':
                    sg = music_box(mi, 0.5)
                else:
                    sg = fm_bell(mi - 12, 0.5, dec=4)
                mix.add('notes', sg, tt, pan=rng.uniform(-0.7, 0.7))
            tt += step * rng.uniform(0.85, 1.15)
    # metal groans and distant booms
    for b in (6, 17, 26):
        mix.add('metal', bowed_metal(rng.uniform(6, 9), rng, rng.uniform(110, 240), 0.5), b * bar, pan=rng.uniform(-0.8, 0.8))
    for b in (14, 31):
        mix.add('metal', F(boom(0.6, rng, 5, 34), 'lowpass', 300, 2), b * bar + 1.3, pan=rng.uniform(-0.5, 0.5))
    hiss = fft_noise(n, rng, 1500, 12000) * 0.002
    mix.add('noise', np.stack([hiss, np.roll(hiss, 12345)]), 0.0)
    irs = {'fog': fdn_ir(7.0, 1.8, 3500, 0.05, seed=21)}
    sends = {'drone': {'fog': 0.08}, 'choir': {'fog': 0.35}, 'ans': {'fog': 0.3}, 'notes': {'fog': 0.6}, 'metal': {'fog': 0.5}}
    busgain = {'drone': 0.45, 'choir': 0.5, 'ans': 0.55, 'notes': 0.65, 'metal': 0.5, 'noise': 1.0}
    masterfx = [lambda x, c: wow_flutter(x, c, 1.4, 0.25, 0.05, 5.7, 0.8, seed=6),
                lambda x, c: F(x, 'highpass', 25, 2, c)]
    out = mix.render(irs, sends, None, busgain, masterfx)
    return save('nb_mus_facility_explore', out, True, -24.0)


def piece_hunt():
    rng = np.random.default_rng(3003)
    bpm = 120.0
    spb = 60 / bpm
    bar = 4 * spb
    nb = 36
    six = spb / 4
    mix = Mix(nb * bar, loop=True, tail=16)

    def T(b, beat=0.0):
        return (b * 4 + beat) * spb

    patA = [0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 3, 0, 1, 0]
    patB = [0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 5, 3, 1, 0]
    acc = {0, 3, 6, 8, 11, 14}
    root = m('D2')
    for b in range(nb):
        pat = patA if b % 2 == 0 else patB
        sec = b // 8
        base_cut = [260, 330, 420, 520, 300][min(sec, 4)]
        for k in range(16):
            v = 1.0 if k in acc else 0.55
            v *= rng.uniform(0.92, 1.05)
            mi = root + pat[k]
            nn = analog_pluck(mi, six * 0.8, v, rng, cut=base_cut, env=1500, dec=0.06, q=2.2, r=0.05, drive=2.0,
                              adec=0.12)
            mix.add('ost', nn, T(b, k * 0.25))
            if k in acc:
                mix.add('ost', sub_note(mi, six * 1.5, 0.35 * v, a=0.003, r=0.08, h2=0.3), T(b, k * 0.25))
        # ticks (8ths) all the time
        for k in range(8):
            mix.add('tick', tick(3300 if k % 2 == 0 else 2500, 0.5 if k % 2 == 0 else 0.35),
                    T(b, k * 0.5) + rng.normal(0, 0.002), pan=-0.45 if k % 2 == 0 else 0.45)
        # heartbeat
        if 8 <= b < 32:
            mix.add('perc', kick(0.8, 90, 42, 0.03, 0.25, 0.05, 1.2, rng), T(b, 0))
            mix.add('perc', kick(0.55, 85, 40, 0.03, 0.22, 0.05, 1.2, rng), T(b, 0.5))
    # low string drone (D2 + A2), whole loop, re-triggered every 4 bars
    for b in range(0, nb, 4):
        mix.add('str', supersaw_pad(ch('D2', 'A2'), 4 * bar + 0.3, rng, a=1.5 if b == 0 else 0.8, r=1.5, detune=0.1,
                                    nv=5, cut_lo=200, cut_hi=700 + 60 * b, q=1.0, vib=8), T(b), gain=0.8)
    # dissonance layers
    for b in range(8, 16, 4):
        mix.add('str', supersaw_pad([m('Eb3')], 4 * bar + 0.3, rng, a=2.0, r=1.5, detune=0.1, nv=5, cut_lo=300,
                                    cut_hi=1500, q=1.2, vib=12), T(b), gain=0.5)
    mix.add('choir', choir(ch('D3', 'Eb3', 'A3'), 8 * bar, rng, 'u', a=4, r=3, vpn=3), T(8), gain=0.5)
    for i, nm in enumerate(['D3', 'Eb3', 'E3', 'F3']):
        mix.add('str', supersaw_pad([m(nm), m(nm) + 12], 2 * bar + 0.2, rng, a=0.6, r=0.8, detune=0.1, nv=5,
                                    cut_lo=400, cut_hi=2500, q=1.2, vib=14), T(16 + 2 * i), gain=0.55)
    mix.add('choir', choir(ch('D4', 'Ab4'), 8 * bar, rng, 'a', a=6, r=3, vpn=3), T(16), gain=0.45)
    # tremolo cluster high strings 24-32
    trem = supersaw_pad(ch('D5', 'Eb5', 'A5'), 8 * bar, rng, a=3.0, r=1.0, detune=0.08, nv=3, cut_lo=1200,
                        cut_hi=5000, q=0.8, vib=10)
    tt = np.arange(trem.shape[1]) / SR
    trem *= 0.55 + 0.45 * np.sin(TAU * (1 / six) * tt) ** 2
    mix.add('str', trem, T(24), gain=0.35)
    mix.add('str', supersaw_pad([m('Bb1'), m('Bb2')], 4 * bar, rng, a=2, r=1, detune=0.12, nv=5, cut_lo=200,
                                cut_hi=1800, q=1.4), T(24), gain=0.5)
    mix.add('str', supersaw_pad([m('A1'), m('A2')], 4 * bar, rng, a=1, r=1.5, detune=0.12, nv=5, cut_lo=200,
                                cut_hi=2200, q=1.4), T(28), gain=0.55)
    # motif on low brass
    frag = [('A2', 1), ('D3', 1), ('E3', 1), ('F3', 3), ('E3', 1), ('Eb3', 1)]
    for b0 in (12, 28):
        br = lead_phrase(seq_notes(frag, b0 * 4, spb, vel=0.9), rng, glide=0.04, detune=10, vib=8, a=0.12, r=0.5,
                         cut=300, cut_env=1400, cut_dec=0.8, q=1.0, sub=0.4, drive=2.0)
        mix.add('brass', br, 0.0, gain=0.8)
    # riser into bar 32, boom
    mix.add('fx', riser(2 * bar, rng, 300, 7000, 0.35), T(30))
    mix.add('fx', boom(0.8, rng, 4, 36), T(32))
    for b in (10, 22, 34):
        mix.add('fx', bowed_metal(4.0, rng, rng.uniform(300, 600), 0.35), T(b), pan=rng.uniform(-0.8, 0.8))
    irs = {'hall': fdn_ir(3.0, 1.2, 5000, 0.02, seed=31)}
    sends = {'ost': {'hall': 0.05}, 'tick': {'hall': 0.15}, 'str': {'hall': 0.15}, 'choir': {'hall': 0.25},
             'brass': {'hall': 0.15}, 'fx': {'hall': 0.3}, 'perc': {'hall': 0.05}}
    busgain = {'ost': 0.45, 'tick': 0.6, 'perc': 0.45, 'str': 0.55, 'choir': 0.55, 'brass': 0.9, 'fx': 0.5}
    busfx = {'ost': [lambda x, c: echo(x, c, spb * 0.75, 0.25, 3, 1500, True, 0.4)]}
    masterfx = [lambda x, c: wow_flutter(x, c, 0.4, 0.3, 0.04, 6.0, 0.2, seed=7),
                lambda x, c: tape_sat(x / (np.max(np.abs(x)) + 1e-9) * 0.9, 1.6),
                lambda x, c: F(x, 'highpass', 30, 2, c)]
    out = mix.render(irs, sends, busfx, busgain, masterfx)
    return save('nb_mus_hunt', out, True, -18.0)


CHASE_MEL = [('A4', 1), ('D5', 1), ('E5', 1), ('F5', 1), ('E5', 2), ('D5', 1), ('A4', 1),
             ('F5', 1), ('D5', 1), ('Bb4', 2), ('C5', 1), ('E5', 1), ('G5', 2),
             ('A4', 1), ('D5', 1), ('E5', 1), ('F5', 1), ('A5', 2), ('G5', 1), ('F5', 1),
             ('G5', 2), ('Bb5', 1), ('G5', 1), ('E5', 1), ('C#5', 1), ('A4', 2)]


def piece_chase():
    rng = np.random.default_rng(4004)
    bpm = 140.0
    spb = 60 / bpm
    bar = 4 * spb
    nb = 32
    six = spb / 4
    mix = Mix(nb * bar, loop=True, tail=12)

    def T(b, beat=0.0):
        return (b * 4 + beat) * spb

    roots = ch('D2', 'D2', 'Bb1', 'C2', 'D2', 'D2', 'Eb2', 'A1')
    stab_ch = [ch('D4', 'F4', 'A4'), ch('D4', 'F4', 'A4'), ch('D4', 'F4', 'Bb4'), ch('E4', 'G4', 'C5'),
               ch('D4', 'F4', 'A4'), ch('D4', 'F4', 'A4'), ch('Eb4', 'G4', 'Bb4'), ch('C#4', 'E4', 'A4')]
    choir_ch = [ch('D3', 'A3', 'D4', 'F4'), ch('D3', 'A3', 'D4', 'F4'), ch('Bb2', 'F3', 'Bb3', 'D4'),
                ch('C3', 'G3', 'C4', 'E4'), ch('D3', 'A3', 'D4', 'F4'), ch('D3', 'A3', 'D4', 'F4'),
                ch('Eb3', 'Bb3', 'Eb4', 'G4'), ch('A2', 'E3', 'A3', 'C#4')]
    bpat = [0, 0, 12, 0, 0, 12, 0, 0, 0, 0, 12, 0, 0, 12, 7, 12]
    for b in range(nb):
        r = roots[b % 8]
        brk = 16 <= b < 24
        # bass
        if not brk:
            for k in range(16):
                v = (1.0 if k % 4 == 0 else 0.8) * rng.uniform(0.92, 1.03)
                mix.add('bass', dist_bass(r + bpat[k], six * 0.85, v, rng), T(b, k * 0.25))
        else:
            mix.add('bass', dist_bass(r, bar * 0.98, 0.9, rng, cut=120, env=900, dec=1.2, drive=3), T(b))
        # drums
        if not brk:
            for k in (0, 4, 8, 12):
                mix.add('kick', kick(1.0, 160, 46, 0.04, 0.28, 0.3, 1.8, rng), T(b, k * 0.25))
            if b % 2 == 1:
                mix.add('kick', kick(0.8, 160, 46, 0.04, 0.25, 0.3, 1.8, rng), T(b, 3.5))
            for k in (4, 12):
                mix.add('snare', snare(0.9, rng), T(b, k * 0.25))
                mix.add('snare', metal_hit(rng.uniform(380, 420), rng, 0.25, 0.5, 3.0, 0.6), T(b, k * 0.25),
                        pan=rng.uniform(-0.3, 0.3))
            for k in range(16):
                if b % 8 == 7 and k >= 8:
                    continue
                v = 0.7 if k % 4 == 2 else 0.35
                mix.add('hat', hat(v, rng, 0.06 if k % 4 == 2 else 0.025), T(b, k * 0.25), pan=0.3)
            if b % 8 == 7:
                for j, k in enumerate(range(8, 16)):
                    mix.add('perc', tom([180, 170, 150, 140, 120, 110, 95, 85][j], 0.8, rng), T(b, k * 0.25),
                            pan=0.6 - 0.15 * j)
        else:
            mix.add('kick', kick(1.0, 120, 40, 0.06, 0.6, 0.2, 1.5, rng), T(b))
            for k in (6, 10, 14):
                mix.add('perc', tom([110, 95, 80][(k - 6) // 4], 0.6, rng), T(b, k * 0.25), pan=rng.uniform(-0.5, 0.5))
            for k in range(8):
                mix.add('hat', tick(2800, 0.4), T(b, k * 0.5), pan=-0.3)
            if b == 23:
                for k in range(16):
                    mix.add('snare', snare(0.3 + 0.6 * k / 15, rng, dec=0.08), T(b, k * 0.25))
        # stabs
        if 8 <= b < 16 or 24 <= b < 32:
            for k in (3, 6, 10):
                st = supersaw_pad(stab_ch[b % 8], six * 1.2, rng, a=0.003, d=0.12, s=0.25, r=0.15, detune=0.18,
                                  nv=5, cut_lo=500, cut_hi=6000, q=1.2, poles=2)
                mix.add('stab', st, T(b, k * 0.25))
        # big clangs
        if b in (0, 8, 24):
            mix.add('fx', metal_hit(95, rng, 2.0, 0.9, 2.5, 0.5), T(b))
            mix.add('fx', boom(0.7, rng, 2.5, 40), T(b))
    # choir in breakdown + under last section
    for b in range(16, 24):
        mix.add('choir', choir(choir_ch[b % 8], bar, rng, 'a', a=0.15, d=0.5, s=0.9, r=0.8, vpn=3), T(b), gain=0.8)
    for b in range(24, 32, 2):
        mix.add('choir', choir(choir_ch[b % 8], 2 * bar, rng, 'o', a=0.4, r=0.8, vpn=2), T(b), gain=0.4)
    mix.add('fx', riser(2 * bar, rng, 250, 9000, 0.5), T(22))
    # lead motif
    for b0, tr, vel in ((8, 0, 0.9), (24, 0, 1.0)):
        ld = lead_phrase(seq_notes(CHASE_MEL, b0 * 4, spb, tr, vel), rng, glide=0.03, detune=9, vib=22, vib_delay=0.2,
                         a=0.01, r=0.15, cut=1200, cut_env=4500, cut_dec=0.25, q=2.5, sub=0.3, drive=2.5,
                         wave='pulse')
        mix.add('lead', ld, 0.0)
    oct_ = lead_phrase(seq_notes(CHASE_MEL, 24 * 4, spb, 12, 0.6), rng, glide=0.03, detune=12, vib=20, a=0.01,
                       r=0.15, cut=1500, cut_env=3000, cut_dec=0.2, q=1.5, sub=0, drive=1.5)
    mix.add('lead', oct_, 0.0, gain=0.35)
    irs = {'hall': fdn_ir(2.2, 1.0, 6000, 0.015, seed=41), 'room': fdn_ir(0.8, 0.5, 8000, 0.005, seed=42)}
    sends = {'snare': {'room': 0.15, 'hall': 0.06}, 'kick': {'room': 0.04}, 'perc': {'room': 0.2},
             'stab': {'hall': 0.12}, 'choir': {'hall': 0.2}, 'lead': {'hall': 0.12}, 'fx': {'hall': 0.3},
             'hat': {'room': 0.08}}
    busgain = {'bass': 0.3, 'kick': 0.33, 'snare': 0.5, 'hat': 0.35, 'perc': 0.35, 'stab': 1.3, 'choir': 0.5,
               'lead': 0.75, 'fx': 0.4}
    busfx = {'lead': [lambda x, c: chorus(x, c, 1.5, 0.6, 0.3),
                      lambda x, c: echo(x, c, spb * 0.75, 0.25, 3, 3000, True, 0.35)],
             'stab': [lambda x, c: chorus(x, c, 2.0, 0.4, 0.4)]}
    masterfx = [lambda x, c: tape_sat(x / (np.max(np.abs(x)) + 1e-9) * 0.95, 1.8),
                lambda x, c: F(x, 'highpass', 38, 2, c), lambda x, c: peaking(x, 3500, 2.5, 0.6, c)]
    out = mix.render(irs, sends, busfx, busgain, masterfx)
    return save('nb_mus_chase', out, True, -16.0)


# --- street waltz (A minor, 3/4) --------------------------------------------
WCH = {
    'Am': ('A2', ['E3', 'A3', 'C4']), 'Am/G': ('G2', ['E3', 'A3', 'C4']), 'Dm': ('D2', ['F3', 'A3', 'D4']),
    'G7': ('G2', ['F3', 'B3', 'D4']), 'Cmaj7': ('C3', ['E3', 'G3', 'B3']), 'Fmaj7': ('F2', ['E3', 'A3', 'C4']),
    'Bm7b5': ('B2', ['D3', 'F3', 'A3']), 'E7': ('E2', ['D3', 'G#3', 'B3']), 'Em7': ('E2', ['D3', 'G3', 'B3']),
    'G': ('G2', ['D3', 'G3', 'B3']), 'Dm7': ('D2', ['C3', 'F3', 'A3']), 'E/G#': ('G#2', ['E3', 'B3', 'D4']),
    'Dm/F': ('F2', ['D3', 'A3', 'D4']), 'C': ('C3', ['E3', 'G3', 'C4']),
}
WALTZ_A_CH = ['Am', 'Am', 'Dm', 'Dm', 'G7', 'G7', 'Cmaj7', 'Cmaj7', 'Fmaj7', 'Fmaj7', 'Bm7b5', 'Bm7b5',
              'E7', 'E7', 'Am', 'Am']
WALTZ_B_CH = ['Fmaj7', 'G', 'Em7', 'Am', 'Dm7', 'G7', 'Cmaj7', 'E7', 'Fmaj7', 'E/G#', 'Am', 'Am/G',
              'Dm/F', 'E7', 'Am', 'Am']
WALTZ_A = [('E5', 2), ('D5', 1), ('C5', 2), ('B4', 1), ('A4', 2), ('D5', 1), ('F5', 3),
           ('F5', 2), ('E5', 1), ('D5', 2), ('B4', 1), ('G4', 2), ('C5', 1), ('E5', 3),
           ('E5', 2), ('D5', 1), ('C5', 2), ('A4', 1), ('D5', 2), ('F5', 1), ('A5', 3),
           ('G#5', 2), ('F5', 1), ('E5', 2), ('D5', 1), ('C5', 2), ('B4', 1), ('A4', 3)]
WALTZ_B = [('C5', 1), ('F5', 1), ('A5', 1), ('G5', 2), ('D5', 1), ('G5', 2), ('E5', 1), ('E5', 3),
           ('D5', 1), ('F5', 1), ('A5', 1), ('G5', 2), ('F5', 1), ('E5', 2), ('D5', 1), ('D5', 2), ('B4', 1),
           ('C5', 2), ('A4', 1), ('B4', 2), ('E5', 1), ('A5', 3), ('G5', 2), ('E5', 1),
           ('F5', 2), ('D5', 1), ('B4', 2), ('G#4', 1), ('A4', 3), (None, 3)]


def waltz_piano(mix, chords, bar0, spb, rng, vel=0.6, bus='piano'):
    for i, cn in enumerate(chords):
        bass, up = WCH[cn]
        t0 = (bar0 + i) * 3 * spb
        mix.add(bus, felt_piano(m(bass), spb * 1.6, vel * rng.uniform(0.9, 1.05), rng, bright=0.4),
                t0 + rng.normal(0, 0.006), pan=-0.15)
        for beat in (1, 2):
            v = vel * (0.55 if beat == 1 else 0.48) * rng.uniform(0.9, 1.05)
            for j, u in enumerate(up):
                mix.add(bus, felt_piano(m(u), spb * 0.8, v, rng, bright=0.35),
                        t0 + beat * spb + j * 0.004 + rng.normal(0, 0.005), pan=0.1 + 0.08 * j)


def piece_street():
    rng = np.random.default_rng(5005)
    bpm = 76.0
    spb = 60 / bpm
    bar = 3 * spb
    nb = 56
    mix = Mix(nb * bar, loop=True, tail=24)
    intro = ['Am', 'Am', 'Dm', 'E7']
    outro = ['Fmaj7', 'Dm', 'E7', 'E7']
    prog = intro + WALTZ_A_CH + WALTZ_B_CH + WALTZ_A_CH + outro
    waltz_piano(mix, prog, 0, spb, rng, 0.6)
    # melodies
    for (t, d, mi, v) in seq_notes(WALTZ_A, 4 * 3, spb):
        mix.add('cel', celesta(mi, 0.75, dur=d + 0.3), t, pan=0.1)
    for (t, d, mi, v) in seq_notes(WALTZ_B, 20 * 3, spb):
        mix.add('cel', celesta(mi, 0.75, dur=d + 0.3), t, pan=0.1)
        mix.add('cel', celesta(mi - 12, 0.25, dur=d + 0.3), t + 0.008, pan=-0.2)
    for (t, d, mi, v) in seq_notes(WALTZ_A, 36 * 3, spb):
        mix.add('box', music_box(mi + 12, 0.55), t, pan=-0.1)
        mix.add('cel', celesta(mi, 0.4, dur=d + 0.3), t + 0.01, pan=0.2)
    # choir pads in B and A'
    for i, cn in enumerate(prog):
        if 20 <= i < 52:
            bass, up = WCH[cn]
            g = 0.5 if i < 36 else 0.35
            mix.add('choir', choir([m(u) + 12 for u in up[1:]], bar + 0.1, rng, 'o', a=1.0, d=1.0, s=0.9, r=1.5,
                                   vpn=2, vib=18), i * bar, gain=g)
        if 36 <= i < 52:
            bass, up = WCH[cn]
            mix.add('str', supersaw_pad([m(u) for u in up] + [m(bass) + 12], bar + 0.15, rng, a=0.9, r=1.4,
                                        detune=0.08, nv=3, cut_lo=300, cut_hi=1600, q=0.7, vib=12), i * bar, gain=0.6)
    # distant low bell every 16 bars (like a far-away tram/clock)
    for b in (4, 20, 36):
        mix.add('bell', fm_bell(m('A2'), 0.35, dec=6, ratio=1.41, index=1.6), b * bar, pan=0.5)
    n = mix.L
    t = np.arange(n) / SR
    cr = crackle(n, rng, 7, 0.05, True)
    hiss = fft_noise(n, rng, 1500, 9000) * 0.003
    mix.add('noise', np.stack([cr + hiss, np.roll(cr, 7000) + np.roll(hiss, 999)]), 0.0)
    # "memory" filter: muffled in intro/outro, opening in the middle (periodic)
    tb = t / (bar)
    openness = np.clip((tb - 2.0) / 4.0, 0, 1) * np.clip((nb - 1.5 - tb) / 4.0, 0, 1)
    fc_mem = 900 * (6500 / 900) ** openness
    irs = {'fog': fdn_ir(5.5, 1.6, 4200, 0.04, seed=51)}
    sends = {'piano': {'fog': 0.18}, 'cel': {'fog': 0.35}, 'box': {'fog': 0.45}, 'choir': {'fog': 0.35},
             'str': {'fog': 0.25}, 'bell': {'fog': 0.6}}
    busgain = {'piano': 0.55, 'cel': 0.55, 'box': 0.4, 'choir': 0.5, 'str': 0.35, 'bell': 0.4, 'noise': 1.0}
    masterfx = [lambda x, c: wow_flutter(x, c, 2.2, 0.35, 0.09, 5.5, 1.0, seed=8),
                lambda x, c: circ_tvlp(x, fc_mem, 0.8, 2),
                lambda x, c: F(x, 'highpass', 60, 2, c),
                lambda x, c: tape_sat(x / (np.max(np.abs(x)) + 1e-9) * 0.9, 1.3)]
    out = mix.render(irs, sends, None, busgain, masterfx)
    return save('nb_mus_street', out, True, -22.0)


# --- radio one-shots ---------------------------------------------------------
def _env_pts(n, pts):
    tt = np.arange(n) / SR
    xs, ys = zip(*pts)
    return np.interp(tt, xs, ys)


def _static(n, rng, level=1.0):
    x = rng.standard_normal(n)
    x = F(x, 'bandpass', (300, 5500), 2)
    x *= 0.7 + 0.3 * smooth_random(n, rng, 2.0)
    x += crackle(n, rng, 14, 1.2, False)
    return x / (np.std(x) + 1e-9) * level


def _sweep_whistle(n, rng, pts, level):
    f = _env_pts(n, pts)
    return sine(f, n) * level


def _squelch(dur, rng, f0, f1, level):
    k = int(dur * SR)
    tt = np.arange(k) / SR
    fc = f0 * (f1 / f0) ** (tt / dur)
    y = tv_lowpass(rng.standard_normal(k), fc, 9.0, 2)
    y *= np.sin(np.pi * tt / dur) * (0.6 + 0.4 * np.sin(TAU * 11 * tt))
    return y / (np.std(y) + 1e-9) * level


def radio_master(name, x, target=-20.0):
    st = np.stack([x, x * 0.97])
    return save(name, st, False, target)


def piece_radio_01():
    rng = np.random.default_rng(6001)
    dur = 15.0
    n = int(dur * SR)
    # station music: music box motif + soft pad
    mus = Mix(dur, loop=False, tail=0.5)
    spb = 60 / 70.0
    mel = [('A4', 1), ('D5', 1), ('E5', 1), ('F5', 2), ('E5', .5), ('D5', .5), ('D5', 1), ('Bb4', 1), ('G4', 1),
           ('A4', 2), ('C#5', 1), ('D5', 3)]
    for (t, d, mi, v) in seq_notes(mel, 0, spb):
        mus.add('m', music_box(mi + 12, 0.8), 3.0 + t)
        mus.add('m', celesta(mi, 0.4), 3.0 + t)
    mus.add('m', supersaw_pad(ch('A3', 'D4', 'F4'), 4.5, rng, a=1, r=1.5, cut_hi=1500), 3.0, gain=0.4)
    mus.add('m', supersaw_pad(ch('Bb3', 'D4', 'G4'), 4.0, rng, a=0.5, r=2.0, cut_hi=1500), 7.5, gain=0.4)
    music = mus.render({}, {}, None, None, [lambda x, c: wow_flutter(x, c, 4.0, 0.7, 0.3, 7.0, 3.0, seed=9)])[:, :n]
    music = radio_fx(music, rng, False, drive=3.0, fade=0.6, static=0.0, whistle=0.0, crack=0.0)[0]
    music *= _env_pts(n, [(0, 0), (2.6, 0), (3.6, 1), (10.5, 1), (12.0, 0.1), (13.5, 0), (15, 0)])
    stat = _static(n, rng) * 0.25 * _env_pts(n, [(0, 0.0), (0.05, 1), (2.8, 1), (3.8, 0.3), (10.5, 0.35),
                                                  (12.5, 1), (14.0, 0.8), (15, 0)])
    wh = _sweep_whistle(n, rng, [(0, 3800), (1.2, 2100), (2.4, 600), (3.4, 120), (10.8, 150), (12.5, 1400),
                                 (14.5, 4200), (15, 4500)], 0.05)
    wh *= _env_pts(n, [(0, 0), (0.2, 1), (3.3, 0.3), (3.8, 0), (10.8, 0), (11.5, 0.8), (14.5, 0.6), (15, 0)])
    y = music * 0.9 + stat + wh
    k = int(0.5 * SR)
    y[int(0.6 * SR):int(0.6 * SR) + int(2.0 * SR)] += _squelch(2.0, rng, 2600, 500, 0.08)
    y[int(11.2 * SR):int(11.2 * SR) + int(1.6 * SR)] += _squelch(1.6, rng, 500, 3000, 0.08)
    # brief other "stations"
    for t0, mi in ((1.1, 'F4'), (1.9, 'C5')):
        kk = int(0.25 * SR)
        tt = np.arange(kk) / SR
        b = sum(np.sin(TAU * float(hz(m(mi) + iv)) * tt) for iv in (0, 3, 7)) * np.sin(np.pi * tt / 0.25)
        y[int(t0 * SR):int(t0 * SR) + kk] += F(b, 'bandpass', (400, 2500), 2) * 0.05
    y = F(y, 'highpass', 150, 2)
    return radio_master('nb_mus_radio_01', y, -20)


def piece_radio_02():
    rng = np.random.default_rng(6002)
    dur = 12.5
    n = int(dur * SR)
    y = _static(n, rng) * 0.2 * _env_pts(n, [(0, 0), (0.05, 1), (0.6, 0.45), (11.0, 0.5), (12.0, 0.9), (12.5, 0)])
    sig = np.zeros(n)

    def beep(t0, d, f, a=1.0):
        k = int(d * SR)
        tt = np.arange(k) / SR
        b = np.sin(TAU * f * tt) + 0.2 * np.sin(TAU * 3 * f * tt)
        b *= np.minimum(1, np.minimum(tt / 0.004, (d - tt) / 0.006))
        i0 = int(t0 * SR)
        sig[i0:i0 + k] += b * a

    # interval signal, twice
    iv = ['D5', 'A4', 'D5', 'F5', 'E5']
    for rep in range(2):
        for j, nm in enumerate(iv):
            beep(0.6 + rep * 1.9 + j * 0.32, 0.26, float(hz(m(nm))), 0.8)
    # numbers-station-like tone groups
    beep(4.6, 1.1, 1000, 0.7)
    tt0 = 6.1
    for cnt in (3, 1, 4, 1, 5):
        for k in range(cnt):
            beep(tt0, 0.11, 1000, 0.7)
            tt0 += 0.22
        tt0 += 0.45
    beep(tt0 + 0.2, 0.7, 750, 0.6)
    sig = sig * (0.75 + 0.25 * smooth_random(n, rng, 0.4))
    sig = wow_flutter(sig[None, :], False, 2.0, 0.5, 0.2, 6.0, 1.0, seed=10)[0]
    sig = F(sig, 'bandpass', (350, 3000), 2)
    sig = np.tanh(2.0 * sig) * 0.5
    wh = _sweep_whistle(n, rng, [(0, 2500), (0.6, 900), (11.5, 1100), (12.5, 3000)], 0.02)
    y = y + sig * 0.8 + wh
    y = F(y, 'highpass', 150, 2)
    return radio_master('nb_mus_radio_02', y, -20)


def piece_radio_03():
    rng = np.random.default_rng(6003)
    dur = 18.0
    n = int(dur * SR)
    spb = 60 / 76.0
    mus = Mix(dur, loop=False, tail=0.5)
    t0 = 1.8
    waltz_piano(mus, ['Am', 'Am', 'Dm', 'Dm', 'G7', 'G7', 'Cmaj7'], t0 / (3 * spb), spb, rng, 0.6, bus='m')
    for (t, d, mi, v) in seq_notes(WALTZ_A[:14], 0, spb):
        mus.add('m', celesta(mi, 0.8, dur=d + 0.3), t0 + t)
    music = mus.render({'r': fdn_ir(1.5, 0.8, 5000, 0.01, seed=61)}, {'m': {'r': 0.2}}, None, None,
                       [lambda x, c: wow_flutter(x, c, 6.0, 0.45, 0.4, 7.5, 4.0, seed=11)])[:, :n]
    music = radio_fx(music, rng, False, band=(300, 2800), drive=2.5, fade=0.7, static=0.0, whistle=0.0, crack=0.0)[0]
    # slow pitch sag at the end (radio losing power): resample tail
    music *= _env_pts(n, [(0, 0), (1.2, 0), (2.0, 1), (8.8, 1), (9.1, 0.15), (10.0, 0.2), (10.3, 1), (14.5, 0.9),
                          (16.5, 0), (18, 0)])
    stat = _static(n, rng) * 0.22 * _env_pts(n, [(0, 0), (0.05, 1), (1.8, 0.35), (8.8, 0.35), (9.0, 1), (10.2, 1),
                                                  (10.4, 0.35), (14.5, 0.4), (16.5, 1.0), (17.6, 0.6), (18, 0)])
    y = music + stat
    # interference: morse-like tones + heterodyne squeal
    k0 = int(9.0 * SR)
    pat = [0.08, 0.08, 0.24, 0.08, 0.24, 0.24, 0.08]
    tt = 0.0
    for d in pat:
        k = int(d * SR)
        a = np.arange(k) / SR
        i0 = k0 + int(tt * SR)
        y[i0:i0 + k] += np.sin(TAU * 720 * a) * 0.12 * np.minimum(1, np.minimum(a / 0.003, (d - a) / 0.003))
        tt += d + 0.08
    y += _sweep_whistle(n, rng, [(0, 3000), (1.6, 400), (9.0, 400), (9.2, 2800), (10.2, 900), (14.5, 900),
                                 (17.5, 5000), (18, 5000)], 0.04) * _env_pts(
        n, [(0, 0.8), (1.6, 0.2), (2.0, 0), (9.0, 0), (9.2, 1), (10.2, 0.6), (10.4, 0), (14.8, 0), (16.5, 0.7), (18, 0)])
    y = F(y, 'highpass', 150, 2)
    # small "switch off" click at the end
    i = int(17.85 * SR)
    y[i:] *= np.exp(-np.arange(n - i) / (0.01 * SR))
    y[i:i + 200] += np.hanning(200) * 0.15
    return radio_master('nb_mus_radio_03', y, -20)


# --- "to be continued" sting ----------------------------------------------------
def piece_tbc():
    rng = np.random.default_rng(7007)
    spb = 60 / 60.0
    mix = Mix(15.0, loop=False, tail=8)
    mel = [('A4', 1), ('D5', 1), ('E5', 1), ('F5', 1.5), ('E5', .5), ('D5', 1), ('Bb4', 1.2), ('A4', 1.8)]
    for (t, d, mi, v) in seq_notes(mel, 0, spb):
        mix.add('cel', celesta(mi + 12, 0.6), 0.3 + t, pan=0.15)
        mix.add('cel', celesta(mi, 0.35), 0.31 + t, pan=-0.15)
    ld = lead_phrase(seq_notes(mel, 0, spb, vel=0.8), rng, glide=0.08, vib=18, cut=800, cut_env=1500, q=1.2, sub=0.15)
    mix.add('lead', ld, 0.3)
    mix.add('pad', supersaw_pad(ch('A3', 'D4', 'F4'), 4.2, rng, a=1.5, r=2, cut_hi=1800), 0.0)
    mix.add('pad', supersaw_pad(ch('Bb3', 'D4', 'F4'), 2.2, rng, a=0.6, r=1.5, cut_hi=1800), 4.3)
    mix.add('pad', supersaw_pad(ch('Bb3', 'Eb4', 'G4'), 2.0, rng, a=0.5, r=1.5, cut_hi=2500), 6.3)
    mix.add('choir', choir(ch('Eb3', 'Bb3', 'Eb4', 'G4'), 2.0, rng, 'a', a=1.0, r=1.0, vpn=3), 6.3, gain=0.7)
    mix.add('bass', sub_note(m('D2'), 4.2, 0.8, 0.8, 1.0), 0.0)
    mix.add('bass', sub_note(m('Bb1'), 2.0, 0.8, 0.3, 0.8), 4.3)
    mix.add('bass', sub_note(m('Eb2'), 2.0, 0.9, 0.3, 0.8), 6.3)
    # final dark D minor
    tf = 8.4
    mix.add('bass', sub_note(m('D1'), 4.0, 1.0, 0.01, 4.0, h2=0.4), tf)
    mix.add('fx', boom(0.8, rng, 6, 36), tf)
    mix.add('choir', choir(ch('D3', 'A3', 'D4', 'F4'), 3.5, rng, 'a', a=0.3, d=1.5, s=0.7, r=4.0, vpn=3), tf, gain=0.9)
    mix.add('choir', choir(ch('D2', 'A2'), 3.5, rng, 'o', a=0.5, r=4.0, vpn=3), tf, gain=0.6)
    mix.add('pad', supersaw_pad(ch('A3', 'D4', 'F4'), 3.0, rng, a=0.4, r=4.0, cut_hi=2200), tf)
    mix.add('cel', celesta(m('D5'), 0.6, length=6), tf + 0.05)
    mix.add('cel', music_box(m('D6'), 0.4), tf + 0.1)
    mix.add('cel', fm_bell(m('D3'), 0.6, dec=6), tf, pan=-0.2)
    # far radio blip in the reverb tail
    blip = celesta(m('A5'), 0.3) * 0.3
    mix.add('cel', radio_fx(pan_st(blip), rng, False, static=0.05)[0], tf + 4.5, pan=0.5)
    irs = {'hall': fdn_ir(5.0, 1.5, 4500, 0.03, seed=71)}
    sends = {'cel': {'hall': 0.35}, 'lead': {'hall': 0.25}, 'pad': {'hall': 0.15}, 'choir': {'hall': 0.3},
             'fx': {'hall': 0.2}}
    busgain = {'cel': 0.5, 'lead': 0.45, 'pad': 0.7, 'choir': 0.55, 'bass': 0.14, 'fx': 0.45}
    out = mix.render(irs, sends, None, busgain,
                     [lambda x, c: wow_flutter(x, c, 1.0, 0.4, 0.05, 6.0, 0.4, seed=12)])
    out = out[:, :int(15.0 * SR)]
    return save('nb_mus_tbc', out, False, -18.0, fade_out=2.5)


def piece_stinger_discovery():
    rng = np.random.default_rng(8008)
    mix = Mix(3.7, loop=False, tail=3)
    t0 = 0.02
    mix.add('hit', F(boom(1.0, rng, 3.5, 48), 'highpass', 35, 2), t0, gain=0.6)
    mix.add('hit', metal_hit(85, rng, 1.6, 0.8, 2.5, 0.6), t0, pan=-0.2)
    mix.add('hit', metal_hit(760, rng, 0.7, 0.4, 2.0, 0.3), t0, pan=0.3)
    nb = int(3.6 * SR)
    bend = -90 * np.clip((np.arange(nb) / SR - 0.4) / 2.5, 0, 1) ** 1.5
    mix.add('choir', choir(ch('D4', 'Eb4', 'Ab4', 'A4'), 0.6, rng, 'a', a=0.02, d=0.5, s=0.55, r=2.4, vpn=3, vib=30,
                           bend=bend), t0, gain=1.0)
    mix.add('str', supersaw_pad(ch('D3', 'Eb3', 'A3', 'Bb3'), 0.5, rng, a=0.01, d=0.4, s=0.4, r=2.2, detune=0.2,
                                nv=5, cut_lo=400, cut_hi=7000, q=1.0), t0)
    for mi in ch('D2', 'D5', 'Eb5', 'Ab5'):
        mix.add('str', felt_piano(mi, 2.5, 1.0, rng, bright=1.0), t0)
    mix.add('ans', ans_cloud(2.2, [86, 87, 92], rng, count=12, spread=0.3, glide=0.6, a=0.3, r=1.2,
                             octs=(0, 0, 12), rate=0.8), t0 + 0.1, gain=0.5)
    irs = {'hall': fdn_ir(3.0, 1.3, 5000, 0.015, seed=81)}
    sends = {'hit': {'hall': 0.2}, 'choir': {'hall': 0.3}, 'str': {'hall': 0.25}, 'ans': {'hall': 0.4}}
    busgain = {'hit': 0.7, 'choir': 0.65, 'str': 0.5, 'ans': 0.45}
    out = mix.render(irs, sends, None, busgain)
    out = out[:, :int(3.7 * SR)]
    return save('nb_mus_stinger_discovery', out, False, -16.0, fade_out=0.8)


# ============================================================================
PIECES = {
    'menu': piece_menu, 'explore': piece_explore, 'hunt': piece_hunt, 'chase': piece_chase,
    'street': piece_street, 'radio1': piece_radio_01, 'radio2': piece_radio_02, 'radio3': piece_radio_03,
    'tbc': piece_tbc, 'stinger': piece_stinger_discovery,
}


def _run(key):
    return PIECES[key]()


if __name__ == '__main__':
    keys = sys.argv[1:] or list(PIECES)
    with ProcessPoolExecutor(max_workers=min(4, len(keys))) as ex:
        for r in ex.map(_run, keys):
            print(r)
