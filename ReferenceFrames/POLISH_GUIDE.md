# NII ZARYA — Polish Guide (research, 2026-12-13)

For the build thread. Unity 6000.3 URP, GTX 1060 Mobile 6 GB target. Based on 78 YouTube videos studied muted through transcripts and frames (full notes with timestamps in `reference/polish/VIDEO_NOTES.md`). It also uses the film measurements already in `reference/LIGHTING_SPEC*.md` and `GRADING_NOTES.md`; this guide replaces `GRADING_NOTES.md` where they differ.
Source tags such as **[FR-ju0J 0:52]** are `channel/video-id timestamp`. The ID list is at the end.

---

## 0. Playtest problems and their fixes

| Playtest problem | Root cause (from the research) | Fix (section) |
|---|---|---|
| Too dark, flat and murky | A lifted grey ambient fills everything, nothing is bright (p95 < 35), and there are no light pools | §1: ambient near-black, light from bounce, one bright practical in every view |
| Looks "cheap" | Default smoothness 0.5 makes everything plastic and reflect the sky; textures are flat; repeats show; edges are sharp | §3: materials, decals, detail maps, trim sheets |
| Props float or clip into walls | Hand placement with no grounding check | §4: ground-snap and penetration validator tool, contact shadows |
| Grey windows | Nothing behind the glass | §4.4: night plate or interior mapping or frosted wired glass, plus a light and rain sound |
| Awkward 3rd-person cutscenes | Breaks the FP immersion; framing is wrong | §6: first-person only, Cinemachine and Timeline recipe |
| Broken robot pose | Bad humanoid avatar, no foot IK, poses never authored | §8: avatar fix, freeze-pose library, IK |
| Idle AI | No director, no teleporting, no sound reactions | §7: SCP-173-style state machine and director |

---

## 1. Lighting (do this BEFORE grading; grading can't fix bad light)

"Horror maps are 90% atmosphere, lighting and sound, 10% assets" **[Dutch-aD5o 0:00]**. Use as few light sources as possible, but make them strong. Contrast tells the player what matters and darkness leaves room for imagination **[Losat-f-Ky 3:09-3:39]**.

### 1.1 Global settings
- **Player > Color Space: Linear** **[ST-OiZX 0:53]**. URP asset: **HDR on**, Grading Mode **HDR**, LUT size 32 **[BR-9tjY 2:57]**.
- **Lighting > Environment**: Source **Color**, RGB **6,7,9** (not 0, not the Skybox) **[WCG-zO2l 0:56-1:11] [CM-xhOk 2:15]**. Intensity multiplier 1. Indoor ambient must be darker than outdoor, so stepping inside feels like stepping into the dark **[LG-MR7a 1:34]**.
- **Environment Reflections**: Source **Custom**, a black cubemap, intensity **0.3** **[WCG-zO2l 1:19]**. A grey or blue tint on everything means the scene is reflecting the sky **[CM-xhOk 12:16-12:46]**.
- **Reflection probes in every room and corridor segment, Box Projection ON**, bounds fitted to the walls, baked **[ST-i6m0 5:34-5:59] [WCG-zO2l 1:41-2:00]**.
- **GI**: bake. Use **Adaptive Probe Volumes** for dynamic objects (robot, pickups). Set URP asset > Light Probe System = APV, add a Global APV with subdivisions 1/3/9/27 m and Bake Probe Volumes. Check with Rendering Debugger > Probe Volumes > Display Probes **[Unity-HCXC 28:35-29:10] [FFS-4plp 7:07]**.
- **Lightmapper**: Progressive GPU. Direct samples 64, indirect 512, environment 256, **bounces 3**, **Indirect Intensity 1.5** (up to 2 if the darks are unreadable) **[AD-OLVv 14:53]**. Lightmap Resolution **20 texels/unit** for corridors and halls, **30** for the workshop. Padding 4. Atlas 2048. Baked AO on (max distance 0.5, indirect 1, direct 0) **[AD-OLVv 8:32-9:34] [ST-i6m0 6:49]**.
- Iterate the bake at resolution 2-4, and do the final bake only at the end **[CM-xhOk 8:03; AD-OLVv 13:18]**.
- Per object, **Scale In Lightmap**: hero props 2-5, big walls 0.5-1 **[ST-i6m0 3:23-3:51]**.
- Ceilings and outer walls: **Cast Shadows = Two Sided** to stop light leaking **[AD-OLVv 11:09]**.
- Lightmap UVs: Generate Lightmap UVs, or a proper UV2 with no overlapping islands **[ST-i6m0 1:42-2:07]**.

### 1.2 Shadows (GTX 1060 budget)
- Limit realtime shadow casting to **2-4 lights near the player**. A point light costs 6 shadow maps, so prefer shadowed **spots** **[Unity-HCXC 14:10, 17:58]**.
- URP asset: Main Light per-pixel. Additional Lights per-pixel, **Shadow Atlas 4096**, per-light shadow res Medium/High. **Soft Shadows quality High** **[Unity-HCXC 18:29]**. Indoors, Max Distance **35 m**, **Cascade count 1-2** **[Unity-HCXC 14:40-15:44]**.
- Bake the GI and fills. Then let only a few Mixed lights cast realtime shadows (RE7 approach) **[HAL-LQqa 13:22-15:53]**. Realtime shadows near the player make the level feel alive **[Sykoo-Cm1q 6:04]**.

### 1.3 Practical lights (use the Filter & Temperature mode on each light)
Rule: **every view must contain one bright practical or a lit surface (p95 ≥ 90, ideally 150-210)**, with pools of light separated by dark gaps. The robot is SEEN in the pools and MOVES in the gaps (see LIGHTING_SPEC_ZONES.md). Put a fake spot every ~10 m, high up, to pick out the path **[EMC-eoCI 14:46]**. Add 1-2 background spots that pick out FORMS; a dark background with no lit forms reads as nothing **[EMC-eoCI 12:45]**.

URP intensities below are the unitless Intensity field, starting points for a 3 m ceiling. Measure afterwards (§2.6).

| Light | Type / angle | Temp (K) | Intensity / Range | Shadows | Notes |
|---|---|---|---|---|---|
| Fluorescent tube (corridor, office) | Spot pointing down, outer 140°, inner 60° | 4300 + filter #EAF5E6 (slight green) | 3-4 / 7 m | Soft, near the player only | Emissive tube mesh (HDR 2.5-4) **with Cast Shadows off**, light placed just below the fixture **[PGD-zxVE 2:00]**. Flicker on a few only. |
| Working tube at a corridor end (focal point) | Spot 140° | 5000 | 5 / 9 m | Baked | The "end of tunnel" pull |
| Emergency lamp (red) | Spot 120° | filter #FF2A1A | 1.5 / 5 m | No | ONE ominous red light per long corridor as a focal point **[PGD-zxVE 2:31]** |
| Caged bulb (basement, breaker) | Point | 2700 | 2.5 / 5 m | Soft, 1 per room | Warm pool in cold dark |
| Sodium lamp (yard, street) | Spot 120° | 2000-2200 | 6 / 14 m | Soft | Fog glow around it |
| Desk lamp (workshop) | Spot 70°, inner 35° | 4000 white | 4 / 4 m | Soft High | The film key light (horror-game.md) |
| CRT / monitor | Rect area (baked) or point 0.6 / 2 m | 8000 + #9FC8FF | 0.6 | No | Faces glow cold |
| Server LEDs | Emissive + 2-3 baked rect lights | 9000 blue | — | — | Hall is cold blue, white floor catches it |
| Moonlight through high windows | Directional or Spot | 8000 | 0.1-0.25 directional | Soft | Coldest temp, low intensity **[Seta-nale 3:38]** |
| Hidden fill under shelves/cabinets | Rect area, baked | 3500 | low | — | No fixture visible **[ST-i6m0 4:43-5:08]** |

**Mix temperatures in one view**: windows slightly blue, interior practicals yellow. It isolates objects and makes interiors feel lonely (Fincher) **[SB-PhT3 7:31]**. Warm light = "safe" spots (the security post), cold = danger, so the player learns the code **[LG-MR7a 6:10]**.

### 1.4 Flashlight (Q)
- Main: Spot, outer **60°**, inner **28°**, range **20 m**, intensity **8**, temp **4500 K** (old Soviet torch: 3200 K and dimmer). Soft shadows ON, near plane 0.1. Add a ring cookie (a soft hotspot with a faint outer ring). It is camera-parented with a small positional lag (lerp 12/s).
- Add a **second, very wide and weak light**: Spot 115°, intensity 0.35, range 6, no shadows. Without it, the area around the beam goes pitch black and it reads as a laser **[LG-MR7a 6:10]**.
- The beam must not see far through fog (§1.5).

### 1.5 Fog and volumetrics
- Lighting > Fog: **Exponential Squared**, colour **#07090C** (near-black, a hint of blue), density **0.035** (corridors) to **0.06** (basement, street) **[Seta-nale 4:08-4:39]**. Never Linear ("boring") **[ith-UsRo 1:07-1:37]**. The idea: a small "bubble" where everything is clear, then the world disappears **[LG-MR7a 2:35-3:06]**.
- Add volumetric shafts ONLY around key practicals (corridor-end tube, sodium lamps, server hall). URP has no built-in volumetrics. Use the free **Unity "Volumetric Fog" URP package (CristianQiu, MIT, GitHub)**: renderer feature + volume override + `VolumetricAdditionalLight` on each chosen light. Raise *scattering* rather than intensity. Keep max steps low on the 1060 **[Inv-Mlpr 0:48-2:20]**. Ground mist only near the player **[LG-MR7a 5:10]**.

### 1.6 SSAO (URP Renderer feature, not a volume override) **[ST-FSat 1:54-2:08]**
Method Interleaved Gradient, Source **Depth Normals**, **Intensity 0.8**, **Radius 0.3**, Falloff 50, **Direct Lighting Strength 0.25**, Blur High, After Opaque off. It grounds objects **[CM-xhOk 15:05]**. Don't overdo it; recessed areas only **[ST-OiZX 2:09]**.

---

## 2. Exposure, tonemapping and COLOR GRADING (salokh's priority)

### 2.1 Principles (consensus across about 25 colour videos)
1. **Correct first, then grade**: white balance, exposure, tonemapper; only then the look **[OH-mam0 0:03-0:56] [FR-ju0J 2:35]**.
2. **Tonemapper: Neutral**, not ACES. ACES crushes and saturates the darks and shifts hues **[Seta-nale 5:12] [OH-mam0 3:33] [BR-9tjY 3:52]**. The "film photograph" look is mostly a gentle toe in the shadows and a soft highlight roll-off, not a tint **[Vic-JIJY 4:46-5:23]**. Heavy tints get hated **[Vic-JIJY 8:02]**.
3. **Horror look = one dominant hue + desaturation + controlled contrast** (The Ring blue, Saw green, Conjuring 2 bleach bypass) **[FR-ju0J 0:26-0:52]**. Desaturate mids and shadows, cool blue-green offset, subdue warm tones except chosen accents, low key, grain **[EF-7vkX 0:00-6:21]**. Blue = cold and isolation, green = decay and sickness **[MI-WdV8 1:18]**.
4. **Reserve colour**: keep the world desaturated so the few saturated things mean something (Fincher's "no-colour colour movie") **[SB-PhT3 2:18-3:20]**. Use **60/30/10**: 60% cold grey-teal, 30% dark brown and olive Soviet paint, 10% accent (emergency red, sodium amber, the robot's red lens ring). It must hold from every view, because the player is the camera **[JD-IG5B 10:44-12:16]**. Little Nightmares does exactly this: blue-grey world, one amber practical, one yellow raincoat **[LN frames]**.
5. **Never crush to black**: "soft, milky shadows". Lift the shadows a touch, pull the highlights in, then a gentle S-curve **[DP--k87 2:03]**. Real darkness loses colour, so the deepest shadows go neutral, not saturated blue (players hated RE4R's blue shadows) **[DZ-cisG 1:32-2:03]**. Leave enough to orient by **[Seta-nale 5:43]**.
6. **Beware contrast stacking**: a chase effect stacked on the grade turned the screen black. Test the effects together **[LG-MR7a 3:38]**.
7. Grade with the materials right. The same profile looks far better on a dirty, reflective, well-lit scene **[ST-OiZX 6:01-6:28]**.

### 2.2 Global Volume "NII_Base" (priority 0) — exact starting values
| Override | Values |
|---|---|
| Tonemapping | **Neutral** |
| White Balance | Temperature **-6**, Tint **+3** (faint green "fluorescent sickness") |
| Color Adjustments | Post Exposure **+0.3** (set by measurement, §2.6), Contrast **+12**, Color Filter white, Hue Shift 0, Saturation **-22** |
| Lift Gamma Gain (use INSTEAD of SMH; more natural, ASC CDL **[BR-9tjY 7:43]**) | Lift: colour toward teal (R 0.97, G 1.0, B 1.03), offset **+0.01** (lifts blacks to about 7/255). Gamma: neutral colour, offset **-0.04**. Gain: very slightly warm (R 1.02, G 1.0, B 0.98), offset **-0.03** (keeps the highlights from clipping **[EF-7vkX 4:28-4:57]**) |
| Color Curves | **Hue vs Sat**: yellow/yellow-green **-35%**, green **-20%**; keep red and orange at 100% (accents) **[EF-7vkX 3:10-4:02] [OH-mam0 9:04]**. **Lum vs Sat**: lowest 15% luminance → saturation ×0.6 (neutral deep shadows) **[DZ-cisG]** |
| Vignette | Intensity **0.24**, Smoothness **0.45**, colour #05070A (near-black blue), Rounded off **[Synty-7YzW 3:54]** |
| Film Grain | Type **Thin1**, Intensity **0.15**, Response **0.8** (keep it low) **[ST-FSat 5:45-6:19] [EF-7vkX 5:23]** |
| Bloom | Threshold **1.1**, Intensity **0.2**, Scatter 0.6, **no dirt texture**. Only real emissives glow **[LG-MR7a 3:38] [BR-9tjY 9:23]**; salokh wants no glare |
| Chromatic Aberration, Lens Distortion, Motion Blur, Depth of Field | **OFF** in gameplay. DoF is only for inspect (§5) |
| Camera | Post Processing ON, **Dithering ON** (fixes banding in dark gradients **[BR-9tjY 11:33-11:59]**), AA **SMAA High** |

### 2.3 Local volumes per zone (Box collider, Blend Distance 2-4 m) **[ST-i6m0 8:06-8:57] [ST-FSat 1:00-1:14]**
| Zone | Overrides on top of the base |
|---|---|
| Corridors / offices | Base only (neutral-cool, R-B -2..+3) |
| Server hall | White Balance Temp **-25**; Saturation **-10**; Split Toning shadows #1E3A5F, highlights #DDEBFF, balance -20 (R-B -15..-35 target) |
| Basement | Temp **+4**; Hue vs Sat orange 110% (sodium/tungsten pools stay warm in the cold dark); Vignette 0.3 |
| Assembly hall | Temp -10; Contrast +16 (moonlight shafts) |
| Security post (safe) | Temp **+8**, Saturation -15 (warm = safe) |
| **CCTV monitor view** (render-texture camera) | Saturation **-100**, Contrast **+30**, Grain Medium 0.5, Lens Distortion **-0.35** (fisheye), Vignette 0.45, plus a scanline/timestamp overlay (film parts 2-3 CCTV look) |
| Street (chapter 2) | Temp -12, fog 0.05, sodium accents saturated |

### 2.4 Dynamic grading (gameplay feedback)
- **Robot proximity** (SCP-173 model): while the robot is frozen within 6 m and in view, lerp a "Dread" volume weight 0→1 over distance. Effects: Vignette +0.1, Saturation -10, a tiny blur, and a slow pulsing FOV zoom (±1.5°, 0.25 Hz) that strengthens closer **[omen-DI0K 6:30]**. Contrast unchanged (§2.1.6).
- **Fake eye adaptation** (URP has no auto-exposure): when entering a bright or dark zone, lerp Post Exposure by ±0.3 over 1.5 s (dark→bright faster) **[OH-6oPL 0:26, 3:17]**.
- **Blackout / generator off**: swap to a "Lights Off" profile (Saturation -35, Post Exposure -0.4, red emergency lights only). The robot gets bolder in this state **[PR-Au7S 3:06]**.

### 2.5 LUT workflow (optional final layer)
1. Finish the volume grade above first. Capture a player-camera screenshot WITH all post on **[JM-Tjhx 2:37]**.
2. Export Unity's neutral LUT strip (URP: matches the URP asset LUT size 32, so a 1024×32 strip).
3. Grade the screenshot in a free editor (Krita, GIMP, Photopea) using **non-destructive adjustment layers only** **[JM-Tjhx 3:03]**. Copy the same layers onto the neutral strip, flatten and save **PNG** **[GS-TYx5 0:26] [KR-djOX 0:26-2:11]**.
4. Import: **Compression None, no mipmaps, Wrap Clamp, Bilinear**. sRGB: verify by assigning the UNEDITED neutral strip first. If the image changes at all, flip the sRGB toggle **[JM-Tjhx 3:56-4:21]**.
5. Add a **Color Lookup** override, Contribution **0.5-0.8**. Use creative LUTs at reduced strength, last in the chain **[FR-ju0J 5:08] [FR-pAh8 16:28] [DP--k87 6:08-6:40]**. A LUT can't add grain or vignette **[FR-pAh8 9:48]**.

### 2.6 Measure, don't eyeball
Use player-camera frames (offscreen render) and measure luminance 0-255. Targets (from LIGHTING_SPEC_ZONES): **hunt zones mean 20-35, p5 6-9, p95 ≥ 90 (150-210 ideal)**. Workshop: mean 63-122. Until Dawn's lighting team measured shadows at about 5-7% and never let them go to 0 **[EMC-eoCI 6:37-7:07, 10:44-11:14]**. Also check on a dark screen in play mode **[LG-MR7a 7:11]**.

---

## 3. Materials and textures (fixes "plain flat textures")

- **Smoothness defaults are the #1 cheap tell.** Set per material: whitewash/plaster **0.15-0.22**; oil-painted lower wall (the Soviet green/blue dado) 0.35-0.45 with grime breakup; concrete 0.05-0.12; brown linoleum 0.35-0.45 with a scuff mask; terrazzo 0.45; painted metal 0.25-0.35; bare worn metal Metallic 1, Smoothness 0.45-0.55 masked; old wood 0.2-0.3; glass 0.9 with a dirt overlay **[CM-xhOk 11:22-12:16] [BR-_LaV 7:37]**. Keep specular low so nothing looks like plastic **[LG-MR7a 1:34]**.
- **Every surface gets Normal + AO (+ Height on floors)**. Use a URP Lit **Detail map** (tiling 4-8×) for close-up breakup **[BR-_LaV 8:38] [Isto-fBQv 3:32-4:02]**.
- **Texel density** consistent: about **512 px/m** for environment, 1024 px/m for hero props **[NLGA-EJcq 3:05]**. A tile that's too big looks off **[HAL-hXRq 27:56]**. Visible repetition (same stain repeating) breaks immersion **[HAL-hXRq 15:11]**: break it with decals, vertex paint and detail maps.
- **Bevels**: sharp 90° wall edges read as cheap. Use baked rounded-edge normals or a trim sheet **[HAL-hXRq 10:58-11:28] [NLGA-EJcq 2:34-3:35]**. Make ONE "NII interior" trim sheet: skirting, door frames, dado line, pipe brackets, cable trays, tile border **[FN-uUJS 3:04-4:37]**.
- **Grime layer**: vertex-colour or height-blended dirt, leaks under windows, wear where hands go (door handles, switches, railings) **[NLGA-EJcq 7:07] [Riot-37LV 11:03-11:34]**.
- **URP Decals** (renderer feature Decal, technique DBuffer, max draw distance 30). Material uses *Shader Graphs/Decal*. **Atlas all decals in one texture, GPU Instancing on** (one draw call) **[Llam-5p8c 4:35-7:39]**. A white fringe means Normal Blend 0 **[ST-9Vzr 4:37-5:08]**. Use: cracks, damp stains, leaks, footprints, scuffs, paper litter, posters, hazard stencils, blob shadows under props. Floors are never clean anywhere: trash, cracks, puddles **[HAL-LQqa 12:21] [CM-xhOk 23:17-24:41]**.
- **Free CC0 sources**: Poly Haven, ambientCG (photoscanned PBR) **[Isto-fBQv 5:35]**. Chernobylite used photogrammetry for believability **[Chern-Rykl 1:44]**. (Poly Haven is blocked from the cloud; download on salokh's PC.)

---

## 4. Set dressing and prop placement (fixes floating, clipping, emptiness)

### 4.1 What real abandoned Soviet institutes feel like
"Sad, empty, silent", with leftovers of the people who worked there **[Chern-Rykl 0:35-1:10]**. Dress with behavioural residue: a chair pulled under a window next to a lamp because someone read there **[GDC-t7Vk 6:04]**; coats on hooks, a mug with a spoon, a 2033 wall calendar, a portrait pale-patch on the wall, a desk drawer left open; a shelf buckled under years of weight **[HAL-LQqa 11:50]**. All clocks stopped at the same time is a cheap, effective story detail **[HAL-hXRq 22:45]**. A bunker or institute must look **undesigned**, "we are actors playing a part" **[GDC-t7Vk 4:56]**.

### 4.2 Placement rules
- **Clutter along walls and in corners**, not in the middle. Scatter pebbles and debris mostly at wall bases (proximity mask), with a few strays toward the middle **[PGD-zxVE 5:02-5:33]**. Fill corners with junk piles **[HAL-LQqa 9:44]**. Reuse the same props many times; RE7 does **[HAL-LQqa 9:44]**.
- **Scale cues** everywhere (chairs, door handles, railings, stairs). Wrong scale kills believability **[Riot-37LV 6:59]**. Props at 100% real size often read too small on screen: scale width and depth up 10-15% and **keep height at 100%** **[GDC-t7Vk 11:58-12:31]**. Stair rise follows the human stride **[GDC-t7Vk 10:22]**.
- One **unique hero variant** where the story happens: a dented wall panel, a bloodied or burned spot **[PGD-zxVE 6:37]**.
- **Landmarks instead of a map**: the red corridor light, a lit Lenin mosaic, the big transformer. Players navigate landmark to landmark **[WG-EKE2 14:11]**.
- Every prop needs a reason ("what is it for, who used it?") **[Riot-37LV 5:58]**.

### 4.3 Validator tool (editor script, run before every build) — so nothing floats or clips again
1. **Ground snap**: for each prop marked `NBProp`, raycast down from its bounds centre. If `bounds.min.y - hit.y > 0.005` → flag or auto-snap (pivot at the bottom of the mesh).
2. **Settle physics in the editor**: temporarily add a Rigidbody, run `Physics.Simulate(0.02f)` ×200 in edit mode, then remove it. Bottles, books and boxes settle naturally (keep a small random yaw).
3. **Penetration check**: `Physics.ComputePenetration` against static colliders. Flag any overlap deeper than 1 cm (props into walls).
4. **Contact grounding**: blob-shadow decal plus SSAO under every floor prop.
5. Output a report list in the Console with Select buttons. Run it in CI or before every build.

### 4.4 Windows (never grey again)
- **Exterior windows**: dirty glass (smoothness 0.85, grime decal), behind it a **night plate**: an unlit quad with a far city or fog panorama, or panel blocks with a few lit windows, emissive 0.2, plus parallax. Add a cold blue spot shining IN (moon or streetlight) and rain or wind audio that gets louder near the window. Visage sells its windows with rain audibly hitting the glass **[HAL-hXRq 2:45]**.
- **Interior/office windows into other rooms**: an **interior mapping** shader in Shader Graph (a cubemap room behind the glass, zero geometry; flatten furniture into the cubemap) **[GDG-dUjN 2:02-6:08]**.
- **Cheapest, authentic Soviet option**: **frosted or wired glass** (roughness high, a slight emissive gradient from a light behind it) or painted-over panes. It's fine anywhere the player can't see far.

---

## 5. Pickup and inspect

- **In-world inspect** (keeps the scene lighting; better than a separate black-background camera for horror): press E. The item lerps over 0.25 s (ease-out) to a socket 0.45 m in front of the camera. The item is parented under a **pivot at its bounds centre** so it rotates around its middle **[CF-_lEZ 2:33]**. While LMB is held, mouse delta x rotates around camera.up and y around camera.right × 100°/s **[CF-_lEZ 3:05-5:07]**. Scroll zooms 0.3-0.6 m.
- During inspect: enable a local "Inspect" volume with **DoF Bokeh focusing on the item** (focus distance = socket distance, aperture 2.8, focal length 50) and Vignette +0.1. Freeze player movement. The robot director **keeps running**, so inspecting is a risk (picking something up can trigger the monster, the Amnesia trope **[PR-Au7S 18:18]**).
- Show a clue or note text and a voice line; RE uses inspection to give clues **[CF-_lEZ 0:00]**. The Code Monkey RenderTexture method is fine for the inventory screen only **[CM-tJ_y 5:38-10:46]**.
- Hold items closer to the face, like people really hold things **[WG-EKE2 7:05]**. No hands (salokh's rule): a small camera dip on pickup plus foley.

---

## 6. Cutscene camera (first-person only)

- **Drop all third-person cutscenes.** FP cutscenes keep the eye height and continuity with gameplay **[RE3 comparison AGFE]**.
- **Tools**: Timeline + Cinemachine 3. A cutscene camera = CinemachineCamera at **eye height 1.65 m**, the **same FOV as gameplay** (or narrower by up to 10% for "compression"). FOV ≈ 15 mm in UE terms; 35 mm is too zoomed **[Eremental-J2J- 2:07-2:37] [HAL-Kn1D 1:39]**.
- **Blend in and out** from the player camera with an EaseInOut blend of 0.6-1.0 s. Start and end exactly at the player's pose so there's no pop **[Eremental-J2J- 14:46-16:29]**.
- **Motion**: slow. Head turns 2-4 s, standing up about 5 s, small angles. Mask hard cuts inside fast motions **[Eremental-J2J- 7:20] [HAL-Kn1D 15:48-16:53]**. Add Cinemachine **Basic Multi Channel Perlin** "handheld_normal_mild", amplitude 0.25, frequency 0.4. End with a 0.5 s idle blend before control returns **[HAL-Kn1D 43:00]**. Never end inside props **[HAL-Kn1D 39:11]**.
- **Robot reveal framing** (film plus Little Nightmares): lower the camera (crouch, fall, or sitting in a chair), look slightly UP, narrow the FOV 5-10° to **compress the corridor so the robot at the far end looms** **[JCVC-E_lv 0:31-2:04]**. Leave lots of dark headroom above it. In the film the robot fills the top of the frame in close-ups and leans INTO the camera **[film sheets]**.
- **Snap-zoom reveal** when entering a key room (Haunting Ground) **[MIN-T4RW 14:29]**.
- **Hand-free actions** (salokh): camera dip 8-12° toward the object over 0.3 s, a hard cut to black for 0.2 s, foley, cut back.

---

## 7. Stalker AI ("freezes when seen, hunts when unseen")

### 7.1 Visibility test (camera-based, robust)
- Use **the camera, not the pawn** **[GDC-jhMf 7:41]**.
- Step 1, frustum: `GeometryUtility.TestPlanesAABB(cameraPlanes, robotBounds)`, plus a margin (expand the bounds 10%).
- Step 2, occlusion: **raycast from the camera to 5 points on the robot** (head, chest, pelvis, each hand). Visible if ANY ray is unobstructed. `Renderer.isVisible` alone is wrong, because it's true behind walls **[volu-y5YU 2:34]**.
- Step 3, darkness rule (optional, makes the light matter): a point counts as seen only if lit above a threshold (sample APV/light-probe luminance plus flashlight cone) OR within 3 m. **The player has to light it to hold it.**
- Blink/eyes-closed (webcam optional): blinking counts as not looking **[omen-DI0K 5:15]**.

### 7.2 State machine (adapted from SCP-173's 248 lines **[omen-DI0K]**, Amnesia: The Bunker **[PR-Au7S]**, Alien: Isolation **[GMTK-9bbh 9:18]**)
| State | Behaviour |
|---|---|
| Dormant | Present and frozen (intro, after a kill, scripted moments) |
| Hunt (unseen) | NavMeshAgent toward the player's **last seen position** (updated while it has LOS **[omen-DI0K 4:30]**). Speed 5.5-7 m/s. **Acceleration 60, angular speed 720** so it snaps into motion **[volu-y5YU 2:04]**. Opens unlocked doors loudly within 12 m **[omen-DI0K 11:00-12:30]** |
| Frozen (seen) | `agent.isStopped = true`, velocity 0. **Animator.speed = 0** freezes it mid-motion **[volu-y5YU 3:06]**, or snap to a freeze pose (§8.3) |
| Reposition (far) | If more than 20 m away and unseen: each second, a 15% chance to **teleport to a hidden waypoint** closest to the player but ≥16 m away and out of LOS **[omen-DI0K 8:43-9:55]**. No idle time ever, and it is never more than a few corridors away **[PR-Au7S 11:13]** |
| Investigate | Hears sprinting, doors, dropped objects, the generator; goes to the noise (Little Nightmares and Bunker noise mechanics **[LN-HIF1 10:58] [PR-Au7S 11:13]**) |
| Kill | Distance < 0.65 m and unseen (it can kill from behind) **[omen-DI0K 13:01]** → attack sequence §8.5 |

**Director / pacing**: guarantee an encounter (seen in the distance, a sound, a moved object) every 60-120 s. Ramp difficulty over time (new abilities as the game goes on, so it seems to "learn" **[GMTK-9bbh 9:18]**). Stay consistent and readable, not random **[GMTK-9bbh 4:53]**. Strike a balance between frustratingly aggressive and so lax the player stops fearing it **[MIN-T4RW 22:58]**. In blackout state: faster, more teleports.

### 7.3 Telegraphing and audio (most of the fear)
- **Movement sound volume = distance moved this frame**, silent when frozen **[omen-DI0K 2:55]**. Use `nb_robot_servo_loop` + `nb_robot_step_*` from the audio pack, 3D, spatial blend 1, logarithmic 1-25 m.
- **Proximity sting** when it's within 3.5 m and more than 60 s since the last encounter **[omen-DI0K 6:30]**.
- **"It moved while you weren't looking" sting**: if it was more than 2.5 m away at the last look and is now under 1.5 m, play a scare sting plus a stronger zoom **[omen-DI0K 7:02]**.
- Rare rattle or servo twitch under 1.5 m (1/700 per frame) **[omen-DI0K 7:02]**. Barks and body language show what it "thinks" **[GMTK-9bbh 3:10]**.
- **CCTV mechanic**: when it spots you, flash 6-10 frames of ITS point of view (Siren sight-jack) **[MIN-T4RW 10:48]**.

---

## 8. Animation (salokh: "all animations are cringe")

### 8.1 The key insight
**Our robot is almost never SEEN moving.** It moves only while unseen. So what the player actually sees is **freeze poses** and **reveal and attack moments**, not locomotion. The film works the same way: the robot is shown motionless in a light pool, head tilted, arms hanging slightly away, knees bent. It leans into the camera, and the movement happens between cuts **[film sheets part3/part4]**. Invest in **10-15 excellent poses**, a great head-snap, and the attack. Locomotion only has to look fine in peripheral glances.

### 8.2 Fix the rig first (the "broken pose" bug)
1. Model FBX: Rig = **Humanoid**, Avatar = Create From This Model, Configure. All bones green. "Not in T-pose" → Pose > Enforce T-Pose **[KI-0o7S 2:07-2:38]**. If legs still twist, set the leg bone rotations to 0,0,0 in Configure so the T-pose is straight **[IGB-PulG 1:02-1:32]**.
2. Each animation FBX (Mixamo: "FBX for Unity, **Without Skin**") is also Humanoid, Create From This Model **[IGB-PulG 0:00-0:31]**.
3. Enable **Foot IK** on the Animator states, so feet stop passing through the floor. Add a per-clip root Y offset if feet float **[KI-0o7S 9:20-9:51]**.
4. Skin weights 4 bones (default) **[iHGD-BEZH 6:20]**.

### 8.3 Freeze-pose library (the most important animation work)
- Author **12-15 static poses** in Blender, or by posing the Humanoid in Unity with the Animation Rigging bone renderer, saved as 1-frame clips. Examples: arm reaching toward the camera; head tilted 25° with torso twisted; mid-stride with the far leg lifted; crouched as if about to pounce; hand on a door frame; standing too close and too still; head turned 120° backward; slumped as if powered down (fake-out).
- **When unseen**, the robot moves. **When it becomes seen**, choose the pose that best matches its velocity or direction, blend in 0.08 s (a servo "snap"), then lock. Every time you look back it's in a *different* pose and closer: the Weeping-Angel classic.
- Head and eye lead: the **head (lens eye) is aimed at the camera** with a **Multi-Aim Constraint** (Animation Rigging; aim axis Z, limits ±70°, weight snaps 0→1 in 0.12 s, which is the creepy "it noticed you" beat) **[iHGD-Wx1s 9:06-11:15]**. Eyes move first; they show intention **[DNA-7dKx 4:52]**. Animate the red LED ring on the lens (dim to bright).
- While seen, it stays **dead still**: no breathing or idle noise. Noise (very flat, stretched, stepped) is only for cutscenes and "dormant" idles **[DNA-7dKx 3:49-4:22]**.

### 8.4 Locomotion that doesn't look cheap
- Keep clips at **mocap quality** (Mixamo or CC0 below) and add a **servo layer**: an override layer on the upper body sampled in **steps of 1/12 s** (animate "on twos") with tiny overshoot noise. The mechanical stutter reads as a robot rather than a person in a suit. Use spring interpolation between poses; linear looks dead **[GDC-LNid 17:34]**.
- **Two Bone IK** feet with raycast foot targets on stairs and debris, so feet never float **[Unity-acMK 3:02-5:04]**. A **Damped Transform** chain on cables and the jaw gives follow-through **[Unity-LVSm 2:03-2:33]**.
- Cinemachine Impulse camera shake for heavy steps when it's near and unseen **[Unity-LVSm 4:36]**.
- Few key poses + IK beat hundreds of hand-made clips **[GDC-LNid 11:17-11:47]**. Act it out: "what is it thinking?" **[DNA-7dKx 3:17]**.

### 8.5 Attack / jumpscare (salokh: the camera yanks toward the robot, the jaw opens wide, it lunges to "eat" you, and it never clips under the camera)
Total 0.9-1.2 s, scripted, not physics:
1. t=0: input locked. Camera **yaw/pitch slerps to the robot's head in 0.12 s** (overshoot 5°, settle 0.08 s). If it's behind you, it's a 180° whip. SCP-173 snaps the camera 80-100° for its neck-snap **[omen-DI0K 13:01]**.
2. The robot is **teleported or parented to a camera-relative anchor**: head 0.55 m in front, at camera height, facing the camera. It never comes closer than 0.35 m, so no clipping. Hide the body below the chest if needed.
3. t=0.12-0.35: **jaw-open clip** (blend 0.15 s), LED flare (emissive ×4), FOV kick 70→60, the **headphones scare sting** (`nb_scare_kill`) peaking here after 0.5 s of near-silence before the attack (silence then a sudden loud sting).
4. t=0.35-0.7: a lunge of 0.3 m toward the camera, camera shake (impulse 0.6), a red-black vignette ramp.
5. **Cut to black at the bite frame** (before contact) and play the crunch audio over black. Cutting before contact hides any intersection.
- 3D models, never 2D image jumpscares **[Sykoo-Cm1q 3:01]**. Trigger only within about 4.5 m and when the player's look-ray actually hits it **[SSD-N2Vp 0:00]**.

### 8.6 Free, license-safe animation sources (checked 2026-12-13)
| Source | License | Use for the robot |
|---|---|---|
| **Mixamo** (Adobe ID) | Royalty-free for commercial games, no credit needed; raw files can't be redistributed **(Adobe Mixamo FAQ)** | Search terms: "Zombie Walk", "Zombie Running", "Zombie Scream", "Zombie Attack", "Zombie Biting", "Zombie Neck Bite", "Zombie Stand Up", "Mutant Walking", "Mutant Run", "Mutant Roaring", "Mutant Swiping", "Sneak Walk", "Crouched Walking", "Sitting Idle", "Sit To Stand", "Standing Up", "Crawling", "Look Around", "Head Hit" (twitch). Slow the walks 0.7-0.85× and add the servo layer. Check names in the Mixamo search; Adobe renames clips occasionally |
| **Quaternius Universal Animation Library 1 + 2** | **CC0** | 130+ clips on one humanoid rig including **zombie locomotion** (UAL2), crouch, idles. Mixamo-rig compatible (quaternius.com/packs/universalanimationlibrary2.html) |
| **CMU mocap** (FBX conversion, rancidmilk on itch.io) | CMU says free for any use, incl. commercial | 2000+ raw clips. The jitter suits creepy motion; good for "broken" stand-ups and stumbles |
| Bandai Namco Research Motion Dataset 1+2 | **CC BY-NC 4.0** (non-commercial) | Has "giant", "old", "tired", "not confident" walk styles. **Only if the game is never sold or used for prize money; salokh plans a competition, so AVOID unless confirmed** **[GFS-_G4C 2:03-7:41]** |
| Own poses (Blender) | Ours | The freeze-pose library and attack (§8.3, §8.5). Most important |

---

## 9. Little Nightmares takeaways (salokh asked; it was made in Unity)
- Premise: a world told by a child, everything **out-sized** for the hero, a dollhouse view **[LN-HIF1 4:20]**. For us, make the NII rooms tall (3.5-4.5 m ceilings in halls), with oversized Soviet machinery and doors.
- Camera low, looking up; the hero small in the frame with 90% dark vertical space; a compressed lens makes the far monster loom **[JCVC-E_lv]** (see §6 reveal framing).
- Colour: blue-grey world, ONE warm practical per view, ONE saturated accent; pools of light with dark gaps; heavy soft vignette; never pure black **[LN frames, reference/polish/little_nightmares_frames.jpg]**.
- Enemies defined by their obsession and routine (the Chef) **[LN-HIF1 7:11]**. Give the robot a "task" it returns to (rebuilding something with cables, as in the film), so it's not just a chaser.
- Noise is a mechanic; environment audio explains the world; minimal narrative open to interpretation **[LN-HIF1 10:58, 16:36, 19:16]**.

## 10. Film series (LIGHTS ARE OFF) — ideas only, never copy
One bright practical per shot plus readable darks (p95 high, p5 5-10); a cold blue server hall with a white floor; a B&W fisheye CCTV exterior; the robot mostly still, leaning in, cables trailing. Its voice is calm and poetic, which is creepier than screaming **[LAO-lnDP transcript]**. Our robot stays the approved original design (porcelain mask, one lens eye, metal jaw).

## 11. Priority order for the build thread
1. Materials smoothness pass, decals, validator tool (§3, §4.3). Biggest "cheap" fix per hour.
2. Lighting rebuild per zone, then bake + APV, then measure (§1, §2.6).
3. Base volume + zone volumes + dithering (§2.2-2.3).
4. AI state machine + audio telegraphs (§7).
5. Rig fix + freeze-pose library + head aim + attack sequence (§8).
6. Windows, inspect, FP cutscenes (§4.4, §5, §6).
7. Optional LUT (§2.5), volumetrics on key lights (§1.5).

---

## Video ID key (78 studied; notes and timestamps in reference/polish/VIDEO_NOTES.md)
Colour and post: FSatHq-i3Qo (ST-FSat, SpeedTutor), OiZXAsn5BWo (ST-OiZX), mam0E4krl2Q (OH-mam0, Omar Hidoussi), TYx5SgEGemc (GS-TYx5, Giant Sloth), djOXI8J3lzU (KR-djOX, Kronnect), TjhxYow6pJQ (JM-Tjhx, Jan Mentzel), 9tjYz6Ab0oc (BR-9tjY, Brackeys), ju0J81CkiKM (FR-ju0J, Film Riot), -7vkXsOjT2c (EF-7vkX, Ebb Friday), WdV8eYtw1LI (MI-WdV8, Myers Ivey), sZqdVeyj2gQ (Craftreactor), 7YzWexOAggc (Synty-7YzW), xhOkkGbL3mY (CM-xhOk, Code Monkey), 6oPLQbfhJfE (OH-6oPL), UsRoPHZR0RM (ith-UsRo, ithappy), pAh83khT1no (FR-pAh8), -k87m157X4I (DP--k87, Dante Pascarella), JIJYzFEITX8 (Vic-JIJY), -Oj0eD-IyU0 (HorrorQueenCosplay), IG5BIAaBwdE (JD-IG5B, Juniper Dev), PhT3fY-AXlU (SB-PhT3, StudioBinder), cisG3ok_Ec0 (DZ-cisG), J1aU-zZ6ACs (FujiCinema), YrvhyTnqT8k (BudGames), HCXCmHgV7Sk (Unity-HCXC).
Lighting: zO2l0Fy7yDw (WCG-zO2l, Weird Chicken), i0DrXqPvYjE (Gueru Dev), naleCT1D684 (Seta-nale), eoCIgOf5z6w (EMC-eoCI, EMC3D/Until Dawn), aD5om7T77kk (Dutch-aD5o), 4plpXdjWgOI (FFS-4plp), OLVvQlepNOI (AD-OLVv, AnanDEV), Mlpr9jpdPw8 (Inv-Mlpr, Invelord), K7SJ3LxWw9U (Pirani Dev), MR7aLeYlWnA (LG-MR7a, LuminatiGames), i6m0RVHyaWQ (ST-i6m0).
Environment: Cm1qkh4Y91E (Sykoo-Cm1q), LQqavNEd3zQ (HAL-LQqa, HALbot RE7), zxVE6uyBEHs (PGD-zxVE, Polygonflow), EJcqhvylH50 (NLGA-EJcq, TLOU), 37LVhP15zGw (Riot-37LV), t7VkrExQwSo (GDC-t7Vk), hXRq6cLMqR0 (HAL-hXRq, Visage), f-KyTXSM9Co (Losat-f-Ky, Outlast 2), Au7SlnIrh6M (PR-Au7S, Amnesia Bunker), uUJShalzWy8 (FN-uUJS, FlippedNormals), 9Vzr7VE7ChA (ST-9Vzr), 5p8cKIu3P_8 (Llam-5p8c, LlamAcademy), dUjNoIxQXAA (GDG-dUjN, Game Dev Guide), _LaVvGlkBDs (BR-_LaV), fBQvL5YR3eg (Isto-fBQv), EKE2K0wyvZo (WG-EKE2, Wishbone), ZnKKuWJkQ-8 (Thafnine), Ryklufign1o (Chern-Rykl, Chernobylite), JVTWbRMHYeY (Devilish Inks).
Inspect and cutscenes: _lEZ4PBw3Co (CF-_lEZ, CodeFriend), tJ_ycboPFmY (CM-tJ_y), Kn1DyYzEX4M (HAL-Kn1D), AGFEIOxJ66g (RE3 comparison), J2J-y2Hsu_g (Eremental-J2J-).
AI: y5YULelL2hI (volu-y5YU), DI0KSkcrntU (omen-DI0K, SCP-173 code), 9bbhJi0NBkk (GMTK-9bbh), T4RWcPWXTs4 (MIN-T4RW, MINMOMINMO), jhMf4oBbc1s (GDC-jhMf, Game Dev Cave), N2Vpm1_mJOE (SSD-N2Vp).
Animation: _G4ConhzI4k (GFS-_G4C, Gamefromscratch), 0o7SzYSsR-o (KI-0o7S, Kevin Iglesias), PulGgGded0c (IGB-PulG), BEZHVYk6Fa4 (iHGD-BEZH), Wx1s3CJ8NHw (iHGD-Wx1s), acMK93A-FSY (Unity-acMK), LVSmp0zW8pY (Unity-LVSm), LNidsMesxSE (GDC-LNid, David Rosen), 7dKxq7KWQAs (DNA-7dKx, DemNikoArt).
Little Nightmares: HIF1OiV_j0Y (LN-HIF1, EGX dev talk), E_lvtSEnodQ (JCVC-E_lv), UJ6Jcftf-c4 (frames).
Film: 6nEfAb5q84o, lnDP902qeqw (transcripts), S0x2llxEAjk, Xd2E7_JAZZQ, yDA-A1jWswo (no speech; frame sheets in reference/series/).
