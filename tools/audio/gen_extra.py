"""Street extras (Pripyat mood): Geiger loop, far civil-defence siren, far loudspeaker.
Original, synthesized, CC0 by project. Usage: python3 gen_extra.py"""
import numpy as np, soundfile as sf, subprocess, os
from scipy import signal
SR = 48000
OUT = os.path.join(os.path.dirname(__file__), '../../Assets/NightBuild/Audio/Ambience')
SRC = '/home/claude/audio_src/extra'
rng = np.random.default_rng(1986)

def ir(sec, decay, stereo=True, bright=3000):
    n = int(sec * SR); t = np.arange(n) / SR
    ch = []
    for _ in range(2 if stereo else 1):
        x = rng.standard_normal(n) * np.exp(-t * 6.9 / decay)
        b, a = signal.butter(2, bright / (SR / 2)); x = signal.lfilter(b, a, x)
        ch.append(x / np.sqrt(np.sum(x ** 2)))
    return np.stack(ch, 1)

def conv(x, h):
    if x.ndim == 1: x = np.stack([x, x], 1)
    return np.stack([signal.fftconvolve(x[:, i], h[:, i]) for i in range(2)], 1)

def echoes(x, taps):
    n = len(x) + int(max(d for d, _ in taps) * SR)
    y = np.zeros((n,) + x.shape[1:]); y[:len(x)] += x
    for d, g in taps:
        k = int(d * SR); y[k:k + len(x)] += x * g
    return y

def lp(x, f, o=2):
    b, a = signal.butter(o, f / (SR / 2)); return signal.lfilter(b, a, x, axis=0)
def bp(x, lo, hi, o=2):
    b, a = signal.butter(o, [lo / (SR / 2), hi / (SR / 2)], 'band'); return signal.lfilter(b, a, x, axis=0)

def write(name, x, peak_db):
    x = x / np.max(np.abs(x)) * 10 ** (peak_db / 20)
    w = f'{SRC}/{name}.wav'; sf.write(w, x, SR, subtype='PCM_24')
    subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-i', w, '-c:a', 'libvorbis', '-q:a', '6', f'{OUT}/{name}.ogg'], check=True)

def geiger(sec=20.0):
    n = int(sec * SR); y = np.zeros(n)
    rate = 3.0 * np.ones(n)
    for _ in range(4):  # bursts
        c = rng.uniform(1, sec - 2); w = rng.uniform(0.3, 1.2)
        t = np.arange(n) / SR; rate += rng.uniform(15, 40) * np.exp(-((t - c) / w) ** 2)
    p = rate / SR; hits = np.nonzero(rng.random(n) < p)[0]
    click = np.zeros(int(0.006 * SR)); tt = np.arange(len(click)) / SR
    for h in hits:
        c = (rng.standard_normal(len(click)) * 0.6 + np.sin(2 * np.pi * rng.uniform(2800, 3600) * tt)) * np.exp(-tt * rng.uniform(700, 1100))
        c *= rng.uniform(0.6, 1.0)
        e = min(n, h + len(click)); y[h:e] += c[:e - h]
    y = bp(y, 700, 9000)
    b, a = signal.iirpeak(3200 / (SR / 2), 4); y = y + 0.8 * signal.lfilter(b, a, y)  # tiny speaker
    y = np.tanh(y * 1.5)
    # loop seam: clicks are sparse, so a 10 ms fade at each end is inaudible
    f = int(0.01 * SR); y[:f] *= np.linspace(0, 1, f); y[-f:] *= np.linspace(1, 0, f)
    return y

def siren(sec=22.0):
    n = int(sec * SR); t = np.arange(n) / SR
    # two-rotor wail: slow spin-up, hold, slow fall
    env_spd = np.interp(t, [0, 5, 8, 11, 15, sec], [0, 1, 0.92, 1, 0.55, 0.0])
    out = np.zeros(n)
    for f0, det in [(390, 1.0), (390 * 1.26, 1.004)]:  # roughly a major third pair
        f = 60 + (f0 - 60) * env_spd * det
        ph = 2 * np.pi * np.cumsum(f) / SR
        tone = sum(np.sin(k * ph) / k ** 1.1 for k in range(1, 9))
        out += tone
    out *= np.clip(env_spd * 1.4, 0, 1) ** 1.5
    out += 0.05 * rng.standard_normal(n) * env_spd  # air rush
    out = lp(out, 1800, 3); out = bp(out, 120, 4000)
    wob = 1 + 0.25 * np.sin(2 * np.pi * 0.13 * t + 1)  # wind modulation of the far sound
    out *= wob
    y = echoes(np.stack([out, out * 0.9], 1), [(0.55, 0.45), (1.3, 0.3), (2.4, 0.2), (3.7, 0.12)])
    y = conv(y, ir(6.0, 5.0, bright=2200))
    y = lp(y, 1500)
    k = int(24.8 * SR); y = y[:k]
    f = int(3 * SR); y[-f:] *= np.linspace(1, 0, f)[:, None] ** 2
    return y

def formant_voice(sec, f0base):
    n = int(sec * SR); t = np.arange(n) / SR
    # syllable rhythm ~4.5/s with phrase pauses
    syl = np.zeros(n); pos = 0.0; vowels = []
    while pos < sec:
        if rng.random() < 0.12: pos += rng.uniform(0.35, 0.7); continue
        d = rng.uniform(0.14, 0.28); a, b = int(pos * SR), int(min(sec, pos + d) * SR)
        syl[a:b] = np.sin(np.linspace(0, np.pi, b - a)) ** 0.6
        vowels.append((a, b, rng.integers(0, 5))); pos += d + rng.uniform(0.01, 0.06)
    contour = f0base * (1 + 0.12 * np.sin(2 * np.pi * 0.35 * t) - 0.08 * (t % 2.3) / 2.3)
    ph = np.cumsum(contour) / SR
    src = signal.sawtooth(2 * np.pi * ph) + 0.15 * rng.standard_normal(n)
    F = [(700, 1200, 2600), (400, 2000, 2600), (300, 2300, 3000), (500, 900, 2400), (350, 700, 2500)]
    out = np.zeros(n)
    for a, b, v in vowels:
        seg = src[max(0, a - 400):b]; acc = np.zeros(len(seg))
        for fc, g in zip(F[v], (1, 0.6, 0.3)):
            bb, aa = signal.iirpeak(fc / (SR / 2), 6); acc += g * signal.lfilter(bb, aa, seg)
        # consonant noise burst at start
        cn = min(len(acc), int(0.03 * SR)); acc[:cn] += bp(rng.standard_normal(cn), 2500, 7000) * 0.5
        out[max(0, a - 400):b] += acc
    return out * (0.15 + syl)

def loudspeaker(sec=12.0):
    lead = 1.6
    t = np.arange(int(lead * SR)) / SR
    chime = np.zeros(len(t))
    for st, f in [(0.0, 660), (0.45, 523)]:
        m = t >= st; tt = t[m] - st
        chime[m] += (np.sin(2 * np.pi * f * tt) + 0.4 * np.sin(2 * np.pi * 2 * f * tt)) * np.exp(-tt * 2.2)
    voice = formant_voice(sec - lead - 1.0, 115)
    x = np.concatenate([chime * 0.6, voice, np.zeros(SR)])
    x = bp(x, 450, 3200, 3); x = np.tanh(x / np.max(np.abs(x)) * 3.0)  # horn speaker
    b, a = signal.iirpeak(1400 / (SR / 2), 3); x = x + 0.7 * signal.lfilter(b, a, x)
    y = echoes(np.stack([x, x * 0.85], 1), [(0.35, 0.55), (0.8, 0.35), (1.5, 0.22)])  # facades
    y = conv(y, ir(4.0, 3.2, bright=2500))
    y = lp(y, 2200)
    y = y[:int((sec + 2) * SR)]
    f = int(2 * SR); y[-f:] *= np.linspace(1, 0, f)[:, None] ** 2
    return y

if __name__ == '__main__':
    os.makedirs(SRC, exist_ok=True)
    write('nb_src_geiger', geiger(), -3)
    write('nb_os_siren_far', siren(), -9)
    write('nb_os_loudspeaker_far', loudspeaker(), -9)
    print('done')
