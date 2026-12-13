# Lighting targets per NII zone (re-measured 2026-12-13 from the film series)
Stats = luminance 0-255 of a player-camera frame: mean / p5 / median / p95, plus R-B colour cast.

## Measured in the film
- Workshop lamp views (part 1, 3-139 s): mean 63-122, p5 8-30, median 33-127, p95 175-230, R-B +5..+9 (neutral-warm). Unchanged from LIGHTING_SPEC.md.
- Wide/back views (part 1, 147-211 s and part 3, 235-364 s): mean 21-37, p5 5-10, median 12-23, p95 48-164. Dark, BUT p95 is high: there is always one bright practical (a tube light, the lamp, the pegboard lit) and real contrast.
- Server hall (part 3, 461-622 s): mean 22-72, p5 5-29, median 12-61, p95 65-206, R-B -10..-38 (cold blue). Bright LED columns, one white tube light at the corridor end, a white floor that catches light, black cable masses.
- CCTV street and junkyard (parts 2-3): B&W fisheye, mean 47-74, p5 12-22, median 36-57, p95 122-192. Fog glow around the lamps.

## Ours (claude/nii-hunt, nii_stills.jpg)
- Corridor 55/15/28/129: OK-ish.
- Security post 47/13/36/115: OK.
- Office 34/14/22/74: needs a brighter practical.
- Assembly hall 15/12/13/19, server 18/12/13/32, stairwell 18/13/16/30, basement 15/12/13/20, 16/12/15/21: FLAT AND MURKY. Lifted grey blacks (p5 12) with nothing bright (p95 < 35). That is the opposite of the film.

## Fix rules
1. Blacks: p5 6-9 (not 12-15). Remove the global ambient lift and get readability from bounce instead.
2. Every view must contain at least one bright practical source or a lit surface: p95 at least 90, ideally 150-210. Use a working tube light at the far end of each corridor, emergency lamps, CRT glow, LED racks, a caged bulb over the breaker, moonlight through the high windows in the assembly hall.
3. Pools of light with dark gaps between them (the robot freezes in the pools and the dark gaps are where it moves). Average mean 20-35 in the hunt zones.
4. Colour by zone: corridors/offices neutral-cool (R-B -2..+3); server hall cold blue (R-B -15..-35); basement warm sodium/tungsten pools (R-B +8..+15) in cold darkness; workshop as LIGHTING_SPEC.md.
5. Matte surfaces, no bloom glare, soft shadows, a little volumetric haze only around the light sources.
