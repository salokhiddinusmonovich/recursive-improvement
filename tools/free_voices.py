#!/usr/bin/env python3
"""Free voice generator for Recursive Improvement.

Fills in every voice line that is still missing after the ElevenLabs run (for example when the free
quota runs out), for UNIT-7 and for the engineer, in English, Russian and Uzbek. It never overwrites
an existing clip, so ElevenLabs lines always win.

Engines, tried in order for each line (all free):
  1. edge   - Microsoft Edge neural voices via the `edge-tts` package. Free, no key, needs internet.
              The only free option here with a good Uzbek voice (uz-UZ-SardorNeural).
  2. piper  - Piper, fully offline (`pip install piper-tts`). English and Russian voices; models are
              downloaded once into tools/piper_models/.
  3. espeak - espeak-ng, offline, robotic but covers Uzbek (`sudo apt install espeak-ng`).

Usage (from the Unity project folder):
  pip install edge-tts piper-tts
  python3 tools/free_voices.py                 # all languages, robot + player
  python3 tools/free_voices.py --langs uz --who player
  python3 tools/free_voices.py --engines piper,espeak   # offline only
  python3 tools/free_voices.py --dry-run       # list what's missing

The text comes straight from Assets/NightBuild/Scripts/NBLoc.cs, so there is nothing to export first.
Then go back to Unity: it imports the new clips by itself.
"""
import argparse
import asyncio
import os
import re
import shutil
import subprocess
import sys
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOC = os.path.join(ROOT, "Assets", "NightBuild", "Scripts", "NBLoc.cs")
VOICE_DIR = os.path.join(ROOT, "Assets", "NightBuild", "Resources", "Voice")
PIPER_DIR = os.path.join(ROOT, "tools", "piper_models")
LANGS = ["en", "ru", "uz"]

# (voice, rate, pitch) for edge-tts
EDGE = {
    ("robot", "en"): ("en-US-EricNeural", "-12%", "-12Hz"),
    ("robot", "ru"): ("ru-RU-DmitryNeural", "-12%", "-14Hz"),
    ("robot", "uz"): ("uz-UZ-SardorNeural", "-12%", "-14Hz"),
    ("player", "en"): ("en-US-ChristopherNeural", "+4%", "+0Hz"),
    ("player", "ru"): ("ru-RU-DmitryNeural", "+6%", "+6Hz"),
    ("player", "uz"): ("uz-UZ-SardorNeural", "+6%", "+6Hz"),
}
PIPER = {
    ("robot", "en"): "en/en_US/ryan/medium/en_US-ryan-medium",
    ("robot", "ru"): "ru/ru_RU/denis/medium/ru_RU-denis-medium",
    ("player", "en"): "en/en_US/joe/medium/en_US-joe-medium",
    ("player", "ru"): "ru/ru_RU/dmitri/medium/ru_RU-dmitri-medium",
}
PIPER_URL = "https://huggingface.co/rhasspy/piper-voices/resolve/main/"
ESPEAK = {"en": "en-us", "ru": "ru", "uz": "uz"}


# ---------------- reading NBLoc.cs ----------------

def parse_loc(path):
    src = open(path, encoding="utf-8").read()
    table = {}
    for m in re.finditer(r'\["([^"]+)"\]\s*=\s*new\[\]\s*\{', src):
        key, i = m.group(1), m.end()
        vals = []
        while len(vals) < 3 and i < len(src):
            c = src[i]
            if c == '"':
                j, buf = i + 1, []
                while src[j] != '"':
                    if src[j] == "\\":
                        nxt = src[j + 1]
                        buf.append({"n": "\n", "t": "\t", '"': '"', "\\": "\\"}.get(nxt, nxt))
                        j += 2
                    else:
                        buf.append(src[j]); j += 1
                vals.append("".join(buf)); i = j + 1
            elif src.startswith("null", i):
                vals.append(None); i += 4
            elif c == "}":
                break
            else:
                i += 1
        if len(vals) == 3:
            table[key] = vals
    return table


def robot_keys(t):
    return [k for k in t if (k.startswith("m") or k.startswith("amb") or k.startswith("ign") or k.startswith("v_")) and k != "v_name"]


def player_keys(t):
    return [k for k in t if k.startswith("p_") or k.startswith("note_b")]


def speakable(text, lang):
    """UNIT-7's lines are ALL CAPS on screen; TTS reads that as shouting or spelling. Use sentence case."""
    text = text.replace("\n", " ").replace("  ", " ").strip()
    letters = [c for c in text if c.isalpha()]
    if letters and sum(c.isupper() for c in letters) / len(letters) > 0.7:
        low = text.lower()
        out, cap = [], True
        for c in low:
            if cap and c.isalpha():
                out.append(c.upper()); cap = False
            else:
                out.append(c)
            if c in ".?!":
                cap = True
        text = "".join(out)
        for a, b in (("unit-7", "Unit-7"), ("юнит-7", "Юнит-7"), ("yunit-7", "Yunit-7"), (" i ", " I ")):
            text = text.replace(a, b)
    text = text.replace("- U7", "").replace("- Ю7", "").replace("- Y7", "")
    return text


# ---------------- engines ----------------

def edge(text, who, lang, out_base):
    try:
        import edge_tts
    except ImportError:
        return None
    voice, rate, pitch = EDGE[(who, lang)]
    path = out_base + ".mp3"

    async def run():
        await edge_tts.Communicate(text, voice, rate=rate, pitch=pitch).save(path)

    try:
        asyncio.run(run())
        if os.path.getsize(path) > 1000:
            return path
    except Exception as e:  # network blocked, rate limited...
        print("    edge failed:", str(e)[:120])
    if os.path.exists(path):
        os.remove(path)
    return None


def piper_model(who, lang):
    name = PIPER.get((who, lang))
    if not name:
        return None
    os.makedirs(PIPER_DIR, exist_ok=True)
    onnx = os.path.join(PIPER_DIR, os.path.basename(name) + ".onnx")
    for ext in (".onnx", ".onnx.json"):
        dst = onnx if ext == ".onnx" else onnx + ".json"
        if not os.path.exists(dst):
            print("    downloading piper voice", os.path.basename(name) + ext)
            try:
                urllib.request.urlretrieve(PIPER_URL + name + ext, dst)
            except Exception as e:
                print("    piper download failed:", e)
                return None
    return onnx


def piper(text, who, lang, out_base):
    exe = shutil.which("piper")
    model = piper_model(who, lang) if exe else None
    if not model:
        return None
    path = out_base + ".wav"
    try:
        subprocess.run([exe, "--model", model, "--output_file", path], input=text.encode("utf-8"),
                       check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=120)
        return path if os.path.getsize(path) > 1000 else None
    except Exception as e:
        print("    piper failed:", str(e)[:120])
        return None


def espeak(text, who, lang, out_base):
    exe = shutil.which("espeak-ng") or shutil.which("espeak")
    if not exe:
        return None
    path = out_base + ".wav"
    speed, pitch = ("140", "30") if who == "robot" else ("165", "45")
    try:
        subprocess.run([exe, "-v", ESPEAK[lang], "-s", speed, "-p", pitch, "-w", path, text], check=True, timeout=60)
        return path
    except Exception as e:
        print("    espeak failed:", str(e)[:120])
        return None


ENGINES = {"edge": edge, "piper": piper, "espeak": espeak}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--langs", default="en,ru,uz")
    ap.add_argument("--who", default="robot,player", help="robot, player or both")
    ap.add_argument("--engines", default="edge,piper,espeak")
    ap.add_argument("--dry-run", action="store_true")
    a = ap.parse_args()

    table = parse_loc(LOC)
    engines = [e.strip() for e in a.engines.split(",") if e.strip() in ENGINES]
    made = missing = 0
    for lang in [l.strip() for l in a.langs.split(",")]:
        li = LANGS.index(lang)
        for who in [w.strip() for w in a.who.split(",")]:
            keys = robot_keys(table) if who == "robot" else player_keys(table)
            d = os.path.join(VOICE_DIR, lang, "player") if who == "player" else os.path.join(VOICE_DIR, lang)
            os.makedirs(d, exist_ok=True)
            for k in keys:
                base = os.path.join(d, k)
                if os.path.exists(base + ".mp3") or os.path.exists(base + ".wav"):
                    continue
                text = table[k][li] or table[k][0]
                text = speakable(text, lang)
                missing += 1
                if a.dry_run:
                    print(f"missing {lang}/{who}/{k}: {text[:60]}")
                    continue
                print(f"{lang}/{who}/{k}")
                for name in engines:
                    if name == "piper" and (who, lang) not in PIPER:
                        continue
                    if ENGINES[name](text, who, lang, base):
                        made += 1
                        break
                else:
                    print("    no engine could make it (install edge-tts, piper-tts or espeak-ng)")
    print(f"done: {made} new clips, {missing - made if not a.dry_run else missing} still missing")
    return 0


if __name__ == "__main__":
    sys.exit(main())
