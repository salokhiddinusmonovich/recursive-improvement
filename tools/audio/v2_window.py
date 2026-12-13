#!/usr/bin/env python3
"""Audio v2 - WINDOW ZONE ("window" agent) for NightBuild.

Re-runnable:  python3 -I tools/audio/v2_window.py [name-filter ...]   (no args = everything)
   names: wind_glass frame_rattle rattle_gust city_drone rain_glass mus_window

A window ambience zone built from separate stems the game crossfades by distance-to-window and
look-angle (see MANIFEST_ambience.md "## Window zone"):
  nb_win_wind_glass       mono 3D loop   wind pressing on / whistling through an old leaky frame
  nb_win_frame_rattle     mono 3D loop   old frame rattling softly on gusts (mostly quiet)
  nb_win_rattle_gust_01-03 mono one-shots bigger gust rattles of the pane
  nb_win_city_drone       stereo loop    grey city behind glass: traffic wash, far train, roofs wind, far dog, hum
  nb_win_rain_glass       stereo loop    light drizzle on the pane (optional variant)
  nb_mus_window           stereo loop    quiet, foggy memory-like music (Music folder), derived from the A-D-E-F motif

Everything audible is REAL recordings (CC0 / CC BY 4.0, all downloaded from GitHub, see SRC).
Synthesis only: reverb impulse responses (filtered noise), filters, and a very quiet 50 Hz mains glue
in the city drone. The music renders real instrument multisamples through the v2 music engine
(tools/audio/v2_music.py, imported read-only; its tune cache is copied, never written).

Library code: the DSP/loudness helpers of tools/audio/v2_ambience.py and the sampler of
tools/audio/v2_music.py are imported (not modified). Loops are built circularly (every layer,
filter and reverb tail wraps), then checked on the DECODED OGG (sample jump + HF energy at the seam).
No limiter: gain to target, then a plain gain cut if the true peak would pass -1 dBTP.
"""
import os, sys, json, subprocess, re, shutil
import numpy as np
import soundfile as sf
from scipy import signal

HERE = '/home/claude/repo/tools/audio'
if HERE not in sys.path:
    sys.path.insert(0, HERE)
import v2_ambience as A          # noqa: E402  (helpers + source registry style)
import v2_music as M             # noqa: E402  (multisample engine)

SR = 48000
DL = '/home/claude/dl_cc0'
OUT_AMB = '/home/claude/repo/Assets/NightBuild/Audio/Ambience'
OUT_MUS = '/home/claude/repo/Assets/NightBuild/Audio/Music'
WAVD = '/home/claude/audio_src/v2/window'
PNGD = '/home/claude/audio_src/v2_png/window'
os.makedirs(WAVD, exist_ok=True); os.makedirs(PNGD, exist_ok=True)

# music engine: write masters/pngs/tune cache into OUR folders (never into the music agent's)
M.OUT_WAV = WAVD; M.PNG = PNGD; M.OUT_OGG = OUT_MUS
_tc = os.path.join(WAVD, 'tune_cache.json')
if not os.path.exists(_tc) and os.path.exists('/home/claude/audio_src/v2/music/tune_cache.json'):
    shutil.copy('/home/claude/audio_src/v2/music/tune_cache.json', _tc)
M.TUNE_CACHE = _tc

sec, db, mono, st = A.sec, A.db, A.mono, A.st
hp, lp, bp, eq, speed, place, texture, loop_x = A.hp, A.lp, A.bp, A.eq, A.speed, A.place, A.texture, A.loop_x

# ----------------------------------------------------------------------------------------
# sources (registered into the ambience registry so A.load can decode them)
# ----------------------------------------------------------------------------------------
MO = ('facebookincubator/Meta-open-sound', '514c926efecdb3c7812bf00eedf8e5c8d61dd681', 'Oculus VR, LLC (Oculus Audio Pack 01)', 'CC BY 4.0')
LAV = ('lavenderdotpet/CC0-Public-Domain-Sounds', 'f2b6264f9ab89fabc266914c3654685d68c5a39b')
FSFX = ('EternityForest/Free-SFX', '73c6ab9fb2b6afb2b4c02f89c3c5a31e6a399c8f')
MINE = []
def reg(key, local, repo, commit, path, author, lic):
    A.SRC[key] = dict(local=local, repo=repo, commit=commit, path=path, author=author, license=lic)
    MINE.append(key)
def meta(key, fn, local_dir='Meta-open-sound/files/corpora/oculus-audio-pack/ogg'):
    reg(key, f'{local_dir}/{fn}', MO[0], MO[1], f'corpora/oculus-audio-pack/ogg/{fn}', MO[2], MO[3])

reg('w_felix', 'amb_omarchy-ambient/sounds/wind.ogg', 'funcoder/omarchy-ambient', '2686c861bff26bc7da55dd8e4e858f6d66d39a41',
    'sounds/wind.ogg', 'felix.blume (Freesound #711106, loop edit by omarchy-ambient)', 'CC0 1.0')
reg('w_metal', 'amb_Free-SFX/557188__julien-matthey__jm_natural-elements_wind-01-tornado-inside-a-metalic-squeaking-building.opus',
    FSFX[0], FSFX[1], 'Freesound/Nature/557188__julien-matthey__jm_natural-elements_wind-01-tornado-inside-a-metalic-squeaking-building.opus',
    'Julien Matthey (Freesound #557188)', 'CC0 1.0')
reg('w_gap', 'opengameart-sound-effect-12/files/wind1/wind1.wav', 'zuujis-cc0/opengameart-sound-effect-12',
    'd599dc24f1c1be92bf43dd92205bcab18a6b9e3d', 'wind1/wind1.wav', 'Luke.RUSTLTD (OpenGameArt "wind1", https://opengameart.org/content/wind1)', 'CC0 1.0')
reg('w_gap2', 'opengameart-sound-effect-12/files/wind1/wind2.wav', 'zuujis-cc0/opengameart-sound-effect-12',
    'd599dc24f1c1be92bf43dd92205bcab18a6b9e3d', 'wind1/wind2.wav', 'Luke.RUSTLTD (OpenGameArt "wind1", https://opengameart.org/content/wind1)', 'CC0 1.0')
reg('w_storm', 'amb_opengameart-sound-effect-8/storm-arwen-2022/storm_arwen_2022.flac', 'zuujis-cc0/opengameart-sound-effect-8',
    'f6a6985c6e6afd51e6219e77f01a789f82cc0c66', 'storm-arwen-2022/storm_arwen_2022.flac',
    'Tsorthan Grove (OpenGameArt "Storm Arwen 2022", https://opengameart.org/content/storm-arwen-2022)', 'CC0 1.0')
RT = 'BB_Retail Therapy Sample Pack'
RTA = 'Benjamin Burnes / Abstraction ("Retail Therapy Sample Pack", via lavenderdotpet/CC0-Public-Domain-Sounds)'
reg('r_wood1', f'lav_ix/{RT}/Rattling Cheap Wood 1.wav', LAV[0], LAV[1], f'{RT}/Rattling Cheap Wood 1.wav', RTA, 'CC0 1.0')
reg('r_wood2', f'lav_ix/{RT}/Rattling Cheap Wood 2.wav', LAV[0], LAV[1], f'{RT}/Rattling Cheap Wood 2.wav', RTA, 'CC0 1.0')
reg('r_metal1', f'lav_ix/{RT}/Metal Rattling 1.wav', LAV[0], LAV[1], f'{RT}/Metal Rattling 1.wav', RTA, 'CC0 1.0')
reg('r_metal2', f'lav_ix/{RT}/Metal Rattling 2.wav', LAV[0], LAV[1], f'{RT}/Metal Rattling 2.wav', RTA, 'CC0 1.0')
reg('r_glass', f'lav_ix/{RT}/Glass Glasses 1.wav', LAV[0], LAV[1], f'{RT}/Glass Glasses 1.wav', RTA, 'CC0 1.0')
meta('glassdoor_close', 'DOORGlas_GlassDoorClose_OS_01.ogg', 'meta_street')
meta('glassdoor_open', 'DOORGlas_GlassDoorOpen_OS_01.ogg', 'meta_street')
meta('woodcreak1', 'WOODFric_CreaksCreepy_OS_01.ogg')
reg('wsqueak1', 'amb_CC0-Public-Domain-Sounds/100-CC0-wood-metal-SFX/wood_squeak_01.ogg', LAV[0], LAV[1],
    '100-CC0-wood-metal-SFX/wood_squeak_01.ogg', 'rubberduck (OpenGameArt "100 CC0 metal and wood SFX")', 'CC0 1.0')
reg('traffic_lt', 'amb_opengameart-sound-effect-11/high-traffic-road-sounds/gatve Varniu_2.ogg', 'zuujis-cc0/opengameart-sound-effect-11',
    'a9b33a0416afc42cff1f4fbbe86b80396819818d', 'high-traffic-road-sounds/gatve Varniu_2.ogg',
    'IgnasD (OpenGameArt "High traffic road sounds", https://opengameart.org/content/high-traffic-road-sounds)', 'CC0 1.0')
reg('highway', 'oga_street/100-cc0-sfx-2_sfx_100_v2_sfx100v2_loop_highway.ogg', 'zuujis-cc0/opengameart-sound-effect-9',
    '4c8ca812745b12d1bc4322097e7869a861de629e', '100-cc0-sfx-2/sfx_100_v2/sfx100v2_loop_highway.ogg',
    'rubberduck (OpenGameArt "100 CC0 SFX #2")', 'CC0 1.0')
meta('city_euro', 'AMBUrbn_CityEuroDaytime_LOOP_01.ogg', 'win_meta')
meta('train', 'TRNElec_TrainPassby_OS_01.ogg')
meta('subway_in', 'TRNSbwy_SubwayPassbyEnter_OS_01.ogg')
meta('dogbark1', 'ANMLDog_DogBark_OS_01.ogg')
meta('dogbark2', 'ANMLDog_DogBark_OS_02.ogg')
reg('dog_haeldb', 'amb_opengameart-sound-effect-11/dog-barking-mono/dog_barking.wav', 'zuujis-cc0/opengameart-sound-effect-11',
    'a9b33a0416afc42cff1f4fbbe86b80396819818d', 'dog-barking-mono/dog_barking.wav',
    'HaelDB (OpenGameArt "Dog barking mono", https://opengameart.org/content/dog-barking-mono)', 'CC0 1.0')
meta('rain_cabin', 'RAINInt_ForestCabinRain_LOOP_01.ogg', 'win_meta')
meta('rain_city', 'RAIN_CityRain_LOOP_01.ogg')
reg('rain_window', 'win_omarchy/window.ogg', 'funcoder/omarchy-ambient', '2686c861bff26bc7da55dd8e4e858f6d66d39a41',
    'sounds/window.ogg', 'RutgerMuller ("Rain from Half Open Window 2", Freesound #158689; loop edit by omarchy-ambient)', 'CC0 1.0')
reg('drops', 'amb_opengameart-sound-effect-10/water-drops/water drops.mp3', 'zuujis-cc0/opengameart-sound-effect-10',
    '4e1ae3c0e08f0be5286bda943d45a87d8ee20cb3', 'water-drops/water drops.mp3',
    'CeoxBlackj (OpenGameArt "Water Drops", https://opengameart.org/content/water-drops)', 'CC0 1.0')

USED = {}
def L_(key, ss=None, t=None):
    USED.setdefault(CUR[0], set()).add(key)
    return A.load(key, ss, t)
CUR = [None]

# ----------------------------------------------------------------------------------------
# helpers
# ----------------------------------------------------------------------------------------
def env_follow(x, hz=0.6):
    """slow circular RMS envelope, normalised so the 95th percentile = 1"""
    e = np.sqrt(np.maximum(lp(mono(x) ** 2, hz, 2, circ=True), 0) + 1e-12)
    return e / (np.percentile(e, 95) + 1e-12)

def circ(fn, x, pre=4.0):
    k = min(len(x), sec(pre))
    y = fn(np.concatenate([x[-k:], x], 0))
    return y[k:k + len(x)]

def conv_circ_m(x, ir, wet, dry=1.0):
    """mono in -> mono out circular convolution (mid of a stereo IR)"""
    irm = ir.mean(1)
    y = signal.fftconvolve(x, irm)
    out = np.zeros(len(x))
    for s in range(0, len(y), len(x)):
        seg = y[s:s + len(x)]; out[:len(seg)] += seg
    return out * wet + x * dry

def seg_fade(x, fi, fo):
    return A.fades(x, fi, fo)

def ebur(path):
    r = subprocess.run(['ffmpeg', '-hide_banner', '-nostats', '-i', path, '-af', 'ebur128=peak=true', '-f', 'null', '-'],
                       capture_output=True, text=True).stderr
    I_ = float(re.findall(r'I:\s+(-?[\d.]+) LUFS', r)[-1])
    TP = float(re.findall(r'Peak:\s+(-?[\d.inf]+) dBFS', r)[-1])
    stl = [float(v) for v in re.findall(r'S:\s*(-?[\d.]+)', r)]
    stl = [v for v in stl if v > -120]
    return dict(I=I_, TP=TP, Smax=max(stl) if stl else None)

def seam_check(path):
    x, sr = sf.read(path, always_2d=True)
    d = np.abs(np.diff(x, axis=0)).max(axis=1)
    seam = float(np.abs(x[0] - x[-1]).max())
    w = int(0.003 * sr)
    k = int(1.0 * sr)
    hfx = hp(x, 6000, 4)                      # body (startup transient only at index 0, not sampled below)
    js = hp(np.concatenate([x[-k:], x[:k]], 0), 6000, 4)   # the loop as played: tail -> head
    e_seam = np.sqrt((js[k - w:k + w] ** 2).mean())
    # compare with random 6 ms windows of the same file
    rng = np.random.default_rng(0); es = []
    for _ in range(400):
        i = rng.integers(k, len(x) - k); es.append(np.sqrt((hfx[i - w:i + w] ** 2).mean()))
    return dict(seam_jump=round(seam, 5), p999_jump=round(float(np.percentile(d, 99.9)), 5),
                seam_hf_vs_median_db=round(20 * np.log10((e_seam + 1e-12) / (np.median(es) + 1e-12)), 1),
                seam_hf_abs_dbfs=round(20 * np.log10(e_seam + 1e-12), 1),
                seam_hf_vs_p95_db=round(20 * np.log10((e_seam + 1e-12) / (np.percentile(es, 95) + 1e-12)), 1),
                dur=round(len(x) / sr, 3))

def spectro(name, x):
    import matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
    m = mono(x)
    f, t, S = signal.spectrogram(m, SR, nperseg=4096, noverlap=3072)
    fig, ax = plt.subplots(2, 1, figsize=(14, 6), gridspec_kw={'height_ratios': [3, 1]})
    ax[0].pcolormesh(t, f, 10 * np.log10(S + 1e-16), vmin=-150, vmax=-60, shading='auto', cmap='magma')
    ax[0].set_yscale('symlog', linthresh=200); ax[0].set_ylim(30, 20000); ax[0].set_title(name)
    tt = np.arange(len(m)) / SR
    ax[1].plot(tt[::50], 20 * np.log10(np.abs(m[::50]) + 1e-7), lw=0.3); ax[1].set_ylim(-90, 0)
    fig.tight_layout(); fig.savefig(os.path.join(PNGD, name + '.png'), dpi=65); plt.close(fig)

def best_rotation(x, search=None):
    """rotate a periodic loop so the file starts where every channel is near zero and flat:
    Vorbis smears a step at the very first frame into a tiny click, a quiet start avoids it."""
    s2 = st(x)
    a = np.abs(s2).max(1)
    sl = np.abs(np.diff(s2, axis=0, append=s2[:1])).max(1)
    sc = a + 4 * sl
    sc = np.convolve(sc, np.ones(96) / 96, 'same')       # quiet over ~2 ms, not just one sample
    n = len(sc) if search is None else min(len(sc), sec(search))
    i = int(np.argmin(sc[:n]))
    return np.roll(x, -i, axis=0)

REPORT = {}
def finish(name, x, kind, target, desc, loop, ch, use='', outdir=OUT_AMB, tp_max=-1.0):
    x = np.asarray(x, np.float64)
    x = mono(x) if ch == 1 else st(x)
    x = circ(lambda z: hp(z, 25, 2), x) if loop else hp(x, 25, 2)
    lv = A.lufs_i(x, circ=loop) if kind == 'I' else A.lufs_s_max(x)
    x = x * db(target - lv)
    tp = A.true_peak(x)
    if loop: tp = max(tp, A.true_peak(np.concatenate([st(x)[-sec(0.1):], st(x)[:sec(0.1)]])))
    if tp > tp_max - 0.3:      # plain gain, no limiter; 0.3 dB margin for Vorbis overshoot
        x *= db(tp_max - 0.3 - tp)
    if not loop: x = A.fades(x, 0.002, 0.03)
    else: x = best_rotation(x)
    wav = os.path.join(WAVD, name + '.wav')
    sf.write(wav, x.astype(np.float32), SR, subtype='FLOAT')
    ogg = os.path.join(outdir, name + '.ogg')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '6', '-ar', str(SR), ogg], check=True)
    m = ebur(ogg)
    if m['TP'] > tp_max:   # re-encode a touch lower if the codec pushed it over
        x *= db(tp_max - 0.2 - m['TP'])
        sf.write(wav, x.astype(np.float32), SR, subtype='FLOAT')
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '6', '-ar', str(SR), ogg], check=True)
        m = ebur(ogg)
    info = dict(desc=desc, use=use, loop=loop, ch=ch, dur=round(len(x) / SR, 2), **m,
                crest_db=round(m['TP'] - (m['Smax'] or m['I']), 1), sources=sorted(USED.get(name, set())))
    if loop: info.update(seam_check(ogg))
    spectro(name, x)
    REPORT[name] = info
    print(name, json.dumps({k: v for k, v in info.items() if k not in ('desc', 'use', 'sources')}), flush=True)
    return x

def gust_envelope_from(key, ss, dur, L, X):
    w = mono(L_(key, ss, dur))
    w = loop_x(w[:, None] if w.ndim == 1 else w, L, X)
    return w

# ----------------------------------------------------------------------------------------
# rattle grains
# ----------------------------------------------------------------------------------------
_rsrc = {}
def rattle_src(key):
    if key not in _rsrc:
        x = mono(L_(key)); x = A.declick(x, 5.0); x = hp(x, 110, 2)
        _rsrc[key] = x / (np.abs(x).max() + 1e-9)
    else:
        USED.setdefault(CUR[0], set()).add(key)
    return _rsrc[key]

def onsets(x, thr=0.25, gap=0.035):
    e = np.abs(x); e = signal.lfilter([1], [1, -0.995], e) * 0.005
    pk, _ = signal.find_peaks(e, height=e.max() * thr, distance=sec(gap))
    return pk

def rattle_burst(rng, dur, keys, density=18.0, pitch=(0.9, 1.1), shape=(0.35, 0.5)):
    """a burst of real rattle grains (individual clacks cut at onsets) under a gust-shaped envelope"""
    n = sec(dur); out = np.zeros(n + sec(0.5))
    t = 0.0
    while t < dur:
        k = keys[rng.integers(len(keys))]
        src = rattle_src(k); on = onsets(src)
        if len(on) == 0: break
        i = on[rng.integers(len(on))] - sec(0.002)
        gl = rng.uniform(0.025, 0.11)
        g = src[max(0, i):max(0, i) + sec(gl)].copy()
        g = speed(g, rng.uniform(*pitch))
        g = A.fades(g, 0.001, min(0.02, len(g) / SR / 3))
        ph = t / dur
        a, b = shape
        env = (ph / a) ** 1.5 if ph < a else max(0.0, 1 - (ph - a) / (1 - a)) ** b
        A.addm(out, g * env * rng.uniform(0.35, 1.0), sec(t))
        t += rng.exponential(1.0 / density) + 0.012
    return out

# ========================================================================================
# assets
# ========================================================================================
def nb_win_wind_glass():
    CUR[0] = name = 'nb_win_wind_glass'
    Ln = sec(48.0)
    # body: real outdoor wind (felix.blume), heard through the pane: low-passed, a little pane "boom"
    body = mono(loop_x(L_('w_felix', 206, 56), Ln, sec(7)))
    body = hp(body, 45, 2, circ=True)
    body = lp(body, 950, 2, circ=True)
    body = eq(body, 'peak', 140, 4.0, 0.9, circ=True)       # pane/sash low resonance
    G = env_follow(body, 0.5)                                 # the gusts drive everything else
    # whistle through the leaky frame: real wind whistles in a squeaking metal building (Julien Matthey)
    wh = mono(texture(L_('w_metal', 1.0, 44.0), Ln, grain=9.0, seed=71))
    wh = bp(wh, 220, 3200, 2, circ=True)
    wh = eq(wh, 'highshelf', 2500, -6, circ=True)
    # gap howl: real tonal wind (wind1/wind2) - narrow, rises with the gusts
    gp = mono(loop_x(L_('w_gap', 2, 54), Ln, sec(6))) + 0.7 * mono(loop_x(L_('w_gap2', 3, 54), Ln, sec(6)))
    gp = bp(speed(gp, 1.0), 600, 2600, 2, circ=True)
    gp = gp * np.clip(G, 0, 1.6) ** 1.6
    # buffeting on the pane: storm recording, only the low end, gated by gust peaks
    bf = mono(loop_x(L_('w_storm', 40, 56), Ln, sec(6)))
    bf = lp(hp(bf, 30, 2, circ=True), 170, 3, circ=True)
    bf = bf * np.clip(G - 0.4, 0, 2) ** 1.5
    def nrm(z): return z / (np.sqrt(np.mean(z ** 2)) + 1e-12)
    y = 1.0 * nrm(body) + db(-6) * nrm(wh) * (0.55 + 0.45 * np.clip(G, 0, 1.5)) + db(-11) * nrm(gp) + db(-6) * nrm(bf)
    # tiny window-niche early reflections
    y = conv_circ_m(y, A.IR('smallroom'), wet=0.12, dry=1.0)
    return finish(name, y, 'I', -32.0,
                  'Wind pressing on an old window: real outdoor wind low-passed by the pane with a sash resonance, '
                  'real wind whistles through gaps (metal building recording) and a tonal gap howl that rise with each gust, '
                  'low pane buffeting from a storm recording on the gust peaks. Seamless.',
                  True, 1, use='3D on each window (min 0.5, max 8 m)')

def nb_win_frame_rattle():
    CUR[0] = name = 'nb_win_frame_rattle'
    T = 38.0; Ln = sec(T)
    rng = np.random.default_rng(812)
    g = mono(loop_x(L_('w_felix', 40, 44), Ln, sec(5)))
    G = env_follow(lp(g, 900, 2, circ=True), 0.35)
    y = np.zeros(Ln)
    # gust-driven rattle bursts at envelope peaks (irregular, mostly quiet in between)
    pk, _ = signal.find_peaks(G, height=0.62, distance=sec(2.6), prominence=0.12)
    keys_soft = ['r_wood1', 'r_wood2', 'r_metal1', 'r_metal2']
    for p in pk:
        amp = float(np.clip(G[p], 0.6, 1.4)) ** 2
        dur = rng.uniform(0.7, 1.9)
        b = rattle_burst(rng, dur, keys_soft, density=rng.uniform(9, 20), shape=(rng.uniform(0.3, 0.6), 0.6))
        t0 = p / SR - dur * 0.45
        tmp = np.zeros((Ln, 1)); place(tmp, b[:, None] * amp * 0.6, t0 % T); y += tmp[:, 0]
    # sparse lone ticks of the sash between gusts
    for _ in range(9):
        t0 = rng.uniform(0, T)
        b = rattle_burst(rng, rng.uniform(0.05, 0.2), ['r_wood1', 'r_wood2'], density=25)
        tmp = np.zeros((Ln, 1)); place(tmp, b[:, None] * rng.uniform(0.06, 0.16), t0); y += tmp[:, 0]
    # one soft wooden creak of the frame under load
    cr = mono(L_('wsqueak1')); cr = hp(speed(cr, 0.8), 150, 2); cr = A.fades(cr / (np.abs(cr).max() + 1e-9), 0.01, 0.2)
    tmp = np.zeros((Ln, 1)); place(tmp, cr[:, None] * 0.12, pk[len(pk) // 2] / SR - 0.3 if len(pk) else 20.0); y += tmp[:, 0]
    y = lp(y, 9000, 2, circ=True)
    y = conv_circ_m(y, A.IR('smallroom'), wet=0.22, dry=1.0)
    # a breath of the wind itself, very low, so the stem is never digitally dead
    y += db(-34) * g / (np.abs(g).max() + 1e-9) * (np.abs(y).max())
    return finish(name, y, 'I', -36.0,
                  'Old window frame rattling softly: real clacks (cheap wood + metal rattles) cut at onsets and '
                  'triggered by the gust envelope of a real wind recording, irregular bursts, lone sash ticks, one soft '
                  'wood creak; long quiet stretches. Seamless.', True, 1, use='3D on each window (min 0.5, max 8 m), randomise start')

def gust_rattle(idx, seed, ss, dur, peak_at, glass_key, big):
    CUR[0] = name = f'nb_win_rattle_gust_{idx:02d}'
    rng = np.random.default_rng(seed)
    n = sec(dur)
    gust = mono(L_('w_felix', ss, dur))
    gust = lp(hp(gust, 50, 2), 1100, 2)
    e = np.interp(np.arange(n) / SR, [0, peak_at * 0.55, peak_at, peak_at + 0.6, dur], [0.25, 0.6, 1.0, 0.75, 0.0]) ** 1.3
    gust = gust * e
    y = gust / (np.sqrt(np.mean(gust ** 2)) + 1e-12) * 0.03
    # the pane jumping in its frame: real glass-door-in-frame rattle (Oculus) + real rattle grains
    gl = mono(L_(glass_key)); gl = hp(gl, 90, 2)
    gl = speed(gl, rng.uniform(1.0, 1.12)); gl = A.fades(gl / (np.abs(gl).max() + 1e-9), 0.003, 0.15)
    rb = rattle_burst(rng, 1.6 + 0.6 * big, ['r_metal2', 'r_metal1', 'r_wood1', 'r_wood2'], density=26 + 10 * big, shape=(0.45, 0.7))
    rb2 = rattle_burst(rng, 0.9, ['r_wood1', 'r_wood2'], density=14, shape=(0.2, 1.2))
    A.addm(y, rb * 0.55, sec(peak_at - (1.6 + 0.6 * big) * 0.45))
    A.addm(y, gl * (0.55 + 0.35 * big), sec(peak_at - 0.02))
    A.addm(y, rb2 * 0.25, sec(peak_at + 0.9))
    if big:
        g2 = mono(L_('glassdoor_open')); g2 = hp(g2, 120, 2)
        g2 = A.fades(g2 / (np.abs(g2).max() + 1e-9), 0.003, 0.1)
        A.addm(y, speed(g2, 0.93) * 0.28, sec(peak_at + 0.45))
    y = conv_circ_m(np.concatenate([y, np.zeros(sec(0.6))]), A.IR('smallroom'), wet=0.25)
    return finish(name, y, 'S', -26.0,
                  f'Gust hits the window: real gust swell (felix.blume, low-passed by the glass), pane jumping in its frame '
                  f'(real glass door rattle) and real rattle grains, settling ticks{"; heavier, with a second knock" if big else ""}.',
                  False, 1, use='3D on a window, random every 15-40 s when the player is within ~8 m (pick 01-03 at random, no repeat)')

def nb_win_rattle_gust():
    out = []
    G = env_follow(lp(mono(A.load('w_felix')), 900, 2), 0.5)
    for i, (seed, ss, dur, pkt, gk, big) in enumerate(((901, None, 4.6, 2.2, 'glassdoor_close', 0),
                                                         (902, None, 5.4, 2.8, 'glassdoor_open', 1),
                                                         (903, None, 3.8, 1.7, 'glassdoor_close', 0)), 1):
        # find a real gust in the recording for each take
        cand, _ = signal.find_peaks(G, height=1.0, distance=sec(12))
        p = cand[[3, 7, 11][i - 1] % len(cand)] / SR
        out.append(gust_rattle(i, seed, max(0.0, p - pkt), dur, pkt, gk, big))
    return out

def nb_win_city_drone():
    CUR[0] = name = 'nb_win_city_drone'
    T = 105.0; Ln = sec(T)
    rng = np.random.default_rng(5150)
    out = np.zeros((Ln, 2))
    def tex(key, seedv, grain, lpf, hpf=40, **kw):
        a = texture(L_(key, **kw), Ln, grain=grain, seed=seedv)
        a = lp(hp(a, hpf, 2, circ=True), lpf, 2, circ=True)
        return a / (np.sqrt(np.mean(a ** 2)) + 1e-12)
    # 1) very distant traffic wash (Lithuanian road + highway + euro city, all heavily low-passed)
    tr = tex('traffic_lt', 11, 7.0, 520)
    tr = np.stack([tr[:, 0], tex('traffic_lt', 12, 7.0, 520)[:, 0]], 1)
    hw = tex('highway', 13, 4.0, 380)
    ce = tex('city_euro', 14, 8.0, 300, hpf=50)
    wash = db(0) * tr + db(-6) * hw + db(-3) * ce
    wash *= A.pmod(Ln, 2.5, (1, 2, 3), seed=3)[:, None]
    out += wash
    # 2) wind over roofs: a different stretch of the felix.blume wind, soft and wide
    rw = loop_x(L_('w_felix', 100, 112), Ln, sec(7))
    rw = lp(hp(rw, 60, 2, circ=True), 700, 2, circ=True)
    out += db(-4) * rw / (np.sqrt(np.mean(rw ** 2)) + 1e-12)
    # 3) low city rumble (storm low end) + quiet 50 Hz grid glue
    rb = texture(L_('w_storm', 90, 60), Ln, grain=8.0, seed=21)
    rb = lp(rb, 110, 3, circ=True)
    out += db(-8) * rb / (np.sqrt(np.mean(rb ** 2)) + 1e-12)
    out += db(-30) * A.hum(Ln, 50.0, seed=4)[:, None] * np.array([1.0, 0.9])
    base = A.lufs_i(out, circ=True)
    # 4) far electric train / tram pass, left to right, through outdoor slap echo
    tn = mono(L_('train')); tn = lp(hp(tn, 60, 2), 700, 2)
    tn = A.fades(tn, 1.5, 3.0)
    n = len(tn); pth = np.linspace(-0.7, 0.6, n)
    th = (pth + 1) * np.pi / 4
    tst = np.stack([tn * np.cos(th), tn * np.sin(th)], 1)
    tst = A.verb(tst, A.IR('outdoor'), wet=0.9, dry=0.5)
    tst *= db(base + 0.5 - A.lufs_s_max(tst))
    place(out, tst, 38.0)
    # a second, fainter rumble (subway/elevated line enter) much later
    sb = mono(L_('subway_in')); sb = lp(hp(sb, 40, 2), 400, 2); sb = A.fades(sb, 2.0, 3.0)
    sbs = A.verb(A.pan(sb, 0.5), A.IR('outdoor'), wet=1.0, dry=0.3)
    sbs *= db(base - 8 - A.lufs_s_max(sbs))
    place(out, sbs, 82.0)
    # 5) far dogs (one a few barks, one single), very far and soft
    for key, t0, p, rel in (('dog_haeldb', 16.0, -0.6, -6), ('dogbark1', 71.0, 0.5, -9), ('dogbark2', 73.4, 0.5, -11)):
        d = mono(L_(key)); d = A.trim(d, -45)
        if key == 'dog_haeldb': d = d[:sec(4.0)]
        d = A.fades(lp(hp(d, 250, 2), 1600, 2), 0.005, 0.3)
        ds = A.verb(A.pan(d, p), A.IR('outdoor'), wet=1.2, dry=0.35)
        ds *= db(base + rel - A.lufs_s_max(ds))
        place(out, ds, t0)
    # 6) the glass: transmission loss rises with frequency -> roll off highs, keep a little 'boxy' low-mid
    out = lp(out, 1500, 2, circ=True)
    out = eq(out, 'highshelf', 900, -6, circ=True)
    out = eq(out, 'peak', 220, 2.0, 0.8, circ=True)
    return finish(name, out, 'I', -40.0,
                  'The grey city behind the glass: very distant traffic wash (real Lithuanian road, highway and a European city, '
                  'heavily low-passed), wind over the roofs (felix.blume), low city rumble, quiet 50 Hz grid, one far electric '
                  'train pass L->R and a fainter rumble later, two far dogs with street slap echo; everything muffled by the pane. Seamless.',
                  True, 2, use='2D, volume = proximity to nearest window (0 at 10 m, 1 at 1 m) x 0.7')

def nb_win_rain_glass():
    CUR[0] = name = 'nb_win_rain_glass'
    T = 48.0; Ln = sec(T)
    rng = np.random.default_rng(4848)
    cab = texture(L_('rain_cabin'), Ln, grain=5.0, seed=31)
    cab = lp(hp(cab, 120, 2, circ=True), 7000, 2, circ=True)
    cab = eq(cab, 'peak', 1000, -4, 1.0, circ=True)   # tame the roof-board ring of the cabin recording
    cty = texture(L_('rain_city'), Ln, grain=4.5, seed=32)
    cty = lp(hp(cty, 60, 2, circ=True), 1100, 2, circ=True)   # the street, through glass
    # rain heard from a (half-open) window, now closed: real recording, highs rolled off by the pane
    win = loop_x(L_('rain_window', 62, 54), Ln, sec(6))
    win = lp(hp(win, 70, 2, circ=True), 2600, 2, circ=True)
    def nrm(z): return z / (np.sqrt(np.mean(z ** 2)) + 1e-12)
    out = db(0) * nrm(win) + db(-6) * nrm(cab) + db(-10) * nrm(cty)
    # individual drops tapping the pane: real water drops cut at onsets, short and bright
    dr = mono(L_('drops')); dr = hp(dr, 900, 2)
    on = onsets(dr, thr=0.18, gap=0.08)
    taps = np.zeros((Ln, 2))
    t = 0.0
    while t < T:
        i = on[rng.integers(len(on))]
        g = dr[max(0, i - sec(0.001)):i + sec(0.045)].copy()
        g = speed(g, rng.uniform(1.3, 2.0)); g = A.fades(g, 0.0005, 0.02)
        g = g / (np.abs(g).max() + 1e-9) * rng.uniform(0.2, 1.0) ** 2
        place(taps, A.pan(g, rng.uniform(-0.8, 0.8)), t)
        t += rng.exponential(0.22)
    taps = A.conv_circ(taps, A.IR('smallroom'), wet=0.3, dry=1.0)
    out += db(-12) * taps / (np.sqrt(np.mean(taps ** 2)) + 1e-12)
    out *= A.pmod(Ln, 1.5, (1, 2), seed=9)[:, None]
    return finish(name, out, 'I', -40.0,
                  'Light rain on the pane: real rain recorded at a window (RutgerMuller), low-passed as if the window were shut, '
                  'close patter of real rain on a cabin (roof ring tamed), the street rain further out, and single drops tapping '
                  'the glass (real water drops, shortened and brightened). Seamless.',
                  True, 2, use='optional 2D variant layer, same proximity curve as city_drone x 0.6; swap in on rainy nights')

# ----------------------------------------------------------------------------------------
# music: nb_mus_window
# ----------------------------------------------------------------------------------------
def nb_mus_window():
    CUR[0] = 'nb_mus_window'
    N, I = M.N, M.I
    s = M.Song(60, 4, 38, loop=True, seed=1977)       # 152 s, free time
    # harmonium + accordion: very sparse, long swells (attack 3-5 s), lots of air between them
    plan = [  # t, chord (D minor world, A-D-E-F colours), dur, accordion top note or None
        (0.0, ['D3', 'F3', 'A3'], 13, 'A4'),
        (15.0, ['D3', 'F3', 'A#3'], 11, None),
        (40.0, ['D3', 'G3', 'A#3'], 12, 'D5'),
        (55.0, ['C#3', 'E3', 'A3'], 11, None),
        (71.0, ['D3', 'A3', 'E4'], 14, 'F4'),
        (88.0, ['D3', 'G3', 'D#4'], 10, None),          # bII colour (Eb) over D
        (113.0, ['C3', 'F3', 'A3'], 12, 'E5'),
        (127.0, ['D3', 'G3', 'A#3', 'E4'], 11, None),
        (140.0, ['D3', 'E3', 'A3'], 13, 'C#5'),         # A sus -> leans into the Dm at the loop start
    ]
    for t0, ch, d, top in plan:
        for k, nm in enumerate(ch):
            x = I('harmonium').note(N(nm), dur=d, attack=4.0, release=5.0, cents=s.rng.uniform(-6, 6))
            x = M.bellows(x, s.rng.uniform(5, 8), 3.0, s.rng.uniform(0, 6))
            s.add('harm', x, t0 + k * 0.35, -9 - 2.5 * np.log2(len(ch)), 0.35 * (k - (len(ch) - 1) / 2))
        x = I('harmonium').note(N(ch[0]) - 12, dur=d, attack=5.0, release=5.0)
        s.add('harm', x, t0, -15, -0.1)
        if top:
            a = I('accordion').note(N(top), dur=d * 0.7, attack=2.5, release=3.5, cents=s.rng.uniform(-5, 5))
            a = M.bellows(a, 4.0, 3.5, 1.0)
            s.add('acc', a, t0 + 2.0, -17, 0.3)
    # distant celesta: fragments of the motif A-D-E-F, slow, uneven, never quite finished
    frags = [
        (7.0, ['A5', 'D6', 'E6', 'F6'], 1.45),
        (33.0, ['E6', None, 'D6', 'C#6'], 1.9),
        (62.0, ['A5', 'D6', 'E6'], 1.7),
        (96.0, ['F6', 'E6', 'D6', None, 'A5'], 1.6),
        (118.0, ['A5', 'D6', 'E6', 'F6', None, 'G6', 'F6', 'E6'], 1.25),
        (146.0, ['D6'], 1.0),
    ]
    for t0, notes, step in frags:
        for k, nm in enumerate(notes):
            if not nm: continue
            c = s.rng.uniform(-14, 14)
            x = I('celesta').note(N(nm), dur=3.5, cents=c, release=1.5)
            s.add('cel', x, t0 + k * step + s.rng.uniform(-0.08, 0.12), -2 - 1.2 * k, s.rng.uniform(-0.5, 0.5))
    # soft choir: far, wordless, a few breaths
    for t0, inst, nm, d, g, p in ((26.0, 'choir_A_oo', 'A4', 12, -10, -0.3), (78.0, 'choir_B_oo', 'D3', 14, -9, 0.1),
                                  (100.0, 'choir_A_oo', 'F4', 10, -13, 0.4), (132.0, 'choir_B_oo', 'A2', 14, -10, -0.2),
                                  (133.0, 'choir_A_oo', 'E4', 11, -14, 0.3)):
        x = I(inst).note(N(nm), dur=d, layer=0, attack=4.0, release=5.0)
        s.add('voice', x, t0, g, p)
    # one bowed-glass shimmer, far
    s.add('glass', I('glass').note(N('D5'), dur=9, attack=3.5, release=4.0, cents=-8), 104.0, -22, -0.6)
    proc = M.std_proc(s, {
        'harm': dict(hp=60, lp=1800, wow=0.3, rt=6.5, wet=0.6, dry=0.7, pre=0.04, seed=7),
        'acc': dict(hp=150, lp=2600, wow=0.35, rt=6.5, wet=0.75, dry=0.45, pre=0.05, seed=8),
        'cel': dict(gain=-7, hp=450, lp=4200, wow=0.55, rt=8.0, wet=1.0, dry=0.25, pre=0.09, seed=9),
        'voice': dict(gain=6, hp=140, lp=2200, rt=7.5, wet=1.0, dry=0.25, pre=0.07, seed=10),
        'glass': dict(hp=300, lp=5000, rt=8.0, wet=1.0, dry=0.2, pre=0.08, seed=11),
    })
    y = M.finish('nb_mus_window', s, proc, -28.0, True, tp=-1.3)
    ogg = os.path.join(OUT_MUS, 'nb_mus_window.ogg')
    m = ebur(ogg)
    used = set()
    for nm in ('harmonium', 'accordion', 'celesta', 'choir_A_oo', 'choir_B_oo', 'glass'):
        used |= I(nm).used
    info = dict(desc='Window music: very sparse harmonium chords with a few accordion top notes, distant celesta fragments of '
                     'the A-D-E-F motif (never completed), soft far wordless choir, one bowed wine-glass shimmer; '
                     'low-passed (fog), tape wow, 6.5-8 s reverbs. D minor with Eb and C# colours. 152 s, free time.',
                use='2D, volume = proximity x look factor, fade 2-3 s', loop=True, ch=2, dur=round(len(y) / SR, 2), **m,
                crest_db=round(m['TP'] - m['Smax'], 1), sources=['music samples: ' + ', '.join(sorted(os.path.relpath(u, DL) for u in used))])
    info.update(seam_check(ogg))
    REPORT['nb_mus_window'] = info
    print('nb_mus_window', json.dumps({k: v for k, v in info.items() if k not in ('desc', 'use', 'sources')}), flush=True)
    return y

ASSETS = dict(wind_glass=nb_win_wind_glass, frame_rattle=nb_win_frame_rattle, rattle_gust=nb_win_rattle_gust,
              city_drone=nb_win_city_drone, rain_glass=nb_win_rain_glass, mus_window=nb_mus_window)

def main(filters):
    for k, fn in ASSETS.items():
        if filters and not any(f in k for f in filters): continue
        print('building', k, flush=True)
        fn()
    rep = os.path.join(WAVD, 'report.json')
    old = json.load(open(rep)) if os.path.exists(rep) else {}
    old.update(REPORT)
    json.dump(old, open(rep, 'w'), indent=1)

if __name__ == '__main__':
    main(sys.argv[1:])
