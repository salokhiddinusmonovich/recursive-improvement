# Look pass 2 check: 2026-12-13 21:28

Build: look-test2 = claude/project-thread-8ls27s 845763b merged with claude/nii-hunt 51e02b7 (local merge da4ab5c, not pushed).
Command: `Tools/look/tour.sh build Tools/look/E_base.json Tools/look/F_dark.json Tools/look/G_light.json Tools/look/H_lift.json`, null audio.
Result: scene + Linux build errors=0 (1.22 GB); tour finished, 0 exceptions; 68 frames (17 views x 4 configs, flashlight on).

- sheet_E/F/G/H.jpg: all views per config
- stats.txt: NBLOOKSTAT mean/p5/median/p95/R-B per frame

Notes from E_base:
- Stairs: the white "?" hook at the right edge is gone in this build. It was most likely the old floating TextMesh stencil "1"/"-1" seen through the wall, now a painted card.
- Floor chem-lights (red) read as small sources in corridor, office_corr and ws_back. They replace the old bare floating lights.
- CCTV: a round soft disc above the middle monitor. It's either the flashlight hotspot on the back wall or a leftover CCTVGlow. To check: run the cctv view with the flashlight off.
- Servers: still strongly blue (R-B -17) compared with every other zone.
- Stairs and basement are warm brown (R-B +14) next to grey-green corridors; it may be meant as a zone cue.
