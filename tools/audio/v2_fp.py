#!/usr/bin/env python3
"""
v2_fp.py  --  Recursive Improvement / NightBuild, audio v2, agent "fp".

First-person HANDS contact sounds for the hands animator (FP_ANIMATION_GUIDE section 5).
Rule for every file: the game fires the clip 0-1 frame BEFORE the visual contact frame, so
the CONTACT TRANSIENT IS AT SAMPLE 0-48 (onset <= 1 ms), no reach / rustle lead-in, short,
dry (no room reverb), close-miked.  Built only from real CC0 / CC BY 4.0 recordings
(Oculus Audio Pack 01, Ben Burnes CC0 packs, rubberduck CC0 packs, Kenney CC0 packs,
OpenGameArt CC0 entries mirrored by zuujis-cc0).  No limiter / compressor: gain only,
true peak <= -1 dBTP verified on the final OGG.

How the zero-pre-roll cut works: every layer is cut from its source at the detected onset of
the chosen event (first sample above -24 dB of the event's local peak, or 3x the local noise
floor), minus 8 samples, with a 16-sample raised-cosine fade-in.  After mixing, the file is
trimmed again so that the first sample above -30 dB of the file peak sits at sample 8.
The onset reported in the manifest is measured on the DECODED OGG: first sample whose
|x| >= 10 % (-20 dB) of the file's sample peak.

Re-runnable:  python3 -I tools/audio/v2_fp.py [name_filter]
Reuses DSP / metadata helpers of tools/audio/v2_interact.py (same folder).
Inputs : /home/claude/dl_cc0/...   (downloads, untouched)
Outputs: Assets/NightBuild/Resources/Audio/FP/nb_fp_*.ogg + MANIFEST_fp.md
WAV masters: /home/claude/audio_src/v2/fp/
"""
import os, sys, io, re, json, subprocess
import numpy as np
import soundfile as sf
from scipy import signal

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import v2_interact as IX  # noqa: E402  (DSP helpers + source metadata of the interact pack)

DL = IX.DL
SR = IX.SR
OUT = '/home/claude/repo/Assets/NightBuild/Resources/Audio/FP'
WAV = '/home/claude/audio_src/v2/fp'
PNG = '/home/claude/audio_src/v2_png/fp'
CREDITS = '/home/claude/audio_src/v2/CC_BY_CREDITS_fp.txt'

# ----------------------------------------------------------------- sources
O, OX, FO = IX.O, IX.OX, IX.FO
BBT, BBK, BBS, BBB, BBR = IX.BBT, IX.BBK, IX.BBS, IX.BBB, IX.BBR
MPC, MSC, MKK, RD, RPG, KEN, OW, UNI = IX.MPC, IX.MSC, IX.MKK, IX.RD, IX.RPG, IX.KEN, IX.OW, IX.UNI
BBP = "lav_ix/bb - Pill Bottles (Jun 2021)/"
BBC = "lav_ix/bb - Rubik's Cube (Feb 2021)/"
KI = 'fp_lav/kenney_impactsounds/Audio/'
R100 = 'fp_lav/100-CC0-SFX/'
R100B = 'fp_lav/100-cc0-sfx-2/'
RBFH = 'fp_lav/75-cc0-breaking-falling-hit-sfx/'
MELON = 'fp_lav/Micro Pack - CaptSubtle - Melon/'
PIEZO = 'core_oga_misc/oga11/beep-tone-sound-sfx/beep.wav'
BUZZER = 'opengameart-sound-effect-12/files/7-mechanical-clicks-and-buzzes/mechanical/mechanical/buzzerr-01.flac'
MCLICK = 'opengameart-sound-effect-12/files/7-mechanical-clicks-and-buzzes/mechanical/mechanical/mechanical_clicks-0%d.flac'
PLUGIN = 'oga_ix/oga-10/sfx-plug-in-plug-out/Plug In, Plug Out/Plug-in.wav'
CLASP = 'oga_ix/oga-3/small-metal-clasp-open-close-switching/small_metal_clasp.mp3'
SV1, SV2 = O + 'MOTRSrvo_Servo_OS_01.ogg', O + 'MOTRSrvo_Servo_OS_02.ogg'

LAV_COMMIT = IX.LAV_COMMIT
OGA_COMMITS = IX.OGA_COMMITS


def meta(rel):
    if rel.startswith('fp_lav/'):
        p = rel[len('fp_lav/'):]
        top = p.split('/')[0]
        if top.startswith('kenney_impact'):
            a = 'Kenney (kenney.nl, "Impact Sounds")'
        elif top.startswith(('100-', '75-')):
            a = 'rubberduck (OpenGameArt, "%s")' % top
        elif top.startswith('Micro Pack'):
            a = 'Ben Burnes / Abstraction (pack "%s")' % top
        else:
            a = '?'
        return dict(repo='lavenderdotpet/CC0-Public-Domain-Sounds', commit=LAV_COMMIT, path=p, author=a,
                    license='CC0 1.0')
    if rel == PIEZO:
        return dict(repo='zuujis-cc0/opengameart-sound-effect-11', commit=OGA_COMMITS['11'],
                    path='beep-tone-sound-sfx/beep.wav', author='qubodup ("Beep Tone Sound SFX") via OpenGameArt',
                    license='CC0 1.0')
    if rel.startswith('opengameart-sound-effect-12/files/'):
        return dict(repo='zuujis-cc0/opengameart-sound-effect-12', commit=OGA_COMMITS['12'],
                    path=rel[len('opengameart-sound-effect-12/files/'):],
                    author='qubodup ("7 mechanical clicks and buzzes") via OpenGameArt', license='CC0 1.0')
    if rel == PLUGIN:
        return dict(repo='zuujis-cc0/opengameart-sound-effect-10', commit=OGA_COMMITS['10'],
                    path=rel[len('oga_ix/oga-10/'):], author='CleytonKauffman ("SFX - Plug In, Plug Out") via OpenGameArt',
                    license='CC0 1.0')
    if rel == CLASP:
        return dict(repo='zuujis-cc0/opengameart-sound-effect-3', commit=OGA_COMMITS['3'],
                    path=rel[len('oga_ix/oga-3/'):],
                    author='sinny ("small metal clasp (open, close, switching)") via OpenGameArt', license='CC0 1.0')
    if rel.startswith("lav_ix/bb - Pill") or rel.startswith("lav_ix/bb - Rubik"):
        p = rel[len('lav_ix/'):]
        return dict(repo='lavenderdotpet/CC0-Public-Domain-Sounds', commit=LAV_COMMIT, path=p,
                    author='Ben Burnes / Abstraction (pack "%s")' % p.split('/')[0], license='CC0 1.0')
    return IX.meta(rel)


# ----------------------------------------------------------------- DSP
_dn_cache = {}


def src_audio(rel, dn=False):
    x = IX.load(rel)
    if dn:
        if rel not in _dn_cache:
            _dn_cache[rel] = IX.denoise(x, 14.0)
        x = _dn_cache[rel]
    return x


def find_onset(x, t, win=(-0.02, 0.05)):
    """sample index of the event onset near time t (s)"""
    a = max(0, int((t + win[0]) * SR)); b = min(len(x), int((t + win[1]) * SR))
    seg = np.abs(x[a:b])
    pk = seg.max() + 1e-12
    na = max(0, a - int(0.03 * SR))
    noise = np.percentile(np.abs(x[na:a]), 95) if a - na > 100 else 0.0
    thr = max(pk * 10 ** (-24 / 20), noise * 3.0)
    idx = np.where(seg > thr)[0]
    return a + (idx[0] if len(idx) else 0)


class H:
    """one layer, cut at the onset of an event found near source time t"""

    def __init__(self, src, t=0.0, dur=0.2, at=0.0, g=0.0, st=0.0, hp=None, lp=None, eq=None, dn=False,
                 fi=16, fo=None, find=True, rev=False, arr=None, label=None, win=(-0.02, 0.05)):
        self.__dict__.update(locals()); del self.__dict__['self']

    def render(self):
        if self.arr is not None:
            x = self.arr.copy()
        else:
            full = src_audio(self.src, self.dn)
            s = find_onset(full, self.t, self.win) - 8 if self.find else int(self.t * SR)
            s = max(0, s)
            x = full[s:s + int(self.dur * SR)].copy()
            if self.rev:
                x = x[::-1].copy()
        x = IX.pitch(x, self.st)
        if self.hp:
            x = IX.bq_hp(x, self.hp)
        if self.lp:
            x = IX.bq_lp(x, self.lp)
        for (f, gdb, q) in (self.eq or []):
            x = IX.peq(x, f, gdb, q)
        n = len(x)
        fi = int(self.fi) if self.fi >= 1 else int(self.fi * SR)
        if fi > 0:
            x[:fi] *= np.sin(np.linspace(0, np.pi / 2, fi)) ** 2
        fo = int((self.fo if self.fo is not None else min(0.06, 0.35 * n / SR)) * SR)
        fo = min(fo, n)
        if fo > 0:
            x[n - fo:] *= np.cos(np.linspace(0, np.pi / 2, fo)) ** 2
        return x * 10 ** (self.g / 20)


def build(rec):
    parts = []; total = 0
    for ly in rec['layers']:
        x = ly.render(); s = int(round(ly.at * SR))
        parts.append((s, x)); total = max(total, s + len(x))
    y = np.zeros(total + 16)
    for s, x in parts:
        y[s:s + len(x)] += x
    y = IX.bq_hp(y, rec.get('hp', 40), 2)
    pk = np.abs(y).max()
    # contact = first sample above -20 dB of the file peak; anything softer before it (finger touch before a
    # key bottoms out, motor spin-up hiss) is cut so the contact lands at sample 8
    a = max(0, np.where(np.abs(y) > pk * 10 ** (rec.get('thr', -14) / 20))[0][0] - 8)
    rec['_trim_ms'] = round(1000.0 * a / SR, 1)
    y = y[a:]
    y[:8] *= np.sin(np.linspace(0, np.pi / 2, 8)) ** 2
    hop = int(0.004 * SR)
    env = np.array([np.abs(y[i:i + hop]).max() for i in range(0, len(y), hop)])
    last = np.where(env > pk * 10 ** (-60 / 20))[0][-1]
    y = y[:min(len(y), (last + 1) * hop + int(0.01 * SR))]
    if rec.get('maxdur'):
        y = y[:int(rec['maxdur'] * SR)]
    n = len(y); fo = min(int(0.03 * SR), n // 3)
    y[n - fo:] *= np.cos(np.linspace(0, np.pi / 2, fo)) ** 2
    m = IX.mom_max(y)
    y = y * 10 ** ((rec['lufs'] - m) / 20)
    tp = IX.true_peak(y)
    if tp > -1.5:
        y = y * 10 ** ((-1.5 - tp) / 20)
    return y


def decode(path):
    raw = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-f', 'wav', '-acodec', 'pcm_f32le', '-'],
                         capture_output=True, check=True).stdout
    x, sr = sf.read(io.BytesIO(raw), dtype='float64')
    return x


def onset_ms(x):
    pk = np.abs(x).max()
    return 1000.0 * np.where(np.abs(x) >= 0.1 * pk)[0][0] / SR


def peak_ms(x):
    return 1000.0 * np.argmax(np.abs(x)) / SR


def encode(y, name):
    os.makedirs(OUT, exist_ok=True); os.makedirs(WAV, exist_ok=True)
    wav = os.path.join(WAV, name + '.wav'); ogg = os.path.join(OUT, name + '.ogg')
    for _ in range(5):
        sf.write(wav, y.astype(np.float32), SR, subtype='FLOAT')
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-ac', '1', '-ar', str(SR), '-c:a', 'libvorbis',
                        '-q:a', '6', ogg], check=True)
        M, S, TP, dur = IX.ffmpeg_measure(ogg)
        if TP <= -1.0:
            break
        y = y * 10 ** ((-1.3 - TP) / 20)
    d = decode(ogg)
    return M, S, TP, len(d) / SR, onset_ms(d), y, d


# ----------------------------------------------------------------- recipes
R = []


SOFT = ('jingle', 'drawer', 'crowbar', 'whirr', 'squeak', 'ui_beep', 'ui_error', 'creak', 'pickup_paper')


def rec(name, use, lufs, layers, maxdur=None, note='', thr=None):
    if thr is None:
        thr = -20 if any(k in name for k in SOFT) else -14
        if name.startswith(('nb_fp_key_tap', 'nb_fp_key_space', 'nb_fp_key_enter')):
            thr = -6     # keys: trim the soft finger touch, start on the bottom-out
    R.append(dict(name=name, use=use, lufs=lufs, layers=layers, maxdur=maxdur, note=note, thr=thr))


MLC = KEN + 'metalClick.ogg'
MLT = KEN + 'metalLatch.ogg'

# ---- torch (tail-cap switch press, contact = click)
FL1, FL2 = BBT + 'Flashlight Clicky 1.wav', BBT + 'Flashlight Clicky 2.wav'
for i, (src, t, st) in enumerate([(FL1, 0.721, 0), (FL2, 0.674, 0), (FL2, 0.131, 0.7)], 1):
    rec('nb_fp_torch_click_%02d' % i, 'flashlight tail-cap switch click (thumb press)', -29, [
        H(src, t, 0.10, st=st, hp=300, dn=True, fo=0.03, label='switch click'),
        H(MLC, 0.09, 0.07, g=-16, st=[0, -2, 1][i - 1], hp=1500)], maxdur=0.2)

# ---- keys
for i, (src, t, st) in enumerate([(RD + 'keys_01.ogg', 0.06, 0), (RD + 'keys_02.ogg', 0.0, -0.5),
                                  (RD + 'keys_03.ogg', 0.0, 0.5)], 1):
    rec('nb_fp_key_jingle_%02d' % i, 'key ring jingles as the hand grabs / shakes it', -26, [
        H(src, t, 0.40, st=st, hp=300, fo=0.12, label='key jingle')], maxdur=0.42)
LK = OX + 'MECHLock_%s.ogg'
for i, (f, t, d) in enumerate([('DoorLockKey_OS_02', 0.291, 0.30), ('DoorUnlockKey_OS_02', 0.204, 0.30),
                               ('DoorUnlockKey_OS_03', 0.133, 0.28)], 1):
    rec('nb_fp_key_insert_%02d' % i, 'key tip hits the keyway and slides in over the pins', -27, [
        H(LK % f, t, d, hp=180, fo=0.06, label='tip contact + pin rasp')])
for i, (f, t, d, note) in enumerate([('DoorUnlockKey_OS_02', 0.786, 0.18, 'turn click 1 of 2 (cam engages)'),
                                     ('DoorUnlockKey_OS_02', 1.363, 0.34, 'turn click 2 of 2 (bolt throws)'),
                                     ('DoorLockKey_OS_01', 0.605, 0.20, 'variant of click 1 (other lock)'),
                                     ('DoorLockKey_OS_01', 0.854, 0.34, 'variant of click 2 (other lock)')], 1):
    rec('nb_fp_lock_click_%02d' % i, 'key turn in lock: ' + note, -26 if i in (2, 4) else -28, [
        H(LK % f, t, d, hp=150, label='lock click', win=(0.0, 0.04))], thr=-8)
for i, (src, t, d, st, lay2) in enumerate([
        (RPG + 'lock_02.ogg', 0.05, 0.30, 0, H(RD + 'metal_hit_03.ogg', 0.0, 0.15, g=-14, st=6, hp=600)),
        (RPG + 'lock_01.ogg', 0.04, 0.24, -1, H(MLT, 0.0, 0.2, g=-10, hp=400)),
        (CLASP, 0.131, 0.06, -3, H(RPG + 'lock_03.ogg', 0.136, 0.18, g=-6, st=-1, hp=300))], 1):
    rec('nb_fp_padlock_shackle_%02d' % i, 'padlock shackle snaps / pops (hand pulls it open or presses it shut)', -25, [
        H(src, t, d, st=st, hp=200, label='shackle clack'), lay2])

# ---- fuse
CER = OX + 'CERMImpt_CeramicSmallImpact_OS_01.ogg'
rec('nb_fp_fuse_seat_01', 'fuse snaps into its spring clips', -26, [
    H(MLT, 0.0, 0.22, hp=200, label='clip snap'),
    H(BBR + 'Plastic Thump 9.wav', 0.0, 0.2, g=-9, lp=2500),
    H(CER, 0.26, 0.2, g=-14, st=5, hp=700)])
rec('nb_fp_fuse_seat_02', 'fuse snaps into its spring clips', -26, [
    H(MPC + 'Lid Snap.wav', 0.0, 0.25, hp=150, label='clip snap'),
    H(BBS + 'Click Button 2.wav', 0.154, 0.2, g=-9, hp=300)])
rec('nb_fp_fuse_seat_03', 'porcelain plug fuse seats in socket (last quarter-turn click)', -26, [
    H(BBS + 'Spring Loaded Plastic 4.wav', 0.077, 0.2, hp=200, label='seat click'),
    H(CER, 0.26, 0.25, g=-8, st=3, hp=500), H(MLC, 0.09, 0.07, g=-15, st=-3, hp=900)])

# ---- drawers (contact = the drawer starts moving with a knock; slide follows; no hand lead-in)
DWO1, DWO2 = OX + 'DRWRWood_DrawerOpen_OS_01.ogg', OX + 'DRWRWood_DrawerOpen_OS_02.ogg'
DWC1, DWC2 = OX + 'DRWRWood_DrawerClose_OS_01.ogg', OX + 'DRWRWood_DrawerClose_OS_02.ogg'
KNW = RD + 'wood_hit_0%d.ogg'
rec('nb_fp_drawer_slide_wood_01', 'wooden desk drawer jerks loose and slides out', -24, [
    H(DWO1, 0.0, 0.95, hp=60, fo=0.2, label='drawer slide'),
    H(KNW % 2, 0.0, 0.12, g=-5, st=4, hp=300, lp=6000)])
rec('nb_fp_drawer_slide_wood_02', 'wooden drawer slides out (short pull)', -24, [
    H(DWO2, 0.0, 0.80, hp=60, fo=0.2, label='drawer slide'),
    H(KNW % 5, 0.0, 0.12, g=-3, st=5, hp=300, lp=6000)])
rec('nb_fp_drawer_slide_wood_03', 'wooden drawer pushed in, slides and knocks shut', -24, [
    H(DWC2, 0.034, 1.25, hp=60, fo=0.15, label='drawer slide + shut')])
DMV = BBT + 'Drawer Move.wav'
rec('nb_fp_drawer_slide_metal_01', 'steel cabinet drawer rolls out, contents rattle', -24, [
    H(DMV, 0.969, 0.75, hp=80, dn=True, fo=0.2, label='metal drawer slide')])
rec('nb_fp_drawer_slide_metal_02', 'steel cabinet drawer rolls out, contents rattle', -24, [
    H(DMV, 0.502, 0.60, hp=80, dn=True, fo=0.15, label='metal drawer slide'),
    H(MLT, 0.0, 0.15, g=-12, st=-4, hp=300)])
rec('nb_fp_drawer_slide_metal_03', 'steel drawer pushed in, rolls and clanks shut', -24, [
    H(BBT + 'Close Drawer 1.wav', 1.239, 0.55, hp=60, dn=True, fo=0.2, label='shut clank'),
    H(BBT + 'Close Drawer 1.wav', 0.86, 0.36, find=False, at=0.0, g=-8, hp=80, dn=True, fi=0.001, fo=0.1)])

# ---- pickups (contact = fingers close on the object; tiny lift tail allowed after)
rec('nb_fp_pickup_paper_01', 'fingers grab a sheet of paper (crisp crackle)', -28, [
    H(MPC + 'Floppy Paper.wav', 0.153, 0.45, hp=200, dn=True, fo=0.15, label='paper grab')])
rec('nb_fp_pickup_paper_02', 'fingers grab a sheet of paper', -28, [
    H(BBB + 'Page Turn 3.wav', 1.126, 0.32, hp=200, dn=True, fo=0.12, label='paper grab')])
rec('nb_fp_pickup_paper_03', 'fingers grab a note / page', -28, [
    H(OW + 'Paper/pageturn1.wav', 0.037, 0.30, hp=200, fo=0.12, label='paper grab')])
for i, (k, st, tail) in enumerate([('000', 0, 0.15), ('002', -1, 0.2), ('004', 1, 0.15)], 1):
    rec('nb_fp_pickup_metal_%02d' % i, 'fingers take a small metal object (tool, part, lighter)', -27, [
        H(KI + 'impactMetal_light_%s.ogg' % k, 0.0, 0.30, st=st, hp=250, label='metal contact'),
        H(MKK + 'Small Knife - Scrape %d.wav' % (1 + i), 0.10, tail, at=0.02, g=-17, hp=900, fi=0.004)])
rec('nb_fp_pickup_plastic_01', 'fingers take a plastic object (case, box, cassette)', -28, [
    H(BBR + 'Plastic Case 2.wav', 0.078, 0.28, hp=200, label='plastic contact')])
rec('nb_fp_pickup_plastic_02', 'fingers take a plastic object', -28, [
    H(BBR + 'Plastic Case 1.wav', 2.252, 0.25, hp=200, st=-1, label='plastic contact')])
rec('nb_fp_pickup_plastic_03', 'fingers take a plastic object', -28, [
    H(BBR + 'Plastic Lid 1.wav', 1.518, 0.10, hp=200, fo=0.04, label='plastic contact'),
    H(BBR + 'Plastic Case 3.wav', 0.096, 0.15, g=-9, at=0.0, hp=250)])
for i, (src, t, st, sw) in enumerate([(KI + 'impactGlass_light_001.ogg', 0, 0, R100 + 'glass_01.ogg'),
                                      (KI + 'impactGlass_light_003.ogg', 0, -1, RBFH + 'bfh1_glass_hit_01.ogg'),
                                      (R100B + 'sfx100v2_glass_04.ogg', 0, 0, KI + 'impactGlass_light_004.ogg')], 1):
    rec('nb_fp_pickup_glass_%02d' % i, 'fingers take a glass object (vial, bottle, jar): glass clink', -28, [
        H(src, t, 0.30, st=st, hp=300, label='glass contact'),
        H(sw, 0.0, 0.25, g=-12, st=2, hp=800)])

# ---- laptop keys (Cherry KC1000 membrane takes, varispeeded to read as low-travel keys)
UK = [UNI + 'Single Keys/keypress-0%02d.wav' % i for i in range(1, 33)]
for i, (k, st) in enumerate([(4, 2.0), (1, 2.5), (6, 1.5), (15, 3.0), (18, 2.2), (20, 1.8), (29, 2.8), (30, 2.0)], 1):
    rec('nb_fp_key_tap_%02d' % i, 'single laptop key tap (bottom-out)', -31, [
        H(UK[k - 1], 0.0, 0.20, st=st, hp=280, lp=11000, eq=[(180, -3, 0.8)], fo=0.05, label='key bottom-out')])
for i, (k, k2) in enumerate([(5, 13), (22, 9), (17, 27)], 1):
    rec('nb_fp_key_space_%02d' % i, 'laptop space bar press (wide key, stabiliser rattle)', -29, [
        H(UK[k - 1], 0.0, 0.24, hp=180, lp=8000, fo=0.05, label='bar bottom-out'),
        H(UK[k2 - 1], 0.0, 0.14, at=0.012, g=-10, st=-2, hp=600, lp=6000, fo=0.05)])
for i, (k, bb) in enumerate([(2, 'Keyboard - Key 1.wav'), (19, 'Keyboard - Key 2.wav'), (24, 'Keyboard - Key 4.wav')], 1):
    rec('nb_fp_key_enter_%02d' % i, 'laptop enter key (firmer press)', -28, [
        H(UK[k - 1], 0.0, 0.26, st=1.0, hp=220, lp=10000, fo=0.05, label='key bottom-out'),
        H(BBK + bb, 0.04, 0.2, g=-11, st=2, hp=500, lp=7000, fo=0.05)])

# ---- terminal UI (real piezo beeper / real mechanical buzzer)
PZ = IX.load(PIEZO)


def piezo(dur, st=0.0):
    """real piezo beep, sustained by overlapping its own steady middle (no synthesis)"""
    s = find_onset(PZ, 0.0) - 4
    body = PZ[s + int(0.012 * SR):s + int(0.075 * SR)]
    head = PZ[s:s + int(0.012 * SR)]
    n = int(dur * SR / 2 ** (st / 12)); y = np.zeros(n + len(body))
    y[:len(head)] += head
    pos = len(head) - 256; xf = 256
    w = np.ones(len(body)); w[:xf] = np.linspace(0, 1, xf); w[-xf:] = np.linspace(1, 0, xf)
    while pos < n:
        y[pos:pos + len(body)] += body * w
        pos += len(body) - xf
    return y[:n]


def beeps(pattern, st):
    """pattern: list of (start_s, dur_s)"""
    end = max(a + d for a, d in pattern)
    y = np.zeros(int((end + 0.01) * SR))
    for a, d in pattern:
        b = piezo(d, 0.0); s = int(a * SR / 2 ** (st / 12)); y[s:s + len(b)] += b
    return y


rec('nb_fp_ui_beep_01', 'terminal key-confirm beep (short piezo chirp)', -26, [
    H(None, arr=beeps([(0, 0.06)], 0), st=0, hp=400, fi=4, fo=0.008, label='beep')])
rec('nb_fp_ui_beep_02', 'terminal beep, lower and a bit longer', -26, [
    H(None, arr=beeps([(0, 0.09)], 0), st=-3, hp=400, fi=4, fo=0.01, label='beep')])
rec('nb_fp_ui_beep_03', 'terminal double-chirp (accepted / ready)', -26, [
    H(None, arr=beeps([(0, 0.045), (0.085, 0.045)], 0), st=1, hp=400, fi=4, fo=0.008, label='beep')])
BZ = IX.load(BUZZER)
rec('nb_fp_ui_error_01', 'old terminal error: short mechanical buzzer rasp', -24, [
    H(BUZZER, 0.0, 0.17, hp=120, lp=9000, fo=0.03, label='buzz')])
rec('nb_fp_ui_error_02', 'old terminal error: two low buzzer rasps', -24, [
    H(BUZZER, 0.0, 0.09, st=-3, hp=120, lp=8000, fo=0.012, label='buzz 1'),
    H(BUZZER, 0.0, 0.11, st=-3, at=0.13, hp=120, lp=8000, fo=0.025, label='buzz 2')])
rec('nb_fp_ui_error_03', 'old terminal error: low double piezo beep with relay tick', -24, [
    H(None, arr=beeps([(0, 0.07), (0.11, 0.12)], 0), st=-9, hp=300, lp=7000, fi=4, fo=0.012, label='low beeps'),
    H(MCLICK % 5, 0.183, 0.05, g=-14, hp=800)])

# ---- tablet
SQ = BBC + 'Small Cube - Squeeze %d.wav'
for i, (n, t, st) in enumerate([(1, 1.217, -4), (2, 0.802, -5), (3, 0.635, -3)], 1):
    rec('nb_fp_tablet_grip_creak_%02d' % i, 'hands tighten on the rugged tablet: plastic body creak', -30, [
        H(SQ % n, t, 0.30, st=st, hp=200, lp=9000, fo=0.1, label='plastic creak')])
ST = BBR + 'Smooth Texture %d.wav'
rec('nb_fp_screen_squeak_01', 'finger wipes dust off a screen: skin squeak on glass', -29, [
    H(ST % 7, 0.80, 0.34, find=True, hp=400, fi=0.0008, fo=0.08, label='finger squeak'),
    H(ST % 1, 1.30, 0.34, find=False, g=-10, hp=1500, fi=0.0008, fo=0.1)])
rec('nb_fp_screen_squeak_02', 'finger wipes a dusty screen (short squeak)', -29, [
    H(ST % 7, 1.74, 0.26, hp=400, fi=0.0008, fo=0.07, label='finger squeak'),
    H(ST % 3, 0.74, 0.26, find=False, g=-11, hp=1500, fi=0.0008, fo=0.08)])
rec('nb_fp_screen_squeak_03', 'finger drags over dusty glass: dry squeak', -29, [
    H(BBR + 'Squeaky Rustling.wav', 1.57, 0.22, st=-1, hp=500, fi=0.0008, fo=0.07, label='finger squeak'),
    H(ST % 5, 2.0, 0.22, find=False, g=-12, hp=1500, fi=0.0008, fo=0.08)])
for i, (thump, tt, slap, rat) in enumerate([(BBR + 'Plastic Thump 4.wav', 0.785, MELON + 'Slap the Melon 1.wav', BBR + 'Plastic Rattle 1.wav'),
                                            (BBR + 'Plastic Thump 7.wav', 0.320, MELON + 'Slap the Melon 2.wav', BBR + 'Plastic Rattle 2.wav'),
                                            (BBR + 'Beefy Thud 1.wav', 0.029, MELON + 'Slap the Melon 3.wav', BBR + 'Plastic Rattle 3.wav')], 1):
    rec('nb_fp_tablet_smack_%02d' % i, 'palm slaps the side of the tablet (percussive maintenance)', -22, [
        H(thump, tt, 0.35, hp=90, label='plastic body thump'),
        H(slap, 0.0, 0.18, g=-5, hp=700, lp=9000, label='palm skin slap'),
        H(rat, 0.137 if i == 1 else 0.0, 0.25, at=0.015, g=-15, hp=1500, fi=0.003)])

# ---- robot eye / lens module
TW = BBC + 'Small Cube - Twist 2.wav'
TC2 = BBP + 'Twist Cap 2.wav'
for i, (src, t, note, mg) in enumerate([(TW, 0.055, 'twist click 1 of 2 (bayonet lugs engage)', -13),
                                        (TW, 0.319, 'twist click 2 of 2 (locks home)', -10),
                                        (TC2, 0.357, 'variant of click 1', -13),
                                        (TC2, 0.446, 'variant of click 2', -10)], 1):
    rec('nb_fp_bayonet_click_%02d' % i, 'robot eye / lens module bayonet twist: ' + note, -28, [
        H(src, t, 0.10, st=-2, hp=300, label='bayonet click'),
        H(MLC, 0.09, 0.07, g=mg, st=[2, 0, 3, -1][i - 1], hp=1200)], maxdur=0.085)


def whirr(src, t_run, run, t_stop, stop, st):
    a = IX.load(src)
    s = find_onset(a, t_run) - 8
    seg = a[s:s + int(run * SR)].copy()
    e = a[int(t_stop * SR):int((t_stop + stop) * SR)].copy()
    xf = int(0.02 * SR)
    y = np.concatenate([seg[:-xf], seg[-xf:] * np.linspace(1, 0, xf) + e[:xf] * np.linspace(0, 1, xf), e[xf:]])
    return IX.pitch(y, st)


rec('nb_fp_lens_whirr_01', 'lens focus motor: short whirr and stop (0.35 s)', -30, [
    H(None, arr=whirr(SV1, 0.0, 0.42, 3.72, 0.2, 7), hp=900, lp=14000, fi=8, fo=0.04, label='focus motor')])
rec('nb_fp_lens_whirr_02', 'lens focus motor: whirr and stop (0.55 s)', -30, [
    H(None, arr=whirr(SV1, 0.0, 0.70, 3.72, 0.2, 8), hp=900, lp=14000, fi=8, fo=0.04, label='focus motor')])
rec('nb_fp_lens_whirr_03', 'lens focus motor: hunting whirr and stop (0.75 s)', -30, [
    H(None, arr=whirr(SV2, 0.112, 0.95, 7.0, 0.3, 9), hp=900, lp=14000, fi=8, fo=0.05, label='focus motor')])

# ---- tools
rec('nb_fp_tool_pickup_tick_01', 'tool lifted off the bench: small metal tick', -29, [
    H(KI + 'impactMetal_light_001.ogg', 0.0, 0.16, st=3, hp=400, label='metal tick')])
rec('nb_fp_tool_pickup_tick_02', 'tool lifted off the bench: small metal tick', -29, [
    H(BBT + 'Click 1.wav', 0.710, 0.14, hp=300, label='tool tick')])
rec('nb_fp_tool_pickup_tick_03', 'tool lifted off the bench: small metal tick', -29, [
    H(KI + 'impactTin_medium_002.ogg', 0.0, 0.14, st=2, hp=400, label='metal tick'),
    H(MLC, 0.09, 0.07, g=-12, hp=1500)])
for i, (src, t, d) in enumerate([(BBS + 'Ratchet Harsh 1.wav', 0.126, 0.045), (BBS + 'Ratchet Harsh 1.wav', 0.469, 0.038),
                                 (BBS + 'Ratchet Muted 3.wav', 0.364, 0.045), (BBS + 'Ratchet Muted 4.wav', 0.021, 0.035)], 1):
    rec('nb_fp_ratchet_click_%02d' % i, 'single ratchet pawl click (one stroke step)', -28, [
        H(src, t, d + 0.02, hp=200, lp=13000, fo=0.012, label='pawl click')], thr=-6, maxdur=d)
rec('nb_fp_plug_snap_01', 'plug / connector pushed home: snap', -27, [
    H(PLUGIN, 0.127, 0.25, hp=150, label='plug snap')])
rec('nb_fp_plug_snap_02', 'multi-pin connector latches: plastic snap', -27, [
    H(BBS + 'Spring Loaded Plastic 4.wav', 0.077, 0.18, hp=250, label='latch snap'),
    H(BBS + 'Click Button 3.wav', 0.145, 0.15, g=-9, hp=300)])
rec('nb_fp_plug_snap_03', 'round metal connector: locking ring snaps', -27, [
    H(MLC, 0.09, 0.07, hp=250, fo=0.02, label='ring snap'),
    H(BBS + 'Click Button 1.wav', 0.175, 0.15, g=-8, hp=300)])
SCR = O + 'METLFric_ScratchCreepy_OS_0%d.ogg'
rec('nb_fp_crowbar_scrape_01', 'crowbar tip bites and scrapes along steel', -21, [
    H(RD + 'tools_04.ogg', 0.413, 0.30, st=-3, g=0, hp=120, label='bar bite'),
    H(MKK + 'Big Knife - Scrape 4.wav', 0.15, 0.55, at=0.01, g=-10, st=-5, hp=150, lp=7000, fi=0.002, fo=0.15, label='scrape')])
rec('nb_fp_crowbar_scrape_02', 'crowbar drags across concrete / metal edge', -21, [
    H(RD + 'tools_09.ogg', 0.1, 0.25, st=-3, hp=120, label='bar bite'),
    H(SCR % 1, 0.25, 0.7, at=0.01, g=-2, st=-2, hp=120, lp=8000, fi=0.002, fo=0.2, label='scrape')])
rec('nb_fp_crowbar_scrape_03', 'crowbar scraped along a door edge, short', -21, [
    H(MKK + 'Unpleasant Scraping 1.wav', 0.1, 0.5, st=-4, hp=150, lp=7000, fi=0.0008, fo=0.15, label='scrape'),
    H(RD + 'metal_hit_03.ogg', 0.0, 0.2, g=-8, st=3, hp=300)])


# ----------------------------------------------------------------- run
def spectro_sheet(names, out):
    import matplotlib; matplotlib.use('Agg'); import matplotlib.pyplot as plt
    fig, axs = plt.subplots(len(names), 2, figsize=(14, 1.3 * len(names)),
                            gridspec_kw=dict(width_ratios=[3, 1]))
    axs = np.atleast_2d(axs)
    for (ax, ax2), n in zip(axs, names):
        x = decode(os.path.join(OUT, n + '.ogg'))
        f, t, S = signal.spectrogram(x, SR, nperseg=512, noverlap=448)
        ax.pcolormesh(t, f, 10 * np.log10(S + 1e-14), shading='auto', vmin=-140, vmax=-40, cmap='magma')
        ax.set_yscale('symlog', linthresh=500); ax.set_ylim(40, 24000)
        ax.set_title(n, fontsize=7, loc='left'); ax.tick_params(labelsize=5)
        k = int(0.02 * SR)
        ax2.plot(np.arange(k) / SR * 1000, x[:k], lw=0.5); ax2.axvline(1.0, color='r', lw=0.5)
        ax2.tick_params(labelsize=5)
    plt.tight_layout(); plt.savefig(out, dpi=60); plt.close()


def main():
    flt = sys.argv[1] if len(sys.argv) > 1 else ''
    os.makedirs(PNG, exist_ok=True)
    res_path = os.path.join(WAV, '_results.json')
    results = json.load(open(res_path)) if os.path.exists(res_path) else {}
    for r in R:
        if flt and flt not in r['name']:
            continue
        y = build(r)
        M, S, TP, dur, on, y, d = encode(y, r['name'])
        crest = 20 * np.log10(np.abs(d).max() + 1e-12) - M
        srcs = [ly.src for ly in r['layers'] if ly.src]
        if any(ly.arr is not None for ly in r['layers']):
            if r['name'].startswith(('nb_fp_ui_beep', 'nb_fp_ui_error_03')):
                srcs.append(PIEZO)
            if r['name'].startswith('nb_fp_lens'):
                srcs.append(SV2 if r['name'].endswith('03') else SV1)
        results[r['name']] = dict(use=r['use'], dur=round(dur, 3), M=round(M, 1), S=round(S, 1), TP=round(TP, 1),
                                  crest=round(crest, 1), onset=round(on, 2), pkms=round(peak_ms(d), 1),
                                  srcs=list(dict.fromkeys(srcs)))
        flag = '' if on <= 1.0 and TP <= -1.0 else '   <<<<< CHECK'
        if r['_trim_ms'] > 3 or peak_ms(d) > 30:
            flag += '   (trim/peak)'
        print('%-30s %5.3fs  onset %4.2fms  M%6.1f  TP%5.1f  crest%5.1f  trim %5.1fms  peak@%5.1fms%s' % (r['name'], dur, on, M, TP, crest, r['_trim_ms'], peak_ms(d), flag))
    json.dump(results, open(res_path, 'w'), indent=1)
    names = [r['name'] for r in R if r['name'] in results]
    for k in range(0, len(names), 16):
        spectro_sheet(names[k:k + 16], os.path.join(PNG, 'fp_sheet_%02d.png' % (k // 16)))
    write_manifest(results)


def write_manifest(results):
    used = {}
    L = ['# MANIFEST_fp (audio v2) — first-person HANDS contact sounds', '',
         'Folder: `Assets/NightBuild/Resources/Audio/FP/` (load with `Resources.Load<AudioClip>("Audio/FP/<name>")`).',
         'For the hands animator (FP_ANIMATION_GUIDE §5). All files: OGG Vorbis q6, 48 kHz, **mono**, one-shot, **dry** (no reverb baked in: route through the room/reverb mix group), close-miked, short.',
         '',
         '**Sync rule: the contact transient is at the very start of every file (onset <= 1 ms, i.e. sample 0-48).** Fire the clip on (or 1 frame before) the visual contact frame. There is no reach / cloth / rustle lead-in in any of these; if a reach rustle is wanted, play `Audio/Interact/nb_ix_hand_grab_cloth_*` earlier and separately.',
         'Pairs: `nb_fp_lock_click_01` + `_02` are the two clicks of ONE key turn (cam, then bolt); `_03` + `_04` are the same pair from another lock. `nb_fp_bayonet_click_01` + `_02` are the two clicks of ONE twist of the eye/lens module; `_03` + `_04` another pair.',
         '',
         'Built by `tools/audio/v2_fp.py` from **real recordings only** (cut at the detected onset, layered, EQ, varispeed; gentle spectral de-noise on some Ben Burnes takes). No limiter / compressor: gain only. Beeps: a real piezo beeper recording sustained by overlapping its own steady middle; error buzz: a real mechanical buzzer.',
         '',
         'Columns (measured on the final decoded OGG): `onset ms` = first sample >= -20 dB of the file peak. `LUFS@peak` = max momentary loudness (400 ms; ffmpeg ebur128). `TP` = true peak dBTP (ebur128 peak=true). `crest` = sample peak minus LUFS@peak. Level guide: taps/clicks -28..-31, pickups/keys -26..-28, drawers -24, smack/crowbar -21..-22, UI -24..-26.',
         '', '| file | use | dur s | onset ms | LUFS@peak | TP dBTP | crest | sources |', '|---|---|---|---|---|---|---|---|']
    for r in R:
        n = r['name']
        if n not in results:
            continue
        d = results[n]; tags = []
        for s in d['srcs']:
            m = meta(s); key = (m['repo'], m['path'])
            if key not in used:
                used[key] = (len(used) + 1, m)
            tags.append('[%d]' % used[key][0])
        L.append('| `%s` | %s | %.3f | %.2f | %.1f | %.1f | %.1f | %s |' % (
            n, d['use'], d['dur'], d['onset'], d['M'], d['TP'], d['crest'], ' '.join(tags)))
    L += ['', '## Sources', '', 'Exact file, repo @ commit, author, license. `CC BY 4.0` rows require the credit line below.', '',
          '| # | source file | repo @ commit | author | license |', '|---|---|---|---|---|']
    for (repo, path), (i, m) in sorted(used.items(), key=lambda kv: kv[1][0]):
        url = 'https://github.com/%s/blob/%s/%s' % (repo, m['commit'], path.replace(' ', '%20').replace('#', '%23'))
        L.append('| %d | [`%s`](%s) | %s@%s | %s | %s |' % (i, path, url, repo, m['commit'][:10], m['author'], m['license']))
    L += ['', '## Licenses / attribution', '',
          '- **CC BY 4.0** — Oculus Audio Pack 01 (facebookincubator/Meta-open-sound). Required credit line:',
          '  > "Oculus Audio Pack 01" by Oculus VR, LLC (https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/), licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Sounds were trimmed, layered, filtered, re-pitched and re-encoded.',
          '- **CC0 1.0** — everything else (Ben Burnes / Abstraction packs, rubberduck packs, Kenney packs via lavenderdotpet/CC0-Public-Domain-Sounds; OpenGameArt CC0 entries by unicaegames, OwlishMedia, qubodup, CleytonKauffman, sinny via zuujis-cc0 mirrors). No attribution required.',
          '', '## Honest weak spots', '', WEAK]
    open(os.path.join(OUT, 'MANIFEST_fp.md'), 'w').write('\n'.join(L) + '\n')
    oc = sorted({m['path'] for (_, _), (_, m) in used.items() if m['license'].startswith('CC BY')})
    with open(CREDITS, 'w') as f:
        f.write('CC BY attributions required by audio v2 / FP hands sounds (Assets/NightBuild/Resources/Audio/FP)\n\n')
        f.write('"Oculus Audio Pack 01" by Oculus VR, LLC (https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/), '
                'licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Sounds were trimmed, layered, filtered, re-pitched and re-encoded.\n')
        f.write('Source: https://github.com/facebookincubator/Meta-open-sound @ %s, corpora/oculus-audio-pack/ogg/:\n' % IX.OCULUS_COMMIT)
        for p in oc:
            f.write('  - %s\n' % p.split('/')[-1])


WEAK = """- Nothing here was auditioned by ear (no listening possible in this environment); all checks are onset / envelope / spectrogram / loudness analysis on the decoded OGGs.
- Zero pre-roll is enforced mechanically: the file is trimmed so the first sample above -14 dB of the file peak (-6 dB for laptop keys, -8 dB for lock clicks, -6 dB for ratchet clicks, -20 dB for slides / jingles / scrapes / squeaks / creaks / UI) sits at sample 8, with an 8-sample fade-in. On some sources this removed a soft lead (finger touch before a key bottoms out: up to 60 ms on key_enter_03 / key_tap_07; servo spin-up hiss ~28 ms on lens_whirr_01/02; 39 ms of quiet drawer creep on drawer_slide_wood_02). The loudest point is not always the first transient: key_insert (pins rasp, peak 50-200 ms in), drawer / crowbar slides (body of the slide later), ui_error buzz (rasp builds over 60-80 ms), lock_click_01/_03 (the cam click is a 15-20 ms cluster of ticks). Their CONTACT is still at sample 0-48.
- Laptop keys: full-size membrane office keyboard (Cherry KC1000) varispeeded up 1.5-3 st and high-passed to read as low-travel keys (same source family as Interact/nb_ix_laptop_key_*). Close, but a real laptop deck is a little hollower.
- Tablet grip creak: no recording of a rugged tablet body flexing exists in the CC0/CC BY pool; it is a Rubik's-cube squeeze (plastic ticks/creak) pitched down 3-5 st. Plausible as stiff plastic creak, not literally a tablet.
- Screen squeak: Ben Burnes "Smooth Texture" / "Squeaky Rustling" takes (hand rubbing smooth surfaces) where a tonal skin squeak (~0.7-1.2 kHz) occurs, with a little dry rub layered under. It is a skin-on-smooth-surface squeak; not verified to be glass specifically.
- Tablet smack: plastic thumps + the skin "slap" of a palm on a melon (high-passed so only the skin slap remains) + a faint plastic rattle. The palm/plastic blend is a design choice, not one recording.
- Bayonet clicks: Rubik's cube twist detents and a child-proof pill-cap twist (real twist-lock mechanics, plastic) with a tiny Kenney metal click layered for a metal ring. Lens whirr: Oculus servo motor varispeeded up 7-9 st with its real stop spliced on (20 ms crossfade).
- UI beep / error: the beep is a real piezo beeper (qubodup) sustained by overlapping its own steady middle (no oscillator), pitched 0/-3/+1 st (ui_error_03 -9 st: the most 'electronic' file here). Error 01/02 = a real mechanical buzzer (qubodup), short.
- Ratchet clicks are single pawl clicks cut between strokes (30-45 ms): very short by design; vary pitch/volume in game to avoid machine-gun repetition.
- Level: clicks with very high crest (torch, padlock_03, ratchet_03/04, bayonet) sit 1-3 LU under their nominal target because the -1 dBTP ceiling was met by gain only (no limiter). Raise their AudioSource volume if they feel small."""

if __name__ == '__main__':
    main()
