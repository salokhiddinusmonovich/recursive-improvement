# Credits

## Poly Haven (CC0 1.0, public domain)

Models and textures from [Poly Haven](https://polyhaven.com), licensed [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). No credit is required; listed for reference. Files are under `Assets/NightBuild/ThirdParty/PolyHaven/`, downloaded at 1k resolution (glTF for models, JPG for textures).

| Asset | Type | Source |
|---|---|---|
| metal_office_desk | model | https://polyhaven.com/a/metal_office_desk |
| desk_lamp_arm_01 | model | https://polyhaven.com/a/desk_lamp_arm_01 |
| classic_laptop | model | https://polyhaven.com/a/classic_laptop |
| steel_frame_shelves_01 | model | https://polyhaven.com/a/steel_frame_shelves_01 |
| metal_tool_chest | model | https://polyhaven.com/a/metal_tool_chest |
| cardboard_box_01 | model | https://polyhaven.com/a/cardboard_box_01 |
| plastic_crate_01 | model | https://polyhaven.com/a/plastic_crate_01 |
| screwdrivers_02 | model | https://polyhaven.com/a/screwdrivers_02 |
| retro_multimeter | model | https://polyhaven.com/a/retro_multimeter |
| office_notepads | model | https://polyhaven.com/a/office_notepads |
| WoodenTable_03 | model | https://polyhaven.com/a/WoodenTable_03 |
| bench_vice_01 | model | https://polyhaven.com/a/bench_vice_01 |
| Drill_01 | model | https://polyhaven.com/a/Drill_01 |
| handsaw_wood | model | https://polyhaven.com/a/handsaw_wood |
| pliers | model | https://polyhaven.com/a/pliers |
| adjustable_wrench | model | https://polyhaven.com/a/adjustable_wrench |
| measuring_tape_01 | model | https://polyhaven.com/a/measuring_tape_01 |
| metal_toolbox | model | https://polyhaven.com/a/metal_toolbox |
| tool_cart | model | https://polyhaven.com/a/tool_cart |
| metal_trash_can | model | https://polyhaven.com/a/metal_trash_can |
| metal_stool_01 | model | https://polyhaven.com/a/metal_stool_01 |
| ladder_sectioned_01 | model | https://polyhaven.com/a/ladder_sectioned_01 |
| old_tyre | model | https://polyhaven.com/a/old_tyre |
| metal_jerrycan | model | https://polyhaven.com/a/metal_jerrycan |
| spray_paint_bottles | model | https://polyhaven.com/a/spray_paint_bottles |
| can_rusted | model | https://polyhaven.com/a/can_rusted |
| vintage_radio_transceiver | model | https://polyhaven.com/a/vintage_radio_transceiver |
| portable_cassette_player | model | https://polyhaven.com/a/portable_cassette_player |
| hanging_industrial_lamp | model | https://polyhaven.com/a/hanging_industrial_lamp |
| trashbag | model | https://polyhaven.com/a/trashbag |
| garage_floor | texture | https://polyhaven.com/a/garage_floor |
| dirty_concrete | texture | https://polyhaven.com/a/dirty_concrete |

## Street, round 3 (Tashkent 2040)

- Abandoned vehicles (sedan_rust, hatch_wheelless, sedan_burned, van_rust, truck_cabover, bus_dead): modelled procedurally in headless Blender for this project, no third-party models. Textures combined from Poly Haven CC0 sets rust_coarse_01 (Dimitrios Savva, Rico Cilliers), rusty_metal_02, green_metal_rust, burned_ground_01 (Rob Tuytel), weathered_planks (Dario Barresi, Dimitrios Savva). See Assets/NightBuild/ThirdParty/Street/Vehicles/SOURCES.md.
- Driverless bus, 2040 cars, van, drone, scooters, TV tower / skyline silhouettes, crows, dog, factory doors: generated in code (NBStreetStory.cs).
- Posters, signs, newspapers, notices, mosaic, mural, screen textures: generated in code (Tools/street/gen_textures.py), original text and designs.
- ZARYA-UY home robots (standing and seated) and the 2040 driverless bus (shell, livery, interior, wheels): modelled procedurally in headless Blender for this project, original designs, textures baked from procedural node graphs (Tools/street/blender/zarya.py, bus2040.py). Lights, LED face bar, folding doors and cracked glass added in code (NBStreetBus.cs).
- Bus 2040 announcements (Uzbek): ElevenLabs text-to-speech recordings supplied by the project owner, band-passed to sound like a PA speaker (Resources/Voice/uz/bus).
- Crow recording by Jonathan Shaw (InspectorJ), freesound.org/people/InspectorJ/sounds/418262/, CC BY 3.0, modified (nb_os_crow_caw_03, nb_os_crows_takeoff_*).
- "Rat Scurry" by Alex Kingsley (@alexyquest), freesound.org/people/alexyquest42/sounds/630473/, CC BY 4.0, modified (nb_os_rats_scurry_*).

## UNIT-7 robot

- `Assets/NightBuild/ThirdParty/UNIT7/` — sculpted, rigged and textured for this project in Blender by script (`~/Документы/UNIT7_Blender`). Original work, no third-party assets.

## The engineer (player body and hands)

- Built with MakeHuman / MPFB2 for Blender (https://static.makehumancommunity.org, https://extensions.blender.org/add-ons/mpfb/) from the "MakeHuman system assets" pack: base body, young_asian_male skin, eyes, eyebrow006, eyelashes02, short02 hair, male_worksuit01 overalls, shoes06. Assets and exported models: CC0 1.0. Rig: MPFB "game_engine". Walking and idle are procedural (NBEngineer.cs).
- First-person hand actions (pick up, button/fuse, key, robot eye install) are retargeted from motion capture by `Tools/fpclips/bake.py`:
  - Universal Animation Library 1 and 2 by Quaternius (quaternius.com), CC0 1.0: PickUp_Table, Interact, Fixing_Kneeling, Walk_Carry_Loop, Chest_Open.
  - Mixamo (mixamo.com) animations by Adobe, used under the Mixamo terms (royalty-free in games; raw files not redistributed, so the baked data is kept out of git): Picking Up Object, Button Pushing, Pulling Lever, Opening A Lid, Putting Down, Box Idle, Working On Device, Texting While Standing (tablet hold).
  - First-person arms: "First Person arms" by DJMaesen (@bumstrum), https://sketchfab.com/3d-models/first-person-arms-e3c42c05b22944e5839deb8e003f0987, licensed CC BY 4.0. Textures resized and the roughness map converted; rig driven by NBEngineer.

- Street ZARYA-UY v3 (`Tools/street/blender/zarya_mh.py`, `zarya_anim.py`): the MakeHuman / MPFB2 default human base (CC0 1.0) reshaped into a mannequin shell in headless Blender; the run, door-breach, hammer and idle animations are keyframed procedurally in the same script. Output models CC0.

## Voices

- UNIT-7 (EN/RU/UZ): Microsoft Edge neural voices (en-US-ChristopherNeural, ru-RU-DmitryNeural, uz-UZ-SardorNeural) via the free `edge-tts` tool, then our own processing (pitch down, metallic ring-mod, whispered double, small metallic room). Note: the redistribution terms of Edge TTS output are unclear; replace before any commercial release.
- The engineer (placeholder until the ElevenLabs recordings arrive): Piper offline voices en_US-joe-medium and ru_RU-dmitri-medium (https://huggingface.co/rhasspy/piper-voices, licences per model card), Uzbek via edge-tts uz-UZ-SardorNeural, with a small room reverb.
- Any line still missing falls back to eSpeak NG (https://github.com/espeak-ng/espeak-ng, GPL-3.0 program; the generated audio is ours).

## Fonts

- DejaVu Sans Mono (`Assets/NightBuild/Resources/NBMono.ttf`), DejaVu fonts license (Bitstream Vera derived, free to redistribute). Full text in `Assets/NightBuild/Resources/NBMono-LICENSE.txt`. https://dejavu-fonts.github.io

- Street signs, posters and notices are rendered into their textures by `Tools/street/gen_textures.py` with:
  - Nimbus Sans Narrow (URW base35, AGPL-3.0 with font exception; embedding in images is unrestricted), https://github.com/ArtifexSoftware/urw-base35-fonts
  - DejaVu Serif Condensed (newspapers, typed notices), DejaVu fonts license.
  - URW Z003 (hand-written notes), URW base35, AGPL-3.0 with font exception.

## Packages

- glTFast (com.unity.cloud.gltfast), Unity Technologies, Apache 2.0.
