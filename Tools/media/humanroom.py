"""Engineer voice: keep it human. Gentle low-cut, a touch of close-mic warmth, small workshop room. Usage: humanroom.py <voice root>"""
import os, sys, subprocess, wave
import numpy as np
SR = 24000
def load(p):
    raw = subprocess.run(['ffmpeg', '-v', 'quiet', '-i', p, '-ac', '1', '-ar', str(SR), '-f', 's16le', '-'], capture_output=True, check=True).stdout
    return np.frombuffer(raw, np.int16).astype(np.float32) / 32768.0
def fx(x):
    # tiny early reflections + short diffuse tail (concrete garage, ~0.35 s)
    out = x.copy()
    for d, g in ((0.007, 0.22), (0.013, 0.16), (0.021, 0.12), (0.034, 0.08)):
        k = int(SR * d); out[k:] += x[:-k] * g
    rng = np.random.default_rng(3)
    ir_len = int(SR * 0.35); ir = rng.standard_normal(ir_len).astype(np.float32) * np.exp(-np.linspace(0, 7, ir_len)).astype(np.float32)
    ir *= 0.035
    tail = np.convolve(x, ir)[:len(x)]
    out = out + tail
    # soft limiter
    out = np.tanh(out * 1.2) / np.tanh(1.2)
    return np.concatenate([np.zeros(int(SR * 0.05), np.float32), out, np.zeros(int(SR * 0.25), np.float32)])
def save(p, x):
    x = x / max(1e-4, np.abs(x).max()) * 0.85
    with wave.open(p, 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x * 32767).astype(np.int16).tobytes())
root = sys.argv[1]; n = 0
for lang in ('en', 'ru', 'uz'):
    d = os.path.join(root, lang, 'player')
    if not os.path.isdir(d): continue
    for f in sorted(os.listdir(d)):
        p = os.path.join(d, f)
        if not f.endswith(('.wav', '.mp3')): continue
        out = os.path.splitext(p)[0] + '.wav'
        save(out, fx(load(p)))
        if p != out: os.remove(p)
        n += 1
print('processed', n)
