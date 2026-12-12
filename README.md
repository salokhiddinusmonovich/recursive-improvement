# Recursive Improvement

An original first-person horror game for Unity 6 (URP).

You're alone in your garage at night with UNIT-7, the robot you built. It only moves when you aren't looking.
Keep the desk lamp on (it drains power), answer its messages on the laptop, and survive until 6 AM. Your answers decide the ending.

## Setup
1. Create a Unity 6 URP project (template "3D (URP)").
2. Copy `Assets/NightBuild` into it.
3. Menu: **Night Build → Build Scene**, then press Play.

Controls: WASD move, mouse look, Shift faster, F lamp, E laptop / use, 1–4 terminal choices, R restart.
Q flashlight, right mouse camera flash (freezes UNIT-7), C hide under the desk, hold Space to hold your breath, G throw a bolt (decoy).
More things to use with E: fuse box, house door lock, a crate to barricade the door, a radio that covers your noise, the emergency stop
on UNIT-7's back (freeze it first, get behind it), straps to tie it to its chair, a wall phone, UNIT-6's head, notes and pickups.
After every ending comes a cliffhanger epilogue and a "TO BE CONTINUED... CHAPTER 2: THE COMPOUND" card.

## Scares and actions (Assets/NightBuild/Scripts/Scares)
Added at runtime by `NBScareBootstrap`, no scene changes needed. `NBDirector` paces everything over the 5 hours:
set pieces each hour (laptop typing by itself, a listening test, knocking at the house door, a breaker blackout and the fuse box,
UNIT-7 coming back through the door, hunts/chases, a fake game crash, a crawling hunt at 5 AM) plus random fill events that get
bigger and more frequent as the night and UNIT-7's awareness go up. Player tools: flashlight with battery, camera flash,
hiding + holding breath, fuse box with spare fuses, lockable door, 7 story notes, battery/film/fuse pickups.
The engineer has an inner voice (`NBThoughts`): ~70 short spoken thoughts with subtitles that react to every event,
a spoken intro, hourly lines, notes read aloud, and an on-screen OBJECTIVE line that always says what to do next.

### Voices
1. ElevenLabs: menu **Night Build → Generate Voice Lines (ElevenLabs)** (key in `.elevenlabs_key`). Makes UNIT-7's lines and the
   engineer's lines (`Resources/Voice/<lang>/player/`, second voice, `-nbPlayerVoice <id>` to change it).
2. Whatever is still missing (free quota used up), for free: `pip install edge-tts piper-tts` then `python3 tools/free_voices.py`
   (Edge neural voices incl. Uzbek, then offline Piper, then espeak-ng). It never overwrites existing clips.

Dev keys (editor / development build): F5 hunt, F6 door, F7 behind you, F8 fake crash, F9 random event, F10 listen, F11 breaker, F12 crawl hunt.
All sounds are generated in code; no external assets are required.
