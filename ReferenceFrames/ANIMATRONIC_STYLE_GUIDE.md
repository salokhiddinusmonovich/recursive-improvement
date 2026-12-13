# UNIT-7 — Animatronic Style Guide (FNAF-feel), research 2026-12-13

salokh: "FNAF animations are really cool. Take free animations, add their style and their reactions to our robot. Attack, run, everything." This guide goes with **a ready free animation pack** (`/mnt/project-files/anim_pack/`, also on salokh's PC at `~/Документы/RI_anim_pack/`) and turns what FNAF does into numbers for UNIT-7.
It extends POLISH_GUIDE §7-8, FP_ANIMATION_GUIDE §3.10-3.11 and EYE_CAMERA_GUIDE §2.6/2.10. Where it differs, this file wins for **robot body motion**. The FP guide still owns the player's hands and the 4.6 s full kill.

How it was studied: frame-by-frame (canvas grabs, no sound, player muted) of
- [SB-JS] "FNaF Security Breach All Jumpscares + Unused (No Delay)" (YouTube tAwlFay5Kd0), 1/15 s and 1/30 s sampling
- [SB-3P] "Security Breach - All Jumpscares in 3rd Person Mode (Free cam)" (2ymFuDE2wAA)
- [HW-JS] "FNAF Non-VR: Help Wanted - All Jumpscares (No Static)" (ljqTh8nLdb0), 1/10 s sampling
- [SB-WS] "Security Breach & Extras Workshop Animations Compilation" (sbGa9o8qgL0): idles, turns, walks on a turntable
Frame sheets are in `reference/animatronic/` (study only, not for the game).

---

## 1. What makes FNAF animatronics feel like FNAF (measured)

| Trait | What the frames show | Spec for UNIT-7 |
|---|---|---|
| **Instant arrival** | SB: frame 1 after the cut the animatronic is already at about 1.2 m; it fills the frame by 0.13-0.20 s [SB-JS 0.13-0.27] | Lunge from ≤1.5 m to 0.35-0.45 m in **0.10-0.15 s**, ease-in curve (no ease-out; it "hits" the pose) |
| **Hold with violent shake** | SB: 1.5-1.6 s at face distance, mouth wide, head never still: every frame it jumps a bit, plus big roll swings (left 25-30°, right, back) every 0.25-0.5 s [SB-JS 0.27-1.87, 2.5-3.0] | Two layers on the head bone: (a) **sample-and-hold jitter at 30 Hz**, position ±0.8 cm, rotation ±3°; (b) **roll swing** ±12-28°, new target every 0.25-0.45 s, reached in 0.06 s |
| **Final strike into the lens** | SB: last 0.07-0.10 s the mouth rushes the camera and fills the frame, then a hard cut [SB-JS 1.87→1.93] | 0.08 s push to 0.20 m, **cut to black on the next frame** (matches the FP-guide "cut before contact" rule) |
| **Total length** | SB ≈ 1.8-2.0 s each; HW ≈ 1.0-1.2 s each [HW-JS 1.2-2.3, 2.4-3.4, 3.5-4.5] | Fast scare 1.9 s (§4) |
| **Emerge from darkness** | HW: face fades up from black over 0.3 s while dollying in; the robot is barely lit, only eyes and teeth catch light [HW-JS 1.2-1.5] | Robot key light starts at 0 and ramps to full in 0.25 s; **eyes are lit from frame 1** |
| **Eyes only** | HW: two glowing eyes in total black, growing from dots to huge in about 1 s, then cut [HW-JS 7.0-8.1] | A "blackout eyes" scare: only the LED lens visible, approaches 6 m → 0.4 m in 1.0 s, 2 servo-step pauses on the way |
| **Low, backlit framing** | SB: camera 10-25° below the eyes looking up; ceiling light behind the head makes a halo [SB-JS 12.0-17.4] | Kill anchor: head 4-8 cm **above** camera height, pitched down 10°; a rim light behind the head |
| **Jaw chatter** | SB (Chica variants): jaw opens/closes on a 0.2-0.4 s cycle during the hold; eyelids change between frames (wide, half-shut) [SB-JS 18-24] | Jaw: 3 snaps per second, open 70-100%, each snap 2 frames; LED iris contracts/expands with it |
| **Smooth body, broken details** | SB-WS: the Glamrock idles/turns are smooth, almost human (mocap-like). The scary ones are the damaged ones: limp limbs, a tilted head, a twitching part [SB-WS 45-90, 525] | Use smooth mocap for the body, add the "wrong" on top: stepped servo layer, one limp arm, twitches (§2) |

**The key lesson**: FNAF's 3D animatronics are not stiff robots all the time. The body moves like a heavy person (mocap). The *robot* feel comes from: dead stillness when watched, sudden snaps, head-first tracking, sample-and-hold jitter in scares, and sound synced to every move. Copy that recipe, on top of free mocap.

---

## 2. The animatronic layer (put on top of every clip)

All of this is procedural, on top of the Mixamo/Quaternius clip, after the Animator (LateUpdate or Animation Rigging jobs). One component, e.g. `NBAnimatronicLayer`.

### 2.1 Servo stepping (the "robot, not a man in a suit" look)
- Sample the animated pose of **spine, neck, head, upper arms** at **12 Hz** (every 0.083 s) and hold it in between (sample-and-hold). Legs and hips stay smooth (otherwise feet slide).
- On each new sample, don't jump: drive the bone with an **underdamped spring**: frequency 14 Hz, damping ratio 0.45 → about 8-12% overshoot, settles in 70-90 ms. That gives the FNAF "tick-tick" with weight.
- Weight per state: Idle 0.6, Walk 0.5, Run 0.3 (run must still read as fast), Seen/frozen 0 (dead still), Scare 0 (the scare uses its own jitter, §1).
- Add 1-frame random micro-pauses: 8% chance per sample to hold the old pose one extra step. Makes it feel faulty.

### 2.2 Head snap ("it noticed you")
- Rotation up to 120° in **0.10-0.14 s** (speed ~900°/s), curve: ease-in 0.7, no ease-out.
- Overshoot 6-8°, settle with 2 visible wobbles in 0.15 s (spring 12 Hz, damping 0.35).
- Then **dead hold 0.8-2.0 s**. No breathing, no drift. Then the body turns to follow in 0.4-0.6 s (smooth, heavy).
- Eyes lead: lens iris contracts 0.06 s *before* the head moves. LED flares 0.4 → 1.0 in 0.06 s.
- Sound: `nb_robot_head_snap_01` at the start, a short servo whine whose pitch scales with angular speed, a tiny clunk at the overshoot peak.

### 2.3 Idle twitches (only when dormant or in cutscenes, never when frozen-seen)
| Twitch | Interval | Motion | Return |
|---|---|---|---|
| Head tick | random 4-9 s | 4-10° yaw or roll in 1-2 frames | hold 0.3-1.2 s, return over 0.25 s (stepped) |
| Finger ripple | 6-14 s | each finger curls 20-35°, 0.05 s apart | 0.3 s |
| Shoulder hitch | 8-16 s | shoulder up 2-3 cm in 0.05 s | drop back in 0.12 s with a 2 cm bounce |
| Jaw glitch | 10-20 s | jaw 15-30% open, 2-4 chatters at 12 Hz | snap shut |
| "Reboot" fake-out | once per area | whole upper body slumps (0.3 s), LED off 0.8 s, then reboot: LED flickers 3×, head snaps up | — |
Every twitch fires a matching servo/relay click. Never twitch two parts at once (reads as human fidgeting).

### 2.4 Eyes (the brightest thing in frame, always)
- LED base 0.35-0.45 emissive, HDR intensity 2-3 (bloom on). Idle: slow pulse 0.25 Hz ±10%.
- Each servo step: 1-frame dip to 70% (power draw). Very subtle; sells "machine".
- Notice: 1.0 in 0.06 s. Hunt/chase: 0.8 steady. Jumpscare: ×3-4 flare at the strike frame.
- Iris (if modeled): contracts to 60% over 0.15 s when focusing on the player, opens with the jaw.
- In darkness the eyes must stay visible from ≥12 m (that's the HW "eyes in the dark" scare).

### 2.5 Seen / unseen (keep POLISH §7-8.3, add this)
- Becoming seen mid-move: freeze within **1 frame** on the nearest freeze pose from the pose library (POLISH §8.3) with a 0.06-0.08 s snap and **one** overshoot wobble. Then total stillness, emissive steady.
- While seen at under 3 m: every 3-6 s, ONE tiny head tick (2-3°) toward the player. Players read it as "it's still alive" (FNAF's office-door stare). Over 3 m: no motion at all.

---

## 3. Clip map (what to play for each state)

All clips are on the Mixamo/Quaternius humanoid skeleton → import as **Humanoid** and retarget onto UNIT-7 and the engineer (POLISH §8.2 import steps). Speeds below are Animator state speeds.

| Robot state | Clip (file in anim_pack) | Speed | Notes |
|---|---|---|---|
| Dormant in chair | Quaternius UAL1 `Sitting_Idle_Loop` | 0.5 | Servo layer 0.6 + twitches |
| Wake / stand up from chair | Mixamo `Sit To Stand.fbx` | 0.8 | Stepped 12 Hz, head lifts LAST |
| Get up from floor (after "reboot" or fall) | `not_so_scary_zombie_pack/zombie stand up (1-3).fbx` | 1.0-1.2 | The 3 variants = vary it |
| Hunt walk (unseen, slow) | `scary_zombie_pack/zombie walk.fbx`, `Mutant Walking.fbx`, UAL2 `Zombie_Walk_Fwd_Loop` | 0.9 | Randomize between 2 |
| Stalk / sneak | `Sneak Walk.fbx` | 0.85 | Near the player, unseen |
| **Run / chase** | `not_so_scary_zombie_pack/zombie running.fbx` (main), `Mutant Run.fbx` (heavy variant), UAL1 `Sprint_Loop` | 1.15-1.25 | See §5 |
| Creepy crawl (vents, under desks, "it's on all fours") | `scary_zombie_pack/running crawl.fbx`, `zombie crawl.fbx` | 1.1 | Pure nightmare; use once or twice |
| Search / listen | `Looking Around.fbx` | 0.8 | Head driven by aim constraint, not the clip |
| Roar / threat (seen far, before a chase) | `scary_zombie_pack/zombie scream.fbx`, `Mutant Roaring.fbx` | 1.0 | Jaw open full + LED flare + distorted speaker scream |
| Pounce (gap closer, 3-5 m) | `Mutant Jumping.fbx` | 1.3 | Trigger the kill on landing |
| Swipe / grab (third-person views, cutscenes) | `zombie attack.fbx` (both packs), `zombie punching.fbx`, UAL2 `Zombie_Scratch` | 1.1 | |
| Kill body (if a body is seen) | `zombie neck bite.fbx`, `zombie biting.fbx` | 1.0 | First-person kill stays scripted (FP guide 3.11) |
| Hit by flash / stun | `Head Hit.fbx`, `Hit On Side Of Head.fbx`, `zombie reaction hit.fbx` | 1.3 | Then a 0.5 s "reboot" (LED flicker) |
| Twitch source (optional) | `Hit On Side Of Head.fbx` first 0.3 s on an additive head-only layer at 30% | 2.0 | Cheap authored twitch |
| Damaged / limp idle | `zombie idle (1-4).fbx`, `zombie scratch idle.fbx`, `zombie agonizing.fbx` | 0.7 | For a "broken" UNIT-7 later in the story |
| Death / shutdown (endings) | `zombie dying.fbx`, UAL1 `Death01` | 0.8 | |

Engineer (player body/cutscenes): `mixamo/engineer/Picking Up Object.fbx`, UAL1 `Interact`, `PickUp_Table`, `Fixing_Kneeling`, `Crouch_Idle_Loop`, `Crouch_Fwd_Loop`, `Push_Loop`, UAL2 `Idle_Lantern_Loop`, `Chest_Open`, `LayToIdle`.

---

## 4. FNAF-style jumpscare for UNIT-7 ("fast scare", 1.9 s)

Use for: the short kill on repeat deaths (replaces FP guide 3.11 "short kill"), CCTV/door scares, and the blackout eyes scare. The 4.6 s full kill (grab and hold) stays as in the FP guide, but its **hold section** should use the shake recipe in §1.

| t (s) | Robot | Camera | Light / FX | Sound |
|---|---|---|---|---|
| -0.5 → 0 | (optional) total silence, ambience ducked -24 dB | | | silence (the scare needs it) |
| 0.00 | Pops in at 1.2-1.5 m, already lunging, jaw 40% open | Input locked; snap to head in 0.08 s | Robot rim light on; LED 1.0 | servo burst + `nb_robot_head_snap_01` |
| 0.00-0.13 | Lunge to 0.40 m (ease-in, hits the pose) | FOV 70 → 64 | | scream starts (distorted synthetic voice + metal screech) |
| 0.13-1.80 | **Hold**: jaw fully open with 3 chatters/s; head jitter 30 Hz ±0.8 cm/±3°; roll swings ±12-28° every 0.25-0.45 s; LED iris pulsing | Camera trauma 0.7 decaying to 0.5, low angle (head 6 cm above camera, pitched down 10°); motion blur on only here | Emissive ×3; red-black vignette 0.3 → 0.55 | scream sustains; servo grind loop |
| 1.80-1.88 | Final strike: push to 0.20 m, jaw max | FOV 64 → 58 | Emissive ×4 | peak |
| 1.88 | **HARD CUT TO BLACK** | | | metal crunch over black, then 1 s ring-out |

Variants (so repeats don't feel the same):
- Roll direction and swing timing are randomized every time.
- **Blackout eyes** (HW-style): screen black, only the LED lens; eyes approach 6 m → 0.4 m in 1.0 s with two 0.15 s servo pauses, then the 0.13-1.88 block above starting at 1.0 s.
- **From below**: robot rises into frame from under the desk/camera, 0.2 s, then the hold.

---

## 5. Run / chase spec (salokh's priority)

FNAF SB chases are short bursts with a heavy, hunched animatronic sprint; the creep comes from the head being locked on you while the body flails.
1. Base: `zombie running.fbx` at 1.2× with root motion, or `Mutant Run.fbx` for the heavier variant. NavMesh speed 5.5-7 m/s (POLISH §7.2), match the clip's root speed (Animator speed = agentSpeed / clipSpeed).
2. **Head locked on the player**: Multi-Aim on neck+head, weight 1, damping low (0.05 s lag), servo layer stepped at 12 Hz on the head only. Body bobs, head stays fixed on you = very FNAF.
3. Upper-body servo layer 0.3 (§2.1). Left arm 40% stiffer (blend toward a bent-arm pose) for an asymmetric, broken gait.
4. Footfalls: heavy metal step every contact (use animation events), Cinemachine Impulse 0.15-0.35 by distance, a servo whine loop whose pitch follows speed.
5. Eyes 0.8 steady, slight 8 Hz flicker while running.
6. Corner behaviour: before a corner, slow to 0.6× for 0.2 s, then snap back to full speed (the "pause and lunge" read).
7. Chase start: a 0.6-0.8 s roar (`zombie scream.fbx` or `Mutant Roaring.fbx`) → 0.15 s crouch (anticipation) → run. Chase end: if the player breaks line of sight for 4 s, slow walk + `Looking Around`.
8. When the player looks back mid-chase: no freeze during chases (unlike the stalker state), but the head snaps 0.1 s to face the camera and the LED flares. That glance is the scare.

---

## 6. Unity setup notes (for the build thread)
- Import every FBX: Rig = Humanoid, Avatar = Create From This Model (X Bot / Quaternius files), Loop Time on `*_Loop`, `walk`, `run`, `idle` clips. For Quaternius use `UAL1_Standard.fbx`/`UAL2_Standard.fbx` (in-place) or the `_RM` files for root motion.
- UNIT-7's Avatar must map neck/head/jaw (jaw as Humanoid "Jaw"), else jaw clips do nothing. Eyes and LED are driven by script, not clips.
- Layers: Base (locomotion) → Upper override (attack/scream) → Additive head twitch → then `NBAnimatronicLayer` (servo, jitter, aim) in LateUpdate.
- Use Animation Rigging Multi-Aim for head tracking and Damped Transform for cables (POLISH §8.4).
- Keep **"Animator.speed = 0" only for the frozen-seen state**, never for scares.

## 7. Licences (all free for the competition and commercial use)
| Source | Files | Licence |
|---|---|---|
| Quaternius Universal Animation Library 1 and 2 (Standard) | `anim_pack/quaternius/UAL1`, `UAL2` | **CC0** (License.txt included). No credit needed |
| Mixamo (Adobe), downloaded with salokh's account | `anim_pack/mixamo/...` | Royalty-free for games, commercial OK, no credit. Don't redistribute the raw FBX files on their own (fine inside a built game) |
| FNAF videos | — | Studied for timing/style only, nothing taken from the games |

Not used: Bandai Namco motion dataset (non-commercial), paid "Spooky Animaltronics" packs ($110-130).
