using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

// Every button the app listens to. The first Controls.Rebindable ones are the controls of practice, the ones the game
// has in its own settings too: the player can change them in Settings, and in practice only what is bound works.
// The rest belong to the app's own screens and are fixed.
public enum Act
{
    Up, Down, Left, Right, Menu, Throw,
    Toggle, Category, Earlier, Later, Prev, Next, New, Delete, Settings, Begin, Back,
}

// Each Act is an Input System action with two bindings: [0] for the keyboard and mouse, [1] for a controller.
// A changed binding is an override on top of the default and is kept in PlayerPrefs ("binds").
public class Controls : IDisposable
{
    public const int Rebindable = 6;
    public static readonly string[] Labels = { "Up", "Down", "Left", "Right", "Stratagem menu (hold)", "Throw" };

    // in the order of Act; the first six are the game's own defaults
    static readonly string[][] Defaults =
    {
        new[] { "<Keyboard>/w", "<Gamepad>/dpad/up" },
        new[] { "<Keyboard>/s", "<Gamepad>/dpad/down" },
        new[] { "<Keyboard>/a", "<Gamepad>/dpad/left" },
        new[] { "<Keyboard>/d", "<Gamepad>/dpad/right" },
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
        new[] { "<Keyboard>/enter", "<Gamepad>/start" },
        new[] { "<Keyboard>/escape", "<Gamepad>/buttonEast" },
    };

    readonly InputAction[] actions = new InputAction[Defaults.Length];
    InputActionRebindingExtensions.RebindingOperation listening;

    public Controls()
    {
        for (int i = 0; i < actions.Length; i++)
        {
            actions[i] = new InputAction(((Act)i).ToString(), InputActionType.Button);
            actions[i].AddBinding(Defaults[i][0]);
            actions[i].AddBinding(Defaults[i][1]);
        }
        foreach (var line in PlayerPrefs.GetString("binds", "").Split('\n'))
        {
            var f = line.Split('\t'); // action, binding, path
            if (f.Length == 3 && Enum.TryParse(f[0], out Act a) && (int)a < Rebindable && (f[1] == "0" || f[1] == "1"))
                actions[(int)a].ApplyBindingOverride(f[1][0] - '0', f[2]);
        }
        foreach (var a in actions) a.Enable();
    }

    public bool Pressed(Act a) => actions[(int)a].WasPressedThisFrame();
    public bool Held(Act a) => actions[(int)a].IsPressed();

    // control path of what the action is bound to, e.g. "<Keyboard>/w" or "<Gamepad>/dpad/up"
    public string Path(Act a, int set) => actions[(int)a].bindings[set].effectivePath;

    public bool Listening => listening != null;

    // Binds the action to the next thing pressed on the keyboard and mouse (set 0) or on a controller (set 1).
    // If another rebindable action had that control, it gets this action's old one: the two swap.
    // Esc (keyboard) or Menu/Options (controller) cancels, and so does pressing nothing for a while.
    public void Rebind(Act a, int set, Action done)
    {
        if (listening != null) return;
        var action = actions[(int)a];
        string before = action.bindings[set].effectivePath;
        action.Disable(); // the Input System refuses to rebind an action that is switched on
        var op = action.PerformInteractiveRebinding(set).WithTimeout(8);
        if (set == 0)
            op.WithControlsHavingToMatchPath("<Keyboard>").WithControlsHavingToMatchPath("<Mouse>").WithCancelingThrough("<Keyboard>/escape");
        else // B stays free: it leaves practice
            op.WithControlsHavingToMatchPath("<Gamepad>").WithCancelingThrough("<Gamepad>/start").WithControlsExcluding("<Gamepad>/buttonEast");
        listening = op.OnComplete(_ => End(a, set, before, true, done)).OnCancel(_ => End(a, set, before, false, done)).Start();
    }

    public void CancelRebind() => listening?.Cancel();

    void End(Act a, int set, string before, bool bound, Action done)
    {
        listening.Dispose();
        listening = null;
        if (bound)
        {
            string now = actions[(int)a].bindings[set].effectivePath;
            for (int i = 0; i < Rebindable; i++)
                if (i != (int)a && actions[i].bindings[set].effectivePath == now) actions[i].ApplyBindingOverride(set, before);
            Save();
        }
        actions[(int)a].Enable();
        done();
    }

    public void Reset(int set)
    {
        for (int i = 0; i < Rebindable; i++) actions[i].RemoveBindingOverride(set);
        Save();
    }

    void Save()
    {
        var lines = new List<string>();
        for (int i = 0; i < Rebindable; i++)
            for (int set = 0; set < 2; set++)
                if (!string.IsNullOrEmpty(actions[i].bindings[set].overridePath))
                    lines.Add($"{(Act)i}\t{set}\t{actions[i].bindings[set].overridePath}");
        PlayerPrefs.SetString("binds", string.Join("\n", lines));
        PlayerPrefs.Save();
    }

    public void Dispose()
    {
        listening?.Dispose();
        listening = null;
        foreach (var a in actions) a.Dispose();
    }
}
