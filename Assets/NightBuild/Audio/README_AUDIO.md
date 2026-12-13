# Recursive Improvement: audio pack (v2, real recordings)

v2 (2026-12-13): rebuilt from REAL recordings and real instrument samples (Little Nightmares direction:
close detailed foley, long natural reverbs, lots of silence, no limiting; true peak <= -1 dBTP everywhere).
v1 synth generators (gen_*.py) are kept only for the siren, loudspeaker, Geiger and tinnitus. v2 scripts: tools/audio/v2_*.py.
NEW: Player/ (184 footsteps per surface walk/run/crouch, jump, land, scuff, cloth, discrete breaths) and
Scripts/NBFoley.cs + Editor/NBFoleySetup.cs (menu NightBuild/Audio/Assign Player Foley). NBFoley replaces
NBAudio.Footstep() and the NBAudio.Breathing() loop in NBPlayer: see the note at the top of NBFoley.cs.
Credits: Oculus Audio Pack 01 (CC BY 4.0), VocalSet choir (CC BY 4.0), OpenAIR IR (CC BY) must appear in game credits (ThirdParty/CREDITS.txt).

## v1 notes (folders and integration still apply)

133 OGG files, 48 kHz. Everything is free to ship: synthesized files are original (CC0 by project);
Recorded/ is CC0 or CC BY 4.0 (one credit line needed, see ThirdParty/CREDITS.txt).
Per-file details, loudness and purpose: MANIFEST_*.md in each folder and Recorded/LICENSES_recorded.md.
Regenerate: `python3 tools/audio/gen_scare.py`, `gen_ambience.py`, `gen_music.py` (numpy, scipy, soundfile, ffmpeg).

## Folders
- Scare/   big stings (2D stereo, very loud), kill sequence, false alarms (3D), chase start/end, heartbeat, breathing, whispers (3D), tinnitus
- Robot/   servo, head snap, freeze lock, jaw, footsteps tile/concrete/asphalt, run, chair creak, power on/off (all mono 3D)
- Ambience/ zone beds (stereo loops), point sources (mono 3D loops), one-shots
- Music/   menu, facility explore, hunt, chase, street, radio clips, TBC, discovery stinger (2D)
- Recorded/ real CC0/CC BY recordings: layer them with the synth ones (metal screech, robot steps, door creak, drips, wind in metal building, train, dog)

## Integration (suggested)
- Folder is NOT under Resources: assign clips in the inspector / scene builder, or move to Resources/Audio if loading by name.
- Import: mono 3D one-shots Decompress On Load; beds and music Streaming, Vorbis quality ~70; leave Force To Mono OFF.
- 3D sources: spatialBlend 1, Logarithmic rolloff. Robot steps/servo min 2 max 30. Lamps/tubes min 1 max 12. Whispers min 0.5 max 6.
- Zone beds: one 2D AudioSource per zone, crossfade 2-3 s on trigger enter. Lab: nb_amb_lab_basement; corridors: nb_amb_corridor + nb_src_fluorescent_tube near fixtures; hall: nb_amb_assembly_hall; servers: nb_amb_server_hall; CCTV: nb_amb_cctv_post; breaker: nb_amb_breaker_room; street: nb_amb_street_night + nb_src_sodium_lamp_buzz per lamp + nb_os_dog_bark_far/nb_os_train_far on random timers (30-90 s).
- Music by robot distance: explore -> hunt (robot within ~25 m or hunting) -> chase (chasing). Crossfade 1.5 s. Street: nb_mus_street. Menu: nb_mus_menu. Ending: nb_mus_tbc.
- SCREAMER recipe (headphones): duck music+beds to near 0 over 1-1.5 s (nb_amb_room_silence only), then play nb_scare_sting_0X 2D at full volume, camera shake same frame, then nb_tinnitus at 0.4 and fade beds back in over 4 s. Don't use the same sting twice in a row.
- Attack/kill: nb_scare_kill 2D, exactly synced to the lunge start.
- Robot freeze mechanic: when it becomes seen play nb_robot_freeze_lock (3D); while moving unseen loop nb_robot_servo_loop + steps every 0.45 s (run every 0.28 s), material by floor tag.
- Blackout: nb_os_power_out, later breaker: nb_os_power_on.
- Menu: show "play with headphones" screen first.
