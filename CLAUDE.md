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
  is never added (D-002). Stratagem icons come only from the nvigneux repository (D-003).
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

- **Four scripts, no scene content.** `Assets/Scripts/Trainer.cs` is the whole app: it spawns
  itself at startup (`RuntimeInitializeOnLoadMethod`) and builds both screens in code with UI
  Toolkit. `SampleScene` stays empty.
- **Stratagems** are data: `Assets/Resources/stratagems.txt`, one `Category|Name|Code` line each
  (code in U, D, L, R). The icon is `Assets/Resources/Icons/<slug of the name>.png`, optional;
  the SVG sources of the icons are in `IconsSvg/` (outside `Assets`, Unity does not import them).
- **Sounds:** generated beeps by default. A WAV in the `Sounds` folder replaces the beep of its
  kind. The import runs the bundled filediver on the game's sound banks and keeps the media ids
  listed in `GameSounds` (`Trainer.cs`); which sound plays at which moment follows the game's
  own events, and the volumes follow the game's mix (D-006).
- **Haptics:** every effect is a waveform, mixed into one signal in `Haptics.cs`; the backend
  follows the controller used last. DualSense on USB: the waveform itself, played to the pad's
  sound device through winmm (`DualSenseAudio.cs`). Xbox and DualShock 4: the loudness of the
  signal as rumble. DualSense over Bluetooth and keyboard: nothing. The game's effects are
  774-byte synth presets, rendered by `Seismix.cs` (D-005). Never call `SetMotorSpeeds` on a
  DualSense: Unity then switches its haptics off.
- **Settings** (loadouts, active loadout, hold to input) are in `PlayerPrefs`, on Windows the
  registry key `HKCU\Software\FonoLabs\Stratagym`. Renaming the company or the product in
  Project Settings moves that key and loses the player's loadouts.
- **Windows only:** filediver.exe, winmm, and a `SetTimer` heartbeat in `Trainer.Start` that
  stops Windows from flagging the window as hung while only a controller is used.

## Build and verify

There are no automated tests; a change is checked by compiling, building and the self test.

- **Build** (Editor closed, about 2 min): `Unity.exe -batchmode -quit -projectPath <repo>
  -buildWindows64Player "<repo>\Builds\Stratagym.exe" -logFile <log>`; the log must contain
  "Build Finished, Result: Success". `-buildWindows64Player` accepts any output path: while the
  app from `Builds\` is running that folder is locked, so build to a scratch folder.
- **Fast compile check without Unity** (about 10 s): copy `Assembly-CSharp.csproj` outside the
  repo, add new `.cs` files as absolute `<Compile Include>` items, drop the `<Analyzer>` and
  `<None>` items, `dotnet build`. The generated csproj lists only files Unity already knew.
- **Self test:** `Builds\Stratagym.exe -selftest [-import] -logFile <log>` jumps into practice,
  arms one stratagem and throws it; `-import` runs the game sound import first. The log must be
  free of errors. A window started from a background shell has no focus and the player pauses
  until it is brought forward.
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
