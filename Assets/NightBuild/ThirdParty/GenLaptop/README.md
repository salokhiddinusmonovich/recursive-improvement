# GenLaptop

A dark space-grey ultrabook, built fully procedurally in Blender 5.3 (no downloaded assets).
The build scripts are in `~/Документы/AssetJobs/laptop/` (`layout.py`, `make_textures.py`, `build_laptop.py`).

## Size and scale
- 1 unit = 1 m. The FBX was exported with "FBX Units Scale" and apply_unit_scale, so it imports at real size (Scale Factor 1).
- Base: 0.32 x 0.22 x 0.016 m (rubber feet included). Lid: 0.32 x 0.214 x 0.007 m, open 110 degrees.
- Overall height with the lid open: about 0.218 m.
- Total: about 15.7k triangles (Keycaps 13.9k, Base 0.9k, Lid 0.6k, Hinge 0.4k, Screen 2).

## Objects (flat hierarchy; Unity puts them under a `GenLaptop` root)
| Object  | Material(s)                 | Pivot |
|---------|-----------------------------|-------|
| Base    | M_LaptopBody                | bottom centre of the laptop (0,0,0) |
| Keycaps | M_Keycaps                   | (0,0,0) |
| Hinge   | M_LaptopBody                | (0,0,0) |
| Lid     | M_LaptopBody, M_Bezel       | hinge axis |
| **Screen** | M_Screen                 | hinge axis (same as Lid) |

- **`Screen`** is a single quad with its own clean 0..1 UV: (0,0) is bottom-left and (1,1) is top-right, seen from the front. Aspect is 16:10 (0.300 x 0.1875 m). It sits 0.25 mm in front of the bezel. Assign your terminal texture or RenderTexture to `M_Screen`, for example as an emissive map.
- Lid and Screen share the same pivot on the hinge axis, with no rotation. To open or close the lid, rotate both around their local X axis (or parent Screen to Lid in Unity).

## Axes
- In Blender the front edge (keyboard and touchpad side) faces -Y and up is +Z.
- Export used the default axes (forward -Z, up Y) with "Apply Transform" (bake_space_transform), so every object imports with zero rotation and scale 1.
- In Unity the user's side and the screen face +Z, and the hinge is at -Z. The laptop rests on y = 0.

## Materials and textures (`Textures/`)
| Material     | BaseColor (sRGB)            | Normal (OpenGL)          | MetallicSmoothness (R=metal, A=smooth) | Size |
|--------------|-----------------------------|--------------------------|-----------------------------------------|------|
| M_LaptopBody | T_LaptopBody_BaseColor.png  | T_LaptopBody_Normal.png  | T_LaptopBody_MetallicSmoothness.png     | 4096 |
| M_Keycaps    | T_Keycaps_BaseColor.png     | T_Keycaps_Normal.png     | T_Keycaps_MetallicSmoothness.png        | 4096x2048 |
| M_Bezel      | T_Bezel_BaseColor.png       | T_Bezel_Normal.png       | T_Bezel_MetallicSmoothness.png          | 1024 |
| M_Screen     | none (dark glossy glass; supply your own) | | | |

URP/Lit setup: Workflow Metallic, Smoothness Source = Metallic Alpha. Put the MetallicSmoothness PNG in the Metallic Map slot and the BaseColor in Base Map. Set the `_Normal` textures to Texture Type "Normal map". The FBX only references BaseColor and Normal, so assign the MetallicSmoothness maps by hand.

The textures include: QWERTY legends on the keycaps (function row and arrows included), key holes in the deck, a touchpad with a diamond-cut chamfer, speaker grilles, bottom vents, screws and rubber feet, a webcam on the bezel, and wear in the smoothness maps (scratches, fingerprints, palm-rest grease, shiny worn keys).
