# halos around lamps (fog scattering) + export 8-bit RGBA layers for Unity
import sys, numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter
d, o = sys.argv[1], sys.argv[2]
def load(n):
    im = Image.open(f"{d}/ext_{n}.png"); a = np.asarray(im).astype(np.float32)
    return a / (65535.0 if a.max() > 255 else 255.0)
for n in ("far", "mid", "near"):
    a = load(n)
    rgb, al = a[..., :3], a[..., 3]
    lum = rgb.max(-1) * al
    hot = np.clip(lum - 0.35, 0, None)[..., None] * rgb / np.maximum(rgb.max(-1, keepdims=True), 1e-4)
    halo = np.zeros_like(rgb)
    for s, k in ((6, 0.9), (22, 0.6), (60, 0.35)):
        halo += np.stack([gaussian_filter(hot[..., c], s) for c in range(3)], -1) * k
    # premultiplied composite: colour = rgb*al + halo ; alpha grows with halo
    pc = rgb * al[..., None] + halo
    na = np.clip(al + halo.max(-1) * 1.5, 0, 1) if n != "far" else np.ones_like(al)
    out = np.where(na[..., None] > 1e-4, pc / np.maximum(na[..., None], 1e-4), 0)
    img = np.concatenate([np.clip(out, 0, 1), na[..., None]], -1)
    Image.fromarray((img * 255 + 0.5).astype(np.uint8), "RGBA").save(f"{o}/T_WinExt_{n.capitalize()}.png")
print("ok")
