# Third-party notices

Stratagym's own source code is under the MIT License (see [LICENSE](LICENSE)). That license
covers only what was written for this project. Everything listed here comes from someone else,
keeps its own terms and is not covered by it.

## Helldivers 2

Stratagym is an unofficial fan project. It is not affiliated with, endorsed by or sponsored by
Arrowhead Game Studios or Sony Interactive Entertainment.

Helldivers and Helldivers 2 are trademarks or registered trademarks of Sony Interactive
Entertainment LLC; the game is developed by Arrowhead Game Studios. The stratagem names and the
designs of the stratagem icons belong to them.

No file from the game is in this repository or in a build made from it. The game's sounds and
controller haptic presets are read from the player's own installed copy when the player runs
"Import game sounds", and are written to the `Sounds` folder next to the app on that computer.
Those files must not be redistributed.

If you hold rights in anything here and want it changed or removed, open an issue in this
repository.

## Stratagem icons

- **Files:** `IconsSvg/*.svg` (111 files) and `Assets/Resources/Icons/*.png`, the 384 x 384 px
  renderings of the same icons that the app loads. `Assets/AppIcon.png`, the icon of the
  application and of its window, is `IconsSvg/orbital-precision-strike.svg` drawn on a black
  tile with a yellow border, the way the app shows a chosen stratagem.
- **Source:** [nvigneux/Helldivers-2-Stratagems-icons-svg](https://github.com/nvigneux/Helldivers-2-Stratagems-icons-svg),
  commit `2fe1d2ceb5397a3b14849afe43a14feb2f21ac58` (2026-10-22). The SVG files are unchanged
  apart from their names: each is renamed to the lower-case, dash-separated name of its
  stratagem in `Assets/Resources/stratagems.txt`.
- **Terms:** the source repository has no license file. Its README says: "These SVG icons are
  tailored for the Stratagem Hero Trainer project. Feel free to use them in your own projects !"
  The icons are redrawings of the game's stratagem icons, whose designs belong to the owners of
  Helldivers 2 (see above).

## filediver

- **Files:** `Assets/StreamingAssets/filediver/filediver.exe` and `LICENSE.txt` beside it. Unity
  copies both into every build, under `Stratagym_Data/StreamingAssets/filediver/`.
- **What it is:** an unofficial Helldivers 2 asset extractor. Stratagym runs it to read sounds
  from the player's own install.
- **Source:** [xypwn/filediver](https://github.com/xypwn/filediver), release
  [v0.7.74](https://github.com/xypwn/filediver/releases/tag/v0.7.74), `filediver.exe` from
  `filediver-cli-windows.zip`, unmodified.
  SHA-256: `cb1df7c522f076525fed533686b844e5fcb71ef514b12f595bb9167efd929573`.
- **License:** BSD 3-Clause, Copyright 2026 Filediver contributors. The full text is in
  `Assets/StreamingAssets/filediver/LICENSE.txt` and travels with the binary.
- **FFmpeg:** the release archive also contains `ffmpeg.exe`. It is not included here, and must
  not be added: Stratagym only asks filediver for WAV output, which works without FFmpeg
  (checked with v0.7.74).

To update filediver, replace the exe with the one from a newer official release and update the
version and the hash above.

## Stratagem list

`Assets/Resources/stratagems.txt` lists stratagem names and their input codes, which are facts
about the game. The codes were taken from <https://hellstrat.com/helldivers-2-stratagem-list>.

## Unity

Stratagym is built with Unity 6000.3.7f1. The packages in `Packages/manifest.json` are
downloaded by the Unity Editor and are not part of this repository. The settings and template
files Unity created with the project (`Assets/Settings/`, `Assets/InputSystem_Actions.inputactions`,
`ProjectSettings/` and similar) and the Unity runtime inside a build are subject to Unity's own
terms.
