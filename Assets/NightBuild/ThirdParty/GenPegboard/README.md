# GenPegboard / GenWorkbench

Procedural workshop wall unit and workbench, built with Blender 5.3 Python
(source scripts in `~/Документы/AssetJobs/pegboard/`: `make_textures.py`, `convert_ph.py`, `build.py`).
Some props are CC0 Poly Haven models from `../PolyHaven/` (pliers, screwdrivers_02, spray_paint_bottles,
retro_multimeter, adjustable_wrench, measuring_tape_01, bench_vice_01, metal_toolbox). They are baked into the FBX meshes.

Check render: `GenPegboard_check.png`. It shows the board on the wall with its bottom edge at 1.0 m, behind the bench.

## Export / import
- FBX binary, unit scale 1 (FBX UnitScaleFactor 100 cm), forward -Z, up Y, "Apply Transform" on. Units are metres in Blender.
  In Unity, leave **Convert Units** on and **Scale Factor** at 1. The models come in at real size with scale (1,1,1).
- **Facing:** the front of both models faces **-Y in Blender** (you see it in Blender's Front view). In Unity it faces **+Z**,
  so a camera at +Z looking toward -Z sees the front.
- Smoothing comes from per-face normals (sharp edges split). Mesh polygons are quads and triangles, so tangents export.

## A) GenPegboard.fbx (31.0k tris)
| | |
|---|---|
| Size | 1.200 m wide (X) x 0.800 m tall x 0.028 m deep (6 mm hardboard + 20 mm battens). Tools stick out up to 0.13 m. |
| Origin | Bottom centre of the **back face**. This is the wall plane: the back of the battens. The board's bottom edge is at local Y=0 (Unity). |
| Board | Front face 26 mm in front of the wall. Holes are on a 25 mm grid, 6.6 mm diameter, 48 x 32 holes, with the first hole 12.5 mm in from the left and bottom edges. |
| Meshes | `GenPegboard_Board` (board, 2 horizontal pine battens, 8 screw heads) and `GenPegboard_Tools` |

Tools (18) on wire hooks that go into the holes: 5 screwdrivers in a steel rack (3 procedural, 2 from Poly Haven), a claw hammer on two hooks,
4 combination wrenches (10/13/17/19 mm), pliers (Poly Haven), red diagonal wire cutters, a soldering iron on two hooks with its cord
over a third hook and the plug hanging down, a coil of copper wire, a roll of black electrical tape and a roll of masking tape,
and 3 spray cans (Poly Haven) on a pine shelf held by two wire brackets.

Holes are **alpha cut-outs**: the alpha of `GP_Hardboard_BaseColor`. In URP Lit, turn on **Alpha Clipping** (threshold 0.5) on
`GP_Hardboard`. Without clipping the holes still read as dark dots. The board tiles UVs every 0.4 m, and the hooks line up with the hole centres.

## B) GenWorkbench.fbx (44.3k tris)
| | |
|---|---|
| Size | 1.600 m (X) x 0.700 m (depth) x 0.900 m high (top surface). Props reach 1.12 m (multimeter handle). The vice overhangs the front-left corner by about 5 cm. |
| Origin | Floor centre, below the middle of the bench. Back edge at local depth +0.35 m (Blender +Y, Unity -Z). Put the back against the wall and the pegboard sits right above it. |
| Meshes | `GenWorkbench_Bench` (60 mm butcher-block top, 80 mm legs, rails, slatted lower shelf at 0.218 m, bolt heads) and `GenWorkbench_Props` |

Props: a green A2 self-healing mat (594 x 420 mm, printed 10/50 mm grid and numbers, knife marks), a servo with horn and a 3-wire lead,
2 populated PCBs, a precision screwdriver, about 11 screws, a small coil of red/green hookup wire, a multimeter with leads, an adjustable wrench,
a tape measure, a bench vice (all Poly Haven where named), and a metal toolbox on the lower shelf.
The bench top has a unique UV atlas with a worn work zone, scratches, dents, burn marks (soldering), oil stains, coffee rings, paint spots and pen marks.

## Materials and textures (`Textures/`)
Every material has 3 PNGs: `<Name>_BaseColor.png` (sRGB), `<Name>_Normal.png` (OpenGL / +Y, set Texture Type = Normal map),
and `<Name>_MetallicSmoothness.png` (R = metallic, A = smoothness, linear; untick sRGB). Plug that map into URP Lit Metallic Map
with Smoothness Source = Metallic Alpha. Unity's FBX auto-material only picks up BaseColor (and maybe Normal), so set up the rest by hand.

| Material | Used on | Texture size |
|---|---|---|
| GP_Hardboard | pegboard (BaseColor has the hole alpha) | 2048, tiles every 0.4 m |
| NB_PineWood | battens, spray shelf, bench legs, rails, shelf slats | 1024, tiles every ~0.29 m |
| GP_ToolPalette | all procedural tools, hooks, screws, servo, PCB parts (4x4 swatch atlas: chrome, dark steel, red, yellow, blue, rubber, orange, copper, zinc, hickory, black plastic, white plastic, masking paper, brass, green wire, rusty steel) | 1024 |
| WB_ButcherBlock | bench top (unique atlas: top, edges, end grain, underside) | 2048 |
| WB_CuttingMat | cutting mat | 2048 |
| WB_Electronics | PCB boards (green and blue) | 1024 |
| PH_pliers, PH_screwdrivers_02, PH_spray_paint_bottles, PH_spray_paint_bottles_dirty | Poly Haven pegboard props | 1024 |
| PH_retro_multimeter, PH_adjustable_wrench, PH_measuring_tape_01, PH_bench_vice_01, PH_metal_toolbox | Poly Haven bench props | 1024 |
| PH_retro_multimeter_glass | multimeter dial glass: no textures; make it a URP Lit Transparent material, smoothness 0.95, alpha around 0.15 | - |

Pegboard materials: GP_Hardboard, NB_PineWood, GP_ToolPalette, PH_screwdrivers_02, PH_pliers, PH_spray_paint_bottles, PH_spray_paint_bottles_dirty.
Workbench materials: WB_ButcherBlock, NB_PineWood, GP_ToolPalette, WB_CuttingMat, WB_Electronics, PH_retro_multimeter, PH_retro_multimeter_glass,
PH_adjustable_wrench, PH_measuring_tape_01, PH_bench_vice_01, PH_metal_toolbox.
