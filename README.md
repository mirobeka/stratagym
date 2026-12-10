# Stratagym

A practice range for Helldivers 2 stratagem codes. Pick the stratagems you want to drill, then
call them in against the clock, with the game's own sounds and controller feedback if you have
the game installed.

Stratagym is an unofficial fan project for Windows, made with Unity by FonoLabs. It is not
affiliated with or endorsed by Arrowhead Game Studios or Sony Interactive Entertainment.

## What it does

- **Loadouts.** Choose any of the 111 stratagems, switch whole categories on and off, put them
  in the order of your call-in menu and keep several loadouts.
- **Practice.** A stratagem from the loadout comes up. Open the call-in menu, enter its arrow
  code and throw. Every call-in is timed; the app shows your streak, average and best time,
  accuracy and mistakes. A wrong arrow, or the code of a different stratagem than the one asked
  for, counts as a mistake and resets the code.
- **Keyboard, Xbox and PlayStation controllers.** The hints on the screen show the controls of
  whatever you touched last. The controls of practice start as the game's own defaults and can
  be changed in Settings, separately for the keyboard and mouse and for a controller.
- **Sounds and haptics from your own copy of the game.** See the next section.

## Game sounds and haptics

Nothing from Helldivers 2 is included in this repository or in a build. Out of the box the app
beeps and a controller gives plain pulses.

If Helldivers 2 is installed on the same PC, the app can read the stratagem sounds and the
controller haptic presets from your install and save them to the `Sounds` folder next to the
app. It offers to do that on the first start, and **Settings > Game sounds** does it at any
time. The import takes about half a minute and is needed only once. The imported files stay on
your computer; do not share them.

The game is looked for in your Steam libraries. If it is installed somewhere else, type or
paste its folder in **Settings > Game sounds**, or drop the folder on the app's window.

The import is done by [filediver](https://github.com/xypwn/filediver), which is bundled with
the app. After a game update it can fail until a filediver release supports the new version.

| Controller | Feedback |
| --- | --- |
| DualSense on a USB cable | the game's haptic effects, played on the controller's actuators |
| Xbox controller, DualShock 4 | rumble that follows the same effects |
| DualSense over Bluetooth, keyboard | none |

## Controls

Loadout menu:

| Action | Keyboard | Controller |
| --- | --- | --- |
| Move | WASD or arrow keys | D-pad |
| Switch a stratagem on or off | Space | A / Cross |
| Switch its whole category | C | X / Square |
| Move it earlier or later in the loadout | Z, X | LT, RT / L2, R2 |
| Previous or next loadout | Q, E | LB, RB / L1, R1 |
| New loadout | N | Y / Triangle |
| Delete loadout | Delete | R3 |
| Settings | Esc | View / Create |
| Begin | Enter | Menu / Options |

The mouse works too: click a stratagem, a loadout or a hint.

Practice, with the defaults, which are the game's:

| Action | Keyboard and mouse | Controller |
| --- | --- | --- |
| Open the call-in menu (hold) | Left Ctrl | LB / L1 |
| Enter the code | W, A, S, D | D-pad |
| Throw | Left mouse button | RT / R2 |
| Back to the loadout menu | Esc | B / Circle |

The first three rows can be changed in **Settings > Controls**; in practice only what is set
there counts. Settings shows the controls of the device you touched last. Choose a control and
press the new key or button; if another control had it, the two swap.

## Building

1. Install Unity **6000.3.7f1** with Windows build support.
2. Open the repository folder as a project in Unity and build for Windows
   (File > Build Profiles), or build from the command line with the Editor closed:

   ```
   Unity.exe -batchmode -quit -projectPath <repo> -buildWindows64Player "<repo>\Builds\Stratagym.exe" -logFile <log>
   ```

The whole app is a handful of scripts in `Assets/Scripts`; the scene is empty and the app builds
its interface in code. The stratagem list is `Assets/Resources/stratagems.txt`, one line per
stratagem: `Category|Name|Code`, the code written with the letters U, D, L and R. The icon is a
PNG in `Assets/Resources/Icons` named after the stratagem in lower case with dashes
(`Eagle 500kg Bomb` is `eagle-500kg-bomb.png`). Where the game shows the same icon for two
stratagems, a fourth field names the icon to use (`Mission|Aquifer Drill|LLLUDRDD|prospecting-drill`).
A stratagem without an icon is left out of the app.

## Credits

- Stratagem icons by [nvigneux](https://github.com/nvigneux/Helldivers-2-Stratagems-icons-svg);
  the application's own icon is made from one of them, Orbital Precision Strike.
- Game asset extraction by [filediver](https://github.com/xypwn/filediver) (BSD 3-Clause).
- Stratagem codes from [hellstrat.com](https://hellstrat.com/helldivers-2-stratagem-list) and the
  [Helldivers Wiki](https://helldivers.wiki.gg).

Details and license texts are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## License

The source code of Stratagym is released under the [MIT License](LICENSE). The license does not
cover the stratagem icons, filediver, or anything belonging to Helldivers 2, which is the
property of Sony Interactive Entertainment and Arrowhead Game Studios; see
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
