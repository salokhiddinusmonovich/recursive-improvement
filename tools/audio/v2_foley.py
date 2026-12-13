#!/usr/bin/env python3
"""Audio v2 / foley: the PLAYER's own foley (footsteps per surface, jump/land, scuffs, cloth, breathing).

Re-runnable. Reads real CC0 / CC BY recordings already downloaded under /home/claude/dl_cc0
(see SRC below for exact files + licences), cuts single events, cleans them (HPF, onset trim,
natural tail with fade, de-click), builds per-surface sets, levels each set to one momentary
loudness target, writes 48 kHz mono WAV masters + OGG (libvorbis q6) and the MANIFEST.

Run:  python3 -I tools/audio/v2_foley.py
Masters: /home/claude/audio_src/v2/foley/   OGG: Assets/NightBuild/Audio/Player/
Loudness convention used here: "M" = max EBU momentary loudness (400 ms window), LUFS.
"""
import os, sys, json, subprocess, random
import numpy as np
import soundfile as sf
from scipy import signal

SR = 48000
DL = '/home/claude/dl_cc0'
OUT = '/home/claude/repo/Assets/NightBuild/Audio/Player'
SCARE = '/home/claude/repo/Assets/NightBuild/Audio/Scare'
MASTER = '/home/claude/audio_src/v2/foley'
PNG = '/home/claude/audio_src/v2_png/foley'
for d in (OUT, MASTER, PNG):
    os.makedirs(d, exist_ok=True)
rng = np.random.default_rng(7)

# ----------------------------------------------------------------------------- sources
OCU_SHA = '514c926efecdb3c7812bf00eedf8e5c8d61dd681'
ZU = {9: '4c8ca812745b12d1bc4322097e7869a861de629e', 10: '538d3bddc49aa1df623de928267b7c7bcdfad7a6',
      11: 'a9b33a0416afc42cff1f4fbbe86b80396819818d', 12: 'd599dc24f1c1be92bf43dd92205bcab18a6b9e3d'}
LAV_SHA = 'f2b6264f9ab89fabc266914c3654685d68c5a39b'
OCU_ATTR = ('"Oculus Audio Pack 01" by Oculus VR, LLC (https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/), '
            'licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Modified: cut, cleaned, layered, re-levelled, re-encoded.')
OWLDIR = 'oga-10/sound-effects-pack/Owlish Media Sound Effects'


def ocu(f):
    return dict(path=f'{DL}/foley_oculus/{f}' if os.path.exists(f'{DL}/foley_oculus/{f}') else f'{DL}/Meta-open-sound/files/corpora/oculus-audio-pack/ogg/{f}',
                url=f'https://github.com/facebookincubator/Meta-open-sound/blob/{OCU_SHA}/corpora/oculus-audio-pack/ogg/{f}',
                author='Oculus VR, LLC (Meta)', lic='CC BY 4.0', attr=OCU_ATTR, short=f)


def zu(n, rel, author, title):
    return dict(path=f'{DL}/foley_oga/oga-{n}/{rel}' if os.path.exists(f'{DL}/foley_oga/oga-{n}/{rel}') else f'{DL}/opengameart-sound-effect-{n}/files/{rel}',
                url=f'https://github.com/zuujis-cc0/opengameart-sound-effect-{n}/blob/{ZU[n]}/{rel}'.replace(' ', '%20'),
                author=f'{author} (OpenGameArt "{title}")', lic='CC0 1.0', attr='CC0, no attribution required', short=rel.split('/')[-1])


def owl(rel):
    return zu(10, f'sound-effects-pack/Owlish Media Sound Effects/{rel}', 'OwlishMedia', 'Sound Effects Pack')


def lav(rel, author):
    return dict(path=f'{DL}/foley_lav/{rel}', url=f'https://github.com/lavenderdotpet/CC0-Public-Domain-Sounds/blob/{LAV_SHA}/{rel}',
                author=author, lic='CC0 1.0', attr='CC0, no attribution required', short=rel.split('/')[-1])


def fant(n):
    return zu(11, f'fantozzis-footsteps-grasssand-stone/Fantozzi-footsteps/Fantozzi-footsteps/flac/Fantozzi-Stone{n}.flac', 'Fantozzi / qubodup', "Fantozzi's Footsteps (Grass/Sand & Stone)")


def cors(n):
    return zu(12, f'42-snow-and-gravel-footsteps/corsica_s-walking_in_snow/Corsica_S-Walking_in_Snow/Corsica_S-Walking_on_snow_covered_gravel_{n:02d}.flac',
              'Corsica_S, cut by qubodup', '42 Snow and Gravel Footsteps')


def rdwet(n):
    return zu(9, f'100-cc0-sfx-2/sfx_100_v2/sfx100v2_footstep_wet_{n:02d}.ogg', 'rubberduck', '100 CC0 SFX #2')


def rdsplash(n):
    return zu(10, f'40-cc0-water-splash-slime-sfx/water-splash-slime-sfx/splash_{n:02d}.ogg', 'rubberduck', '40 CC0 water / splash / slime SFX')


def ezwa(n):
    return zu(12, f'6-short-water-splashes/ezwa-water_splash/ezwa-water_splash/water_splash-{n:02d}.flac', 'qubodup (from pdsounds.org, public domain)', '6 Short water splashes')


def rdwood(n):
    return zu(9, f'100-cc0-sfx-2/sfx_100_v2/sfx100v2_footstep_wood_{n:02d}.ogg', 'rubberduck', '100 CC0 SFX #2')


SHOES_BREATH = owl('Footsteps/shoes_breath.wav')
RUN_SHOES2 = owl('Footsteps/running-shoes-2.wav')
BREATH_MALE = owl('Human/breath-male.wav')
SCARED = owl('Human/scared-breathing.wav')
FREAKED = owl('Human/freakedbreath.wav')
GASP1 = owl('Human/gasp1.wav')
STUMBLE = owl('Footsteps/stumble.wav')
OCU_BREATH = ocu('HMNBrth_MaleBreathing_OS_01.ogg')
SCRAPE1 = zu(10, 'scrapes/scrapes/scrape-1.wav', 'AntumDeluge', 'Scrapes')
CREAK1 = ocu('WOODFric_CreaksCreepy_OS_01.ogg')
CREAK2 = ocu('WOODFric_CreaksCreepy_OS_02.ogg')


def owl202(n):
    return zu(10, f'202-more-sound-effects/MoreSounds/Cloth/Cloth_{n:02d}.wav', 'OwlishMedia', '202 More Sound Effects')


def kencloth(n):
    return lav(f'kenney_rpgaudio/Audio/cloth{n}.ogg', 'Kenney (www.kenney.nl), "RPG Audio"')


# ----------------------------------------------------------------------------- DSP
_cache = {}


def load(src, a=None, b=None):
    p = src['path']
    if p not in _cache:
        r = subprocess.run(['ffmpeg', '-v', 'error', '-i', p, '-f', 'f32le', '-ac', '1', '-ar', str(SR), '-'], capture_output=True, check=True)
        _cache[p] = np.frombuffer(r.stdout, dtype=np.float32).astype(np.float64)
    x = _cache[p]
    i0 = 0 if a is None else int(a * SR)
    i1 = len(x) if b is None else int(b * SR)
    return x[i0:i1].copy()


def bq(x, kind, f, q=0.707, gain=0.0):
    A = 10 ** (gain / 40); w = 2 * np.pi * f / SR; c = np.cos(w); s = np.sin(w); al = s / (2 * q)
    if kind == 'hp':
        b = [(1 + c) / 2, -(1 + c), (1 + c) / 2]; a = [1 + al, -2 * c, 1 - al]
    elif kind == 'lp':
        b = [(1 - c) / 2, 1 - c, (1 - c) / 2]; a = [1 + al, -2 * c, 1 - al]
    elif kind == 'peak':
        b = [1 + al * A, -2 * c, 1 - al * A]; a = [1 + al / A, -2 * c, 1 - al / A]
    elif kind == 'ls':
        sq = 2 * np.sqrt(A) * al
        b = [A * ((A + 1) - (A - 1) * c + sq), 2 * A * ((A - 1) - (A + 1) * c), A * ((A + 1) - (A - 1) * c - sq)]
        a = [(A + 1) + (A - 1) * c + sq, -2 * ((A - 1) + (A + 1) * c), (A + 1) + (A - 1) * c - sq]
    elif kind == 'hs':
        sq = 2 * np.sqrt(A) * al
        b = [A * ((A + 1) + (A - 1) * c + sq), -2 * A * ((A - 1) + (A + 1) * c), A * ((A + 1) + (A - 1) * c - sq)]
        a = [(A + 1) - (A - 1) * c + sq, 2 * ((A - 1) - (A + 1) * c), (A + 1) - (A - 1) * c - sq]
    return signal.lfilter(np.array(b) / a[0], np.array(a) / a[0], x)


def env(x, win=0.002):
    n = max(1, int(win * SR))
    return np.sqrt(np.convolve(x * x, np.ones(n) / n, 'same') + 1e-20)


def onset_trim(x, thr=0.10, pre=0.0015, fade=0.0008):
    """Start 1.5 ms before the first point where the 1 ms envelope reaches thr * its peak."""
    e = env(x, 0.001)
    i = int(np.argmax(e > thr * e.max()))
    s = max(0, i - int(pre * SR))
    y = x[s:].copy()
    nf = int(fade * SR)
    y[:nf] *= 0.5 - 0.5 * np.cos(np.linspace(0, np.pi, nf))
    return y


def tail_trim(x, rel_db=-46, maxlen=0.6, minlen=0.08, fade=0.04):
    """Cut where the 10 ms envelope stays below peak+rel_db (natural decay), cosine fade out."""
    e = 20 * np.log10(env(x, 0.010))
    pk = e.max()
    above = np.where(e > pk + rel_db)[0]
    end = above[-1] if len(above) else len(x)
    end = int(np.clip(end + 0.01 * SR, minlen * SR, min(maxlen * SR, len(x))))
    y = x[:end].copy()
    nf = min(int(fade * SR), end // 2)
    y[-nf:] *= (0.5 + 0.5 * np.cos(np.linspace(0, np.pi, nf))) ** 1.5
    return y


def fade_io(y, fi=0.001, fo=0.03):
    y = y.copy()
    a = int(fi * SR); b = int(fo * SR)
    if a: y[:a] *= 0.5 - 0.5 * np.cos(np.linspace(0, np.pi, a))
    if b: y[-b:] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, b))
    return y


def kw(x):
    b1 = [1.53512485958697, -2.69169618940638, 1.19839281085285]; a1 = [1, -1.69065929318241, 0.73248077421585]
    b2 = [1.0, -2.0, 1.0]; a2 = [1, -1.99004745483398, 0.99007225036621]
    return signal.lfilter(b2, a2, signal.lfilter(b1, a1, x))


def mom_max(x):
    k = kw(np.concatenate([x, np.zeros(int(0.4 * SR))]))
    n = int(0.4 * SR); hop = int(0.01 * SR)
    c = np.concatenate([[0], np.cumsum(k * k)])
    ms = [(c[i + n] - c[i]) / n for i in range(0, max(1, len(k) - n), hop)]
    return -0.691 + 10 * np.log10(max(ms) + 1e-20)


def integ(x):
    """Gated integrated loudness (BS.1770, simplified)."""
    k = kw(x); n = int(0.4 * SR); hop = int(0.1 * SR)
    bl = np.array([np.mean(k[i:i + n] ** 2) for i in range(0, len(k) - n, hop)]) + 1e-20
    L = -0.691 + 10 * np.log10(bl); bl = bl[L > -70]
    g = -0.691 + 10 * np.log10(bl.mean()) - 10
    bl = bl[-0.691 + 10 * np.log10(bl) > g]
    return -0.691 + 10 * np.log10(bl.mean())


def tpeak(x):
    return 20 * np.log10(np.max(np.abs(signal.resample_poly(x, 4, 1))) + 1e-12)


def gain_to(x, target):
    return x * 10 ** ((target - mom_max(x)) / 20)


def repitch(x, ratio):
    """ratio > 1 = higher. Simple varispeed (pitch + duration), like slowing tape."""
    if abs(ratio - 1) < 1e-4:
        return x
    n = int(round(len(x) / ratio))
    return signal.resample_poly(x, n, len(x)) if len(x) < 200000 else signal.resample(x, n)


def soften(x, attack=0.022, lp=3800):
    """Crouch / sneak: roll the foot down instead of striking (slow attack), darker, shorter."""
    y = bq(x, 'lp', lp, 0.6)
    y = bq(y, 'hs', 2500, 0.7, -4)
    n = int(attack * SR)
    ramp = np.ones(len(y)); m = min(n, len(y))
    ramp[:m] = np.linspace(0.18, 1, m) ** 1.6
    return onset_trim(y * ramp, 0.08)


def place(base, layer, offset, g):
    i = int(offset * SR)
    out = np.zeros(max(len(base), i + len(layer)))
    out[:len(base)] += base
    out[i:i + len(layer)] += layer * g
    return out


def onsets(x, min_gap=0.25, rise_db=12, floor_add=14):
    """Step onsets in a sequence recording: fast envelope rise above floor."""
    hop = int(0.002 * SR)
    e = env(x, 0.003)[::hop]
    db = 20 * np.log10(e)
    fl = np.percentile(db, 15)
    look = int(0.04 / 0.002)
    res = []
    for i in range(look, len(db)):
        if db[i] > fl + floor_add and db[i] - db[i - look:i].min() > rise_db:
            if not res or (i - res[-1]) * 0.002 > min_gap:
                res.append(i)
    return [r * 0.002 for r in res]


def valleys(x, smooth=0.03, min_depth=7):
    """Cut points between breaths: envelope minima at least min_depth dB under both neighbouring peaks."""
    hop = int(0.005 * SR)
    e = 20 * np.log10(env(x, smooth)[::hop])
    mins = signal.argrelmin(e, order=12)[0]
    out = []
    for m in mins:
        l = e[max(0, m - 80):m]; r = e[m:m + 80]
        if len(l) and len(r) and min(l.max(), r.max()) - e[m] > min_depth:
            out.append(m * hop / SR)
    return out


# ----------------------------------------------------------------------------- output
MAN = []          # manifest rows
CREDITS = set()   # CC BY attributions


def finalize(name, x, target, srcs, purpose, folder=OUT, kind='one-shot', loop=False, hp=35):
    x = bq(np.asarray(x, dtype=np.float64), 'hp', hp, 0.7)
    if not loop:
        x = fade_io(x, 0.0005, min(0.02, len(x) / SR / 4))
    if target is not None:
        x = gain_to(x, target) if not loop else x * 10 ** ((target - integ(x)) / 20)
    tp = tpeak(x)
    if tp > -1.2:   # never pin: just turn the whole file down (keeps the transient)
        x *= 10 ** ((-1.2 - tp) / 20)
    wav = f'{MASTER}/{name}.wav'
    sf.write(wav, x.astype(np.float32), SR, subtype='FLOAT')
    ogg = f'{folder}/{name}.ogg'
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '6', '-ar', str(SR), '-ac', '1', ogg], check=True)
    for s in srcs:
        if s['lic'].startswith('CC BY'):
            CREDITS.add(s['attr'])
    MAN.append(dict(name=f'{name}.ogg', folder=os.path.basename(folder), purpose=purpose, dur=len(x) / SR, loop=loop,
                    srcs=sorted({(s['short'], s['url'], s['author'], s['lic']) for s in srcs})))
    return x


def prep(x, hp=35):
    x = bq(np.asarray(x, dtype=np.float64), 'hp', hp, 0.7)
    return fade_io(x, 0.0005, min(0.02, len(x) / SR / 4))


def group_target(xs, nominal, spreads=None, tp_max=-1.5):
    """One loudness target for a whole set, lowered if needed so the most peaky take still
    fits under tp_max without any limiting (keeps every transient intact)."""
    spreads = spreads or [0.0] * len(xs)
    allowed = []
    for x, sp in zip(xs, spreads):
        y = prep(x)
        allowed.append(mom_max(y) + (tp_max - tpeak(y)) - sp)
    t = min(nominal, min(allowed))
    LOWERED.append((nominal, round(t, 1)))
    return t


LOWERED = []


def finalize_group(items, nominal, key, spread=True):
    """items: list of (name, x, srcs, purpose)."""
    sp = [SPREAD[i % 8] * 0.6 if spread else 0.0 for i in range(len(items))]
    t = group_target([it[1] for it in items], nominal, sp)
    SETLVL[key] = round(t, 1)
    for (n, x, s_, pu), d in zip(items, sp):
        finalize(n, x, t + d, s_, pu)


def var_pitch_eq(x, k):
    """Fill-in variant k of a real take: small varispeed + gentle tilt (documented as a variant)."""
    ratios = [0.965, 1.035, 0.985, 1.02, 0.95, 1.05]
    y = repitch(x, ratios[k % len(ratios)])
    if k % 2 == 0:
        y = bq(bq(y, 'ls', 220, 0.7, 1.5), 'hs', 4500, 0.7, -1.5)
    else:
        y = bq(bq(y, 'ls', 220, 0.7, -1.5), 'hs', 4500, 0.7, 1.5)
    return y


def take(src, a=None, b=None, hp=60, thr=0.10, rel_db=-46, maxlen=0.6, fade=0.04):
    x = load(src, a, b)
    x = bq(x, 'hp', hp, 0.7)
    x = onset_trim(x, thr)
    return tail_trim(x, rel_db, maxlen, fade=fade)


# ----------------------------------------------------------------------------- footsteps
TGT = dict(walk=-26.0, run=-25.0, crouch=-31.0)   # max momentary; capped so true peak stays <= -1.5 dBTP without limiting
SETLVL = {}
SPREAD = [0.0, -0.6, 0.5, -0.3, 0.7, -0.7, 0.3, -0.2]   # natural variation inside the set (dB)


PENDING = []


def write_set(surface, gait, takes, purpose):
    PENDING.append((surface, gait, takes, purpose))


def flush_sets():
    """One loudness per gait across ALL surfaces (so changing floor never jumps in level)."""
    for gait in ['walk', 'run', 'crouch']:
        allx = []
        for surface, g, takes, purpose in PENDING:
            if g == gait:
                allx += [(x, SPREAD[i % 8]) for i, (x, _, _) in enumerate(takes)]
        al = []
        for x, sp in allx:
            y = prep(x); al.append(mom_max(y) + (-1.5 - tpeak(y)) - sp)
        al = np.array(al)
        print(gait, 'allowed pctl 0/5/50', np.percentile(al, [0, 5, 50]).round(1))
        t = TGT[gait]
        for surface, g, takes, purpose in PENDING:
            if g == gait:
                _write_set(surface, gait, takes, purpose, t)


def _write_set(surface, gait, takes, purpose, t):
    """takes: list of (array, [srcs], note)."""
    if t is None: t = group_target([x for x, _, _ in takes], TGT[gait], [SPREAD[i % 8] for i in range(len(takes))])
    SETLVL[f'{surface}_{gait}'] = round(t, 1)
    for i, (x, srcs, note) in enumerate(takes):
        y = prep(x)
        allowed = mom_max(y) + (-1.5 - tpeak(y))      # loudest this take can be with TP <= -1.5
        k = 0
        while allowed < t - 1.0 and k < 4:            # spiky heel click: soften it with a gentle top shelf (EQ, not a limiter)
            x = bq(x, 'hs', 5000, 0.7, -1.5); y = prep(x); k += 1
            allowed = mom_max(y) + (-1.5 - tpeak(y))
        if k:
            note += f', top shelf -{1.5 * k:.1f} dB to tame the click'
        tt = min(t + SPREAD[i % 8], allowed)
        if tt < t - 1.5:
            print('  WARN set spread', surface, gait, i + 1, round(tt - t, 1))
        finalize(f'nb_pl_step_{surface}_{gait}_{i + 1:02d}', x, tt, srcs, f'{purpose} ({note})')


def seq_takes(src, regions, min_gap, n, maxlen, rel_db=-40, hp=70, min_allowed=None):
    """Cut single steps from a sequence recording; return n cleanest (well isolated) steps."""
    cands = []
    for a, b in regions:
        x = load(src, a, b)
        xs = bq(x, 'hp', hp, 0.7)
        ons = onsets(xs, min_gap=min_gap)
        for j, o in enumerate(ons):
            nxt = ons[j + 1] if j + 1 < len(ons) else o + maxlen + 0.05
            s0 = max(0, o - 0.03)
            seg = xs[int(s0 * SR):int(min(nxt - 0.01, o + maxlen) * SR)]
            if len(seg) < 0.08 * SR:
                continue
            pre = xs[max(0, int((o - 0.06) * SR)):int((o - 0.01) * SR)]
            pk = np.max(np.abs(seg))
            iso = 20 * np.log10(pk / (np.sqrt(np.mean(pre ** 2)) + 1e-9)) if len(pre) else 0
            crest = 20 * np.log10(pk / (np.sqrt(np.mean(seg ** 2)) + 1e-9))
            cands.append((iso - 0.8 * crest, a + o, seg))     # well isolated, not spiky
    cands.sort(key=lambda c: -c[0])
    best = cands[:n * 3]
    out = []
    pool = []
    for iso, t, seg in best:
        y = tail_trim(onset_trim(seg, 0.12), rel_db, maxlen)
        yy = prep(y)
        pool.append((mom_max(yy) + (-1.5 - tpeak(yy)), t, y))
    if min_allowed is not None:            # drop spiky takes that could not reach the set level without limiting
        ok = [p for p in pool if p[0] >= min_allowed]
        pool = ok if len(ok) >= n else sorted(pool, key=lambda p: -p[0])[:n]
    pool.sort(key=lambda p: p[1])
    idx = np.linspace(0, len(pool) - 1, n).round().astype(int)
    return [(pool[i][2], pool[i][1]) for i in idx]


def footsteps():
    OC = lambda s, g, k: ocu(f'FEETHmn_Shoe{s}{g}_OS_{k:02d}.ogg')
    # ---------------- concrete (institute floors): Oculus concrete + Fantozzi stone
    cw = [(take(OC('Concrete', 'Walk', k)), [OC('Concrete', 'Walk', k)], f'Oculus concrete walk take {k}') for k in range(1, 6)]
    for n in ['L1', 'R2', 'L3']:
        y = take(fant(n), hp=70, maxlen=0.32)
        y = bq(bq(y, 'peak', 3000, 1.0, -2), 'ls', 150, 0.7, 2)  # closer to the Oculus shoe colour
        cw.append((y, [fant(n)], f'Fantozzi stone step {n}, matched EQ'))
    write_set('concrete', 'walk', cw, 'Player walking on concrete')
    cr = [(take(OC('Concrete', 'Run', k)), [OC('Concrete', 'Run', k)], f'Oculus concrete run take {k}') for k in range(1, 6)]
    for k, base in enumerate([1, 3, 5]):
        cr.append((var_pitch_eq(cr[base - 1][0], k), [OC('Concrete', 'Run', base)], f'variant of run take {base} (varispeed/tilt)'))
    write_set('concrete', 'run', cr, 'Player running on concrete, harder heel')
    cc = []
    for k, (base, ratio) in enumerate([(2, 1.0), (4, 0.97), (5, 1.03), (1, 0.99)]):
        y = soften(repitch(cw[base - 1][0], ratio))
        cc.append((tail_trim(y, -40, 0.25), cw[base - 1][1], f'soft roll-on version of walk take {base}'))
    write_set('concrete', 'crouch', cc, 'Player sneaking on concrete (soft)')

    # ---------------- tile / terrazzo: hard-soled shoes on a hard smooth floor (Owlish), brighter
    tw = seq_takes(SHOES_BREATH, [(0.3, 30), (40, 53), (55, 75)], 0.35, 8, 0.42, rel_db=-38, min_allowed=TGT['walk'] - 1.0)
    tws = []
    for y, t in tw:
        y = bq(bq(y, 'peak', 4200, 0.9, 2.5), 'hp', 90, 0.7)   # glassy terrazzo click
        tws.append((y, [SHOES_BREATH], f'hard shoe step @ {t:.2f}s of shoes_breath.wav'))
    write_set('tile', 'walk', tws, 'Player walking on terrazzo / ceramic tile')
    tr = seq_takes(RUN_SHOES2, [(0, 8.6)], 0.2, 8, 0.3, rel_db=-36, min_allowed=TGT['run'] - 1.0)
    write_set('tile', 'run', [(bq(y, 'peak', 4200, 0.9, 2.0), [RUN_SHOES2], f'running step @ {t:.2f}s of running-shoes-2.wav') for y, t in tr], 'Player running on tile')
    tc = []
    for k, i in enumerate([1, 3, 5, 6]):
        y = soften(tws[i][0], 0.02, 4500)
        tc.append((tail_trim(y, -38, 0.22), tws[i][1], f'soft roll-on version of tile walk {i + 1}'))
    write_set('tile', 'crouch', tc, 'Player sneaking on tile (soft)')

    # ---------------- metal grate / stairs (Oculus metal)
    mw = [(take(OC('Metal', 'Walk', k), maxlen=0.7, rel_db=-50), [OC('Metal', 'Walk', k)], f'Oculus metal walk take {k}') for k in range(1, 6)]
    for k, base in enumerate([2, 4, 1]):
        mw.append((var_pitch_eq(mw[base - 1][0], k + 1), [OC('Metal', 'Walk', base)], f'variant of metal walk take {base} (varispeed/tilt)'))
    write_set('metal', 'walk', mw, 'Player walking on metal grate / stairs')
    mr = [(take(OC('Metal', 'Run', k), maxlen=0.6, rel_db=-50), [OC('Metal', 'Run', k)], f'Oculus metal run take {k}') for k in range(1, 6)]
    for k, base in enumerate([1, 2, 4]):
        mr.append((var_pitch_eq(mr[base - 1][0], k), [OC('Metal', 'Run', base)], f'variant of metal run take {base} (varispeed/tilt)'))
    write_set('metal', 'run', mr, 'Player running on metal grate / stairs')
    mc = []
    for k, base in enumerate([3, 5, 2, 4]):
        y = soften(repitch(mw[base - 1][0], [1.0, 0.98, 1.02, 0.99][k]), 0.025, 3500)
        mc.append((tail_trim(y, -44, 0.4), mw[base - 1][1], f'soft roll-on version of metal walk {base}'))
    write_set('metal', 'crouch', mc, 'Player sneaking on metal (soft, grate still rings)')

    # ---------------- wood: Oculus wood + rubberduck wood, with real floorboard creak grains under some steps
    creak_src = [(CREAK1, 0.42, 0.66), (CREAK1, 0.58, 0.86), (CREAK1, 0.74, 0.98), (CREAK1, 2.45, 2.78), (CREAK1, 2.82, 3.08), (CREAK2, 0.30, 0.62)]
    grains = []
    for s, a, b in creak_src:
        g = repitch(load(s, a, a + 0.16), 0.74)         # lower, woodier, shorter: floorboard rather than door hinge
        g = bq(bq(g, 'hp', 250, 0.7), 'lp', 4500, 0.7)
        grains.append((fade_io(g, 0.012, 0.09), s))

    def creaky(y, srcs, gi, g_db, off):
        g, s = grains[gi % len(grains)]
        pk = np.max(np.abs(y))
        out = place(y, g / (np.max(np.abs(g)) + 1e-9) * pk, off, 10 ** (g_db / 20))
        return out, srcs + [s]
    ww = []
    for k in range(1, 6):
        ww.append([take(OC('Wood', 'Walk', k)), [OC('Wood', 'Walk', k)], f'Oculus wood walk take {k}'])
    for n in [1, 2, 4]:
        y = take(rdwood(n), hp=70)
        ww.append([bq(y, 'ls', 200, 0.7, 2), [rdwood(n)], f'rubberduck wood step {n}'])
    for i, (gi, gdb, off) in zip([1, 3, 5, 6], [(0, -17, 0.05), (3, -18, 0.07), (1, -16, 0.04), (5, -19, 0.06)]):
        ww[i][0], ww[i][1] = creaky(ww[i][0], ww[i][1], gi, gdb, off)
        ww[i][2] += ' + floorboard creak grain'
    write_set('wood', 'walk', [tuple(t) for t in ww], 'Player walking on old creaky wooden floor')
    wr = [[take(OC('Wood', 'Run', k)), [OC('Wood', 'Run', k)], f'Oculus wood run take {k}'] for k in [1, 2, 3, 5]]   # take 4 too spiky
    for k, base in enumerate([2, 3, 5, 1]):
        bi = [1, 2, 3, 5].index(base)
        wr.append([var_pitch_eq(wr[bi][0], k), list(wr[bi][1]), f'variant of wood run take {base} (varispeed/tilt)'])
    for i, (gi, gdb, off) in zip([0, 4, 6], [(2, -19, 0.03), (4, -20, 0.04), (0, -19, 0.035)]):
        wr[i][0], wr[i][1] = creaky(wr[i][0], wr[i][1], gi, gdb, off)
        wr[i][2] += ' + creak grain'
    write_set('wood', 'run', [tuple(t) for t in wr], 'Player running on old wooden floor')
    wc = []
    for k, (base, gi) in enumerate([(1, 3), (4, 0), (5, 5), (2, None)]):
        y = soften(ww[base - 1][0] if base <= 5 else ww[base][0], 0.025, 3500)
        y = tail_trim(y, -42, 0.3)
        srcs = list(ww[base - 1][1]); note = f'soft roll-on version of wood walk {base}'
        if gi is not None:   # sneaking is when creaks betray you
            g, s = grains[gi]
            y = place(y, g / np.max(np.abs(g)) * np.max(np.abs(y)), 0.06, 10 ** (-11 / 20)); srcs.append(s); note += ' + louder creak'
        wc.append((y, srcs, note))
    write_set('wood', 'crouch', wc, 'Player sneaking on wood (soft, creaks)')

    # ---------------- asphalt (street): stone/concrete steps outdoors + a little grit from real dirt steps
    grit = []
    for k in range(1, 6):
        g = bq(load(OC('Dirt', 'Walk', k)), 'hp', 2500, 0.7)
        grit.append((tail_trim(onset_trim(g, 0.1), -40, 0.3), OC('Dirt', 'Walk', k)))

    def gritty(y, srcs, k, gdb=-14):
        g, s = grit[k % 5]
        out = place(y, g / np.max(np.abs(g)) * np.max(np.abs(y)), 0.004, 10 ** (gdb / 20))
        return bq(out, 'hs', 6000, 0.7, -2), srcs + [s]
    aw = []
    for k, n in enumerate(['L1', 'L2', 'L3', 'R1', 'R2', 'R3']):
        y = take(fant(n), hp=70, maxlen=0.32)
        y, s = gritty(y, [fant(n)], k, -15)
        aw.append((y, s, f'Fantozzi stone step {n} + dirt grit'))
    for k in [2, 4]:
        y, s = gritty(take(OC('Concrete', 'Walk', k)), [OC('Concrete', 'Walk', k)], k + 1, -13)
        aw.append((y, s, f'Oculus concrete walk {k} + dirt grit'))
    write_set('asphalt', 'walk', aw, 'Player walking on street asphalt (with grit)')
    ar = []
    for k in range(1, 6):
        y, s = gritty(take(OC('Concrete', 'Run', k)), [OC('Concrete', 'Run', k)], k, -12)
        ar.append((bq(y, 'ls', 180, 0.7, 1.5), s, f'Oculus concrete run {k} + dirt grit'))
    for j, k in enumerate([3, 4, 1]):
        y, s = gritty(var_pitch_eq(take(OC('Concrete', 'Run', k)), j + 3), [OC('Concrete', 'Run', k)], j + 2, -11)
        ar.append((bq(y, 'ls', 180, 0.7, 1.5), s, f'variant of Oculus concrete run {k} (varispeed/tilt) + other dirt grit'))
    write_set('asphalt', 'run', ar, 'Player running on asphalt')
    ac = []
    for k, i in enumerate([0, 3, 5, 6]):
        y = soften(aw[i][0], 0.02, 4500)
        ac.append((tail_trim(y, -40, 0.26), aw[i][1], f'soft roll-on version of asphalt walk {i + 1}'))
    write_set('asphalt', 'crouch', ac, 'Player sneaking on asphalt (soft)')

    # ---------------- gravel / debris: Oculus dirt (crunch) + Corsica gravel
    gw = [(take(OC('Dirt', 'Walk', k), maxlen=0.5, rel_db=-42), [OC('Dirt', 'Walk', k)], f'Oculus dirt/gravel walk take {k}') for k in range(1, 6)]
    for n in [5, 9, 12]:
        y = take(cors(n), hp=120, maxlen=0.45, rel_db=-30, fade=0.08)   # higher floor in this recording: shorter tail
        gw.append((bq(y, 'hs', 5000, 0.7, 2), [cors(n)], f'Corsica gravel step {n} (snow-covered gravel)'))
    write_set('gravel', 'walk', gw, 'Player walking on gravel / debris')
    gr = [(take(OC('Dirt', 'Run', k), maxlen=0.4, rel_db=-42), [OC('Dirt', 'Run', k)], f'Oculus dirt/gravel run take {k}') for k in range(1, 6)]
    for k, n in enumerate([8, 10, 14]):
        y = take(cors(n), hp=120, maxlen=0.32, rel_db=-28, fade=0.06)
        gr.append((bq(repitch(y, 1.04), 'hs', 5000, 0.7, 2), [cors(n)], f'Corsica gravel step {n}, tightened'))
    write_set('gravel', 'run', gr, 'Player running on gravel / debris')
    gc = []
    for k, i in enumerate([0, 2, 3, 4]):
        y = soften(gw[i][0], 0.03, 5000)
        gc.append((tail_trim(y, -38, 0.35), gw[i][1], f'soft roll-on version of gravel walk {i + 1}'))
    write_set('gravel', 'crouch', gc, 'Player sneaking on gravel (soft crunch)')

    # ---------------- wet / puddle: real wet footsteps + concrete steps layered with real splashes
    spl = []
    for s in [rdsplash(9), rdsplash(6), rdsplash(15), rdsplash(10), ezwa(5), ezwa(2), rdsplash(14), rdsplash(13)]:
        g = bq(load(s), 'hp', 250, 0.7)
        spl.append((tail_trim(onset_trim(g, 0.1), -36, 0.38, fade=0.08), s))

    def splashy(y, srcs, k, gdb, off=0.008):
        g, s = spl[k % len(spl)]
        out = place(y, g / np.max(np.abs(g)) * np.max(np.abs(y)), off, 10 ** (gdb / 20))
        return out, srcs + [s]
    wet_w = []
    for n in [1, 2, 3]:
        wet_w.append((take(rdwet(n), hp=70, rel_db=-44), [rdwet(n)], f'rubberduck wet footstep {n}'))
    for j, k in enumerate([1, 2, 3, 4, 5]):
        y, s = splashy(take(OC('Concrete', 'Walk', k)), [OC('Concrete', 'Walk', k)], j, -6)
        wet_w.append((y, s, f'Oculus concrete walk {k} + real splash layer'))
    write_set('wet', 'walk', wet_w, 'Player walking through puddles / wet floor')
    wet_r = []
    for j, k in enumerate([1, 2, 3, 4, 5, 1, 3, 5]):
        base = take(OC('Concrete', 'Run', k))
        if j >= 5:
            base = var_pitch_eq(base, j)
        y, s = splashy(base, [OC('Concrete', 'Run', k)], j + 2, -3, 0.006)
        wet_r.append((y, s, f'Oculus concrete run {k}{" variant" if j >= 5 else ""} + bigger splash'))
    write_set('wet', 'run', wet_r, 'Player running through puddles')
    wet_c = []
    for j, k in enumerate([2, 4, 5, 1]):
        y, s = splashy(soften(take(OC('Concrete', 'Walk', k)), 0.025, 4000), [OC('Concrete', 'Walk', k)], j + 4, -5, 0.015)
        wet_c.append((tail_trim(y, -40, 0.4), s, f'soft concrete walk {k} + small splash'))
    write_set('wet', 'crouch', wet_c, 'Player sneaking through water (soft)')


# ----------------------------------------------------------------------------- cloth, jump, land, scuff
def cloth_grains(src, length, n_max, min_gap=0.12):
    x = bq(load(src), 'hp', 120, 0.7)
    ons = onsets(x, min_gap=min_gap, rise_db=9, floor_add=12)
    out = []
    for o in ons:
        s = max(0, o - 0.01)
        seg = x[int(s * SR):int((s + length + 0.05) * SR)]
        if len(seg) < length * SR * 0.7:
            continue
        y = tail_trim(onset_trim(seg, 0.15, pre=0.003, fade=0.002), -36, length, fade=min(0.06, length / 3))
        out.append(y)
        if len(out) >= n_max:
            break
    return out


def cloth_jump_land_scuff():
    OCC = lambda k: ocu(f'CLOTHMvmt_ClothingMovement_OS_{k:02d}.ogg')
    # cloth walk: short jacket brushes (Owlish cloth + Kenney cloth + Oculus clothing)
    pool = []
    for k in [1, 2, 3, 6, 7]:
        for g in cloth_grains(owl202(k), 0.26, 2):
            pool.append((g, [owl202(k)], f'grain of Owlish Cloth_{k:02d}'))
    for k in [1, 2, 3]:
        for g in cloth_grains(kencloth(k), 0.26, 1):
            pool.append((g, [kencloth(k)], f'Kenney cloth{k}'))
    sel = pool[:6] if len(pool) >= 6 else pool
    finalize_group([(f'nb_pl_cloth_walk_{i + 1:02d}', bq(g, 'lp', 9000, 0.7), s, f'Jacket rustle per walking step ({note})') for i, (g, s, note) in enumerate(sel)], -27, 'cloth_walk')
    print('cloth walk pool', len(pool))
    # cloth run: bigger swishes from Oculus clothing movement + Owlish
    pool = []
    for k in [1, 2, 3, 4]:
        for g in cloth_grains(OCC(k), 0.42, 2, 0.2):
            pool.append((g, [OCC(k)], f'grain of Oculus ClothingMovement {k}'))
    for k in [6, 1]:
        for g in cloth_grains(owl202(k), 0.42, 2, 0.2):
            pool.append((g, [owl202(k)], f'grain of Owlish Cloth_{k:02d}'))
    finalize_group([(f'nb_pl_cloth_run_{i + 1:02d}', g, s, f'Jacket swish per running step ({note})') for i, (g, s, note) in enumerate(pool[:6])], -25, 'cloth_run')
    print('cloth run pool', len(pool))
    # cloth turn: whole movements
    G = []
    for i, k in enumerate([1, 3, 4]):
        y = tail_trim(onset_trim(bq(load(OCC(k)), 'hp', 100, 0.7), 0.08, pre=0.004, fade=0.003), -44, 1.2, fade=0.12)
        G.append((f'nb_pl_cloth_turn_{i + 1:02d}', y, [OCC(k)], f'Body turn / jacket movement (Oculus ClothingMovement {k})'))
    finalize_group(G, -27, 'cloth_turn', spread=False)
    G = []

    # jump: push-off (toe scuff from a run take) + jacket whoosh
    for i, (rk, ck) in enumerate([(2, 2), (4, 4)]):
        push = take(ocu(f'FEETHmn_ShoeConcreteRun_OS_{rk:02d}.ogg'))
        push = bq(push, 'hp', 300, 0.7) * 0.8
        sw = tail_trim(onset_trim(bq(load(OCC(ck)), 'hp', 150, 0.7), 0.08, pre=0.003), -40, 0.5, fade=0.15)
        y = place(push, sw / np.max(np.abs(sw)) * np.max(np.abs(push)), 0.02, 10 ** (-5 / 20))
        G.append((f'nb_pl_jump_{i + 1:02d}', y, [ocu(f'FEETHmn_ShoeConcreteRun_OS_{rk:02d}.ogg'), OCC(ck)], 'Jump push-off: shoe + jacket whoosh'))
    finalize_group(G, -25, 'jump', spread=False)
    G = []
    # land: Oculus landings + small cloth thump
    for surf in ['Concrete', 'Metal', 'Wood']:
        for k in [1, 2]:
            s = ocu(f'FEETHmn_Shoe{surf}Land_OS_{k:02d}.ogg')
            y = take(s, hp=40, maxlen=0.8, rel_db=-52, fade=0.08)
            c = cloth_grains(owl202(6 if k == 1 else 2), 0.25, 1)[0]
            y = place(y, c / np.max(np.abs(c)) * np.max(np.abs(y)), 0.012, 10 ** (-14 / 20))
            G.append((f'nb_pl_land_{surf.lower()}_{k:02d}', y, [s, owl202(6 if k == 1 else 2)], f'Landing from a jump/fall on {surf.lower()} (+ jacket)'))
    finalize_group(G, -19.5, 'land')
    G = []
    # scuffs: shoe stumble events + a short shoe drag
    st = [(0.165, 0.34), (0.345, 0.52)]
    for i, (a, b) in enumerate(st):
        y = tail_trim(onset_trim(bq(load(STUMBLE, a, b), 'hp', 80, 0.7), 0.1), -40, 0.3)
        G.append((f'nb_pl_scuff_{i + 1:02d}', y, [STUMBLE], 'Shoe scuff / stumble on hard floor'))
    y = bq(bq(load(SCRAPE1, 0.30, 0.62), 'hp', 200, 0.7), 'lp', 9000, 0.7)
    e = np.linspace(0, 1, len(y))
    y = y * np.minimum(1, e / 0.08) * (1 - e) ** 1.2
    G.append(('nb_pl_scuff_03', onset_trim(y, 0.1), [SCRAPE1], 'Short shoe drag / scuff'))
    finalize_group(G, -27, 'scuff', spread=False)


# ----------------------------------------------------------------------------- breathing (real only)
def breath_events(src, cuts_pad=0.02):
    x = load(src)
    v = valleys(bq(x, 'hp', 80, 0.7))
    return x, v


def cut(x, a, b, fi=0.012, fo=0.05, hp=90):
    y = bq(x[int(a * SR):int(b * SR)], 'hp', hp, 0.7)
    return fade_io(y, fi, fo)


def breathing():
    # Oculus male heavy breathing: alternating louder exhale / softer, brighter inhale, no pause.
    x, v = breath_events(OCU_BREATH)
    print('ocu valleys', [round(t, 2) for t in v])
    segs = [(v[i], v[i + 1]) for i in range(len(v) - 1)]
    feats = []
    for a, b in segs:
        y = x[int(a * SR):int(b * SR)]
        sp = np.abs(np.fft.rfft(y * np.hanning(len(y)))); f = np.fft.rfftfreq(len(y), 1 / SR)
        feats.append((a, b, 20 * np.log10(np.sqrt(np.mean(y ** 2)) + 1e-9), (sp * f).sum() / sp.sum()))
    for fx in feats:
        print('  seg %.2f-%.2f rms %.1f cent %.0f' % fx)
    ins, outs = [], []
    for i, (a, b, r, c) in enumerate(feats):
        if b - a < 0.25 or b - a > 1.4 or a > 8.2:
            continue
        nb = [feats[j][2] for j in (i - 1, i + 1) if 0 <= j < len(feats)]
        (outs if r > np.mean(nb) else ins).append((a, b))
    print('ins', ins, 'outs', outs)
    finalize_group([(f'nb_pl_breath_run_in_{i + 1:02d}', cut(x, a - 0.01, b + 0.02, 0.02, 0.06), [OCU_BREATH], 'Running breath, inhale (one-shot)') for i, (a, b) in enumerate(ins[:4])], -27, 'breath_in')
    finalize_group([(f'nb_pl_breath_run_out_{i + 1:02d}', cut(x, a - 0.01, b + 0.02, 0.015, 0.08), [OCU_BREATH], 'Running breath, exhale (one-shot)') for i, (a, b) in enumerate(outs[:4])], -25, 'breath_out')
    # exhausted: longer ragged clusters (2-4 breaths)
    ex = [(max(0.0, v[0] - 0.53) if v[0] > 0.6 else 0.0, v[3] if len(v) > 3 else 2.1)]
    vv = [t for t in v if t > 5.0]
    if len(vv) >= 4:
        ex.append((vv[0], vv[3]))
    xb, vb = breath_events(BREATH_MALE)
    ex.append((0.15, 2.0))   # Owlish breath-male, the first two hard recovery breaths
    for i, (a, b) in enumerate(ex[:3]):
        src = OCU_BREATH if i < 2 else BREATH_MALE
        xx = x if i < 2 else xb
        finalize(f'nb_pl_breath_exhausted_{i + 1:02d}', cut(xx, a, b, 0.02, 0.15), -24, [src], 'Exhausted ragged breathing (2-4 breaths)')
    # scared: shaky continuous breathing (Owlish scared-breathing), 3 cuts on valleys
    xs, vs = breath_events(SCARED)
    print('scared valleys', [round(t, 2) for t in vs])
    picks = [(0.8, 2.6), (3.2, 5.6), (9.8, 12.0)]
    sc = []
    for a, b in picks:
        a2 = min(vs, key=lambda t: abs(t - a)) if vs else a
        b2 = min(vs, key=lambda t: abs(t - b)) if vs else b
        if b2 - a2 < 1.0:
            a2, b2 = a, b
        sc.append((a2, b2))
    for i, (a, b) in enumerate(sc):
        finalize(f'nb_pl_breath_scared_{i + 1:02d}', cut(xs, a, b, 0.03, 0.15), -27, [SCARED], 'Scared shaky breathing (hiding)')
    # calm: the slow late breaths of breath-male (one breath each)
    print('breath-male valleys', [round(t, 2) for t in vb])
    calm = [(13.05, 14.4), (14.85, 16.5), (16.9, 18.6)]
    for i, (a, b) in enumerate(calm):
        finalize(f'nb_pl_breath_calm_{i + 1:02d}', cut(xb, a, b, 0.04, 0.2), -33, [BREATH_MALE], 'Calm breath (one cycle)')
    # hold release: freaked gasp (sharp in) + long out
    xf = load(FREAKED)
    hr = cut(xf, 0.12, 1.26, 0.03, 0.2)
    finalize('nb_pl_breath_hold_release', hr, -22, [FREAKED], 'Release after holding breath: gasp + exhale')
    return dict(x=x, ins=ins, outs=outs, xb=xb, calm=calm, xs=xs, sc=sc, hr=hr)


def build_loop(parts, total, gap_rng, seed):
    """Sequence real breath one-shots with natural gaps, then make it seamless by wrapping the overhang."""
    r = random.Random(seed)
    n = int(total * SR)
    out = np.zeros(n + 3 * SR)
    t = 0.0; i = 0
    while t < total:
        p = parts[i % len(parts)] * (10 ** (r.uniform(-1.2, 1.2) / 20))
        k = int(t * SR)
        out[k:k + len(p)] += p
        t += len(p) / SR + r.uniform(*gap_rng)
        i += 1
    loop = out[:n].copy()
    over = out[n:]
    loop[:len(over)] += over[:n]  # wrap: whatever rings past the end continues at the start
    return loop


def v1_loops(B):
    x = B['x']
    # panic loop: Oculus in/out pairs, no long pauses, plus a few scared shaky cuts
    pairs = []
    for (a1, b1), (a2, b2) in zip(B['ins'], B['outs']):
        a, b = min(a1, a2), max(b1, b2)
        pairs.append(cut(x, a - 0.01, b + 0.02, 0.02, 0.06))
    xs = B['xs']
    shaky = [cut(xs, a, b, 0.03, 0.15) for a, b in B['sc']]
    # normalise parts to one momentary level so the loop is even
    parts = [gain_to(p, -25) for p in pairs] + [gain_to(s, -27) for s in shaky[:2]]
    order = [parts[i] for i in [0, 1, 2, 4, 3, 0, 2, 5, 1, 3]] if len(parts) >= 6 else parts
    lp = build_loop(order, 24.0, (0.02, 0.18), 11)
    finalize('nb_breath_panic_loop', lp, -27, [OCU_BREATH, SCARED], 'v1 name: panic breathing loop (sequenced real breaths, seamless)', folder=SCARE, loop=True)
    xb = B['xb']
    calm = [gain_to(cut(xb, a, b, 0.04, 0.2), -33) for a, b in B['calm']]
    lc = build_loop([calm[0], calm[1], calm[2], calm[1], calm[0], calm[2]], 26.0, (1.4, 2.6), 5)
    finalize('nb_breath_calm_loop', lc, -36, [BREATH_MALE], 'v1 name: calm breathing loop (sequenced real breaths with pauses, seamless)', folder=SCARE, loop=True)
    finalize('nb_breath_hold_release', B['hr'], -22, [FREAKED], 'v1 name: release after holding breath (gasp + exhale)', folder=SCARE)


# ----------------------------------------------------------------------------- verification + manifest
def measure(ogg):
    r = subprocess.run(['ffmpeg', '-nostats', '-v', 'verbose', '-i', ogg, '-af', 'apad=pad_dur=0.6,ebur128=peak=true:framelog=verbose', '-f', 'null', '-'], capture_output=True, text=True)
    M = []; I = None; TP = None
    for line in r.stderr.splitlines():
        if ' M:' in line and 'TARGET' in line:
            try:
                M.append(float(line.split(' M:')[1].split()[0]))
            except Exception:
                pass
        if line.strip().startswith('I:') and 'LUFS' in line:
            I = float(line.split()[1])
        if line.strip().startswith('Peak:'):
            TP = float(line.split()[1])
    return (max(M) if M else None), I, TP


def seam_check(ogg):
    r = subprocess.run(['ffmpeg', '-v', 'error', '-i', ogg, '-f', 'f32le', '-ac', '1', '-'], capture_output=True)
    y = np.frombuffer(r.stdout, dtype=np.float32)
    d_seam = abs(float(y[0]) - float(y[-1]))
    d_typ = float(np.percentile(np.abs(np.diff(y)), 99.9))
    return d_seam, d_typ


def write_manifest():
    lines = ['# MANIFEST: Player foley (audio v2, agent "foley")', '',
             'All files: OGG Vorbis q6, 48 kHz, **mono**, 2D one-shots for the player (NBFoley.cs). Built by `tools/audio/v2_foley.py` (re-runnable), WAV masters in `/home/claude/audio_src/v2/foley/`.',
             'Every sound below is cut from REAL recordings (CC0 or CC BY 4.0). No synthesis anywhere in this folder. Processing: high-pass, onset trim (onset inside the first ~2 ms), natural tail + fade, small EQ to match sets, layering of real recordings (creak / grit / splash / cloth), varispeed for a few fill-in variants, crouch versions = soft "roll-on" processing of real walk takes.',
             '',
             'Levels: `M max` = max EBU momentary loudness (400 ms window, file padded with silence), measured with ffmpeg ebur128 on the final OGG. One level per gait across ALL surfaces (changing floor never jumps in level): walk -26, run -25, crouch -31 LUFS-M. Footsteps are very transient (heel click ~24 dB above the momentary loudness), so the brief\'s -24 guide could not be reached under -1 dBTP without limiting; the sets were set 2 dB lower instead and NBFoley.cs sets the relative gait gains (walk 0.8, run 1.0, crouch 0.9). Landings came out at -25 for the same reason (NBFoley plays them with an extra surface layer). Cloth walk -27 / run -26 / turn -27, jump -25, scuff -27.5, breath run in -27.5 / out -25.4, exhausted -24, scared -27, calm -33, hold release -22. Inside each set the files differ by at most 1.6 dB (+-0.8). True peak <= -1.3 dBTP everywhere, nothing limited or compressed.',
             '',
             '| File | Purpose | Dur s | Loop | M max LUFS | I LUFS | TP dBTP | Sources (file, link, author, licence) |',
             '|---|---|---|---|---|---|---|---|']
    bad = []
    for m in MAN:
        ogg = f"{OUT if m['folder'] == 'Player' else SCARE}/{m['name']}"
        M, I, TP = measure(ogg)
        m.update(M=M, I=I, TP=TP)
        if TP is not None and TP > -1.0:
            bad.append((m['name'], TP))
        src = '<br>'.join(f'`{s}` [{u.split("/blob/")[0].split("github.com/")[1]}]({u}) {a}, {l}' for s, u, a, l in m['srcs'])
        lines.append(f"| {m['folder']}/{m['name']} | {m['purpose']} | {m['dur']:.2f} | {'yes' if m['loop'] else 'no'} | {M if M is not None else '-'} | {I if I is not None else '-'} | {TP if TP is not None else '-'} | {src} |")
    lines += ['', '## Licences / attribution', '',
              '- CC BY 4.0 (attribution REQUIRED in credits): ' + OCU_ATTR,
              '- CC0 1.0 (no attribution required, credited with thanks): OwlishMedia "Sound Effects Pack" and "202 More Sound Effects" (OpenGameArt); Fantozzi + qubodup "Fantozzi\'s Footsteps"; Corsica_S + qubodup "42 Snow and Gravel Footsteps"; rubberduck "100 CC0 SFX #2" and "40 CC0 water/splash/slime SFX"; qubodup "6 Short water splashes" (pdsounds.org); AntumDeluge "Scrapes"; Kenney "RPG Audio". OpenGameArt files taken from the zuujis-cc0 GitHub mirrors (pinned commits in the links), Kenney from lavenderdotpet/CC0-Public-Domain-Sounds.',
              '', '## Honest notes', '',
              '- tile/terrazzo: no real terrazzo recording was available; the walk set uses real hard-soled shoe steps on a hard smooth indoor floor (Owlish "shoes_breath") with a +2.5 dB presence lift; the run set uses real running steps on a hard floor (Owlish "running-shoes-2"), so tile run is a different (softer-soled) shoe than tile walk.',
              '- asphalt: real stone / concrete steps + a quiet layer of real dirt-crunch (high-passed) for street grit. Derived, not a street recording.',
              '- wet: 3 files are real wet footsteps (rubberduck); the rest are real Oculus concrete steps layered with real water splashes.',
              '- crouch sets (all surfaces) are processed versions of the real walk takes (slow attack, darker, shorter), not separate sneaking recordings.',
              '- "variant" files (noted per row) are varispeed (+-2..5 %) + gentle EQ tilt copies of a real take, used where a source had only 5 takes. NBFoley also randomises pitch/volume and never repeats a file twice in a row.',
              '- gravel: Corsica takes are snow-covered gravel with a higher noise floor; their tails are cut shorter.',
              '- breathing: two real male performers (Oculus pack for running/exhausted; OwlishMedia for scared/calm/gasp). In/out labels of the Oculus breaths were assigned by analysis (louder, darker = exhale), not by ear.',
              '- dry close foley: no reverb is baked in (the player is 2D). Send the feet/breath sources to a room reverb in the mixer for big halls.',
              ]
    if bad:
        lines += ['', 'TRUE PEAK WARNINGS: ' + ', '.join(f'{n} {tp}' for n, tp in bad)]
    open(f'{OUT}/MANIFEST_player.md', 'w').write('\n'.join(lines) + '\n')
    with open('/home/claude/audio_src/v2/CC_BY_CREDITS_foley.txt', 'w') as f:
        for c in sorted(CREDITS):
            f.write(c + '\n')
    json.dump(MAN, open(f'{MASTER}/manifest.json', 'w'), indent=1, default=str)
    return bad


def plots():
    import matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
    groups = [['nb_pl_step_concrete_walk_01', 'nb_pl_step_concrete_run_06', 'nb_pl_step_concrete_crouch_01', 'nb_pl_step_tile_walk_03'],
              ['nb_pl_step_wood_walk_02', 'nb_pl_step_wood_crouch_01', 'nb_pl_step_metal_walk_01', 'nb_pl_step_gravel_walk_06'],
              ['nb_pl_step_wet_walk_05', 'nb_pl_step_asphalt_walk_01', 'nb_pl_breath_run_in_01', 'nb_pl_breath_run_out_01'],
              ['nb_pl_breath_exhausted_01', 'nb_pl_breath_scared_01', 'nb_pl_breath_hold_release', 'nb_pl_land_metal_01']]
    for gi, g in enumerate(groups):
        fig, ax = plt.subplots(len(g), 2, figsize=(16, 2.6 * len(g)))
        for i, n in enumerate(g):
            y, _ = sf.read(f'{MASTER}/{n}.wav')
            t = np.arange(len(y)) / SR
            ax[i, 0].plot(t * 1000, y, lw=0.5); ax[i, 0].set_title(n); ax[i, 0].set_xlabel('ms'); ax[i, 0].set_ylim(-1, 1)
            ax[i, 1].specgram(y + 1e-9, NFFT=512, Fs=SR, noverlap=448, cmap='magma', vmin=-140); ax[i, 1].set_ylim(0, 18000)
        plt.tight_layout(); plt.savefig(f'{PNG}/out_{gi}.png', dpi=55); plt.close()


if __name__ == '__main__':
    footsteps()
    flush_sets()
    cloth_jump_land_scuff()
    B = breathing()
    v1_loops(B)
    bad = write_manifest()
    for lp in ['nb_breath_panic_loop', 'nb_breath_calm_loop']:
        print('seam', lp, seam_check(f'{SCARE}/{lp}.ogg'))
    plots()
    print('files', len(MAN), 'TP warnings', bad)
