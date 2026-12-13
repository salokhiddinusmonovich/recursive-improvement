#!/usr/bin/env python3
"""Audio v2 - AMBIENCE (beds, point sources, one-shots) for NightBuild.

Re-runnable:  python3 -I tools/audio/v2_ambience.py [name-filter ...]

Everything here is built from REAL recordings (CC0 / public domain / CC BY 4.0, see SRC table)
that were downloaded from GitHub mirrors into /home/claude/dl_cc0/amb_* .
Synthesis is used only as a quiet glue layer (50 Hz mains hum partials, sub weight) and for
reverb impulse responses where no free recorded IR of the right space exists.

Pipeline per asset: decode -> clean (HP, de-click, trims) -> shape (speed/pitch, EQ, distance
filtering) -> spaces (recorded PD impulse responses + synthetic IRs) -> circular mixing for
loops (every layer, filter and reverb tail is wrapped so the file is sample-periodic) ->
loudness to target (own BS.1770 meter, checked again with ffmpeg ebur128 on the OGG) ->
WAV master + OGG Vorbis q6 48 kHz.
"""
import os, sys, json, subprocess, math, re
from fractions import Fraction
import numpy as np
import soundfile as sf
from scipy import signal

SR = 48000
DL = '/home/claude/dl_cc0'
OUT = '/home/claude/repo/Assets/NightBuild/Audio/Ambience'
WAVD = '/home/claude/audio_src/v2/ambience'
PNGD = '/home/claude/audio_src/v2_png/ambience'
os.makedirs(WAVD, exist_ok=True); os.makedirs(PNGD, exist_ok=True)

# ----------------------------------------------------------------------------------------
# Source registry: key -> (local path under DL, repo, commit, path in repo, author, license)
# ----------------------------------------------------------------------------------------
MO = ('facebookincubator/Meta-open-sound', '514c926efecdb3c7812bf00eedf8e5c8d61dd681', 'Oculus VR, LLC (Oculus Audio Pack 01)', 'CC BY 4.0')
LAV = ('lavenderdotpet/CC0-Public-Domain-Sounds', 'f2b6264f9ab89fabc266914c3654685d68c5a39b')
OGA = {2: '83232b5d812fc452df6f71f1079203b2d8c8429d', 3: '3b62423ed6c29b2a5e173209edb3686f8dff6c18',
       4: '6df21033da2d1ed12c6fcfc7e11adf124f33dbb5', 5: '4609618aef77a472b64e5036a92f2b8cdb23bc7b',
       8: 'f6a6985c6e6afd51e6219e77f01a789f82cc0c66', 9: '4c8ca812745b12d1bc4322097e7869a861de629e',
       10: '4e1ae3c0e08f0be5286bda943d45a87d8ee20cb3', 11: 'a9b33a0416afc42cff1f4fbbe86b80396819818d',
       12: 'd599dc24f1c1be92bf43dd92205bcab18a6b9e3d'}
REV = ('andigamesandmusic/Reverb.js', '6ad21a43346af80ca43b39762f0634ee6226ffe5')
VSCO = ('sgossner/VSCO-2-CE', '440300901dfe9275fd84e0b7763af1f8443ae62e')

SRC = {}
def _meta(key, fn):
    SRC[key] = dict(local=f'amb_Meta-open-sound/corpora/oculus-audio-pack/ogg/{fn}', repo=MO[0], commit=MO[1],
                    path=f'corpora/oculus-audio-pack/ogg/{fn}', author=MO[2], license=MO[3])
def _lav(key, p, author='Benjamin Burnes / Abstraction (pack distributed in lavenderdotpet/CC0-Public-Domain-Sounds)'):
    SRC[key] = dict(local=f'amb_CC0-Public-Domain-Sounds/{p}', repo=LAV[0], commit=LAV[1], path=p, author=author, license='CC0 1.0')
def _oga(key, n, p, author, entry):
    SRC[key] = dict(local=f'amb_opengameart-sound-effect-{n}/{p}', repo=f'zuujis-cc0/opengameart-sound-effect-{n}' if n != 1 else 'zuujis-cc0/opengameart-sound-effect',
                    commit=OGA[n], path=p, author=f'{author} (OpenGameArt "{entry}", https://opengameart.org/content/{p.split("/")[0]})', license='CC0 1.0')
def _rev(key, fn, lic, title):
    SRC[key] = dict(local=f'amb_Reverb.js/Library/{fn}', repo=REV[0], commit=REV[1], path=f'Library/{fn}',
                    author=f'OpenAIR / OpenAirLib, impulse response "{title}" (http://www.openairlib.net/auralizationdb/content/{title.lower().replace(" ", "-")})', license=lic)
def _vsco(key, fn):
    SRC[key] = dict(local=f'amb_VSCO-2-CE/Percussion/{fn}', repo=VSCO[0], commit=VSCO[1], path=f'Percussion/{fn}',
                    author='Sam Gossner and contributors (Versilian Studios VSCO 2 Community Edition)', license='CC0 1.0')

for k, fn in dict(roomtone1='AMBHome_RoomTone_LOOP_01.ogg', roomtone2='AMBHome_RoomTone_LOOP_02.ogg', hvac='MACHHvac_HVAC_LOOP_01.ogg',
                  fanloop='MACHFan_Fan_LOOP_01.ogg', machhum1='MACHMisc_MachineHum_LOOP_01.ogg', machhum2='MACHMisc_MachineHum_LOOP_02.ogg',
                  machgen1='MACHMisc_MachineGeneric_LOOP_01.ogg', machgen2='MACHMisc_MachineGeneric_LOOP_02.ogg', machroom='AMBInd_RoomToneMachineRoom_LOOP_01.ogg',
                  hvacoff='MACHHvac_HVACOff_OS_01.ogg', hvacon='MACHHvac_HVACOn_OS_01.ogg', fanoff='MACHFan_FanOff_OS_01.ogg', fanstart='MACHFan_FanStart_OS_01.ogg',
                  city='AMBUrbn_CityAmerican_LOOP_01.ogg', dogbark1='ANMLDog_DogBark_OS_01.ogg', dogbark2='ANMLDog_DogBark_OS_02.ogg',
                  train='TRNElec_TrainPassby_OS_01.ogg', subway_in='TRNSbwy_SubwayPassbyEnter_OS_01.ogg', traindoor_open='TRNDoor_TrainDoorsOpen_OS_01.ogg',
                  traindoor_close='TRNDoor_TrainDoorsClose_OS_01.ogg', wooddrop='WOODImpt_LargeWoodDrop_OS_01.ogg', carslow='VEHCar_CarEngineSlow_LOOP_01.ogg',
                  carrun='VEHCar_CarStartRunStop_OS_02.ogg', ebox='METLHndl_ElectricBoxOpen_OS_01.ogg', lever1='MECHLvr_LeverPull_OS_01.ogg',
                  lever3='MECHLvr_LeverPull_OS_03.ogg', lever5='MECHLvr_LeverPull_OS_05.ogg', lever6='MECHLvr_LeverPull_OS_06.ogg',
                  swoff='MECHSwtch_SwitchSmallOff_OS_01.ogg', swon='MECHSwtch_SwitchSmallOn_OS_01.ogg', garage_close='DOORMetl_GarageDoorClose_OS_01.ogg',
                  frontdoor='DOORWood_FrontDoorClose_OS_01.ogg', officedoor='DOORWood_OfficeDoorClose_OS_01.ogg', hatch_close='DOORMetl_HatchClose_OS_01.ogg',
                  glass_pane='GLASBrk_WindowPaneSmallBreak_OS_01.ogg', glass_bottle='GLASImpt_GlassBottleDrop_OS_01.ogg',
                  mdrop1='METLImpt_MetalObjDrop_OS_01.ogg', mdrop2='METLImpt_MetalObjDrop_OS_02.ogg', mdrop3='METLImpt_MetalObjDrop_OS_03.ogg',
                  bucket='METLImpt_BucketDrop_OS_01.ogg', creak1='WOODFric_CreaksCreepy_OS_01.ogg', creak2='WOODFric_CreaksCreepy_OS_02.ogg',
                  wooddrag='WOODFric_LargeWoodMetalDrag_OS_01.ogg', mscratch1='METLFric_ScratchCreepy_OS_01.ogg', mscratch2='METLFric_ScratchCreepy_OS_02.ogg').items():
    _meta(k, fn)

EM = 'Micro Pack - NazdyNate - Electromagnetic Sounds/'
NAZ = 'NazdyNate (Micro Pack "Electromagnetic Sounds", distributed by Benjamin Burnes / Abstraction)'
_lav('em1', EM + 'NazdyNate - EM Room Noise 1.wav', NAZ); _lav('em2', EM + 'NazdyNate - EM Room Noise 2.wav', NAZ)
_lav('em3', EM + 'NazdyNate - EM Room Noise 3.wav', NAZ); _lav('crt1', EM + 'NazdyNate - Computer Monitor 1.wav', NAZ)
_lav('crt2', EM + 'NazdyNate - Computer Monitor 2.wav', NAZ); _lav('tower1', EM + 'NazdyNate -Computer Tower 1.wav', NAZ)
_lav('tower3', EM + 'NazdyNate -Computer Tower 3.wav', NAZ)
FD = 'bb - Fans and Drones (Jul 2021)/'
_lav('furnacefan', FD + 'Furnace Fan.wav'); _lav('largefan', FD + 'Large Fan.wav'); _lav('dehum', FD + 'Dehumidifier.wav')
_lav('compfan', FD + 'Computer Fan.wav'); _lav('bathfan', FD + 'Bathroom Fan.wav'); _lav('airvent_bb', FD + 'Air Vent.wav')
_lav('hinge1', 'bb - Toolbox Rummaging (Sept 2021)/Metal Hinge 1.wav'); _lav('hinge2', 'bb - Toolbox Rummaging (Sept 2021)/Metal Hinge 2.wav')
RD = 'rubberduck (OpenGameArt, packs mirrored in lavenderdotpet/CC0-Public-Domain-Sounds)'
for k, p in dict(msheet1='100-CC0-wood-metal-SFX/metal_sheet_01.ogg', msheet3='100-CC0-wood-metal-SFX/metal_sheet_03.ogg',
                 msheet5='100-CC0-wood-metal-SFX/metal_sheet_05.ogg', mspring='100-CC0-wood-metal-SFX/metal_spring_01.ogg',
                 mslam='100-CC0-wood-metal-SFX/metal_slam_01.ogg', wsqueak1='100-CC0-wood-metal-SFX/wood_squeak_01.ogg',
                 wsqueak2='100-CC0-wood-metal-SFX/wood_squeak_02.ogg', wcrack='100-CC0-wood-metal-SFX/wood_cracking_01.ogg',
                 wslam='100-CC0-wood-metal-SFX/wood_slam_01.ogg', hit1='75-cc0-breaking-falling-hit-sfx/bfh1_hit_01.ogg',
                 mhit2='75-cc0-breaking-falling-hit-sfx/bfh1_metal_hit_02.ogg', rockfall='75-cc0-breaking-falling-hit-sfx/bfh1_rock_falling_02.ogg',
                 glassbrk='75-cc0-breaking-falling-hit-sfx/bfh1_glass_breaking_01.ogg', glasshit='75-cc0-breaking-falling-hit-sfx/bfh1_glass_hit_01.ogg').items():
    _lav(k, p, RD)

_oga('dog_haeldb', 11, 'dog-barking-mono/dog_barking.wav', 'HaelDB', 'Dog barking mono')
_oga('dog_raw', 11, 'dog-sounds/dog/Dog/Raw/Dog Bark.wav', 'pauliuw', 'Dog sounds')
_oga('traffic', 11, 'high-traffic-road-sounds/gatve Varniu_2.ogg', 'IgnasD', 'High traffic road sounds')
_oga('explo_far', 11, 'explosion-somewhere-far/explosion_somewhere_far.mp3', 'pauliuw', 'Explosion somewhere far')
_oga('engine2', 11, 'engine-sounds2/engine_sound.mp3', 'pauliuw', 'Engine sounds(2)')
_oga('castiron9', 11, '33-metal-clang-sounds-cast-iron-pans/cast_iron_clangs/cast iron clangs - Marker #9.wav', 'bart', '33 metal clang sounds from cast iron pans')
_oga('castiron22', 11, '33-metal-clang-sounds-cast-iron-pans/cast_iron_clangs/cast iron clangs - Marker #22.wav', 'bart', '33 metal clang sounds from cast iron pans')
_oga('airvent', 9, 'airvent-loop/airvent-large-loop.wav', 'Longor', 'Airvent Loop')
_oga('treecreak', 9, 'tree-creaking/tree_creak.flac', 'AntumDeluge', 'Tree Creaking')
_oga('spark', 9, 'electricity-sound-effects-0/spark.wav', 'BMacZero', 'Electricity Sound Effects')
_oga('spark2', 9, 'electricity-sound-effects-0/continuousspark.wav', 'BMacZero', 'Electricity Sound Effects')
_oga('buzz', 9, 'electric-buzz/buzz_0.ogg', 'themightyglider', 'Electric Buzz')
_oga('storm', 8, 'storm-arwen-2022/storm_arwen_2022.flac', 'Tsorthan Grove', 'Storm Arwen 2022')
_oga('floorcreak', 8, 'various-sound-effects/sounds_8/floor_creak3.wav', 'laleksic', 'Various Sound Effects')
_oga('steamboat', 8, 'steamboat-engine-sound/steamboat_engine.wav', 'Spring Spring', 'Steamboat Engine Sound')
_oga('mclicks1', 12, '7-mechanical-clicks-and-buzzes/mechanical/mechanical/mechanical_clicks-01.flac', 'qubodup', '7 mechanical clicks and buzzes')
_oga('mclicks3', 12, '7-mechanical-clicks-and-buzzes/mechanical/mechanical/mechanical_clicks-03.flac', 'qubodup', '7 mechanical clicks and buzzes')
_oga('blower', 2, 'general-household-sound-effects/industrialblower01.wav', 'bretbernhoft', 'General Household Sound Effects')
_oga('stovefan', 2, 'general-household-sound-effects/kitchenstovefan01.wav', 'bretbernhoft', 'General Household Sound Effects')
_oga('compfans', 2, 'general-household-sound-effects/computerfans01.wav', 'bretbernhoft', 'General Household Sound Effects')
_oga('drops', 10, 'water-drops/water drops.mp3', 'CeoxBlackj', 'Water Drops')
_oga('doorhinge', 3, 'creaky-door-hinge-spooky/creaky_door_hinge.wav', 'w.forster', 'Creaky Door Hinge Spooky')
_oga('scrape3', 10, 'scrapes/scrapes/scrape-3.wav', 'AntumDeluge', 'Scrapes')
_oga('scrape6', 10, 'scrapes/scrapes/scrape-6.wav', 'AntumDeluge', 'Scrapes')

_rev('ir_tunnel', 'PurnodesRailroadTunnel.wav', 'Public Domain (CC0-style PD mark, per attribution file)', 'railroad tunnel purnodes tunnel')
_rev('ir_basement', 'Basement.wav', 'Public Domain (per attribution file)', 'basement')
_rev('ir_bedroom', 'EmptyApartmentBedroom.wav', 'Public Domain (per attribution file)', 'empty apartment bedroom')
_rev('ir_church', 'SaintLawrenceChurchMolenbeekWersbeekBelgium.wav', 'Public Domain (per attribution file)', 'saint lawrence church molenbeek wersbeek belgium')
_rev('ir_hall', 'SpokaneWomansClub.wav', 'CC BY (OpenAIR "Attribution Creative Commons license")', 'spokane womans club')
for k, fn in dict(rub1='bassdrum_rub1_v1.wav', rub2='bassdrum_rub2_v1.wav', rub3='bassdrum_rub3_v1.wav', rub4='bassdrum_rub4_v1.wav',
                  gong_mf='gongscrape_mf.wav', gong_pp='gongscrape_pp.wav', bow1='susCymb1-bow-1.wav', bow2='susCymb1-bow-2.wav',
                  bow3='susCymb1-bow-3.wav', bow4='susCymb1-bow-4.wav', brake1='BrakeDrum1_Hammer_v1_Sum.wav', brake2='BrakeDrum1_Hammer_v2_Sum.wav',
                  brake3='BrakeDrum1_Hammer_v3_Sum.wav', bd7='BDrumNewhit_v7_rr1_Sum.wav', bd5='BDrumNewhit_v5_rr1_Sum.wav', anvil='Anvil_Hit1_v1_Sum.wav').items():
    _vsco(k, fn)
SRC['wind_metal'] = dict(local='amb_Free-SFX/557188__julien-matthey__jm_natural-elements_wind-01-tornado-inside-a-metalic-squeaking-building.opus',
                         repo='EternityForest/Free-SFX', commit='73c6ab9fb2b6afb2b4c02f89c3c5a31e6a399c8f',
                         path='Freesound/Nature/557188__julien-matthey__jm_natural-elements_wind-01-tornado-inside-a-metalic-squeaking-building.opus',
                         author='Julien Matthey (Freesound #557188)', license='CC0 1.0')
SRC['wind_felix'] = dict(local='amb_omarchy-ambient/sounds/wind.ogg', repo='funcoder/omarchy-ambient', commit='2686c861bff26bc7da55dd8e4e858f6d66d39a41',
                         path='sounds/wind.ogg', author='felix.blume (Freesound #711106, loop edit by omarchy-ambient)', license='CC0 1.0')
SRC['spacehum'] = dict(local='amb_rediom-ambient/space_hum.ogg', repo='72F-Studio/rediom-ambient', commit='b340b3151788ee8304dbfecfaeed59f9f2660086',
                       path='space_hum.ogg', author='AlaskaRobotics ("ambient spacecraft hum", Freesound #221570)', license='CC0 1.0')
SRC['library'] = dict(local='amb_rediom-ambient/library.ogg', repo='72F-Studio/rediom-ambient', commit='b340b3151788ee8304dbfecfaeed59f9f2660086',
                      path='library.ogg', author='Littleboot ("Room white noise - Room Ambience", Freesound #147300)', license='CC0 1.0')

USED = {}   # asset -> set(src keys)
CUR = [None]

# ----------------------------------------------------------------------------------------
# basic DSP
# ----------------------------------------------------------------------------------------
_cache = {}
def load(key, ss=None, t=None):
    """decode a registered source to float64 stereo (n,2) at 48 kHz"""
    if CUR[0]: USED.setdefault(CUR[0], set()).add(key)
    ck = (key, ss, t)
    if ck in _cache: return _cache[ck].copy()
    p = os.path.join(DL, SRC[key]['local'])
    cmd = ['ffmpeg', '-v', 'error']
    if ss is not None: cmd += ['-ss', str(ss)]
    if t is not None: cmd += ['-t', str(t)]
    cmd += ['-i', p, '-f', 'f32le', '-ac', '2', '-ar', str(SR), '-']
    raw = subprocess.run(cmd, capture_output=True, check=True).stdout
    x = np.frombuffer(raw, dtype=np.float32).reshape(-1, 2).astype(np.float64)
    x -= x.mean(0)
    _cache[ck] = x
    return x.copy()

def mono(x): return x.mean(1) if x.ndim == 2 else x
def st(x): return np.stack([x, x], 1) if x.ndim == 1 else x
def sec(n): return int(round(n * SR))
def db(v): return 10 ** (v / 20)

def _sos(kind, f, o=2):
    if kind == 'bp': return signal.butter(o, [f[0] / (SR / 2), f[1] / (SR / 2)], 'bandpass', output='sos')
    return signal.butter(o, f / (SR / 2), kind, output='sos')
def filt(x, sos, circ=False):
    if circ:
        pad = min(len(x) - 1, sec(3))
        y = signal.sosfilt(sos, np.concatenate([x[-pad:], x], 0), axis=0)
        return y[pad:]
    return signal.sosfilt(sos, x, axis=0)
def hp(x, f, o=2, circ=False): return filt(x, _sos('highpass', f, o), circ)
def lp(x, f, o=2, circ=False): return filt(x, _sos('lowpass', f, o), circ)
def bp(x, lo, hi, o=2, circ=False): return filt(x, _sos('bp', (lo, hi), o), circ)

def biquad(kind, f, gain_db=0.0, q=0.707):
    A = 10 ** (gain_db / 40); w = 2 * np.pi * f / SR; al = np.sin(w) / (2 * q); c = np.cos(w)
    if kind == 'peak':
        b = [1 + al * A, -2 * c, 1 - al * A]; a = [1 + al / A, -2 * c, 1 - al / A]
    elif kind == 'lowshelf':
        sq = 2 * np.sqrt(A) * al
        b = [A * ((A + 1) - (A - 1) * c + sq), 2 * A * ((A - 1) - (A + 1) * c), A * ((A + 1) - (A - 1) * c - sq)]
        a = [(A + 1) + (A - 1) * c + sq, -2 * ((A - 1) + (A + 1) * c), (A + 1) + (A - 1) * c - sq]
    elif kind == 'highshelf':
        sq = 2 * np.sqrt(A) * al
        b = [A * ((A + 1) + (A - 1) * c + sq), -2 * A * ((A - 1) + (A + 1) * c), A * ((A + 1) + (A - 1) * c - sq)]
        a = [(A + 1) - (A - 1) * c + sq, 2 * ((A - 1) - (A + 1) * c), (A + 1) - (A - 1) * c - sq]
    b = np.array(b) / a[0]; a = np.array(a) / a[0]
    return signal.tf2sos(b, a)
def eq(x, kind, f, g, q=0.707, circ=False): return filt(x, biquad(kind, f, g, q), circ)

def speed(x, r):
    """play at rate r (r<1: slower and lower), like varispeed tape"""
    fr = Fraction(1 / r).limit_denominator(400)
    return signal.resample_poly(x, fr.numerator, fr.denominator, axis=0)

def fades(x, fi=0.005, fo=0.05):
    x = x.copy(); n = len(x)
    a = min(sec(fi), n // 2); b = min(sec(fo), n // 2)
    if a > 0:
        w = np.sin(np.linspace(0, np.pi / 2, a)) ** 2
        x[:a] *= w[:, None] if x.ndim == 2 else w
    if b > 0:
        w = np.cos(np.linspace(0, np.pi / 2, b)) ** 2
        x[-b:] *= w[:, None] if x.ndim == 2 else w
    return x

def trim(x, thr_db=-50, pre=0.01, post=0.3):
    m = np.abs(mono(x)); pk = m.max() + 1e-12
    env = signal.lfilter([1], [1, -0.999], m) * 0.001
    idx = np.where(m > pk * db(thr_db))[0]
    if len(idx) == 0: return x
    a = max(0, idx[0] - sec(pre)); b = min(len(x), idx[-1] + sec(post))
    return x[a:b]

def declick(x, thr=6.0):
    """replace isolated sample spikes (clicks/clipping crackle) by interpolation"""
    x = x.copy()
    xs = x if x.ndim == 2 else x[:, None]
    for ch in range(xs.shape[1]):
        v = xs[:, ch]
        d = np.abs(np.diff(v, 2)); med = np.median(d) + 1e-9
        bad = np.where(d > thr * 20 * med)[0] + 1
        for i in bad:
            if 2 <= i < len(v) - 3: v[i] = 0.5 * (v[i - 2] + v[i + 2])
    return x

def addm(y, x, i):
    n = min(len(x), len(y) - i)
    if n > 0: y[i:i + n] += x[:n]
    return y

def norm_peak(x, p=-1.0):
    return x * db(p) / (np.abs(x).max() + 1e-12)

def pan(x, p, width_itd=0.00045):
    """mono -> stereo, equal power + small ITD for headphone externalisation"""
    x = mono(x)
    th = (p + 1) * np.pi / 4
    gl, gr = np.cos(th), np.sin(th)
    d = int(round(abs(p) * width_itd * SR))
    l = x * gl; r = x * gr
    if d > 0:
        if p > 0: l = np.concatenate([np.zeros(d), l])[:len(x)]
        else: r = np.concatenate([np.zeros(d), r])[:len(x)]
    return np.stack([l, r], 1)

# ----------------------------------------------------------------------------------------
# reverb
# ----------------------------------------------------------------------------------------
def synth_ir(rt, dur=None, pre=0.012, seed=1, hf=7000, lf_rt=None, hf_rt=None, er=(), width=1.0, flutter=None, density=1.0):
    """stereo IR: band-split exponential noise (frequency dependent RT60) + early reflections.
    flutter=(period_s, gain): periodic reflections (parallel walls, stairwells)."""
    rng = np.random.default_rng(seed)
    dur = dur or rt * 1.3
    n = sec(dur); t = np.arange(n) / SR
    lf_rt = lf_rt or rt * 1.15; hf_rt = hf_rt or rt * 0.45
    bands = [((20, 200), lf_rt), ((200, 1000), rt), ((1000, 4000), rt * 0.8), ((4000, 16000), hf_rt)]
    ir = np.zeros((n, 2))
    for ch in range(2):
        nz = rng.standard_normal(n)
        if density < 1.0:  # sparse (grainy) early tail for outdoors
            nz *= (rng.random(n) < density) / np.sqrt(density)
        acc = np.zeros(n)
        for (lo, hi), r in bands:
            b = signal.sosfilt(_sos('bp', (lo, min(hi, SR / 2 - 100)), 2), nz)
            acc += b * 10 ** (-3 * t / r)
        ir[:, ch] = acc
    # correlation control
    m = ir.mean(1, keepdims=True); s = ir - m
    ir = m + s * width
    ir = lp(ir, hf, 1)
    for (te, g, p) in er:
        i = sec(te)
        if i < n:
            ir[i, 0] += g * np.cos((p + 1) * np.pi / 4) * 3; ir[i, 1] += g * np.sin((p + 1) * np.pi / 4) * 3
    if flutter:
        per, g = flutter; k = 1
        while k * per < dur:
            i = sec(k * per + rng.uniform(-0.002, 0.002))
            if i < n:
                ir[i] += 2.0 * g ** k * np.array([1, 0.85]) * 10 ** (-3 * k * per / rt)
            k += 1
    att = sec(0.004); ir[:att] *= np.linspace(0, 1, att)[:, None]
    ir = np.concatenate([np.zeros((sec(pre), 2)), ir])
    return ir / np.sqrt((ir ** 2).sum() / 2)

def rec_ir(key):
    x = load(key)
    m = np.abs(x).max(1); i0 = max(0, np.argmax(m > m.max() * 0.05) - sec(0.002))
    x = x[i0:]
    x = hp(x, 30)
    # fade the last 5% to kill noise floor truncation
    n = len(x); f = max(1, n // 20); x[-f:] *= np.linspace(1, 0, f)[:, None]
    return x / np.sqrt((x ** 2).sum() / 2)

def conv(x, ir):
    x = st(x)
    y = np.stack([signal.fftconvolve(x[:, 0], ir[:, 0]), signal.fftconvolve(x[:, 1], ir[:, 1])], 1)
    return y

def verb(x, ir, wet=0.5, dry=1.0):
    x = st(x); y = conv(x, ir)
    out = y * wet; out[:len(x)] += x * dry
    return out

def wrap(y, L):
    """fold a signal longer than L samples circularly into length L"""
    out = np.zeros((L,) + y.shape[1:])
    for s in range(0, len(y), L):
        seg = y[s:s + L]; out[:len(seg)] += seg
    return out

def conv_circ(x, ir, wet=1.0, dry=0.0):
    L = len(x); y = conv(x, ir) * wet
    y = wrap(y, L); y += st(x) * dry
    return y

def place(buf, ev, t):
    """add event ev (n,2) into circular buffer buf at time t seconds (wraps)"""
    L = len(buf); ev = st(ev); p = sec(t) % L; i = 0
    while i < len(ev):
        n = min(L - p, len(ev) - i)
        buf[p:p + n] += ev[i:i + n]
        i += n; p = 0

# ----------------------------------------------------------------------------------------
# textures / loops
# ----------------------------------------------------------------------------------------
def texture(src, L, grain=6.0, seed=0, rate_jit=0.0, src_lo=0.0, src_hi=None):
    """circular granular re-weave of a recording into a periodic loop of L samples.
    sine windows at 50% overlap: equal power for incoherent material; random source positions so
    the loop does not repeat the recording's own short cycle."""
    rng = np.random.default_rng(seed)
    src = st(src)
    N = max(2, int(round(L / (grain * SR / 2))))
    hop = L / N; gl = int(2 * hop)
    w = np.sin(np.pi * (np.arange(gl) + 0.5) / gl)
    out = np.zeros((L, 2))
    hi = len(src) if src_hi is None else sec(src_hi)
    lo = sec(src_lo)
    for k in range(N):
        r = 1.0 + rng.uniform(-rate_jit, rate_jit) if rate_jit else 1.0
        need = int(gl * r) + 4
        s = rng.integers(lo, max(lo + 1, hi - need))
        ch = src[s:s + need]
        if r != 1.0: ch = speed(ch, r)
        ch = ch[:gl]
        if len(ch) < gl: ch = np.pad(ch, ((0, gl - len(ch)), (0, 0)))
        if rng.random() < 0.5 and src.shape[1] == 2: ch = ch[:, ::-1]
        place(out, ch * w[:, None], int(round(k * hop)) / SR)
    return out

def loop_x(seg, L, X):
    """equal-power crossfade of the X samples after L into the head -> periodic L"""
    seg = st(seg); assert len(seg) >= L + X
    out = seg[:L].copy()
    fi = np.sin(np.linspace(0, np.pi / 2, X))[:, None]; fo = np.cos(np.linspace(0, np.pi / 2, X))[:, None]
    out[:X] = seg[:X] * fi + seg[L:L + X] * fo
    return out

def pmod(L, depth_db, cycles=(1, 2, 3), seed=0):
    """periodic slow gain curve (dB swing depth_db peak) with integer cycles per loop"""
    rng = np.random.default_rng(seed); t = np.arange(L) / L
    g = np.zeros(L)
    for c in cycles: g += rng.uniform(0.5, 1.0) / c ** 0.5 * np.sin(2 * np.pi * c * t + rng.uniform(0, 2 * np.pi))
    g = g / (np.abs(g).max() + 1e-9) * depth_db
    return db(g)

def hum(L, f0=50.0, partials=((2, 1.0), (4, 0.35), (6, 0.18), (1, 0.12), (3, 0.08)), drift=0.002, seed=0, periodic=True):
    """quiet mains glue: 50 Hz grid -> 100 Hz magnetostriction and harmonics. periodic in L."""
    rng = np.random.default_rng(seed); t = np.arange(L) / SR; T = L / SR
    y = np.zeros(L)
    for k, a in partials:
        f = f0 * k
        if periodic: f = round(f * T) / T
        ph = rng.uniform(0, 2 * np.pi)
        am = 1 + 0.15 * np.sin(2 * np.pi * rng.integers(1, 4) * t / T + rng.uniform(0, 6.28))
        y += a * am * np.sin(2 * np.pi * f * t + ph)
    return y

# ----------------------------------------------------------------------------------------
# loudness (BS.1770-4) and true peak
# ----------------------------------------------------------------------------------------
_K1 = signal.tf2sos([1.53512485958697, -2.69169618940638, 1.19839281085285], [1, -1.69065929318241, 0.73248077421585])
_K2 = signal.tf2sos([1, -2, 1], [1, -1.99004745483398, 0.99007225036621])
def kweight(x):
    x = x[:, None] if x.ndim == 1 else x   # mono counts as ONE channel (as ffmpeg ebur128 does)
    return signal.sosfilt(_K2, signal.sosfilt(_K1, x, axis=0), axis=0)
def lufs_i(x, circ=False):
    if circ: x = np.concatenate([x, x[:sec(1)]])
    y = kweight(x); bl = sec(0.4); hop = sec(0.1)
    if len(y) < bl: y = np.pad(y, ((0, bl - len(y)), (0, 0)))
    ms = np.array([np.mean(y[i:i + bl] ** 2, 0).sum() for i in range(0, len(y) - bl + 1, hop)])
    l = -0.691 + 10 * np.log10(ms + 1e-20)
    g = ms[l > -70]
    if len(g) == 0: return -99
    rel = -0.691 + 10 * np.log10(g.mean()) - 10
    g2 = ms[(l > -70) & (l > rel)]
    return -0.691 + 10 * np.log10(g2.mean())
def lufs_s_max(x):
    y = kweight(x); bl = sec(3.0); hop = sec(0.1)
    if len(y) < bl: y = np.pad(y, ((0, bl - len(y)), (0, 0)))
    ms = [np.mean(y[i:i + bl] ** 2, 0).sum() for i in range(0, len(y) - bl + 1, hop)]
    return -0.691 + 10 * np.log10(max(ms) + 1e-20)
def true_peak(x):
    return 20 * np.log10(np.abs(signal.resample_poly(st(x), 4, 1, axis=0)).max() + 1e-12)

# ----------------------------------------------------------------------------------------
# output
# ----------------------------------------------------------------------------------------
REPORT = {}
def finish(name, x, kind, target, desc, loop=False, ch=None, tp_max=-1.0, use='', timers=''):
    """kind: 'I' integrated target, 'S' short-term max target"""
    x = np.asarray(x, dtype=np.float64)
    if ch == 1: x = mono(x)
    elif ch == 2: x = st(x)
    lv = lufs_i(x, circ=loop) if kind == 'I' else lufs_s_max(x)
    x = x * db(target - lv)
    tp = true_peak(x)
    if loop:  # also check across the seam
        tp = max(tp, true_peak(np.concatenate([st(x)[-sec(0.1):], st(x)[:sec(0.1)]])))
    if tp > tp_max:
        x *= db(tp_max - tp - 0.1)
    if not loop: x = fades(x, 0.002, 0.03)
    wav = os.path.join(WAVD, name + '.wav')
    sf.write(wav, x.astype(np.float32), SR, subtype='FLOAT')
    ogg = os.path.join(OUT, name + '.ogg')
    subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', wav, '-c:a', 'libvorbis', '-q:a', '6', '-ar', str(SR), ogg], check=True)
    REPORT[name] = dict(desc=desc, loop=loop, kind=kind, target=target, use=use, timers=timers,
                        ch=1 if x.ndim == 1 else 2, dur=len(x) / SR, sources=sorted(USED.get(name, set())))
    print(f'  wrote {name}: {len(x)/SR:.1f}s ch={1 if x.ndim==1 else 2}', flush=True)
    return x

ASSETS = {}
def asset(fn):
    ASSETS[fn.__name__] = fn
    return fn

# ========================================================================================
# shared building blocks
# ========================================================================================
_ir = {}
def IR(name):
    if name.startswith('rec:') and CUR[0]: USED.setdefault(CUR[0], set()).add(name[4:])
    if name in _ir: return _ir[name]
    if name.startswith('rec:'): v = rec_ir(name[4:])
    elif name == 'corridor':   # long terrazzo corridor: flutter between walls + long tail
        v = synth_ir(2.6, seed=11, hf=6500, er=[(0.011, 0.5, -0.6), (0.019, 0.45, 0.6), (0.043, 0.3, -0.2), (0.071, 0.25, 0.3)], flutter=(0.0185, 0.55))
    elif name == 'hall':       # empty assembly hall, ~4.5 s
        v = synth_ir(4.6, seed=12, hf=5500, er=[(0.023, 0.35, -0.5), (0.037, 0.3, 0.6), (0.061, 0.3, 0.1), (0.094, 0.2, -0.3)], width=1.0)
    elif name == 'concrete_huge':  # LN-style building body for groans: 6 s, dark
        v = synth_ir(6.0, dur=7.5, seed=13, hf=3500, lf_rt=7.0, hf_rt=1.8, er=[(0.045, 0.3, -0.4), (0.083, 0.25, 0.5), (0.13, 0.2, 0.0)])
    elif name == 'stairwell':  # tall concrete stairwell, flutter of landings
        v = synth_ir(3.6, seed=14, hf=6000, er=[(0.008, 0.5, 0.2), (0.026, 0.35, -0.4)], flutter=(0.0115, 0.6), width=0.8)
    elif name == 'basement':
        v = synth_ir(1.4, seed=15, hf=5000, er=[(0.006, 0.4, -0.3), (0.013, 0.35, 0.4), (0.021, 0.25, 0.0)])
    elif name == 'smallroom':
        v = synth_ir(0.45, seed=16, hf=7000, er=[(0.004, 0.4, -0.3), (0.007, 0.35, 0.5)])
    elif name == 'outdoor':    # panel-block street: slap echoes 90-260 ms + sparse diffuse tail
        v = synth_ir(1.6, dur=2.6, seed=17, hf=4500, density=0.25,
                     er=[(0.093, 0.35, -0.7), (0.141, 0.3, 0.6), (0.197, 0.22, -0.2), (0.262, 0.18, 0.8), (0.37, 0.1, -0.5)])
    elif name == 'duct':       # sheet-metal duct: short, ringing, strongly coloured
        v = synth_ir(0.9, seed=18, hf=5000, flutter=(0.0042, 0.75), er=[(0.0021, 0.6, 0.0)], width=0.6)
        v = eq(v, 'peak', 410, 6, 6); v = eq(v, 'peak', 820, 4, 6); v = eq(v, 'peak', 1270, 3, 5)
        v /= np.sqrt((v ** 2).sum() / 2)
    else: raise KeyError(name)
    _ir[name] = v
    return v

def roomtone(L, seed=0, rate=5/6):
    """quiet interior air from two real room tones; 60 Hz grid -> 50 Hz by varispeed"""
    a = texture(speed(load('roomtone1'), rate), L, grain=8, seed=seed)
    b = texture(speed(load('library'), rate), L, grain=8, seed=seed + 1)
    a = hp(a, 28, 2, circ=True); b = hp(b, 35, 2, circ=True)
    return a * 0.8 + b * db(-3)

def drop_bank():
    """isolated real water drops cut from the 7 min 'Water Drops' recording"""
    if CUR[0]: USED.setdefault(CUR[0], set()).add('drops')
    if 'drops' in _cache: return _cache['drops']
    x = mono(load('drops')); x = hp(x, 120, 2)
    env = np.abs(bp(x, 800, 9000, 2))
    env = signal.lfilter([1], [1, -0.995], env) * 0.005
    fl = signal.medfilt(env[::480], 41).repeat(480)[:len(env)]
    cand = []
    i = sec(0.5)
    while i < len(x) - sec(1.2):
        if env[i] > 6 * fl[i] and env[i] > 2e-4:
            seg = x[i - sec(0.01): i + sec(0.9)]
            # require it to be isolated: quiet 0.25 s before and decaying after
            pre = np.sqrt(np.mean(x[i - sec(0.3): i - sec(0.02)] ** 2)); peak = np.abs(seg).max()
            tail = np.sqrt(np.mean(seg[-sec(0.2):] ** 2))
            if peak > 8 * pre and peak > 12 * tail:
                cand.append((peak / pre, i, seg))
            i += sec(0.6)
        else: i += 240
    cand.sort(key=lambda c: -c[0])
    bank = [fades(c[2], 0.002, 0.25) for c in cand[:40]]
    _cache['drops'] = bank
    return bank

def ev_distant(x, dist=1.0, lp_hz=4000, ir='concrete_huge', wet=0.8, p=0.0, hp_hz=40):
    """push a mono event into the distance inside the building"""
    x = mono(x); x = hp(x, hp_hz, 2); x = lp(x, lp_hz, 2)
    y = verb(pan(x, p), IR(ir), wet=wet, dry=max(0.05, 1 - dist))
    return y

# ----------------------------------------------------------------------------------------
# event generators (used by beds and one-shots)
# ----------------------------------------------------------------------------------------
def groan_core(variant, seed=0):
    """deep structural groan from real friction recordings slowed 3-5x (Little Nightmares style)"""
    rng = np.random.default_rng(seed)
    if variant == 0:    # bass-drum skin rub -> enormous wooden/concrete groan
        a = mono(load('rub2')); a = speed(a, 0.42); a = lp(hp(a, 30), 2500)
        b = mono(load('creak1')); b = speed(b, 0.27); b = lp(hp(b, 60), 1500) * 0.5
        y = np.zeros(max(len(a), len(b) + sec(0.8))); y[:len(a)] += a; y[sec(0.8):sec(0.8) + len(b)] += b
    elif variant == 1:  # gong scrape -> metal hull groan
        a = mono(load('gong_pp')); a = speed(a, 0.33); a = lp(hp(a, 35), 2200)
        b = mono(load('rub4')); b = speed(b, 0.5); b = lp(hp(b, 30), 1800) * 0.6
        c = mono(load('mscratch1')); c = speed(c, 0.3); c = lp(hp(c, 80), 1400) * 0.45   # tonal metal moan on top
        y = np.zeros(max(len(a), len(b), len(c) + sec(1.2))); y[:len(a)] += a; y[:len(b)] += b; y[sec(1.2):sec(1.2) + len(c)] += c
    elif variant == 2:  # wooden creak slowed -> beam under load
        a = mono(load('creak2')); a = speed(a, 0.3); a = lp(hp(a, 40), 1800)
        b = mono(load('mscratch2')); b = speed(b, 0.35); b = lp(hp(b, 60), 1500) * 0.35
        y = np.zeros(max(len(a), len(b) + sec(1.5))); y[:len(a)] += a; y[sec(1.5):sec(1.5) + len(b)] += b
    else:               # cymbal bow slowed -> ringing steel frame
        a = mono(load('bow2')); a = speed(a, 0.25); a = lp(hp(a, 40), 1600)
        b = mono(load('rub1')); b = speed(b, 0.38); b = lp(hp(b, 30), 1500) * 0.7
        y = np.zeros(max(len(a), len(b))); y[:len(a)] += a * 0.7; y[:len(b)] += b
    y = trim(y, -45, 0.0, 0.5)
    y = fades(y, 0.25, 1.0)
    return y / (np.abs(y).max() + 1e-9)

def creak_core(variant):
    """metal creaks from real hinges / metal friction, moderately slowed"""
    if variant == 0:
        a = mono(load('hinge1')); a = speed(a, 0.6); a = hp(a, 120)
    elif variant == 1:
        a = mono(load('mscratch1')); a = speed(a, 0.55); a = hp(a, 90)
    elif variant == 2:
        a = mono(load('doorhinge')); a = speed(a, 0.7); a = hp(a, 100)
    else:
        a = mono(load('hinge2')); a = speed(a, 0.5); a = hp(a, 110)
    a = trim(a, -40, 0.0, 0.3); a = fades(a, 0.05, 0.4)
    return a / (np.abs(a).max() + 1e-9)

def knock_core(seed=0, n=None):
    """thermal pipe knocks: brake-drum / cast-iron hits through a pipe resonance"""
    rng = np.random.default_rng(seed)
    hits = ['brake1', 'brake2', 'brake3', 'castiron9', 'castiron22']
    n = n or rng.integers(2, 5)
    t = 0.0; ev = []
    for k in range(n):
        h = mono(load(hits[rng.integers(len(hits))])); h = trim(h, -50, 0.002, 0.8)
        h = speed(h, rng.uniform(0.45, 0.7)); h = lp(hp(h, 70), rng.uniform(1600, 2600))
        h = eq(h, 'peak', rng.uniform(180, 320), 6, 4)  # hollow pipe body
        ev.append((t, h * rng.uniform(0.5, 1.0)))
        t += rng.choice([rng.uniform(0.18, 0.35), rng.uniform(0.6, 1.4)])
    y = np.zeros(sec(t + 2.0))
    for tt, h in ev:
        i = sec(tt); y[i:i + len(h)] += h[:len(y) - i]
    y = fades(trim(y, -50, 0, 0.5), 0.001, 0.2)
    return y / (np.abs(y).max() + 1e-9)

def thud_core(variant):
    """something heavy moving / falling far away"""
    if variant == 0:
        a = mono(load('bd7')); a = speed(a, 0.6)
        b = mono(load('wooddrop')); b = speed(b, 0.8)
        y = np.zeros(max(len(a), len(b))); y[:len(a)] += a; y[:len(b)] += b * 0.8
        d = mono(load('rockfall')); d = lp(d, 2000) * 0.15; y = np.concatenate([y, np.zeros(sec(1))]); y[sec(0.2):sec(0.2) + len(d)] += d
    elif variant == 1:
        a = mono(load('explo_far')); a = hp(a, 25)
        b = mono(load('hatch_close')); b = speed(b, 0.7)
        y = np.zeros(max(len(a), len(b))); y[:len(a)] += a * 0.8; y[:len(b)] += b
    else:  # dragged then dropped: heavy object shifted across the floor above
        a = mono(load('wooddrag')); a = speed(a, 0.6)
        b = mono(load('bd5')); b = speed(b, 0.55)
        c = mono(load('mdrop3')); c = speed(c, 0.6)
        y = np.zeros(len(a) + sec(2.5)); y[:len(a)] += a * 0.7
        i = len(a) - sec(0.2); y[i:i + len(b)] += b[:len(y) - i]; y[i:i + len(c)] += c[:len(y) - i] * 0.3
    y = lp(hp(y, 28), 900)
    y = trim(y, -50, 0, 0.5)
    return y / (np.abs(y).max() + 1e-9)

def drip_event(rng, small=False):
    bank = drop_bank()
    d = bank[rng.integers(len(bank))]
    d = speed(d, rng.uniform(0.85, 1.12))
    if small: d = lp(d, 5000)
    return d

def dog_far(core, dist=1.0, p=0.0, seed=0):
    """real dog -> far across panel blocks: air absorption, facade slaps, diffuse night tail"""
    x = mono(core); x = hp(x, 260, 2)
    x = lp(x, 3200 - 1400 * dist, 2); x = lp(x, 5000, 1)
    x = eq(x, 'peak', 900, 3, 1.2)
    y = verb(x, IR('outdoor'), wet=0.9 + 0.5 * dist, dry=db(-6 - 8 * dist))
    return mono(y)

# ========================================================================================
# BEDS
# ========================================================================================
def bed_events(L, evs):
    buf = np.zeros((L, 2))
    for t, e in evs: place(buf, e, t)
    return buf

@asset
def nb_amb_room_silence():
    CUR[0] = 'nb_amb_room_silence'; L = sec(96); rng = np.random.default_rng(101)
    air = roomtone(L, 1) * pmod(L, 1.5, (1, 2), 1)[:, None]
    air = eq(air, 'highshelf', 3000, -6, circ=True)
    evs = []
    # a handful of almost subliminal building ticks / settling creaks, long gaps
    for t, k in [(17.3, 'floorcreak'), (51.0, 'tick'), (78.6, 'creak')]:
        if k == 'floorcreak': e = mono(load('floorcreak')); e = lp(e, 2500)
        elif k == 'tick': e = mono(load('msheet5')); e = speed(e, 0.6); e = lp(e, 1800) * 0.25
        else: e = creak_core(3) * 0.25; e = lp(e, 1500)
        evs.append((t, verb(pan(e, rng.uniform(-0.8, 0.8)), IR('rec:ir_bedroom'), wet=0.6, dry=0.4) * db(-12)))
    ev = bed_events(L, evs)
    finish('nb_amb_room_silence', air + ev, 'I', -50, 'Quiet interior near-silence: two real room tones (60 Hz grid varispeeded to 50 Hz), 3 almost subliminal settling ticks/creaks',
           loop=True, use='Offices, small rooms, "silence before the scare". Layer nb_amb_distant_machinery at -10 dB.', timers='-')

@asset
def nb_amb_lab_basement():
    CUR[0] = 'nb_amb_lab_basement'; L = sec(110); rng = np.random.default_rng(202)
    air = roomtone(L, 3) * db(-4)
    drone = texture(speed(load('spacehum'), 0.84), L, grain=6, seed=4)          # real low hum, deeper
    drone = lp(hp(drone, 30, 2, circ=True), 600, 2, circ=True) * pmod(L, 3, (1, 2, 3), 5)[:, None] * db(-8)
    mach = texture(speed(load('machgen2'), 0.8), L, grain=7, seed=6)
    mach = lp(hp(mach, 30, circ=True), 350, 2, circ=True) * pmod(L, 4, (1, 3), 7)[:, None] * db(-14)
    glue = st(hum(L, seed=8)) * db(-58)
    # drips: irregular, two leaks at different places (one close-ish, one far)
    evs = []; t = 2.0
    while t < 108:
        e = drip_event(rng); evs.append((t, verb(pan(e, -0.55 + rng.uniform(-0.05, 0.05)), IR('rec:ir_tunnel'), wet=0.7, dry=0.5) * db(-14)))
        t += rng.choice([rng.uniform(1.6, 2.4), rng.uniform(4, 9)])
    t = 7.0
    while t < 105:
        e = drip_event(rng, small=True); evs.append((t, verb(pan(e, 0.7), IR('basement'), wet=1.0, dry=0.15) * db(-22)))
        t += rng.uniform(5, 14)
    # sparse building events
    evs.append((31.0, ev_distant(knock_core(21), 0.8, 1800, 'basement', 0.9, -0.3) * db(-14)))
    evs.append((63.5, ev_distant(groan_core(0, 1), 0.85, 1200, 'concrete_huge', 1.0, 0.4) * db(-12)))
    evs.append((92.0, ev_distant(knock_core(22, 2), 0.9, 1500, 'concrete_huge', 0.9, 0.6) * db(-18)))
    ev = bed_events(L, evs)
    finish('nb_amb_lab_basement', air + drone + mach + glue + ev, 'I', -38,
           'Basement lab: room tone + deep real hum (varispeeded) + far machinery + two real drip leaks (tunnel IR) + rare pipe knocks and one structural groan',
           loop=True, use='Ch1 basement lab. Add nb_src_drip on visible leaks, nb_amb_distant_machinery at -6 dB.', timers='groans 45-120 s, pipe knocks 30-90 s')

@asset
def nb_amb_corridor():
    CUR[0] = 'nb_amb_corridor'; L = sec(105); rng = np.random.default_rng(303)
    air = roomtone(L, 9) * db(-3)
    vent = texture(speed(load('hvac'), 0.9), L, grain=6, seed=10)
    vent = lp(hp(vent, 40, circ=True), 900, 2, circ=True)
    vent = conv_circ(vent, IR('rec:ir_tunnel'), wet=0.6, dry=0.4) * pmod(L, 3, (1, 2), 11)[:, None] * db(-17)
    buzz = texture(hp(speed(load('em1'), 5/6), 80), L, grain=4, seed=12)  # tubes far down the hall, 50 Hz family
    buzz = lp(buzz, 3000, 2, circ=True)
    buzz = conv_circ(buzz, IR('corridor'), wet=0.7, dry=0.3) * db(-24)
    evs = []
    evs.append((14.0, ev_distant(mono(load('officedoor')), 0.9, 1400, 'corridor', 1.0, -0.7) * db(-16)))
    evs.append((38.5, ev_distant(creak_core(0), 0.8, 2200, 'corridor', 0.9, 0.5) * db(-17)))
    evs.append((61.0, ev_distant(knock_core(31, 2), 0.9, 1500, 'corridor', 0.9, -0.2) * db(-18)))
    evs.append((80.0, ev_distant(groan_core(2, 2), 0.9, 1100, 'concrete_huge', 1.0, 0.3) * db(-13)))
    e = mono(load('msheet3')); e = speed(e, 0.7); evs.append((97.0, ev_distant(e, 0.9, 1800, 'corridor', 1.0, 0.8) * db(-24)))
    ev = bed_events(L, evs)
    finish('nb_amb_corridor', air + vent + buzz + ev, 'I', -39,
           'Long terrazzo corridor: room tone + far real HVAC through a recorded tunnel IR + distant tube buzz (50 Hz) + sparse far door, metal creak, pipe knock, groan in a 2.6 s corridor reverb',
           loop=True, use='Ch1 long corridors. nb_src_fluorescent_tube on fixtures; nb_amb_distant_machinery at -8 dB.', timers='metal creaks 25-90 s, door far 60-180 s')

@asset
def nb_amb_assembly_hall():
    CUR[0] = 'nb_amb_assembly_hall'; L = sec(115); rng = np.random.default_rng(404)
    air = roomtone(L, 13) * db(-4)
    air = conv_circ(air, IR('hall'), wet=0.35, dry=0.8)
    w = load('wind_felix', 30, 125)  # wind outside the tall windows: muffled, slow
    w = loop_x(w, L, sec(5)); w = lp(hp(w, 60, circ=True), 700, 2, circ=True)
    w = conv_circ(w, IR('hall'), wet=0.5, dry=0.5) * db(-20)
    evs = []
    evs.append((9.0, ev_distant(creak_core(2), 0.7, 2500, 'rec:ir_hall', 1.0, -0.6) * db(-16)))
    evs.append((33.0, verb(pan(lp(groan_core(3, 3), 1200), 0.2), IR('hall'), wet=1.0, dry=0.1) * db(-12)))
    e = mono(load('wsqueak1')); e = speed(e, 0.6)
    evs.append((58.0, verb(pan(lp(e, 2500), 0.7), IR('hall'), wet=1.0, dry=0.3) * db(-20)))
    evs.append((76.0, ev_distant(thud_core(2), 0.9, 700, 'hall', 1.0, -0.4) * db(-14)))
    e = mono(load('msheet1')); e = speed(e, 0.5)
    evs.append((101.0, verb(pan(lp(e, 1800), -0.8), IR('hall'), wet=1.0, dry=0.2) * db(-22)))
    ev = bed_events(L, evs)
    finish('nb_amb_assembly_hall', air + w + ev, 'I', -40,
           'Empty assembly hall: room tone in a 4.6 s hall reverb, muffled real wind at the tall windows, roof creaks, a far heavy shift, one big groan',
           loop=True, use='Ch1 assembly hall (no extra layer).', timers='roof creaks 30-80 s, groans 60-150 s')

@asset
def nb_amb_server_hall():
    CUR[0] = 'nb_amb_server_hall'; L = sec(100); rng = np.random.default_rng(505)
    airflow = texture(load('stovefan'), L, grain=6, seed=14)
    airflow = lp(hp(airflow, 40, circ=True), 6000, 2, circ=True) * db(-13)
    fans = texture(speed(load('compfans'), 5/6), L, grain=6, seed=15) * db(-10)
    fans = hp(fans, 50, circ=True)
    whine = texture(speed(load('machhum2'), 0.92), L, grain=5, seed=16)
    whine = bp(whine, 300, 5000, 2, circ=True) * pmod(L, 2, (1, 2), 17)[:, None] * db(-22)
    glue = st(hum(L, partials=((2, 1), (4, 0.5), (6, 0.3), (8, 0.12)), seed=18)) * db(-50)
    mix = conv_circ(airflow * pmod(L, 2.5, (1, 2), 19)[:, None] + fans + whine, IR('rec:ir_basement'), wet=0.25, dry=0.9)
    evs = []
    for k in range(9):  # relay chatter of old cabinets, sparse
        c = mono(load('mclicks1' if k % 2 else 'mclicks3')); c = trim(c, -45, 0.002, 0.2)
        s = rng.integers(0, max(1, len(c) - sec(0.25))); c = fades(c[s:s + sec(0.25)], 0.002, 0.05)
        evs.append((rng.uniform(0, 100), verb(pan(hp(c, 300), rng.uniform(-0.8, 0.8)), IR('rec:ir_basement'), wet=0.5, dry=0.6) * db(-24)))
    tw = mono(load('tower1')); tw = speed(tw, 5/6)
    evs.append((47.0, verb(pan(hp(tw, 200), -0.4), IR('rec:ir_basement'), wet=0.4) * db(-28)))
    evs.append((71.0, ev_distant(creak_core(3), 0.8, 2000, 'corridor', 1.0, 0.7) * db(-22)))
    e = mono(load('msheet3')); e = speed(e, 0.8)
    evs.append((23.0, verb(pan(lp(e, 3000), -0.6), IR('rec:ir_basement'), wet=0.6, dry=0.4) * db(-30)))
    ev = bed_events(L, evs)
    finish('nb_amb_server_hall', mix + glue + ev, 'I', -34,
           'Server hall: real fan/blower airflow + computer fans (varispeed to 50 Hz family) + machine whine, sparse relay chatter and data-line interference',
           loop=True, use='Ch1 server hall. Put 2-4 nb_src_server_rack on racks.', timers='-')

@asset
def nb_amb_cctv_post():
    CUR[0] = 'nb_amb_cctv_post'; L = sec(95); rng = np.random.default_rng(606)
    air = roomtone(L, 19) * db(-3)
    crt = texture(speed(load('crt1'), 5/6), L, grain=3, seed=20)       # monitor interference bursts
    crt = hp(crt, 150, circ=True)
    crt2 = texture(speed(load('crt2'), 5/6), L, grain=3, seed=21) * 0.7
    em = texture(speed(load('em3'), 5/6), L, grain=4, seed=22) * db(-2)
    small = conv_circ((crt + crt2) * db(-26) + em * db(-24), IR('smallroom'), wet=0.4, dry=0.9)
    small *= pmod(L, 2, (2, 3), 23)[:, None]
    fan = texture(load('compfan'), L, grain=6, seed=24); fan = hp(fan, 60, circ=True) * db(-12)
    evs = []
    for t in (21.0, 22.4, 66.0):
        c = mono(load('swon' if t != 22.4 else 'swoff'))
        evs.append((t, verb(pan(c, 0.5), IR('smallroom'), wet=0.5) * db(-30)))
    evs.append((44.0, ev_distant(creak_core(1), 0.9, 1800, 'corridor', 1.0, -0.8) * db(-24)))
    ev = bed_events(L, evs)
    finish('nb_amb_cctv_post', air + small + fan + ev, 'I', -41,
           'CCTV security post: small-room tone, real CRT monitor interference and EM hum (50 Hz), small equipment fan, a far creak outside',
           loop=True, use='Ch1 CCTV post. Optional nb_src_fluorescent_tube on the ceiling lamp.', timers='-')

@asset
def nb_amb_breaker_room():
    CUR[0] = 'nb_amb_breaker_room'; L = sec(100); rng = np.random.default_rng(707)
    em = texture(speed(load('em1'), 5/6), L, grain=5, seed=25)          # real EM hum, 60->50 Hz family
    em = hp(em, 40, circ=True) * db(-6)
    em2 = texture(speed(load('em2'), 5/6), L, grain=7, seed=26); em2 = lp(em2, 4500, 2, circ=True) * db(-6)
    buzz = texture(speed(load('buzz'), 0.92), L, grain=1.0, seed=27, rate_jit=0.03)    # contactor buzz
    buzz = bp(buzz, 150, 6000, 2, circ=True) * pmod(L, 5, (2, 3, 5), 28)[:, None] * db(-16)
    glue = st(hum(L, partials=((2, 1), (4, 0.4), (6, 0.25), (8, 0.1), (10, 0.05)), seed=29)) * db(-40)
    room = conv_circ(em + em2 + buzz, IR('rec:ir_basement'), wet=0.35, dry=0.9)
    room = lp(room, 9000, 2, circ=True)
    evs = []
    for t, k in [(12.0, 'lever5'), (55.0, 'lever1'), (83.0, 'ebox')]:
        c = mono(load(k)); evs.append((t, verb(pan(c, rng.uniform(-0.7, 0.7)), IR('rec:ir_basement'), wet=0.6, dry=0.3) * db(-24)))
    for t in (27.3, 27.5, 71.2):
        s = mono(load('spark')); s = speed(s, rng.uniform(0.8, 1.1))
        evs.append((t, verb(pan(s, 0.6), IR('rec:ir_basement'), wet=0.5, dry=0.7) * db(-26)))
    ev = bed_events(L, evs)
    finish('nb_amb_breaker_room', room + glue + ev, 'I', -36,
           'Breaker / switchgear room: real EM hum recordings varispeeded to the 50 Hz grid, contactor buzz, rare relay clunks and small arcs',
           loop=True, use='Ch1 breaker room + nb_src_transformer on the cabinet.', timers='-')

@asset
def nb_amb_distant_machinery():
    CUR[0] = 'nb_amb_distant_machinery'; L = sec(110); rng = np.random.default_rng(808)
    m1 = texture(speed(load('machgen1'), 0.75), L, grain=7, seed=30)
    m1 = lp(hp(m1, 25, circ=True), 260, 2, circ=True) * pmod(L, 4, (1, 2), 31)[:, None]
    chug = texture(speed(load('steamboat'), 0.5), L, grain=5, seed=32)  # slow far pump/press thump
    chug = lp(hp(chug, 25, circ=True), 180, 3, circ=True) * pmod(L, 6, (1, 3), 33)[:, None] * db(-6)
    hm = texture(speed(load('spacehum'), 0.7), L, grain=6, seed=34)
    hm = lp(hm, 300, 2, circ=True) * db(-6)
    mix = conv_circ(m1 + chug + hm, IR('concrete_huge'), wet=0.6, dry=0.6)
    evs = [(40.0, ev_distant(thud_core(0), 1.0, 400, 'concrete_huge', 1.0, -0.3) * db(-8)),
           (88.0, ev_distant(thud_core(1), 1.0, 350, 'concrete_huge', 1.0, 0.4) * db(-10))]
    ev = bed_events(L, evs)
    finish('nb_amb_distant_machinery', mix + ev, 'I', -42,
           'Deep building layer: real machinery and a steam-engine chug slowed and low-passed into the walls, real low hum, two very far heavy thuds',
           loop=True, use='Under basement / corridors / offices at -6..-10 dB.', timers='-')

@asset
def nb_amb_street_night():
    CUR[0] = 'nb_amb_street_night'; L = sec(120); rng = np.random.default_rng(909)
    w = load('wind_felix', 120, 128)
    w = loop_x(w, L, sec(6)); w = hp(w, 50, 2, circ=True); w = lp(w, 2500, 2, circ=True)
    w = eq(w, 'lowshelf', 150, -4, circ=True) * db(-6)
    city = texture(load('city'), L, grain=8, seed=35)  # distant city wash, very far
    city = lp(hp(city, 40, circ=True), 450, 2, circ=True) * db(-18)
    tr = load('traffic', 8, 14); tr = lp(hp(mono(tr), 60), 900)       # one far car pass
    evs = [(52.0, verb(pan(fades(tr, 2, 3), 0.6), IR('outdoor'), wet=1.0, dry=0.4) * db(-20))]
    sq = mono(load('wind_metal', 13, 6)); sq = bp(sq, 300, 3000, 2)    # loose sheet metal somewhere
    evs.append((84.0, verb(pan(fades(sq, 1, 2), -0.7), IR('outdoor'), wet=1.0, dry=0.3) * db(-22)))
    db_ = dog_far(trim(load('dogbark2'), -40), 1.0)
    evs.append((101.0, pan(db_, -0.3) * db(-20)))
    ev = bed_events(L, evs)
    out = conv_circ(w + city, IR('outdoor'), wet=0.25, dry=1.0) + ev
    finish('nb_amb_street_night', out, 'I', -38,
           'Foggy night street: real wind (felix.blume) shaped soft, a very far city wash, one far car, loose sheet metal in a gust, one very far dog; panel-block slap echoes',
           loop=True, use='Ch2 main bed; nb_src_sodium_lamp_buzz on lamps; dogs/train/siren as separate one-shots.', timers='dogs 40-120 s, train every 4-8 min, gusts 20-60 s')

@asset
def nb_amb_street_wind_strong():
    CUR[0] = 'nb_amb_street_wind_strong'; L = sec(110); rng = np.random.default_rng(1010)
    s = load('storm', 40, 118)
    s = loop_x(s, L, sec(8)); s = hp(s, 35, 2, circ=True)
    s = eq(s, 'peak', 300, 2, 0.7, circ=True)
    m = texture(load('wind_metal'), L, grain=8, seed=36)  # gusts in a squeaking metal building
    m = bp(m, 80, 1200, 2, circ=True) * db(-15)
    out = conv_circ(s + m, IR('outdoor'), wet=0.2, dry=1.0)
    finish('nb_amb_street_wind_strong', out, 'I', -34,
           'Strong wind: real storm recording (Storm Arwen 2022) + real wind through a squeaking metal building',
           loop=True, use='Ch2 open lots, bus stop, wasteland. Layer nb_os_wind_gust_*.', timers='gusts 15-45 s')

@asset
def nb_amb_vent_crawl():
    CUR[0] = 'nb_amb_vent_crawl'; L = sec(100); rng = np.random.default_rng(1111)
    w = texture(load('wind_metal'), L, grain=9, seed=37, rate_jit=0.04)
    w = hp(w, 40, 2, circ=True); w = eq(w, 'peak', 520, -6, 2, circ=True); w = conv_circ(w, IR('duct'), wet=0.8, dry=0.3) * db(-6)
    a = texture(load('airvent'), L, grain=3, seed=38); a = conv_circ(a, IR('duct'), wet=0.6, dry=0.5) * db(-10)
    a *= pmod(L, 5, (1, 2, 3), 39)[:, None]
    low = texture(speed(load('spacehum'), 0.8), L, grain=6, seed=40); low = lp(low, 200, 2, circ=True) * db(-14)
    evs = []
    for t in (11.0, 11.6, 37.0, 63.0, 63.3, 86.0):  # thermal ticks of sheet metal
        e = mono(load(['msheet1', 'msheet3', 'msheet5'][rng.integers(3)])); e = speed(e, rng.uniform(0.6, 0.9)); e = lp(e, 3000)
        evs.append((t, verb(pan(e, rng.uniform(-0.5, 0.5)), IR('duct'), wet=0.9, dry=0.3) * db(-24)))
    evs.append((48.0, verb(pan(lp(groan_core(1, 4), 900), 0.2), IR('concrete_huge'), wet=1.0, dry=0.05) * db(-14)))
    ev = bed_events(L, evs)
    finish('nb_amb_vent_crawl', w + a + low + ev, 'I', -37,
           'Vent duct crawl: real wind in a squeaking metal building and a real air-vent loop through a ringing sheet-metal duct IR, low hum, thermal ticks, one far groan',
           loop=True, use='Ch1 crawling through ventilation ducts; also under nb_amb_corridor at -12 dB near grilles.', timers='-')

@asset
def nb_amb_stairwell():
    CUR[0] = 'nb_amb_stairwell'; L = sec(105); rng = np.random.default_rng(1212)
    air = roomtone(L, 41) * db(-3)
    draft = load('wind_felix', 170, 112); draft = loop_x(draft, L, sec(6))
    draft = bp(draft, 120, 1500, 2, circ=True)
    draft = conv_circ(draft, IR('stairwell'), wet=0.8, dry=0.2) * db(-22)
    air = conv_circ(air, IR('stairwell'), wet=0.3, dry=0.9)
    evs = []
    evs.append((16.0, ev_distant(mono(load('frontdoor')), 0.9, 1600, 'stairwell', 1.0, 0.3) * db(-16)))   # door far above
    e = mono(load('mhit2')); e = speed(e, 0.8)
    evs.append((44.0, ev_distant(e, 0.85, 2400, 'stairwell', 1.0, -0.4) * db(-22)))                       # something tapping the railing
    evs.append((70.0, ev_distant(creak_core(0), 0.8, 2000, 'stairwell', 1.0, 0.6) * db(-20)))
    evs.append((92.0, ev_distant(thud_core(2), 0.95, 600, 'stairwell', 1.0, -0.2) * db(-16)))
    ev = bed_events(L, evs)
    finish('nb_amb_stairwell', air + draft + ev, 'I', -41,
           'Tall concrete stairwell: room tone and a cold draft (real wind) in a 3.6 s stairwell IR with landing flutter, far door above, railing tap, creak, heavy shift',
           loop=True, use='Ch1 metal/concrete stairs between floors.', timers='-')

# ========================================================================================
# POINT SOURCES (mono, seamless)
# ========================================================================================
@asset
def nb_src_fluorescent_tube():
    CUR[0] = 'nb_src_fluorescent_tube'; L = sec(20)
    b = texture(speed(load('buzz'), 0.94), L, grain=1.0, seed=50, rate_jit=0.02)
    b = hp(mono(b), 90, 2, circ=True)
    e = texture(speed(load('em1'), 5/6), L, grain=3, seed=51); e = hp(mono(e), 90, circ=True)
    g = hum(L, partials=((2, 1), (4, 0.6), (6, 0.4), (8, 0.25), (10, 0.12), (12, 0.08)), seed=52)
    y = b * db(-15) + e + g * 0.006
    y = y * pmod(L, 1.0, (3, 7), 53)
    finish('nb_src_fluorescent_tube', y, 'I', -30, 'Fluorescent tube fixture: real electric buzz + real EM hum (50 Hz family) with a faint 100 Hz ballast core',
           loop=True, ch=1, use='3D on ceiling fixtures, min 1 max 12 m.')

@asset
def nb_src_sodium_lamp_buzz():
    CUR[0] = 'nb_src_sodium_lamp_buzz'; L = sec(24)
    e = texture(speed(load('em3'), 5/6), L, grain=4, seed=54); e = hp(mono(e), 90, circ=True)
    b = texture(speed(load('em2'), 5/6), L, grain=6, seed=55); b = bp(mono(b), 300, 6000, 2, circ=True) * db(-10)
    g = hum(L, partials=((2, 1), (4, 0.3), (6, 0.15)), seed=56) * 0.004
    y = (e + b + g) * pmod(L, 2.0, (1, 2, 5), 57)
    finish('nb_src_sodium_lamp_buzz', y, 'I', -32, 'Sodium street lamp: real EM hum and soft buzz, 100 Hz ballast, slowly breathing', loop=True, ch=1,
           use='3D on lamp heads, min 2 max 18 m.')

@asset
def nb_src_server_rack():
    CUR[0] = 'nb_src_server_rack'; L = sec(20); rng = np.random.default_rng(58)
    f = texture(load('compfan'), L, grain=4, seed=59); f = hp(mono(f), 60, circ=True)
    t = texture(speed(load('tower3'), 5/6), L, grain=2.5, seed=60); t = hp(mono(t), 150, circ=True) * db(-6)
    buf = np.zeros((L, 2))
    for k in range(5):
        c = mono(load('mclicks1')); s = rng.integers(0, len(c) - sec(0.2)); c = fades(c[s:s + sec(0.2)], 0.002, 0.05)
        place(buf, st(hp(c, 400)) * db(-20), rng.uniform(0, 20))
    y = f + t + mono(buf)
    finish('nb_src_server_rack', y, 'I', -28, 'One old computer cabinet: real cooling fan, real data-line interference (50 Hz family), sparse relay ticks', loop=True, ch=1,
           use='3D on racks, min 1.5 max 15 m.')

@asset
def nb_src_drip():
    CUR[0] = 'nb_src_drip'; L = sec(24); rng = np.random.default_rng(61)
    buf = np.zeros((L, 2)); t = 0.3
    while t < 24:
        d = drip_event(rng); place(buf, st(d) * rng.uniform(0.6, 1.0), t)
        t += rng.choice([rng.uniform(1.3, 1.9), rng.uniform(2.5, 4.5)], p=[0.7, 0.3])
    y = mono(conv_circ(buf, IR('smallroom'), wet=0.3, dry=1.0))
    finish('nb_src_drip', y, 'I', -32, 'Real water drops cut from a long recording, irregular rhythm, small-room splash', loop=True, ch=1,
           use='3D on leaks, min 0.5 max 10 m.')

@asset
def nb_src_vent_fan():
    CUR[0] = 'nb_src_vent_fan'; L = sec(20)
    a = texture(load('blower'), L, grain=4, seed=62); a = lp(hp(mono(a), 50, circ=True), 5000, circ=True)
    b = texture(load('fanloop'), L, grain=5, seed=63); b = hp(mono(b), 30, circ=True) * db(-4)
    c = texture(load('bathfan'), L, grain=6, seed=64); c = mono(c) * db(-2)
    y = a + b + c
    y = mono(conv_circ(st(y), IR('duct'), wet=0.25, dry=1.0))
    finish('nb_src_vent_fan', y, 'I', -29, 'Wall/ceiling vent: real blower + real fan loop + bathroom fan, slight duct ring', loop=True, ch=1,
           use='3D on grilles, min 1 max 12 m.')

@asset
def nb_src_transformer():
    CUR[0] = 'nb_src_transformer'; L = sec(20)
    e = texture(speed(load('em1'), 5/6), L, grain=4, seed=65); e = mono(e)
    m = texture(speed(load('machhum1'), 50/53), L, grain=5, seed=66); m = lp(hp(mono(m), 40, circ=True), 800, circ=True) * db(-16)
    g = hum(L, partials=((2, 1), (4, 0.5), (6, 0.35), (8, 0.2), (10, 0.1), (12, 0.06)), seed=67) * 0.012
    y = (e + m + g) * pmod(L, 1.0, (2, 5), 68)
    finish('nb_src_transformer', y, 'I', -30, 'Transformer / substation box: real EM hum and machine hum locked to 50 Hz family (100 Hz magnetostriction)', loop=True, ch=1,
           use='3D breaker cabinet (Ch1), substation box (Ch2), min 2 max 25 m.')

@asset
def nb_src_bus_idle():
    CUR[0] = 'nb_src_bus_idle'; L = sec(20)
    a = load('engine2', 1.5, 18); a = mono(a); a = speed(a, 0.8)
    a = texture(a, L, grain=4, seed=69)
    b = texture(speed(load('carslow'), 0.72), L, grain=1.5, seed=70); b = mono(b)
    b = lp(b, 2500, 2, circ=True) * db(-6)
    r = texture(load('wind_metal', 0, 40), L, grain=3, seed=71); r = bp(mono(r), 400, 3000, 2, circ=True) * db(-24)  # panel rattle air
    y = mono(a) + b + r
    y = hp(y, 30, 2, circ=True)
    finish('nb_src_bus_idle', y, 'I', -26, 'Old bus diesel idling: two real engine recordings pitched down, body rattle', loop=True, ch=1,
           use='3D on the driverless bus, min 4 max 60 m, spread 90 near.')

# ========================================================================================
# ONE-SHOTS
# ========================================================================================
def flicker(seed, dur):
    rng = np.random.default_rng(seed)
    b = mono(texture(speed(load('buzz'), 0.94), sec(dur), grain=0.6, seed=seed))
    b = hp(b, 100)
    gate = np.zeros(len(b)); t = 0.05
    while t < dur - 0.3:
        on = rng.uniform(0.03, 0.25); a = sec(t); z = sec(t + on)
        gate[a:z] = rng.uniform(0.5, 1.0); t += on + rng.uniform(0.04, 0.35)
    gate = signal.lfilter([0.02], [1, -0.98], gate)
    y = b * gate
    buf = np.zeros((len(y) + sec(0.5), 2)); place(buf, st(y), 0)
    for k in range(rng.integers(2, 4)):  # starter clicks / arcing ticks
        s = mono(load('spark' if k % 2 else 'swon')); s = hp(s, 400) * rng.uniform(0.2, 0.5)
        place(buf, st(s), rng.uniform(0.05, dur - 0.3))
    return mono(verb(buf, IR('smallroom'), wet=0.25))

@asset
def nb_os_lamp_flicker_01():
    CUR[0] = 'nb_os_lamp_flicker_01'; finish('nb_os_lamp_flicker_01', flicker(80, 2.2), 'S', -28, 'Tube flicker: real buzz gated in a flicker rhythm + starter/arc ticks', ch=1, use='3D on the lamp, sync light flicker')
@asset
def nb_os_lamp_flicker_02():
    CUR[0] = 'nb_os_lamp_flicker_02'; finish('nb_os_lamp_flicker_02', flicker(81, 2.6), 'S', -28, 'Tube flicker variation', ch=1, use='3D on the lamp')
@asset
def nb_os_lamp_flicker_03():
    CUR[0] = 'nb_os_lamp_flicker_03'; finish('nb_os_lamp_flicker_03', flicker(82, 1.6), 'S', -28, 'Tube flicker, short', ch=1, use='3D on the lamp')

@asset
def nb_os_lamp_pop():
    CUR[0] = 'nb_os_lamp_pop'
    s = mono(load('spark2')); g = mono(load('glasshit')); gb = mono(load('glass_pane')); gb = trim(gb, -40, 0, 0.4)
    b = mono(load('buzz'))[:sec(0.35)]; b = fades(b, 0.01, 0.02)
    y = np.zeros(sec(2.0)); y[:len(b)] += b * 0.3
    i = sec(0.33); y[i:i + len(s)] += s[:len(y) - i] * 0.8
    y[i:i + len(g)] += g[:len(y) - i] * 0.6
    j = i + sec(0.03); y[j:j + len(gb)] += lp(gb, 7000)[:len(y) - j] * 0.35
    y = mono(verb(y, IR('rec:ir_bedroom'), wet=0.35))
    finish('nb_os_lamp_pop', y, 'S', -22, 'Bulb/tube blows: buzz, real spark crack, glass hit and tinkle', ch=1, use='3D on the lamp, scare lead-in')

@asset
def nb_os_dog_bark_far_01():
    CUR[0] = 'nb_os_dog_bark_far_01'
    a = trim(load('dogbark1'), -40); b = trim(load('dogbark2'), -40)
    y = np.zeros(sec(2.5)); y[:len(a)] += mono(a); i = sec(0.75); y[i:i + len(b)] += mono(b)[:len(y) - i]
    i = sec(1.15); addm(y, mono(speed(a, 1.03)) * 0.8, i)
    finish('nb_os_dog_bark_far_01', dog_far(y, 0.8), 'S', -30, 'Real dog, three barks, distant-processed across panel blocks', ch=1, use='3D 80-200 m away')

@asset
def nb_os_dog_bark_far_02():
    CUR[0] = 'nb_os_dog_bark_far_02'
    x = mono(load('dog_haeldb')); x = hp(x, 300, 4); x = trim(x, -35, 0.02, 0.4)
    finish('nb_os_dog_bark_far_02', dog_far(x, 0.9), 'S', -30, 'Real dog (another animal), barks with long gaps, far', ch=1, use='3D 80-200 m away')

@asset
def nb_os_dog_bark_far_03():
    CUR[0] = 'nb_os_dog_bark_far_03'
    x = mono(load('dog_raw', 7.0, 4.8)); x = declick(x); x = np.clip(x, -0.9, 0.9)
    finish('nb_os_dog_bark_far_03', dog_far(x, 1.0), 'S', -32, 'Real dog bark and whine, very far', ch=1, use='3D 150-250 m away')

@asset
def nb_os_train_far():
    CUR[0] = 'nb_os_train_far'
    x = mono(load('train')); x = hp(x, 30); x = lp(x, 1500, 2); x = lp(x, 3000, 1)
    s = mono(load('subway_in')); s = lp(hp(s, 25), 400) * 0.4
    n = max(len(x), len(s)); y = np.zeros(n); y[:len(x)] += x; y[:len(s)] += s[:n]
    # slow pan across the horizon, left to right
    p = np.linspace(-0.7, 0.7, n); th = (p + 1) * np.pi / 4
    yst = np.stack([y * np.cos(th), y * np.sin(th)], 1)
    yst = verb(yst, IR('outdoor'), wet=1.0, dry=0.35)
    yst = fades(yst, 1.5, 4.0)
    finish('nb_os_train_far', yst, 'S', -28, 'Real electric train pass-by pushed 1-2 km away: low-passed, slow pan, facade echoes, subway rumble underlayer', ch=2,
           use='2D stereo, every 4-8 min')

def gust(seed, src, a, d):
    x = load(src, a, d); x = hp(x, 45, 2)
    x = fades(x, d * 0.35, d * 0.45)
    return x

@asset
def nb_os_wind_gust_01():
    CUR[0] = 'nb_os_wind_gust_01'
    finish('nb_os_wind_gust_01', gust(1, 'storm', 86, 9.0), 'S', -28, 'Real storm gust, 9 s', ch=2, use='2D over street beds')
@asset
def nb_os_wind_gust_02():
    CUR[0] = 'nb_os_wind_gust_02'
    x = gust(2, 'wind_felix', 196, 10.0)
    finish('nb_os_wind_gust_02', x, 'S', -28, 'Real wind gust (felix.blume), 10 s', ch=2, use='2D over street beds')

def metal_creak(v, seed):
    c = creak_core(v)
    c = lp(c, 3500)
    return mono(verb(c, IR('corridor'), wet=0.7, dry=0.6))
@asset
def nb_os_metal_creak_01():
    CUR[0] = 'nb_os_metal_creak_01'; finish('nb_os_metal_creak_01', metal_creak(0, 1), 'S', -27, 'Real metal hinge strained and slowed, corridor reverb', ch=1, use='3D in walls/ceiling')
@asset
def nb_os_metal_creak_02():
    CUR[0] = 'nb_os_metal_creak_02'; finish('nb_os_metal_creak_02', metal_creak(1, 2), 'S', -27, 'Real metal friction squeal slowed', ch=1, use='3D in walls/ceiling')
@asset
def nb_os_metal_creak_03():
    CUR[0] = 'nb_os_metal_creak_03'; finish('nb_os_metal_creak_03', metal_creak(2, 3), 'S', -27, 'Real creaky hinge slowed, long tail', ch=1, use='3D in walls/ceiling')

def groan(v):
    g = groan_core(v, v)
    sub = lp(g, 120) * 0.6
    y = verb(g + sub, IR('concrete_huge'), wet=1.0, dry=0.35)
    return mono(y)
@asset
def nb_os_building_groan_01():
    CUR[0] = 'nb_os_building_groan_01'; finish('nb_os_building_groan_01', groan(0), 'S', -25, 'Structural groan: real bass-drum skin rub and wood creak slowed 2-4x, 6 s concrete body', ch=1, use='3D far in the structure or 2D')
@asset
def nb_os_building_groan_02():
    CUR[0] = 'nb_os_building_groan_02'; finish('nb_os_building_groan_02', groan(1), 'S', -25, 'Metal hull groan: real gong scrape slowed 3x + skin rub', ch=1, use='3D / 2D')
@asset
def nb_os_building_groan_03():
    CUR[0] = 'nb_os_building_groan_03'; finish('nb_os_building_groan_03', groan(2), 'S', -25, 'Beam under load: real wood creak and metal scratch slowed 3x', ch=1, use='3D / 2D')
@asset
def nb_os_building_groan_04():
    CUR[0] = 'nb_os_building_groan_04'; finish('nb_os_building_groan_04', groan(3), 'S', -25, 'Steel frame ring-groan: real bowed cymbal slowed 4x + skin rub', ch=1, use='3D / 2D')

def pknock(seed):
    k = knock_core(seed)
    return mono(verb(k, IR('basement'), wet=0.6, dry=0.8))
@asset
def nb_os_pipe_knock_01():
    CUR[0] = 'nb_os_pipe_knock_01'; finish('nb_os_pipe_knock_01', pknock(41), 'S', -28, 'Thermal pipe knocks: real brake-drum / cast-iron hits slowed, hollow pipe resonance', ch=1, use='3D on pipes')
@asset
def nb_os_pipe_knock_02():
    CUR[0] = 'nb_os_pipe_knock_02'; finish('nb_os_pipe_knock_02', pknock(42), 'S', -28, 'Pipe knocks variation', ch=1, use='3D on pipes')
@asset
def nb_os_pipe_knock_03():
    CUR[0] = 'nb_os_pipe_knock_03'; finish('nb_os_pipe_knock_03', pknock(43), 'S', -28, 'Pipe knocks variation', ch=1, use='3D on pipes')

def dthud(v):
    t = thud_core(v)
    return mono(verb(t, IR('concrete_huge'), wet=1.0, dry=0.3))
@asset
def nb_os_distant_thud_01():
    CUR[0] = 'nb_os_distant_thud_01'; finish('nb_os_distant_thud_01', dthud(0), 'S', -26, 'Something heavy falls far away: real drum + large wood drop, rubble trickle', ch=1, use='3D far / 2D')
@asset
def nb_os_distant_thud_02():
    CUR[0] = 'nb_os_distant_thud_02'; finish('nb_os_distant_thud_02', dthud(1), 'S', -26, 'Far heavy impact: real distant boom + metal hatch slam', ch=1, use='3D far / 2D')
@asset
def nb_os_distant_thud_03():
    CUR[0] = 'nb_os_distant_thud_03'; finish('nb_os_distant_thud_03', dthud(2), 'S', -26, 'Heavy thing dragged then dropped on the floor above: real wood/metal drag + drum + metal drop', ch=1, use='3D above the player')

@asset
def nb_os_door_slam_far():
    CUR[0] = 'nb_os_door_slam_far'
    a = mono(load('hatch_close')); b = mono(load('frontdoor'))
    y = np.zeros(max(len(a), len(b))); y[:len(a)] += a * 0.7; y[:len(b)] += b
    y = lp(hp(y, 40), 1800)
    y = mono(verb(y, IR('corridor'), wet=1.0, dry=0.2))
    finish('nb_os_door_slam_far', y, 'S', -28, 'Heavy door slammed far down a corridor: real hatch + wooden door, corridor reverb', ch=1, use='3D 10-80 m')

@asset
def nb_os_bus_door():
    CUR[0] = 'nb_os_bus_door'
    x = mono(load('traindoor_open')); x = speed(x, 0.9); x = hp(x, 40)
    x = mono(verb(x, IR('outdoor'), wet=0.25))
    finish('nb_os_bus_door', x, 'S', -22, 'Pneumatic doors open: real train door recording, pitched down', ch=1, use='3D on the bus doors')

@asset
def nb_os_power_out():
    CUR[0] = 'nb_os_power_out'
    lv = mono(load('lever5')); off1 = mono(load('hvacoff')); off2 = mono(load('fanoff'))
    hm = texture(speed(load('em1'), 5/6), sec(1.0), grain=0.5, seed=90); hm = mono(hm)
    y = np.zeros(sec(8.0), )
    y[:len(hm)] += fades(hm, 0.2, 0.08) * 0.5
    i = sec(0.9); y[i:i + len(lv)] += lv[:len(y) - i]
    y[i:i + len(off1)] += off1[:len(y) - i] * 0.8
    y[i:i + len(off2)] += lp(off2, 2000)[:len(y) - i] * 0.8
    yst = verb(y, IR('corridor'), wet=0.6, dry=0.8)
    finish('nb_os_power_out', fades(yst, 0.3, 1.0), 'S', -22, 'Blackout: hum, breaker clunk, real HVAC and fan spinning down', ch=2, use='2D stereo')

@asset
def nb_os_power_on():
    CUR[0] = 'nb_os_power_on'; rng = np.random.default_rng(91)
    lv = mono(load('lever1')); on1 = mono(load('hvacon')); on2 = mono(load('fanstart'))
    hm = mono(texture(speed(load('em1'), 5/6), sec(5), grain=0.5, seed=92))
    y = np.zeros(sec(8.5)); y[:len(lv)] += lv
    i = sec(0.12); y[i:i + len(on1)] += on1[:len(y) - i] * 0.7; y[i:i + len(on2)] += lp(on2, 2500)[:len(y) - i] * 0.7
    j = sec(0.4); y[j:j + len(hm)] += fades(hm, 1.0, 1.5)[:len(y) - j] * 0.4
    for t in (0.6, 0.75, 1.2, 1.25, 1.9):  # tubes striking along the corridor
        f = flicker(int(t * 100), 0.6) * 0.5; k = sec(t); y[k:k + len(f)] += f[:len(y) - k]
    yst = verb(y, IR('corridor'), wet=0.6, dry=0.8)
    finish('nb_os_power_on', fades(yst, 0.005, 1.0), 'S', -22, 'Breaker thrown, power returns: real lever clunk, real HVAC/fan start, hum swells, tubes strike', ch=2, use='2D stereo')


# ========================================================================================
# MANIFEST
# ========================================================================================
ZONES = [
 ('Basement lab (Ch1)', 'nb_amb_lab_basement', 'nb_amb_distant_machinery -6 dB', 'nb_src_drip on leaks, nb_src_fluorescent_tube', 'nb_os_pipe_knock_* every 30-90 s (3D on pipes); nb_os_building_groan_* every 60-150 s; nb_os_distant_thud_* every 2-4 min', 'Room 1.2-1.5 s'),
 ('Long corridors (Ch1)', 'nb_amb_corridor', 'nb_amb_distant_machinery -8 dB', 'nb_src_fluorescent_tube every 2-3 fixtures, nb_src_vent_fan on grilles', 'nb_os_metal_creak_* every 25-90 s; nb_os_door_slam_far every 2-5 min; nb_os_lamp_flicker_* every 40-120 s on a random tube; groan every 90-180 s', 'Hallway 2-2.5 s'),
 ('Offices / small rooms (Ch1)', 'nb_amb_room_silence', 'nb_amb_distant_machinery -10 dB', '-', 'nb_os_pipe_knock_* every 60-150 s (quiet, far); groans rare (3-5 min)', 'Room 0.6-0.8 s'),
 ('Assembly hall (Ch1)', 'nb_amb_assembly_hall', '-', '-', 'nb_os_metal_creak_* (roof) every 30-80 s; nb_os_building_groan_* every 60-150 s', 'Auditorium 4-5 s'),
 ('Server hall (Ch1)', 'nb_amb_server_hall', '-', '2-4 x nb_src_server_rack', 'nb_os_lamp_flicker_* every 60-120 s', 'Room 0.9 s'),
 ('CCTV post (Ch1)', 'nb_amb_cctv_post', '-', 'nb_src_fluorescent_tube (optional)', 'nb_os_metal_creak_* far, every 60-120 s', 'Small room 0.4 s'),
 ('Breaker room (Ch1)', 'nb_amb_breaker_room', '-', 'nb_src_transformer on the cabinet', 'scripted: nb_os_power_out / nb_os_power_on', 'Stone room 1.0 s'),
 ('Metal / concrete stairs (Ch1)', 'nb_amb_stairwell', 'nb_amb_distant_machinery -10 dB', '-', 'nb_os_distant_thud_* every 90-200 s; nb_os_door_slam_far every 2-4 min', 'already in the bed; mixer reverb 2.5-3 s low'),
 ('Ventilation ducts (Ch1)', 'nb_amb_vent_crawl', '-', 'nb_src_vent_fan at the duct ends', 'nb_os_building_groan_* every 45-120 s; nb_os_pipe_knock_* every 40-90 s', 'none (bed has the duct)'),
 ('Night street (Ch2)', 'nb_amb_street_night', '-', 'nb_src_sodium_lamp_buzz on lamps, nb_src_transformer on the substation box, nb_src_bus_idle on the bus', 'nb_os_dog_bark_far_* every 40-120 s (3D 80-250 m); nb_os_wind_gust_* every 20-60 s; nb_os_train_far every 4-8 min; nb_os_siren_far every 5-10 min; nb_os_loudspeaker_far scripted', 'Outdoor 1.2 s + 120-250 ms echo, low wet'),
 ('Open lots / bus stop (Ch2)', 'nb_amb_street_wind_strong', 'nb_amb_street_night -6 dB', 'nb_src_sodium_lamp_buzz, nb_src_bus_idle', 'nb_os_wind_gust_* every 15-45 s; dogs as above', 'Outdoor'),
]
D3 = [('nb_src_fluorescent_tube', 1, 12, 'randomise start time, not pitch'), ('nb_src_sodium_lamp_buzz', 2, 18, 'lamp head'),
      ('nb_src_server_rack', 1.5, 15, ''), ('nb_src_drip', 0.5, 10, ''), ('nb_src_vent_fan', 1, 12, ''), ('nb_src_transformer', 2, 25, ''),
      ('nb_src_bus_idle', 4, 60, 'spread 90 near'), ('nb_os_lamp_flicker_0x / lamp_pop', 1, 20, 'sync the light to the clip'),
      ('nb_os_dog_bark_far_0x', 30, 250, 'already distant-processed; place 80-250 m'), ('nb_os_metal_creak_0x', 5, 60, 'random wall/ceiling emitters'),
      ('nb_os_building_groan_0x', 10, 120, 'far inside the structure, spread 120-180 (or play 2D at -6 dB)'), ('nb_os_pipe_knock_0x', 2, 30, 'on pipes / radiators'),
      ('nb_os_distant_thud_0x', 20, 150, 'far / above; or 2D'), ('nb_os_door_slam_far', 10, 80, ''), ('nb_os_bus_door', 2, 30, '')]

def write_manifest():
    rep = json.load(open(os.path.join(WAVD, 'report.json')))
    ver = {r[0][:-4]: r for r in json.load(open(os.path.join(WAVD, 'verify.json')))}
    L = []
    A = L.append
    A('# Ambience v2 - manifest\n')
    A('Generated by `tools/audio/v2_ambience.py` (fixed seeds, re-runnable; WAV masters in `/home/claude/audio_src/v2/ambience/`). '
      'OGG Vorbis q6, 48 kHz. Loudness measured with ffmpeg `ebur128=peak=true` on the final OGG: **I** = integrated LUFS, '
      '**S max** = loudest 3 s short-term LUFS, **TP** = true peak dBTP. Mono files are measured as one channel (BS.1770).\n')
    A('**v2 approach.** Built from real recordings (CC0 / public domain / CC BY 4.0, listed per file below), not synthesis. '
      'Beds are layered (room tone or air + one or two real textures + sparse, well-spaced events with their own reverb) and slowly evolve '
      '(periodic gain drifts, granular re-weave of the recordings with random source positions so the 90-120 s loop does not repeat the recording\'s own short cycle). '
      'US recordings with a 60 Hz grid hum were varispeeded by 5/6 so their whole harmonic family sits on the Soviet 50 Hz grid. '
      'Synthesis is only used as a quiet 100 Hz mains glue under electrical sources (about -40 to -58 dB) and for impulse responses of spaces with no free recorded IR. '
      'Recorded public-domain IRs (OpenAIR: 80 m railway tunnel, basement, empty bedroom) and one CC BY IR (Spokane Woman\'s Club hall) are used where they fit. '
      'No limiter or compressor anywhere: levels are set by one linear gain per file, transients are untouched (see crest = TP - S max).\n')
    A('**Loops.** Every layer, filter state and reverb tail of a loop is computed circularly, so the WAV masters are sample-periodic. '
      'Seam checked on the decoded OGG (high-passed energy in a 10 ms window across the seam vs the 99th percentile of the rest of the file): all pass except '
      '`nb_amb_distant_machinery`, whose seam residue is at -104 dBFS (Vorbis edge error on an almost pure sub-bass file; inaudible). '
      'Randomise `AudioSource.time` on start.\n')
    A('## Files\n')
    A('| File | Purpose | Dur | Ch | Loop | I LUFS | S max | TP dBTP | Sources (keys, see table below) |')
    A('|---|---|---|---|---|---|---|---|---|')
    for n in sorted(rep):
        r = rep[n]; v = ver.get(n)
        I, TP, S = (f'{v[3]:.1f}', f'{v[4]:.1f}', f'{v[5]:.1f}' if v[5] > -90 else 'n/a (<3 s)') if v else ('', '', '')
        A(f"| {n}.ogg | {r['desc']}. *Use:* {r['use']} | {r['dur']:.1f} s | {'mono' if r['ch'] == 1 else 'stereo'} | {'yes' if r['loop'] else 'no'} | {I} | {S} | {TP} | {', '.join(r['sources'])} |")
    A('| nb_src_geiger.ogg | KEPT FROM v1 (synthesized Geiger crackle): no CC0/CC BY real Geiger recording was found on GitHub (all candidates were game rips with no licence) | 20 s | mono | yes | (v1) | | | v1, original |')
    A('| nb_os_siren_far.ogg | KEPT FROM v1 (synthesized distant civil-defence siren): the only free real siren found (OpenGameArt "Storm & Siren") has the siren buried under a storm | 24.8 s | stereo | no | (v1) | | | v1, original |')
    A('| nb_os_loudspeaker_far.ogg | KEPT FROM v1 (distant loudspeaker announcement) | 14 s | stereo | no | (v1) | | | v1, original |')
    A('\n## Per-zone use and event timers\n')
    A('2D beds (spatialBlend 0), one AudioSource per bed, crossfade between zones over 2-3 s (equal power). Beds already contain a few sparse events; '
      'add the random one-shots below on top with the given intervals (uniform random, never the same clip twice in a row, and keep at least 15 s between any two "big" events: groan, thud, door, train).\n')
    A('| Zone | Main bed | Extra bed | 3D point sources | Random one-shots (interval) | Mixer reverb |')
    A('|---|---|---|---|---|---|')
    for z in ZONES: A('| ' + ' | '.join(z) + ' |')
    A('\nScreamers: duck the bed group 6-10 dB (or crossfade to nb_amb_room_silence) 1-3 s before the hit and stop random one-shots; let the bed swell back over 4 s afterwards.\n')
    A('## 3D settings\n')
    A('spatialBlend 1, Logarithmic or custom rolloff, Doppler 0, spatializer on if available.\n')
    A('| Clip | Min | Max | Notes |'); A('|---|---|---|---|')
    for c, mn, mx, no in D3: A(f'| {c} | {mn} | {mx} | {no} |')
    A('\n2D stereo one-shots: nb_os_train_far, nb_os_wind_gust_01/02, nb_os_power_out, nb_os_power_on (and optionally building groans / distant thuds at -6 dB).\n')
    A('Import: beds Streaming; point sources Compressed In Memory; one-shots Decompress On Load. Leave Force To Mono off.\n')
    A('## Sources and licences\n')
    A('Every file was checked against the licence of its repository and, where present, the pack readme. Exact repository commit is linked.\n')
    A('| Key | File (in repo) | Repository @ commit | Author | Licence |'); A('|---|---|---|---|---|')
    used = sorted(set(k for r in rep.values() for k in r['sources']))
    for k in used:
        s_ = SRC[k]
        url = f"https://github.com/{s_['repo']}/blob/{s_['commit']}/{s_['path'].replace(' ', '%20').replace('#', '%23')}"
        A(f"| {k} | [`{s_['path']}`]({url}) | {s_['repo']} @ {s_['commit'][:10]} | {s_['author']} | {s_['license']} |")
    A('\n## Credits you MUST ship (CC BY)\n')
    A('- "Oculus Audio Pack 01" by Oculus VR, LLC (https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/), licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Sounds were edited, pitch-shifted, filtered, reverberated and mixed.')
    A('- Impulse response "Spokane Woman\'s Club" from the OpenAIR library (http://www.openairlib.net/auralizationdb/content/spokane-womans-club), Creative Commons Attribution licence. Used as a convolution reverb.')
    A('\nEverything else is CC0 or public domain (credits optional, listed in the table above as a courtesy).\n')
    A('## Honest weak spots\n')
    for w in WEAK: A('- ' + w)
    open(os.path.join(OUT, 'MANIFEST_ambience.md'), 'w').write('\n'.join(L) + '\n')
    cr = ['Ambience v2 (agent "ambience") - CC BY attributions to merge into the game credits', '',
          '"Oculus Audio Pack 01" by Oculus VR, LLC (https://developers.meta.com/vr/downloads/package/oculus-audio-pack-1/), licensed under CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Sounds were edited, pitch-shifted, filtered, reverberated and mixed.',
          '  used in: ' + ', '.join(sorted(n for n, r in rep.items() if any(SRC[k]['license'].startswith('CC BY 4.0') for k in r['sources']))), '',
          'Impulse response "Spokane Woman\'s Club" from the OpenAIR library, http://www.openairlib.net/auralizationdb/content/spokane-womans-club (mirrored in github.com/andigamesandmusic/Reverb.js), Creative Commons Attribution licence. Used as a convolution reverb.',
          '  used in: ' + ', '.join(sorted(n for n, r in rep.items() if 'ir_hall' in r['sources']))]
    open('/home/claude/audio_src/v2/CC_BY_CREDITS_ambience.txt', 'w').write('\n'.join(cr) + '\n')
    print('manifest written')

WEAK = [
 'Nobody listened: every judgement here is from spectrograms, loudness and seam measurements.',
 'Room tones and fans are mostly US/household recordings; the 60 -> 50 Hz varispeed fixes the grid but the air of a big Soviet concrete building is approximated with reverbs.',
 'Big-space reverbs (assembly hall 4.6 s, stairwell, corridor flutter, the 6 s "building body" for groans, the vent duct) are synthetic IRs: good tails, but less character than real recorded spaces. Only the tunnel/basement/bedroom/Spokane IRs are real.',
 'Building groans are slowed instrument rubs/scrapes (bass drum skin, gong, bowed cymbal) and slowed wood creaks: they read as huge and organic, but #02 and #03 are more broadband rumble than tonal moan.',
 'nb_amb_server_hall and nb_src_vent_fan are steady broadband fan noise by nature; they are the least "alive" beds.',
 'nb_amb_vent_crawl and nb_amb_street_wind_strong reuse one 45 s recording (wind in a squeaking metal building); the squeak motif can recur within the loop, reduced with EQ and level but not gone.',
 'nb_src_drip: drops are auto-cut from a single 7 min recording; a few cuts include a little splash/room noise.',
 'Dogs: only 4 free real dog recordings were usable (two Oculus barks, HaelDB, pauliuw raw take with clipped transients that were de-clicked); all three far dogs share the same outdoor IR.',
 'nb_os_train_far is one electric-train pass-by (Oculus) plus a subway rumble; no horn (no free real horn found).',
 'nb_src_geiger, nb_os_siren_far, nb_os_loudspeaker_far are still v1 synthesis (no licence-clean real material found).',
]

# ========================================================================================
def main(filters):
    if filters == ['manifest']: return write_manifest()
    names = [n for n in ASSETS if not filters or any(f in n for f in filters)]
    for n in names:
        print('building', n, flush=True)
        ASSETS[n]()
    rep = os.path.join(WAVD, 'report.json')
    old = json.load(open(rep)) if os.path.exists(rep) else {}
    old.update(REPORT)
    json.dump(old, open(rep, 'w'), indent=1)

if __name__ == '__main__':
    main(sys.argv[1:])
