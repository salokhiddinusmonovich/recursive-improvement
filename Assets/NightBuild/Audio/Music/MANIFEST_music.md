# NightBuild music manifest (v2)

v2 replaces the v1 Python-synth score. Every cue is an original composition, rendered from **real instrument recordings** (multisamples) by `tools/audio/v2_music.py`. Nothing quotes an existing song or anthem.
Direction: Little Nightmares-style sound design meets late-Soviet melancholy. The textures are music box, bayan/accordion, harmonium, low brass, bowed metal, wordless voices and an old honky-tonk piano. The mixes are sparse, with big reverbs and no horror string stabs.

Synthesis is used only for processing. That covers the reverb impulse responses (decaying filtered noise), filters, gentle saturation, tape wow (a modulated delay) and the radio band-pass. No note in any cue is synthesized.

- **Format:** stereo Ogg Vorbis, 48 kHz, q6.
- **Regenerate:** `python3 -I tools/audio/v2_music.py [menu explore hunt chase street radio1 radio2 radio3 tbc stinger]`. Seeds are fixed. Float WAV masters go to `/home/claude/audio_src/v2/music/` and spectrograms to `/home/claude/audio_src/v2_png/music/`.
- **Loudness:** ffmpeg `ebur128=peak=true` on the final OGG. There is no brickwall limiter. A soft peak compressor (max 4 dB, slow release) only runs if a cue's true peak would pass -1.2 dBTP. None of the v2 cues needed it.
- **Loops:** rendered circularly. Note and reverb tails, wow and filters wrap from the end into the start. I checked the decoded OGG seams by looking at sample jumps and at 6 kHz+ energy in 2-3 ms windows. The only energy at the seams is the downbeat onset of bar 1 (it rises over ~6 ms), with no click.

| File | Use | Duration | Loop | Tempo / key / form | Integrated LUFS | True peak dBTP | Max short-term LUFS | Instruments |
|---|---|---|---|---|---|---|---|---|
| nb_mus_menu.ogg | Main menu, the signature theme | 137.14 s (36 bars) | yes | 63 bpm 4/4, D minor (bII Eb colour). Intro, theme A (music box), theme B (bayan melody), theme A (solo tuba), theme B (music box alone) | -22.0 | -7.4 | -16.7 | music box (celesta + glockenspiel), button accordion, harmonium drone, tuba, low male "oo" choir, alto "oo", Francis Bacon honky-tonk piano, bowed vibraphone ring, bowed cymbal, vinyl surface noise |
| nb_mus_facility_explore.ogg | Wandering the institute, almost ambient | 144.00 s (36 x 4 s) | yes | free time, D Phrygian drone (D/A/Eb). The drone dips almost to silence at about 50 s and 90 s | -26.0 | -8.8 | -21.4 | harmonium drone swells, contrabass sustain, bowed vibraphone, wine glass, bowed psaltery, bowed cymbal, bowed brake drum, gong scrapes, chain grind, bass-drum rubs, far-away music-box motif fragments, far wordless low voices |
| nb_mus_hunt.ogg | Robot near / hunting | 80.00 s (32 bars) | yes | 96 bpm 4/4, D Phrygian. Heartbeat ostinato builds over 4 x 8 bars, then drops back for the loop | -22.0 | -5.0 | -17.1 | old piano low octaves + tuba staccato + muted frame drum (ostinato), ticking anvil / brake drum (yarn), orchestral bass drum, tuba pedal, trombone swells (D-Eb), horn A/Bb rub, accordion D/Eb cluster, timpani roll, gong, detuned music-box motif |
| nb_mus_chase.ogg | Full chase | 54.86 s (32 bars) | yes | 140 bpm 4/4, D minor. Drive, motif, break (bars 13-16), full, build | -18.0 | -2.9 | -16.1 | orchestral bass drums (taiko role) + timpani + frame drum, brake drum backbeat, anvil, metal hits, piano low 8th ostinato, trombone + tuba stabs, accordion cluster stabs, horn + trombone A-D-E-F motif, low "ah" choir in the break, gong, cymbal scrape, chain, bass drum and timpani rolls |
| nb_mus_street.ogg | Ch.2 foggy night street | 137.14 s (64 bars) | yes | 84 bpm 3/4 waltz, A minor (original 16-bar tune x 4: far piano + music box, bayan melody + oom-pah, piano over sustained bayan, music box over thinning bayan) | -24.0 | -9.5 | -20.4 | button accordion (bayan role), old honky-tonk piano, music box, harmonium bass, alto "oo" voices, vinyl noise. Everything is low-passed ~3.2 kHz with a 5.5 s reverb and tape wow for a far-away, foggy sound |
| nb_mus_radio_01.ogg | Radio prop: tunes in, menu theme (music box + accordion), drifts away into static | 15.00 s | no | 63 bpm, D minor | -20.0 | -11.1 | -17.2 | celesta/glock, accordion, harmonium, real radio static |
| nb_mus_radio_02.ogg | Radio prop: shortwave folk-ensemble fragment of theme B with deep fading | 12.50 s | no | 66 bpm, D minor | -20.0 | -12.7 | -18.3 | accordion melody + chords, tuba staccato bass, radio static |
| nb_mus_radio_03.ogg | Radio prop: street-waltz fragment on bayan, interference bursts, set switched off at 16.2 s | 17.98 s | no | 84 bpm 3/4, A minor | -20.0 | -12.2 | -18.0 | accordion, radio static, real switch click |
| nb_mus_tbc.ogg | "To be continued" ending | 15.00 s | no | ~54 bpm rubato, D minor: Dm, Bb/D, Eb, Dm | -20.0 | -8.2 | -17.9 | music box (slowing motif), harmonium chords, tuba, low "oo" voice, gong, bowed vibraphone ring |
| nb_mus_stinger_discovery.ogg | Stinger: the empty chair is discovered | 3.80 s | no | cluster D-Eb-A (low piano) + D/Eb/A music box up high | -15.2 | -1.7 | -14.7 | old piano low cluster, orchestral bass drums, gong fff, anvil, music box, bowed cymbal, trombone + tuba fff |

## Theme
- The **signature motif** is still A-D-E-F (D minor), now worked into a 16-bar theme. Theme A is the motif plus a C# leading-tone answer. Theme B is a falling line with a Phrygian Eb-D-C# turn. The motif appears in the menu, explore (far music box), hunt (detuned music box), chase (horns and trombones), radio_01/02 and TBC.
- The street waltz is a separate original A-minor tune (A minor is the dominant-minor of D).
- **Music box:** I found no CC0 music-box multisample. Its role is played by Neil Bickford's sampled celesta, two octaves above the written melody, with a quiet soft-mallet glockenspiel tine layer. Each note is detuned ±12-25 cents, with tape wow on top. It reads as a music box or toy celesta, not a literal cylinder box.
- **Bayan:** a real Hohner button accordion (FreePats) plays the bayan role. The VCSL/VSCO instruments are named one octave low ("C3" = middle C), and the accordion files are named one octave high. I measured every root (fundamental analysis) and corrected the octave and cents in code.

## Sources (all downloaded from GitHub; exact files are listed in `/home/claude/audio_src/v2/music/used_samples_*.json`)
| Source | Repo @ commit | Author | License | Files used |
|---|---|---|---|---|
| Versilian Community Sample Library (VCSL) | [sgossner/VCSL@c1ea7bcc3c](https://github.com/sgossner/VCSL/tree/c1ea7bcc3c7309650ab0da9d15c9cd1fbc4a4c7e) | Versilian Studios LLC (Sam Gossner et al.) | CC0 1.0 (repo LICENSE) | Glockenspiel soft C5/C6/G4/G5/G6. Vibraphone/Bowed E3, G3. Wine Glasses Slow D#4. Bowed Psaltery F#4. Anvil (9 hits). Brake Drum hammer/yarn/bowed (13). Gong 1 scrape. Suspended Cymbal 1 cresc 1.5 s / 2 s. Bass Drum 1 hits (8). Bass Drum 2 hits pp-ff + cresc. Frame Drum L hits / muted (8) |
| VS Chamber Orchestra: Community Edition (VSCO-2-CE) | [sgossner/VSCO-2-CE@440300901d](https://github.com/sgossner/VSCO-2-CE/tree/440300901dfe9275fd84e0b7763af1f8443ae62e) | Versilian Studios (Sam Gossner, Simon Dalzell, Elan Hickler) | CC0 1.0 (repo LICENSE) | Brass/Tuba sus (9) + stac (6). Brass/OldTrombone/Sustain (10). Brass/F Horn/sus (3). Strings/Solo Contrabass SusNV D1. Percussion: BDrumNewhit (8), timpani hits (10) + rolls (2), gongHit p/fff, gongscrape pp, susCymb1-bow 1-4, susCymb1-scrape, vibraring, bassdrum_rub 1/3. Miscellania Raw/Misc 1: metal_hit 3/4/10/11/14, chain_grind |
| Button Accordion HN | [freepats/button-accordion-HN@d70d16456f](https://github.com/freepats/button-accordion-HN/tree/d70d16456fd99305d1c24c612b205ab38846eb0f) | Jeff Stauffer (recording), michael02022 (processing), FreePats | CC0 1.0 | 16 of 17 sustain notes B3-G6 (looped with the SFZ loop points) |
| Piano FB (Francis Bacon player piano, honky-tonk) | [freepats/old-piano-FB@9707673c65](https://github.com/freepats/old-piano-FB/tree/9707673c65d8a52d7b374af807384005564a89f2) | Piotr Barcz (recording), roberto@zenvoid.org | CC0 1.0 | 33 notes A1-A6 |
| Euterpea Studio Harmonium | [evanyerburgh/euterpea-harmonium@a7cb611bed](https://github.com/evanyerburgh/euterpea-harmonium/tree/a7cb611bed18b94a7eb344d832501d110595c1ed) | Evan Yerburgh / Euterpea Studio, Yale CS | CC0 1.0 (repo LICENSE) | 12 notes (named C1-A#2). Note: Harmonium_F3/G3/E4.wav are empty in the repo and were skipped |
| A Sampled Celesta (mono subset) | [Digital-Defiance/copyist-celesta@b156e4645c](https://github.com/Digital-Defiance/copyist-celesta/tree/b156e4645c686e75b4e742081f220b77414f33bd) | Neil Bickford (original gitlab.com/Nbickford/a-sampled-celesta) | CC0 1.0 | 16 notes D5-G#7 |
| epic-choir (VocalSet-derived SATB vowels) | [thepok/epic-choir@38df98f5db](https://github.com/thepok/epic-choir/tree/38df98f5dbb170da6d8e3ea2d52c7170d2a2b8e3), release v1.0 zips A and B | thepok; VocalSet by Wilkins, Seetharaman, Wahl, Pardo | **CC BY 4.0** | B_oo_p (6 notes), B_ah_f D3/E3, A_oo_p A#4/C5/E5 |
| Micro Pack "Record Fuzzies" | [lavenderdotpet/CC0-Public-Domain-Sounds@f2b6264f9a](https://github.com/lavenderdotpet/CC0-Public-Domain-Sounds/tree/f2b6264f9ab89fabc266914c3654685d68c5a39b) | Benjamin Burnes (Abstraction) | CC0 1.0 | `Ambient Noise 1.wav` (1.5-13.5 s, steady part) |
| "Radio Noise 1" | [zuujis-cc0/opengameart-sound-effect-8@f6a6985c6e](https://github.com/zuujis-cc0/opengameart-sound-effect-8/tree/f6a6985c6e6afd51e6219e77f01a789f82cc0c66) | Kresiek The Furry (OpenGameArt) | CC0 1.0 | `radio-noise-1/radio_noise_loop.wav` |
| Oculus Audio Pack 01 | [facebookincubator/Meta-open-sound@514c926efe](https://github.com/facebookincubator/Meta-open-sound/tree/514c926efecdb3c7812bf00eedf8e5c8d61dd681) | Oculus VR, LLC (Meta) | **CC BY 4.0** | `corpora/oculus-audio-pack/ogg/MECHSwtch_SwitchSmallOff_OS_01.ogg` (radio_03 switch-off) |

### Required credits (CC BY 4.0)
- "Choir samples derived from VocalSet (Wilkins, Seetharaman, Wahl, Pardo 2018), CC BY 4.0, https://doi.org/10.5281/zenodo.1442513 - epic-choir by thepok". Modified: pitch-shifted, filtered, reverberated, mixed. Used in menu, explore, chase and TBC.
- "Oculus Audio Pack 01" by Oculus VR, LLC, CC BY 4.0. Modified: level, mixed. Used in radio_03.
(Also in `/home/claude/audio_src/v2/CC_BY_CREDITS_music.txt`.)

Per-cue use of the CC BY sources: the choir is in menu (bars 13-28), explore (two far swells), chase (break), TBC and street (alto "oo" in the third section). The Oculus switch is only in radio_03.

## Unity notes
- All music is 2D: `spatialBlend = 0`, and loops use `loop = true`. The radio_* clips belong to a radio prop and can be 3D (`spatialBlend = 1`, logarithmic rolloff, min distance about 1 m).
- Import: loops use Streaming + Vorbis. The stinger and TBC use Compressed In Memory.
- Crossfade explore -> hunt -> chase by robot distance and on volume only (the loops have different lengths). Suggested: explore full when the robot is far, out between 25 and 15 m. Hunt in between 25 and 15 m, out by 5 m or on line of sight. Chase fades in over 0.5 s and out over 3 s.
- Leave silences. Before a screamer, duck the music to about -30 dB (0.2 s fade) about 1.5 s before the scare, and bring it back over 2 s.
- Play the stinger over music ducked about -10 dB. Play TBC after the street loop has faded out.
