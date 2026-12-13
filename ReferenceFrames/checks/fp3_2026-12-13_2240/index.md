# fp3: c4jee7 a8945a5 + nii-hunt 2e26744 (local merge c095deb, CREDITS conflict resolved as a union)

- I ran NBEngineerSetup.SetupImport, then built the scene and the Linux player: 0 errors.
- Scene log: "NB: first-person arms attached from …/FPArms/fpsarms.fbx". Player log: "NB: first-person arms in use, scale 1.109". No "fingers not found" anywhere.

-nbStory: 1_power → 2_eye → 3_arm → 4_voice. It reached the 540 s timeout during 4_voice at 1280x720 capture, with 0 exceptions.
- story_eye: the sleeved arm reaches up to the eye socket (2781-2881). It reads as a person's arm now: dark sleeve, fingerless glove. The camera is further back and looks down.
- story_arm: the arm-fit frames.

-nbFPTest: 14 clips, done at 1601 frames, no hang.
- Mean luma per sheet: 88 55 54 11 11 11 11 11 136.
- Sheets 03-07 are still one flat navy colour (RGB about 0,13,30), not a dark room. That looks like the camera is outside the level, or a full-screen fade/blackout card is up, not missing lamps. The segments in that range are shake → pickup_small/big/shelf → read_paper → fuse_seat → key_turn → tablet.
