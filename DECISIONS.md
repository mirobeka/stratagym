# DECISIONS.md

The log of important decisions of Stratagym. Every decision has a number `D-NNN`, a date and a
status (**active** / **superseded by D-XXX** / **dropped**). New decisions are added at the end
of their section with the `/decision` skill.

The first six entries were written on 2026-12-10 from the code, the git history and the
conversations of the first two days of the project.

---

## Licensing and game content

### D-001: Nothing from the game is committed or shipped; game data comes from the player's own install
**Date:** 2026-12-09 · **Status:** active; since D-023 the default sounds are the app's own, and a beep is left only for a kind without a file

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
**Date:** 2026-12-10 · **Status:** active; "shows its name" is replaced by D-010, and there are 111 icons since then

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

### D-007: The interface is built with Unity's own UI Toolkit and Input System; no Asset Store packages
**Date:** 2026-12-10 · **Status:** active

**Decision:** Screens, dialogs and the remapping of controls are written in the project with
what Unity ships: UI Toolkit and the Input System package. Nothing bought on the Asset Store is
added to the project.
**Why:** The repository is public and its code is MIT (D-004). The Asset Store license does not
allow publishing a package's files in a public repository, and leaving them out would mean
that nobody but Miro could build the project.
**Rejected alternatives:** The purchased interface and input packages Miro uses in other
projects, offered for the interface rework of 2026-12-10: quicker to start with, but not
publishable.
**Consequences:** A missing piece of interface is written here (`Assets/Scripts/Trainer.cs`,
`Trainer.Dialogs.cs`, `Controls.cs`). Third-party code under a license that allows
redistribution stays possible under the rule of D-004.

### D-011: The application icon is the Orbital Precision Strike stratagem icon
**Date:** 2026-12-10 · **Status:** active

**Decision:** The exe and its window carry `Assets/AppIcon.png` (Default Icon of the Player
Settings): the Orbital Precision Strike icon of the nvigneux set, drawn on a black tile with a
border in the app's yellow, the way the app shows a chosen stratagem.
**Why:** The build had Unity's default icon. Miro chose this stratagem's icon for the app.
**Rejected alternatives:** The icon as it is, on a transparent background: its white arrow
disappears on a light desktop or folder.
**Consequences:** The app icon is third-party material like the other icons (D-003): it is
listed in `THIRD_PARTY_NOTICES.md` and credited in the README, and it goes if the icons have to
go. It is a stratagem icon, not the game's logo or key art, which stay out of the project. A
new picture is rendered from the SVG again; the import settings in its `.meta` keep it
uncompressed.

### D-021: Controller buttons are shown as pictures from Kenney's Input Prompts (CC0)
**Date:** 2026-12-11 · **Status:** active

**Decision:** Whatever the app shows of a controller is a picture, never a name in text: in the
hints, the prompts of practice and Settings. The pictures are 58 files of Kenney's "Input
Prompts" 1.5a, copied unchanged into `Assets/Resources/Glyphs/`: Xbox and PlayStation, with the
DualSense and the PlayStation controllers before it each having their own Create or Share,
Options and touchpad. Keys and mouse buttons stay key caps drawn in code.
**Why:** Miro: use icons for all controller elements; do not write "Touchpad", show its icon.
Until now the app drew the D-pad and the face buttons itself and wrote every other control as
text on a cap. The pack is released under CC0, so it can be kept in a public repository and
shipped in a build.
**Rejected alternatives:** Official glyphs: no platform holder offers a set that anyone may
use (looked for on 2026-12-11; Sony's come with its developer programme, Microsoft publishes
naming rules but no glyph download with terms of use). Drawing every control in code: a touchpad
or a stick pushed one way does not come out well that way. Pictures for keys too: a cap shows
the letter of the player's own keyboard layout, a picture cannot.
**Consequences:** Third-party material: `THIRD_PARTY_NOTICES.md` has the version, the source and
the SHA-256 of the archive, and the README and Settings > About credit Kenney, which the license
does not ask for. CC0 covers the drawings; the button names and symbols stay trademarks of Sony
and Microsoft and are used only to say which button to press. A control without a picture
(`PadGlyphs` in `Assets/Scripts/Trainer.cs`) shows its name on a cap. The import settings in the
`.meta` files are not Unity's defaults: mipmaps and no compression, for clean edges at a third
of the size.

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

### D-012: The game's music plays in the menu and in practice, imported like the sounds
**Date:** 2026-12-10 · **Status:** active

**Decision:** "Import game sounds" also brings two pieces of the game's music from the player's
install (D-001). The loadout menu plays what the game event `music_menu_loop_play` plays, the
game's menu music; practice plays `music_loadout_enter`, the music of choosing stratagems
before a drop. `Assets/Scripts/Music.cs` plays each the way the game does: the event's playlist
of recordings, every one started so that its entry cue falls on the exit cue of the one before,
the lead-in over the tail. The volumes are the game's mix against the arrow sounds, as in D-006
(-6.5 dB and -13 dB).
**Why:** Miro asked for music: the menu's in the menu and, in practice, "something more
dramatic but not ultra action". The loadout screen is the moment of the game the app trains,
and its music is neither the calm of the menu nor battle music. The agent cannot hear: the
pieces were chosen by the names and the structure of the game's music events. Checked by
recording the PC's output: both pieces match the playlist to the sample and at the intended
level. Whether the choice sounds right is Miro's to say.
**Rejected alternatives:** Battle music (layers that follow the intensity of a fight: too much
action). The theme of the hellpod launch (plays once, does not loop). Music shipped with the
app or made for it (D-001, and it would not be the game's). The calmer variant of the same
screen (the switch value `bridge_hellpod_map`) is the one to try if this one is too much.
**Consequences:** The import adds 17 recordings, about 160 MB in the `Sounds` folder, and the
app holds them decoded in memory, about 250 MB (a `// ponytail:` in `Music.cs` names the way
out). Without the import there is no music. Departures from the game: when the screen changes,
the old piece fades out over 2 s and the new one starts from its beginning, and the
four-channel recordings are mixed down to stereo. The player's setting (Settings > Game sounds)
is the music on or off, kept in `PlayerPrefs` ("musicOn"); while it is off nothing is loaded.
There is no volume setting: Miro wants only on and off (2026-12-11), so the music always plays
at the game's own level. Another piece is a row of segments in `Music.cs`: media ids and cue
times from the game's music banks.

### D-023: The app has sound effects of its own, generated with ElevenLabs
**Date:** 2026-12-11 · **Status:** active

**Decision:** While the game's sounds are not imported, the app plays sound effects of its own
instead of beeps. Miro generates them with the ElevenLabs sound effects generator. The files are
in `Assets/Resources/Sfx/`, named like the game's sounds (`select1.wav`), and are committed
with the rest of the app. Imported game sounds still come first, and a beep is left for a kind
that has no file.
**Why:** Miro: the default beeps are terrible. Miro wants the files in the repository; he gave
no reason, the plain one being that a clone then builds the app a player gets.
**Rejected alternatives:** Keeping the files out of the repository, ignored by git and only in
builds made on Miro's machine. The agent proposed that after reading the ElevenCreative Terms
(Exhibit 4, last updated 2026-10-09, read on 2026-12-11): generated sound effects may be used
combined with other material, but not distributed "on a standalone basis", as "isolated audio
files or samples" or in a collection of sounds, on any plan. The text does not say what the
files of an app in its public repository are. Miro decided to commit them and accepts that
risk. A CC0 sound pack: not looked at, Miro chose to generate; it is the way out if the files
ever have to leave the repository.
**Consequences:** The sounds are not under the MIT license and are not offered apart from the
app; `THIRD_PARTY_NOTICES.md` says so, and it, the README and Settings > About name ElevenLabs,
which a free plan requires (a free plan also allows non-commercial use only). A file goes in as
generated: the app cuts the silence around it and sets its level, the one the game's sounds of
that kind have (`OwnLevel` in `Assets/Scripts/Trainer.cs`). The variants of a kind are its
files, played with a small random change of pitch and volume; `input` is one note played up a
scale. "Beeps are the default" of D-001 no longer holds. On 2026-12-11 `complete1` and `throw1`
are stand-ins made by the agent, the first put together from `input`, the second filtered
noise and nothing of ElevenLabs, and the hum of the armed ball has no sound of its own.

---

## Interface and controls

### D-008: Practice counts only the controls the player has bound; menus keep fixed keys
**Date:** 2026-12-10 · **Status:** active, changed twice: D-014 adds the left stick to the keys of the menus, and D-019 gives every direction the game's default next to the player's own, so "nothing else counts" no longer holds for the directions

**Decision:** The six controls of practice (Up, Down, Left, Right, Stratagem menu, Throw) can
be rebound in Settings, one binding each for the keyboard and mouse and one for a controller,
starting from the game's defaults (W/A/S/D, Left Ctrl, left mouse button; D-pad, LB, RT). In
practice nothing else counts. Moving around the menu and the dialogs cannot be rebound and
always takes WASD, the arrow keys and the D-pad; the app's other buttons are fixed as well.
**Why:** The app used to take WASD and the arrow keys at the same time. Miro wants that left to
the player, on a controller too: the game accepts a code only on the keys set in its options,
so practice should run on the same keys the player uses there.
**Rejected alternatives:** Several keys per direction accepted automatically (the behaviour
until now). Rebinding the app's own buttons as well: there is nothing to train on them, and a
bad binding could lock the player out of Settings.
**Consequences:** Binding a control that another control of practice already has swaps the
two. Changes are kept in `PlayerPrefs` ("binds"), "Reset to defaults" goes back to the game's.
Space no longer throws by default. Hints and prompts draw what is actually bound. A new control
of practice goes among the first `Controls.Rebindable` entries of `Act` in
`Assets/Scripts/Controls.cs`.

### D-009: The "Hold to input" option is removed; the call-in menu always needs its button held
**Date:** 2026-12-10 · **Status:** superseded by D-016 (holding is the default input type of the control, no longer the only one; the switch in the menu stays removed)

**Decision:** The "Hold to input" switch (Tab / View) is gone from the menu, the saved
settings and the README. A code can be entered only while the Stratagem menu control is held,
which is the game's default.
**Why:** With the switch off the call-in menu stayed open and the player only entered the
codes. Miro did not know what the switch was for and asked for it to be removed; holding the
button while entering a code is part of what is being trained.
**Consequences:** The freed button opens Settings (Esc / View). The value "hold" saved by older
versions is ignored. If a mode without holding is wanted again, it belongs to the controls in
Settings (D-008), not to a switch in the menu.

### D-010: A stratagem without an icon is not shown; stratagems the game gives one icon share its file
**Date:** 2026-12-10 · **Status:** active

**Decision:** The app lists only stratagems that have an icon. A line of
`Assets/Resources/stratagems.txt` may name the icon of another stratagem in a fourth field,
used where the game itself shows one icon for both (the drills, the uploads, the cargo
containers). A stratagem that has neither is left out of the menu and of practice.
**Why:** Six mission stratagems had no icon in the nvigneux repository and were drawn as a grey
tile with their name, which looked unfinished among the icons. Miro: use the same icon where
we know which one the game shows, and do not show the ones we do not have.
**Rejected alternatives:** Keeping the name tile and making it easier to read. Drawing our own
pictograms: against D-003, and they would not look like the game's.
**Consequences:** This replaces "A stratagem without an icon shows its name" in D-003. If the
icons ever had to be removed, the name tile has to come back first (it is in the history
before this change), otherwise the app lists nothing. Which stratagems share an icon was read
from helldivers.wiki.gg on 2026-12-10; that "Link Hellpods to Destroyer" is the wiki's
"Reinforcement Pods" is a guess from the identical code. Tactical Video Camera stays in the
list and appears once it has an icon. A name in a saved loadout that the app does not list is
dropped when it starts.

### D-013: In a loadout larger than the game's call-in menu, a thrown stratagem leaves the menu
**Date:** 2026-12-10 · **Status:** active

**Decision:** In practice with a loadout of more than 12 stratagems (`GameSized` in
`Assets/Scripts/Trainer.cs`) a stratagem disappears from the call-in menu once it is thrown,
and all of them come back when every one has had its turn. A loadout of up to 12 keeps its
whole menu all the time.
**Why:** Miro asked to hide the ones already done in the loadout with everything in it: with a
hundred rows on the screen the menu then shows what is still to come and gets easier to read as
the round goes on. A small loadout is practised the way the game shows it, and there nothing
leaves the menu.
**Rejected alternatives:** Hiding in every loadout: a loadout of four would shrink to one row
and stop looking like the game's menu. A switch for it in Settings: nobody asked for one.
**Consequences:** The limit of 12 is the one the app already had for "game-sized" loadouts,
which get the larger rows; that the game's menu never holds more is the agent's estimate, not
something Miro set. The menu is laid out again after every throw, so its rows move up and grow
as it empties.

### D-014: The left stick moves around the menus too
**Date:** 2026-12-10 · **Status:** active; "Practice is unchanged" is replaced by D-019, where the left stick is what the player's own directions start on

**Decision:** Moving around the menu and the dialogs also takes the left stick of a controller,
next to WASD, the arrow keys and the D-pad. Practice is unchanged: a stick counts there only if
the player has given its directions to the controls in Settings.
**Why:** Miro asked for thumbstick support. Binding a stick direction to a control of practice
already worked (D-008); what was missing was the menu, which a player who enters codes on the
stick could not move in without changing their grip.
**Consequences:** This changes one sentence of D-008 ("always takes WASD, the arrow keys and
the D-pad"); the rest of D-008 stands, and these keys still cannot be rebound. The stick is
read as one of four directions from half way out and keeps its direction until it comes most
of the way back (`StickDir` in `Assets/Scripts/Trainer.cs`), then repeats like a held key. The
right stick does nothing.

### D-015: Full screen is a borderless window, switched with F11 or in Settings
**Date:** 2026-12-10 · **Status:** active; changed by D-025: there is full screen only while the app does not stay in the tray, and by default it does

**Decision:** Full screen is Unity's `FullScreenWindow`: a window without a border over the
whole display, at the display's own resolution. F11 switches it anywhere in the app, and so
does the new Display tab of Settings. Unity saves the mode itself, so the app starts the way it
was left; the app saves only the window to come back to: its size, or that it was maximized.
**Why:** Miro asked for full screen. A borderless window switches at once, leaves the desktop's
resolution and the other windows alone, and an app that only draws an interface gains nothing
from exclusive mode.
**Rejected alternatives:** Exclusive full screen (a mode switch on every Alt+Tab, for no gain).
A list of resolutions (there is nothing to choose at the display's own). A full screen setting
of the app's own in `PlayerPrefs`: Unity already keeps one, and its own Alt+Enter would go past
ours.
**Consequences:** F11 does not switch while the player has F11 bound to a control of practice.
The size of the display comes from `Screen.mainWindowDisplayInfo`: `Screen.currentResolution`
is the size of the window while the window is maximized, and full screen made from it was a
stretched picture (found on 2026-12-10). Checked with a real F11 press from a maximized window,
over a restart and back. Alt+Enter is Unity's own switch and was not tried.

### D-016: The Stratagem menu control has an input type, Hold or Press, as in the game's settings
**Date:** 2026-12-10 · **Status:** active

**Decision:** Settings > Controls has a row "Stratagem menu: input type" under the control, with
one value for the keyboard and mouse and one for a controller. Hold, the default, is what the
app did until now: the call-in menu is open while the control is held. With Press one press
opens the menu, and it stays open until the code is complete or the control is pressed again.
**Why:** Miro asked for a "sticky stratagem menu", named the way the game's settings name it.
The game has no setting called sticky: every binding in its controls has an "Input type" (Hold,
Press, Tap, Double Tap, Long Press, Release), and "Open stratagem list" set to Press is how a
player keeps the menu open without holding. Who plays that way should practise that way. The
words were read from the text tables of the game.
**Rejected alternatives:** The game's other input types: nobody asked for them, and how the
game times a tap or a long press would be a guess. A switch in the loadout menu: that is what
D-009 took out, and D-009 already said that a mode without holding belongs to the controls.
**Consequences:** This replaces the rule of D-009 that the menu always needs its button held;
the old switch stays removed. The value is in `PlayerPrefs` ("menuType0" for the keyboard and
mouse, "menuType1" for a controller) and "Reset to defaults" puts Hold back. The hints and the
prompt of practice say "Press" or "Hold". That a wrong arrow leaves the menu open, and that the
menu has to be opened again for every stratagem, is the app's behaviour with Hold carried over;
it was not compared with the game.

### D-017: Practice is a mission with an end and a summary
**Date:** 2026-12-10 · **Status:** active; its length ("whole turns until at least 20") is superseded by D-022, where the player chooses it

**Decision:** A round of practice ends. It goes through the loadout in whole turns until at
least 20 stratagems are called in (`MissionSize` in `Assets/Scripts/Trainer.cs`): a loadout of
6 is gone through four times, one of more than 20 once. A bar at the top shows the progress as
"N% LIBERATED". At 100% a dialog titled "MISSION COMPLETED" (`ShowVictory` in
`Assets/Scripts/Trainer.Dialogs.cs`) shows the time in the mission, the average and the best
time, accuracy, mistakes, the best streak and the three stratagems with the highest average
time, and offers "Again" and "Loadouts".
**Why:** Miro: add a victory screen with stats, similar to the game's, so that practice is not
endless, and the percentage is "liberated". An end gives a round a result to look at, and the
slowest stratagems say what to practise next. The words are the game's own ("#% LIBERATED",
"MISSION COMPLETED", "In-mission time").
**Rejected alternatives:** The same number of call-ins for every loadout: it would stop in the
middle of a turn, so some stratagems would come up more often than others. A setting for the
length: nobody asked for one. Stars, a rating or records kept from one mission to the next: not
asked for, and a rating needs a par time per stratagem that nobody has measured.
**Consequences:** The length of 20 and the choice of stats are the agent's, to be corrected
once Miro has played a few missions. Leaving with Esc or B before the end shows no summary, and
nothing of a mission is saved. The summary has no sound or music of its own: the game's music
for the end of a mission is not among the imported recordings (D-012).

### D-018: ALL is the app's own loadout and always holds every stratagem
**Date:** 2026-12-10 · **Status:** active

**Decision:** The loadout named ALL is made by the app instead of being a saved choice of the
player: it is always the first loadout, always holds every stratagem the app lists, and cannot
be deleted. Nothing can be switched off in it; only its order is the player's and is kept.
Switching a stratagem or a category there is refused with a line that says to make a new
loadout.
**Why:** Miro found that ALL did not have every stratagem selected. It was an ordinary loadout,
saved with the 110 stratagems of its day, and the six added to `stratagems.txt` later never got
into it. A loadout called ALL that is not all would be wrong again every time the list grows.
**Rejected alternatives:** Adding new stratagems to the saved ALL once, by remembering which
ones the app already knew: more saved state, and an ALL emptied by hand would still be wrong.
Keeping ALL editable and adding a "select everything" button: the name would be untrue again
after the next update.
**Consequences:** A stratagem added to the list appears at the end of ALL and in no other
loadout. A saved loadout named ALL from an older version becomes this one and keeps its order;
what was switched off in it is on again. The app always has this loadout, so the old rule that
the last loadout cannot be deleted is gone with it.

### D-019: A direction has the game's default, which is fixed, and a second control that is the player's
**Date:** 2026-12-11 · **Status:** active

**Decision:** In practice a direction is entered in four ways at the same time. W, A, S, D and
the D-pad, the game's defaults, always work and cannot be changed. Next to them every direction
has a control of the player's own on each device, which starts on the arrow keys and on the left
stick and is the one changed in Settings > Controls. The Stratagem menu and Throw keep one
control per device.
**Why:** Miro: the bindings have to be active four at once, WASD, the arrow keys, the D-pad and
the thumbstick; for each device the two most usual ones, one of which the player can still
change while the other is the default and stays. Somebody who starts the app for the first time
can then enter a code the way they do in the game without going to Settings first.
**Rejected alternatives:** The other way round, the arrow keys and the stick fixed and the
game's defaults to change (the agent's first reading): Miro's own saved controls had the arrow
keys on the changeable ones, and W, A, S, D would have stopped working for him. More than one
changeable control per direction: not asked for.
**Consequences:** This takes back, for the four directions, "in practice nothing else counts"
of D-008 and its rejection of several keys per direction. A default that the player puts on
another control is that control only (`Controls.Taken` in `Assets/Scripts/Controls.cs`): a W
that throws is no longer Up. A direction that an older version saved on its own default is read
as not changed. The left stick is read by the app as one of four directions (`Controls.Update`)
and never by the Input System, which takes each axis by itself and calls a push between two
directions a press of both. Settings shows the fixed control fainter next to the player's own,
and the hints of practice show both.

### D-020: On a controller practice is left with Start instead of B; a PlayStation controller has Start on its touchpad too
**Date:** 2026-12-11 · **Status:** active

**Decision:** In practice B / Circle no longer goes back to the loadout menu. Menu / Options
does (`Act.Leave` in `Assets/Scripts/Controls.cs`), the button that began the practice. With the
input type Press (D-016) B / Circle closes an open Stratagem menu, and that is all it does in
practice. On a PlayStation controller whatever is on Start, beginning practice and leaving it,
is on the touchpad as well, pressed, and the hints show the touchpad. The keyboard keeps Esc,
and in dialogs B / Circle still closes.
**Why:** Miro: with the menu that stays open, players press East to close it and cancel their
run with it; leaving has to be on another button, and a PS5 controller is to have Start on its
touchpad. On the keyboard he sees no such problem.
**Rejected alternatives:** A "leave the mission?" question on B: one more dialog, and the reflex
would still interrupt the run. B without any use in practice: the press is meant to close the
menu, so it closes it.
**Consequences:** B / Circle, Start and the touchpad cannot be given to a control of practice.
That B closes the Stratagem menu follows what Miro says players expect; whether the game does
exactly that was not checked. Options keeps working on a PlayStation controller, only the hint
shows the touchpad. The touchpad was checked with a simulated PlayStation controller (`-shots`),
not with a real one.

### D-022: The player chooses the length of a mission when it begins, and the loadout keeps the choice
**Date:** 2026-12-11 · **Status:** active

**Decision:** Begin opens a dialog titled "MISSION" (`AskMission` in
`Assets/Scripts/Trainer.Dialogs.cs`) with the length of the mission: 10, 20, 30, 50 or 100
call-ins, or the whole loadout once (`MissionLengths` in `Assets/Scripts/Trainer.cs`). It comes
up set to what the player chose for that loadout the last time, with the cursor on Start: a
second Enter, or Start on a controller, begins at once. A mission is exactly as many call-ins as
chosen. A loadout the player has not chosen for has the default, which the dialog also names:
20, or the whole loadout if it holds more than 20.
**Why:** Miro wants to choose the length of one mission in a new dialog that remembers the
default and the value he changed, and to click it away quickly when everything is as it should
be.
**Rejected alternatives:** One length for all loadouts: ALL wants "whole loadout" and a loadout
of six wants a number, so the dialog would need changing at every switch and could not just be
clicked away. A setting in Settings: out of sight when a mission begins. Rounding the length up
to whole turns, as D-017 did: the mission would be longer than the number chosen.
**Consequences:** This replaces the length of D-017 ("whole turns until at least 20") and its
rejection of a setting for the length; the rest of D-017 stands. Where the length is not a
multiple of the loadout, some stratagems come up once more than others. The choice is the third
field of the loadout's line in `PlayerPrefs` ("loadouts") and is kept as soon as it is changed,
also when the dialog is then cancelled. "Again" in the summary starts a mission of the same
length without asking. That the length is kept per loadout, the list of lengths and the exact
count are the agent's choices, not Miro's words.

### D-025: Stratagym stays in the tray, and Ctrl + Alt + the code of Reinforce brings it up
**Date:** 2026-12-11 · **Status:** active

**Decision:** By default the app stays in the notification area of the taskbar: closing its
window hides it, its icon there shows it again and has Quit, and a second start shows the copy
that is already running. An app that stays in the tray is always a window. A shortcut shows the
window from anywhere and hides it again: Ctrl and Alt held and the code of Reinforce, on W, A,
S, D or the arrow keys. Settings > Display switches the tray and the shortcut off and has "Start
with Windows", off by default, which starts the app hidden.
**Why:** Miro wants the app at hand while Helldivers 2 runs: waiting for something, a player
brings it up, practises a little, sends it away and plays on. He asked for the tray as the
default, for a window instead of full screen there, and for "Ctrl + the code of Reinforce".
That alone is what calls in Reinforce in the game with its default controls, and the app would
have come up over every call for reinforcements: Miro chose the same with Alt added.
**Rejected alternatives:** All five arrows as hot keys of Windows: a hot key is taken away from
every other program, and Ctrl + Alt is AltGr, which types letters on many layouts. A low-level
keyboard hook: it sits in the way of every key press of the PC, the game's too. Raw input: it
goes to one window of a process, and Unity has it. Unity running in the background to listen:
it would draw all the time. A plain hot key such as Ctrl + Alt + S: offered, Miro took the code.
A shortcut on a controller: the call-in button with the code on the D-pad is the game's input.
**Consequences:** `Assets/Scripts/Tray.cs` is a thread of its own with a window that is never
shown. It only looks at the first four arrows (`GetAsyncKeyState`, and only while Ctrl and Alt
are down); the fifth is a hot key for as long as the four before it stand, because the message
of a hot key is what lets a program in the background come to the front. No key is kept from the
game by the four that are looked at. While it is hidden the app stands still, because Run In
Background stays off: it gives up the controller and the music. Measured on Miro's PC: 1 to 3 %
of one processor core, nearly all of it the thread with which Windows reads a connected
controller, a working set of a few MB, and 0.9 to 1.1 GB still committed. This changes D-015:
with the tray on, F11 and the switch in Settings refuse, and an app that was left in full screen
becomes a window. A start by Windows (`-tray`) never shows the window: Unity shows and activates
its window whatever it is told, so from `SubsystemRegistration`, before that happens, the
window's messages go through `Tray.StartHidden`, which takes the showing out and gives the
keyboard back; the app goes to the tray once its menu is drawn. Unity cannot change the screen
mode of a hidden window (it shows the window and stops answering): an app left in full screen
starts in front of the player once, and the mode is changed only while the window has the focus.
"Start with Windows" is a value "Stratagym" under the `Run` key of the user, the only thing the
app writes outside its own key and folder. `tools/tray-check.ps1` drives a build through the
tray from outside; the app's own checks (CLAUDE.md) have no tray and do not look for another
copy. Not tried: the shortcut with the game in front, where its anti-cheat may keep the keys
from other programs and where the game does with Ctrl, Alt and the arrows what its own controls
say, and with a game run as administrator, where Windows keeps the keys back. That the shortcut
also hides the window, that the stratagem of a mission starts over when the window is back, the
note shown once at the first closing, "Start with Windows" and the one copy are the agent's
choices, not Miro's words.

---

## Distribution

### D-024: Releases are a zip on GitHub Releases, built from the tagged commit
**Date:** 2026-12-11 · **Status:** active

**Decision:** The app is distributed as a zip attached to a release of the GitHub repository,
which Miro made public that day. `tools/release.ps1` makes it: it builds an export of the commit
HEAD points to, not the working folder, and publishes the zip under the tag `v<version>` on that
commit.
**Why:** The repository is the project's public face and where its notices send a rights
holder; a release there costs nothing more and ties a download to its source. Building an
export keeps out whatever git does not track: Miro's own `Builds\` folder holds 172 MB of
imported game audio, which a zip of that folder would have passed on (D-001).
**Rejected alternatives:** itch.io, discussed as a second place for the same zip, for players
who look for such a tool themselves: not decided, GitHub comes first. A release whose tag points
to an older commit than the one built (possible while `main` was not pushed): the public source
would not be the app in the zip.
**Consequences:** The version is `bundleVersion` of the Player Settings, which the app shows in
Settings > About; the first release is 1.0 by Miro's choice, and a new one means raising it. The
zip holds one folder, `Stratagym`, without a version in its name, so that extracting over an
older version keeps the `Sounds` folder. The script stops on a sound file, FFmpeg or a filediver
that `THIRD_PARTY_NOTICES.md` does not record. The exe is not signed: Windows SmartScreen warns
at the first start, and the release text, which is the agent's wording, says so. The agent's
advice for itch.io, not a decision: no payments there (fan project; a free ElevenLabs plan
allows non-commercial use only, D-023).
