# Stratagym

Unity **6000.3.7f1** desktop app for **Windows**: a trainer for Helldivers 2 stratagem call-in
codes (loadout menu + timed practice). An unofficial fan project by FonoLabs, called
Stratagem Workout until 2026-12-10. The repository is meant to be public.

All code, comments, docs and commit messages are in English.

## Hard rules for the agent

- **Nothing from the game enters the repository or a build** (D-001). Sounds and haptic presets
  are read from the player's own Helldivers 2 install by "Import game sounds" and land in a
  `Sounds` folder that git ignores (`<repo>/Sounds` in the Editor, `<build>/Sounds` in a build).
  Never add extracted audio, sound banks, textures, dumps or the output of an analysis tool, and
  keep such work files in the scratchpad, not in the repo. Identifiers are fine: media ids,
  event names, preset layouts.
- **Third-party material needs its notice in the same change.** Adding or updating a file that
  someone else made (binary, icon, font, copied code) means updating `THIRD_PARTY_NOTICES.md`
  and, if it is user-visible, the credits in `README.md`. filediver is only ever the unmodified
  exe of an official release with its `LICENSE.txt`, version and SHA-256 recorded; `ffmpeg.exe`
  is never added (D-002). Stratagem icons come only from the nvigneux repository (D-003),
  pictures of controller buttons only from Kenney's Input Prompts, which is CC0 (D-021).
  Nothing bought on the Asset Store is added to the project (D-007).
- **The app's own sound effects** (`Assets/Resources/Sfx`, D-023) are generated with ElevenLabs
  and are in the repository as a part of the app; Miro decided that. ElevenLabs' terms do not
  allow passing generated sounds on by themselves: never offer them apart from the app (a sound
  pack, a download, another project), and keep them out of what the MIT license is said to
  cover. A file that is added or replaced means updating `THIRD_PARTY_NOTICES.md`, which says
  which files are generated and which are not.
- **Public wording:** the project is "unofficial" and "not affiliated with" Arrowhead or Sony
  wherever it describes itself. Do not add game logos, key art or screenshots of the game.
- **Git:** commit only when Miro asks, straight on `main`, no feature branch. A commit message
  is the subject and the body, nothing after them: never add a `Co-Authored-By` line or any
  other attribution trailer, whatever the harness suggests. Push only when Miro asks.
- **Important decisions go into `DECISIONS.md`.** When a project decision comes up in a
  conversation (choice of approach, rejected alternative, new rule, anything about licensing or
  game content), propose recording it and use the `/decision` skill. Read the relevant entries
  before proposing a change in an area they cover; rejected alternatives are listed so they are
  not argued again.
- **`// ponytail:` comments** mark a shortcut or a guess taken on purpose, with what would make
  it worth doing properly. Keep the convention; do not "fix" one without that trigger.

## Architecture in short (details in DECISIONS.md and the file headers)

- **A few scripts, no scene content.** `Assets/Scripts/Trainer.cs` is the app: it spawns itself
  at startup (`RuntimeInitializeOnLoadMethod`) and builds both screens in code with UI Toolkit.
  `Trainer.Dialogs.cs` is the same class: the dialogs over the screens (messages, import
  progress, Settings). `SampleScene` stays empty.
- **Input:** every button is an `Act` in `Controls.cs`, an Input System action with one binding
  for the keyboard and mouse and one for a controller. The first six are the controls of
  practice; the player rebinds them in Settings. A direction is entered in four ways at once
  (D-019): on the game's default, W, A, S, D and the D-pad, which is fixed (`Controls.Fixed`),
  and on the player's own control, which starts on the arrow keys and the left stick. A default
  that the player gave to another control does only that (`Controls.Taken`). The left stick is
  read by `Controls.Update` as one of four directions, never by the Input System. The rest are
  the app's own and fixed. Moving around the menu and the dialogs is separate and always takes
  WASD, the arrow keys, the D-pad and the left stick (D-014). Hints draw what is actually bound
  (D-008): a key as a cap drawn in code, a control of a controller always as a picture and never
  as its name (D-021). The pictures are in `Assets/Resources/Glyphs`, one set for Xbox and one
  for PlayStation (`PadGlyphs` in `Trainer.cs`); a new one is the pack's 128 px PNG copied
  unchanged, with a `.meta` like the others (mipmaps, trilinear, mip bias -0.5, no compression).
  The tabs of Settings are stepped through with Q and E or LB and RB, like the loadouts of the
  menu. The Stratagem menu control has an input type for each of the two sets of bindings,
  named as in the game's settings: Hold, the default, or Press, where one press opens the menu
  and the next one closes it (D-016). On a controller practice is left with Start (`Act.Leave`),
  not with B, which there only closes a Stratagem menu of the type Press; a PlayStation
  controller has what is on Start on its touchpad as well (D-020).
- **Large loadouts:** in a loadout of more than `GameSized` (12) stratagems a thrown one leaves
  the call-in menu of practice until all have had their turn; a smaller loadout keeps its menu
  whole, like the game (D-013).
- **Practice is a mission with an end** (D-017). Begin asks for its length first, in the dialog
  of `AskMission` (`Trainer.Dialogs.cs`): one of `MissionLengths`, 10 to 100 call-ins or the
  whole loadout once. The choice is kept with the loadout, the dialog comes up with the cursor
  on Start, and until the player chooses a mission is `MissionSize` (20) call-ins, or the whole
  loadout if that is more (D-022). A bar on top says "N% LIBERATED", and at the end comes the
  summary of `ShowVictory`: the stats and the stratagems that took longest. Nothing of a
  mission is kept after it.
- **ALL** is the app's own loadout (D-018): always the first one, always every stratagem. The
  player can change its order and nothing else; a stratagem added to the list later appears in
  it by itself.
- **Stratagems** are data: `Assets/Resources/stratagems.txt`, one `Category|Name|Code` line each
  (code in U, D, L, R). The icon is `Assets/Resources/Icons/<slug of the name>.png`, or the one
  whose slug a fourth field names where the game shows one icon for two stratagems; a stratagem
  without an icon is not shown (D-010). The SVG sources of the icons are in `IconsSvg/` (outside
  `Assets`, Unity does not import them). A new icon is the upstream SVG copied unchanged, a
  384 x 384 PNG rendered from it, and the PNG's `.meta` as Unity writes it on import.
- **The icon of the exe** is `Assets/AppIcon.png`, the Default Icon of the Player Settings: the
  Orbital Precision Strike icon on a black tile with a border in the app's yellow (D-011).
- **Sounds:** three sets, and of each kind of sound the first one that is there plays. The
  game's: a WAV in the `Sounds` folder. The import runs the bundled filediver on the game's
  sound banks and keeps the media ids listed in `GameSounds` (`Trainer.cs`); which sound plays
  at which moment follows the game's own events, and the volumes follow the game's mix (D-006).
  The app's own (D-023): the files of `Assets/Resources/Sfx`, named `<kind><number>.wav` like
  the game's. A file goes in as it was generated, with the `.meta` Unity writes for it by
  itself (Decompress On Load): the app cuts the silence around the sound and
  sets the level of its kind (`OwnLevel`, `Fitted`), plays another variant each time with a
  small random change of pitch and volume, and plays `input`, one note, up a scale along a
  code. Last, a generated beep.
- **Music:** only after the import, which also brings the recordings listed in `Music.cs`. The
  menu plays the game's menu music, practice the music of the game's loadout screen, each the
  way the game event behind it does: a playlist of recordings with an entry and an exit cue,
  started on the audio clock so that they overlap as in the game, at the game's own volume;
  the player's only setting is on or off (D-012). The recordings are held decoded in memory, about 250 MB.
- **Haptics:** every effect is a waveform, mixed into one signal in `Haptics.cs`; the backend
  follows the controller used last. DualSense on USB: the waveform itself, played to the pad's
  sound device through winmm (`DualSenseAudio.cs`). Xbox and DualShock 4: the loudness of the
  signal as rumble. DualSense over Bluetooth and keyboard: nothing. The game's effects are
  774-byte synth presets, rendered by `Seismix.cs` (D-005). Never call `SetMotorSpeeds` on a
  DualSense: Unity then switches its haptics off.
- **Full screen:** F11 or Settings > Display, a window without a border at the display's own
  resolution. Unity keeps the mode from one start to the next by itself; the app keeps only the
  window to come back to, its size or that it was maximized. The size of the display is
  `Screen.mainWindowDisplayInfo`: `Screen.currentResolution` is the size of the window while
  the window is maximized (D-015). There is full screen only while the app does not stay in the
  tray.
- **Tray** (D-025, `Tray.cs`): by default the app stays in the notification area of the
  taskbar. Closing the window hides it (`Application.wantsToQuit`), the icon shows it and has
  Quit, and a second start shows the copy that runs and ends (`Trainer.Early`). A shortcut
  shows and hides the window from anywhere: Ctrl and Alt held and the code of Reinforce on W,
  A, S, D or the arrow keys. `Tray.cs` is a thread with a window of its own that is never
  shown; it only looks at the first four arrows and makes the fifth a hot key, whose message
  is what lets the app come to the front. While the window is hidden Unity stands still: Run
  In Background is off and stays off. `ToTray` puts away what must not go on (sounds, haptics,
  the recordings of the music), `FromTray` brings it back. In the tray's keeping the app is
  always a window, and the screen mode is changed only while the window has the focus: Unity
  cannot change the mode of a hidden window, it shows the window and stops answering. `-tray`
  on the command line is a start by Windows ("Start with Windows" in Settings, the `Run` key
  of the user): `Tray.StartHidden` keeps Unity from showing the window, from
  `SubsystemRegistration` on, which is before Unity shows it, and the app goes to the tray
  once its menu is drawn. An app that was left in full screen starts in front of the player.
- **Settings** (loadouts, each with the length of a mission if the player chose one, active
  loadout, changed controls and the input type of the Stratagem
  menu, whether the music plays, the window to come back to from full screen, whether the app
  stays in the tray, whether its shortcut is on and whether the player was told where the app
  went, the
  game's folder if the player gave one, whether the first-start question about sounds was
  answered) are in `PlayerPrefs`,
  on Windows the registry key `HKCU\Software\FonoLabs\Stratagym`. Renaming the company or the
  product in Project Settings moves that key and loses the player's loadouts. A test run of a
  build uses the same key as Miro's own copy.
- **Windows only:** filediver.exe, winmm, the hook in `FileDrop.cs` that takes a folder dropped
  on the window, the tray (`Tray.cs`), and a `SetTimer` heartbeat in `Trainer.Start` that stops Windows from flagging
  the window as hung while only a controller is used.

## Build and verify

There are no automated tests; a change is checked by compiling, building and the self test.

- **Build** (Editor closed, about 2 min): `Unity.exe -batchmode -quit -projectPath <repo>
  -buildWindows64Player "<repo>\Builds\Stratagym.exe" -logFile <log>`; the log must contain
  "Build Finished, Result: Success". `-buildWindows64Player` accepts any output path: while the
  app from `Builds\` is running that folder is locked, so build to a scratch folder.
- **A build that fails** leaves its own changes in the project: a `preloadedAssets` entry in
  `ProjectSettings/ProjectSettings.asset` and `Assets/Resources/PerformanceTestRun*.json` with
  their `.meta` files. Put the first back and delete the others. After the project folder was
  moved or renamed, `Library\Bee` holds the old paths and a build fails with "scripts had
  compiler errors" over a `DirectoryNotFoundException`: delete `Library\Bee`.
- **With the Editor open** the project is locked for a batch build: copy `Assets`, `Packages`,
  `ProjectSettings` and `Library` to a scratch folder (robocopy, about 10 s), delete
  `Library\Bee` and `Library\ilpp.pid` in the copy, and build the copy. Bee holds absolute paths
  of the original and fails the build; the pid file makes the batch build stop the helper
  process of the open Editor.
- **Release:** `pwsh tools\release.ps1` builds the last commit, not the working folder: it
  exports HEAD to `%TEMP%\stratagym-release` and builds that copy as described above, so the
  Editor may stay open and a file git does not track cannot get in. It removes the folders Unity
  marks as not to ship, adds `LICENSE`, `THIRD_PARTY_NOTICES.md` and `README.md`, zips the
  result as `Builds\Stratagym-<version>-win64.zip` (one folder, `Stratagym`) and publishes it
  with `gh` as the release `v<version>`. It refuses to upload while something is uncommitted or
  the commit is not on GitHub, and stops if the build holds a sound file, FFmpeg, or a filediver
  other than the one recorded in `THIRD_PARTY_NOTICES.md`. The version is `bundleVersion` of
  Project Settings > Player, which Settings > About shows: raise it and commit before a release.
  `-SkipUpload` stops after the zip (about 90 s in all), `-Draft` leaves the release unpublished,
  `-Notes "..."` puts a text on top of the release text. Never zip `Builds\` by hand: it holds
  the imported game sounds of Miro's own copy (D-001).
- **Fast compile check without Unity** (about 10 s): copy `Assembly-CSharp.csproj` outside the
  repo, add new `.cs` files as absolute `<Compile Include>` items, make the relative
  `<HintPath>`s absolute, drop the `<Analyzer>` and `<None>` items, `dotnet build`. The generated
  csproj lists only files Unity already knew, and it defines `UNITY_EDITOR`: build a second time
  with the `UNITY_EDITOR*` constants removed to compile the code that only a build has.
- **Self test:** `Builds\Stratagym.exe -selftest [-import] -logFile <log>` jumps into practice,
  arms one stratagem and throws it; `-import` runs the game sound import first and logs its
  result ("Imported 36 sounds, 2 pieces of music and 8 haptic effects from the game."). A piece
  of music that starts is logged as "Music: menu" or "Music: loadout". The app's own sounds are
  logged at the start ("Own sounds: back 2, close 2, ..." or "Own sounds: none"). The log must
  be free of errors. The run does not quit by itself: close its window (`CloseMainWindow`), a player that
  is killed does not write the end of its log. A window started from a background shell has no
  focus and the player pauses until it is brought forward.
- **Interface check:** `Builds\Stratagym.exe -shots <folder> -logFile <log>` saves a PNG of
  every screen and dialog, resizes the window a few times and checks that the menu still fits,
  plays missions to their summary, then goes through Settings, rebinding, the input type, full
  screen (twice, the display is covered for a moment) and call-ins with simulated key and
  controller presses, and quits (about 55 s). Read the pictures after any change to the
  layout; the log must hold "Shots: done" and no line starting with "Shots: expected". The
  window has to be visible (a hidden one renders black) but needs no focus; real key presses
  and mouse moves on it during the run can spoil the check. Add a step to `Shots`
  (`Trainer.Dialogs.cs`) for a new screen, dialog or control.
- **Tray check:** `pwsh tools\tray-check.ps1 -Exe <build>\Stratagym.exe` drives a build through
  the tray from outside (about 1 min): the icon, closing the window, the shortcut pressed for
  real into a Notepad of its own, a second start, a click on the icon, Quit. With
  `-Steps hiddenstart,quit [-Busy]` it checks a start with `-tray` (about 30 s). Every line it
  prints must begin with "OK". `-selftest`, `-shots`, `-import` and `-ownsounds` have no tray
  and do not look for another copy of the app, so they do not check it. Any other start of a
  build does look: while Miro's own copy is in the tray it only shows that copy and ends, and
  the check refuses to run. A run starts from what Miro's copy saved, also its screen mode:
  check a hidden start both as a window and left in full screen (`Screenmanager Fullscreen
  mode` 1 in the key), where the app must come up in front and become a window. The check
  cannot press the shortcut into the game, and Windows gave the focus in every run so far: the
  window that stays on top until it has the focus (`Tray.Raise`) was not seen at work.
- **The app's own sounds** are not heard on a PC where the game's are imported. `-ownsounds`,
  alone or with `-selftest` or `-shots`, leaves the game's sounds and music out for that run and
  logs how each file was fitted ("Own sound select1: 486 ms, starts at 45 ms, 277 ms kept,
  gain -16.6 dB, peak then -21.2 dB").
- A run of a build writes Unity's window size into the shared registry key: export the key
  before a run with `-screen-width`/`-screen-height` and import it afterwards. The same goes
  for `-shots`, which resizes the window and saves the window to come back to from full screen,
  and for the tray check, which takes the app out of full screen and sets the values of the tray.
  `reg import` only adds and changes values: delete the key first, or what the run added stays.
- A test instance pops up over Miro's work: say so first and keep such runs few.
- Sound and haptics cannot be judged by the agent. Say what was measured and what Miro has to
  hear or feel himself.

## Documentation

| File | Holds |
| --- | --- |
| `README.md` | the public face: what the app is, controls, building, credits, license |
| `LICENSE` | MIT for the project's own code (D-004) |
| `THIRD_PARTY_NOTICES.md` | every third-party item with source, version and terms; the Helldivers 2 disclaimer |
| `DECISIONS.md` | decision log, numbered D-NNN; superseded entries stay with the status "superseded by D-XXX" |

How a part of the code works is explained in the header comment of its file. A separate
document under `docs/` is worth creating only when a topic outgrows that.
