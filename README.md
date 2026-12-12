# Stratagym

A practice range for Helldivers 2 stratagem codes. Pick the stratagems you want to drill, then
call them in against the clock, with the game's own sounds, music and controller feedback if you
have the game installed.

Stratagym is an unofficial fan project for Windows, made with Unity by FonoLabs. It is not
affiliated with or endorsed by Arrowhead Game Studios or Sony Interactive Entertainment.

## What it does

- **Loadouts.** Choose any of the 116 stratagems, switch whole categories on and off, put them
  in the order of your call-in menu and keep several loadouts. The first loadout, ALL, always
  holds every stratagem.
- **Practice.** A stratagem from the loadout comes up. Open the call-in menu, enter its arrow
  code and throw. Every call-in is timed; the app shows your streak, average and best time,
  accuracy and mistakes. A wrong arrow, or the code of a different stratagem than the one asked
  for, counts as a mistake and resets the code. In a loadout of more than 12 stratagems, more
  than the game's call-in menu ever holds, a stratagem leaves the menu once it is thrown and
  comes back when all of them have had their turn.
- **A mission with an end.** When you begin, the app asks how long the mission is to be: 10,
  20, 30, 50 or 100 call-ins, or the whole loadout once. It remembers your choice for each
  loadout, so the next time the same button again starts the mission. A bar at the top shows
  how much is liberated, and at 100% a summary shows your time in the mission, average and best
  time, accuracy, mistakes, best streak and the stratagems that took you longest.
- **Keyboard, Xbox and PlayStation controllers.** The hints on the screen show the controls of
  whatever you touched last, with pictures of the buttons of your kind of controller. The code
  goes in on W, A, S, D or the arrow keys, on the D-pad or the left stick, all at the same
  time. The call-in menu and the throw start on the game's own defaults; Settings changes them,
  separately for the keyboard and mouse and for a controller.
- **Sounds, music and haptics from your own copy of the game.** See the section after the next.
- **Always at hand.** Stratagym stays in the tray, next to the clock, when you close its
  window, and a shortcut brings it up from anywhere, also from inside the game: hold Ctrl and
  Alt and enter the code of Reinforce. See the next section.
- **Window or full screen.** An app that stays in the tray is always a window. With the tray
  switched off, F11 switches between a window and full screen, and so does
  **Settings > Display**; the app then starts the way it was left.

## In the tray, with a shortcut

Stratagym is made to be there while you play: waiting for a drop, for extraction or for your
squad, you bring it up, call in a few stratagems and send it away again.

- **Closing the window hides it.** The app keeps running as an icon in the tray (the
  notification area of the taskbar; Windows may put a new icon behind the small arrow there).
  Click the icon to bring the window back. Right-click it for **Quit**; **Settings > Display**
  has a Quit button as well. Starting Stratagym again while it is in the tray shows the copy
  that is already running.
- **The shortcut.** Hold **Ctrl** and **Alt** and enter the code of Reinforce, up, down, right,
  left, up, on W, A, S, D or on the arrow keys. The window comes up over whatever is in front,
  and the same again hides it and gives the game its focus back. Plain Ctrl with that code is
  what calls in Reinforce in the game with its default controls, hence the Alt.
- **While it is hidden the app stands still.** It draws nothing, plays nothing, lets go of the
  controller and of the game's music it had loaded. A mission you were in is still there when
  you come back; the stratagem you were at starts over.
- **What the shortcut listens to.** While it is on, the app asks Windows whether Ctrl and Alt
  are down, and while they are, whether an arrow key or W, A, S or D is pressed. It keeps
  nothing of that but how far along the code is, and it never sends a key to another program.
  The code is in `Assets/Scripts/Tray.cs`.
- **Settings > Display** switches the tray and the shortcut on and off, and has **Start with
  Windows**, which is off to begin with: the app then starts hidden in the tray when you sign in.

Limits: a controller has no shortcut, since the call-in menu button with the code on the D-pad
is the game's own input. The keys of the shortcut are not taken away from the game: in a
mission it gets Ctrl, Alt and the arrows as well and does with them what its controls say, so
your Helldiver may open the call-in menu or dive while you enter the shortcut. If the game runs
as administrator, Windows does not let an ordinary program see the keys pressed in it, and the
shortcut is not heard there.

## Game sounds, music and haptics

Nothing from Helldivers 2 is included in this repository or in a build. Out of the box the app
plays sound effects of its own, has no music, and a controller gives plain pulses.

If Helldivers 2 is installed on the same PC, the app can read the stratagem sounds, the music
and the controller haptic presets from your install and save them to the `Sounds` folder next
to the app. It offers to do that on the first start, and **Settings > Game sounds** does it at
any time. The import takes less than a minute, is needed only once and takes about 170 MB of
disk space, nearly all of it music. The imported files stay on your computer; do not share them.

With the import, the loadout menu plays the game's menu music, and practice plays the music the
game has while you choose your stratagems before a drop. **Settings > Game sounds** switches
the music on and off.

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
| Move | WASD or arrow keys | D-pad or left stick |
| Switch a stratagem on or off | Space | A / Cross |
| Switch its whole category | C | X / Square |
| Move it earlier or later in the loadout | Z, X | LT, RT / L2, R2 |
| Previous or next loadout, or tab of Settings | Q, E | LB, RB / L1, R1 |
| New loadout | N | Y / Triangle |
| Delete loadout | Delete | R3 |
| Settings | Esc | View / Create |
| Begin | Enter | Menu / Options, or the touchpad of a PlayStation controller |

Begin first asks for the length of the mission. Left and right change it; Enter, or Menu /
Options / the touchpad on a controller, starts the mission, and Esc or B / Circle goes back.

The mouse works too: click a stratagem, a loadout or a hint. F11 switches between a window and
full screen at any time, unless Stratagym stays in the tray.

Practice, with the defaults, which are the game's:

| Action | Keyboard and mouse | Controller |
| --- | --- | --- |
| Open the call-in menu (hold it) | Left Ctrl | LB / L1 |
| Enter the code | W, A, S, D or the arrow keys | D-pad or left stick |
| Throw | Left mouse button | RT / R2 |
| Back to the loadout menu | Esc | Menu / Options, or the touchpad of a PlayStation controller |

W, A, S, D and the D-pad are the game's defaults: they always enter the code and cannot be
changed. The arrow keys and the left stick, the call-in menu and the throw can be changed in
**Settings > Controls**, which shows the controls of the device you touched last. Choose a
control and press the new key or button; if another control had it, the two swap. A W, A, S, D
or D-pad direction that you put on another control does only that.

The call-in menu has an input type there as well, as in the game's own settings: with **Hold**,
the default, the menu is open while its button is held; with **Press**, one press opens it and
it stays open until the code is in or the button is pressed again. On a controller B / Circle
closes it too, and does nothing else in practice.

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
A stratagem without an icon is left out of the app. The pictures of controller buttons in the
hints are the PNGs in `Assets/Resources/Glyphs`.

The app's own sound effects are the WAV files in `Assets/Resources/Sfx`, named after the kind
of sound with a number for each variant: `select1.wav`, `select2.wav`, and so on for `tab`,
`back`, `error`, `open`, `close`, `complete` and `throw`; `input.wav`, one note that the app
plays higher with every arrow of a code; and `armed1.wav` and `armed2.wav`, two loops for a
stratagem held ready, which are not there yet. The app trims the silence around each sound and
sets its level, so a new file goes in as it is.

## Credits

- Stratagem icons by [nvigneux](https://github.com/nvigneux/Helldivers-2-Stratagems-icons-svg);
  the application's own icon is made from one of them, Orbital Precision Strike.
- Controller button pictures from [Input Prompts](https://kenney.nl/assets/input-prompts) by
  [Kenney](https://www.kenney.nl) (CC0).
- Sound effects generated with [ElevenLabs](https://elevenlabs.io).
- Game asset extraction by [filediver](https://github.com/xypwn/filediver) (BSD 3-Clause).
- Stratagem codes from [hellstrat.com](https://hellstrat.com/helldivers-2-stratagem-list) and the
  [Helldivers Wiki](https://helldivers.wiki.gg).

Details and license texts are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## License

The source code of Stratagym is released under the [MIT License](LICENSE). The license does not
cover the stratagem icons, the controller button pictures, the sound effects, filediver, or
anything belonging to Helldivers 2, which is the property of Sony Interactive Entertainment and
Arrowhead Game Studios; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
