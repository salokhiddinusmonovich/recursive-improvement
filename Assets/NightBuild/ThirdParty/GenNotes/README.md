# GenNotes – obsessive sticky-note wall

Procedurally generated (Python/PIL/numpy + Blender 5.3). All handwriting is drawn as
jittered single-stroke polylines (wobbled block letters, illegible cursive scribbles,
sketches of a robot arm, graphs, eyes, tally marks, crossed-out lines). No fonts used.

## Files
| File | Notes |
|---|---|
| `GenNotes.fbx` | Mesh `GenNotes`, one material `M_Notes`, ~31k tris, UVs 0..1 over whole sheet |
| `GenNotes_Albedo.png` | 4096x2048 RGBA, sRGB. Alpha = 0 where there is no paper |
| `GenNotes_Normal.png` | 4096x2048 tangent-space normal, OpenGL/Unity convention (+Y up). Import as *Normal map* |
| `README.md` | this file |

Generator scripts (not part of the asset): `~/Документы/AssetJobs/notes/`
(`gen_notes.py` -> textures, `prep_mesh_heights.py`, `build_blend.py` -> FBX + check renders `check_full.png`, `check_close.png`, scene `GenNotes_check.blend`).

## Size / content
- Covers **2.4 m x 1.2 m** (texture 1706 px/m, ~0.59 mm/px).
- 300+ sticky notes (76 mm, yellow / pink / light blue / green / few orange), 9 index cards,
  3 printed sheets (A5/A4) and 2 graph-paper pages with masking-tape pieces.
- Mesh is flat at **0.5 mm** in front of its pivot plane; curled notes are displaced
  **1–6 mm** further off the wall. Pivot = centre of the sheet.

## Facing
- In Blender: sheet lies in the XZ plane, front face normal = **-Y** (you see the front in Blender's Front view, numpad 1).
- Exported with Forward -Z / Up Y, *Apply Transform* (baked). In Unity the front face points
  along the object's local **+Z**, X = right, Y = up, rotation (0,0,0), scale 1.
  A default Unity camera looks along +Z, so rotate the object **Y 180°** to face it,
  or simply align its +Z with the wall's outward normal.
- Single-sided. Place the object flush on the wall surface (the 0.5 mm offset prevents z-fighting).

## Material setup (URP Lit)
- Surface Type **Opaque**, **Alpha Clipping ON**, threshold **0.5** (cutout).
  Albedo alpha is hard (255) inside paper, soft fringe only below 0.5; RGB is bled outward
  so mipmaps don't produce dark halos.
- Base Map: `GenNotes_Albedo.png` (sRGB, *Alpha Is Transparency* optional, keep mipmaps).
- Normal Map: `GenNotes_Normal.png`, strength ~1. Contains paper fibre, sheet edges/overlaps and
  fold lines only; the low-frequency curl is in the geometry.
- Smoothness ~0.15 (paper), Metallic 0. Cast shadows ON (curled corners cast small shadows).
- Recommended max texture size 4096 (2048 is acceptable for distant use; text becomes mush).
