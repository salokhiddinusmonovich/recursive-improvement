# city2 -> Unity layers: Far = the 3D city render (opaque, light fog halos round the lamps), Mid = empty (the city
# is all in Far now). Near = the fence, trees and lamp post rendered alone with transparency (parallax in the shader). Usage: post2.py RENDERDIR TEXDIR
import sys, numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter
d, o = sys.argv[1], sys.argv[2]
a = np.asarray(Image.open(f"{d}/ext_far.png")).astype(np.float32)
a /= 65535.0 if a.max() > 255 else 255.0
rgb = a[..., :3]
hot = np.clip(rgb.max(-1) - 0.6, 0, None)[..., None] * rgb / np.maximum(rgb.max(-1, keepdims=True), 1e-4)
halo = sum(np.stack([gaussian_filter(hot[..., c], s) for c in range(3)], -1) * k for s, k in ((4, 0.5), (16, 0.35), (48, 0.2)))
out = np.clip(rgb + halo, 0, 1)
Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGB").save(f"{o}/T_WinExt_Far.png")
Image.fromarray(np.zeros((32, 64, 4), np.uint8), "RGBA").save(f"{o}/T_WinExt_Mid.png")
# near layer: straight-alpha RGBA from the transparent render, halved to 2K (it's soft and close anyway)
n = Image.open(f"{d}/ext_near.png")
n = Image.fromarray((np.asarray(n).astype(np.float32) / (65535.0 if np.asarray(n).max() > 255 else 255.0) * 255 + 0.5).astype(np.uint8), "RGBA")
n.resize((n.width // 2, n.height // 2), Image.LANCZOS).save(f"{o}/T_WinExt_Near.png")
print("ok")
