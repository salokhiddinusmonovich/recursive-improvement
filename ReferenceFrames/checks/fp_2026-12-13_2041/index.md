# FP camera/hands test — 2026-12-13_2041
Build: temp branch fp-test = origin/claude/project-thread-c4jee7 (5170d3b) + claude/nii-hunt (488fb0f) merged cleanly (ffe712d, not pushed). Scene + Linux build OK (errors=0, 1.21 GB).
Run: -batchmode -nosound -nbFPTest, 1920x1080, null audio.
Result: segments idle → walk → look down → turn → sprint → stop → jump → lean → shake → pickup_small → pickup_big → fuse_seat all logged (frames 0..680, sheets 00-03).
PROBLEM: after fuse_seat the test never finished; it kept writing sheets (sheet_04..sheet_99, uniform dark blue = camera blacked out or teleported) until my 300 s timeout (rc 124). Likely the key-in-lock / tablet segment after fuse_seat hangs or loses the camera.
Sheets 00-04 here (downscaled to 1920 wide).
