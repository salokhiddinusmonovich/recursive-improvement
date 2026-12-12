"""UNIT-7 voice chain: lower + slower, subtle ring-mod, quiet whispered double, short metallic room.
Usage: robotize2.py <voice root>  (processes <root>/<lang>/*.mp3|wav, not the player/ folders)"""
import os, sys, subprocess, wave
import numpy as np
SR = 24000
rng = np.random.default_rng(7)
def load(p):
    raw = subprocess.run(['ffmpeg', '-v', 'quiet', '-i', p, '-ac', '1', '-ar', str(SR), '-f', 's16le', '-'], capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.int16).astype(np.float32) / 32768.0
def onepole_lp(x, a):
    y = np.empty_like(x); acc = 0.0
    for i in range(len(x)): acc += a * (x[i] - acc); y[i] = acc
    return y
def envelope(x, ms=12):
    k = max(1, int(SR * ms / 1000)); return np.sqrt(np.convolve(x * x, np.ones(k) / k, 'same'))
def fx(x):
    # pitch down ~3 semitones (also ~16% slower): uncanny weight, still clear
    r = 0.84; n = int(len(x) / r)
    x = np.interp(np.linspace(0, len(x) - 1, n), np.arange(len(x)), x).astype(np.float32)
    t = np.arange(len(x)) / SR
    dry = x
    ring = x * np.sin(2 * np.pi * 61 * t) * 0.22                      # faint metallic edge
    # whispered double: the same words as breath noise, slightly late, high-passed
    noise = rng.standard_normal(len(x)).astype(np.float32)
    noise = noise - onepole_lp(noise, 0.25)
    whisper = noise * envelope(x) * 1.6
    d = int(SR * 0.028); whisper = np.concatenate([np.zeros(d, np.float32), whisper[:-d]])
    out = dry + ring + 0.22 * whisper
    # short metallic room: three combs + light damping
    room = np.zeros_like(out)
    for dl, g in ((0.0131, 0.55), (0.0197, 0.45), (0.0293, 0.35)):
        k = int(SR * dl); c = out.copy()
        for rep in range(1, 4):
            sh = k * rep
            if sh < len(out): c[sh:] += out[:-sh] * (g ** rep)
        room += c
    room = onepole_lp(room / 3.0, 0.35)
    out = 0.75 * out + 0.32 * room
    # gentle saturation
    out = np.tanh(out * 1.6) / np.tanh(1.6)
    return np.concatenate([out, np.zeros(int(SR * 0.3), np.float32)])
def save(p, x):
    x = x / max(1e-4, np.abs(x).max()) * 0.89
    with wave.open(p, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x * 32767).astype(np.int16).tobytes())
root = sys.argv[1]; n = 0
for lang in ('en', 'ru', 'uz'):
    d = os.path.join(root, lang)
    if not os.path.isdir(d): continue
    for f in sorted(os.listdir(d)):
        p = os.path.join(d, f)
        if not os.path.isfile(p) or not f.endswith(('.wav', '.mp3')): continue
        out = os.path.splitext(p)[0] + '.wav'
        save(out, fx(load(p)))
        if p != out: os.remove(p)
        n += 1
print('processed', n)
