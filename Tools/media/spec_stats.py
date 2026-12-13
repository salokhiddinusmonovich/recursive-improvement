"""Measure a still against the film spec (ReferenceFrames/LIGHTING_SPEC.md): mean, p5, median, p95, left/right, R-B."""
import sys
from PIL import Image
import numpy as np
def stats(p):
    im = Image.open(p).convert('RGB').resize((160, 90))
    a = np.asarray(im).astype(float); L = a @ [0.299, 0.587, 0.114]
    return dict(mean=L.mean(), p5=np.percentile(L, 5), med=np.median(L), p95=np.percentile(L, 95),
                left=L[:, :80].mean(), right=L[:, 80:].mean(), rb=a[..., 0].mean() - a[..., 2].mean())
if __name__ == '__main__':
    for p in sys.argv[1:]:
        s = stats(p); print(f"{p.split('/')[-1]:18s} " + " ".join(f"{k}={v:5.1f}" for k, v in s.items()))
