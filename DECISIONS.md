# DECISIONS.md

The log of important decisions of Stratagym. Every decision has a number `D-NNN`, a date and a
status (**active** / **superseded by D-XXX** / **dropped**). New decisions are added at the end
of their section with the `/decision` skill.

The first six entries were written on 2026-12-10 from the code, the git history and the
conversations of the first two days of the project.

---

## Licensing and game content

### D-001: Nothing from the game is committed or shipped; game data comes from the player's own install
**Date:** 2026-12-09 · **Status:** active

**Decision:** The repository and the builds contain no file from Helldivers 2. The game's
sounds and controller haptic presets are read from the player's own installed copy when the
player runs "Import game sounds", and are stored in a `Sounds` folder on that computer.
**Why:** The game's audio belongs to Sony and Arrowhead and may not be redistributed. A player
who owns the game already has the files, so the app only has to find and convert them.
**Rejected alternatives:** Shipping extracted sounds with the app (redistribution of game
assets). Recording or recreating the sounds (worse result, still derived from the game).
**Consequences:** Without the import the app must stay fully usable: beeps and plain haptic
pulses are the default. `Sounds/`, `Builds/`, `*.bnk`, `*.wem` and `*.haptic` are git-ignored.
Analysis output (extracted sounds, bank dumps) lives outside the repo. Identifiers such as
media ids and event names may be in the code. The project describes itself as unofficial and
not affiliated with Arrowhead or Sony.

### D-002: filediver is bundled as the unmodified binary of an official release, without FFmpeg
**Date:** 2026-12-09 · **Status:** active

**Decision:** `Assets/StreamingAssets/filediver/` holds `filediver.exe` exactly as published in
an official release of xypwn/filediver (now v0.7.74) together with its `LICENSE.txt`. The app
runs it for the import of D-001. The `ffmpeg.exe` from the same release archive is not bundled.
**Why:** filediver is under the BSD 3-Clause license, which allows redistribution of the
binary as long as the license text comes with it; StreamingAssets carries both into every
build. Writing our own Wwise bank reader was not worth it. FFmpeg would add GPL terms and
83 MB, and WAV output works without it (checked on 2026-12-10 with no FFmpeg on PATH).
**Rejected alternatives:** Downloading filediver by a script before a build (considered on
2026-12-10 to keep 41 MB out of the repo; rejected because bundling is allowed and simpler).
**Consequences:** Version, source and SHA-256 are recorded in `THIRD_PARTY_NOTICES.md` and are
updated with the exe. Only request `--audio-format wav` or `wwise`. A game update can break
the import until a newer filediver release exists; having the app download the latest release
itself is an open idea, not decided.

### D-003: Stratagem icons from nvigneux stay in the repository, credited and outside the code license
**Date:** 2026-12-10 · **Status:** active

**Decision:** The 105 stratagem icons (`IconsSvg/*.svg` and their PNG renderings in
`Assets/Resources/Icons/`) are the unchanged files of
nvigneux/Helldivers-2-Stratagems-icons-svg and stay in the repository. The README credits the
author, and `THIRD_PARTY_NOTICES.md` states the source commit, the author's permission and
that the icon designs belong to the owners of Helldivers 2. The MIT license of the code does
not cover them.
**Why:** The source repository has no license file, but its README invites reuse ("Feel free
to use them in your own projects !"). The icons are redrawings of the game's icons, so the
designs remain Sony's and Arrowhead's whatever the author allows. Comparable fan projects
publish the same icons; Miro accepts that level of risk for a free fan tool.
**Rejected alternatives:** Removing the icons from the repo and its history and downloading
them before a build (more work, and a build would redistribute them anyway). Extracting the
icons from the player's install like the sounds (not investigated; the game's own icons are
textures without readable names).
**Consequences:** New icons come from the same repository and keep their file content; the
source commit in the notices is updated. A stratagem without an icon shows its name. If a
rights holder objects, the icons are removed and the app falls back to names.

### D-004: The project's own code is MIT licensed, copyright FonoLabs
**Date:** 2026-12-10 · **Status:** active

**Decision:** The source code written for Stratagym is released under the MIT License,
"Copyright (c) 2026 FonoLabs". The license file says that third-party material and anything
belonging to Helldivers 2 are not covered.
**Why:** The repository is going public and code without a license cannot legally be reused.
MIT is the usual choice for a small fan tool and matches the permissive licenses of the things
it builds on.
**Rejected alternatives:** GPL-3.0 (no reason to force openness on forks of a small tool).
Publishing without a license.
**Consequences:** Code copied from elsewhere must be MIT-compatible and gets an entry in
`THIRD_PARTY_NOTICES.md`.

---

## Audio and haptics

### D-005: Haptics are one synthesized signal with a backend per controller; DualSense only over USB
**Date:** 2026-12-10 · **Status:** active

**Decision:** Every haptic effect is a waveform (48 kHz mono) mixed into one signal; a backend
takes it to the controller used last. DualSense on USB gets the waveform on its actuators
through the controller's Windows sound device; Xbox and DualShock 4 get its loudness as
rumble; DualSense over Bluetooth and the keyboard get nothing. The game's effects are not
recordings but 774-byte presets of Sony's Seismix synth, so the import copies the presets and
`Seismix.cs` renders them.
**Why:** The game uses the same structure (one signal, one output per controller type), and a
preset is game data that falls under D-001. Over Bluetooth the DualSense has no sound device,
and Unity's Bluetooth output report for it does not work. Miro: PC games support DualSense
haptics over a cable only, so that is acceptable.
**Rejected alternatives:** `SetMotorSpeeds` on a DualSense (Unity then disables its haptics).
Own HID output for Bluetooth (much work, still no real haptics).
**Consequences:** The synth is a reading of the presets: the layout and the pitch unit are
known from the data, the wave shape numbers and the pitch bend range are guesses until
compared with what the game sends to a controller. LFOs, filters and the arpeggiator are not
implemented because no preset in use needs them. The output queue adds about 60 ms; WASAPI is
the next step if that is felt.

### D-006: Sounds follow the game's own events and mix
**Date:** 2026-12-09 · **Status:** active

**Decision:** Which game sound plays at which moment of the app is taken from the game's sound
events (their names were worked out from the hashed ids in the banks), not chosen by ear: a
correct arrow plays `strat_stratagem_ball_input_correct` step 1 to 8, a finished code
`..._input_complete` with the looping hum of the armed ball, a wrong arrow `..._input_incorrect`,
the menu `hud_strat_menu_open/close`, and so on. Volumes are the game's own offsets in dB
against the arrow sounds.
**Why:** The agent cannot hear, and matching 4 000 sounds by ear was slow and wrong in places
(the wrong-arrow sound had been used for opening the menu).
**Consequences:** A new sound is added by finding its event and media ids, then listed in
`GameSounds`. Deliberate departures from the game: the hum of the armed ball fades out over
0.6 s at the throw instead of lasting until the ball lands, and switching a whole category
plays one sound instead of one per stratagem.
