# look-test4

Build: 8ls27s b189985, then nii-hunt cd2a26a (NBWindowMood resolved as in look-test3), then b64ku9 73f7433. Local merge af4e02f, 0 errors.
b16b3ed came in after this build had started. It goes into the next look/perf build.

- `tour.sh build I_base.json`: 17 frames, tour done. Files: sheet_I.jpg, stats.txt.
- Audit at hunt_start: float=49 sunk=4 zfight=0 doorblock=0 ontop=1 textmesh=1.
  - FLOAT: old_military_crate now floats **30.4 cm** on every rack (it was 13.6 cm). In props_racks_fuse3 the crates stick out past the front of the shelf. The vertex snap probably uses a beam that isn't the shelf deck, or the removed open crate's transform is still the parent.
  - SUNK: only nii-hunt items are left (SpareArm, SpareHead, EmergencyLamp, CCTVHousing).
- props_office7: the red cast on the desk is gone (chem-light fix, nii-hunt 7cc6ee2/cd2a26a).
- props_win51 / props_win51_exterior / props_oc_win2-3 / props_office8_win: darker paint, foggy city.
