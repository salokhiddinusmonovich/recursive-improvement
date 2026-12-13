# look-test3 + props3

Build: look-test3 = 8ls27s f202c29 + nii-hunt 2e26744 + b64ku9 20c6bda (local merges, 0 errors, 1.43 GB).
- The octopus merge conflicted in NBWindowMood.cs between lighting and nii-hunt. I merged sequentially: I kept the nii-hunt audio window zone and dropped the moon spotlights, because NBLook owns the window light. The outward normal is computed without a light.

Look: `tour.sh build I_base.json J_lift1.json`: 34 frames, tour done. Files: sheet_I.jpg, sheet_J.jpg, stats.txt.

Props (same Build_look): audit at hunt_start: float=59 sunk=4 zfight=0 doorblock=0 ontop=1 textmesh=1.
- FLOAT: all 59 lines are still old_military_crate at 13.6 cm on Rack_1-6, so the 20c6bda crate fix doesn't reach the audit. The audit measures the gap from the renderer-bounds bottom to the collider below. Either the crate's LOD/child mesh bounds sit lower than the drawn mesh, or the crate rests on an invisible collider 13.6 cm above the shelf.
- SUNK: only my own items are left (SpareArm into Wall_South, SpareHead 3.4 cm, EmergencyLamp 3 cm, CCTVHousing 1.6 cm). WindowHardware and CRT are fixed.
- props_*.jpg:
  - win51 / win51_exterior: off-white paint, a foggy city with a few lit windows and tower lights.
  - office7 / office8_win, oc_win2 / oc_win3.
  - servers, cable_nest (cables drape), racks_fuse3.
