#!/usr/bin/env python3
"""
gen_scare.py - procedural SCARE + ROBOT sound effects for "Recursive Improvement".

Everything here is synthesized from scratch (noise, oscillators, modal/IIR resonator
banks, FM, stick-slip friction, synthetic convolution IRs). No samples are used.
Original work, dedicated to the public domain (CC0) by the project.

Usage:
    python3 tools/audio/gen_scare.py            # generate all WAV masters + OGGs + PNGs
    python3 tools/audio/gen_scare.py --only nb_scare_sting_01 nb_robot_run_02
    python3 tools/audio/gen_scare.py --manifest # (re)measure OGGs and write the manifest

Requires: numpy, scipy, soundfile, matplotlib (for PNGs), ffmpeg with libvorbis.
Seeds are fixed, so re-running produces identical audio.
"""
import argparse
import os
import re
import subprocess
import sys
import zlib
from multiprocessing import Pool

import numpy as np
import soundfile as sf
from scipy.signal import butter, sosfilt, lfilter, fftconvolve

SR = 48000
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT_SCARE = os.path.join(ROOT, "Assets", "NightBuild", "Audio", "Scare")
OUT_ROBOT = os.path.join(ROOT, "Assets", "NightBuild", "Audio", "Robot")
WAV_DIR = "/home/claude/audio_src/scare"
PNG_DIR = "/home/claude/audio_src/scare_png"

# ----------------------------------------------------------------------------------
# basic helpers
# ----------------------------------------------------------------------------------

def N(dur):
    return int(round(dur * SR))


def tt(n):
    return np.arange(n) / SR


def db(x):
    return 10 ** (x / 20.0)


def rng_for(name, k=0):
    return np.random.default_rng(zlib.crc32(name.encode()) + 7919 * k)


def filt(x, kind, f, order=2):
    nyq = SR / 2
    if kind in ("bp", "bs"):
        lo, hi = f
        hi = min(hi, nyq * 0.98)
        sos = butter(order, [lo / nyq, hi / nyq], btype="bandpass" if kind == "bp" else "bandstop", output="sos")
    else:
        sos = butter(order, min(f, nyq * 0.98) / nyq, btype="lowpass" if kind == "lp" else "highpass", output="sos")
    return sosfilt(sos, x, axis=0)


def place(buf, sig, t, gain=1.0):
    i = N(t)
    if i >= len(buf):
        return buf
    j = min(len(buf), i + len(sig))
    seg = np.array(sig[: j - i], dtype=float)
    m = min(96, len(seg) // 4)
    if m > 4:  # de-click truncated tails
        seg[-m:] *= np.linspace(1, 0, m) if seg.ndim == 1 else np.linspace(1, 0, m)[:, None]
    buf[i:j] += seg * gain
    return buf


def fade(x, fin=0.0, fout=0.005):
    x = x.copy()
    if fin > 0:
        n = N(fin)
        x[:n] *= np.linspace(0, 1, n) ** 2 if x.ndim == 1 else (np.linspace(0, 1, n) ** 2)[:, None]
    if fout > 0:
        n = min(N(fout), len(x))
        w = np.cos(np.linspace(0, np.pi / 2, n)) ** 2
        x[-n:] *= w if x.ndim == 1 else w[:, None]
    return x


def sat(x, drive=2.0):
    return np.tanh(drive * x) / np.tanh(drive)


def smooth_noise(n, rate_hz, rng):
    """Smoothed random curve in ~[-1,1] with given rough rate."""
    k = max(2, int(n / SR * rate_hz) + 2)
    pts = rng.uniform(-1, 1, k)
    xs = np.linspace(0, n, k)
    c = np.interp(np.arange(n), xs, pts)
    # cosine smoothing
    w = max(3, int(SR / max(rate_hz, 0.1) / 2))
    if w < n:
        ker = np.hanning(w)
        ker /= ker.sum()
        c = np.convolve(c, ker, mode="same")
    m = np.max(np.abs(c)) + 1e-9
    return c / m


def pink(n, rng):
    w = rng.standard_normal(n)
    b = [0.049922035, -0.095993537, 0.050612699, -0.004408786]
    a = [1, -2.494956002, 2.017265875, -0.522189400]
    p = lfilter(b, a, w)
    return p / (np.std(p) + 1e-9)


def brown(n, rng):
    b = np.cumsum(rng.standard_normal(n))
    b = filt(b, "hp", 15)
    return b / (np.std(b) + 1e-9)


def env_exp(n, attack, decay):
    t = tt(n)
    a = 1 - np.exp(-t / max(attack, 1e-5))
    return a * np.exp(-t / decay)


def adsr_curve(n, pts):
    """pts: list of (time, value) pairs, linear interpolation."""
    ts = np.array([p[0] for p in pts]) * SR
    vs = np.array([p[1] for p in pts])
    return np.interp(np.arange(n), ts, vs)


def phase_of(freq):
    return 2 * np.pi * np.cumsum(freq) / SR


# ----------------------------------------------------------------------------------
# resonators / modal synthesis
# ----------------------------------------------------------------------------------

def modal(exc, freqs, t60s, gains):
    """Bank of 2-pole resonators, impulse response r^n sin(wn)."""
    y = np.zeros(len(exc))
    for f, t60, g in zip(freqs, t60s, gains):
        if f >= SR * 0.47 or f <= 10:
            continue
        r = 10 ** (-3.0 / (max(t60, 1e-3) * SR))
        w = 2 * np.pi * f / SR
        y += g * lfilter([0, r * np.sin(w)], [1, -2 * r * np.cos(w), r * r], exc)
    return y


def metal_modes(f0, n, rng, kind="plate", spread=0.04):
    if kind == "plate":
        # roughly plate-like inharmonic distribution
        k = np.arange(1, n + 1)
        ratios = (k ** 1.35) * (1 + rng.uniform(-spread, spread, n))
        ratios[0] = 1.0
    elif kind == "bar":
        base = np.array([1.0, 2.756, 5.404, 8.933, 13.34, 18.64, 24.82, 31.87, 39.8, 48.6])
        ratios = np.concatenate([base, base[:n] * 1.0037 + 0.13])[:n]
        ratios = ratios * (1 + rng.uniform(-spread / 4, spread / 4, len(ratios)))
    elif kind == "tube":
        k = np.arange(1, n + 1)
        ratios = k * (1 + 0.012 * k) * (1 + rng.uniform(-spread / 3, spread / 3, n))
    else:  # dense random metal
        ratios = np.sort(np.concatenate([[1.0], rng.uniform(1.2, n * 1.3, n - 1)]))
    return f0 * ratios


def metal_hit(dur, f0, rng, n=14, kind="plate", t60=0.6, bright=4000, tilt=0.8, exc_ms=3.0, hi_damp=1.0):
    n_s = N(dur)
    freqs = metal_modes(f0, n, rng, kind)
    exc = np.zeros(n_s)
    m = max(2, N(exc_ms / 1000))
    exc[:m] = rng.standard_normal(m) * np.hanning(m)
    exc = filt(exc, "lp", bright)
    t60s = t60 / (1 + hi_damp * (freqs / f0 - 1) * 0.15) * rng.uniform(0.7, 1.3, len(freqs))
    gains = (f0 / freqs) ** tilt * rng.uniform(0.4, 1.0, len(freqs))
    y = modal(exc, freqs, t60s, gains)
    return y / (np.max(np.abs(y)) + 1e-9)


def click(rng, dur=0.04, lo=1500, hi=7000, n=6, t60=0.02):
    n_s = N(dur)
    freqs = np.sort(rng.uniform(lo, hi, n))
    exc = np.zeros(n_s)
    exc[:24] = rng.standard_normal(24) * np.hanning(24)
    y = modal(exc, freqs, t60 * rng.uniform(0.5, 1.5, n), rng.uniform(0.3, 1, n))
    y += 0.5 * filt(exc, "hp", 2000)
    return y / (np.max(np.abs(y)) + 1e-9)


def ratchet(rng, n_clicks=5, start=0.03, accel=0.8, f_lo=1800, f_hi=6500):
    total = start * n_clicks + 0.06
    out = np.zeros(N(total + 0.05))
    t = 0.0
    iv = start
    for i in range(n_clicks):
        c = click(rng, 0.04, f_lo, f_hi, 6, 0.015)
        place(out, c, t, rng.uniform(0.6, 1.0))
        t += iv
        iv *= accel
    return out


def tv_bp(x, f, q, block=128):
    """Time-varying constant-peak band-pass (RBJ), coefficients updated per block."""
    f = np.broadcast_to(np.asarray(f, dtype=float), x.shape) if np.ndim(f) else np.full(len(x), float(f))
    q = np.broadcast_to(np.asarray(q, dtype=float), x.shape) if np.ndim(q) else np.full(len(x), float(q))
    y = np.zeros_like(x)
    zi = np.zeros(2)
    for i in range(0, len(x), block):
        fc = min(max(f[i], 20.0), SR * 0.45)
        w = 2 * np.pi * fc / SR
        al = np.sin(w) / (2 * q[i])
        a0 = 1 + al
        b = np.array([al, 0, -al]) / a0
        a = np.array([1, -2 * np.cos(w) / a0, (1 - al) / a0])
        y[i:i + block], zi = lfilter(b, a, x[i:i + block], zi=zi)
    return y


VOWELS = {
    "a": ((800, 1150, 2900, 3900), (1.0, 0.5, 0.25, 0.1)),
    "e": ((450, 2000, 2650, 3800), (1.0, 0.45, 0.3, 0.12)),
    "i": ((300, 2500, 3300, 4000), (1.0, 0.3, 0.25, 0.12)),
    "o": ((450, 800, 2830, 3800), (1.0, 0.6, 0.15, 0.08)),
    "u": ((330, 700, 2500, 3500), (1.0, 0.35, 0.1, 0.05)),
    "ae": ((900, 1700, 2700, 3900), (1.0, 0.6, 0.3, 0.1)),
}


def formant_path(n, seq, times, scale=1.0):
    """Interpolated formant tracks. seq: vowel keys, times: seconds of each target."""
    fs = np.array([VOWELS[v][0] for v in seq], dtype=float) * scale
    gs = np.array([VOWELS[v][1] for v in seq], dtype=float)
    ts = np.array(times) * SR
    idx = np.arange(n)
    F = np.stack([np.interp(idx, ts, fs[:, k]) for k in range(4)])
    G = np.stack([np.interp(idx, ts, gs[:, k]) for k in range(4)])
    return F, G


def formant_filter(src, F, G, qs=(8, 10, 12, 12)):
    y = np.zeros_like(src)
    for k in range(F.shape[0]):
        y += G[k] * tv_bp(src, F[k], qs[k])
    return y


# ----------------------------------------------------------------------------------
# impulse responses / convolution
# ----------------------------------------------------------------------------------

def room_ir(rt60, rng, dur=None, bright=6000, dark_tail=1500, er=12, er_span=0.06, predelay=0.004):
    dur = dur or rt60 * 1.1
    n = N(dur)
    t = tt(n)
    noise = rng.standard_normal(n)
    # frequency-dependent decay: bright part decays faster
    hi = filt(noise, "hp", dark_tail) * np.exp(-6.9 * t / (rt60 * 0.55))
    lo = filt(noise, "lp", dark_tail) * np.exp(-6.9 * t / rt60)
    ir = filt(hi + lo, "lp", bright)
    ir *= 1 - np.exp(-t / 0.012)  # build-up
    # early reflections
    for _ in range(er):
        d = predelay + rng.uniform(0, er_span)
        i = N(d)
        if i < n:
            ir[i] += rng.uniform(-1, 1) * 6 * np.exp(-d / 0.05)
    ir[0] = 0
    return ir / (np.sqrt(np.sum(ir ** 2)) + 1e-9)


def plate_ir(rt60, rng, dur=None):
    dur = dur or rt60 * 1.1
    n = N(dur)
    t = tt(n)
    noise = rng.standard_normal(n)
    ir = filt(noise, "hp", 300) * np.exp(-6.9 * t / rt60)
    # add metallic coloration (dense resonances)
    freqs = np.sort(rng.uniform(400, 9000, 40))
    ir = 0.6 * ir + 0.4 * modal(ir * 0.05, freqs, np.full(40, rt60 * 0.5), np.ones(40)) * 3
    ir *= 1 - np.exp(-t / 0.003)
    return ir / (np.sqrt(np.sum(ir ** 2)) + 1e-9)


def conv(x, ir, wet=0.3, dry=1.0, wet_hp=150):
    y = fftconvolve(x, ir)[: len(x)]
    if wet_hp:
        y = filt(y, "hp", wet_hp)
    return dry * x + wet * y


def conv_st(x, irL, irR, wet=0.3, dry=1.0, wet_hp=150):
    """Mono in -> stereo out (decorrelated IRs)."""
    yl = fftconvolve(x, irL)[: len(x)]
    yr = fftconvolve(x, irR)[: len(x)]
    if wet_hp:
        yl, yr = filt(yl, "hp", wet_hp), filt(yr, "hp", wet_hp)
    return np.stack([dry * x + wet * yl, dry * x + wet * yr], axis=1)


def bus_mix(hi, sub, hi_ceiling=-1.5, sub_peak=-4.0, drive=1.4, final=-0.3, punch_at=0.0, body_db=-3.0, env_pts=None):
    """Split-band master: dense limited high bus + separately levelled sub, then glue limiter.
    After the hit (punch_at) the body is pulled down body_db so the transient stands out."""
    hi = filt(hi, "hp", 70)
    hi = sat(hi / (np.max(np.abs(hi)) + 1e-12) * drive, 1.2)
    hi = limiter(peak_norm(hi, 3.0), hi_ceiling)
    if punch_at is not None:
        n = len(hi)
        b = db(body_db)
        e = adsr_curve(n, [(0, 1), (punch_at + 0.07, 1), (punch_at + 0.35, b), (n / SR + 1, b)])
        hi = hi * (e[:, None] if hi.ndim == 2 else e)
    if env_pts is not None:
        e = adsr_curve(len(hi), env_pts)
        hi = hi * (e[:, None] if hi.ndim == 2 else e)
    sub = filt(filt(sub, "hp", 24), "lp", 160)
    sub = peak_norm(sub, sub_peak)
    mix = hi + (sub[:, None] if hi.ndim == 2 else sub)
    mix = sat(mix * 1.1, 1.05)
    return limiter(peak_norm(mix, 1.0), final)


# ----------------------------------------------------------------------------------
# dynamics / normalisation / loudness
# ----------------------------------------------------------------------------------

def limiter(x, ceiling_db=-0.3, look=0.0015, release=0.08):
    """Look-ahead peak limiter (stereo-linked)."""
    mono = np.max(np.abs(x), axis=1) if x.ndim == 2 else np.abs(x)
    c = db(ceiling_db)
    g_target = np.minimum(1.0, c / (mono + 1e-12))
    la = N(look)
    from scipy.ndimage import minimum_filter1d
    g_min = minimum_filter1d(g_target, size=2 * la + 1, origin=0)
    # release smoothing (asymmetric): instant attack, exp release
    rel = np.exp(-1.0 / (release * SR))
    g = np.empty_like(g_min)
    cur = 1.0
    for i in range(len(g_min)):
        v = g_min[i]
        cur = v if v < cur else v + (cur - v) * rel
        g[i] = cur
    # smooth the attack a bit (moving average over look-ahead)
    ker = np.ones(la) / la
    g = np.minimum(np.convolve(g, ker, mode="same"), g_target + 1.0)
    y = x * (g[:, None] if x.ndim == 2 else g)
    return np.clip(y, -c, c)


def peak_norm(x, peak_db):
    return x * db(peak_db) / (np.max(np.abs(x)) + 1e-12)


def _kweight(x):
    b1 = [1.53512485958697, -2.69169618940638, 1.19839281085285]
    a1 = [1.0, -1.69065929318241, 0.73248077421585]
    b2 = [1.0, -2.0, 1.0]
    a2 = [1.0, -1.99004745483398, 0.99007225036621]
    return lfilter(b2, a2, lfilter(b1, a1, x, axis=0), axis=0)


def lufs_short_max(x):
    xs = x if x.ndim == 2 else x[:, None]
    k = _kweight(xs)
    pw = np.sum(k ** 2, axis=1)
    w = N(3.0)
    pad = np.concatenate([np.zeros(w), pw, np.zeros(w)])
    cs = np.cumsum(pad)
    ms = (cs[w:] - cs[:-w]) / w
    ms = ms[ms > 0]
    return -0.691 + 10 * np.log10(np.max(ms) + 1e-20)


def lufs_int(x):
    """Ungated integrated loudness (fine for short dense one-shots), 400 ms abs-gate at -70."""
    xs = x if x.ndim == 2 else x[:, None]
    pw = np.sum(_kweight(xs) ** 2, axis=1)
    w = N(0.4)
    blocks = [pw[i:i + w].mean() for i in range(0, max(1, len(pw) - w + 1), w // 4)]
    blocks = np.array([b for b in blocks if -0.691 + 10 * np.log10(b + 1e-20) > -70])
    if len(blocks) == 0:
        return -70.0
    g = -0.691 + 10 * np.log10(blocks.mean())
    blocks = blocks[-0.691 + 10 * np.log10(blocks + 1e-20) > g - 10]
    return -0.691 + 10 * np.log10(blocks.mean())


def norm_int(x, target, max_peak=-1.0):
    x = x * db(target - lufs_int(x))
    pk = 20 * np.log10(np.max(np.abs(x)) + 1e-12)
    if pk > max_peak:
        x = x * db(max_peak - pk)
    return x


def norm_short(x, target=-30.0):
    for _ in range(3):
        x = x * db(target - lufs_short_max(x))
    return x


def stereo(L, R):
    return np.stack([L, R], axis=1)


def widen(mid, sideL, sideR, width=0.5):
    return stereo(mid + width * sideL, mid + width * sideR)


# ----------------------------------------------------------------------------------
# periodic helpers for seamless loops
# ----------------------------------------------------------------------------------

def periodic_curve(L, cycles_max, rng, reps=3):
    """Random smooth curve periodic in L samples, tiled reps times, ~[-1,1]."""
    t = np.arange(L) / L
    c = np.zeros(L)
    for k in range(1, cycles_max + 1):
        c += rng.standard_normal() / k * np.sin(2 * np.pi * k * t + rng.uniform(0, 2 * np.pi))
    c /= np.max(np.abs(c)) + 1e-9
    return np.tile(c, reps)


def periodic_phase(freq_one_period, reps=3):
    """Phase whose increment over one period is an integer number of cycles."""
    d = 2 * np.pi * freq_one_period / SR
    tot = d.sum()
    cyc = max(1, round(tot / (2 * np.pi)))
    d *= cyc * 2 * np.pi / tot
    return np.cumsum(np.tile(d, reps))


def take_middle(x3, L):
    return x3[L:2 * L].copy()


def loop_check(x3, L):
    """Return (max |period2 - period3| , boundary jump ratio)."""
    a = x3[L:2 * L]
    b = x3[2 * L:3 * L] if len(x3) >= 3 * L else a
    diff = float(np.max(np.abs(a - b)))
    mid = a
    jump = np.abs(mid[0] - mid[-1])
    typ = np.median(np.abs(np.diff(mid, axis=0))) + 1e-12
    return diff, float(np.max(jump / typ))


def circ_place(buf, sig, i0, L):
    """Add sig into a 1-period buffer of length L, wrapping around."""
    n = len(sig)
    idx = (i0 + np.arange(n)) % L
    np.add.at(buf, idx, sig) if buf.ndim == 1 else np.add.at(buf, idx, sig)
    return buf


# ----------------------------------------------------------------------------------
# sound building blocks
# ----------------------------------------------------------------------------------

def sub_boom(dur, rng, f0=65, f1=30, pdecay=0.12, decay=1.2, drive=1.8, click_amt=0.4, body=0.5, fast=None, tail=0.4):
    n = N(dur)
    t = tt(n)
    f = f1 + (f0 - f1) * np.exp(-t / pdecay)
    ae = np.exp(-t / decay) if fast is None else (1 - tail) * np.exp(-t / fast) + tail * np.exp(-t / decay)
    y = np.sin(phase_of(f)) * (1 - np.exp(-t / 0.0015)) * ae
    y = sat(y, drive)
    nb = rng.standard_normal(n)
    y += body * filt(nb, "lp", 180, 4) * np.exp(-t / 0.18) * 0.6
    cl = filt(nb, "hp", 2500) * np.exp(-t / 0.004)
    y += click_amt * cl
    return y


def impact_slam(dur, rng, f0=140, t60=1.2, bright=7000):
    """Big metal door/plate slam: plate modes + noise crack."""
    y = metal_hit(dur, f0, rng, n=22, kind="plate", t60=t60, bright=bright, tilt=0.6)
    n = N(dur)
    t = tt(n)
    crack = filt(rng.standard_normal(n), "bp", (1500, 12000)) * np.exp(-t / 0.012)
    return y + 0.8 * crack


def stick_slip(n, rate, rng, jitter=0.25, amp_jit=0.5):
    """Pulse train with per-sample rate curve (Hz); friction stick-slip excitation."""
    exc = np.zeros(n)
    i = 0.0
    while True:
        r = rate[min(int(i), n - 1)]
        if r <= 0.5:
            i += SR * 0.01
        else:
            i += SR / r * (1 + rng.uniform(-jitter, jitter))
        ii = int(i)
        if ii >= n:
            break
        if r > 0.5:
            exc[ii] += 1 + rng.uniform(-amp_jit, amp_jit)
    # each slip is a tiny burst, not a dirac
    k = np.hanning(7)
    return np.convolve(exc, k, mode="same")


def metal_screech(dur, rng, fc0=2200, fc1=3400, rate0=300, rate1=700, squeal=1.0, scrape=1.0, wob=0.12):
    n = N(dur)
    t = tt(n)
    u = t / dur
    # stick-slip scrape through high modal bank
    rate = (rate0 + (rate1 - rate0) * u) * (1 + 0.3 * smooth_noise(n, 8, rng))
    exc = stick_slip(n, rate, rng, jitter=0.35)
    freqs = np.sort(rng.uniform(700, 9500, 28))
    sc = modal(exc, freqs, rng.uniform(0.04, 0.35, 28), rng.uniform(0.3, 1.0, 28) * (1500 / freqs) ** 0.3)
    sc /= np.max(np.abs(sc)) + 1e-9
    # squeal: chaotic FM friction tones
    sq = np.zeros(n)
    for k in range(3):
        base = (fc0 + (fc1 - fc0) * u) * (1 + 0.18 * k * rng.uniform(0.8, 1.2))
        fc = base * (1 + wob * smooth_noise(n, 5 + 3 * k, rng) + 0.02 * np.sin(2 * np.pi * rng.uniform(6, 11) * t))
        fm = fc * rng.choice([1.414, 0.707, 1.618, 2.31])
        idx = 1.5 + 2.5 * (0.5 + 0.5 * smooth_noise(n, 3, rng))
        s = np.sin(phase_of(fc) + idx * np.sin(phase_of(fm)))
        am = np.clip(0.6 + 0.6 * smooth_noise(n, 14, rng), 0, 1)
        sq += s * am / (k + 1)
    sq = sat(sq * 1.5, 2.0)
    hiss = tv_bp(rng.standard_normal(n), fc0 * 0.8 + (fc1 - fc0) * u, 3)
    y = scrape * sc + squeal * 0.55 * sq + 0.35 * hiss / (np.std(hiss) * 4 + 1e-9)
    return y


def glottal(n, f0, rng, jitter=0.03, vib_rate=7, vib_depth=0.03, sub=0.4, shimmer=0.15):
    t = tt(n)
    f = f0 * (1 + jitter * smooth_noise(n, 30, rng) + vib_depth * np.sin(2 * np.pi * vib_rate * t))
    ph = phase_of(f)
    frac = (ph / (2 * np.pi)) % 1.0
    src = (1 - frac) ** 3 - 0.25  # sharp-closure pulse
    src += 0.5 * (2 * frac - 1)
    # subharmonic / period doubling roughness
    src *= 1 + sub * np.sign(np.sin(ph / 2))
    src *= 1 + shimmer * smooth_noise(n, 40, rng)
    return src - np.mean(src), ph


def scream(dur, rng, f0_pts, vowels, vtimes, fscale=1.25, noise_mix=0.6, drive=4.0, growl=0.5, ring=0.25):
    n = N(dur)
    t = tt(n)
    f0 = adsr_curve(n, f0_pts)
    src, ph = glottal(n, f0, rng, jitter=0.05, vib_rate=rng.uniform(6, 11), vib_depth=0.04, sub=0.5)
    nz = rng.standard_normal(n)
    pulsed = nz * (0.4 + 0.6 * np.clip(np.sin(ph), 0, 1))  # aspiration modulated by glottis
    exc = (1 - noise_mix) * src / (np.std(src) + 1e-9) + noise_mix * pulsed
    F, G = formant_path(n, vowels, vtimes, fscale)
    y = formant_filter(exc, F, G, qs=(6, 9, 11, 11))
    # growl: octave-down source through lower formants
    if growl > 0:
        src2, ph2 = glottal(n, f0 * 0.5, rng, jitter=0.08, vib_rate=4, vib_depth=0.02, sub=0.8)
        ex2 = 0.5 * src2 / (np.std(src2) + 1e-9) + 0.5 * rng.standard_normal(n) * (0.3 + 0.7 * np.clip(np.sin(ph2), 0, 1))
        F2, G2 = formant_path(n, vowels, vtimes, fscale * 0.7)
        y += growl * formant_filter(ex2, F2, G2, qs=(5, 7, 9, 9))
    y /= np.std(y) + 1e-9
    y = sat(y * 0.35 * drive, 1.0)
    if ring > 0:
        y = (1 - ring) * y + ring * y * np.sin(2 * np.pi * rng.uniform(31, 47) * t)
    return filt(y, "hp", 120)


def servo(dur, rng, f_pts, grind=0.6, whine=0.5, buzz=1.0, teeth=12, body_lo=500):
    """Motor/gearbox whine. f_pts: (time, rotation-ish Hz) pairs (~60-400 Hz)."""
    n = N(dur)
    t = tt(n)
    f = adsr_curve(n, f_pts) * (1 + 0.015 * smooth_noise(n, 25, rng))
    ph = phase_of(f)
    # buzzy PWM motor: harmonic-rich wave
    saw = ((ph / (2 * np.pi)) % 1.0) * 2 - 1
    sq = np.sign(np.sin(ph)) * 0.5
    bz = 0.6 * saw + 0.4 * sq
    bz = filt(bz, "bp", (body_lo, 5000))
    freqs = np.array([780, 1350, 2100, 3050, 4300]) * rng.uniform(0.85, 1.15, 5)
    bz = 0.5 * bz + modal(bz * 0.05, freqs, rng.uniform(0.01, 0.03, 5), np.ones(5)) * 2.0
    # gear whine (integer multiple of rotation)
    wh = np.sin(teeth * ph) + 0.4 * np.sin(2 * teeth * ph + 0.3) + 0.2 * np.sin(3 * teeth * ph)
    # grind: tooth impacts on noise
    tooth = np.abs(np.sin(teeth * ph / 2)) ** 6
    gr = filt(rng.standard_normal(n), "bp", (1200, 7000)) * (0.2 + tooth) * (0.6 + 0.4 * smooth_noise(n, 30, rng))
    y = buzz * bz / (np.std(bz) + 1e-9) + whine * 0.6 * wh + grind * gr / (np.std(gr) + 1e-9)
    return sat(y * 0.35, 1.5)


def crunch(dur, rng, density=500, lo=600, hi=9000, thump=1.0, clang_f0=260):
    """Bite / crunch: dense granular crackle + jaw clang + low thump."""
    n = N(dur)
    t = tt(n)
    y = np.zeros(n)
    k = int(density * dur)
    times = np.sort(rng.beta(1.2, 3.0, k) * dur)
    for tm in times:
        c = click(rng, 0.02, lo, hi, 4, rng.uniform(0.004, 0.015))
        place(y, c, tm, rng.uniform(0.2, 1.0) * np.exp(-tm / (dur * 0.45)))
    snap = filt(rng.standard_normal(n), "bp", (300, 4000)) * np.exp(-t / 0.03)
    y = y / (np.max(np.abs(y)) + 1e-9) + 0.7 * snap
    if clang_f0:
        y += 0.8 * metal_hit(dur, clang_f0, rng, n=12, kind="plate", t60=0.35, bright=6000)
    if thump:
        y += thump * sub_boom(dur, rng, 110, 50, 0.03, 0.09, 2.0, 0.3, 0.6)
    return y


def hiss(dur, rng, lo=2000, hi=9000, a=0.01, d=0.15):
    n = N(dur)
    return filt(rng.standard_normal(n), "bp", (lo, hi)) * env_exp(n, a, d)


# ----------------------------------------------------------------------------------
# SOUND DEFINITIONS   each returns (audio, purpose); audio mono (n,) or stereo (n,2)
# ----------------------------------------------------------------------------------

def jaw_servo_bite(rng, dur=0.6, f_hi=1.0):
    y = np.zeros(N(dur))
    s = servo(0.16, rng, [(0, 180 * f_hi), (0.12, 520 * f_hi), (0.16, 600 * f_hi)], grind=1.0, whine=0.8)
    place(y, fade(s, 0.003, 0.01), 0.0, 0.8)
    place(y, crunch(dur - 0.12, rng, density=700, clang_f0=rng.uniform(220, 320)), 0.12, 1.0)
    return y


def st_from_layers(mid, L, R, width=0.6):
    return stereo(mid + width * L, mid + width * R)


def make_sting(name, kind):
    rng = rng_for(name)
    dur = {"shriek": 2.3, "mech": 2.2, "scream": 2.5}[kind]
    n = N(dur)
    t = tt(n)
    irL, irR = plate_ir(1.8, rng), plate_ir(1.8, rng)
    rL, rR = room_ir(1.4, rng), room_ir(1.4, rng)
    boom = sub_boom(dur, rng, *{"shriek": (62, 32), "mech": (55, 29), "scream": (48, 30)}[kind],
                    pdecay=0.14, decay=1.3, drive=2.5, click_amt=0.0, fast=0.18, tail=0.35)
    slam = impact_slam(dur, rng, rng.uniform(110, 170), t60=1.0)
    hitL = conv(slam, rL, 0.5) ; hitR = conv(slam, rR, 0.5)
    env_main = adsr_curve(n, [(0, 1), (0.9, 0.9), (1.5, 0.35), (dur, 0)])
    if kind == "shriek":
        scr = [metal_screech(dur, rng_for(name, c), 2400, 3900, 350, 900, squeal=1.3, scrape=0.8, wob=0.15) * env_main
               for c in (1, 2, 3)]
        scr = [s / np.max(np.abs(s)) for s in scr]
        scm = st_from_layers(scr[0], scr[1], scr[2], 0.7)
        scr_lo = metal_screech(dur, rng, 900, 1500, 120, 260, squeal=0.7, scrape=1.0) * env_main
        voice = scream(dur, rng, [(0, 900), (0.3, 1300), (1.2, 1100), (dur, 600)], ["ae", "i", "e"], [0, 0.4, dur],
                       fscale=1.4, noise_mix=0.7, drive=5, growl=0.0, ring=0.3) * env_main
        bite = jaw_servo_bite(rng_for(name, 9), 0.7)
        mid = 0.45 * scr_lo / np.max(np.abs(scr_lo)) + 0.35 * voice / np.max(np.abs(voice))
        mix = 0.8 * scm + mid[:, None]
        mix += 0.7 * stereo(hitL, hitR) / np.max(np.abs(hitL))
        bb = np.zeros(n); place(bb, bite, 0.05)
        mix += 0.6 * conv_st(bb, rL, rR, 0.3)
    elif kind == "mech":
        mix = np.zeros((n, 2))
        # chattering jaw: rapid gated servo snarl
        for ch in range(2):
            r2 = rng_for(name, 10 + ch)
            sv = servo(dur, r2, [(0, 220), (0.2, 480), (0.7, 380), (1.3, 520), (dur, 160)], grind=1.6, whine=0.9, teeth=9)
            sv2 = servo(dur, r2, [(0, 90), (0.5, 140), (dur, 70)], grind=1.2, whine=0.3, teeth=17, body_lo=200)
            gate = (0.5 + 0.5 * np.sign(np.sin(2 * np.pi * (14 + 5 * smooth_noise(n, 2, r2)) * t))) * 0.7 + 0.3
            gate = filt(gate, "lp", 300)
            mix[:, ch] += (0.9 * sv * gate + 0.6 * sv2) * env_main
        mix /= np.max(np.abs(mix))
        scr = metal_screech(dur, rng, 1100, 1900, 180, 420, squeal=0.8, scrape=1.4, wob=0.2) * env_main
        bites = np.zeros(n)
        for k, tm in enumerate([0.0, 0.42, 0.85, 1.25]):
            c = crunch(0.7, rng_for(name, 20 + k), density=900, clang_f0=rng.uniform(200, 340))
            place(bites, c / np.max(np.abs(c)), tm, [1.0, 0.8, 0.85, 0.7][k])
        mix = 0.55 * mix + (0.35 * scr / np.max(np.abs(scr)))[:, None]
        mix += 0.75 * conv_st(bites, rL, rR, 0.35)
        mix += 0.6 * stereo(hitL, hitR) / np.max(np.abs(hitL))
    else:  # inhuman scream
        vL = scream(dur, rng_for(name, 1), [(0, 520), (0.15, 780), (0.9, 700), (1.6, 520), (dur, 330)],
                    ["a", "ae", "e", "a", "o"], [0, 0.2, 0.7, 1.4, dur], fscale=1.3, noise_mix=0.75, drive=6, growl=0.7, ring=0.35)
        vR = scream(dur, rng_for(name, 2), [(0, 530), (0.15, 800), (0.9, 690), (1.6, 510), (dur, 320)],
                    ["a", "ae", "e", "a", "o"], [0, 0.2, 0.7, 1.4, dur], fscale=1.32, noise_mix=0.75, drive=6, growl=0.7, ring=0.35)
        vm = scream(dur, rng_for(name, 3), [(0, 260), (0.2, 390), (1.2, 330), (dur, 160)],
                    ["o", "a", "a", "u"], [0, 0.3, 1.2, dur], fscale=0.9, noise_mix=0.5, drive=8, growl=1.0, ring=0.2)
        envv = adsr_curve(n, [(0, 0.85), (0.08, 1), (1.3, 0.8), (1.9, 0.25), (dur, 0)])
        vL, vR, vm = (v / np.max(np.abs(v)) * envv for v in (vL, vR, vm))
        scr = metal_screech(dur, rng, 2000, 2800, 250, 500, squeal=1.0, scrape=0.7) * env_main
        bite = jaw_servo_bite(rng_for(name, 9), 0.7, 1.2)
        mix = stereo(vL, vR) * 0.75 + (0.5 * vm + 0.25 * scr / np.max(np.abs(scr)))[:, None]
        mix = 0.8 * mix + 0.25 * stereo(fftconvolve(vL, irL)[:n], fftconvolve(vR, irR)[:n]) * 0.4
        bb = np.zeros(n); place(bb, bite, 0.0)
        mix += 0.6 * conv_st(bb, rL, rR, 0.3)
        mix += 0.55 * stereo(hitL, hitR) / np.max(np.abs(hitL))
    # plate reverb glue on the whole thing
    m = mix.mean(axis=1)
    mix += 0.12 * stereo(fftconvolve(m, irL)[:n], fftconvolve(m, irR)[:n])
    mix = bus_mix(mix, boom, hi_ceiling=-1.5, sub_peak=-3.5, drive=1.5)
    mix = fade(mix, 0, 0.25)
    return peak_norm(mix, -0.3)


def s_sting_01(name):
    return make_sting(name, "shriek"), "Big screamer #1: shrieking metal scream + sub boom + jaw-servo bite"


def s_sting_02(name):
    return make_sting(name, "mech"), "Big screamer #2: crunchy mechanical chattering jaws, grinding servos, sub boom"


def s_sting_03(name):
    return make_sting(name, "scream"), "Big screamer #3: distorted inhuman formant scream + growl + sub boom + bite"


def s_kill(name):
    rng = rng_for(name)
    dur = 1.8
    n = N(dur)
    t = tt(n)
    rL, rR = room_ir(1.1, rng), room_ir(1.1, rng)
    attack = np.zeros(n)
    # 0.00 servo snap
    snap = servo(0.12, rng, [(0, 200), (0.1, 700), (0.12, 760)], grind=1.4, whine=1.0)
    place(attack, fade(snap, 0.001, 0.01) / np.max(np.abs(snap)), 0.0, 0.9)
    place(attack, ratchet(rng, 4, 0.018, 0.85), 0.07, 0.7)
    # 0.08 jaw open: slow creaky servo + hiss
    jo = servo(0.3, rng, [(0, 110), (0.3, 260)], grind=1.2, whine=0.5, teeth=15)
    ss = modal(stick_slip(N(0.3), np.linspace(40, 120, N(0.3)), rng), [620, 1350, 2240], [0.08, 0.06, 0.05], [1, .7, .5])
    place(attack, fade(jo / np.max(np.abs(jo)) + 0.5 * ss / np.max(np.abs(ss)), 0.02, 0.03), 0.09, 0.6)
    place(attack, hiss(0.3, rng, 3000, 10000, 0.02, 0.1), 0.1, 0.25)
    # 0.25 roar-screech
    rs_d = 0.75
    nn = N(rs_d)
    er = adsr_curve(nn, [(0, 0.7), (0.05, 1), (0.6, 0.9), (rs_d, 0.6)])
    roar = scream(rs_d, rng, [(0, 190), (0.15, 300), (rs_d, 240)], ["a", "ae", "a"], [0, 0.3, rs_d],
                  fscale=0.95, noise_mix=0.55, drive=9, growl=1.0, ring=0.3) * er
    scr = metal_screech(rs_d, rng, 2600, 3600, 300, 800, squeal=1.3) * er
    hi_scream = scream(rs_d, rng, [(0, 700), (0.2, 1100), (rs_d, 950)], ["ae", "i"], [0, rs_d], fscale=1.5,
                       noise_mix=0.8, drive=6, growl=0, ring=0.4) * er
    rr = roar / np.max(np.abs(roar)) + 0.7 * scr / np.max(np.abs(scr)) + 0.45 * hi_scream / np.max(np.abs(hi_scream))
    place(attack, rr, 0.25, 1.0)
    subb = np.zeros(n)
    place(subb, sub_boom(1.0, rng, 60, 30, 0.12, 0.8, 2.5, 0.0, fast=0.15, tail=0.35), 0.25, 1.0)
    place(subb, sub_boom(0.3, rng, 90, 45, 0.03, 0.12, 2.5, 0.0), 0.95, 0.9)
    place(attack, filt(rng.standard_normal(N(0.01)), "hp", 2500) * np.hanning(N(0.01)), 0.25, 1.0)
    # 0.95 crunch
    cr = crunch(0.25, rng, density=1600, thump=1.4, clang_f0=240)
    place(attack, cr / np.max(np.abs(cr)), 0.95, 1.3)
    cut = 1.15
    ci = N(cut)
    st = conv_st(attack, rL, rR, 0.35)
    st[:, 1] = 0.85 * st[:, 1] + 0.15 * np.roll(attack, N(0.011))
    st = bus_mix(st, subb, hi_ceiling=-1.5, sub_peak=-4.0, drive=1.5, punch_at=None,
                 env_pts=[(0, 0.55), (0.245, 0.55), (0.255, 1.0), (0.9, 0.8), (0.95, 1.0), (2.0, 1.0)])
    g = np.ones(n)
    g[ci:ci + N(0.006)] = np.linspace(1, 0, N(0.006))
    g[ci + N(0.006):] = 0
    st *= g[:, None]
    # tail: low ringing drone + tinnitus
    tn = n - ci
    tl = tt(tn)
    e = (1 - np.exp(-tl / 0.03)) * np.exp(-tl / 0.9)
    drone = np.stack([np.sin(2 * np.pi * 44 * tl) + 0.3 * np.sin(2 * np.pi * 88.3 * tl),
                      np.sin(2 * np.pi * 46.5 * tl) + 0.3 * np.sin(2 * np.pi * 93 * tl)], 1)
    ring_ = np.stack([tv_bp(rng.standard_normal(tn), 5200, 400) * 6 + 0.4 * np.sin(2 * np.pi * 5200 * tl),
                      tv_bp(rng.standard_normal(tn), 5235, 400) * 6 + 0.4 * np.sin(2 * np.pi * 5235 * tl)], 1)
    rumble = filt(rng.standard_normal((tn, 2)), "lp", 150) * 0.6
    tail = (0.5 * drone + 0.08 * ring_ + 0.25 * rumble) * e[:, None]
    st[ci:] += db(-12) * tail / np.max(np.abs(tail))
    st = fade(st, 0, 0.1)
    return peak_norm(st, -0.3), "Kill: servo snap, jaw open, roar-screech, crunch, hard cut to ringing drone (tinnitus)"


def s_false_01(name):
    rng = rng_for(name)
    dur = 3.5
    n = N(dur)
    y = np.zeros(n)
    place(y, metal_hit(2.5, 165, rng, n=18, kind="tube", t60=1.4, bright=3500), 0.02, 1.0)
    place(y, metal_hit(1.5, 240, rng, n=12, kind="plate", t60=0.6, bright=2500), 0.45, 0.35)
    y = filt(y, "lp", 2800)
    ir = room_ir(2.6, rng, dur=3.0, bright=3000, dark_tail=800, er=20, er_span=0.12, predelay=0.03)
    y = 0.35 * y + 1.0 * fftconvolve(y, ir)[:n]
    y = filt(y, "hp", 60)
    return fade(norm_short(y, -30), 0, 0.3), "False alarm: distant metal clank in a big concrete hall"


def s_false_02(name):
    rng = rng_for(name)
    dur = 3.2
    n = N(dur)
    cn = N(2.4)
    rate = adsr_curve(cn, [(0, 10), (0.4, 35), (1.0, 70), (1.5, 40), (2.0, 18), (2.4, 8)]) * (1 + 0.25 * smooth_noise(cn, 6, rng))
    exc = stick_slip(cn, rate, rng, jitter=0.3)
    wood = modal(exc, [175, 310, 520, 880, 1420], [0.05, 0.04, 0.03, 0.025, 0.02], [1, .8, .6, .4, .25])
    hinge = modal(exc, [1180, 1730, 2390, 3150], [0.12, 0.1, 0.08, 0.06], [1, .8, .5, .3])
    # friction squeal component following rate
    sq = np.sin(phase_of(900 + 6 * rate) + 1.2 * np.sin(phase_of(1350 + 6 * rate))) * np.clip(smooth_noise(cn, 3, rng), 0, 1)
    c = wood / np.max(np.abs(wood)) + 0.6 * hinge / np.max(np.abs(hinge)) + 0.15 * sq
    c *= adsr_curve(cn, [(0, 0), (0.15, 1), (2.1, 0.9), (2.4, 0)])
    y = np.zeros(n)
    place(y, c, 0.0)
    ir = room_ir(1.7, rng, bright=4000, dark_tail=1000, er=16, er_span=0.08, predelay=0.015)
    y = filt(y, "lp", 4500)
    y = 0.6 * y + 0.8 * fftconvolve(y, ir)[:n]
    return fade(norm_short(filt(y, "hp", 80), -30), 0, 0.3), "False alarm: slow door creak somewhere nearby"


def s_false_03(name):
    rng = rng_for(name)
    dur = 3.6
    n = N(dur)
    y = np.zeros(n)
    f0 = 430
    bounce_t = [0.0, 0.30, 0.52, 0.68, 0.79, 0.86]
    amps = [1.0, 0.55, 0.38, 0.25, 0.16, 0.1]
    for k, (tm, a) in enumerate(zip(bounce_t, amps)):
        h = metal_hit(1.2, f0 * rng.uniform(0.995, 1.005), rng_for(name, k), n=10, kind="tube", t60=0.7, bright=6000 - 600 * k)
        place(y, h, tm, a)
        place(y, filt(rng.standard_normal(N(0.02)), "bp", (200, 2000)) * np.hanning(N(0.02)), tm, a * 0.6)
    # rolling
    rn = N(1.9)
    rt_ = tt(rn)
    rate = 9 * np.exp(-rt_ / 1.4) + 2
    bumps = np.abs(np.sin(phase_of(rate) / 2)) ** 10
    rexc = rng.standard_normal(rn) * (0.15 + bumps) * 0.03 * adsr_curve(rn, [(0, 1), (1.5, 0.6), (1.9, 0)])
    rexc = rng.standard_normal(rn) * (0.05 + bumps) * 0.03 * adsr_curve(rn, [(0, 1), (1.5, 0.6), (1.9, 0)])
    roll = modal(rexc, metal_modes(f0, 10, rng, "tube"), np.full(10, 0.18), (1 / np.arange(1, 11)) ** 0.7)
    roll /= np.max(np.abs(roll)) + 1e-9
    roll += 0.6 * filt(rng.standard_normal(rn), "bp", (150, 1500)) * (0.15 + bumps) * 0.25 * adsr_curve(rn, [(0, 1), (1.9, 0)])
    place(y, roll / np.max(np.abs(roll)) * 0.25, 0.9)
    y = filt(y, "lp", 5000)
    ir = room_ir(2.0, rng, bright=4000, dark_tail=900, er=18, er_span=0.1, predelay=0.02)
    y = 0.5 * y + 0.9 * fftconvolve(y, ir)[:n]
    return fade(norm_short(filt(y, "hp", 70), -30), 0, 0.3), "False alarm: metal can/pipe falls, bounces and rolls"


def brass_stab(dur, rng, notes, cutoff_pts):
    n = N(dur)
    t = tt(n)
    out = np.zeros((n, 2))
    for ni, f in enumerate(notes):
        for v in range(3):
            det = 1 + rng.uniform(-0.006, 0.006)
            fv = f * det * (1 + 0.004 * np.sin(2 * np.pi * 5.5 * t + v))
            # rising pitch scoop on attack (brass)
            fv = fv * (1 - 0.03 * np.exp(-t / 0.03))
            saw = ((phase_of(fv) / (2 * np.pi) + rng.uniform()) % 1) * 2 - 1
            pan = rng.uniform(0.2, 0.8)
            out[:, 0] += saw * (1 - pan)
            out[:, 1] += saw * pan
    cut = adsr_curve(n, cutoff_pts)
    for ch in range(2):
        x = out[:, ch]
        y1 = tv_bp(x, cut, 0.9) + 0.6 * tv_bp(x, cut * 0.5, 0.7)
        out[:, ch] = y1
    out /= np.max(np.abs(out))
    return sat(out * 2.5, 1.5)


def s_chase_start(name):
    rng = rng_for(name)
    dur = 2.7
    n = N(dur)
    t = tt(n)
    notes = [36.7, 73.4, 77.8, 103.8, 146.8, 155.6, 220.0]  # D1 D2 Eb2 Ab2 D3 Eb3 A3: cluster + tritone
    stab = brass_stab(dur, rng, notes, [(0, 300), (0.02, 4200), (0.25, 1600), (1.2, 500), (dur, 250)])
    stab *= adsr_curve(n, [(0, 0), (0.012, 1), (0.3, 0.7), (1.3, 0.25), (2.2, 0.0), (dur, 0)])[:, None]
    boom = sub_boom(dur, rng, 70, 31, 0.12, 0.9, 2.5, 0.0, fast=0.2, tail=0.35)
    slam = impact_slam(dur, rng, 150, 1.2)
    # crash: dense metallic noise
    cn = rng.standard_normal((n, 2))
    crash = filt(cn, "hp", 2500) * np.exp(-t / 0.7)[:, None]
    crash += np.stack([modal(filt(cn[:, c], "hp", 2000) * np.exp(-t / 0.02), np.sort(rng.uniform(2500, 12000, 30)),
                             rng.uniform(0.4, 1.2, 30), np.ones(30)) for c in range(2)], 1) * 0.05
    crash /= np.max(np.abs(crash))
    # riser: rising shriek + noise sweep 0.9-2.5, cut hard
    rz = np.zeros((n, 2))
    rd = 1.6
    rn = N(rd)
    u = np.linspace(0, 1, rn)
    for ch in range(2):
        r2 = rng_for(name, 5 + ch)
        sw = tv_bp(r2.standard_normal(rn), 400 * (15 ** u), 4)
        sh = metal_screech(rd, r2, 900, 4200, 100, 900, squeal=1.0, scrape=0.6)
        sig = (sw / np.std(sw) * 0.3 + 0.7 * sh / np.max(np.abs(sh))) * u ** 2.5
        rz[N(0.95):N(0.95) + rn, ch] = fade(sig, 0, 0.004)
    mid = 0.5 * slam / np.max(np.abs(slam))
    mix = 0.75 * stab + mid[:, None] + 0.35 * crash + 0.45 * rz
    rL, rR = room_ir(1.6, rng), room_ir(1.6, rng)
    m = mix.mean(1)
    mix += 0.15 * stereo(fftconvolve(m, rL)[:n], fftconvolve(m, rR)[:n])
    stab_lo = filt(stab.mean(1), "lp", 120)
    mix = bus_mix(mix, boom + 0.5 * stab_lo / np.max(np.abs(stab_lo)), hi_ceiling=-1.5, sub_peak=-4.0, drive=1.3)
    mix = fade(mix, 0, 0.01)
    return peak_norm(mix, -0.3), "Chase start stinger: brass cluster stab + hit + crash, rising shriek riser cut"


def s_chase_end(name):
    rng = rng_for(name)
    dur = 4.6
    n = N(dur)
    t = tt(n)
    bend = 2 ** (-5 / 12 * (1 - np.exp(-t / 1.6)) / (1 - np.exp(-dur / 1.6)))
    notes = [36.7, 55.0, 73.4, 77.8, 110.0]
    out = np.zeros((n, 2))
    for f in notes:
        for v in range(4):
            fv = f * bend * (1 + rng.uniform(-0.008, 0.008))
            saw = ((phase_of(fv) / (2 * np.pi) + rng.uniform()) % 1) * 2 - 1
            p = rng.uniform(0.15, 0.85)
            out[:, 0] += saw * (1 - p)
            out[:, 1] += saw * p
    cut = 1400 * np.exp(-t / 1.4) + 160
    for ch in range(2):
        out[:, ch] = tv_bp(out[:, ch], cut, 0.7)
    out /= np.max(np.abs(out))
    out *= adsr_curve(n, [(0, 0.0), (0.06, 1), (1.0, 0.8), (dur, 0)])[:, None]
    # exhale: breathy 'haaa' sinking
    F, G = formant_path(n, ["a", "o", "u"], [0, 1.5, dur], 0.9)
    br = np.stack([formant_filter(pink(n, rng_for(name, c)), F, G, (4, 5, 6, 6)) for c in range(2)], 1)
    br /= np.max(np.abs(br))
    br *= adsr_curve(n, [(0, 0), (0.25, 1), (1.8, 0.5), (3.5, 0.1), (dur, 0)])[:, None]
    mix = 0.8 * out + 0.35 * br
    mix[:, 0] += 0.4 * sub_boom(dur, rng, 50, 32, 0.4, 1.4, 1.2, 0.0, 0.0)
    mix[:, 1] += 0.4 * sub_boom(dur, rng, 50, 32, 0.4, 1.4, 1.2, 0.0, 0.0)
    rL, rR = room_ir(2.5, rng, dur=2.8), room_ir(2.5, rng, dur=2.8)
    m = mix.mean(1)
    mix += 0.3 * stereo(fftconvolve(m, rL)[:n], fftconvolve(m, rR)[:n])
    mix = fade(filt(mix, "hp", 25), 0.01, 0.8)
    return peak_norm(mix, -1.0), "Chase end release: descending low drone cluster with breathy exhale"


def heartbeat_loop(name, bpm, beats, dub_gap, intensity):
    rng = rng_for(name)
    L = N(beats * 60 / bpm)
    period = np.zeros((L, 2))
    ib = L / beats
    for b in range(beats):
        r2 = rng_for(name, b)
        for part, (f0, f1, dec, amp, off) in enumerate([(78, 44, 0.11, 1.0, 0.0), (92, 56, 0.075, 0.7, dub_gap)]):
            d = 0.45
            nn = N(d)
            tl = tt(nn)
            f = f1 + (f0 - f1) * np.exp(-tl / 0.03)
            th = np.sin(phase_of(f)) * (1 - np.exp(-tl / 0.004)) * np.exp(-tl / dec)
            nb = filt(r2.standard_normal(nn), "lp", 160, 4) * np.exp(-tl / (dec * 0.6)) * 0.5
            valve = filt(r2.standard_normal(nn), "bp", (150, 600)) * np.exp(-tl / 0.015) * 0.15 * intensity
            ev = sat((th + nb) * 1.2, 1.6 + intensity) + valve
            a = amp * r2.uniform(0.9, 1.05)
            i0 = int(b * ib + N(off) + N(r2.uniform(-0.006, 0.006)))
            spread = r2.uniform(0.9, 1.0)
            circ_place(period, np.stack([ev * a, ev * a * spread], 1), i0, L)
    # blood whoosh, periodic
    nz = np.tile(rng.standard_normal((L, 2)), (3, 1))
    phb = np.tile(np.arange(L) / ib * 2 * np.pi, 3)
    wh = filt(nz, "lp", 220) * (0.4 + 0.6 * np.clip(np.sin(phb), 0, 1) ** 2)[:, None] * 0.08 * intensity
    x3 = np.tile(period, (3, 1))
    x3 = filt(x3, "lp", 900) + wh
    x3 = filt(x3, "hp", 22)
    d, j = loop_check(x3, L)
    y = take_middle(x3, L)
    return peak_norm(y, -1.0), (d, j)


def s_hb_slow(name):
    y, chk = heartbeat_loop(name, 60, 4, 0.24, 0.6)
    return y, "Heartbeat loop 60 bpm, chest thump with sub (seamless)", chk


def s_hb_fast(name):
    y, chk = heartbeat_loop(name, 130, 13, 0.15, 1.3)
    return y, "Heartbeat loop 130 bpm, panicked chest thump with sub (seamless)", chk


def breath_event(rng, dur, kind, voiced=0.0, level=1.0):
    """kind: 'in_nose','out_nose','in_mouth','out_mouth'."""
    n = N(dur)
    t = tt(n)
    src = 0.6 * pink(n, rng) + 0.4 * rng.standard_normal(n)
    if kind == "in_nose":
        F, G = formant_path(n, ["i", "e"], [0, dur], 0.9); q = (3, 5, 6, 6); bright = 0.6
    elif kind == "out_nose":
        F, G = formant_path(n, ["u", "o"], [0, dur], 0.85); q = (3, 4, 5, 5); bright = 0.25
    elif kind == "in_mouth":
        F, G = formant_path(n, ["ae", "e"], [0, dur], 1.0); q = (4, 6, 7, 7); bright = 0.8
    else:
        F, G = formant_path(n, ["a", "o"], [0, dur], 0.95); q = (4, 6, 7, 7); bright = 0.4
    y = formant_filter(src, F, G, q)
    y = y / (np.std(y) + 1e-9) + bright * filt(src, "hp", 3500) / 3
    if voiced > 0:
        f0 = (190 if kind.startswith("out") else 330) * (1 + 0.1 * smooth_noise(n, 3, rng))
        g, _ = glottal(n, f0, rng, jitter=0.08, vib_rate=8, vib_depth=0.03, sub=0.6)
        gv = formant_filter(g, F, G, (6, 8, 10, 10))
        y += voiced * gv / (np.std(gv) + 1e-9)
    if kind.startswith("in"):
        e = adsr_curve(n, [(0, 0), (dur * 0.25, 0.8), (dur * 0.8, 1.0), (dur, 0)])
    else:
        e = adsr_curve(n, [(0, 0), (dur * 0.12, 1.0), (dur * 0.5, 0.7), (dur, 0)])
    e = e ** 1.5
    return filt(y * e * level, "hp", 170, 4)


def breath_loop(name, L_sec, schedule_fn):
    rng = rng_for(name)
    L = N(L_sec)
    period = np.zeros(L)
    for (tm, dur, kind, voiced, lvl, k) in schedule_fn(rng, L_sec):
        ev = breath_event(rng_for(name, k), dur, kind, voiced, lvl)
        circ_place(period, ev, N(tm), L)
    x3 = np.tile(period, 3)
    x3 = filt(x3, "lp", 9000) + 0.0
    d, j = loop_check(x3, L)
    return peak_norm(take_middle(x3, L), -3.0), (d, j)


def s_breath_calm(name):
    def sched(rng, Ls):
        ev = []
        t = 0.0
        k = 0
        for c in range(2):
            ind = 1.45 * rng.uniform(0.9, 1.1)
            outd = 2.0 * rng.uniform(0.9, 1.1)
            ev.append((t, ind, "in_nose", 0.0, 0.7, k)); k += 1
            ev.append((t + ind + 0.15, outd, "out_nose", 0.0, 1.0, k)); k += 1
            t += Ls / 2
        return ev
    y, chk = breath_loop(name, 9.0, sched)
    return y, "Player breathing, calm (nose), seamless loop", chk


def s_breath_panic(name):
    def sched(rng, Ls):
        ev = []
        cyc = 8
        T = Ls / cyc
        k = 0
        for c in range(cyc):
            t0 = c * T + rng.uniform(-0.03, 0.03)
            ind = T * rng.uniform(0.32, 0.42)
            outd = T * rng.uniform(0.45, 0.55)
            ev.append((t0 % Ls, ind, "in_mouth", rng.choice([0.0, 0.15, 0.3]), rng.uniform(0.8, 1.0), k)); k += 1
            ev.append(((t0 + ind + 0.02) % Ls, outd, "out_mouth", rng.choice([0.1, 0.35, 0.5]), rng.uniform(0.9, 1.1), k)); k += 1
        return ev
    y, chk = breath_loop(name, 6.0, sched)
    return y, "Player breathing, panicked (mouth, whimpering), seamless loop", chk


def s_breath_release(name):
    rng = rng_for(name)
    dur = 2.6
    n = N(dur)
    y = np.zeros(n)
    t = tt(n)
    lip = filt(rng.standard_normal(n), "lp", 900) * np.exp(-t / 0.012) * 0.8
    y += lip
    place(y, breath_event(rng_for(name, 1), 0.75, "out_mouth", 0.55, 1.4), 0.0)
    gasp = breath_event(rng_for(name, 2), 0.55, "in_mouth", 0.25, 1.0)
    gasp *= 1 + 0.45 * np.sin(2 * np.pi * 9 * tt(len(gasp)))
    place(y, gasp, 0.9)
    place(y, breath_event(rng_for(name, 3), 0.85, "out_mouth", 0.15, 0.7), 1.55)
    y = filt(y, "hp", 70)
    return fade(peak_norm(y, -3.0), 0, 0.1), "Breath hold release: burst exhale, shaky gasp, settling exhale"


CONS = ["s", "sh", "h", "t", "k", "f", "ch"]


def whisper(name, dur, rate, scale, doubled=False, slow=1.0):
    rng = rng_for(name)
    n = N(dur)
    out = np.zeros(n)
    t = 0.04
    k = 0
    while t < dur - 0.25:
        if rng.uniform() < 0.15 and k > 1:
            t += rng.uniform(0.12, 0.3)  # word gap
        syl = rng.uniform(0.6, 1.4) / rate * slow
        r2 = rng_for(name, 100 + k)
        sn = N(syl)
        # consonant
        c = rng.choice(CONS)
        cd = rng.uniform(0.04, 0.11) * slow
        cn = N(cd)
        nz = r2.standard_normal(cn)
        if c == "s":
            cs = filt(nz, "bp", (5000, 10000))
        elif c == "sh" or c == "ch":
            cs = filt(nz, "bp", (2000, 5000))
        elif c == "f":
            cs = filt(nz, "bp", (1500, 9000)) * 0.4
        elif c in ("t", "k"):
            cs = filt(nz, "bp", (2500, 7000) if c == "t" else (1200, 3500)) * np.exp(-tt(cn) / 0.012) * 2
        else:
            cs = filt(nz, "bp", (800, 4000)) * 0.5
        cs *= np.hanning(cn) ** 0.5
        place(out, cs * 0.6, t)
        # vowel
        v1, v2 = rng.choice(list(VOWELS.keys()), 2)
        F, G = formant_path(sn, [v1, v2], [0, syl], scale * rng.uniform(0.92, 1.08))
        src = r2.standard_normal(sn)
        vw = formant_filter(src, F, G * np.array([0.45, 1.0, 1.0, 0.9])[:, None], (5, 7, 9, 9))
        vw /= np.std(vw) + 1e-9
        e = adsr_curve(sn, [(0, 0), (syl * 0.2, 1), (syl * 0.6, 0.8), (syl, 0)]) * rng.uniform(0.5, 1.0)
        place(out, vw * e * 0.35, t + cd * 0.6)
        t += syl + cd * 0.6
        k += 1
    if doubled:
        o2 = whisper(name + "_dbl", dur, rate * 1.07, scale * 0.82, False, slow)[0]
        out = out + 0.6 * np.roll(o2, N(0.035))
    # proximity: gentle low boost, airy top
    out = out + 0.12 * filt(out, "lp", 300) + 0.35 * filt(out, "hp", 5000)
    out = filt(out, "hp", 220, 4)
    return fade(peak_norm(out, -3.0), 0.005, 0.08), None


def s_whisper_01(name):
    return whisper(name, 2.2, 5.5, 1.0)[0], "Creepy unintelligible whisper (single voice)"


def s_whisper_02(name):
    return whisper(name, 1.7, 7.0, 1.12)[0], "Creepy unintelligible whisper, fast and hissy"


def s_whisper_03(name):
    return whisper(name, 2.8, 5.0, 1.0, doubled=True)[0], "Creepy unintelligible whisper, doubled voices"


def s_whisper_04(name):
    return whisper(name, 3.0, 4.0, 0.72, slow=1.5)[0], "Creepy unintelligible whisper, slow, deep and drawn-out"


def s_tinnitus(name):
    rng = rng_for(name)
    dur = 3.0
    n = N(dur)
    t = tt(n)
    e = (1 - np.exp(-t / 0.04)) * np.exp(-t / 1.1)
    chans = []
    for ch, f in enumerate([6100, 6113]):
        r2 = rng_for(name, ch)
        nb = tv_bp(tv_bp(r2.standard_normal(n), f, 300), f, 300)
        nb /= np.std(nb) + 1e-9
        tone = np.sin(2 * np.pi * f * t * (1 - 0.004 * t))
        hi = 0.5 * tv_bp(r2.standard_normal(n), 3900 + 30 * ch, 200) / 0.05
        sig = (0.6 * nb + 0.5 * tone) * e + 0.02 * hi * e
        muff = filt(r2.standard_normal(n), "lp", 200) * np.exp(-t / 0.5) * 0.25
        chans.append(sig + muff)
    y = stereo(*chans)
    return fade(peak_norm(y, -12.0), 0, 0.3), "Tinnitus ear ring after a scare (kept at -12 dBFS peak for ear safety)"


# ---------------------------------- robot -----------------------------------------

SERVO_SHAPES = [
    [(0, 110), (0.08, 260), (0.4, 300), (0.5, 220)],
    [(0, 320), (0.1, 280), (0.45, 140), (0.6, 90)],
    [(0, 140), (0.15, 330), (0.35, 360), (0.55, 180), (0.75, 120)],
    [(0, 200), (0.05, 380), (0.12, 200), (0.2, 390), (0.28, 210), (0.36, 400), (0.45, 260)],
]


def s_servo_short(name, idx):
    rng = rng_for(name)
    pts = SERVO_SHAPES[idx]
    dur = pts[-1][0] + 0.06
    y = servo(dur, rng, pts + [(dur, pts[-1][1] * 0.8)], grind=rng.uniform(0.6, 1.1), whine=rng.uniform(0.4, 0.8),
              teeth=int(rng.integers(9, 16)))
    n = len(y)
    e = adsr_curve(n, [(0, 0), (0.006, 1), (pts[-1][0] - 0.02, 0.9), (dur, 0)])
    if idx == 3:
        e *= filt(0.35 + 0.65 * (np.sin(2 * np.pi * 12.5 * tt(n)) > -0.3), "lp", 200)
    y = y * e
    # end tick
    place(y, click(rng, 0.04, 1500, 5000), pts[-1][0] - 0.01, 0.4)
    ir = room_ir(0.5, rng, bright=6000)
    y = conv(y, ir, 0.15)
    return fade(norm_int(filt(y, "hp", 80), -16.0), 0, 0.01), "Robot servo whine with gear grind, one-shot"


def s_servo_loop(name):
    rng = rng_for(name)
    L = N(4.0)
    cur = periodic_curve(L, 5, rng)
    f = 150 + 45 * cur[:L]
    ph = periodic_phase(f)
    n3 = 3 * L
    saw = ((ph / (2 * np.pi)) % 1.0) * 2 - 1
    bz = filt(0.6 * saw + 0.3 * np.sign(np.sin(ph)), "bp", (450, 5000))
    freqs = np.array([780, 1350, 2100, 3050, 4300]) * rng.uniform(0.85, 1.15, 5)
    bz = 0.5 * bz + modal(bz * 0.05, freqs, rng.uniform(0.01, 0.03, 5), np.ones(5)) * 2.0
    teeth = 13
    wh = np.sin(teeth * ph) + 0.4 * np.sin(2 * teeth * ph + 0.3)
    tooth = np.abs(np.sin(teeth * ph / 2)) ** 6
    nz = np.tile(rng.standard_normal(L), 3)
    gr = filt(nz, "bp", (1200, 7000)) * (0.2 + tooth)
    am = 0.75 + 0.25 * periodic_curve(L, 8, rng)
    load = 0.5 + 0.5 * periodic_curve(L, 3, rng)
    y = (bz / np.std(bz) + 0.5 * wh * (0.5 + 0.5 * load) + 0.9 * gr / np.std(gr) * (0.6 + 0.4 * load)) * am
    # periodic rattles
    rat = np.zeros(L)
    for k in range(9):
        circ_place(rat, click(rng_for(name, k), 0.04, 1500, 6000) * 0.5, int(rng.uniform(0, L)), L)
    y = sat(y * 0.35, 1.5) + np.tile(rat, 3) * 0.3
    y = filt(y, "hp", 80)
    d, j = loop_check(y, L)
    return norm_int(take_middle(y, L), -18.0, -3.0), "Robot servo loop while moving (seamless)", (d, j)


def s_head_snap(name, idx):
    rng = rng_for(name)
    dur = 0.5
    y = np.zeros(N(dur))
    f1 = [440, 380][idx]
    sv = servo(0.13, rng, [(0, 120), (0.1, f1), (0.13, f1 * 1.05)], grind=1.3, whine=0.9)
    place(y, fade(sv / np.max(np.abs(sv)), 0.002, 0.01), 0.0, 0.9)
    place(y, ratchet(rng, [5, 4][idx], [0.022, 0.03][idx], 0.82), 0.08, 0.7)
    place(y, metal_hit(0.3, [620, 480][idx], rng, n=8, kind="bar", t60=0.12, bright=8000), 0.18, 0.8)
    place(y, sub_boom(0.2, rng, 120, 70, 0.02, 0.04, 1.5, 0.2, 0.3), 0.18, 0.5)
    ir = room_ir(0.5, rng)
    y = conv(y, ir, 0.15)
    return fade(peak_norm(filt(y, "hp", 60), -1.0), 0, 0.02), "Robot quick head turn with ratchet click"


def s_freeze_lock(name):
    rng = rng_for(name)
    dur = 0.8
    y = np.zeros(N(dur))
    sv = servo(0.07, rng, [(0, 320), (0.07, 70)], grind=1.0, whine=0.8)
    place(y, fade(sv / np.max(np.abs(sv)), 0.002, 0.01), 0.0, 0.7)
    place(y, metal_hit(0.7, 105, rng, n=16, kind="plate", t60=0.45, bright=4000), 0.045, 1.0)
    place(y, sub_boom(0.4, rng, 90, 45, 0.03, 0.09, 2.0, 0.5, 0.6), 0.045, 0.9)
    place(y, click(rng, 0.04, 2500, 8000), 0.045, 0.6)
    place(y, hiss(0.3, rng, 2500, 9000, 0.005, 0.08), 0.07, 0.15)
    ir = room_ir(0.6, rng)
    y = conv(y, ir, 0.18)
    return fade(peak_norm(filt(y, "hp", 35), -1.0), 0, 0.05), "Robot freeze lock: servo cut + heavy clunk when seen"


def s_jaw_open(name):
    rng = rng_for(name)
    dur = 1.0
    n = N(dur)
    y = np.zeros(n)
    sv = servo(0.75, rng, [(0, 90), (0.6, 170), (0.75, 180)], grind=1.0, whine=0.4, teeth=17)
    sv *= adsr_curve(len(sv), [(0, 0), (0.03, 1), (0.7, 1), (0.75, 0)])
    cn = N(0.7)
    ss = modal(stick_slip(cn, adsr_curve(cn, [(0, 20), (0.35, 60), (0.7, 30)]), rng),
               [430, 980, 1610, 2350], [0.08, 0.06, 0.05, 0.04], [1, .8, .5, .3])
    place(y, sv / np.max(np.abs(sv)), 0.0, 0.7)
    place(y, ss / np.max(np.abs(ss)), 0.02, 0.5)
    place(y, hiss(0.6, rng, 2000, 8000, 0.08, 0.25), 0.05, 0.12)
    place(y, click(rng, 0.05, 1500, 6000), 0.74, 0.8)
    place(y, metal_hit(0.25, 700, rng, n=8, kind="bar", t60=0.08), 0.745, 0.5)
    y = conv(y, room_ir(0.6, rng), 0.15)
    return fade(norm_int(filt(y, "hp", 60), -16.0), 0, 0.05), "Robot jaw opening: slow creaky servo + latch click"


def s_jaw_close(name):
    rng = rng_for(name)
    dur = 0.6
    y = np.zeros(N(dur))
    sv = servo(0.09, rng, [(0, 180), (0.09, 520)], grind=1.2, whine=0.8)
    place(y, fade(sv / np.max(np.abs(sv)), 0.002, 0.005), 0.0, 0.7)
    place(y, metal_hit(0.5, 260, rng, n=14, kind="plate", t60=0.3, bright=7000), 0.085, 1.0)
    place(y, metal_hit(0.5, 410, rng, n=10, kind="plate", t60=0.25, bright=7000), 0.087, 0.7)
    for k in range(5):
        place(y, click(rng, 0.03, 2000, 7000), 0.095 + 0.011 * k + rng.uniform(0, 0.004), 0.5 * 0.75 ** k)
    place(y, sub_boom(0.3, rng, 120, 60, 0.02, 0.06, 2.0, 0.3, 0.5), 0.085, 0.7)
    y = conv(y, room_ir(0.6, rng), 0.15)
    return fade(peak_norm(filt(y, "hp", 50), -1.0), 0, 0.03), "Robot jaw slamming shut: metal clang + teeth clatter"


def robot_step(name, surface, run=False):
    rng = rng_for(name)
    dur = 0.75 if not run else 0.65
    n = N(dur)
    t = tt(n)
    y = np.zeros(n)
    heavy = 1.3 if run else 1.0
    th = sub_boom(0.4, rng, rng.uniform(85, 100), rng.uniform(40, 50), 0.025, 0.09 * heavy, 2.2, 0.0, 0.8)
    foot = metal_hit(0.5, rng.uniform(170, 290), rng, n=12, kind="plate", t60=rng.uniform(0.12, 0.25), bright=5000)
    hits = [0.0] if not run else [0.0, rng.uniform(0.025, 0.04)]
    for hi, h0 in enumerate(hits):
        g = 1.0 if hi == 0 else 0.6
        place(y, th, h0, 0.8 * heavy * g)
        place(y, foot, h0, 1.0 * g)
        place(y, metal_hit(0.3, rng.uniform(520, 800), rng, n=10, kind="bar", t60=0.07, bright=9000), h0, 0.45 * g)
        if surface == "tile":
            place(y, metal_hit(0.15, rng.uniform(1600, 2600), rng, n=8, kind="dense", t60=0.03, bright=12000), h0, 0.55 * g)
            for k in range(rng.integers(2, 4)):
                place(y, click(rng, 0.03, 2000, 6000), h0 + rng.uniform(0.02, 0.08), 0.15)
        elif surface == "concrete":
            place(y, filt(rng.standard_normal(N(0.1)), "bp", (300, 3500)) * np.exp(-tt(N(0.1)) / 0.02), h0, 0.6 * g)
            for k in range(rng.integers(8, 16)):
                place(y, click(rng, 0.02, 1500, 6000, 3, 0.006), h0 + rng.beta(1, 3) * 0.08, rng.uniform(0.05, 0.2))
        else:  # asphalt + grit
            place(y, filt(rng.standard_normal(N(0.08)), "bp", (200, 2000)) * np.exp(-tt(N(0.08)) / 0.018), h0, 0.5 * g)
            for k in range(rng.integers(20, 35)):
                place(y, click(rng, 0.02, 1500, 8000, 3, 0.004), h0 + rng.beta(1.2, 3) * 0.14, rng.uniform(0.04, 0.16))
    # knee servo after impact
    sv = servo(0.25, rng, [(0, 150 if not run else 230), (0.25, 110 if not run else 300)], grind=0.6, whine=0.4)
    sv *= adsr_curve(len(sv), [(0, 0), (0.03, 1), (0.25, 0)])
    place(y, sv / np.max(np.abs(sv)), 0.06 if not run else 0.03, 0.12 if not run else 0.18)
    place(y, hiss(0.15, rng, 3000, 9000, 0.005, 0.04), 0.02, 0.05)
    if run:
        y = sat(y * 1.4, 1.6)
    if surface == "tile":
        ir = room_ir(0.7, rng, bright=8000, dark_tail=2500)
        y = conv(y, ir, 0.22)
    elif surface == "concrete":
        ir = room_ir(0.9, rng, bright=4500, dark_tail=1200)
        y = conv(y, ir, 0.22)
    else:
        ir = np.zeros(N(0.15)); ir[N(rng.uniform(0.07, 0.11))] = 0.25; ir[N(0.13)] = 0.12
        y = conv(filt(y, "lp", 9000), ir, 1.0)
    y = norm_int(filt(y, "hp", 30), -17.0 if run else -19.5, 6.0)
    return fade(limiter(y, -1.0, look=0.001, release=0.05), 0, 0.08)


def s_step(name, surface):
    return robot_step(name, surface), f"Heavy metal robot footstep on {surface}"


def s_run(name):
    return robot_step(name, "concrete", run=True), "Robot running footstep: faster, heavier, more violent"


def s_chair(name, idx):
    rng = rng_for(name)
    dur = [1.6, 2.1][idx]
    n = N(dur)
    y = np.zeros(n)
    if idx == 0:
        rate_pts = [(0, 15), (0.3, 70), (0.7, 110), (1.0, 45), (1.25, 10)]
        cd = 1.25
    else:
        rate_pts = [(0, 20), (0.25, 60), (0.5, 25), (0.8, 18), (1.1, 90), (1.5, 40), (1.75, 8)]
        cd = 1.75
    cn = N(cd)
    rate = adsr_curve(cn, rate_pts) * (1 + 0.2 * smooth_noise(cn, 7, rng))
    exc = stick_slip(cn, rate, rng, jitter=0.3)
    spring = modal(exc, np.array([460, 1120, 1740, 2410, 3330]) * rng.uniform(0.9, 1.1), [0.09, 0.07, 0.06, 0.05, 0.04], [1, .8, .6, .4, .3])
    frame = modal(exc, np.array([690, 1510, 2620]) * rng.uniform(0.9, 1.1), [0.2, 0.15, 0.1], [0.8, 0.6, 0.4])
    sq = np.sin(phase_of(1000 + 4 * rate) + 1.5 * np.sin(phase_of(1414 + 5 * rate))) * np.clip(smooth_noise(cn, 4, rng), 0, 1)
    c = spring / np.max(np.abs(spring)) + 0.5 * frame / np.max(np.abs(frame)) + 0.12 * sq
    c *= adsr_curve(cn, [(0, 0), (0.08, 1), (cd - 0.15, 1), (cd, 0)])
    place(y, c, 0.0)
    if idx == 0:
        # gas-lift release + clunk
        place(y, hiss(0.4, rng, 1500, 8000, 0.01, 0.12), 1.2, 0.25)
        place(y, metal_hit(0.4, 210, rng, n=10, kind="tube", t60=0.2), 1.25, 0.6)
    else:
        # castor roll
        rn = N(0.6)
        roll = filt(rng.standard_normal(rn), "bp", (80, 800)) * (0.5 + 0.5 * np.abs(np.sin(2 * np.pi * 7 * tt(rn)))) * np.hanning(rn)
        place(y, roll, 1.4, 0.35)
    y = conv(y, room_ir(0.8, rng), 0.2)
    return fade(peak_norm(filt(y, "hp", 70), -1.0), 0.002, 0.08), "Metal office chair creak as the robot stands up"


def motor(n, f, rng, teeth=14, hum_amt=0.0):
    ph = phase_of(f)
    harm = sum(np.sin(h * ph + rng.uniform(0, 6)) / h ** 0.9 for h in range(1, 9))
    wh = np.sin(teeth * ph) + 0.3 * np.sin(2 * teeth * ph)
    gr = filt(rng.standard_normal(n), "bp", (1500, 7000)) * (0.2 + np.abs(np.sin(teeth * ph / 2)) ** 6)
    return harm, wh, gr / (np.std(gr) + 1e-9)


def mains_hum(n, rng, f=50.0):
    t = tt(n)
    h = sum(np.sin(2 * np.pi * f * k * t + rng.uniform(0, 6)) * (1.0 if k % 2 == 0 else 0.5) / k ** 0.7 for k in range(1, 14))
    buzz = sat(np.sin(2 * np.pi * 100 * t) * 3, 3) * 0.2
    return filt(h + buzz, "bp", (45, 4000))


def s_power_on(name):
    rng = rng_for(name)
    dur = 3.4
    n = N(dur)
    t = tt(n)
    y = np.zeros(n)
    place(y, metal_hit(0.3, 300, rng, n=8, kind="bar", t60=0.05) + click(rng, 0.3), 0.0, 0.8)
    place(y, metal_hit(0.3, 250, rng, n=8, kind="bar", t60=0.05) + click(rng, 0.3), 0.16, 0.6)
    f = 5 + 80 * (1 - np.exp(-np.maximum(t - 0.2, 0) / 0.7))
    harm, wh, gr = motor(n, f, rng)
    spin = (0.5 * harm + 0.6 * wh + 0.4 * gr) * adsr_curve(n, [(0, 0), (0.2, 0), (0.6, 0.7), (2.2, 1), (dur, 0.7)])
    hum = mains_hum(n, rng) * adsr_curve(n, [(0, 0), (0.18, 0), (0.25, 0.6), (1.0, 1), (dur, 0.8)])
    el = np.sin(phase_of(2000 * 3.5 ** np.clip(t / 2.2, 0, 1))) * 0.05 * adsr_curve(n, [(0, 0), (0.4, 0), (1.0, 1), (2.4, 0.5), (dur, 0)])
    y += 0.5 * sat(spin * 0.5, 1.5) + 0.35 * hum / np.max(np.abs(hum)) + el
    for k, tm in enumerate([2.4, 2.6, 2.75]):
        sv = servo(0.1, rng_for(name, k), [(0, 200), (0.05, 380), (0.1, 240)], grind=0.8, whine=0.6)
        place(y, fade(sv, 0.003, 0.01) / np.max(np.abs(sv)), tm, 0.35)
    place(y, metal_hit(0.4, 520, rng, n=8, kind="bar", t60=0.08) + 0.5 * click(rng, 0.4), 2.95, 0.6)
    y = conv(y, room_ir(0.7, rng), 0.18)
    return fade(norm_int(filt(y, "hp", 35), -16.0), 0, 0.2), "Robot power-on: relays, motor spin-up hum rising, calibration twitches"


def s_power_down(name):
    rng = rng_for(name)
    dur = 3.2
    n = N(dur)
    t = tt(n)
    y = np.zeros(n)
    place(y, metal_hit(0.3, 280, rng, n=8, kind="bar", t60=0.05) + click(rng, 0.3), 0.0, 0.7)
    f = 85 * np.exp(-t / 0.7) + 2
    harm, wh, gr = motor(n, f, rng)
    spin = (0.5 * harm + 0.6 * wh + 0.4 * gr) * np.exp(-t / 0.9)
    hum = mains_hum(n, rng, 50.0) * np.exp(-t / 0.25)
    y += 0.5 * sat(spin * 0.5, 1.5) + 0.35 * hum / np.max(np.abs(hum))
    place(y, metal_hit(0.8, 120, rng, n=16, kind="plate", t60=0.4, bright=3500), 2.05, 0.8)
    place(y, sub_boom(0.5, rng, 80, 40, 0.03, 0.1, 2.0, 0.3, 0.6), 2.05, 0.7)
    for k in range(4):
        place(y, click(rng, 0.04, 1200, 4000), 2.2 + 0.07 * k + rng.uniform(0, 0.02), 0.3 * 0.7 ** k)
    y = conv(y, room_ir(0.8, rng), 0.2)
    return fade(peak_norm(filt(y, "hp", 30), -1.0), 0, 0.3), "Robot power-down: motor spins down, head drops with a clunk"


# ----------------------------------------------------------------------------------
# registry
# ----------------------------------------------------------------------------------

REG = {}


def reg(name, folder, fn, loop=False):
    REG[name] = (folder, fn, loop)


reg("nb_scare_sting_01", "Scare", s_sting_01)
reg("nb_scare_sting_02", "Scare", s_sting_02)
reg("nb_scare_sting_03", "Scare", s_sting_03)
reg("nb_scare_kill", "Scare", s_kill)
reg("nb_scare_false_01", "Scare", s_false_01)
reg("nb_scare_false_02", "Scare", s_false_02)
reg("nb_scare_false_03", "Scare", s_false_03)
reg("nb_chase_start", "Scare", s_chase_start)
reg("nb_chase_end", "Scare", s_chase_end)
reg("nb_heartbeat_slow_loop", "Scare", s_hb_slow, True)
reg("nb_heartbeat_fast_loop", "Scare", s_hb_fast, True)
reg("nb_breath_calm_loop", "Scare", s_breath_calm, True)
reg("nb_breath_panic_loop", "Scare", s_breath_panic, True)
reg("nb_breath_hold_release", "Scare", s_breath_release)
for i in range(4):
    reg(f"nb_whisper_0{i+1}", "Scare", [s_whisper_01, s_whisper_02, s_whisper_03, s_whisper_04][i])
reg("nb_tinnitus", "Scare", s_tinnitus)

for i in range(4):
    reg(f"nb_robot_servo_short_0{i+1}", "Robot", (lambda k: lambda nm: s_servo_short(nm, k))(i))
reg("nb_robot_servo_loop", "Robot", s_servo_loop, True)
for i in range(2):
    reg(f"nb_robot_head_snap_0{i+1}", "Robot", (lambda k: lambda nm: s_head_snap(nm, k))(i))
reg("nb_robot_freeze_lock", "Robot", s_freeze_lock)
reg("nb_robot_jaw_open", "Robot", s_jaw_open)
reg("nb_robot_jaw_close", "Robot", s_jaw_close)
for surf in ("tile", "concrete", "asphalt"):
    for i in range(4):
        reg(f"nb_robot_step_{surf}_0{i+1}", "Robot", (lambda s: lambda nm: s_step(nm, s))(surf))
for i in range(4):
    reg(f"nb_robot_run_0{i+1}", "Robot", s_run)
for i in range(2):
    reg(f"nb_robot_chair_creak_0{i+1}", "Robot", (lambda k: lambda nm: s_chair(nm, k))(i))
reg("nb_robot_power_on", "Robot", s_power_on)
reg("nb_robot_power_down", "Robot", s_power_down)


# ----------------------------------------------------------------------------------
# output
# ----------------------------------------------------------------------------------

def save_png(name, y):
    try:
        import matplotlib
        matplotlib.use("Agg")
        import matplotlib.pyplot as plt
    except Exception:
        return
    m = y.mean(axis=1) if y.ndim == 2 else y
    fig, ax = plt.subplots(2, 1, figsize=(10, 5), gridspec_kw={"height_ratios": [1, 3]})
    ax[0].plot(np.arange(len(m)) / SR, m, lw=0.4)
    ax[0].set_xlim(0, len(m) / SR)
    ax[0].set_title(name)
    ax[1].specgram(m + 1e-9, NFFT=2048, Fs=SR, noverlap=1536, cmap="magma", vmin=-130, vmax=-20)
    ax[1].set_yscale("symlog", linthresh=500)
    ax[1].set_ylim(20, 20000)
    fig.tight_layout()
    fig.savefig(os.path.join(PNG_DIR, name + ".png"), dpi=70)
    plt.close(fig)


def build(name):
    folder, fn, loop = REG[name]
    res = fn(name)
    y, purpose = res[0], res[1]
    chk = res[2] if len(res) > 2 else None
    y = np.asarray(y, dtype=np.float64)
    assert np.all(np.isfinite(y)), name
    wav = os.path.join(WAV_DIR, name + ".wav")
    outdir = OUT_SCARE if folder == "Scare" else OUT_ROBOT
    ogg = os.path.join(outdir, name + ".ogg")
    target = 20 * np.log10(np.max(np.abs(y)) + 1e-12)
    for _ in range(4):
        sf.write(wav, y.astype(np.float32), SR, subtype="FLOAT")
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav, "-c:a", "libvorbis", "-q:a", "6",
                        "-ar", str(SR), ogg], check=True)
        raw = subprocess.run(["ffmpeg", "-loglevel", "error", "-i", ogg, "-f", "f32le", "-"], capture_output=True).stdout
        dpk = 20 * np.log10(np.max(np.abs(np.frombuffer(raw, dtype=np.float32))) + 1e-12)
        if dpk <= target + 0.02:
            break
        y = y * db(target - dpk - 0.02)  # vorbis overshoot: pull the master down so the OGG meets the ceiling
    save_png(name, y)
    ch = 2 if y.ndim == 2 else 1
    return dict(name=name, folder=folder, purpose=purpose, dur=len(y) / SR, ch=ch, loop=loop, chk=chk,
                peak=20 * np.log10(np.max(np.abs(y)) + 1e-12))


def measure(path):
    p = subprocess.run(["ffmpeg", "-nostats", "-i", path, "-af", "ebur128=peak=sample", "-f", "null", "-"],
                       capture_output=True, text=True)
    txt = p.stderr
    summ = txt[txt.rfind("Summary:"):]
    I = re.search(r"I:\s+(-?[\d.]+|-inf)\s+LUFS", summ)
    pk = re.search(r"Peak:\s+(-?[\d.]+|-inf)\s+dBFS", summ)
    dur = float(subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", path],
                               capture_output=True, text=True).stdout.strip())
    chs = int(subprocess.run(["ffprobe", "-v", "error", "-select_streams", "a:0", "-show_entries", "stream=channels",
                              "-of", "csv=p=0", path], capture_output=True, text=True).stdout.strip())
    return (I.group(1) if I else "?"), (pk.group(1) if pk else "?"), dur, chs


def write_manifest():
    rows = []
    for name, (folder, fn, loop) in REG.items():
        outdir = OUT_SCARE if folder == "Scare" else OUT_ROBOT
        path = os.path.join(outdir, name + ".ogg")
        if not os.path.exists(path):
            continue
        I, pk, dur, chs = measure(path)
        doc = (fn.__doc__ or "").strip()
        rows.append((folder, name, dur, chs, loop, I, pk))
    purposes = {}
    pfile = os.path.join(WAV_DIR, "_purposes.txt")
    if os.path.exists(pfile):
        for line in open(pfile, encoding="utf-8"):
            k, v = line.rstrip("\n").split("\t", 1)
            purposes[k] = v
    out = ["# Scare + Robot SFX manifest", "",
           "All files: OGG Vorbis q6, 48 kHz. Source for every file: synthesized by `tools/audio/gen_scare.py`, "
           "original, CC0 dedication by project. Re-run the script to regenerate (fixed seeds).",
           "Loudness and peak measured on the OGG with `ffmpeg -af ebur128=peak=sample`.", "",
           "| File | Purpose | Dur (s) | Ch | Loop | Int. LUFS | Peak dBFS | Source |",
           "|---|---|---|---|---|---|---|---|"]
    for folder, name, dur, chs, loop, I, pk in rows:
        out.append(f"| {folder}/{name}.ogg | {purposes.get(name, '')} | {dur:.2f} | {'stereo' if chs == 2 else 'mono'} | "
                   f"{'yes' if loop else 'no'} | {I} | {pk} | synthesized by gen_scare.py, original, CC0 dedication by project |")
    out += ["", "## Unity setup", "",
            "1. Mono files (Robot/*, false alarms, whispers, breath) are for 3D: AudioSource.spatialBlend = 1, "
            "import as mono, Load Type = Decompress On Load for short one-shots, Streaming for loops over 5 s.",
            "2. Use Logarithmic rolloff: robot steps/servos minDistance 1.5-2 m, maxDistance 25-35 m; false alarms "
            "minDistance 3 m, maxDistance 40 m; whispers minDistance 0.5 m, maxDistance 6 m.",
            "3. Give stings (nb_scare_*, nb_chase_*) AudioSource.priority 0-10 so voice stealing never drops them; "
            "robot footsteps priority ~64, ambience 128+.",
            "4. Play stings 2D (spatialBlend 0) and duck everything else to near-silence for 1-2 s before the hit "
            "(AudioMixer snapshot transition), then slam the sting at full volume; the silence is what makes it land.",
            "5. Loops (heartbeat, breath, servo loop) are sample-seamless: set loop = true; crossfade between the "
            "slow/fast and calm/panic pairs with two sources rather than swapping clips. Keep nb_tinnitus quiet "
            "(file is already -12 dBFS) and duck the mix under it with a low-pass for the muffled-ears effect."]
    path = os.path.join(OUT_SCARE, "MANIFEST_scare_robot.md")
    with open(path, "w", encoding="utf-8") as f:
        f.write("\n".join(out) + "\n")
    return path, rows


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", nargs="*")
    ap.add_argument("--manifest", action="store_true")
    ap.add_argument("-j", type=int, default=os.cpu_count() or 4)
    a = ap.parse_args()
    for d in (WAV_DIR, PNG_DIR, OUT_SCARE, OUT_ROBOT):
        os.makedirs(d, exist_ok=True)
    if not a.manifest:
        names = a.only or list(REG.keys())
        with Pool(a.j) as p:
            res = p.map(build, names)
        pfile = os.path.join(WAV_DIR, "_purposes.txt")
        purposes = {}
        if os.path.exists(pfile):
            for line in open(pfile, encoding="utf-8"):
                k, v = line.rstrip("\n").split("\t", 1)
                purposes[k] = v
        for r in res:
            purposes[r["name"]] = r["purpose"]
            extra = f" loop(diff={r['chk'][0]:.2e}, jump={r['chk'][1]:.2f}x typ)" if r["chk"] else ""
            print(f"{r['name']:32s} {r['dur']:5.2f}s ch={r['ch']} peak={r['peak']:6.2f}{extra}")
        with open(pfile, "w", encoding="utf-8") as f:
            for k in REG:
                if k in purposes:
                    f.write(f"{k}\t{purposes[k]}\n")
    path, rows = write_manifest()
    print("manifest:", path, len(rows), "rows")


if __name__ == "__main__":
    main()
