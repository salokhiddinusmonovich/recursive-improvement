# GenFacility (procedural, Blender 5.3 via bpy) — NII ZARYA facility props

Made from scratch by the scripts in `Tools/facility/` (CC0, ours). 1 unit = 1 m, FBX -Z forward / Y up, Apply Transform:
Unity (x, y, z) = (-bx, bz, -by). Placed by `Editor/NBFacility.cs` through `NBGen.Place` (keepPivot).

| FBX | Pivot | Tris | Notes |
|---|---|---|---|
| `SovietWindow.fbx` | opening bottom-centre on the wall centre plane; room side = Unity -Z | ~5.1k | 1.5 x 1.4 m opening, double sashes (outer at z +0.062, inner at z -0.052), fortochka, sill, tin drip. Panes `Glass_Out_*` / `Glass_In_*` (UV 0-1 each) |
| `CRTMonitor.fbx` | bottom centre; screen faces Unity -Z | ~3.3k | steel CCTV monitor; curved face `CCTVScreen` (UV 0-1) gets the camera feed |
| `ServerCables.fbx` | institute world origin (authored in place) | ~62k | tray bundles, rack drops, feed cables, UNIT-7's nest around the core at (70.2, 0.4, 3.2) |
| `BeltConveyor10.fbx` | floor under the centre; runs along Unity x | ~6.6k | C-channel frame, belt round drums, idlers, legs + bracing, motor/gearbox drive, yellow rails |
| `RobotFrame_*.fbx` | bounds | 14k each | half-built UNIT-7 cut from `ThirdParty/UNIT7/UNIT7.fbx` (Headless, OneArm, Torso, NoShins), decimated; uses UNIT7_Atlas_Albedo.mat |
| `HoistBlock.fbx` | rope attach (top of block) | ~1.3k | yellow electric-hoist block + hook; `HoistRope` is 1 m tall, stretched in code |
| `AssemblyStand.fbx` | floor centre | ~1.5k | machine-green floor jig, hazard-striped base, clamp pads at 1.3 m |
| `PalletRackBay.fbx` / `PalletRackEnd.fbx` | upright at origin, bay runs along Blender +X (yaw 180 in Unity for +x) | ~5.1k / 0.8k | 4 m blue uprights with bracing, orange beams, plywood decks at 0.17/1.32/2.47/3.62 |
| `Locker.fbx` | floor centre; door faces Unity -Z (yaw 180 inside InstLocker) | ~1.3k | hollow steel locker, see-through louvers, padlock |
| `FireCabinet.fbx` | bottom centre on the wall face; faces Unity -Z | ~1.3k | red hose cabinet, glass window, reel, label "YONG'IN KRANI / YK-12" |
| `Radiator_MS140.fbx` | floor point under the centre, back = wall face (pipes end at z 0); room side = Unity -Z | ~5.5k | 8-section MS-140 cast iron, supply/return pipes into the wall on the +x end |

Exterior: `Textures/T_WinExt_Far/Mid/Near.png` (2048x1024, rendered by `city.py` + `post.py`), shown by `Shaders/NBWindowExterior.shader`
on the `WinExterior` card 0.45 m outside each window (unlit, no shadows).

| Material | BaseColor | Normal | MS | Notes |
|---|---|---|---|---|
| M_WinPaint | T_WinPaint_BaseColor | T_WinPaint_Normal | T_WinPaint_MS | yellowed enamel, chipped to grey wood, AO grime, dust on top |
| M_CRTCase | T_CRTCase_BaseColor | T_CRTCase_Normal | T_CRTCase_MS | hammer-tone grey paint, chips, scratches, dust |
| M_CRTBezel | T_CRTBezel_BaseColor | T_CRTBezel_Normal | T_CRTBezel_MS | black plastic bezel, knobs, cable |
| M_CableBlack | T_CableBlack_BaseColor | T_Cable_Normal | T_Cable_MS | tiling rubber |
| M_CableGrey | T_CableGrey_BaseColor | T_Cable_Normal | T_Cable_MS | |
| M_CableRed | T_CableRed_BaseColor | T_Cable_Normal | T_Cable_MS | |
| M_CableBlue | T_CableBlue_BaseColor | T_Cable_Normal | T_Cable_MS | |
| M_ConvFrame | T_ConvFrame_BaseColor | T_ConvFrame_Normal | T_ConvFrame_MS | green paint worn to steel, yellow rails, oil grime low |
| M_ConvBelt | T_ConvBelt_BaseColor | T_ConvBelt_Normal | T_ConvBelt_MS | scuffed rubber |
| M_StandPaint | T_StandPaint_BaseColor | T_StandPaint_Normal | T_StandPaint_MS | green paint, hazard base |
| M_RackUpright | T_RackUpright_BaseColor | T_RackUpright_Normal | T_RackUpright_MS | |
| M_RackBeam | T_RackBeam_BaseColor | T_RackBeam_Normal | T_RackBeam_MS | |
| M_RackDeck | T_RackDeck_BaseColor | T_RackDeck_Normal | T_RackDeck_MS | stained plywood |
| M_Locker | T_Locker_BaseColor | T_Locker_Normal | T_Locker_MS | grey-green paint, dents, rust low |
| M_FireCab | T_FireCab_BaseColor | T_FireCab_Normal | T_FireCab_MS | red paint, white stencil |
| M_RadPaint | T_RadPaint_BaseColor | T_RadPaint_Normal | T_RadPaint_MS | thick enamel with drips, rust low, dust on top |
| M_WinGlass | - | - | - | replaced in code by NB_WinGlassOuter/Inner/Cracked (T_WinGlass_Grime / _Cracked, transparent URP Lit) |
