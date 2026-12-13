"""Download Poly Haven (CC0) models as 1k glTF into Assets/NightBuild/ThirdParty/PolyHaven/<slug>/ and log them in CREDITS.txt.
Usage: python3 Tools/media/ph_get.py slug [slug...]"""
import json, os, sys, urllib.request
ROOT = os.path.expanduser('~/Документы/RecursiveImprovement/Assets/NightBuild/ThirdParty')
UA = {'User-Agent': 'nightbuild-asset-fetch'}
def get(url): return urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60).read()
def save(url, path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    if not os.path.exists(path): open(path, 'wb').write(get(url))
for slug in sys.argv[1:]:
    f = json.loads(get('https://api.polyhaven.com/files/' + slug))
    g = f['gltf']['1k']['gltf']
    d = os.path.join(ROOT, 'PolyHaven', slug)
    save(g['url'], os.path.join(d, os.path.basename(g['url'])))
    for rel, inc in g.get('include', {}).items(): save(inc['url'], os.path.join(d, rel))
    with open(os.path.join(ROOT, 'CREDITS.txt'), 'a') as c: c.write(f'{slug}\thttps://polyhaven.com/a/{slug}\tCC0 (Poly Haven)\n')
    print('ok', slug)
