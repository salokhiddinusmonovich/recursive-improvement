#!/usr/bin/env python3
"""Fetch free (CC0) candidate assets for the NII ZARYA facility.

Phase "list": queries Poly Haven (models) and ambientCG (materials), writes candidates.json and a thumbnail contact
sheet into OUT/ (small; meant to be committed to Docs/facility_assets for review).
Phase "get SLUG...": downloads Poly Haven models (1k glTF + bin + textures) into
Assets/NightBuild/ThirdParty/PolyHaven/<slug>/ (the layout NBPolyHaven.Load expects) and ambientCG 1K-PNG materials
into Assets/NightBuild/ThirdParty/AmbientCG/<id>/. Prefix ambientCG ids with "acg:".

Usage:  python3 fetch_facility.py list OUT_DIR
        python3 fetch_facility.py get PROJECT_DIR slug1 slug2 acg:PaintedMetal004 ...
Only the standard library is needed (Pillow is optional, for the contact sheet).
"""
import json, os, sys, urllib.request, urllib.parse, zipfile, io, time

UA = {"User-Agent": "nightbuild-asset-fetch/1.0"}
PH_KEYS = ["industrial", "factory", "warehouse", "crate", "box", "pallet", "shelf", "shelving", "rack", "cabinet", "locker",
           "radiator", "heater", "window", "pipe", "valve", "cable", "wire", "machine", "lathe", "drill", "tool", "workbench",
           "electrical", "electric", "fuse", "switch", "panel", "meter", "monitor", "television", "tv", "computer", "crt",
           "lamp", "light", "fan", "vent", "duct", "barrel", "drum", "canister", "bucket", "ladder", "trolley", "cart",
           "fire", "extinguisher", "hose", "sign", "debris", "brick", "concrete", "plank", "wood", "metal", "steel", "rusty",
           "chair", "desk", "table", "phone", "radio", "clock", "bin", "trash", "paper", "book", "binder", "bottle", "jar",
           "motor", "engine", "generator", "transformer", "pump", "tank", "chain", "hook", "robot", "arm", "gear", "scaffold"]
ACG_QUERIES = ["painted metal", "rust", "peeling paint", "painted wood", "chipped paint", "metal plates", "diamond plate",
               "corrugated steel", "rubber", "plastic", "concrete", "plaster", "tiles", "linoleum", "cardboard", "wood planks",
               "fabric", "grime", "dirty glass", "metal walkway", "asphalt", "brick"]


def get(url, tries=4):
    for k in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60) as r:
                return r.read()
        except Exception as e:
            if k == tries - 1: raise
            time.sleep(2 * (k + 1))


def jget(url): return json.loads(get(url))


def phase_list(out):
    os.makedirs(out, exist_ok=True)
    models = jget("https://api.polyhaven.com/assets?t=models")
    cands = []
    for slug, a in models.items():
        text = " ".join([slug, a.get("name", "")] + a.get("categories", []) + a.get("tags", [])).lower()
        if any(k in text for k in PH_KEYS):
            cands.append({"src": "polyhaven", "id": slug, "name": a.get("name"), "categories": a.get("categories"),
                          "tags": a.get("tags"), "authors": list(a.get("authors", {}).keys()), "license": "CC0",
                          "polycount": a.get("polycount"), "dimensions": a.get("dimensions")})
    acg = {}
    for q in ACG_QUERIES:
        try:
            d = jget("https://ambientcg.com/api/v2/full_json?type=Material&limit=12&sort=Popular&q=" + urllib.parse.quote(q))
        except Exception as e:
            print("acg fail", q, e); continue
        for f in d.get("foundAssets", []):
            acg.setdefault(f["assetId"], {"src": "ambientcg", "id": f["assetId"], "query": q, "tags": f.get("tags"),
                                          "license": "CC0", "name": f.get("displayName")})
    cands += list(acg.values())
    json.dump(cands, open(os.path.join(out, "candidates.json"), "w"), indent=1, ensure_ascii=False)
    print(len(cands), "candidates")
    # contact sheet of Poly Haven thumbs (optional)
    try:
        from PIL import Image, ImageDraw
        ph = [c for c in cands if c["src"] == "polyhaven"]
        cols, cell = 8, 192
        rows = (len(ph) + cols - 1) // cols
        for page in range(0, rows, 6):
            sub = ph[page * cols:(page + 6) * cols]
            sheet = Image.new("RGB", (cols * cell, ((len(sub) + cols - 1) // cols) * (cell + 18)), (30, 30, 30))
            dr = ImageDraw.Draw(sheet)
            for i, c in enumerate(sub):
                try:
                    im = Image.open(io.BytesIO(get(f"https://cdn.polyhaven.com/asset_img/thumbs/{c['id']}.png?width={cell}&height={cell}"))).convert("RGB")
                    im.thumbnail((cell, cell))
                    x, y = (i % cols) * cell, (i // cols) * (cell + 18)
                    sheet.paste(im, (x, y)); dr.text((x + 2, y + cell + 2), c["id"][:30], fill=(230, 230, 230))
                except Exception as e:
                    print("thumb", c["id"], e)
            sheet.save(os.path.join(out, f"sheet_{page // 6 + 1}.jpg"), quality=80)
    except ImportError:
        print("Pillow missing: no contact sheet")


def get_polyhaven(proj, slug):
    dst = os.path.join(proj, "Assets/NightBuild/ThirdParty/PolyHaven", slug)
    files = jget(f"https://api.polyhaven.com/files/{slug}")
    g = files["gltf"]["1k"]["gltf"]
    os.makedirs(dst, exist_ok=True)
    open(os.path.join(dst, f"{slug}_1k.gltf"), "wb").write(get(g["url"]))
    for rel, inc in g.get("include", {}).items():
        p = os.path.join(dst, rel); os.makedirs(os.path.dirname(p), exist_ok=True)
        open(p, "wb").write(get(inc["url"]))
    print("ok", slug)


def get_acg(proj, aid):
    dst = os.path.join(proj, "Assets/NightBuild/ThirdParty/AmbientCG", aid)
    os.makedirs(dst, exist_ok=True)
    z = zipfile.ZipFile(io.BytesIO(get(f"https://ambientcg.com/get?file={aid}_1K-PNG.zip")))
    for n in z.namelist():
        if n.lower().endswith(".png") and "preview" not in n.lower():
            open(os.path.join(dst, os.path.basename(n)), "wb").write(z.read(n))
    print("ok", aid)


if __name__ == "__main__":
    import urllib.parse
    if sys.argv[1] == "list": phase_list(sys.argv[2])
    elif sys.argv[1] == "get":
        proj = sys.argv[2]
        for s in sys.argv[3:]:
            try:
                get_acg(proj, s[4:]) if s.startswith("acg:") else get_polyhaven(proj, s)
            except Exception as e:
                print("FAIL", s, e)
