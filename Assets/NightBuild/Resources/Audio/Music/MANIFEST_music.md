# NightBuild music manifest

Every file here was composed and synthesized by `tools/audio/gen_music.py`. They are original works with no samples, no quotations and no imitation of existing songs or anthems. The project dedicates them to the public domain under CC0.
Format: stereo Ogg Vorbis, 48 kHz, quality 6. To regenerate them, run `python3 tools/audio/gen_music.py [menu explore hunt chase street radio1 radio2 radio3 tbc stinger]`. Seeds are fixed. WAV masters are written to `/home/claude/audio_src/music/` and are not committed.

Loudness figures were measured on the OGG files with ffmpeg `ebur128=peak=true`. "Peak" is the true peak in dBFS.

| File | Use | Duration | Loop | Tempo / key | Integrated LUFS | Peak dBTP | Source |
|---|---|---|---|---|---|---|---|
| nb_mus_menu.ogg | Main menu, the signature theme | 145.45 s (40 bars) | yes | 66 bpm 4/4, D minor (bII Eb Phrygian colour) | -18.0 | -7.5 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_facility_explore.ogg | Wandering the institute, dark ambient | 144.00 s (36 x 4 s) | yes | free time (60 bpm grid), D Phrygian drone | -24.0 | -9.0 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_hunt.ogg | Robot near or hunting, tension | 72.00 s (36 bars) | yes | 120 bpm 4/4, D Phrygian | -18.0 | -5.1 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_chase.ogg | Full chase | 54.86 s (32 bars) | yes | 140 bpm 4/4, D minor | -16.1 | -3.1 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_street.ogg | Finale, foggy night street | 132.63 s (56 bars) | yes | 76 bpm 3/4 waltz, A minor | -22.0 | -11.0 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_radio_01.ogg | Radio prop: tuning in, music-box menu motif, drifting away | 15.00 s | no | ~70 bpm, D minor fragment | -20.1 | -11.1 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_radio_02.ogg | Radio prop: shortwave interval signal and numbers-station-style beep groups (no voices) | 12.50 s | no | D minor interval signal, 1 kHz tones | -20.1 | -10.0 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_radio_03.ogg | Radio prop: street-waltz fragment, interference, set switches off | 17.95 s | no | 76 bpm 3/4, A minor fragment | -20.0 | -11.1 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_tbc.ogg | "To be continued" ending sting | 14.90 s | no | 60 bpm, D minor (Dm-Bb-Eb-Dm) | -18.0 | -4.7 | composed and synthesized by gen_music.py, original, CC0 dedication by project |
| nb_mus_stinger_discovery.ogg | Stinger: the empty chair is discovered | 3.69 s | no | cluster D-Eb-Ab-A, sliding down | -16.0 | -1.5 | composed and synthesized by gen_music.py, original, CC0 dedication by project |

## Musical notes
- The **signature motif** is A-D-E-F (D minor). It is the menu melody, the chase lead, the brass line in the hunt cue, the motif fragments in the explore cue, the radio_01 broadcast and the TBC sting, so all the cues are related.
- The street waltz is a separate A-minor theme (A minor is the dominant-minor of D). Celesta plays the first section, then celesta and choir, then music box. The sound is muffled at the start and end of the loop, like a memory heard on an old radio.
- Each loop is rendered circularly: the note and reverb tails at the end are wrapped into the start, and the wow/flutter, noise beds and filters are periodic over the loop. When I checked the decoded OGGs, the high-frequency energy at the loop point matched the energy at other bar starts, so the loop points should not click.

## Unity notes
- All music is 2D: AudioSource `spatialBlend = 0`, and loops use `loop = true`. Exceptions are the radio_* one-shots: they belong to a radio prop and can be 3D (`spatialBlend = 1`, logarithmic rolloff, min distance about 1 m).
- Import settings: loops use Load Type *Streaming* and Vorbis. The stinger and TBC can use *Compressed In Memory*.
- explore, hunt and chase can run as three sources playing together, crossfaded by robot distance (explore -> hunt -> chase). The gains below are suggested starting values, not tested:
  - explore: full when the robot is far, fading out between 25 and 15 m.
  - hunt: fades in between 25 and 15 m, full from 15 to 8 m, fades out by 5 m or when the robot gets line of sight.
  - chase: takes over when the chase starts. Fade in over about 0.5 s and out over about 3 s.
  The three loops have different lengths, so crossfade on volume only. Don't try to keep them sample-synced.
- Before screamers, duck the music to near silence (about -30 dB, 0.2 s fade) for about 1.5 s before the scare. Let the screamer hit in silence, then bring the music back over about 2 s.
- The stinger is meant to play over ducked music (about -10 dB). TBC is meant to play after the street music has faded out.
