using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Every button the app listens to. The first Controls.Rebindable ones are the controls of practice, the ones the game
// has in its own settings too: the player can change them in Settings. Each of the four directions has two ways on
// every device, and all of them work at the same time (D-019): the game's default, W, A, S, D and the D-pad, which is
// always there and cannot be changed (Fixed), and next to it the player's own, which starts as the arrow keys and the
// left stick. The rest belong to the app's own screens and are fixed. Back closes a dialog; Leave ends practice, and
// on a controller that is another button than Back, which a player reaches for to close the Stratagem menu (D-020).
public enum Act
{
    Up, Down, Left, Right, Menu, Throw,
    Toggle, Category, Earlier, Later, Prev, Next, New, Delete, Settings, Begin, Back, Leave,
}

// Each Act is an Input System action with two bindings: [0] for the keyboard and mouse, [1] for a controller.
// What the player changed is kept in PlayerPrefs ("binds"). What is on Start has a third binding: the touchpad of a
// PlayStation controller, pressed (D-020).
public class Controls : IDisposable
{
    public const int Rebindable = 6;
    public static readonly string[] Labels = { "Up", "Down", "Left", "Right", "Stratagem menu", "Throw" };

    // How the Stratagem menu control works, under the names the game gives the input types of a binding: the menu is
    // open while the control is held (the game's default), or one press opens it and the next one closes it. Each of
    // the two sets of bindings has its own, like in the game (D-016).
    public static readonly string[] InputTypes = { "Hold", "Press" };
    public const int Hold = 0, Press = 1;
    readonly int[] menuType = new int[2];

    // The game's own defaults for the four directions, in the order of Act: [0] keyboard, [1] controller. They enter
    // a direction in practice whatever the player set, except one that the player gave to a control: see Taken.
    public static readonly string[][] Fixed =
    {
        new[] { "<Keyboard>/w", "<Gamepad>/dpad/up" },
        new[] { "<Keyboard>/s", "<Gamepad>/dpad/down" },
        new[] { "<Keyboard>/a", "<Gamepad>/dpad/left" },
        new[] { "<Keyboard>/d", "<Gamepad>/dpad/right" },
    };

    public const string PadStart = "<Gamepad>/start", Touchpad = "<DualShockGamepad>/touchpadButton", LeftStick = "<Gamepad>/leftStick/";
    static readonly string[] StickNames = { "up", "down", "left", "right" };

    // In the order of Act. The first six are the player's to change. The directions start on the second most usual
    // choice, the game's own being there anyway (Fixed); the Stratagem menu and Throw start on the game's defaults.
    static readonly string[][] Defaults =
    {
        new[] { "<Keyboard>/upArrow", LeftStick + "up" },
        new[] { "<Keyboard>/downArrow", LeftStick + "down" },
        new[] { "<Keyboard>/leftArrow", LeftStick + "left" },
        new[] { "<Keyboard>/rightArrow", LeftStick + "right" },
        new[] { "<Keyboard>/leftCtrl", "<Gamepad>/leftShoulder" },
        new[] { "<Mouse>/leftButton", "<Gamepad>/rightTrigger" },
        new[] { "<Keyboard>/space", "<Gamepad>/buttonSouth" },
        new[] { "<Keyboard>/c", "<Gamepad>/buttonWest" },
        new[] { "<Keyboard>/z", "<Gamepad>/leftTrigger" },
        new[] { "<Keyboard>/x", "<Gamepad>/rightTrigger" },
        new[] { "<Keyboard>/q", "<Gamepad>/leftShoulder" },
        new[] { "<Keyboard>/e", "<Gamepad>/rightShoulder" },
        new[] { "<Keyboard>/n", "<Gamepad>/buttonNorth" },
        new[] { "<Keyboard>/delete", "<Gamepad>/rightStickPress" },
        new[] { "<Keyboard>/escape", "<Gamepad>/select" },
        new[] { "<Keyboard>/enter", PadStart },
        new[] { "<Keyboard>/escape", "<Gamepad>/buttonEast" },
        new[] { "<Keyboard>/escape", PadStart },
    };

    readonly InputAction[] actions = new InputAction[Defaults.Length];
    readonly InputAction[,] fixedActions = new InputAction[4, 2];
    readonly string[][] bound = new string[Rebindable][]; // what the controls of practice are on: a control path for each of the two sets
    InputActionRebindingExtensions.RebindingOperation listening;

    // The left stick as one of four directions, see Update. Stick: where it is pushed, 'U', 'D', 'L', 'R' or 0.
    // StickPushed: the direction it went to in this frame, 0 in every other one.
    public char Stick { get; private set; }
    public char StickPushed { get; private set; }

    public Controls()
    {
        for (int i = 0; i < actions.Length; i++)
        {
            actions[i] = new InputAction(((Act)i).ToString(), InputActionType.Button);
            actions[i].AddBinding(Defaults[i][0]);
            actions[i].AddBinding(Defaults[i][1]);
            if (Defaults[i][1] == PadStart) actions[i].AddBinding(Touchpad);
        }
        for (int i = 0; i < Rebindable; i++)
        {
            bound[i] = new string[2];
            for (int set = 0; set < 2; set++) Bind(i, set, Defaults[i][set]);
        }
        foreach (var line in PlayerPrefs.GetString("binds", "").Split('\n'))
        {
            var f = line.Split('\t'); // action, set, path
            if (f.Length != 3 || f[2] == "" || !Enum.TryParse(f[0], out Act a) || (int)a >= Rebindable || (f[1] != "0" && f[1] != "1")) continue;
            int set = f[1][0] - '0';
            // A direction saved on its own game default is from before D-019, when that was the one to change and
            // could be saved as it was. It is there anyway now, so the player's own control stays on its new default.
            if ((int)a < 4 && f[2] == Fixed[(int)a][set]) continue;
            Bind((int)a, set, f[2]);
        }
        for (int i = 0; i < 4; i++)
            for (int set = 0; set < 2; set++)
                (fixedActions[i, set] = new InputAction("Fixed" + (Act)i + set, InputActionType.Button, Fixed[i][set])).Enable();
        for (int set = 0; set < 2; set++) menuType[set] = Mathf.Clamp(PlayerPrefs.GetInt("menuType" + set, Hold), Hold, Press);
        foreach (var a in actions) a.Enable();
    }

    public int MenuType(int set) => menuType[set];

    public void SetMenuType(int set, int type)
    {
        menuType[set] = type;
        PlayerPrefs.SetInt("menuType" + set, type);
        PlayerPrefs.Save();
    }

    // Every frame. The left stick is read as one of four directions, of whichever controller has it pushed furthest:
    // the direction it leans to most, from half way out. A direction once taken is kept until the stick comes most of
    // the way back or clearly leans another way, so a stick held near half way or near a diagonal does not flicker
    // between two.
    public void Update()
    {
        var v = Vector2.zero;
        foreach (var g in Gamepad.all)
        {
            var s = g.leftStick.ReadValue();
            if (s.sqrMagnitude > v.sqrMagnitude) v = s;
        }
        float x = Mathf.Abs(v.x), y = Mathf.Abs(v.y);
        bool sideways = Stick == 'L' || Stick == 'R' ? x * 1.5f >= y : Stick != 0 ? x > y * 1.5f : x >= y;
        char now = (sideways ? x : y) < (Stick != 0 ? .3f : .5f) ? '\0' : sideways ? (v.x > 0 ? 'R' : 'L') : (v.y > 0 ? 'U' : 'D');
        StickPushed = now != Stick ? now : '\0';
        Stick = now;
    }

    public bool Pressed(Act a) => actions[(int)a].WasPressedThisFrame() || (StickPushed != 0 && OnStick(a, StickPushed));
    public bool Held(Act a) => actions[(int)a].IsPressed() || (Stick != 0 && OnStick(a, Stick));

    bool OnStick(Act a, char dir) => (int)a < Rebindable && bound[(int)a][1] == LeftStick + StickNames["UDLR".IndexOf(dir)];

    // A direction entered in practice in this frame, 'U', 'D', 'L' or 'R', or 0 for none: on the player's own control
    // for it or on the game's default.
    public char Entered()
    {
        for (int i = 0; i < 4; i++)
        {
            if (Pressed((Act)i)) return "UDLR"[i];
            for (int set = 0; set < 2; set++)
                if (fixedActions[i, set].WasPressedThisFrame() && !Taken(Fixed[i][set])) return "UDLR"[i];
        }
        return '\0';
    }

    // control path of what the action is on, e.g. "<Keyboard>/upArrow" or "<Gamepad>/leftStick/up"
    public string Path(Act a, int set) => (int)a < Rebindable ? bound[(int)a][set] : Defaults[(int)a][set];

    // Whether the player has this control on one of the controls of practice. It does only that then: a W that throws
    // is not a direction any more.
    public bool Taken(string path)
    {
        for (int i = 0; i < Rebindable; i++)
            if (bound[i][0] == path || bound[i][1] == path) return true;
        return false;
    }

    void Bind(int act, int set, string path)
    {
        bound[act][set] = path;
        // A direction of the left stick is not left to the Input System, which takes each axis by itself and calls a
        // push between two directions a press of both. An empty path switches the binding off; Pressed and Held read
        // the stick as one of four directions instead.
        actions[act].ApplyBindingOverride(set, path.StartsWith(LeftStick) ? "" : path);
    }

    public bool Listening => listening != null;

    // Puts the action on the next thing pressed on the keyboard and mouse (set 0) or on a controller (set 1).
    // If another rebindable action had that control, it gets this action's old one: the two swap.
    // Esc (keyboard) or Menu/Options (controller) cancels, and so does pressing nothing for a while.
    public void Rebind(Act a, int set, Action done)
    {
        if (listening != null) return;
        var action = actions[(int)a];
        action.Disable(); // the Input System refuses to rebind an action that is switched on
        var op = action.PerformInteractiveRebinding(set).WithTimeout(8);
        if (set == 0)
            op.WithControlsHavingToMatchPath("<Keyboard>").WithControlsHavingToMatchPath("<Mouse>").WithCancelingThrough("<Keyboard>/escape");
        else // Start and the touchpad stay free: they leave practice. So does B, which closes the Stratagem menu there.
            op.WithControlsHavingToMatchPath("<Gamepad>").WithCancelingThrough(PadStart).WithControlsExcluding("<Gamepad>/buttonEast").WithControlsExcluding(Touchpad);
        listening = op.OnComplete(_ => End(a, set, true, done)).OnCancel(_ => End(a, set, false, done)).Start();
    }

    public void CancelRebind() => listening?.Cancel();

    void End(Act a, int set, bool pressed, Action done)
    {
        listening.Dispose();
        listening = null;
        string before = bound[(int)a][set], now = pressed ? actions[(int)a].bindings[set].overridePath : null;
        if (string.IsNullOrEmpty(now)) Bind((int)a, set, before);
        else
        {
            for (int i = 0; i < Rebindable; i++)
                if (i != (int)a && bound[i][set] == now) Bind(i, set, before);
            Bind((int)a, set, now);
            Save();
        }
        actions[(int)a].Enable();
        done();
    }

    public void Reset(int set)
    {
        for (int i = 0; i < Rebindable; i++) Bind(i, set, Defaults[i][set]);
        Save();
        SetMenuType(set, Hold);
    }

    void Save()
    {
        var lines = new List<string>();
        for (int i = 0; i < Rebindable; i++)
            for (int set = 0; set < 2; set++)
                if (bound[i][set] != Defaults[i][set])
                    lines.Add($"{(Act)i}\t{set}\t{bound[i][set]}");
        PlayerPrefs.SetString("binds", string.Join("\n", lines));
        PlayerPrefs.Save();
    }

    public void Dispose()
    {
        listening?.Dispose();
        listening = null;
        foreach (var a in actions) a.Dispose();
        foreach (var a in fixedActions) a.Dispose();
    }
}
