# Film lighting spec (measured from YouTube S0x2llxEAjk, frames every 10 s, 160x90 luminance 0-255)
Columns: time | mean | p5 (blacks) | median | p95 (highlights) | left-half mean | right-half mean | R G B means

## Shot type A: "robot by the lamp" (the main look; 5,35,45,55,65,75,255,385,395 s)
- mean 69-79, blacks p5 = 7-10, median 32-54, highlights p95 = 189-213
- LEFT half (lamp + wall) 114-134, RIGHT half (dark room) 17-34  -> left/right ratio about 5:1
- colour: R 72-82, G 68-78, B 65-74 -> neutral with a very slight warm tilt (R-B about +7). NOT blue.
- Highlights don't clip to 255 (p95 about 200): the lit wall is light grey (~200-215), not pure white.
- Robot sits exactly on the light/dark border.

## Shot type B: "wide room" (15,25,155-175,205,265,275,315,345,475,485 s)
- mean 21-26, blacks p5 = 6-7, median 11-16, highlights p95 = 52-95
- Only small light pools: one tube over the pegboard bench, a desk lamp. The floor with coils, the shelves and the walls are visible as dim grey (median ~13), never pure black (p5 ~6-7, not 0).
- Colour neutral grey (R=G=B within 1-2).

## Shot type C: "workbench close-up" (125,135,365 s)
- mean 60-120, warm wood desk, green cutting mat, white pegboard. Brightly lit by the tube/lamp.

## Shot type D: very dark beats (225 s)
- mean 13, p5 8, p95 21. Even the darkest frame is ~8-21, not 0.

## Rules
1. Blacks never below ~6-8 (lift the black level slightly, a film look). No pure 0 anywhere.
2. Highlights cap around 200-215 (soft roll-off tonemapping, no hard clipping, no bloom halos).
3. Main shot: the left/lamp side about 5x brighter than the dark side. The wide room averages ~22.
4. Neutral colour, at most a tiny warm tilt. No blue, no green, no brown.
5. Soft light, soft shadows, no hard-edged pools.
6. Wide lens, slight vignette, fine grain.
