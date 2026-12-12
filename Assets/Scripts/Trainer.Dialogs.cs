using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

// The dialogs that come up over the two screens: a message with buttons, the progress of the game sound import, the
// length of a mission before it begins, its summary at the end, and Settings. While one is open the screen under it
// gets no input; when several are open the newest is the one shown.
// A dialog works with the keyboard, a controller and the mouse: the cursor stands on one of its items and moves the
// same way as in the menu (Trainer.Nav), Space, Enter or A chooses the item, Esc or B closes the dialog. The tabs of
// Settings are stepped through like the loadouts of the menu: Q and E, LB and RB.
public partial class Trainer
{
    class Dialog
    {
        public VisualElement panel, body;
        public readonly List<(VisualElement el, System.Action act)> items = new List<(VisualElement, System.Action)>(); // what the cursor can stand on
        public int at;
        public System.Action cancel; // Esc or B; null: the dialog cannot be closed by the player
        public System.Action<int> side; // left and right, where they do something else than move the cursor
        public System.Action<int> tabs; // Q and E, LB and RB (Act.Prev and Act.Next), where the dialog has tabs
        public System.Action begin; // Start on a controller (Act.Begin), where it does the same wherever the cursor is
        public System.Action refresh; // draws the content again: the player took another device, or a dialog over this one closed
        public System.Action update; // every frame while this is the dialog shown
    }

    // the app has sounds of its own (D-023); it beeps only if their files are taken out of the project
    string SoundsOffer =>
        (own.Count > 0 ? "Stratagym has sound effects of its own. " : "Stratagym beeps by default. ") +
        "With Helldivers 2 installed on this PC it can play the game's own stratagem sounds instead, with the game's music and " +
        "controller haptics. They are read from your copy of the game and stay on this computer.\n\n" +
        "The import takes about half a minute. You can also run it later from Settings.";

    // the same text as the LICENSE file of the repository: a build has to carry it too
    const string License =
        "MIT License. Copyright (c) 2026 FonoLabs\n\n" +
        "Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated " +
        "documentation files (the \"Software\"), to deal in the Software without restriction, including without limitation " +
        "the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to " +
        "permit persons to whom the Software is furnished to do so, subject to the following conditions:\n\n" +
        "The above copyright notice and this permission notice shall be included in all copies or substantial portions of " +
        "the Software.\n\n" +
        "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE " +
        "WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR " +
        "COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR " +
        "OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.";

    static readonly string[] SettingsTabs = { "CONTROLS", "DISPLAY", "GAME SOUNDS", "ABOUT" };
    const int TabControls = 0, TabDisplay = 1, TabSounds = 2, TabAbout = 3;
    readonly List<Dialog> dialogs = new List<Dialog>();
    VisualElement dialogLayer;
    float dialogInputAt; // dialogs take no input before this time
    Dialog progress, settings, victory, mission;
    int settingsTab;
    Act? rebinding; // the control Settings is waiting for a new key or button for
    TextField pathField; // the game's folder in Settings, while that tab is shown
    Label pathStatus;
    string typedPath; // what the player gave as the game's folder if the game is not there, so the field can keep showing it

    Dialog Top => dialogs.Count > 0 ? dialogs[dialogs.Count - 1] : null;

    // ------------------------------------------------------------- basics

    Dialog NewDialog(string title, int width)
    {
        var d = new Dialog { panel = new VisualElement { style = { width = width, maxWidth = Length.Percent(94), backgroundColor = new Color(.11f, .12f, .14f) } } };
        d.panel.style.paddingLeft = d.panel.style.paddingRight = 34;
        d.panel.style.paddingTop = d.panel.style.paddingBottom = 26;
        d.panel.style.borderLeftWidth = d.panel.style.borderRightWidth = d.panel.style.borderTopWidth = d.panel.style.borderBottomWidth = 2;
        Border(d.panel, new Color(Accent.r, Accent.g, Accent.b, .7f));
        d.panel.Add(Para(title, 30, Accent));
        d.panel.Add(d.body = new VisualElement { style = { marginTop = 12 } });
        return d;
    }

    void Open(Dialog d)
    {
        dialogs.Add(d);
        ShowTop();
        Tween(.15f, t => { d.panel.style.opacity = t; Scale(d.panel, .96f + .04f * t); });
    }

    void Close(Dialog d)
    {
        if (d == null || !dialogs.Remove(d)) return;
        ShowTop();
        if (Top != null) Top.refresh?.Invoke();
        else if (!playing) RefreshMenu();
    }

    void ShowTop()
    {
        dialogLayer.Clear();
        dialogLayer.style.display = Top != null ? DisplayStyle.Flex : DisplayStyle.None;
        if (Top != null) dialogLayer.Add(Top.panel);
    }

    // text that starts at the left and wraps
    static Label Para(string text, int size, Color color)
    {
        var label = Text(text, size, color);
        label.style.unityTextAlign = TextAnchor.MiddleLeft;
        return label;
    }

    // Makes an element something the cursor can stand on and the mouse can click.
    VisualElement Item(Dialog d, VisualElement el, System.Action act)
    {
        int index = d.items.Count;
        d.items.Add((el, act));
        el.style.borderLeftWidth = el.style.borderRightWidth = el.style.borderTopWidth = el.style.borderBottomWidth = 2;
        // the cursor follows the mouse only while the mouse moves: a pointer left lying over the dialog does not pull it away
        el.RegisterCallback<PointerMoveEvent>(_ => { if (Top == d && !controls.Listening && d.at != index) { d.at = index; Mark(d); } });
        el.RegisterCallback<ClickEvent>(_ => { if (Top == d && !controls.Listening) { d.at = index; Mark(d); Choose(d); } });
        return el;
    }

    VisualElement Button(Dialog d, string text, System.Action act)
    {
        var button = Text(text, 22, Color.white);
        button.style.paddingLeft = button.style.paddingRight = 22;
        button.style.paddingTop = button.style.paddingBottom = 8;
        return Item(d, button, act);
    }

    void Mark(Dialog d) // shows where the cursor is
    {
        for (int i = 0; i < d.items.Count; i++)
        {
            Border(d.items[i].el, i == d.at ? Accent : new Color(1, 1, 1, .12f));
            d.items[i].el.style.backgroundColor = new Color(1, 1, 1, i == d.at ? .14f : .05f);
        }
    }

    void Choose(Dialog d)
    {
        Play("select", 3, 660);
        d.items[d.at].act();
    }

    void UpdateDialogs()
    {
        var d = Top;
        d.update?.Invoke();
        var keys = Keyboard.current;

        if (controls.Listening) // whatever is pressed now is the new control; Esc cancels here too while a controller is being rebound
        {
            if (keys != null && keys.escapeKey.wasPressedThisFrame) controls.CancelRebind();
            return;
        }
        var focused = dialogLayer.focusController?.focusedElement as VisualElement;
        if (pathField != null && focused != null && (focused == pathField || pathField.Contains(focused)))
        {
            // the player is typing: keys are letters now. Enter and Esc leave the field, which takes the folder over (ApplyPath)
            if (keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame))
                pathField.Blur();
            return;
        }
        if (Time.unscaledTime < dialogInputAt) return;

        char dir = Nav();
        int step = dir == 'U' ? -1 : dir == 'D' ? 1 : d.side != null ? 0 : dir == 'L' ? -1 : dir == 'R' ? 1 : 0;
        if (step != 0 && d.items.Count > 0)
        {
            d.at = Mathf.Clamp(d.at + step, 0, d.items.Count - 1);
            Mark(d);
        }
        if (d.side != null && (dir == 'L' || dir == 'R')) { d.side(dir == 'R' ? 1 : -1); return; }
        int tab = d.tabs == null ? 0 : controls.Pressed(Act.Next) ? 1 : controls.Pressed(Act.Prev) ? -1 : 0;
        if (tab != 0) { d.tabs(tab); return; }

        // Enter is on Act.Begin as well: on the keyboard it chooses what the cursor is on, like in every dialog
        bool enter = keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame);
        if ((enter || controls.Pressed(Act.Toggle)) && d.items.Count > 0) Choose(d);
        else if (d.begin != null && controls.Pressed(Act.Begin)) d.begin();
        else if (d.cancel != null && (controls.Pressed(Act.Back) || controls.Pressed(Act.Settings)))
        {
            Play("back", 3, 520);
            d.cancel();
        }
    }

    // ------------------------------------------------- message, progress

    // A message with buttons. Every button closes the dialog; the last one is also what Esc and B do.
    void Message(string title, string body, params (string label, System.Action act)[] buttons)
    {
        var d = NewDialog(title, 760);
        d.body.Add(Para(body, 22, Color.white));
        var row = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.FlexEnd, marginTop = 24 } };
        foreach (var (label, act) in buttons)
        {
            var button = Button(d, label, () => { act?.Invoke(); Close(d); });
            button.style.marginLeft = 12;
            row.Add(button);
        }
        d.body.Add(row);
        d.cancel = d.items[d.items.Count - 1].act;
        Mark(d);
        Open(d);
    }

    // The game sound import is running: nothing can be done until it ends (Trainer.FinishImport closes this).
    void ShowProgress()
    {
        progress = NewDialog("IMPORTING GAME SOUNDS", 760);
        var stage = Para(importStage, 22, Color.white);
        progress.body.Add(stage);
        var bar = new VisualElement { style = { height = 16, marginTop = 16, backgroundColor = new Color(1, 1, 1, .12f) } };
        var fill = new VisualElement { style = { height = Length.Percent(100), width = 0, backgroundColor = Accent } };
        bar.Add(fill);
        progress.body.Add(bar);
        var wait = Para("Please wait, this takes about half a minute.", 18, Dim);
        wait.style.marginTop = 14;
        progress.body.Add(wait);

        float shown = 0;
        progress.update = () =>
        {
            // quickly up to what the import reported, then creeping on a little so the bar keeps moving until the next report
            float reported = importProgress;
            shown = Mathf.MoveTowards(shown, Mathf.Min(1, reported + .08f), Time.unscaledDeltaTime * (shown < reported ? .8f : .012f));
            fill.style.width = Length.Percent(shown * 100);
            stage.text = importStage;
        };
        Open(progress);
    }

    // Before a mission: how long it is to be (D-022). The dialog comes up set to what the player chose for this loadout
    // the last time, with the cursor on Start: when nothing is to be changed, a second press of what brought the dialog
    // up begins the mission. That is Enter, or Start on a controller, which begins from wherever the cursor is. Left and
    // right change the length from anywhere in the dialog as well, and what is chosen is kept with the loadout at once.
    void AskMission()
    {
        mission = NewDialog("MISSION", 700);
        mission.cancel = () =>
        {
            var d = mission;
            mission = null;
            Close(d);
        };
        mission.side = step => StepLength(step);
        mission.begin = StartMission;
        mission.refresh = BuildMission;
        mission.at = 1; // Start
        BuildMission();
        Open(mission);
    }

    void BuildMission()
    {
        var d = mission;
        var loadout = loadouts[cur];
        d.body.Clear();
        d.items.Clear();
        d.body.Add(Para($"{loadout.name}   ·   {loadout.set.Count} stratagems", 20, Dim));

        string Name(int option) => option == WholeLoadout ? $"Whole loadout ({CallIns(option, loadout)} call-ins)" : $"{option} call-ins";
        var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, justifyContent = Justify.SpaceBetween, height = 56, marginTop = 16, paddingLeft = 16, paddingRight = 6 } };
        row.Add(Para("Length", 22, Color.white));
        var value = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
        var shorter = new Arrow('L', 20, 10) { color = Accent };
        shorter.RegisterCallback<ClickEvent>(e =>
        {
            e.StopPropagation(); // a click anywhere else on the row is a step the other way
            if (Top == mission) StepLength(-1);
        });
        value.Add(shorter);
        value.Add(Para(Name(LengthOption(loadout)), 22, Accent));
        value.Add(new Arrow('R', 20, 10) { color = Accent });
        row.Add(value);
        d.body.Add(Item(d, row, () => StepLength(1, true)));
        var usual = Para("Default: " + Name(DefaultLength(loadout)), 18, Dim);
        usual.style.marginTop = 6;
        usual.style.unityTextAlign = TextAnchor.MiddleRight;
        d.body.Add(usual);

        var buttons = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.FlexEnd, marginTop = 20 } };
        buttons.Add(Button(d, "Start", StartMission));
        var back = Button(d, "Cancel", d.cancel);
        back.style.marginLeft = 12;
        buttons.Add(back);
        d.body.Add(buttons);

        var hints = HintRow();
        hints.style.marginTop = 20;
        Fill(hints, scheme == 0 ? Hint("Length", Glyph("<Keyboard>/a", 32), Glyph("<Keyboard>/d", 32)) : Hint("Length", Glyph("<Gamepad>/dpad/left", 32), Glyph("<Gamepad>/dpad/right", 32)),
            Hint("Start", Act.Begin), Hint("Cancel", Act.Back));
        d.body.Add(hints);
        Mark(d);
    }

    // the next length, or the one before: they go round
    void StepLength(int step, bool quiet = false)
    {
        var loadout = loadouts[cur];
        int at = System.Array.IndexOf(MissionLengths, LengthOption(loadout));
        loadout.length = MissionLengths[(at + step + MissionLengths.Length) % MissionLengths.Length];
        Save();
        if (!quiet) Play("select", 3, 660);
        BuildMission();
    }

    void StartMission()
    {
        var d = mission;
        mission = null;
        Close(d);
        SetPlaying(true);
        Play("select", 3, 520);
    }

    // The end of a mission (D-017): what the player did in it, set out like the game's summary of a mission, and the
    // stratagems that took longest, the ones to practise. "Again" starts the same loadout over, as long as the mission
    // before; "Loadouts", Esc or B go back to the menu.
    void ShowVictory()
    {
        var d = victory = NewDialog("MISSION COMPLETED", 760);
        d.body.Add(Para("100% LIBERATED", 54, Color.white));
        d.body.Add(Para($"{loadouts[cur].name}   ·   {done} stratagems called in", 20, Dim));

        void Stat(string name, string value, Strat s = null)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, justifyContent = Justify.SpaceBetween, height = 40 } };
            var what = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            if (s != null) what.Add(Icon(s, 30));
            what.Add(Para(name, 22, Color.white));
            row.Add(what);
            row.Add(Para(value, 22, Accent));
            d.body.Add(row);
        }
        void Heading(string text)
        {
            var heading = Para(text, 20, Accent);
            heading.style.marginTop = 16;
            d.body.Add(heading);
        }
        Heading("MISSION STATS");
        Stat("In-mission time", $"{(int)(total / 60)}:{total % 60:00.0}");
        Stat("Average time", $"{total / done:0.00} s");
        Stat("Best time", $"{best:0.00} s");
        Stat("Accuracy", $"{100 * (presses - errors) / Mathf.Max(1, presses)}%");
        Stat("Mistakes", errors.ToString());
        Stat("Best streak", bestStreak.ToString());
        // by the average over the mission, so one slip does not put a stratagem here that otherwise went well
        var slowest = times.GroupBy(x => x.s).Select(g => (s: g.Key, t: g.Average(x => x.t))).OrderByDescending(x => x.t).Take(3).ToList();
        if (slowest.Count > 1)
        {
            Heading("SLOWEST");
            foreach (var (s, t) in slowest) Stat(s.name, $"{t:0.00} s", s);
        }

        System.Action leave = () => { victory = null; Close(d); SetPlaying(false); };
        var row = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.FlexEnd, marginTop = 24 } };
        row.Add(Button(d, "Again", () => { victory = null; Close(d); SetPlaying(true); }));
        var back = Button(d, "Loadouts", leave);
        back.style.marginLeft = 12;
        row.Add(back);
        d.body.Add(row);
        d.cancel = leave;
        dialogInputAt = Time.unscaledTime + 1; // the press that threw the last stratagem, or one right after it, is not a choice here
        Mark(d);
        Open(d);
    }

    // First start: the game's sounds need the game, so the player is asked once, and not when the sounds are already there.
    void AskAboutSounds()
    {
        if (PlayerPrefs.GetInt("soundsAsked", 0) == 1 || SoundsFound() > 0) return;
        System.Action asked = () => { PlayerPrefs.SetInt("soundsAsked", 1); PlayerPrefs.Save(); };
        Message("GAME SOUNDS", SoundsOffer, ("Import now", () => { asked(); StartImport(); }), ("Later", asked));
    }

    // ----------------------------------------------------------- settings

    void OpenSettings(int tab = TabControls)
    {
        settingsTab = tab;
        Play("tab", 3, 520);
        if (settings != null) // already open: just go to the tab
        {
            settings.at = 0;
            BuildSettings();
            return;
        }
        settings = NewDialog("SETTINGS", 1040);
        settings.cancel = CloseSettings;
        settings.side = settings.tabs = step => OpenSettings((settingsTab + step + SettingsTabs.Length) % SettingsTabs.Length);
        settings.refresh = BuildSettings;
        BuildSettings();
        Open(settings);
    }

    void CloseSettings()
    {
        controls.CancelRebind();
        var d = settings;
        settings = null;
        pathField = null;
        Close(d);
    }

    void BuildSettings()
    {
        var d = settings;
        d.body.Clear();
        d.items.Clear();
        pathField = null;

        // the tabs between the buttons that step through them, like the loadouts of the menu
        var tabs = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 18 } };
        VisualElement Step(Act act, int step)
        {
            var glyph = Glyph(act);
            glyph.RegisterCallback<ClickEvent>(_ => { if (Top == settings && !controls.Listening) settings.tabs(step); });
            return glyph;
        }
        var before = Step(Act.Prev, -1);
        before.style.marginRight = 11;
        tabs.Add(before);
        for (int i = 0; i < SettingsTabs.Length; i++)
        {
            int index = i;
            var tab = Text(SettingsTabs[i], 22, i == settingsTab ? Bg : Dim);
            tab.style.backgroundColor = i == settingsTab ? Accent : new Color(1, 1, 1, .06f);
            tab.style.paddingLeft = tab.style.paddingRight = 16;
            tab.style.paddingTop = tab.style.paddingBottom = 6;
            tab.style.marginRight = 8;
            tab.RegisterCallback<ClickEvent>(_ => { if (Top == settings && !controls.Listening && index != settingsTab) OpenSettings(index); });
            tabs.Add(tab);
        }
        tabs.Add(Step(Act.Next, 1));
        d.body.Add(tabs);

        // All the tabs are laid out, side by side, and only the chosen one is shown and takes input. That makes the
        // dialog as high as its highest tab needs, so it keeps its size and its place when the player goes from tab to tab.
        var pages = new VisualElement { style = { flexDirection = FlexDirection.Row } };
        d.body.Add(pages);
        VisualElement Page(int tab, Dialog owner)
        {
            var page = new VisualElement { style = { width = Length.Percent(100), flexShrink = 0 } };
            if (tab == TabControls) ControlsTab(owner, page);
            else if (tab == TabDisplay) DisplayTab(owner, page);
            else if (tab == TabSounds) SoundsTab(owner, page);
            else AboutTab(page);
            return page;
        }
        for (int i = 0; i < SettingsTabs.Length; i++)
        {
            if (i == settingsTab) continue;
            var other = Page(i, new Dialog()); // a dialog that is never open: what the cursor could stand on there goes nowhere
            other.style.visibility = Visibility.Hidden;
            pages.Add(other);
        }
        pathField = null; // the folder field of a tab that is not shown is not the one to type in
        pages.Insert(0, Page(settingsTab, d));

        var hints = HintRow();
        hints.style.marginTop = 20;
        var close = Hint("Close", Act.Back);
        close.RegisterCallback<ClickEvent>(_ => { if (Top == settings && !controls.Listening) CloseSettings(); });
        if (d.items.Count > 0) Fill(hints, Hint("Move", MoveGlyph()), Hint("Choose", Act.Toggle), close);
        else Fill(hints, close);
        d.body.Add(hints);

        d.at = Mathf.Clamp(d.at, 0, Mathf.Max(0, d.items.Count - 1));
        Mark(d);
    }

    // The controls of practice, for the keyboard and mouse or for a controller: whichever the player touched last.
    void ControlsTab(Dialog d, VisualElement page)
    {
        int set = scheme == 0 ? 0 : 1;
        page.Add(Para(set == 0
            ? "KEYBOARD AND MOUSE.  Press a button on a controller to see its controls instead."
            : "CONTROLLER.  Press a key to see the controls of the keyboard and mouse instead.", 18, Dim));
        for (int i = 0; i < Controls.Rebindable; i++)
        {
            var act = (Act)i;
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, justifyContent = Justify.SpaceBetween, height = 50, marginTop = 6, paddingLeft = 16, paddingRight = 12 } };
            row.Add(Para(Controls.Labels[i], 22, Color.white));
            var bound = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            if (rebinding == act) // what cancels is what Controls.Rebind gave for that
            {
                bound.Add(Para(set == 0 ? "Press a key or a mouse button...  " : "Press a button...  ", 20, Accent));
                bound.Add(Glyph(set == 0 ? "<Keyboard>/escape" : Controls.PadStart, 30));
                bound.Add(Para("cancels", 20, Accent));
            }
            else
            {
                // a direction also has the game's default, which cannot be changed, drawn fainter: W, A, S, D or the D-pad (D-019)
                if (i < 4 && !controls.Taken(Controls.Fixed[i][set]))
                {
                    var always = Glyph(Controls.Fixed[i][set], 34);
                    always.style.opacity = .5f;
                    always.style.marginRight = 8;
                    bound.Add(always);
                }
                bound.Add(Glyph(act, 34));
            }
            row.Add(bound);
            page.Add(Item(d, row, () =>
            {
                rebinding = act;
                controls.Rebind(act, set, () =>
                {
                    rebinding = null;
                    dialogInputAt = Time.unscaledTime + .25f; // what was just pressed was meant for the control, not for the dialog
                    if (settings != null) BuildSettings();
                });
                BuildSettings();
            }));
            if (act == Act.Menu) // how that control works, under the game's name for it
                page.Add(Setting(d, "Stratagem menu: input type", Controls.InputTypes[controls.MenuType(set)],
                    () => controls.SetMenuType(set, controls.MenuType(set) == Controls.Hold ? Controls.Press : Controls.Hold)));
        }
        var reset = Button(d, "Reset to defaults", () => { controls.Reset(set); BuildSettings(); });
        reset.style.alignSelf = Align.FlexStart;
        reset.style.marginTop = 16;
        page.Add(reset);
        var notes = new VisualElement { style = { marginTop = 14 } };
        notes.Add(Para("The fainter control of a direction is the game's default: it always works as well and cannot be changed.", 18, Dim));
        if (set == 0)
        {
            notes.Add(Para("Input type Press: one press opens the Stratagem menu, the next one closes it.", 18, Dim));
            notes.Add(Para("Menus and dialogs always take W, A, S, D and the arrow keys.", 18, Dim));
        }
        else
        {
            notes.Add(Line(18, Dim, "Input type Press: one press opens the Stratagem menu, the next one or", Glyph("<Gamepad>/buttonEast", 24), "closes it."));
            notes.Add(Line(18, Dim, "Menus and dialogs always take", Glyph("<Gamepad>/dpad", 24), "and", Glyph("<Gamepad>/leftStick", 24)));
        }
        page.Add(notes);
    }

    // a line of text with glyphs in it: strings and elements, in the order given
    static VisualElement Line(int size, Color color, params object[] parts)
    {
        var line = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
        foreach (var part in parts)
        {
            var element = part as VisualElement;
            if (element == null)
            {
                element = Para((string)part, size, color);
                element.style.whiteSpace = WhiteSpace.NoWrap;
            }
            element.style.flexShrink = 0;
            line.Add(element);
        }
        return line;
    }

    // A row with the name of a setting and what it is set to; choosing the row changes it.
    // there: false for a setting that does nothing as things are. It is drawn faint, and choosing it is refused.
    VisualElement Setting(Dialog d, string name, string value, System.Action change, bool there = true) =>
        Setting(d, Para(name, 22, Color.white), value, change, there);

    VisualElement Setting(Dialog d, VisualElement name, string value, System.Action change, bool there = true)
    {
        var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, justifyContent = Justify.SpaceBetween, height = 50, marginTop = 6, paddingLeft = 16, paddingRight = 12 } };
        if (!there) name.style.opacity = .4f;
        row.Add(name);
        row.Add(Para(value, 22, there ? Accent : Dim));
        return Item(d, row, () =>
        {
            if (there) change();
            else Refused();
            BuildSettings();
        });
    }

    // the arrows of a code on one key cap
    static VisualElement CodeCap(string code, int size)
    {
        var cap = Cap("", size);
        cap.style.paddingLeft = cap.style.paddingRight = 4;
        foreach (char dir in code) cap.Add(new Arrow(dir, (int)(size * .45f), 1) { color = Color.white });
        return cap;
    }

    // How the app shows itself: in the tray with its shortcut (D-025, a build for Windows only), or in full screen,
    // which is for an app that does not stay in the tray.
    void DisplayTab(Dialog d, VisualElement page)
    {
        void Note(VisualElement note, int gap = 4)
        {
            note.style.marginTop = gap;
            page.Add(note);
        }
        if (Tray.Supported)
        {
            page.Add(Setting(d, "Stay in the tray", tray ? "On" : "Off", () => SetTray(!tray)));
            page.Add(Setting(d, Line(22, Color.white, "Shortcut", Cap("Ctrl", 30), Cap("Alt", 30), CodeCap(Tray.Code, 30)),
                tray && trayShortcut ? "On" : "Off", () => SetTrayShortcut(!trayShortcut), tray));
            page.Add(Setting(d, "Start with Windows", tray && Tray.StartsWithWindows ? "On" : "Off", () => Tray.StartsWithWindows = !Tray.StartsWithWindows, tray));
        }
        // the mode changes a frame after it was asked for: UpdateFullScreen draws the tab again then
        page.Add(Setting(d, "Full screen", FullScreen ? "On" : "Off", () => SetFullScreen(!FullScreen), !tray));
        if (!tray)
        {
            Note(Para("F11 switches full screen at any time. Stratagym starts the way it was left.", 18, Dim), 16);
            if (Tray.Supported) Note(Para("In the tray Stratagym keeps running when its window is closed, and a shortcut brings it up from anywhere.", 18, Dim));
            return;
        }
        Note(Para("Closing the window leaves Stratagym in the tray, next to the clock. Click its icon to bring the window back, " +
            "right-click it to quit.", 18, Dim), 16);
        Note(Para("The shortcut works from anywhere, also from inside Helldivers 2: hold Ctrl and Alt and enter the code of Reinforce " +
            "on W, A, S, D or the arrow keys. The same again hides Stratagym.", 18, Dim));
        Note(Para("Full screen is for when Stratagym does not stay in the tray: here it is always a window.", 18, Dim));
        var quit = Button(d, "Quit Stratagym", () =>
        {
            leaving = true;
            Application.Quit();
        });
        quit.style.alignSelf = Align.FlexStart;
        quit.style.marginTop = 16;
        page.Add(quit);
    }

    // Where the game is, and the import of its sounds.
    void SoundsTab(Dialog d, VisualElement page)
    {
        int sounds = SoundsFound();
        page.Add(Para("Stratagym can play the stratagem sounds, the music and the controller haptics of Helldivers 2. They are read " +
            "from your own installed copy of the game and stay on this computer. Nothing from the game comes with Stratagym.", 20, Color.white));
        var state = Para(sounds == 0
            ? $"Not imported: Stratagym {(own.Count > 0 ? "plays its own sounds" : "beeps")}, has no music, and a controller gives plain pulses."
            : $"Imported: {sounds} of {GameSounds.Sum(bank => bank.Value.Count)} sounds, {Music.Found(soundDir)} of {Music.Wanted} pieces of music " +
              $"and {Haptics.Found(soundDir)} of {Haptics.Wanted} haptic effects.", 20, sounds == 0 ? Dim : Accent);
        state.style.marginTop = 12;
        page.Add(state);

        var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, height = 56, marginTop = 18, paddingLeft = 16, paddingRight = 12 } };
        var label = Para("Helldivers 2 folder", 22, Color.white);
        label.style.flexShrink = 0;
        label.style.marginRight = 16;
        row.Add(label);
        // The field can take the focus only once the player chooses or clicks its row. Otherwise UI Toolkit's own
        // navigation gives it the focus as soon as a direction is pressed, and the keys that follow get typed into it.
        var field = pathField = new TextField { value = typedPath ?? GameDir() ?? "", focusable = false };
        pathField.style.flexGrow = 1;
        pathField.style.flexBasis = 0;
        pathField.style.fontSize = 18;
        var input = pathField.Q(className: TextField.inputUssClassName);
        if (input != null)
        {
            input.style.backgroundColor = new Color(0, 0, 0, .45f);
            input.style.color = Color.white;
            input.style.paddingLeft = input.style.paddingRight = 8;
            input.style.paddingTop = input.style.paddingBottom = 6;
            Border(input, new Color(1, 1, 1, .35f));
        }
        field.RegisterCallback<FocusOutEvent>(_ =>
        {
            field.focusable = false;
            if (field == pathField) ApplyPath(); // not when the tab was left while typing: that field is gone
        });
        row.Add(field);
        page.Add(Item(d, row, () =>
        {
            field.focusable = true;
            field.Focus();
        }));

        page.Add(pathStatus = Para("", 18, Dim));
        pathStatus.style.marginTop = 6;
        ShowPathStatus();

        var import = Button(d, sounds == 0 ? "Import game sounds" : "Import again", () =>
        {
            ApplyPath();
            if (typedPath == null) StartImport(); // else the field says that the game is not in that folder
        });
        import.style.alignSelf = Align.FlexStart;
        import.style.marginTop = 16;
        page.Add(import);

        // the game's music plays at the game's own level or not at all (off: it is not even loaded)
        var onOff = Setting(d, "Music", musicOn ? "On" : "Off", () => SetMusic(!musicOn));
        onOff.style.marginTop = 16;
        page.Add(onOff);
    }

    float MusicLevel => musicOn && !ownOnly ? 1 : 0;

    void SetMusic(bool on)
    {
        musicOn = on;
        music.Volume = MusicLevel;
        PlayerPrefs.SetInt("musicOn", on ? 1 : 0);
        PlayerPrefs.Save();
    }

    // Takes over what is in the folder field: a folder with the game in it is kept for the import, anything else is refused.
    void ApplyPath()
    {
        if (pathField == null) return;
        string typed = pathField.value.Trim(), dir = AsGameDir(typed);
        typedPath = dir == null && typed != "" ? typed : null;
        PlayerPrefs.SetString("gameDir", dir ?? "");
        PlayerPrefs.Save();
        if (dir != null) pathField.SetValueWithoutNotify(dir);
        ShowPathStatus();
    }

    void ShowPathStatus()
    {
        bool found = GameDir() != null;
        pathStatus.text = typedPath != null ? "Helldivers 2 is not in that folder."
            : found ? "The game is there. For another copy of it, type or paste its folder here, or drop the folder on this window."
            : "Helldivers 2 was not found in your Steam libraries. Type or paste the folder it is installed in, or drop that folder on this window.";
        pathStatus.style.color = typedPath != null || !found ? Bad : Dim;
    }

    // A folder dropped on the window goes to the folder field of Settings, as if it had been typed there.
    void GameDropped(string path)
    {
        if (settings != null && Top != settings) return; // a message is up over Settings
        string dir = AsGameDir(path);
        typedPath = dir == null ? path : null;
        PlayerPrefs.SetString("gameDir", dir ?? "");
        PlayerPrefs.Save();
        OpenSettings(TabSounds);
    }

    void AboutTab(VisualElement page)
    {
        void Add(string text, int size, Color color, int gap)
        {
            var label = Para(text, size, color);
            label.style.marginTop = gap;
            page.Add(label);
        }
        Add($"STRATAGYM {Application.version}", 22, Accent, 0);
        Add("An unofficial fan-made trainer for Helldivers 2 stratagem codes, by FonoLabs. It is not affiliated with, endorsed by or " +
            "sponsored by Arrowhead Game Studios or Sony Interactive Entertainment. Helldivers 2, its stratagem names and the designs " +
            "of its stratagem icons belong to them.", 18, Color.white, 4);
        Add("THIRD-PARTY MATERIAL", 20, Accent, 16);
        Add("Stratagem icons by nvigneux (github.com/nvigneux/Helldivers-2-Stratagems-icons-svg).\n" +
            "Controller button pictures from Input Prompts by Kenney (kenney.nl), Creative Commons Zero (CC0).\n" +
            (own.Count > 0 ? "Sound effects generated with ElevenLabs (elevenlabs.io).\n" : "") +
            "Game sound import by filediver (github.com/xypwn/filediver), BSD 3-Clause License; its license text is in the " +
            "StreamingAssets/filediver folder of the app.\n" +
            "Stratagem codes from hellstrat.com and helldivers.wiki.gg.  Made with Unity.", 18, Color.white, 4);
        Add("LICENSE", 20, Accent, 16);
        Add("Stratagym's own source code is released under the MIT License. The license does not cover the third-party material " +
            "above or anything belonging to Helldivers 2.", 18, Color.white, 4);
        Add(License, 14, Dim, 10);
    }

    // -------------------------------------------------------------- shots

    // `-shots <folder>` is the check of the interface, for someone who cannot see or press: it saves a picture of every
    // screen and dialog to the folder, the menu at several window sizes, then goes through Settings, rebinding and a few
    // call-ins with key, button and stick presses fed to the Input System as if they came from the devices. What does not react
    // or is not laid out as it should is logged as an error starting with "Shots:". The player's own controls, the
    // settings of the tray and full screen, if the app was in it, are put back at the end. What the check leaves changed
    // is what is saved about the window: its size and that it is not maximized any more, and the window to come back
    // to from full screen. The tray itself the check cannot try: it has no icon there (Trainer.checkRun), only the
    // setting, which it starts with switched off so that full screen can be gone through.
    System.Collections.IEnumerator Shots(string dir)
    {
        Application.runInBackground = true; // the window does not need the focus...
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; // ...and neither do the presses
        int savedTray = PlayerPrefs.GetInt("tray", 1), savedShortcut = PlayerPrefs.GetInt("trayShortcut", 1);
        tray = false;
        Directory.CreateDirectory(dir);
        int count = 0;
        System.Collections.IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(.6f); // until the animations have settled
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++count:00}-{name}.png"));
            yield return new WaitForSecondsRealtime(.2f);
        }
        void Expect(bool ok, string what) { if (!ok) Debug.LogError("Shots: expected " + what); }

        // the check resizes its window: full screen is left for as long as it runs
        bool wasFull = FullScreen;
        SetFullScreen(false);
        for (int i = 0; i < 120 && FullScreen; i++) yield return null;

        // --- pictures
        string[] devices = { "keyboard", "xbox", "playstation" };
        for (scheme = 0; scheme < 3; scheme++)
        {
            RefreshMenu();
            yield return Shot("menu-" + devices[scheme]);
        }
        // ALL is the app's own loadout: first, and with every stratagem whatever was saved of it
        Expect(loadouts[0].everything && loadouts.Count(l => l.name == "ALL") == 1 && loadouts[0].set.Count == strats.Count,
            $"the loadout ALL to come first and hold all {strats.Count} stratagems: it holds {loadouts[0].set.Count}");

        // the menu at other window sizes: the stratagems have to stay between the loadout above them and the hints below
        int startWidth = Screen.width, startHeight = Screen.height;
        foreach (var (w, h) in new[] { (startWidth, startHeight), (startWidth * 3 / 4, startHeight * 3 / 4), (1280, 720), (1500, 700), (1000, 900), (800, 600), (startWidth, startHeight) })
        {
            Screen.SetResolution(w, h, FullScreenMode.Windowed);
            for (int i = 0; i < 60 && (Screen.width != w || Screen.height != h); i++) yield return null;
            yield return Shot($"menu-{Screen.width}x{Screen.height}");
            Expect(GridFits(), $"the stratagems to stay inside their part of the menu at {Screen.width}x{Screen.height}");
            float icons = orderRow.Children().Select(icon => icon.layout.yMax).DefaultIfEmpty(0).Max();
            Expect(orderRow.layout.height <= icons + 6, $"the row of the loadout to end where its icons do at {Screen.width}x{Screen.height}: it is {orderRow.layout.height:0} high, they need {icons:0}");
            if (w != 1500) continue;
            // the widest of these windows is the lowest one for the interface: the highest dialog has to fit into it
            OpenSettings(TabControls);
            yield return Shot("settings-in-a-wide-window");
            var panel = settings.panel.worldBound;
            Expect(panel.yMin >= 0 && panel.yMax <= dialogLayer.worldBound.yMax,
                $"Settings to fit into a window of {Screen.width}x{Screen.height}: it reaches from {panel.yMin:0} to {panel.yMax:0} of {dialogLayer.worldBound.yMax:0}");
            CloseSettings();
        }

        // switching loadouts: the tiles of a loadout pop in at the same moment, and a switch ends what the one before
        // it started. Two loadouts of the check's own stand in for the player's, which are put back afterwards.
        string savedLoadouts = PlayerPrefs.GetString("loadouts", "");
        int savedCur = cur;
        var playersLoadouts = loadouts.ToList();
        loadouts.Clear();
        loadouts.Add(new Loadout { name = "EVERYTHING", set = strats.Select(s => s.name).ToList() });
        loadouts.Add(new Loadout { name = "ONE", set = new List<string> { strats[strats.Count - 1].name } });
        float Size(Strat s) => s.tile.style.scale.value.value.x;
        cur = 1;
        SwitchLoadout(0);
        RefreshMenu();
        var others = strats.Where(s => s != cursor).ToList();
        bool together = true, popped = false;
        for (float until = Time.unscaledTime + .1f; Time.unscaledTime < until;)
        {
            yield return null;
            together &= others.All(s => Mathf.Abs(Size(s) - Size(others[0])) < .001f);
            popped |= Size(others[0]) > 1.01f;
        }
        Expect(popped, "the tiles of a loadout to pop in when it is chosen");
        Expect(together, "all the tiles of a loadout to pop in at the same moment");
        SwitchLoadout(1);
        RefreshMenu();
        bool still = true;
        for (float until = Time.unscaledTime + .5f; Time.unscaledTime < until;)
        {
            yield return null;
            still &= strats.Where(s => s != cursor && !On(s)).All(s => Size(s) == 1);
        }
        Expect(still, "the tiles of the loadout before to stop moving when another loadout is chosen");
        yield return Shot("menu-loadout-of-one");

        // A mission with a loadout larger than the game's call-in menu: what is thrown leaves the menu, and when
        // everything was thrown once the mission is over. A small loadout keeps all of its stratagems in the menu, like
        // the game, and is gone through until the mission has its length.
        keepOpen = true;
        cur = 0;
        SetPlaying(true);
        int all = rows.Count;
        var thrown = queue[0];
        Expect(goal == all && liberatedLabel.text == "0% LIBERATED", $"a mission with {all} stratagems to be {all} call-ins long and to start at 0%: {goal}, {liberatedLabel.text}");
        yield return Shot("practice-large-loadout");
        armed = true;
        Throw();
        Expect(all == strats.Count && rows.Count == all - 1 && rows.All(r => r.s != thrown), "a thrown stratagem to leave the call-in menu of a large loadout");
        while (rows.Count > 10)
        {
            armed = true;
            Throw();
        }
        StopSounds(); // a hundred throws at once are not to be heard
        Expect(liberatedLabel.text == $"{100 * (all - 10) / all}% LIBERATED", "the bar of the mission to follow the call-ins: it says " + liberatedLabel.text);
        yield return Shot("practice-large-loadout-ten-left");
        for (int i = 0; i < 10; i++)
        {
            armed = true;
            Throw();
        }
        StopSounds();
        Expect(victory != null && Top == victory, "the summary of the mission to come up once the whole loadout was called in");
        yield return Shot("victory");
        if (victory != null)
        {
            victory.at = 0; // Again
            Choose(victory);
        }
        Expect(victory == null && dialogs.Count == 0 && playing && done == 0 && rows.Count == all,
            $"Again to start the mission over, with every stratagem back in the call-in menu: {rows.Count} of {all} are");
        SetPlaying(false);
        cur = 1;
        SetPlaying(true);
        armed = true;
        Throw();
        Expect(rows.Count == 1 && goal == MissionSize, $"a loadout of one to keep its stratagem in the call-in menu for a mission of {MissionSize} call-ins: {rows.Count} rows, {goal} call-ins");
        while (done < goal && victory == null)
        {
            armed = true;
            Throw();
        }
        StopSounds();
        Expect(victory != null, "the mission of a small loadout to end as well");
        victory?.cancel();
        Expect(victory == null && dialogs.Count == 0 && !playing, "leaving the summary to go back to the menu");
        keepOpen = false;

        loadouts.Clear();
        loadouts.AddRange(playersLoadouts);
        cur = savedCur;
        PlayerPrefs.SetString("loadouts", savedLoadouts);
        PlayerPrefs.SetInt("cur", savedCur);
        PlayerPrefs.Save();
        RefreshMenu();

        // Settings on every tab: the dialog has to stay where it is and as high as it is, whatever the tab holds
        var settingsAt = new List<Rect>();
        System.Collections.IEnumerator SettingsShot(string name)
        {
            yield return Shot("settings-" + name);
            settingsAt.Add(settings.panel.worldBound);
        }
        for (scheme = 0; scheme < 3; scheme++)
        {
            RefreshMenu();
            OpenSettings(0);
            yield return SettingsShot("controls-" + devices[scheme]);
        }
        scheme = 0;
        RefreshMenu();
        OpenSettings(TabDisplay);
        yield return SettingsShot("display");
        if (Tray.Supported) // the tab while the app stays in the tray
        {
            tray = true;
            BuildSettings();
            yield return SettingsShot("display-tray");
            tray = false;
            BuildSettings();
        }
        OpenSettings(TabSounds);
        yield return SettingsShot("sounds");
        typedPath = @"D:\Games\Somewhere else";
        BuildSettings();
        yield return SettingsShot("sounds-wrong-folder");
        typedPath = null;
        OpenSettings(TabAbout);
        yield return SettingsShot("about");
        CloseSettings();
        Expect(settingsAt.All(at => Mathf.Abs(at.yMin - settingsAt[0].yMin) < 1 && Mathf.Abs(at.yMax - settingsAt[0].yMax) < 1),
            "Settings to keep its place and its height from tab to tab: its top and bottom were " + string.Join(", ", settingsAt.Select(at => $"{at.yMin:0} and {at.yMax:0}")));

        Message("GAME SOUNDS", SoundsOffer, ("Import now", null), ("Later", null));
        yield return Shot("first-start");
        Close(Top);
        importProgress = .55f;
        importStage = "Reading the game's sounds (2 of 2)...";
        ShowProgress();
        yield return Shot("import-progress");
        Close(progress);
        Message("GAME SOUNDS", "Imported 36 sounds, 2 pieces of music and 8 haptic effects from the game.", ("OK", null));
        yield return Shot("import-result");
        Close(Top);
        Message("DELETE LOADOUT", "Delete LOADOUT 2 with its 6 stratagems?", ("Delete", null), ("Cancel", null));
        yield return Shot("delete-loadout");
        Close(Top);
        // the length of a mission, asked before it begins
        for (scheme = 0; scheme < 3; scheme++)
        {
            RefreshMenu();
            AskMission();
            yield return Shot("mission-" + devices[scheme]);
            mission.cancel();
        }
        scheme = 0;
        RefreshMenu();

        // --- presses
        var keys = Keyboard.current;
        System.Collections.IEnumerator Tap(Key key, Key held = Key.None) // presses a key and lets it go, another one staying down
        {
            InputSystem.QueueStateEvent(keys, held == Key.None ? new KeyboardState(key) : new KeyboardState(held, key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keys, held == Key.None ? new KeyboardState() : new KeyboardState(held));
            yield return null;
            yield return null;
        }
        System.Collections.IEnumerator Push(Gamepad g, GamepadButton button)
        {
            InputSystem.QueueStateEvent(g, new GamepadState(button));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(g, new GamepadState());
            yield return null;
            yield return null;
        }
        System.Collections.IEnumerator Click() // the left mouse button
        {
            InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(Mouse.current, new MouseState());
            yield return null;
        }
        var settled = new WaitForSecondsRealtime(.5f); // a new control is taken a moment after the press, and the dialog then waits a moment more
        string binds = PlayerPrefs.GetString("binds", "");
        int[] types = { controls.MenuType(0), controls.MenuType(1) };
        controls.Reset(0);
        controls.Reset(1);

        // Settings with the keyboard: Throw goes to F, then Up takes F and Throw gets Up's arrow key in exchange
        yield return Tap(Key.Escape);
        Expect(settings != null, "Esc to open Settings");
        for (int i = 0; i < 6; i++) yield return Tap(Key.S);
        yield return Tap(Key.Space);
        Expect(controls.Listening, "Space on a control to wait for its new key");
        yield return Shot("pressed-waiting-for-a-key");
        yield return Tap(Key.F);
        yield return settled;
        Expect(controls.Path(Act.Throw, 0) == "<Keyboard>/f", "Throw to be on F, it is on " + controls.Path(Act.Throw, 0));
        for (int i = 0; i < 6; i++) yield return Tap(Key.UpArrow);
        yield return Tap(Key.Enter);
        yield return Tap(Key.F);
        yield return settled;
        Expect(controls.Path(Act.Up, 0) == "<Keyboard>/f" && controls.Path(Act.Throw, 0) == "<Keyboard>/upArrow", "Up and Throw to have swapped keys");
        yield return Tap(Key.Space);
        yield return Tap(Key.Escape);
        yield return settled;
        Expect(!controls.Listening && settings != null && controls.Path(Act.Up, 0) == "<Keyboard>/f", "Esc to cancel waiting for a key and nothing else");
        yield return Shot("pressed-keys-swapped");
        // the input type of the Stratagem menu is the row under that control
        for (int i = 0; i < 5; i++) yield return Tap(Key.DownArrow);
        yield return Tap(Key.Space);
        Expect(controls.MenuType(0) == Controls.Press, "Space on the input type of the Stratagem menu to change it to Press");
        yield return Shot("pressed-input-type-press");
        for (int i = 0; i < 2; i++) yield return Tap(Key.DownArrow);
        yield return Tap(Key.Space);
        Expect(controls.Path(Act.Up, 0) == "<Keyboard>/upArrow" && controls.Path(Act.Throw, 0) == "<Mouse>/leftButton" && controls.MenuType(0) == Controls.Hold,
            "Reset to defaults to put the keys and the input type back");
        yield return Tap(Key.D);
        Expect(settingsTab == TabDisplay, "D to go to the Display tab");

        // The tray (D-025): with the setting on the app is a window. F11 and the Full screen switch are refused, the
        // row of the shortcut can be chosen, and switching the setting off gives full screen back.
        int fullRow = 0; // where the Full screen switch is on the tab
        if (Tray.Supported)
        {
            fullRow = 3;
            yield return Tap(Key.Space);
            Expect(tray, "Space on Stay in the tray to switch it on");
            yield return Tap(Key.F11);
            for (int i = 0; i < 30; i++) yield return null;
            Expect(!FullScreen, "F11 to be refused while the app stays in the tray");
            bool listened = trayShortcut;
            yield return Tap(Key.S);
            yield return Tap(Key.Space);
            Expect(trayShortcut != listened, "Space on Shortcut to switch the shortcut " + (listened ? "off" : "on"));
            yield return Tap(Key.Space);
            Expect(trayShortcut == listened, "Space on Shortcut again to put it back");
            yield return Shot("pressed-tray-on");
            for (int i = 0; i < 2; i++) yield return Tap(Key.S);
            yield return Tap(Key.Space);
            for (int i = 0; i < 30; i++) yield return null;
            Expect(!FullScreen, "the Full screen switch to be refused while the app stays in the tray");
            for (int i = 0; i < fullRow; i++) yield return Tap(Key.W);
            yield return Tap(Key.Space);
            Expect(!tray, "Space on Stay in the tray again to switch it off");
            for (int i = 0; i < fullRow; i++) yield return Tap(Key.S);
        }

        // full screen with F11 and back with the switch of that tab, to a window as large as before
        int wide = Screen.width, high = Screen.height;
        yield return Tap(Key.F11);
        for (int i = 0; i < 120 && !FullScreen; i++) yield return null;
        Expect(FullScreen && Screen.fullScreen, "F11 to go to full screen");
        int fullWide = Screen.width, fullHigh = Screen.height;
        yield return Shot("pressed-full-screen");
        yield return Tap(Key.Space);
        for (int i = 0; i < 120 && (FullScreen || Screen.width != wide || Screen.height != high); i++) yield return null;
        Expect(!FullScreen && Screen.width == wide && Screen.height == high,
            $"the Full screen switch to bring back the window of {wide}x{high}: it is {Screen.width}x{Screen.height}, {Screen.fullScreenMode}");

        // the same from a maximized window, which has to come back maximized
        var settle = new WaitForSecondsRealtime(.5f);
        Screen.fullScreenMode = FullScreenMode.MaximizedWindow;
        yield return settle;
        int maxWide = Screen.width, maxHigh = Screen.height;
        Expect(Screen.fullScreenMode == FullScreenMode.MaximizedWindow && !FullScreen, $"a maximized window: it is {Screen.width}x{Screen.height}, {Screen.fullScreenMode}");
        yield return Tap(Key.F11);
        for (int i = 0; i < 120 && !FullScreen; i++) yield return null;
        Expect(FullScreen && Screen.width == fullWide && Screen.height == fullHigh,
            $"F11 from a maximized window to fill the display like from any other, {fullWide}x{fullHigh}: it is {Screen.width}x{Screen.height}, {Screen.fullScreenMode}");
        yield return settle;
        yield return Tap(Key.F11);
        for (int i = 0; i < 120 && FullScreen; i++) yield return null;
        yield return settle;
        Expect(Screen.fullScreenMode == FullScreenMode.MaximizedWindow && Screen.width == maxWide && Screen.height == maxHigh,
            $"F11 to bring back the maximized window of {maxWide}x{maxHigh}: it is {Screen.width}x{Screen.height}, {Screen.fullScreenMode}");
        yield return Shot("pressed-maximized-again");
        Screen.SetResolution(wide, high, FullScreenMode.Windowed);
        for (int i = 0; i < 120 && (Screen.width != wide || Screen.height != high); i++) yield return null;

        yield return Tap(Key.D);
        yield return Tap(Key.E);
        Expect(settingsTab == TabAbout, "D and then E to go on to the About tab");
        yield return Tap(Key.Q);
        Expect(settingsTab == TabSounds, "Q to go back a tab");
        yield return Tap(Key.Escape);
        Expect(settings == null && dialogs.Count == 0, "Esc to close Settings");

        // ALL keeps every stratagem: Space switches nothing off there
        int mine = cur;
        SwitchLoadout(0);
        RefreshMenu();
        yield return Tap(Key.Space);
        Expect(loadouts[0].set.Count == strats.Count, "Space to leave ALL with every stratagem");
        yield return Shot("pressed-all-stays-whole");
        SwitchLoadout(mine);
        RefreshMenu();

        // Practice with the keyboard. W, A, S and D enter the code whatever the player set, and so do the keys the
        // player has next to them, the arrow keys to begin with. A W, A, S or D that the player gave to another
        // control is that control only: here D throws.
        yield return Tap(Key.Escape);
        for (int i = 0; i < 6; i++) yield return Tap(Key.S);
        yield return Tap(Key.Space);
        yield return Tap(Key.D);
        yield return settled;
        Expect(controls.Path(Act.Throw, 0) == "<Keyboard>/d", "Throw to be on D, it is on " + controls.Path(Act.Throw, 0));
        yield return Shot("pressed-throw-on-d");
        yield return Tap(Key.Escape);
        Expect(settings == null && dialogs.Count == 0, "Esc to close Settings again");
        // Enter asks how long the mission is to be. Left and right change that from anywhere in the dialog, the loadout
        // keeps what was chosen, and a second Enter begins: the cursor is on Start.
        var asked = loadouts[cur];
        int lengthBefore = asked.length;
        yield return Tap(Key.Enter);
        Expect(mission != null && Top == mission && !playing, "Enter to ask for the length of the mission before it begins");
        int offered = LengthOption(asked);
        yield return Tap(Key.D);
        int longer = LengthOption(asked);
        Expect(longer != offered, "D to change the length of the mission");
        yield return Shot("pressed-mission-length");
        yield return Tap(Key.Escape);
        Expect(mission == null && dialogs.Count == 0 && !playing, "Esc to go back to the menu without a mission");
        yield return Tap(Key.Enter);
        Expect(mission != null && LengthOption(asked) == longer, "the loadout to keep the length chosen for it");
        yield return Tap(Key.A);
        Expect(LengthOption(asked) == offered, "A to put the length back");
        yield return Tap(Key.Enter);
        Expect(playing && mission == null && goal == CallIns(offered, asked), $"a second Enter to begin a mission of the length shown: it has {goal} call-ins");
        asked.length = lengthBefore; // the player's own choice, or none
        Save();
        InputSystem.QueueStateEvent(keys, new KeyboardState(Key.LeftCtrl));
        yield return null;
        yield return null;
        Expect(open, "holding Ctrl to open the call-in menu");
        yield return Tap(Key.D, Key.LeftCtrl);
        Expect(presses == 0, "a D that throws not to be a direction any more");
        if (queue.Count == 0) // practice did not start: the rest cannot be done, and the run must still end
        {
            Application.Quit();
            yield break;
        }
        foreach (char c in queue[0].code) yield return Tap(new[] { Key.W, Key.S, Key.A, Key.RightArrow }["UDLR".IndexOf(c)], Key.LeftCtrl);
        Expect(armed && errors == 0, "the code on W, A and S, and on the right arrow in place of the D that throws, to arm the stratagem");
        InputSystem.QueueStateEvent(keys, new KeyboardState());
        yield return Shot("pressed-armed");
        yield return Tap(Key.D);
        Expect(done == 1, "D to throw");
        yield return Shot("pressed-thrown");
        controls.Reset(0);
        promptState = -1;
        RefreshPlayHints();
        // the game's music, where it is imported and not switched off: by now it is loaded
        bool hasMusic = Music.Found(soundDir) == Music.Wanted && music.Volume > 0;
        if (hasMusic) Expect(music.Playing == "loadout", "the music of practice to play: it is " + (music.Playing ?? "none"));

        // the input type Press: one press of Ctrl opens the menu, it stays open while the code goes in, and the next
        // stratagem needs it opened again
        controls.SetMenuType(0, Controls.Press);
        promptState = -1;
        RefreshPlayHints();
        yield return Tap(Key.LeftCtrl);
        Expect(open, "a press of Ctrl to open the call-in menu with the input type Press");
        yield return Shot("pressed-menu-stays-open");
        foreach (char c in queue[0].code) yield return Tap(new[] { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow }["UDLR".IndexOf(c)]);
        Expect(armed, "the code to go in on the arrow keys with the menu left open");
        yield return Click();
        Expect(done == 2 && !open, "the call-in menu to be closed again for the next stratagem");
        yield return Tap(Key.LeftCtrl);
        yield return Tap(Key.LeftCtrl);
        Expect(!open, "a second press of Ctrl to close the call-in menu");
        controls.SetMenuType(0, Controls.Hold);
        promptState = -1;
        RefreshPlayHints();

        // A controller. B does not end the mission: all it does is close a call-in menu of the input type Press.
        var virtualPad = InputSystem.AddDevice<Gamepad>();
        yield return null;
        yield return Push(virtualPad, GamepadButton.East);
        Expect(playing && scheme == 1, "B on a controller to leave the mission alone and bring up the controller's hints");
        controls.SetMenuType(1, Controls.Press);
        yield return Push(virtualPad, GamepadButton.LeftShoulder);
        Expect(open, "a press of LB to open the call-in menu with the input type Press");
        yield return Push(virtualPad, GamepadButton.East);
        Expect(playing && !open, "B to close the call-in menu and nothing else");
        controls.SetMenuType(1, Controls.Hold);
        promptState = -1;
        RefreshPlayHints();

        // the left stick enters the code: one push is one arrow, also when it is not pushed straight
        System.Collections.IEnumerator Stick(Vector2 to) // with LB held
        {
            InputSystem.QueueStateEvent(virtualPad, new GamepadState(GamepadButton.LeftShoulder) { leftStick = to });
            yield return null;
            yield return null;
        }
        yield return Stick(Vector2.zero);
        Expect(open, "holding LB to open the call-in menu");
        int pressesBefore = presses;
        string code = queue[0].code;
        foreach (char c in code)
        {
            yield return Stick(new[] { new Vector2(.25f, 1), new Vector2(-.2f, -1), new Vector2(-1, .3f), new Vector2(1, -.25f) }["UDLR".IndexOf(c)]);
            yield return Stick(Vector2.zero);
        }
        Expect(armed && presses == pressesBefore + code.Length, $"the code on the left stick to arm the stratagem in {code.Length} pushes: it took {presses - pressesBefore}");
        yield return Shot("pressed-controller-armed");
        InputSystem.QueueStateEvent(virtualPad, new GamepadState { rightTrigger = 1 });
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(virtualPad, new GamepadState());
        yield return null;
        yield return null;
        Expect(done == 3, "RT to throw");
        // and so does the D-pad, the game's default
        foreach (char c in queue[0].code)
        {
            InputSystem.QueueStateEvent(virtualPad, new GamepadState(GamepadButton.LeftShoulder, new[] { GamepadButton.DpadUp, GamepadButton.DpadDown, GamepadButton.DpadLeft, GamepadButton.DpadRight }["UDLR".IndexOf(c)]));
            yield return null;
            yield return null;
            yield return Stick(Vector2.zero);
        }
        Expect(armed && errors == 0, "the code on the D-pad to arm the stratagem");
        InputSystem.QueueStateEvent(virtualPad, new GamepadState());
        yield return null;
        yield return null;

        // Menu leaves practice
        yield return Push(virtualPad, GamepadButton.Start);
        Expect(!playing, "Menu on a controller to leave practice");
        yield return null;
        if (hasMusic) Expect(music.Playing == "menu", "the music of the menu to play: it is " + (music.Playing ?? "none"));

        // a PlayStation controller has what is on Start on its touchpad as well: it begins practice and leaves it
        var psPad = InputSystem.AddDevice<DualShockGamepad>();
        yield return null;
        System.Collections.IEnumerator Touchpad()
        {
            foreach (float pressed in new[] { 1f, 0f })
            {
                using (StateEvent.From(psPad, out var state))
                {
                    psPad.touchpadButton.WriteValueIntoEvent(pressed, state);
                    InputSystem.QueueEvent(state);
                }
                yield return null;
                yield return null;
            }
        }
        yield return Touchpad();
        Expect(mission != null && !playing && scheme == 2, "the touchpad of a PlayStation controller to ask for the length of the mission");
        yield return Shot("pressed-playstation-mission");
        yield return Touchpad();
        Expect(playing && mission == null, "the touchpad again to begin the mission, wherever the cursor is");
        yield return Shot("pressed-playstation-practice");
        yield return Touchpad();
        Expect(!playing, "the touchpad to leave practice");
        InputSystem.RemoveDevice(psPad);
        yield return null;

        // the left stick moves the cursor of the menu, like the D-pad
        int cursorAt = strats.IndexOf(cursor);
        InputSystem.QueueStateEvent(virtualPad, new GamepadState { leftStick = new Vector2(1, 0) });
        yield return null;
        yield return null;
        Expect(strats.IndexOf(cursor) == cursorAt + 1, "the left stick pushed right to move the cursor to the next stratagem");
        InputSystem.QueueStateEvent(virtualPad, new GamepadState { leftStick = new Vector2(-.9f, .3f) });
        yield return null;
        yield return null;
        Expect(strats.IndexOf(cursor) == cursorAt, "the left stick pushed left to move the cursor back");
        InputSystem.QueueStateEvent(virtualPad, new GamepadState());
        yield return null;
        yield return null;
        Expect(strats.IndexOf(cursor) == cursorAt, "the left stick let go to leave the cursor where it is");
        yield return Push(virtualPad, GamepadButton.Select);
        Expect(settings != null, "View to open Settings");
        yield return Push(virtualPad, GamepadButton.RightShoulder);
        Expect(settingsTab == TabDisplay, "RB to go to the next tab of Settings");
        yield return Shot("pressed-controller-next-tab");
        yield return Push(virtualPad, GamepadButton.LeftShoulder);
        Expect(settingsTab == TabControls, "LB to go back to the tab before");
        yield return Push(virtualPad, GamepadButton.South);
        Expect(controls.Listening, "A on a control to wait for its new button");
        yield return Push(virtualPad, GamepadButton.North);
        yield return settled;
        Expect(controls.Path(Act.Up, 1) == "<Gamepad>/buttonNorth", "Up to be on Y, it is on " + controls.Path(Act.Up, 1));
        yield return Shot("pressed-controller-up-on-y");
        yield return Push(virtualPad, GamepadButton.East);
        Expect(settings == null, "B to close Settings");

        controls.Reset(0);
        controls.Reset(1);
        controls.SetMenuType(0, types[0]);
        controls.SetMenuType(1, types[1]);
        PlayerPrefs.SetString("binds", binds);
        PlayerPrefs.SetInt("tray", savedTray);
        PlayerPrefs.SetInt("trayShortcut", savedShortcut);
        PlayerPrefs.Save();
        trayShortcut = savedShortcut == 1;
        wasFull &= savedTray != 1 || !Tray.Supported; // an app that stays in the tray is a window
        SetFullScreen(wasFull);
        for (int i = 0; i < 120 && FullScreen != wasFull; i++) yield return null;
        tray = Tray.Supported && savedTray == 1;
        Debug.Log("Shots: done");
        Application.Quit();
    }
}
