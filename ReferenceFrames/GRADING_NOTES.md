# Unity 6 URP lighting and grading recipe (from YouTube tutorials + the film), 2026-12-13
Sources: FSatHq-i3Qo (Horror post-processing in Unity 6 URP), zO2l0Fy7yDw (fix too-bright indoor scenes, environment light), aD5om7T77kk (UE5 horror lighting guide), ju0J81CkiKM (colour grading for horror films), plus film measurements (LIGHTING_SPEC*.md).

## Lighting setup (do first; grading can't fix bad lighting)
1. Lighting > Environment: Source = Color, a very dark neutral (about RGB 6-8/255, NOT pure black, which makes crushed 0 blacks; NOT the skybox, which washes interiors). Environment Reflections = Custom (black cubemap), with a REFLECTION PROBE per room / corridor segment, box projection on and bounds fitted to the room.
2. Bake GI (APV or lightmaps) with every static prop marked Contribute GI. Bounce intensity 1-1.5, so the darks come from bounce rather than ambient.
3. Practical lights: point or spot lights placed BELOW their fixture mesh, with the fixture mesh shadow casting off. Spot lights face down with wide outer angles (120-150) and a soft inner. Each gets an emissive fixture mesh. Use a few realtime shadowed lights near the player and baked for the rest.
4. Renderer: add the SSAO renderer feature (it is not in the volume list). Intensity 0.6-1, radius 0.3, Direct Lighting Strength 0.25.
5. Height fog, dark and dense enough that lights glow and the distance falls off. No volumetric overdose.

## Post-processing volume (global)
- Tonemapping: Neutral for the film look (ACES crushes and saturates the darks).
- Exposure: fixed (no auto-exposure eye-adaptation pumping), so the flashlight never blows walls.
- Colour Adjustments: Post Exposure about +0.3 to +0.6 to taste after measuring. Contrast +10..+15. Saturation -15..-25 (horror reads desaturated; too colourful feels "easy").
- Shadows/Midtones/Highlights: shadows very slightly cool (blue-green, small), highlights neutral to slightly warm. Keep it subtle; the film is near neutral (R-B +5..+9 in the workshop).
- Lift/Gamma/Gain: lift slightly so blacks sit at about 6-9/255, never 0.
- Vignette 0.2-0.3, smooth. Film grain low (0.1-0.2, Thin). Bloom: low intensity, threshold above 1.1, NO dirt texture. Chromatic aberration: OFF. Lens distortion: off.
- Bleach-bypass feel (The Conjuring 2): lower saturation plus higher contrast, the darks dark but readable.

## Check
Measure the player-camera luminance per zone: mean 20-35 (hunt zones), p5 6-9, p95 90-200; workshop per LIGHTING_SPEC.md.
