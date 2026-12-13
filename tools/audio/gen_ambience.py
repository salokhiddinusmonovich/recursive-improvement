#!/usr/bin/env python3
"""
gen_ambience.py - procedural ambience generator for "Recursive Improvement" (NightBuild).

Everything here is synthesized from scratch (numpy/scipy): coloured noise, modal and
formant synthesis, stick-slip friction creaks, Minnaert bubbles for drips, 50 Hz mains
hum and magnetic-ballast buzz, synthetic multiband convolution reverbs.

Loops are built *periodically* (FFT-domain noise and filtering, integer-cycle tones,
zero-mean frequency wander, wrap-around event placement, circular convolution reverb),
so the last sample flows into the first one with no crossfade and no click.

Usage:
    python3 tools/audio/gen_ambience.py            # build everything
    python3 tools/audio/gen_ambience.py nb_src_drip nb_os_train_far   # build some
    python3 tools/audio/gen_ambience.py --manifest # only re-measure + rewrite manifest

Outputs: WAV masters  -> /home/claude/audio_src/ambience/
         OGG (q5)     -> Assets/NightBuild/Audio/Ambience/
         spectrograms -> /home/claude/audio_src/amb_png/
All seeds are fixed (crc32 of the asset name) so the output is reproducible.
Original work, dedicated to the public domain (CC0) by the project.
"""
import os
import re
import sys
import zlib
import subprocess
from multiprocessing import Pool

import numpy as np
import soundfile as sf
from scipy import signal

np.seterr(over='ignore', divide='ignore', invalid='ignore', under='ignore')

SR = 48000
HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, '..', '..'))
OGG_DIR = os.path.join(REPO, 'Assets', 'NightBuild', 'Audio', 'Ambience')
WAV_DIR = '/home/claude/audio_src/ambience'
PNG_DIR = '/home/claude/audio_src/amb_png'
TAU = 2 * np.pi


# =====================================================================================
# basic helpers
# =====================================================================================
def R(name):
    return np.random.default_rng(zlib.crc32(name.encode()))


def N(sec):
    return int(round(sec * SR))


def fq(n):
    return np.fft.rfftfreq(n, 1 / SR)


def rms(x):
    return float(np.sqrt(np.mean(np.square(x)) + 1e-30))


def db(x):
    return 10 ** (x / 20)


def as2d(x):
    x = np.asarray(x, dtype=np.float64)
    return x[None, :] if x.ndim == 1 else x


# magnitude shapes (zero-phase, analytic butterworth-like)
def lpm(f, fc, o=2):
    return 1 / np.sqrt(1 + (f / fc) ** (2 * o))


def hpm(f, fc, o=2):
    return 1 / np.sqrt(1 + (fc / np.maximum(f, 1e-6)) ** (2 * o))


def bpm(f, lo, hi, o=2):
    return hpm(f, lo, o) * lpm(f, hi, o)


def pkm(f, f0, q, g):
    ff = np.maximum(f, 1e-6)
    return 1 + (g - 1) / (1 + (q * (ff / f0 - f0 / ff)) ** 2)


def tiltm(f, dbo, ref=1000.):
    return (np.maximum(f, 5.) / ref) ** (dbo / 6.0206)


def noise(rng, n, ch=1, mag=None):
    """Circular (periodic) coloured noise, unit RMS."""
    X = rng.standard_normal((ch, n // 2 + 1)) + 1j * rng.standard_normal((ch, n // 2 + 1))
    if mag is not None:
        X *= mag(fq(n))[None, :]
    X[:, 0] = 0
    x = np.fft.irfft(X, n, axis=-1)
    return x / rms(x)


def spec(x, mag):
    """Circular zero-phase filter (keeps loops periodic)."""
    x = as2d(x)
    n = x.shape[-1]
    return np.fft.irfft(np.fft.rfft(x, axis=-1) * mag(fq(n))[None, :], n, axis=-1)


def lfo(rng, n, rate, ch=1, slope=1.0):
    """Smooth periodic random modulator in [-1, 1], zero mean, band-limited to `rate` Hz."""
    k = max(1, int(rate * n / SR))
    X = np.zeros((ch, n // 2 + 1), complex)
    kk = np.arange(1, k + 1)
    X[:, 1:k + 1] = (rng.standard_normal((ch, k)) + 1j * rng.standard_normal((ch, k))) / kk ** (slope * 0.5)
    x = np.fft.irfft(X, n, axis=-1)
    x /= np.max(np.abs(x), axis=-1, keepdims=True) + 1e-12
    return x if ch > 1 else x[0]


def cycles(freq, n):
    """Phase in cycles; for loops: total number of cycles over n is an integer."""
    if np.isscalar(freq):
        dur = n / SR
        f = max(1, round(freq * dur)) / dur
        return f * np.arange(n) / SR
    c = np.cumsum(freq) / SR
    tot = c[-1]
    c = np.concatenate([[0.], c[:-1]])
    return c * (max(1, round(tot)) / tot)


def cycles_free(freq, n=None):
    if np.isscalar(freq):
        return freq * np.arange(n) / SR
    c = np.cumsum(freq) / SR
    return np.concatenate([[0.], c[:-1]])


def smooth_curve(rng, n, npts, lo=-1, hi=1):
    """Non-periodic smooth random curve (for one-shots)."""
    pts = rng.uniform(lo, hi, npts)
    return np.interp(np.linspace(0, npts - 1, n), np.arange(npts), pts)


def add_at(buf, ev, pos, wrap=True):
    ev = as2d(ev)
    n = buf.shape[-1]
    if ev.shape[0] == 1 and buf.shape[0] > 1:
        ev = np.repeat(ev, buf.shape[0], 0)
    pos = int(pos)
    m = ev.shape[-1]
    if not wrap:
        if pos >= n:
            return buf
        e = min(n, pos + m)
        buf[:, pos:e] += ev[:, :e - pos]
        return buf
    pos %= n
    done = 0
    while done < m:
        seg = min(n - pos, m - done)
        buf[:, pos:pos + seg] += ev[:, done:done + seg]
        done += seg
        pos = 0
    return buf


def pan(x, p, itd=True):
    """Equal-power pan with a small interaural delay (headphone friendly)."""
    x = np.asarray(x, dtype=np.float64).ravel()
    a = (np.clip(p, -1, 1) + 1) * np.pi / 4
    gl, gr = np.cos(a), np.sin(a)
    d = int(abs(p) * 0.00035 * SR) if itd else 0
    out = np.zeros((2, len(x) + d))
    if p >= 0:
        out[1, :len(x)] = x * gr
        out[0, d:] = x * gl
    else:
        out[0, :len(x)] = x * gl
        out[1, d:] = x * gr
    return out


def bf(x, kind, fc, order=2):
    """Causal butterworth (for one-shot transients)."""
    sos = signal.butter(order, fc, btype=kind, fs=SR, output='sos')
    return signal.sosfilt(sos, as2d(x), axis=-1)


def fade(x, fin=0.002, fout=0.05):
    x = as2d(x).copy()
    a, b = N(fin), N(fout)
    if a > 0:
        x[:, :a] *= np.linspace(0, 1, a) ** 2
    if b > 0:
        x[:, -b:] *= np.linspace(1, 0, b) ** 2
    return x


def bass_mono(x, fc=160.):
    if x.shape[0] != 2:
        return x
    M = (x[0] + x[1]) / 2
    S = (x[0] - x[1]) / 2
    S = spec(S, lambda f: hpm(f, fc, 2))[0]
    return np.stack([M + S, M - S])


def to_st(x):
    x = as2d(x)
    return np.repeat(x, 2, 0) if x.shape[0] == 1 else x


# =====================================================================================
# reverbs
# =====================================================================================
def make_ir(rng, dur, rt_lo, rt_hi, ch=2, predelay=0.008, onset=0.012, er=(), diffuse=1.0,
            lp=None, hp=None):
    n = N(dur)
    t = np.arange(n) / SR
    X = np.fft.rfft(rng.standard_normal((ch, n)), axis=-1)
    f = fq(n)
    centers = np.array([63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000.])
    lf = np.log2(np.maximum(f, 10) / 1000.)
    lc = np.log2(centers / 1000.)
    out = np.zeros((ch, n))
    for i, c in enumerate(lc):
        w = np.clip(1 - np.abs(lf - c), 0, 1)
        if i == 0:
            w[lf < c] = 1
        if i == len(lc) - 1:
            w[lf > c] = 1
        u = np.clip(np.log2(centers[i] / 250.) / np.log2(8000 / 250.), 0, 1)
        rt = rt_lo * (rt_hi / rt_lo) ** u
        out += np.fft.irfft(X * w, n, axis=-1) * np.exp(-6.9078 * t / rt)
    out *= (1 - np.exp(-t / onset))
    out /= np.sqrt(np.mean(np.sum(out ** 2, axis=-1)))
    out *= diffuse
    for (tm, g, p) in er:
        i = N(tm)
        if i >= n - 8:
            continue
        a = (np.clip(p, -1, 1) + 1) * np.pi / 4
        gains = [np.cos(a), np.sin(a)] if ch == 2 else [1.0]
        blip = np.array([0.25, 1.0, 0.25])
        for c in range(ch):
            out[c, i:i + 3] += g * gains[c] * blip * 1.4
    if lp:
        out = spec(out, lambda f: lpm(f, lp, 1))
    if hp:
        out = spec(out, lambda f: hpm(f, hp, 1))
    out /= np.sqrt(np.mean(np.sum(out ** 2, axis=-1)))
    out = np.concatenate([np.zeros((ch, N(predelay))), out], axis=-1)
    return out


def ir_small(rng, ch=2):
    return make_ir(rng, 1.0, 0.5, 0.28, ch, predelay=0.002, onset=0.004,
                   er=[(0.004, .5, -.6), (0.007, .45, .7), (0.011, .3, .1)])


def ir_concrete(rng, ch=2):
    return make_ir(rng, 3.0, 1.7, 0.8, ch, predelay=0.006, onset=0.01,
                   er=[(0.011, .45, -.5), (0.017, .4, .6), (0.026, .3, -.2), (0.037, .25, .4)])


def ir_corridor(rng, ch=2):
    er = [(0.006 + k * 0.0085, 0.5 * 0.83 ** k, 0.7 if k % 2 else -0.7) for k in range(1, 16)]
    er += [(0.09, .25, .1), (0.21, .18, -.1), (0.38, .12, .05)]  # far end returns
    return make_ir(rng, 4.0, 2.7, 1.2, ch, predelay=0.004, onset=0.02, er=er)


def ir_hall(rng, ch=2):
    return make_ir(rng, 7.0, 5.0, 2.4, ch, predelay=0.025, onset=0.05,
                   er=[(0.035, .4, -.5), (0.052, .35, .6), (0.081, .3, -.2), (0.11, .25, .4),
                       (0.16, .18, -.6)])


def ir_outdoor(rng, ch=2):
    # panel-block facades give discrete slaps; short weak diffuse field
    er = [(0.09, .55, -.6), (0.17, .45, .5), (0.26, .33, -.3), (0.41, .25, .7),
          (0.63, .17, -.5), (0.88, .1, .3)]
    return make_ir(rng, 3.5, 1.5, 0.6, ch, predelay=0.02, onset=0.08, er=er, diffuse=0.55, lp=6000)


def rev_circ(x, ir, wet=0.3, dry=1.0):
    x = as2d(x)
    ir = as2d(ir)
    n = x.shape[-1]
    if x.shape[0] == 1 and ir.shape[0] == 2:
        x = np.repeat(x, 2, 0)
    if ir.shape[0] == 1 and x.shape[0] == 2:
        ir = np.repeat(ir, 2, 0)
    assert ir.shape[-1] < n
    Y = np.fft.irfft(np.fft.rfft(x, axis=-1) * np.fft.rfft(ir, n, axis=-1), n, axis=-1)
    return dry * x + wet * Y


def rev_lin(x, ir, wet=0.3, dry=1.0):
    x = as2d(x)
    ir = as2d(ir)
    if x.shape[0] == 1 and ir.shape[0] == 2:
        x = np.repeat(x, 2, 0)
    if ir.shape[0] == 1 and x.shape[0] == 2:
        ir = np.repeat(ir, 2, 0)
    y = signal.fftconvolve(x, ir, axes=-1)
    xd = np.zeros_like(y)
    xd[:, :x.shape[-1]] = x
    return dry * xd + wet * y


# =====================================================================================
# sound atoms
# =====================================================================================
def modal(rng, dur, fs, decays, amps, attack=0.0004):
    n = N(dur)
    t = np.arange(n) / SR
    y = np.zeros(n)
    for f, d, a in zip(fs, decays, amps):
        if f < SR / 2.2:
            y += a * np.exp(-t / d) * np.sin(TAU * f * t + rng.uniform(0, TAU))
    return y * (1 - np.exp(-t / attack))


def click(rng, dur=0.004, lo=1000, hi=9000):
    n = N(dur) + 32
    x = rng.standard_normal(n) * np.exp(-np.arange(n) / (dur * SR / 5))
    return bf(x, 'bandpass', [lo, min(hi, 23000)], 2)[0]


def resbank(x, fs, bws, gains):
    x = np.asarray(x, dtype=np.float64)
    y = np.zeros_like(x)
    for f, bw, g in zip(fs, bws, gains):
        if f >= SR / 2.1:
            continue
        r = np.exp(-np.pi * bw / SR)
        w = TAU * f / SR
        y += g * signal.lfilter([1 - r], [1, -2 * r * np.cos(w), r * r], x)
    return y


def bubble(rng, f0, tau=None, rise=None, amp=1.0):
    tau = tau or rng.uniform(0.008, 0.022)
    rise = rise or rng.uniform(0.3, 0.9)
    dur = tau * 7
    n = N(dur)
    t = np.arange(n) / SR
    f = f0 * (1 + rise * t / dur)
    y = np.sin(TAU * cycles_free(f)) * np.exp(-t / tau)
    y *= 1 - np.exp(-t / 0.0006)
    imp = click(rng, 0.0015, 1500, 9000)
    out = np.zeros(max(n, len(imp)))
    out[:n] += y
    out[:len(imp)] += 0.25 * imp / (np.max(np.abs(imp)) + 1e-9)
    return amp * out


def drip(rng, amp=1.0, fmin=900, fmax=2600):
    f0 = rng.uniform(fmin, fmax)
    b = bubble(rng, f0, amp=1.0)
    # small splash: short filtered noise
    sp = click(rng, 0.006, 2500, 12000)
    sp = sp / (np.max(np.abs(sp)) + 1e-9) * rng.uniform(0.1, 0.35)
    out = np.zeros(max(len(b), len(sp)))
    out[:len(b)] += b
    out[:len(sp)] += sp
    return amp * out


def creak(rng, dur, r0, r1, modes, bws, gains, jitter=0.35, amp_shape=0.7, noisy=0.0):
    """Stick-slip friction: an irregular impulse train exciting a modal resonator bank."""
    n = N(dur)
    exc = np.zeros(n)
    wob = smooth_curve(rng, 4096, 7)
    t = 0.0
    while t < dur:
        u = t / dur
        rate = r0 * (r1 / r0) ** u * np.exp(0.5 * wob[int(u * 4095)])
        i = int(t * SR)
        a = np.sin(np.pi * u) ** amp_shape * (0.55 + 0.45 * rng.random())
        exc[i] += a
        t += max(0.0015, (1 / rate) * (1 + jitter * 0.5 * rng.standard_normal()))
    if noisy:
        exc += noisy * rng.standard_normal(n) * np.sin(np.pi * np.arange(n) / n) ** 2 * 0.02
    y = resbank(exc, modes, bws, gains)
    return fade(y, 0.005, 0.1)[0]


def bark(rng, big=True):
    dur = rng.uniform(0.15, 0.24) if big else rng.uniform(0.09, 0.15)
    n = N(dur + 0.06)
    t = np.arange(n) / SR
    u = np.clip(t / dur, 0, 1)
    f0p = rng.uniform(330, 470) if big else rng.uniform(620, 850)
    f0 = f0p * (0.72 + 0.28 * (1 - np.exp(-u * 14))) * (1 - 0.33 * u ** 1.4)
    f0 *= 1 + 0.035 * smooth_curve(rng, n, 9)
    ph = cycles_free(f0)
    K = int(7500 / f0p)
    src = np.zeros(n)
    for k in range(1, K + 1):
        src += np.sin(TAU * k * ph + 0.3 * k) / k ** 0.9
    src *= 1 + rng.uniform(0.2, 0.5) * np.sin(TAU * ph * 0.5)  # growl / period doubling
    env = (1 - np.exp(-t / 0.007)) * np.exp(-np.maximum(t - dur * 0.35, 0) / (dur * 0.25))
    asp = rng.standard_normal(n) * 0.8 * env * np.exp(-t / (dur * 0.3))
    s = src / (rms(src) + 1e-9) * env + asp
    if big:
        F = [(rng.uniform(550, 700), 110), (rng.uniform(1300, 1600), 160), (rng.uniform(2400, 2800), 260),
             (3500, 400)]
    else:
        F = [(rng.uniform(800, 1000), 150), (rng.uniform(1800, 2100), 200), (rng.uniform(2900, 3300), 300),
             (4200, 500)]
    y = resbank(s, [a for a, b in F], [b for a, b in F], [1.0, 0.7, 0.45, 0.25])
    y = bf(y, 'highpass', 150, 2)[0]
    return fade(y, 0.001, 0.02)[0]


def dog_episode(rng, big=True, count=None):
    count = count or int(rng.integers(2, 5))
    parts = []
    t = 0.0
    for i in range(count):
        b = bark(rng, big) * rng.uniform(0.6, 1.0) * (0.8 if i == count - 1 and count > 2 else 1)
        parts.append((t, b))
        t += rng.uniform(0.38, 0.85) if i != 1 else rng.uniform(0.55, 1.3)
    n = N(t + 0.5)
    out = np.zeros(n)
    for tt, b in parts:
        i = N(tt)
        out[i:i + len(b)] += b[:n - i]
    return out


def distant(x, lp_hz, ir, wet=0.8, dry=0.35, hp_hz=None):
    """Distance: air absorption (lowpass), lots of reverb, little direct sound."""
    y = bf(x, 'lowpass', lp_hz, 2)
    if hp_hz:
        y = bf(y, 'highpass', hp_hz, 2)
    return rev_lin(y, ir, wet=wet, dry=dry)


def tube_buzz(rng, n, cyc50, phase=0.0, bright=1.0, hiss=0.12):
    """Magnetic ballast fluorescent tube: 100 Hz magnetostriction buzz + 100 Hz-modulated discharge hiss."""
    s = np.sin(TAU * cyc50 + phase)
    b = np.tanh(rng.uniform(4, 9) * (s * s - 0.5))
    b -= b.mean()
    p1 = (rng.uniform(250, 600), rng.uniform(2, 5), rng.uniform(2, 4))
    p2 = (rng.uniform(900, 2000), rng.uniform(3, 6), rng.uniform(2, 4))
    p3 = (rng.uniform(2500, 5000), rng.uniform(2, 5), rng.uniform(1.5, 3))
    b = spec(b, lambda f: lpm(f, 5000 * bright, 2) * hpm(f, 90, 2) * pkm(f, *p1) * pkm(f, *p2) * pkm(f, *p3))[0]
    b /= rms(b)
    h = noise(rng, n, 1, lambda f: bpm(f, 2500, 12000))[0] * (0.4 + 0.6 * s * s)
    return b + hiss * h


def fan_layer(rng, n, rpm, blades, loop=True, harm=(1, .45, .2), wander=0.004, rate=0.15):
    f = rpm / 60 * blades
    dev = lfo(rng, n, rate) * f * wander
    c = cycles(f + dev, n) if loop else cycles_free(f + dev)
    y = np.zeros(n)
    for k, a in enumerate(harm, 1):
        y += a * np.sin(TAU * k * c + rng.uniform(0, TAU))
    y *= 1 + 0.15 * lfo(rng, n, 0.6)
    return y


def gust_env(rng, n, slow=0.035, fast=0.15, lo=0.2, hi=1.0, power=1.6):
    g = 0.65 * lfo(rng, n, slow) + 0.35 * lfo(rng, n, fast)
    g = (g - g.min()) / (g.max() - g.min())
    return lo + (hi - lo) * g ** power


def aeolian(rng, n, g, base, thresh=0.55, depth=0.06):
    """Wire singing: narrow tone whose pitch follows wind speed, gated by gust strength."""
    f = base * (1 + depth * (g - g.mean()) / (g.std() + 1e-9))
    c = cycles(f, n)
    am = np.clip(g - thresh, 0, None) ** 1.5
    am *= 1 + 0.5 * lfo(rng, n, 6.0)
    return np.sin(TAU * c) * am + 0.4 * np.sin(TAU * 2 * c + 1) * am ** 1.5


def leaves(rng, n, g, ch=2):
    """Tree rustle: high band noise, gust-driven, with leaf-flutter grain."""
    x = noise(rng, n, ch, lambda f: bpm(f, 700, 9000, 2) * tiltm(f, -2.5))
    grain = noise(rng, n, ch, lambda f: lpm(f, 25, 2))
    grain = np.clip(1 + 0.9 * grain, 0.05, None)
    return x * grain * g[None, :] ** 1.7


def engine_pass(rng, dur, f_eng=55, lp=700, truck=True):
    """Far car/truck passing (one event, mono, non-periodic)."""
    n = N(dur)
    t = np.arange(n) / SR
    env = np.sin(np.pi * t / dur) ** 2.5
    fe = f_eng * (1 + 0.04 * smooth_curve(rng, n, 5)) * (1 + 0.012 * np.cos(np.pi * t / dur))
    c = cycles_free(fe)
    tone = sum(np.sin(TAU * k * c + k) / k for k in range(1, 9))
    nz = bf(rng.standard_normal(n), 'bandpass', [50, 900], 2)[0]
    hiss = bf(rng.standard_normal(n), 'bandpass', [800, 3500], 2)[0] * 0.6  # wet asphalt tyres
    y = (0.6 * tone / rms(tone) + nz / rms(nz) + hiss / rms(hiss) * 0.5) * env
    return bf(y, 'lowpass', lp, 2)[0]


def thump(rng, f=45, dec=0.3, click_amt=0.2):
    y = modal(rng, dec * 6, [f, f * 1.9, f * 3.1], [dec, dec * 0.6, dec * 0.3], [1, .5, .2], attack=0.003)
    c = click(rng, 0.01, 80, 900)
    y[:len(c)] += click_amt * c / (np.max(np.abs(c)) + 1e-9)
    return y


def metal_tick(rng, base=None, dec=None):
    base = base or rng.uniform(600, 1500)
    dec = dec or rng.uniform(0.04, 0.12)
    ms = [1, 2.76, 5.40, 8.93]
    y = modal(rng, dec * 6, [base * m for m in ms], [dec, dec * .6, dec * .4, dec * .25], [1, .6, .35, .2])
    tock = modal(rng, 0.1, [rng.uniform(150, 260)], [0.015], [1])
    m = min(len(y), len(tock))
    y[:m] += 0.5 * tock[:m]
    return y


# =====================================================================================
# loudness
# =====================================================================================
_K1 = ([1.53512485958697, -2.69169618940638, 1.19839281085285], [1, -1.69065929318241, 0.73248077421585])
_K2 = ([1.0, -2.0, 1.0], [1, -1.99004745483398, 0.99007225036621])


def lufs(x, loop=False):
    x = as2d(x)
    if loop:
        x = np.concatenate([x, x], axis=-1)
    y = signal.lfilter(*_K1, x, axis=-1)
    y = signal.lfilter(*_K2, y, axis=-1)
    if loop:
        y = y[:, y.shape[-1] // 2:]
    blk, hop = N(0.4), N(0.1)
    if y.shape[-1] < blk:
        y = np.pad(y, ((0, 0), (0, blk - y.shape[-1])))
    nb = 1 + (y.shape[-1] - blk) // hop
    cs = np.cumsum(np.pad(y ** 2, ((0, 0), (1, 0))), axis=-1)
    st = np.arange(nb) * hop
    z = ((cs[:, st + blk] - cs[:, st]) / blk).sum(0)
    l = -0.691 + 10 * np.log10(z + 1e-30)
    g = z[l > -70]
    if len(g) == 0:
        return -99.0
    rel = -0.691 + 10 * np.log10(g.mean()) - 10
    g2 = z[(l > -70) & (l > rel)]
    return float(-0.691 + 10 * np.log10(g2.mean()))


# =====================================================================================
# BEDS (stereo, periodic)
# =====================================================================================
def a_room_silence(name):
    rng = R(name)
    n = N(72)
    air = noise(rng, n, 2, lambda f: bpm(f, 18, 7000, 1) * tiltm(f, -4.5, 100))
    air *= 1 + 0.12 * lfo(rng, n, 0.04, 2)
    rumble = noise(rng, n, 2, lambda f: bpm(f, 20, 90, 2)) * 0.5 * (1 + 0.3 * lfo(rng, n, 0.02))
    c = cycles(50.0, n)
    h = (np.sin(TAU * 2 * c) + 0.4 * np.sin(TAU * c + .3) + 0.2 * np.sin(TAU * 3 * c + 1)) * 0.035
    ev = np.zeros((2, n))
    for _ in range(6):
        b = rng.uniform(1100, 3200)
        tick = modal(rng, 0.2, [b, b * 2.3, b * 3.9], [0.025, 0.014, 0.008], [1, .5, .3]) * rng.uniform(0.4, 1.0)
        add_at(ev, pan(tick, rng.uniform(-.9, .9)), rng.integers(n))
    th = thump(rng, 38, 0.35, 0.3) * 1.5
    add_at(ev, pan(bf(th, 'lowpass', 300)[0], rng.uniform(-.5, .5)), rng.integers(n))
    ev = rev_circ(ev, ir_concrete(rng), wet=0.8, dry=0.35)
    x = air + rumble + h[None] + 3.0 * ev
    return bass_mono(x, 150)


def a_lab_basement(name):
    rng = R(name)
    n = N(80)
    ir = ir_concrete(rng)
    vent = noise(rng, n, 2, lambda f: bpm(f, 50, 3500, 2) * tiltm(f, -3, 200) * pkm(f, 115, 4, 3)
                 * pkm(f, 232, 5, 2) * pkm(f, 690, 3, 1.5))
    vent *= 1 + 0.15 * lfo(rng, n, 0.08)
    c = cycles(50.0 + 0.04 * lfo(rng, n, 0.05), n)
    hum = (0.3 * np.sin(TAU * c) + np.sin(TAU * 2 * c + .4) + 0.25 * np.sin(TAU * 3 * c + 1.1)
           + 0.4 * np.sin(TAU * 4 * c + 2) + 0.15 * np.sin(TAU * 6 * c) + 0.07 * np.sin(TAU * 8 * c + 3))
    hum *= 1 + 0.08 * lfo(rng, n, 0.1)
    hum = rev_circ(hum, ir, wet=0.5, dry=0.6) * 0.5
    ticks = np.zeros((2, n))
    t = rng.uniform(0, 4)
    while t < 80:
        tk = metal_tick(rng) * rng.uniform(0.3, 1.0)
        add_at(ticks, pan(tk, rng.uniform(-.8, .8)), N(t))
        if rng.random() < 0.35:
            add_at(ticks, pan(metal_tick(rng) * 0.5, rng.uniform(-.8, .8)), N(t + rng.uniform(0.1, 0.4)))
        t += rng.uniform(5, 14)
    ticks = rev_circ(ticks, ir, wet=0.55, dry=0.5)
    drips = np.zeros((1, n))
    t = 0.7
    while t < 80:
        add_at(drips, drip(rng, rng.uniform(0.6, 1.0), 1100, 2100), N(t))
        if rng.random() < 0.15:
            add_at(drips, drip(rng, 0.4, 1100, 2100), N(t + rng.uniform(0.08, 0.25)))
        t += 2.7 + rng.uniform(-0.45, 0.45) + (rng.uniform(1, 3) if rng.random() < 0.1 else 0)
    drips = spec(drips, lambda f: lpm(f, 2800, 2))
    drips = rev_circ(pan(drips[0], -0.55, False)[:, :n], ir, wet=0.9, dry=0.25)
    x = vent + hum[None] if hum.ndim == 1 else vent + hum
    x = x + 4.0 * ticks + 3.5 * drips
    return bass_mono(x, 150)


def a_corridor(name):
    rng = R(name)
    n = N(80)
    ir = ir_corridor(rng)
    c50 = cycles(50.0 + 0.03 * lfo(rng, n, 0.05), n)
    tubes = np.zeros((2, n))
    pans = [-0.55, 0.1, 0.6, -0.15]
    dists = [1.0, 0.6, 0.35, 0.2]
    for i, (p, d) in enumerate(zip(pans, dists)):
        b = tube_buzz(rng, n, c50, phase=[0, TAU / 3, 2 * TAU / 3, 0][i], bright=0.5 + 0.5 * d)
        if i == 1:  # this tube is failing: brief dropouts + ticks
            env = np.ones(n)
            for _ in range(4):
                p0 = int(rng.integers(n))
                L = N(rng.uniform(0.04, 0.25))
                seg = np.ones(L) * rng.uniform(0.0, 0.3)
                for j in range(int(rng.integers(1, 4))):
                    a = int(rng.integers(0, L))
                    seg[a:a + N(0.02)] = 1.4
                idx = (np.arange(L) + p0) % n
                env[idx] = seg
            env = spec(env, lambda f: lpm(f, 300, 1))[0]
            b = b * env
        tubes += pan(b * d, p, False)[:, :n]
    tubes = rev_circ(tubes, ir, wet=0.6, dry=0.7)
    vent = noise(rng, n, 2, lambda f: bpm(f, 70, 6000, 2) * tiltm(f, -3, 300) * pkm(f, 160, 3, 2))
    vent *= 1 + 0.18 * lfo(rng, n, 0.06, 2)
    cr = np.zeros((2, n))
    for k in range(3):
        b = rng.uniform(220, 420)
        y = creak(rng, rng.uniform(0.8, 2.2), rng.uniform(12, 25), rng.uniform(25, 70),
                  [b, b * 2.3, b * 3.7, b * 6.1], [8, 14, 25, 40], [1, .6, .4, .2])
        y = y / (np.max(np.abs(y)) + 1e-9) * rng.uniform(0.5, 1.0)
        add_at(cr, pan(y, rng.uniform(-.8, .8)), N(rng.uniform(k * 26, k * 26 + 20)))
    cr = rev_circ(cr, ir, wet=0.9, dry=0.3)
    mach = np.zeros((1, n))
    per = 80 / 61
    for k in range(61):
        add_at(mach, thump(rng, rng.uniform(42, 48), 0.25) * (1 if k % 2 == 0 else 0.6), N(k * per + 0.02 * rng.standard_normal()))
    mach = spec(mach, lambda f: lpm(f, 180, 3)) * (0.5 + 0.5 * np.clip(lfo(rng, n, 0.02), -0.6, 1))
    mach = rev_circ(mach, ir_hall(rng), wet=0.9, dry=0.2)
    x = 1.4 * tubes + 0.7 * vent + 9.0 * cr + 1.2 * mach
    return bass_mono(x, 150)


def a_assembly_hall(name):
    rng = R(name)
    n = N(90)
    ir = ir_hall(rng)
    air = noise(rng, n, 2, lambda f: bpm(f, 20, 2500, 1) * tiltm(f, -3.5, 100))
    air = rev_circ(air * (1 + 0.1 * lfo(rng, n, 0.03)), ir, wet=0.7, dry=0.5)
    g = gust_env(rng, n, 0.03, 0.12, 0.15, 1.0, 1.8)
    boom = noise(rng, n, 1, lambda f: bpm(f, 60, 380, 2))[0] * g ** 1.5
    draft = noise(rng, n, 1, lambda f: pkm(f, 620, 14, 12) * pkm(f, 935, 16, 9) * bpm(f, 300, 1800, 2))[0]
    draft *= np.clip(g - 0.35, 0, None) ** 2 * 2.5
    rat = np.zeros((1, n))
    dens = np.clip(g - 0.6, 0, None) * 30
    pr = dens / SR
    hits = np.nonzero(rng.random(n) < pr)[0]
    for h in hits:
        y = modal(rng, 0.06, [rng.uniform(170, 200), rng.uniform(400, 450), rng.uniform(1100, 1250)],
                  [0.02, 0.012, 0.006], [1, .7, .4]) * rng.uniform(0.3, 1)
        add_at(rat, y, h)
    win = boom + draft + 0.6 * rat[0]
    win = spec(win, lambda f: lpm(f, 2500, 2))
    winst = 0.8 * pan(win[0], 0.65, False)[:, :n] + 0.5 * pan(np.roll(win[0], N(2.1)), -0.7, False)[:, :n]
    winst = rev_circ(winst, ir, wet=0.85, dry=0.3)
    cr = np.zeros((2, n))
    for k in range(4):
        if rng.random() < 0.5:
            b = rng.uniform(140, 260)  # wooden floor / seats
            y = creak(rng, rng.uniform(0.5, 1.4), 18, 45, [b, b * 1.8, b * 2.9, b * 4.4], [12, 20, 35, 60],
                      [1, .6, .4, .25])
        else:
            b = rng.uniform(70, 130)  # roof truss groan
            y = creak(rng, rng.uniform(1.5, 3.0), 10, 30, [b, b * 2.1, b * 3.3, b * 5.2], [4, 7, 12, 20],
                      [1, .7, .4, .2])
        y = y / (np.max(np.abs(y)) + 1e-9) * rng.uniform(0.5, 1.0)
        add_at(cr, pan(y, rng.uniform(-.9, .9)), N(k * 22 + rng.uniform(2, 18)))
    cr = rev_circ(cr, ir, wet=1.0, dry=0.25)
    x = air + 1.1 * winst + 1.4 * cr
    return bass_mono(x, 140)


def a_server_hall(name):
    rng = R(name)
    n = N(75)
    ir = make_ir(rng, 2.0, 0.9, 0.5, predelay=0.005, er=[(0.009, .4, -.5), (0.014, .35, .6)])
    wash = noise(rng, n, 2, lambda f: bpm(f, 150, 9000, 2) * tiltm(f, -2.5, 1000) * pkm(f, 1800, 1.5, 1.6))
    wash *= 1 + 0.06 * lfo(rng, n, 0.2, 2)
    ac = noise(rng, n, 2, lambda f: bpm(f, 35, 320, 2)) * 0.9 * (1 + 0.1 * lfo(rng, n, 0.05))
    fans = np.zeros((2, n))
    for i in range(7):
        y = fan_layer(rng, n, rng.uniform(2700, 3300), 7)
        y += 0.15 * fan_layer(rng, n, rng.uniform(2700, 3300) * 4, 1, harm=(1,))  # motor whine
        fans += pan(y, -0.9 + 1.8 * i / 6, False)[:, :n]
    fans = fans / rms(fans) * 0.25
    c = cycles(50.0 + 0.03 * lfo(rng, n, 0.05), n)
    hum = (np.sin(TAU * 2 * c) + .35 * np.sin(TAU * c) + .3 * np.sin(TAU * 4 * c + 1) + .2 * np.sin(TAU * 6 * c + 2)
           + 0.1 * np.sin(TAU * 3 * c))
    hum = hum * 0.35
    rel = np.zeros((2, n))
    t = rng.uniform(0, 3)
    while t < 75:
        p = rng.uniform(-.9, .9)
        for j in range(int(rng.integers(1, 5))):
            y = modal(rng, 0.05, [rng.uniform(2900, 3400), rng.uniform(5400, 6000), rng.uniform(7800, 8600), 650],
                      [0.006, 0.004, 0.003, 0.01], [1, .6, .4, .5]) * rng.uniform(0.3, 0.9)
            add_at(rel, pan(y, p), N(t + j * rng.uniform(0.03, 0.2)))
        t += rng.uniform(3, 8)
    hdd = np.zeros((2, n))
    t = rng.uniform(1, 5)
    while t < 75:
        p = rng.uniform(-.8, .8)
        bl = rng.uniform(0.3, 1.5)
        tt = 0.0
        while tt < bl:
            y = click(rng, rng.uniform(0.002, 0.004), 1800, 6000)
            y = y / (np.max(np.abs(y)) + 1e-9) * rng.uniform(0.2, 0.7)
            add_at(hdd, pan(y, p), N(t + tt))
            tt += rng.uniform(0.012, 0.06)
        t += rng.uniform(4, 10)
    ev = rev_circ(rel * 0.5 + hdd * 0.6, ir, wet=0.4, dry=1.0)
    x = wash + ac + fans + hum[None] + ev
    x = rev_circ(x, ir, wet=0.25, dry=1.0)
    return bass_mono(x, 150)


def a_cctv_post(name):
    rng = R(name)
    n = N(70)
    ir = ir_small(rng)
    fan = noise(rng, n, 2, lambda f: bpm(f, 120, 5000, 2) * tiltm(f, -3, 500))
    fan = fan * 0.6 + 0.12 * fan_layer(rng, n, 1650, 7)[None]
    c = cycles(50.0 + 0.03 * lfo(rng, n, 0.05), n)
    hum = (np.sin(TAU * 2 * c) + 0.4 * np.sin(TAU * c) + 0.2 * np.sin(TAU * 3 * c + 1)) * 0.25
    # CRT vertical deflection buzz (50 Hz field, sharp edges)
    sv = np.sin(TAU * c + 0.7)
    vbuzz = spec(np.tanh(5 * sv), lambda f: bpm(f, 150, 1500, 2))[0]
    vbuzz = vbuzz / rms(vbuzz) * 0.18
    # 15 625 Hz line whine: two monitors, one free-running slightly off -> slow beating
    w1 = np.sin(TAU * cycles(15625.0 + 0.6 * lfo(rng, n, 0.2), n))
    w2 = np.sin(TAU * cycles(15631.0 + 1.5 * lfo(rng, n, 0.1), n))
    whine = 0.014 * w1[None] * np.array([[0.8], [1.0]]) + 0.008 * w2[None] * np.array([[1.0], [0.5]])
    stat = np.zeros((2, n))
    t = rng.uniform(1, 6)
    while t < 70:
        for j in range(int(rng.integers(1, 6))):
            y = click(rng, 0.0015, 2000, 14000)
            add_at(stat, pan(y / (np.max(np.abs(y)) + 1e-9) * rng.uniform(0.1, 0.4), 0.4), N(t + j * rng.uniform(0.005, 0.05)))
        t += rng.uniform(8, 18)
    x = fan + hum[None] + vbuzz[None] + 0.6 * stat
    x = rev_circ(x, ir, wet=0.25, dry=1.0) + whine
    return bass_mono(x, 150)


def a_breaker_room(name):
    rng = R(name)
    n = N(70)
    ir = make_ir(rng, 2.5, 1.1, 0.6, predelay=0.004, er=[(0.007, .5, -.6), (0.012, .4, .6), (0.02, .3, 0)])
    c = cycles(50.0 + 0.03 * lfo(rng, n, 0.05), n)
    tr = (np.sin(TAU * 2 * c) + .5 * np.sin(TAU * 4 * c + .5) + .35 * np.sin(TAU * 6 * c + 1)
          + .25 * np.sin(TAU * 8 * c + 2) + 0.15 * np.sin(TAU * 10 * c) + .2 * np.sin(TAU * c) + .1 * np.sin(TAU * 3 * c))
    s = np.sin(TAU * c)
    coil = np.tanh(7 * (s * s - 0.5))
    coil = spec(coil, lambda f: hpm(f, 90) * lpm(f, 4000) * pkm(f, 410, 4, 4) * pkm(f, 830, 5, 3) * pkm(f, 1700, 4, 2.5))[0]
    coil /= rms(coil)
    surge = np.ones(n)
    arcs = np.zeros(n)
    for k in range(4):
        p0 = N(k * 17.5 + rng.uniform(2, 13))
        L = N(rng.uniform(0.25, 1.3))
        tt = np.arange(L) / SR
        idx = (np.arange(L) + p0) % n
        peaks = np.abs(s[idx]) ** 6
        rate = rng.uniform(400, 1500)
        hits = rng.random(L) < rate / SR * peaks * 3
        imp = hits * rng.standard_normal(L) * (0.5 + 0.5 * np.sin(np.pi * tt / tt[-1]))
        arcs[idx] += imp
        surge[idx] += 0.35 * np.sin(np.pi * tt / tt[-1]) ** 0.5
    arcs = spec(arcs, lambda f: bpm(f, 1200, 14000, 2))[0] * 6
    surge = spec(surge, lambda f: lpm(f, 40, 1))[0]
    hiss = noise(rng, n, 2, lambda f: bpm(f, 200, 8000, 2) * tiltm(f, -3)) * 0.35
    x = pan(((tr * 0.6 + coil * 0.7) * surge), -0.2, False)[:, :n] + pan(coil * 0.4 * surge, 0.6, False)[:, :n]
    x = x + pan(arcs, 0.35, False)[:, :n] + hiss
    x = rev_circ(x, ir, wet=0.4, dry=1.0)
    return bass_mono(x, 150)


def a_distant_machinery(name):
    rng = R(name)
    n = N(80)
    ir = ir_hall(rng)
    beats = 52
    per = 80 / beats
    th = np.zeros((1, n))
    cl = np.zeros((1, n))
    for k in range(beats):
        t0 = k * per + 0.015 * rng.standard_normal()
        add_at(th, thump(rng, rng.uniform(36, 40), 0.35, 0.4) * rng.uniform(0.85, 1.0), N(t0))
        add_at(th, thump(rng, rng.uniform(70, 78), 0.18, 0.2) * 0.45, N(t0 + per * 0.42))
        if k % 4 == 1:
            b = rng.uniform(300, 420)
            add_at(cl, modal(rng, 0.8, [b, b * 2.4, b * 4.1], [0.2, 0.12, 0.06], [1, .5, .3]) * 0.4, N(t0 + per * 0.7))
    groan_f = 55 * (1 + 0.05 * lfo(rng, n, 0.04))
    gc = cycles(groan_f, n)
    groan = sum(np.sin(TAU * k * gc + k) / k ** 1.3 for k in range(1, 10))
    groan *= np.clip(lfo(rng, n, 0.03), 0, None) ** 1.5 * 0.5
    rumble = noise(rng, n, 1, lambda f: bpm(f, 18, 140, 2))[0] * 0.6
    x = th[0] + cl[0] + groan + rumble
    x *= 0.65 + 0.35 * lfo(rng, n, 0.02)
    x = spec(x, lambda f: lpm(f, 320, 2) + 0.15 * bpm(f, 300, 1100, 2))
    x = rev_circ(x, ir, wet=0.85, dry=0.3)
    return bass_mono(x, 120)


def _street(name, L, windy):
    rng = R(name)
    n = N(L)
    out_ir = ir_outdoor(rng)
    if windy:
        g = gust_env(rng, n, 0.05, 0.22, 0.45, 1.3, 1.3)
    else:
        g = gust_env(rng, n, 0.06, 0.16, 0.42, 0.95, 1.3)
    body = (1.6 if windy else 0.8) * noise(rng, n, 2, lambda f: bpm(f, 90, 800, 2) * tiltm(f, -2, 200)) * g[None] ** 1.6
    tr1 = leaves(rng, n, g) * np.array([[1.0], [0.45]])
    tr2 = leaves(rng, n, np.roll(g, N(1.7))) * np.array([[0.4], [1.0]])
    rustle = (tr1 + tr2) * (1.5 if windy else 1.0)
    wires = np.zeros((2, n))
    for base, p in ((rng.uniform(320, 360), -0.5), (rng.uniform(510, 560), 0.4), (rng.uniform(780, 840), 0.1)):
        th = 0.75 if windy else 0.55
        wires += pan(aeolian(rng, n, g, base, thresh=th * np.max(g) / 0.95 if not windy else 0.8), p, False)[:, :n]
    wires *= 0.5 if windy else 0.35
    city = noise(rng, n, 2, lambda f: bpm(f, 25, 160, 2)) * 0.3 * (1 + 0.2 * lfo(rng, n, 0.02))
    ev = np.zeros((2, n))
    if not windy:
        for k, (t0, dur) in enumerate(((5.0, 14.0), (48.0, 12.0))):
            y = engine_pass(rng, dur, rng.uniform(45, 65), lp=rng.uniform(450, 700)) * (0.9 if k == 0 else 0.6)
            p0, p1 = rng.choice([-1, 1]) * 0.8, None
            st = np.stack([y * np.linspace(0.9, 0.3, len(y)), y * np.linspace(0.3, 0.9, len(y))]) if p0 < 0 else \
                np.stack([y * np.linspace(0.3, 0.9, len(y)), y * np.linspace(0.9, 0.3, len(y))])
            add_at(ev, st, N(t0))
        for t0, big, cnt, p in ((21.0, True, 4, -0.6), (63.0, False, 3, 0.7), (66.5, True, 2, -0.65)):
            d = dog_episode(rng, big, cnt) * (1.0 if big else 0.7)
            add_at(ev, pan(bf(d, 'lowpass', 1700 if big else 1400)[0] * 1.1, p, False), N(t0))
        for _ in range(7):
            add_at(ev, pan(bf(drip(rng, 0.25, 1500, 3500), 'lowpass', 4000)[0], rng.uniform(-.9, .9)), rng.integers(n))
    else:
        tin = np.zeros(n)
        dens = np.clip(g - 1.0, 0, None) * 25
        for h in np.nonzero(rng.random(n) < dens / SR)[0]:
            b = rng.uniform(110, 160)
            y = modal(rng, 0.25, [b, b * 2.2, b * 3.6, b * 5.5], [0.08, 0.05, 0.03, 0.02], [1, .7, .5, .3]) * rng.uniform(0.3, 1)
            add_at(tin[None], y, h)
        tin = spec(tin, lambda f: lpm(f, 2000, 2))[0] * 0.5
        ev += pan(tin, 0.55, False)[:, :n]
    ev = rev_circ(ev, out_ir, wet=0.75, dry=0.35)
    wind = body + rustle + wires
    wind = rev_circ(wind, out_ir, wet=0.25, dry=1.0)
    x = wind + city + ev * (1.0 if not windy else 1.0)
    x = spec(x, lambda f: lpm(f, 9000, 1))  # fog-damp top end
    return bass_mono(x, 140)


def a_street_night(name):
    return _street(name, 90, False)


def a_street_wind_strong(name):
    return _street(name, 80, True)


# =====================================================================================
# POINT SOURCES (mono, periodic)
# =====================================================================================
def a_src_fluorescent(name):
    rng = R(name)
    n = N(20)
    c = cycles(50.0 + 0.03 * lfo(rng, n, 0.1), n)
    b = tube_buzz(rng, n, c, 0.0, 1.2, hiss=0.25)
    env = np.ones(n)
    ticks = np.zeros((1, n))
    for k in range(3):
        p0 = N(k * 6.5 + rng.uniform(0.5, 5))
        L = N(rng.uniform(0.15, 0.6))
        seg = np.ones(L)
        tt = 0
        while tt < L:
            d = N(rng.uniform(0.01, 0.06))
            seg[tt:tt + d] = rng.choice([0.05, 0.3, 1.3])
            tt += d
        env[(np.arange(L) + p0) % n] = seg
        for j in range(int(rng.integers(2, 5))):
            y = modal(rng, 0.04, [rng.uniform(2500, 4000), rng.uniform(6000, 7500)], [0.005, 0.003], [1, .5])
            add_at(ticks, y * rng.uniform(0.6, 1.4), p0 + int(rng.integers(0, L)))
    env = spec(env, lambda f: lpm(f, 400, 1))[0]
    x = b * env + 3.0 * ticks[0]
    return x[None]


def a_src_sodium(name):
    rng = R(name)
    n = N(20)
    c = cycles(50.0 + 0.03 * lfo(rng, n, 0.1), n)
    s = np.sin(TAU * c)
    hum = np.tanh(3 * (s * s - 0.5))
    hum = spec(hum, lambda f: hpm(f, 90) * lpm(f, 1500, 2) * pkm(f, 300, 3, 2))[0]
    hum /= rms(hum)
    sizzle = noise(rng, n, 1, lambda f: bpm(f, 2500, 10000, 2))[0] * (0.3 + 0.7 * s ** 4) * 0.35
    sizzle *= 1 + 0.4 * lfo(rng, n, 1.5)
    cr = np.zeros((1, n))
    for _ in range(5):
        p0 = int(rng.integers(n))
        for j in range(int(rng.integers(3, 12))):
            y = click(rng, 0.001, 3000, 12000)
            add_at(cr, y / (np.max(np.abs(y)) + 1e-9) * rng.uniform(0.05, 0.25), p0 + N(rng.uniform(0, 0.25)))
    x = hum * (1 + 0.05 * lfo(rng, n, 0.3)) + sizzle + cr[0]
    return x[None]


def a_src_server_rack(name):
    rng = R(name)
    n = N(20)
    wash = noise(rng, n, 1, lambda f: bpm(f, 150, 10000, 2) * tiltm(f, -2) * pkm(f, 2200, 1.5, 1.8))[0]
    fans = fan_layer(rng, n, 3100, 7) + fan_layer(rng, n, 3180, 7) * 0.8 + 0.2 * fan_layer(rng, n, 12400, 1, harm=(1,))
    fans = fans / rms(fans) * 0.3
    hdd = np.zeros((1, n))
    t = 0.5
    while t < 20:
        bl = rng.uniform(0.2, 1.2)
        tt = 0
        while tt < bl:
            y = click(rng, rng.uniform(0.002, 0.004), 1800, 7000)
            add_at(hdd, y / (np.max(np.abs(y)) + 1e-9) * rng.uniform(0.2, 0.8), N(t + tt))
            tt += rng.uniform(0.01, 0.05)
        t += rng.uniform(1.5, 5)
    for _ in range(5):
        y = modal(rng, 0.05, [3100, 5700, 8200, 640], [0.006, 0.004, 0.003, 0.01], [1, .6, .4, .5])
        add_at(hdd, y * 0.6, int(rng.integers(n)))
    x = wash + fans + 0.9 * hdd[0]
    return x[None]


def a_src_drip(name):
    rng = R(name)
    n = N(24)
    x = np.zeros((1, n))
    t = 0.3
    while t < 24:
        add_at(x, drip(rng, rng.uniform(0.5, 1.0), 900, 2200), N(t))
        t += rng.uniform(0.9, 2.6)
    t = 0.9
    while t < 24:  # a second, slower drop point
        add_at(x, drip(rng, rng.uniform(0.3, 0.6), 1800, 3200), N(t))
        t += 3.1 + rng.uniform(-0.7, 0.7)
    x = rev_circ(x, ir_concrete(rng, 1), wet=0.25, dry=1.0)
    return x


def a_src_vent_fan(name):
    rng = R(name)
    n = N(16)
    rot = cycles(22.0 + 0.05 * lfo(rng, n, 0.2), n)  # 1320 rpm
    blade = sum(a * np.sin(TAU * 6 * k * rot + k) for k, a in ((1, 1), (2, .4), (3, .2)))
    nz = noise(rng, n, 1, lambda f: bpm(f, 60, 7000, 2) * tiltm(f, -3, 300) * pkm(f, 132, 4, 2.5))[0]
    nz *= 1 + 0.2 * np.sin(TAU * rot)
    rat = np.zeros((1, n))
    ph = rot % 1
    idx = np.nonzero(np.diff(ph) < 0)[0]
    for i in idx:
        if rng.random() < 0.7:
            y = modal(rng, 0.03, [rng.uniform(850, 950), rng.uniform(2000, 2200)], [0.006, 0.004], [1, .5])
            add_at(rat, y * rng.uniform(0.2, 0.6), i + int(rng.integers(0, 80)))
    x = nz + 0.25 * blade + 0.5 * rat[0]
    return x[None]


def a_src_transformer(name):
    rng = R(name)
    n = N(20)
    c = cycles(50.0 + 0.03 * lfo(rng, n, 0.08), n)
    h = (np.sin(TAU * 2 * c) + .55 * np.sin(TAU * 4 * c + 1) + .35 * np.sin(TAU * 6 * c + 2) + .2 * np.sin(TAU * 8 * c)
         + .1 * np.sin(TAU * 10 * c + 1) + .15 * np.sin(TAU * c) + .08 * np.sin(TAU * 3 * c))
    h *= 1 + 0.06 * lfo(rng, n, 0.25)
    nz = noise(rng, n, 1, lambda f: bpm(f, 80, 3000) * tiltm(f, -4, 200))[0] * 0.08
    return (h + nz)[None]


def a_src_bus_idle(name):
    """Old city bus diesel at idle: ~680 rpm, 6 cylinders, uneven firing, panel rattle."""
    rng = R(name)
    L = 16.0
    n = N(L)
    ncyc = 91  # engine cycles (2 revs) in the loop -> 682 rpm
    cyc_t = L / ncyc
    cyl_amp = rng.uniform(0.75, 1.0, 6)
    cyl_off = rng.uniform(-0.012, 0.012, 6)
    order = [0, 4, 2, 5, 1, 3]
    exc = np.zeros(n)
    knock = np.zeros(n)
    rat = np.zeros((1, n))
    for k in range(ncyc):
        for j, cy in enumerate(order):
            t = k * cyc_t + (j / 6 + cyl_off[cy] / 6) * cyc_t + rng.normal(0, 0.0004)
            i = N(t) % n
            a = cyl_amp[cy] * rng.uniform(0.9, 1.05)
            exc[i] += a
            knock[i] += a * rng.uniform(0.6, 1.0)
            if rng.random() < 0.18:
                b = rng.uniform(280, 900)
                y = modal(rng, 0.03, [b, b * 1.7, b * 3.1], [0.008, 0.005, 0.003], [1, .6, .4])
                add_at(rat, y * rng.uniform(0.2, 0.7), i + N(rng.uniform(0.002, 0.01)))
    # combustion pulse -> exhaust/body resonances (circular filter)
    pulse = spec(exc, lambda f: lpm(f, 300, 2) * pkm(f, 68, 3, 4) * pkm(f, 140, 3, 2.5) * pkm(f, 33, 2, 2) * hpm(f, 20, 2))[0]
    pulse /= rms(pulse)
    kn = spec(knock, lambda f: bpm(f, 1200, 6000, 2) * pkm(f, 2400, 3, 2.5))[0]
    kn /= rms(kn)
    mech = noise(rng, n, 1, lambda f: bpm(f, 300, 5000, 2) * tiltm(f, -3))[0]
    rot = cycles(682 / 60, n)
    mech *= 1 + 0.3 * np.sin(TAU * rot)
    rat = rat[0] * (0.6 + 0.4 * lfo(rng, n, 0.4))
    rat = rat / (np.max(np.abs(rat)) + 1e-9)
    kn = kn / (np.max(np.abs(kn)) + 1e-9)
    pulse = np.tanh(pulse / np.max(np.abs(pulse)) * 1.5)
    x = pulse + 0.35 * kn + 0.12 * mech + 0.5 * rat
    return x[None]


# =====================================================================================
# ONE-SHOTS
# =====================================================================================
def _flicker(name, n_bursts):
    rng = R(name)
    dur = rng.uniform(1.0, 2.2)
    n = N(dur + 0.3)
    t = np.arange(n) / SR
    c = 50 * t
    s = np.sin(TAU * c + rng.uniform(0, TAU))
    buzz = tube_buzz(rng, n, c, 0.0, 1.3, 0.3)
    gate = np.zeros(n)
    tt = 0.03
    for _ in range(n_bursts):
        L = rng.uniform(0.02, 0.18)
        gate[N(tt):N(tt + L)] = rng.uniform(0.5, 1.3)
        tt += L + rng.uniform(0.03, 0.25)
        if tt > dur:
            break
    gate = bf(gate, 'lowpass', 250, 1)[0]
    crack = (rng.random(n) < 0.004 * np.abs(s) ** 6 * 25) * rng.standard_normal(n)
    crack = bf(crack, 'highpass', 1500, 2)[0] * 4
    x = (buzz + crack) * gate
    for tt0 in (0.0, tt + 0.02):
        y = modal(rng, 0.06, [rng.uniform(3000, 3800), rng.uniform(5500, 6500), 800], [0.006, 0.004, 0.012], [1, .6, .6])
        i = N(min(tt0, dur))
        x[i:i + len(y)] += 2.5 * y[:n - i]
    x = rev_lin(x, ir_concrete(rng, 1), wet=0.18, dry=1.0)
    return x


def a_os_flicker1(name):
    return _flicker(name, 5)


def a_os_flicker2(name):
    return _flicker(name, 9)


def a_os_flicker3(name):
    return _flicker(name, 14)


def a_os_lamp_pop(name):
    rng = R(name)
    n = N(1.5)
    x = np.zeros(n)
    pop = click(rng, 0.004, 300, 6000)
    pop /= np.max(np.abs(pop))
    x[:len(pop)] += pop
    th = modal(rng, 0.15, [120, 260], [0.02, 0.012], [1, .5])
    x[:len(th)] += 0.6 * th
    t = 0.04
    for k in range(int(rng.integers(6, 11))):
        y = modal(rng, 0.25, [rng.uniform(3000, 9000), rng.uniform(5000, 11000)], [rng.uniform(0.03, 0.1), 0.03], [1, .5])
        i = N(t)
        x[i:i + len(y)] += rng.uniform(0.08, 0.3) * y[:n - i] * (0.85 ** k)
        t += rng.uniform(0.02, 0.12)
    fz = rng.standard_normal(n) * np.exp(-np.arange(n) / N(0.12)) * (rng.random(n) < 0.08)
    x += bf(fz, 'highpass', 2000)[0] * 0.5
    return rev_lin(x, ir_concrete(rng, 1), wet=0.3, dry=1.0)


def _dog(name, big, cnt, dist):
    rng = R(name)
    d = dog_episode(rng, big, cnt)
    d = np.concatenate([np.zeros(N(0.02)), d])
    return distant(d, 1800 / dist, ir_outdoor(rng, 1), wet=0.85, dry=0.4 / dist)


def a_os_dog1(name):
    return _dog(name, True, 3, 1.0)


def a_os_dog2(name):
    return _dog(name, False, 4, 1.2)


def a_os_dog3(name):
    return _dog(name, True, 2, 1.5)


def a_os_train_far(name):
    rng = R(name)
    D = 28.0
    n = N(D)
    t = np.arange(n) / SR
    v, d0, t_mid = 17.0, 380.0, 14.0
    xc = v * (t - t_mid)
    dist = np.sqrt(d0 ** 2 + xc ** 2)
    gain = (d0 / dist) ** 1.4
    pn = np.clip(xc / dist, -1, 1) * 0.85
    a = (pn + 1) * np.pi / 4
    gl, gr = np.cos(a), np.sin(a)
    rumble = bf(rng.standard_normal(n), 'bandpass', [25, 260], 2)[0]
    rumble /= rms(rumble)
    rumble2 = bf(rng.standard_normal(n), 'bandpass', [300, 1200], 2)[0]
    rumble2 /= rms(rumble2)
    clat = np.zeros(n)
    # axle positions behind head (m): locomotive + 10 cars
    axles = [0, 2.1, 4.2, 12.5, 14.6, 16.7]
    car0 = 20.0
    for cidx in range(10):
        base = car0 + cidx * 24.5
        for bog in (3.5, 21.0):
            axles += [base + bog, base + bog + 2.4]
    train_len = car0 + 10 * 24.5
    t_head = t_mid - (train_len / 2) / v
    for jx, jg in ((-50, 0.5), (-25, 0.75), (0, 1.0), (25, 0.75), (50, 0.5)):
        for ax in axles:
            ti = t_head + (jx + ax) / v + rng.normal(0, 0.002)
            if 0 < ti < D - 0.5:
                y = thump(rng, rng.uniform(70, 95), 0.05, 0.6) * jg * rng.uniform(0.7, 1.0)
                y += 0.15 * modal(rng, len(y) / SR, [rng.uniform(1100, 1500)], [0.02], [1])
                i = N(ti)
                clat[i:i + len(y)] += y[:n - i]
    clat /= np.max(np.abs(clat))
    body = np.clip((t - t_head + 3) / 6, 0, 1) * np.clip((t_head + train_len / v + 3 - t) / 6, 0, 1)
    # horn: two-tone (minor-third) long + short blast, with doppler
    vr = -v * xc / dist
    dop = 1 + vr / 343.0
    horn = np.zeros(n)
    for (ts, tl) in ((3.2, 1.7), (5.3, 0.55)):
        env = np.clip((t - ts) / 0.08, 0, 1) * np.clip((ts + tl - t) / 0.15, 0, 1)
        for f0 in (311.0, 370.0):
            ph = cycles_free(f0 * dop * (1 + 0.003 * np.sin(TAU * 5.5 * t)))
            tone = sum(np.sin(TAU * k * ph) / k ** 1.1 for k in range(1, 14))
            horn += tone * env
    horn = bf(horn, 'lowpass', 1300, 2)[0]
    horn /= np.max(np.abs(horn)) + 1e-9
    rumble = bf(rumble, 'highpass', 45, 2)[0]
    mono = gain * (0.6 * rumble * (0.25 + body) + 0.6 * rumble2 * body + 2.2 * clat) + 2.2 * horn * gain
    mono = bf(mono, 'lowpass', 2000, 2)[0]
    st = np.stack([mono * gl, mono * gr])
    st = rev_lin(st, ir_outdoor(rng), wet=0.8, dry=0.5)
    st = fade(st, 1.5, 2.0)
    return st


def _gust(name, dur, l2r):
    rng = R(name)
    n = N(dur)
    t = np.arange(n) / SR
    pk = rng.uniform(0.35, 0.5) * dur
    env = np.where(t < pk, (t / pk) ** 2, np.exp(-(t - pk) / (dur * 0.22)))
    env *= 1 + 0.25 * smooth_curve(rng, n, 12)
    env = np.clip(env, 0, None)
    lo = bf(rng.standard_normal((2, n)), 'bandpass', [50, 500], 2)
    hi = bf(rng.standard_normal((2, n)), 'bandpass', [700, 7000], 2)
    grain = np.clip(1 + 0.9 * bf(rng.standard_normal((2, n)), 'lowpass', 25, 2) * 20, 0.05, None)
    whis_f = rng.uniform(420, 600) * (1 + 0.15 * env)
    whis = np.sin(TAU * cycles_free(whis_f)) * np.clip(env - 0.5, 0, None) ** 1.5 * 0.6
    mono_w = whis * (1 + 0.4 * smooth_curve(rng, n, 40))
    x = lo / rms(lo) * env ** 1.4 + 0.8 * hi / rms(hi) * env ** 2.2 * grain + mono_w[None] * 0.4
    p = np.linspace(-0.7, 0.7, n) * (1 if l2r else -1)
    a = (p + 1) * np.pi / 4
    x = np.stack([x[0] * (0.5 + 0.5 * np.cos(a)), x[1] * (0.5 + 0.5 * np.sin(a))])
    x = rev_lin(x, ir_outdoor(rng), wet=0.3, dry=1.0)
    return fade(x, 0.01, 0.5)


def a_os_gust1(name):
    return _gust(name, 7.0, True)


def a_os_gust2(name):
    return _gust(name, 8.5, False)


def _metal_creak(name, dur, b, rates):
    rng = R(name)
    y = creak(rng, dur, rates[0], rates[1], [b, b * 2.05, b * 3.4, b * 5.1, b * 7.7], [3, 5, 9, 15, 25], [1, .8, .5, .3, .15],
              jitter=0.25)
    y = y / (np.max(np.abs(y)) + 1e-9)
    sub = creak(rng, dur, rates[0] * 0.5, rates[1] * 0.5, [b * 0.5], [2], [1], jitter=0.4)
    y = y + 0.6 * sub / (np.max(np.abs(sub)) + 1e-9)
    y = bf(y, 'lowpass', 2500, 2)[0]
    y = np.concatenate([np.zeros(N(0.05)), y])
    return rev_lin(y, ir_hall(rng, 1), wet=0.9, dry=0.5)


def a_os_creak1(name):
    return _metal_creak(name, 3.0, 95, (8, 30))


def a_os_creak2(name):
    return _metal_creak(name, 4.5, 70, (14, 6))


def a_os_creak3(name):
    return _metal_creak(name, 2.2, 140, (20, 55))


def a_os_door_slam_far(name):
    rng = R(name)
    n = N(0.6)
    x = np.zeros(n)
    lat = modal(rng, 0.05, [2600, 4300], [0.008, 0.005], [1, .6]) * 0.3
    x[:len(lat)] += lat
    i = N(0.02)
    door = modal(rng, 0.5, [85, 142, 231, 390], [0.12, 0.08, 0.05, 0.03], [1, .7, .5, .3], attack=0.002)
    x[i:i + len(door)] += door[:n - i]
    bang = bf(rng.standard_normal(N(0.05)) * np.exp(-np.arange(N(0.05)) / N(0.01)), 'lowpass', 900)[0]
    x[i:i + len(bang)] += 0.8 * bang / np.max(np.abs(bang))
    rat = modal(rng, 0.1, [1800, 2900], [0.02, 0.012], [1, .5]) * 0.2
    x[N(0.09):N(0.09) + len(rat)] += rat
    x = np.concatenate([np.zeros(N(0.03)), x])
    return distant(x, 1600, ir_corridor(rng, 1), wet=1.0, dry=0.25)


def a_os_bus_door(name):
    rng = R(name)
    D = 2.4
    n = N(D)
    t = np.arange(n) / SR
    env = np.clip(t / 0.03, 0, 1) * np.where(t < 0.7, 1, np.exp(-(t - 0.7) / 0.18))
    hiss = bf(rng.standard_normal(n), 'bandpass', [1200, 9000], 2)[0] * env
    hiss = hiss / rms(hiss) * 0.25
    hiss = hiss + 0.15 * bf(rng.standard_normal(n), 'bandpass', [2700, 3300], 2)[0] / 0.1 * env * 0.02
    x = hiss
    # fold door mechanism: clunk, rattling panels while moving, end stop thud
    for tt, amp, lo in ((0.12, 0.9, True), (0.2, 0.4, False), (0.95, 1.0, True)):
        y = thump(rng, rng.uniform(70, 110), 0.08, 0.7) if lo else modal(rng, 0.1, [520, 1300], [0.02, 0.01], [1, .5])
        i = N(tt)
        x[i:i + len(y)] += amp * y[:n - i] / (np.max(np.abs(y)) + 1e-9)
    tt = 0.25
    while tt < 0.9:
        b = rng.uniform(300, 900)
        y = modal(rng, 0.06, [b, b * 1.9, rng.uniform(2200, 3200)], [0.012, 0.008, 0.01], [1, .5, .3])
        i = N(tt)
        x[i:i + len(y)] += rng.uniform(0.15, 0.45) * y[:n - i]
        tt += rng.uniform(0.02, 0.07)
    rel = bf(rng.standard_normal(n), 'bandpass', [600, 5000], 2)[0] * np.exp(-np.maximum(t - 1.05, 0) / 0.12) * (t > 1.05)
    x += 0.35 * rel / (rms(rel[t > 1.05]) + 1e-9) * 0.4
    return rev_lin(fade(x, 0.001, 0.2), ir_outdoor(rng, 1), wet=0.2, dry=1.0)


def a_os_power_out(name):
    rng = R(name)
    D = 6.0
    n = N(D)
    t = np.arange(n) / SR
    tc = 0.45
    on = (t < tc).astype(float)
    on = bf(on, 'lowpass', 400, 1)[0]
    c50 = 50 * t
    tubes = np.zeros((2, n))
    for i, p in enumerate((-0.6, 0.0, 0.6)):
        tubes += pan(tube_buzz(rng, n, c50, i * TAU / 3, 0.8, 0.15) * on, p, False)[:, :n]
    # motors / fans: spin down
    f_r = 50 * np.exp(-np.maximum(t - tc, 0) / 1.1)
    amp_r = np.exp(-np.maximum(t - tc, 0) / 1.4)
    c = cycles_free(f_r)
    motor = (np.sin(TAU * 2 * c) + .4 * np.sin(TAU * 4 * c + 1) + .3 * np.sin(TAU * c)) * amp_r
    fanf = 330 * np.exp(-np.maximum(t - tc, 0) / 1.3)
    fan = np.sin(TAU * cycles_free(fanf)) * 0.3 * amp_r
    air = bf(rng.standard_normal((2, n)), 'bandpass', [100, 5000], 2) * 0.12
    air = air * (0.15 + 0.85 * amp_r ** 1.5)
    x = 0.5 * tubes + to_st(motor * 0.6 + fan) + air
    for tt, a, low in ((tc, 1.0, False), (tc + 0.05, 0.6, True), (3.4, 0.7, True)):
        y = modal(rng, 0.2, [rng.uniform(2500, 3500), rng.uniform(5000, 6000), 700], [0.008, 0.005, 0.02], [1, .5, .8]) if not low \
            else thump(rng, rng.uniform(90, 120), 0.06, 0.8)
        y = y / (np.max(np.abs(y)) + 1e-9) * a
        x = add_at(x, pan(y, rng.uniform(-.3, .3)), N(tt), wrap=False)
    for k in range(3):  # tubes ticking as they die
        y = modal(rng, 0.04, [rng.uniform(3000, 4500)], [0.004], [1]) * 0.3
        x = add_at(x, pan(y, rng.uniform(-.7, .7)), N(tc + 0.15 + k * rng.uniform(0.1, 0.3)), wrap=False)
    x = rev_lin(x, ir_corridor(rng), wet=0.45, dry=1.0)
    return fade(x, 0.02, 0.5)


def a_os_power_on(name):
    rng = R(name)
    D = 6.0
    n = N(D)
    t = np.arange(n) / SR
    ton = 0.2
    x = np.zeros((2, n))
    thk = thump(rng, 70, 0.09, 1.0)
    thk = thk / np.max(np.abs(thk))
    snap = click(rng, 0.006, 1500, 12000)
    snap = snap / np.max(np.abs(snap)) * 0.6
    x = add_at(x, pan(thk, -0.1), N(ton), wrap=False)
    x = add_at(x, pan(snap, -0.1), N(ton + 0.003), wrap=False)
    arc = (rng.random(N(0.08)) < 0.05) * rng.standard_normal(N(0.08))
    x = add_at(x, pan(bf(arc, 'highpass', 2000)[0] * 0.8, -0.1), N(ton + 0.01), wrap=False)
    live = np.clip((t - ton) / 0.01, 0, 1)
    inrush = 1 + 1.2 * np.exp(-np.maximum(t - ton, 0) / 0.15) * live
    c50 = 50 * t
    tr = (np.sin(TAU * 2 * c50) + .5 * np.sin(TAU * 4 * c50 + 1) + .3 * np.sin(TAU * 6 * c50) + .2 * np.sin(TAU * c50))
    tr = np.tanh(tr * inrush * 0.8) * live * 0.5
    spin = 1 - np.exp(-np.maximum(t - ton, 0) / 1.0)
    fan = np.sin(TAU * cycles_free(330 * spin)) * 0.25 * spin
    air = bf(rng.standard_normal((2, n)), 'bandpass', [100, 5000], 2) * 0.12 * spin
    x += to_st(tr + fan) + air
    for k, (tt, p) in enumerate(((1.0, -0.6), (1.5, 0.5), (2.2, 0.0), (2.9, -0.2))):
        for j in range(int(rng.integers(2, 4))):  # starter tinks
            y = modal(rng, 0.05, [rng.uniform(3000, 4200), rng.uniform(6500, 7500)], [0.005, 0.003], [1, .5]) * 0.4
            x = add_at(x, pan(y, p), N(tt - 0.35 + j * rng.uniform(0.08, 0.15)), wrap=False)
        g = np.clip((t - tt) / 0.03, 0, 1)
        g = g * (1 - 0.6 * (np.abs(np.sin(TAU * 7 * (t - tt))) < 0.3) * (t < tt + 0.3))
        b = tube_buzz(rng, n, c50, k * TAU / 3, 0.8 - 0.1 * k, 0.15) * g * (0.35 - 0.05 * k)
        x += pan(b, p, False)[:, :n]
    x = fade(x, 0.0005, 1.8)  # let the running hum fade so the game bed can take over
    x = rev_lin(x, ir_corridor(rng), wet=0.45, dry=1.0)
    return fade(x, 0.001, 0.4)


# =====================================================================================
# registry
# =====================================================================================
# kind, function, target (lufs for loops / peak dBFS for one-shots), use
ASSETS = {
    'nb_amb_room_silence': ('bed', a_room_silence, -48, 'Ch1 any quiet interior room; "near silence" between events'),
    'nb_amb_lab_basement': ('bed', a_lab_basement, -32, 'Ch1 basement lab'),
    'nb_amb_corridor': ('bed', a_corridor, -31, 'Ch1 long fluorescent corridors'),
    'nb_amb_assembly_hall': ('bed', a_assembly_hall, -32, 'Ch1 empty assembly hall'),
    'nb_amb_server_hall': ('bed', a_server_hall, -29, 'Ch1 server hall'),
    'nb_amb_cctv_post': ('bed', a_cctv_post, -34, 'Ch1 CCTV security post'),
    'nb_amb_breaker_room': ('bed', a_breaker_room, -29, 'Ch1 breaker / switchgear room'),
    'nb_amb_distant_machinery': ('bed', a_distant_machinery, -37, 'Ch1 layer under offices/corridors (deep building)'),
    'nb_amb_street_night': ('bed', a_street_night, -30, 'Ch2 foggy night street (main bed)'),
    'nb_amb_street_wind_strong': ('bed', a_street_wind_strong, -27, 'Ch2 open areas / wasteland / bus stop'),
    'nb_src_fluorescent_tube': ('src', a_src_fluorescent, -22, 'Ch1 ceiling tube fixtures'),
    'nb_src_sodium_lamp_buzz': ('src', a_src_sodium, -25, 'Ch2 sodium streetlights'),
    'nb_src_server_rack': ('src', a_src_server_rack, -22, 'Ch1 individual racks in server hall'),
    'nb_src_drip': ('src', a_src_drip, -26, 'Ch1 basement / leaks; Ch2 drainpipes'),
    'nb_src_vent_fan': ('src', a_src_vent_fan, -24, 'Ch1 wall/ceiling vent grilles'),
    'nb_src_transformer': ('src', a_src_transformer, -24, 'Ch1 breaker room, Ch2 substation box'),
    'nb_src_bus_idle': ('src', a_src_bus_idle, -20, 'Ch2 driverless bus at end of street'),
    'nb_os_lamp_flicker_01': ('os', a_os_flicker1, -6, 'Lamp flicker events (Ch1 tubes, Ch2 streetlights)'),
    'nb_os_lamp_flicker_02': ('os', a_os_flicker2, -6, 'Lamp flicker events'),
    'nb_os_lamp_flicker_03': ('os', a_os_flicker3, -6, 'Lamp flicker events'),
    'nb_os_lamp_pop': ('os', a_os_lamp_pop, -3, 'Bulb/tube blows (scripted scare lead-in)'),
    'nb_os_dog_bark_far_01': ('os', a_os_dog1, -12, 'Ch2 far dog, random 3D emitter 80-200 m'),
    'nb_os_dog_bark_far_02': ('os', a_os_dog2, -13, 'Ch2 far small dog'),
    'nb_os_dog_bark_far_03': ('os', a_os_dog3, -14, 'Ch2 very far dog'),
    'nb_os_train_far': ('os2', a_os_train_far, -10, 'Ch2 distant train passing (2D stereo)'),
    'nb_os_wind_gust_01': ('os2', a_os_gust1, -8, 'Ch2 gust (2D stereo, layer over street bed)'),
    'nb_os_wind_gust_02': ('os2', a_os_gust2, -8, 'Ch2 gust'),
    'nb_os_metal_creak_01': ('os', a_os_creak1, -8, 'Ch1 building groans (random 3D emitters)'),
    'nb_os_metal_creak_02': ('os', a_os_creak2, -8, 'Ch1 building groans'),
    'nb_os_metal_creak_03': ('os', a_os_creak3, -8, 'Ch1 building groans'),
    'nb_os_door_slam_far': ('os', a_os_door_slam_far, -9, 'Ch1 heavy door far down a corridor'),
    'nb_os_bus_door': ('os', a_os_bus_door, -4, 'Ch2 bus doors open (pneumatic)'),
    'nb_os_power_out': ('os2', a_os_power_out, -4, 'Ch1 blackout event (2D stereo)'),
    'nb_os_power_on': ('os2', a_os_power_on, -3, 'Ch1 breaker thrown, power returns (2D stereo)'),
}


def render(name):
    kind, fn, target, use = ASSETS[name]
    x = as2d(fn(name))
    loop = kind in ('bed', 'src')
    x = x - x.mean(axis=-1, keepdims=True) if loop else x
    if kind == 'bed':
        x = to_st(x)
    if loop:
        x = x * db(target - lufs(x, loop=True))
    else:
        # trim trailing silence, normalize peak
        env = np.max(np.abs(x), axis=0)
        thr = np.max(env) * db(-70)
        last = np.nonzero(env > thr)[0][-1]
        x = fade(x[:, :min(x.shape[-1], last + N(0.05))], 0.0005, 0.05)
        x = x * db(target) / np.max(np.abs(x))
    pk = 20 * np.log10(np.max(np.abs(x)) + 1e-12)
    note = ''
    if pk > -1.0:
        x *= db(-1.0 - pk)
        note = 'peak-limited'
    jump = ratio = 0
    if loop:
        d = np.abs(np.diff(x, axis=-1))
        jump = float(np.max(np.abs(x[:, 0] - x[:, -1])))
        ratio = jump / (float(np.percentile(d, 99.9)) + 1e-12)
    os.makedirs(WAV_DIR, exist_ok=True)
    os.makedirs(OGG_DIR, exist_ok=True)
    os.makedirs(PNG_DIR, exist_ok=True)
    wav = os.path.join(WAV_DIR, name + '.wav')
    sf.write(wav, x.T.astype(np.float32), SR, subtype='PCM_24')
    ogg = os.path.join(OGG_DIR, name + '.ogg')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '5', '-ar', str(SR), ogg],
                   check=True)
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-lavfi',
                    'showspectrumpic=s=1200x480:mode=combined:scale=log:fscale=log:legend=1',
                    os.path.join(PNG_DIR, name + '.png')], check=True)
    return name, x.shape[0], x.shape[-1] / SR, jump, ratio, note


def measure(path):
    r = subprocess.run(['ffmpeg', '-nostats', '-hide_banner', '-i', path, '-filter_complex', 'ebur128=peak=true',
                        '-f', 'null', '-'], capture_output=True, text=True)
    err = r.stderr
    summ = err[err.rfind('Summary:'):]
    i = re.search(r'I:\s+(-?[\d.]+|-inf) LUFS', summ)
    p = re.search(r'Peak:\s+(-?[\d.]+|-inf) dBFS', summ)
    return (i.group(1) if i else '?'), (p.group(1) if p else '?')


UNITY_NOTES = """
## Unity notes

**Import settings.** Beds: Load Type *Streaming*, Compression Vorbis (already Vorbis), Loop on the AudioSource.
Point sources: *Compressed In Memory*. One-shots: *Decompress On Load*. Leave "Force To Mono" off (mono files are already mono).
All loops are built sample-periodic (no crossfade needed, the seam jump was checked to be smaller than a normal sample-to-sample step).
Randomise `AudioSource.time` on start so identical sources do not phase.

**Zone -> bed** (2D, spatialBlend 0, one AudioSource per bed, crossfade between zones over 2-3 s with an equal-power curve):

| Zone | Main bed | Extra layer | Mixer reverb (snapshot) |
|---|---|---|---|
| Basement lab | nb_amb_lab_basement | nb_amb_distant_machinery (-6 dB) | Room ~1.5 s, Diffusion 80 %, HF damping |
| Fluorescent corridors | nb_amb_corridor | nb_amb_distant_machinery (-8 dB) | Hallway ~2.5 s, early reflections up |
| Offices / small rooms | nb_amb_room_silence | nb_amb_distant_machinery (-10 dB) | Room 0.6-0.8 s |
| Assembly hall | nb_amb_assembly_hall | - | Concert hall / Auditorium 4-5 s |
| Server hall | nb_amb_server_hall | 2-4 x nb_src_server_rack | Room 0.9 s |
| CCTV security post | nb_amb_cctv_post | - | Small room 0.4 s |
| Breaker room | nb_amb_breaker_room | nb_src_transformer | Stone room 1.0 s |
| Night street (Ch2) | nb_amb_street_night | nb_src_sodium_lamp_buzz on lamps | Outdoor: short decay 1.2 s + 120-250 ms echo (Echo filter, wet low) |
| Open lots / bus stop | nb_amb_street_wind_strong | nb_os_wind_gust_* | Same outdoor snapshot |

For screamers: duck the bed group by 6-10 dB (or cut to nb_amb_room_silence) for 1-3 s before the hit, then let the bed swell back over 4 s. The silence makes the scare hit harder on headphones.

**3D point sources** (spatialBlend 1, Rolloff *Logarithmic* or custom, Doppler 0, Spread 0-60, Spatializer on if available):

| Clip | Min distance | Max distance | Notes |
|---|---|---|---|
| nb_src_fluorescent_tube | 1 | 12 | one per 2-3 fixtures; randomise pitch 0.98-1.02 is NOT advised (mains locked) - randomise start time instead |
| nb_src_sodium_lamp_buzz | 2 | 18 | per streetlamp, place at lamp head |
| nb_src_server_rack | 1.5 | 15 | |
| nb_src_drip | 0.5 | 10 | |
| nb_src_vent_fan | 1 | 12 | |
| nb_src_transformer | 2 | 25 | |
| nb_src_bus_idle | 4 | 60 | Spread 90 at close range |
| nb_os_lamp_flicker_0x / lamp_pop | 1 | 20 | play on the lamp, sync light flicker to clip |
| nb_os_dog_bark_far_0x | 30 | 250 | already distant-processed; place 80-200 m away, every 40-120 s random |
| nb_os_metal_creak_0x | 5 | 60 | random emitters in walls/ceiling, every 25-90 s |
| nb_os_door_slam_far | 10 | 80 | |
| nb_os_bus_door | 2 | 30 | |

2D stereo one-shots: nb_os_train_far, nb_os_wind_gust_01/02, nb_os_power_out, nb_os_power_on (spatialBlend 0).
"""


def write_manifest():
    rows = []
    for name, (kind, fn, target, use) in ASSETS.items():
        ogg = os.path.join(OGG_DIR, name + '.ogg')
        if not os.path.exists(ogg):
            continue
        info = sf.info(os.path.join(WAV_DIR, name + '.wav'))
        I, P = measure(ogg)
        ch = 'stereo' if info.channels == 2 else 'mono'
        loop = 'yes' if kind in ('bed', 'src') else 'no'
        rows.append(f'| {name}.ogg | {use} | {info.frames / SR:.1f} s | {ch} | {loop} | {I} | {P} | '
                    f'synthesized by gen_ambience.py, original, CC0 dedication by project |')
    hdr = ('# Ambience - manifest\n\nGenerated by `tools/audio/gen_ambience.py` (fixed seeds, re-runnable). '
           'OGG Vorbis q5, 48 kHz. LUFS = integrated loudness, Peak = true peak, both from ffmpeg ebur128 on the OGG.\n\n'
           '| File | Meant for | Duration | Channels | Loop | LUFS | Peak dBTP | Source |\n|---|---|---|---|---|---|---|---|\n')
    with open(os.path.join(OGG_DIR, 'MANIFEST_ambience.md'), 'w') as f:
        f.write(hdr + '\n'.join(rows) + '\n' + UNITY_NOTES)


def main():
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    if '--manifest' not in sys.argv:
        names = args or list(ASSETS)
        with Pool(min(4, len(names))) as pool:
            for name, ch, dur, jump, ratio, note in pool.imap_unordered(render, names):
                print(f'{name:30s} ch={ch} {dur:5.1f}s seam={ratio:.2f} {note}', flush=True)
    write_manifest()
    print('manifest written')


if __name__ == '__main__':
    main()
