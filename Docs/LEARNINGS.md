# What we learned (keep this; read it before changing the game)

These rules come from salokh's playtests and the "Windy31 streamer" review (review/windy31_review.md, 32 items).
Each rule says what to do and why.

## Fairness: the robot
- It freezes whenever you truly see it (line of sight to its head/torso/hips), at any distance. "It moved while I was looking" is the worst complaint a horror game can get.
- Chase speed is capped at 4.8 m/s, against the player's 4.4 m/s sprint. You can escape with good routing, not by straight-line running.
- After you die it gets weaker (Boldness −0.1 per death, floor 0.75), never stronger. Dying repeatedly must not spiral.
- Blackouts always give ~1 s of lamp buzz and sag first, and never happen when it is within 5 m. Darkness is a warning, not a dice-roll kill.
- Walking backwards runs at 1.2 m/s with occasional stumbles, so you can't win by staring at it and backpedalling. Objectives make you turn away: the breaker panel, levers, lure sounds behind you.
- Bots and tests must never hang. Every wait has a timeout and a log line (the bot once stared at the robot for 10 minutes).

## Pacing
- The first frame is alive: a cold open with the robot in shot within seconds, then "3 SOAT OLDIN". No black text screens before the game; headphones and photosensitivity get one line in the menu.
- The prologue takes about 2 minutes. Chores are one cut each (the arm, the voice upload). The first wrongness comes before 60 s: its head turns while you aren't looking.
- After the first completion, offer "Prologni o'tkazib yuborish". Autosave at every checkpoint, plus a checkpoint after every fuse, so the walk back after a death stays under 40 s.

## Readability ("Windy plays by logic")
- Every objective has a landmark you can reason about: a red emergency lamp, a buzzing panel you can follow by ear, a note naming the room, and an evacuation plan on the wall with the rooms marked.
- The torch glints on items. Pickup works from 2.5 m with a generous cone.
- The objective text says where the next item is, the way a guard's note would.

## Camera and control
- Never lock or turn the camera on pickup or insert. The streamer loses control while the robot runs. Inspect cancels when you move the mouse, and is skipped when the robot is within 15 m.
- Space is for jumping only. Skipping is a deliberate hold of Enter. Hold breath is R.
- Contextual prompts appear once, when they matter, never as a control sheet.

## Sound
- A full screamer plays at most once per 3.5 min, otherwise just the freeze click. The volume is stream-safe (sting at 0.7×), with a "Skrimerlar pastroq" option.
- The hero talks during the intro and the first minutes, because that explains the situation. After that it's story beats only, reactions at least 60 s apart, and never within 2 s of a sting or kill.
- No variation plays twice in a row (steps, servo, twitch).

## Visuals
- No chromatic aberration or rainbow edges anywhere. No per-frame strobing: only 2-3 faulty lamps, flickering rarely and softly.
- The attack is one sharp lunge in about 1 s: a tell (it draws back), arms in from the frame edges, jaw open, and a cut to black before contact. The camera is never closer than 0.4 m.
- Corridors carry room plates, posters, papers, and one bright source per view. Soviet signs in Russian are diegetic and fine; the UI and the terminal use Uzbek.
- UI font: Fira Code (OFL). Death screen: one line, what you kept, and one useful tip.

## Build hygiene
- Embedded GLB textures import uncompressed. Shrink them before import: the cars took the build from 1.82 GB to 1.21 GB.
- Every test runs offscreen with -nosound and the null-audio environment. Never launch on salokh's screen without asking first.
