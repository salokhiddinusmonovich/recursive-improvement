# fp-test2: 2026-12-13

## -nbStory (run first)
- Build: c4jee7 67053a3 + nii-hunt 2e26744 (local merge 5361079), 0 errors.
- The story plays through: 1_power, 2_eye, 3_arm, 4_voice, 5_breaker, hunt. 12721 frames, 0 exceptions.
- Earlier runs sat at the plug objective because NBHunt reset NBStorySimple.Auto. Fixed on nii-hunt 2e26744.
- story_power / story_eye / story_arm_voice: frame samples.
  - Eye install (2759-2811): a long bare forearm fills the left half of the frame, then a gloved hand at the eye socket.
  - Arm fit (4013-4129): hands at the shoulder.
  - The intro now loads 13 FP clips (tablet_hold too).

## -nbFPTest
- Build: c4jee7 363d71f + nii-hunt (local merge 06ba162), 0 errors. 14 clips loaded (torch_idle too). No hang; it finishes after 1633 frames.
- Sheets 00-02 (idle, torch_out, torch_away, walk, sprint, jump, lean): lit. The torch hand is not visible in sheet_00: the camera faces the sticky-note wall, and no hand or torch is in the lower right.
- Sheets 03-07 (shake → pickup_small/big/shelf, read_paper, fuse_seat, key_turn, tablet): almost black, mean luma 11. The workshop lights or the flashlight go off from the "shake" segment until "end", so those actions can't be judged. Fix in the FP test harness: keep the lamp or flashlight on.
- Sheet 08 (tablet_turn/end): lit again.
