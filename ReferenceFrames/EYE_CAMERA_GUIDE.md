# EYE & CAMERA GUIDE — Recursive Improvement
Research for the build thread (2026-12-13). Ideas and parameters only, nothing copied.
Status: DONE v1 (part 1 blink, part 2 camera, part 3 checklist, sources + video log at the end).

Current code checked: `Assets/NightBuild/ThirdParty/Blink/Scripts/NBBlink.cs` (branch claude/nii-hunt):
EAR from MediaPipe 468 mesh, baseline = 70th percentile over 2 s, close <0.60×base, open >0.72×base,
blink 60–400 ms, face lost 0.5 s, maxDetectHz 30. `NBPlayer.cs`: sine bob 4.2 rad/s, 2.5 cm lateral /
3.5 cm vertical, random-sphere shake. Recommendations below are deltas against that.

---------------------------------------------------------------------------------------------------
## PART 1 — WEBCAM BLINK MECHANIC
---------------------------------------------------------------------------------------------------

### 1.1 What the reference games teach
**Before Your Eyes (GoodbyeWorld, 2021)** — the main blink game.
- Started from an off-the-shelf face plugin that needed strict head angle; lead engineer rewrote it as an
  *adaptive* algorithm that calibrates to each face. Points used: left/right/top/bottom of each eye; head
  rotation shrinks them and squinting was a known problem. ~80% working in weeks, then ~3 years of design
  iteration, mostly CUTTING features. They bought as many webcam models as they could to test.
- Glasses: the game ASKS "do you wear glasses?" and then changes two params: (a) sensitivity to the
  *rate of change* of eye openness, (b) an auto-adapting threshold from eye shape. Players also get a
  "detected extra blinks" recalibration option that lowers sensitivity. Screen reflections on lenses were
  counted as blinks; bright AMBIENT room light fixed most of it (dev confirmed).
- Biggest design fix: an early build advanced on EVERY blink → testers missed half the game and were
  frustrated. Fix: blinks only matter when a **metronome icon** is shown. Outside it blinking is free.
  This made tense moments *more* tense because the player knows exactly when a blink counts.
- Key info placed early in each scene so fast blinkers don't lose the story. Penalty pushes forward, never
  back to a checkpoint.
- Always-available click/keyboard mode, switchable mid-game without losing progress. Streamer mode shows
  the webcam feed on screen.
- Lesson quoted by devs: "keep the game short" — sustained eye-holding is tiring by design.
- Support page recommendations to players: 45–60 cm from cam, face ≈50% of frame, even light on the face,
  camera straight-on (not high/low/side), hair out of eyes, lower graphics if FPS drops (FPS drops hurt
  detection).
- Crying causes blink spikes; tracking using more of the face (jaw, nose, mouth) keeps the face lock.

**Vigil (Singularity Studios, Aug 2025, free on Steam)** — closest competitor to our idea: an animatronic
that moves when you blink OR look away, even in direct line of sight. Calibrates at startup; keyboard
fallback for no webcam; press notes "won't see much in a dark room". Went #3 New & Trending — proof the
hook works for streamers. Our game must be clearly different in setting/story; mechanics are fine.

**SCP – Containment Breach** (the original "don't blink" game): no webcam, a blink METER that drains and
forces a blink; player can blink manually (Space) to choose the moment. Good model for our default
(non-webcam) mode and for the HUD idea that the player always knows when a blink is coming.

### 1.2 Physiology numbers (design budget)
- Spontaneous blink rate: ~15/min reading on a screen (14.9/min in study), ~13.6/min on paper; gamers
  often blink LESS while focused, more when tired. Incomplete blinks ≈7% on screens (they must not count).
- Blink duration: average ≈250 ms closure; datasets average 260–350 ms; treat 60–700 ms as "blink"
  (Soukupová & Čech). Longer than ~700 ms = deliberate eye closing, not a blink.
- Detection still works at 10 fps; fails below ~5 fps. Works down to ~15 px inter-ocular distance.
→ Expect a blink every ~4 s on average. If every blink lets the robot move ~1–2 m, an approaching robot
  closes 15–30 m/min. Tune robot step-per-blink with that in mind (see 1.6).

### 1.3 Detection pipeline — recommended
1. **Signal**: keep EAR but ALSO read MediaPipe blendshapes `eyeBlinkLeft/Right` (0 open .. 1 shut) and
   `eyeLookDownLeft/Right`, and enable `output_facial_transformation_matrixes` for head yaw/pitch.
   Use blendshape blink as primary (more pose-robust), EAR as cross-check. Note `*Left` = subject's left;
   if you mirror the webcam image, swap.
   Research: EAR is viewpoint dependent (2D distances distort under rotation); a 3D "eyelid angle" metric
   (angle between planes fitted to upper/lower lid landmarks; closed <20°) is more stable. Optional upgrade.
2. **Per-player baseline** (keep current idea): baseline per eye separately (eyes differ: one dev measured
   resting blink-blendshape 0.15 L vs 0.05 R). Adapt it slowly during play: rise fast, fall slow, so a
   long squint doesn't become the new "open". Suggested: EMA τ_up 2 s, τ_down 20 s, only updated while
   state = OPEN and head pose is frontal.
3. **Thresholds**: close when openness < 0.55–0.60 × baseline, re-open > 0.72–0.75 × baseline
   (current 0.60/0.72 hysteresis is good). For blendshapes: closed when blink-score − restingScore > 0.35,
   open when < 0.20.
4. **Speed gate (key anti-false-positive)**: a real blink closes in ~70–100 ms. Require the openness to drop
   from >0.9×base to <0.6×base within ≤150 ms (≤5 frames at 30 fps). Looking down / squinting / slow
   lowering of lids is slower and fails this gate. This is the "rate of change" param BYE exposes.
5. **Both eyes must close** together (within 1 frame); one eye only = wink/occlusion/reflection → ignore.
   When head yaw > 20°, trust the wider (nearer) eye only (current code does this — keep).
6. **Duration window**: count a blink only if closed 60–500 ms. 500–1500 ms = "eyes closed" event (can be
   its own scarier rule, e.g. robot moves further). Re-arm only after both eyes are open for ≥80 ms.
7. **Refractory/debounce**: ignore new blinks for 150 ms after re-open (double-blink still counts as two if
   >150 ms apart; humans can't truly blink faster than ~200 ms cycle).

### 1.4 The streamer problem: looking at chat / second monitor / keyboard (from Windy31 review)
Papers list "looking at the keyboard misread as a blink" as a top failure. Rules:
- **Head pose gate**: if |yaw| > 25° or pitch < −20° (looking down) → state = LOOKING_AWAY, *not* blink.
- **Gaze-down gate**: if `eyeLookDown` (both) > 0.5 while blink score rises → not a blink. Trick from a
  dev blog: looking down moves BOTH eyes' blink scores up together *slowly*; a blink is a fast spike.
- **Face lost** (no face > 0.5 s, hand over face, leaning out of frame) → treat as EYES OPEN, never closed.
  Show a small "face lost" icon. (Review demanded this; current code has FaceLostSeconds 0.5 — make sure
  the result is OPEN.)
- **Design decision for LOOKING_AWAY**: either (a) forgive it entirely, or (b) treat as "looking away from
  the robot" only if the in-game camera is *also* off the robot. Recommend (a) by default: in-game look
  direction already handles "looking away". The webcam only adds blinks.

### 1.5 Calibration flow (≤10 s, skippable, never a black screen)
1. Settings → "Blink mode (webcam)" OFF by default (review fix). On enable: open camera with timeout 3 s.
   If camera busy → clear message: "Camera is used by another program (OBS/Discord). Close it or use OBS
   Virtual Camera, or play without blink mode." Offer device list (pick OBS Virtual Camera too).
2. Show live mirrored preview with face box + two eye bars (openness 0..1 per eye) and lighting check:
   mean face luminance < 60/255 → "Too dark: turn on a light in front of you". Glasses checkbox.
3. "Look at the robot and keep your eyes open" 2 s → baseline (70th percentile; current method fine).
4. "Blink 3 times" → measure each player's closed level and blink speed; set close threshold halfway
   between their open and closed levels (personal, not fixed 0.2). If <3 blinks detected in 6 s → raise
   sensitivity one step and retry once, else suggest light/position tips.
5. "Look at your chat / second screen for 2 s" → record that pose as LOOKING_AWAY so it's never a blink.
6. Sensitivity slider (Low/Med/High → close fraction 0.50/0.58/0.66) + "Recalibrate" in pause menu.
Total target ≤ 10 s, with a SKIP that falls back to defaults.

### 1.6 Fairness and feedback to the player
- **Visible state**: tiny eye icon in a corner: open / blink registered (flash) / face lost (grey).
  Optional debug bar for streamers. Players must SEE the game noticed their blink, or deaths feel fake.
- **Tell before punish**: when the robot moves on a blink, play a mechanical "clack" + 1–2 frame light
  flicker so the blink is clearly the cause. Never kill on the very first blink after the robot comes
  into view: give 1 free blink ("grace") per encounter, and no kill within 1.5 s of calibration end.
- **Step budget per blink**: robot advances max 1.5 m per blink (or one authored pose), never from
  >3 m straight into a kill. A kill needs: robot within 2 m before the blink AND a blink. That makes
  deaths readable ("it was right there and I blinked").
- **Metronome lesson from BYE**: blinks should only matter while the robot is in view and the game says
  so (e.g. the eye icon turns red / heartbeat starts). Outside encounters, blinks do nothing. This both
  rests the eyes and spikes tension at the right moments.
- **Stats card** at the end: total blinks, blinks/min, "blinked with it 2 m away: 3 times". Streamers clip it.
- Glasses/dark rooms: never auto-enable; recommend front light. Show "detection quality: good/poor" from
  landmark confidence; when poor for >5 s, pause blink mode and tell the player (don't silently fail).

### 1.7 Latency budget
- Webcam 30 fps exposure+transfer ≈ 33–70 ms, MediaPipe face landmarker on CPU ≈ 10–25 ms/frame (i7),
  smoothing ≤1 frame. Total ≈ 70–120 ms — fine because the gameplay consequence (robot moved) is revealed
  when the eyes reopen anyway. Do NOT add heavy smoothing (a 5-state moving average adds ~60 ms).
- Run detection on a worker thread, cap 30 Hz (current maxDetectHz 30 ok), downscale input to 640×480.
- Timestamp each frame with capture time, not processing time, so durations are right.
- If game FPS < 30 the face loop must keep 30 Hz independently (BYE: FPS drops hurt detection).

### 1.8 What streamers actually did on camera (video log, muted transcripts)
- BYE playthrough: consent screen → "wearing glasses?" → "make sure evenly lit" → circles that FILL on each
  blink (live proof it works) → "press Space to recalibrate". Within minutes: "I did not blink. You saw
  that." → recalibrated, moved his phone-webcam that sat off to the side. Lesson: show live feedback,
  make recalibration one key, and warn when the camera is off-axis (face yaw at rest > 15°).
- Vigil playthrough: the streamer worried the tracker "might not detect my blinks" on his face (fairness
  across skin tones/eye shapes matters to players: per-person calibration is the answer, never a fixed
  threshold); his virtual camera failed in another blink game; "close your eyes to begin" was the start
  trigger (nice: proves detection before play); eyes burning from not blinking within 1 minute → plan
  safe zones/rests. Players quickly learned "in darkness blinking is safe" → rules must be consistent.

### 1.9 Eyelid screen effect (player sees their own blink — optional, NOT in webcam mode)
- In webcam mode do NOT draw fake eyelids: the player's real eyes are closed anyway, and lids on reopen
  only hide the robot's new position — show the change instantly instead (that's the scare).
- In non-webcam mode (blink meter like SCP), a forced blink: lids close 80 ms (ease-in), hold 100–150 ms
  black, open 150 ms (ease-out), total ≈ 300–350 ms. Shape: two curved shapes (upper lid moves ~2× more
  than lower, slight curve, soft 3–5% edge feather, lashes optional), plus vignette darkening ahead of the
  lids. Add a subtle blur 0→2 px on the last 30% of closing. Robot moves during the black hold.
- Fatigue warning: lids droop 5–10% and screen edges blur slightly when the meter is low.

---------------------------------------------------------------------------------------------------
## PART 2 — REALISTIC FIRST-PERSON CAMERA (no hands, horror, no motion sickness)
---------------------------------------------------------------------------------------------------

### 2.0 Principles (from GDC talks, accessibility guides, papers)
1. **Aim is sacred.** Mouse → camera rotation 1:1, no smoothing/lag on aim. All "life" goes into an
   additive effects layer on top. Delayed/drawn-out camera motion is a top nausea cause (playtank 3Cs).
2. **Real heads are stabilized.** Real head bounces ~±2 cm vertical at ~2 Hz while walking and ~±1 cm
   lateral at ~1 Hz (MacDougall & Moore), but eyes counter-rotate and head pitch keeps gaze on a point
   ~1 m+ ahead, so we don't SEE bob. Strapping a camera to a head bone gives "unbelievable shake" (FPS
   body-awareness video). → Translate a little, then **re-aim at a focus point ~15 m ahead** ("aim
   retention" / stabilization). This alone kills most bob sickness.
3. **In 3D, shake rotationally, not translationally** (Eiserloh, GDC "Juicing Your Cameras With Math"):
   translation barely moves far objects, jitters near ones, and pushes the camera into walls.
4. **Shake = trauma² (or ³), with smooth noise, not random()** (Eiserloh; FPS devlog: random rotation =
   "chaotic, mild headache"). The current `NBPlayer` uses `Random.insideUnitSphere` per frame → replace.
5. **Layered noise like a handheld**: rotation noise first, 3 layers per axis: low 0.1–0.5 Hz, mid
   0.8–1.5 Hz, high 3–4 Hz; keep frequency far below frame rate (Cinemachine docs).
6. **Rapid FOV changes and roll are sickness triggers** (John Nesky GDC "50 Camera Mistakes" #42/#43;
   playtank: forward-axis tilt is the most common cause). Keep FOV changes small & slow, roll tiny.
7. **Everything optional and scalable**: Xbox XAG 117 says avoid repetitive up-down/side-to-side motion
   or give sliders; Extra Credits: head bob must ALWAYS be toggleable; FOV slider; motion blur toggle.
   (Windy31 review already asked for FOV + shake/bob toggles.)

### 2.1 Rig (Unity hierarchy)
```
Player (CharacterController, yaw)
 └ HeadPivot   y = 1.65 m stand / 1.05 m crouch (pitch from mouse, clamp −85..+85)
    └ Motion   (additive local POSITION: bob, breath, lean, land dip)  ← springs
       └ Camera (additive local ROTATION: stabilization re-aim, tilt/roll, shake, tremor)
```
Order per LateUpdate: input aim → position offsets → re-aim at focus point (HeadPivot.forward × 15 m)
→ add roll/tilt → add trauma shake → add fear tremor. Do the visibility test of the robot with the FINAL
camera (after lean/bob) — see 2.9.

Frame-rate independent helpers (use everywhere instead of `Lerp(a,b,dt*k)`):
```csharp
// exponential smoothing: halfLife in seconds
static float Damp(float a, float b, float halfLife, float dt) => b + (a - b) * Mathf.Pow(2f, -dt / halfLife);
// critically-damped/underdamped spring (f = Hz, z = damping ratio)
static void Spring(ref float x, ref float v, float target, float f, float z, float dt) {
    float w = 2f * Mathf.PI * f; v += (-2f * z * w * v - w * w * (x - target)) * dt; x += v * dt; }
```

### 2.2 Head bob (walk / run / crouch) — phase from DISTANCE, not time
- Step phase advances by `distanceMoved / stepLength` (so bob always matches speed, no foot-skate):
  walk step 0.70 m (≈2.0 Hz at 1.4 m/s), run step 0.95 m (≈2.6–2.8 Hz at 4.5 m/s), crouch 0.50 m.
- Vertical (once per STEP): `y = −A_v * (1 − |cos(π·phase)|)^0.8`  → lowest at heel strike, quick dip,
  softer rise. Footstep sound fires at the bottom (phase integer).
- Lateral (once per STRIDE = 2 steps): `x = A_h * sin(π·phase)`.
- Roll (once per stride): `roll = A_r * sin(π·phase)`.
- No pitch from bob (re-aim handles it).

| state  | A_v (vertical) | A_h (lateral) | A_r (roll) | blend-in / out |
|--------|----------------|---------------|------------|----------------|
| crouch | 0.5 cm         | 0.4 cm        | 0.15°      | 0.25 / 0.25 s  |
| walk   | 1.2 cm         | 0.8 cm        | 0.30°      | 0.20 / 0.25 s  |
| run    | 2.5 cm         | 1.5 cm        | 0.70°      | 0.15 / 0.30 s  |
| scared walk (fear>0.6) | 1.5 cm | 1.0 cm | 0.4°   | irregular: ±8% random step length |

Current code: 3.5 cm vertical, 2.5 cm lateral, ~1.3 Hz time-based → too big and too slow; looks "boaty".
Stop: amplitude → 0 with Damp halfLife 0.08 s and phase finishes the current step (no snap).

### 2.3 Breathing sway (idle and always underneath)
| state            | breaths/min | vertical  | pitch    | notes |
|------------------|-------------|-----------|----------|-------|
| calm             | 12–14       | ±0.3 cm   | ±0.10°   | inhale 40% / exhale 60% of cycle |
| tense (robot near, unseen) | 20–24 | ±0.5 cm | ±0.18° | add 0.3° random yaw drift (Perlin 0.2 Hz) |
| after sprint     | 36 → 14 over 10 s (exp decay) | ±1.0 cm | ±0.40° | sync with nb_pl_breath_exhausted_* |
| hold breath (Space) | 0        | 0         | 0        | after 4 s add tremor 0.05°→0.25° at 6–8 Hz, release = big exhale dip 1.5 cm |
Drive the breath phase from the SAME clock as the breath audio so camera and sound match.

### 2.4 Inertia, tilt, weight (secondary motion only)
- Turn roll: `roll_target = clamp(−yawSpeed(°/s) × 0.004, ±1.2°)`, spring f 3 Hz, z 0.8.
- Strafe tilt: walk 0.8°, run 1.5°, into the direction of strafe, Damp halfLife 0.10 s.
- Start/stop weight: on accel/decel push Motion.z by `−accel × 0.004 m` (max ±2.5 cm), spring f 2.5 Hz,
  z 0.55 → tiny overshoot when you stop = body weight. Pitch nod 0.6° on hard stops.
- Look-velocity lag on POSITION only: Motion.x −= yawSpeed × 0.00005 (max 1 cm). Never lag rotation.
- Jump: take-off dip 2 cm 0.08 s then up; land: `dip = clamp(fallSpeed × 0.012, 0.01, 0.10) m`
  + pitch down `clamp(fallSpeed × 0.4°, 0.5°, 3°)`, spring back f 3 Hz z 0.7 (≈0.35 s); trauma += 0.05–0.2
  by fall speed. Play land sound on contact frame.
- Crouch: height change over 0.22 s ease-out cubic; one 0.6° pitch nod at the end.

### 2.5 Lean / peek (salokh asked for lean)
- Offset HeadPivot sideways 0.40 m (0.30 m when crouched) + down 0.05 m, roll 10° (into the lean).
- Ease 0.20 s in / 0.18 s out (spring f 5 Hz, z 1.0). Optional 1° FOV narrow at full lean (playtank).
- SphereCast radius 0.2 m from head to target; if blocked lean only as far as free − 0.05 m (never clip).
- While leaning: move speed ×0.5; no sprint. Lean + robot: peeking IS looking (visibility uses camera).
- Toggle vs hold option in settings (hold default).

### 2.6 Shake (trauma model) — replaces `Shake()` random sphere
```
trauma ∈ [0,1]; trauma -= 0.9 * dt   (impact decay)    shake = trauma²
yaw   = maxYaw   * shake * perlin(seed+0, t*freq)     maxYaw   = 2.0°
pitch = maxPitch * shake * perlin(seed+1, t*freq)     maxPitch = 2.0°
roll  = maxRoll  * shake * perlin(seed+2, t*freq)     maxRoll  = 3.0°
freq  = 14 Hz for impacts, 4 Hz for rumble; perlin remapped to −1..1
position shake: none (or ≤ 0.5 cm, only if 0.3 m free space)
```
| event | trauma add |
|-------|-----------|
| robot footstep within 8 m (falloff 1/d²) | 0.05–0.15 |
| door slam / object falls near | 0.25 |
| power out / big groan | 0.15 (rumble freq 4 Hz) |
| jumpscare sting | 0.6 |
| attack/kill | 1.0 |
Horror max angles are deliberately smaller than shooters (Eiserloh demos use up to ~10°).

### 2.7 Fear state (fear 0..1 from robot distance, visibility, NBTension)
- Handheld tremor (rotation, 3 Perlin layers 0.3 / 1.2 / 3.5 Hz): amplitude 0.03° (fear 0) → 0.35° (1).
- Breathing per 2.3 (rate & amplitude lerp by fear).
- Heartbeat 70 → 130 bpm (audio); each beat: FOV −0.4° pulse 0.12 s and vignette +0.03. Subtle!
- Vignette 0.20 → 0.40, saturation −0 → −20, slight film grain up. NO chromatic aberration rainbow (the
  review flagged it as looking like a bug).
- Scared walking: bob more irregular (2.2), turn roll ×1.3, small random "flinch" (yaw 0.8°, 0.15 s)
  when a distant one-shot sound plays behind the player.
- Fear must ease DOWN slowly (halfLife 4–6 s) so the player feels the come-down.

### 2.8 Look-at-robot behaviour (fair + scary)
- NEVER rotate the camera for the player during gameplay. (Review: auto-turn on inspect = most unfair
  death. Xbox XAG 117 also asks for a way to disable automatic camera movement.) Inspect must be instant or
  cancellable when robot < 15 m.
- When the robot is in the central 20° of view and < 10 m: "tunnel focus": FOV −2° over 0.8 s, vignette
  +0.1, ambience ducks −4 dB, breathing becomes shallow. When you look away it releases over 0.4 s.
  The player FEELS the stare without losing control.
- First sighting of an encounter: one discovery sting + trauma 0.15, max once per 60 s.
- Optional hold-to-look-back while running (Outlast-like): yaw +160° over 0.22 s, released 0.18 s,
  move direction keeps forward. Useful in chases, and the robot freezes while you look back.
- The robot reaction to being looked at (freeze) should happen on the SAME frame visibility starts;
  add a tiny servo "clack" so the player knows the look registered.

### 2.9 Robot visibility test (where camera and mechanic meet)
- Use the final camera after bob/lean/shake but BEFORE trauma shake (so shake can't make it "unseen").
- Seen if: ≥1 of 5 sample points (head, chest, hips, L/R shoulder) is inside the viewport inset by 5%,
  in front of camera, and a Physics.Linecast to it is clear. Flashlight darkness: if light level on the
  robot < threshold and no flashlight cone hit → "unseen" (design choice, matches "darkness = danger").
- Hysteresis: become UNSEEN only after 0.10 s continuous unseen (bob/flicker won't release it); SEEN is
  immediate. In webcam mode: a registered blink makes it unseen for the blink duration only.

### 2.10 Kill / attack camera (scripted, the only forced camera)
- Lock input. Rotate to the robot's face over 0.14 s (ease-out expo). FOV 62° → 52° in 0.12 s
  (one-off punch, allowed because it ends the run). trauma = 1.0. Keep camera ≥ 0.4 m from the robot
  mesh (review), jaw opens 0.25 s, cut to black on contact + sting. Total ≤ 1.2 s, skip after first time.

### 2.11 FOV, blur, settings
- Unity uses VERTICAL FOV: default 62° (≈ 95° horizontal at 16:9), slider 55–80°. Narrower = scarier
  but more sickness on PC at short viewing distance; wide FOV makes motion feel slower (Nesky).
- Sprint FOV +3° over 0.35 s, back over 0.5 s. No other dynamic FOV except 2.7/2.8/2.10.
- Motion blur: URP camera motion blur, intensity 0.15, quality low, DEFAULT OFF + toggle. (Unrecord gets
  realism from heavy blur + lens distortion + auto-exposure, but that's a bodycam look and makes many
  people sick.) Optional: tiny barrel distortion (URP Lens Distortion −0.05) and slow auto-exposure
  adaptation (2–3 s) for a "real eye" feel in dark→lit transitions.
- Settings menu: Camera motion (bob+sway+tilt+tremor) 0–100% default 70%; Screen shake 0–100% default
  100%; FOV slider; Motion blur on/off; Lean hold/toggle; Blink mode + sensitivity + recalibrate.
  All scales multiply the amplitudes above; 0% must give a perfectly steady camera.

---------------------------------------------------------------------------------------------------
## PART 3 — IMPLEMENTATION CHECKLIST FOR THE BUILD THREAD (priority order)
---------------------------------------------------------------------------------------------------
1. Face-lost / looking-away = eyes OPEN; camera-busy message; webcam OFF by default (review items).
2. Speed gate (≤150 ms close) + both-eyes rule + head-pose gate (yaw 25°, pitch −20°) + eyeLookDown gate.
3. Calibration screen ≤10 s with live per-eye bars, glasses toggle, "blink 3×", "look at chat 2 s",
   sensitivity slider, recalibrate key in pause menu; "close your eyes to begin" as the start trigger.
4. Blink fairness: eye icon feedback, 1 grace blink per encounter, max 1.5 m per blink, kill only if
   robot ≤ 2 m before the blink; blinks only count while the robot is visible (BYE metronome lesson).
5. Camera rig split (HeadPivot/Motion/Camera) + aim retention re-aim at 15 m.
6. Distance-phased bob with table 2.2 values; breathing 2.3; replace random shake with trauma² Perlin.
7. Lean with spherecast; landing/crouch springs; turn/strafe roll.
8. Fear layer (tremor, heartbeat FOV pulse, vignette) + tunnel focus when staring at the robot.
9. Settings sliders (camera motion, shake, FOV, blur) — required by accessibility guides and the review.
10. End stats card: blinks, blinks/min, near-miss blinks.

---------------------------------------------------------------------------------------------------
## SOURCES
---------------------------------------------------------------------------------------------------
Blink / webcam
- Game Developer, "Gone Before You Blink: the webcam-driven gameplay of Before Your Eyes"
  https://www.gamedeveloper.com/design/gone-before-you-blink-the-webcam-driven-gameplay-of-before-your-eyes
- MSPowerUser interview https://mspoweruser.com/interview-why-before-your-eyes-blinking-works/
- GDC recap "A seven-year blink of an eye" https://www.gamedeveloper.com/marketing/a-seven-year-blink-of-an-eye-before-your-eyes-s-dev-woes-deconstructed
- MCV "When We Made… Before Your Eyes" https://mcvuk.com/business-news/when-we-made-before-your-eyes/
- TheGamer interview https://www.thegamer.com/before-your-eyes-interview-blink/ ; Inverse https://inverse.com/gaming/before-your-eyes-interview
- BYE support: https://help.skybound.com/support/solutions/articles/30000043955-blink-detection ,
  https://help.skybound.com/support/solutions/articles/30000044107-further-troubleshooting-
- Steam glasses thread https://steamcommunity.com/app/1082430/discussions/1/2952662888298128324/
- Vigil: https://www.notebookcheck.net/Free-horror-game-with-unique-blinking-mechanic-goes-trending-on-Steam-shortly-after-launch.1089228.0.html ,
  https://earlygame.com/news/gaming/this-new-horror-game-blinks-when-you-do
- Soukupová & Čech, Real-Time Eye Blink Detection using Facial Landmarks https://cmp.felk.cvut.cz/ftp/articles/cech/Soukupova-TR-2016-05.pdf
- Adjusted EAR (PeerJ CS 943) https://peerj.com/articles/cs-943
- Eyelid Angle metric (arXiv 2511.19519) https://arxiv.org/html/2511.19519v1
- Blink rate on screens (PubMed 24413278) https://pubmed.ncbi.nlm.nih.gov/24413278/
- MediaPipe Face Landmarker docs https://developers.google.com/edge/mediapipe/solutions/vision/face_landmarker
- Wink/blendshape calibration lessons https://dev.to/kuldeeep/winking-at-my-laptop-to-turn-pages-38d0
- Blendshape smoothing latency (arXiv 2601.08234) https://arxiv.org/html/2601.08234v1
Camera
- Playtank "First-Person 3Cs: Camera" https://playtank.io/2023/05/12/first-person-3cs-camera/
- MacDougall & Moore, head motion in walking https://cspeech.ucd.ie/Fred/docs/MacDougallMoore.pdf
- Xbox Accessibility Guideline 117 https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/117
- Motion sickness accessibility (M. Miller) https://madelinemiller.dev/blog/motion-sickness-accessibility/
- Cinemachine noise profiles https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/CinemachineNoiseProfiles.html
- VIMS / FOV study https://www.ieda.ust.hk/dfaculty/so/pdf/Pages89-95-VIMS2007.pdf ; Mirror's Edge nausea study
  https://www.ieda.ust.hk/dfaculty/so/pdf/Guo-et-al-2013-EHF2013.pdf
- GameDev.net bodycam head bob thread https://gamedev.net/forums/topic/719653-bodycam-style-realistic-head-bobbing-motion-for-first-person-controllers/
- Valve dev wiki Camera Bob https://developer.valvesoftware.com/wiki/Camera_Bob

Videos (watched as MUTED transcripts on salokh's browser, no audio played)
- GDC: Math for Game Programmers — Juicing Your Cameras With Math (Squirrel Eiserloh) youtube tu-Qe66AvtY
- GDC: 50 Game Camera Mistakes (John Nesky) C7307qRmlMI
- GDC Animation Bootcamp: The First Person Animation of Overwatch 7t0hLZd_8Z4 (spring aim lag, run leans,
  "balance between physical feeling in the camera and what makes a player sick")
- Extra Credits: Simulation Sickness — Causes and Cures CvimYs7tnRM
- Unity Quick Guide — FPS Head Bob + Stabilization 5MbR2qJK8Tc (look-at point ahead = stabilization)
- "Most FPS games avoid doing this…" xIVsgaENSr8 (true-first-person shake, eye counter-rotation)
- "How I Made My FPS Game Feel Better" devlog SWf9pNdivpo (random shake → Perlin)
- UNRECORD: why it's so realistic l19FCKO1vTc (FOV, lens distortion, auto-exposure, motion blur)
- Before Your Eyes streamer playthrough KKHrNv4d9G0 ; Vigil streamer playthrough EXatnflnJKU
