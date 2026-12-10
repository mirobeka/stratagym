using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UIElements;

// The dialogs that come up over the two screens: a message with buttons, the progress of the game sound import, and
// Settings. While one is open the screen under it gets no input; when several are open the newest is the one shown.
// A dialog works with the keyboard, a controller and the mouse: the cursor stands on one of its items and moves the
// same way as in the menu (Trainer.Nav), Space, Enter or A chooses the item, Esc or B closes the dialog.
public partial class Trainer
{
    class Dialog
    {
        public VisualElement panel, body;
        public readonly List<(VisualElement el, System.Action act)> items = new List<(VisualElement, System.Action)>(); // what the cursor can stand on
        public int at;
        public System.Action cancel; // Esc or B; null: the dialog cannot be closed by the player
        public System.Action<int> side; // left and right, where they do something else than move the cursor
        public System.Action refresh; // draws the content again: the player took another device, or a dialog over this one closed
        public System.Action update; // every frame while this is the dialog shown
    }

    const string SoundsOffer =
        "Stratagym beeps by default. With Helldivers 2 installed on this PC it can play the game's own stratagem sounds " +
        "and controller haptics instead. They are read from your copy of the game and stay on this computer.\n\n" +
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

    static readonly string[] SettingsTabs = { "CONTROLS", "GAME SOUNDS", "ABOUT" };

    readonly List<Dialog> dialogs = new List<Dialog>();
    VisualElement dialogLayer;
    float dialogInputAt; // dialogs take no input before this time
    Dialog progress, settings;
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

        bool enter = keys != null && (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame);
        if ((enter || controls.Pressed(Act.Toggle)) && d.items.Count > 0) Choose(d);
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

    // First start: the game's sounds need the game, so the player is asked once, and not when the sounds are already there.
    void AskAboutSounds()
    {
        if (PlayerPrefs.GetInt("soundsAsked", 0) == 1 || SoundsFound() > 0) return;
        System.Action asked = () => { PlayerPrefs.SetInt("soundsAsked", 1); PlayerPrefs.Save(); };
        Message("GAME SOUNDS", SoundsOffer, ("Import now", () => { asked(); StartImport(); }), ("Later", asked));
    }

    // ----------------------------------------------------------- settings

    void OpenSettings(int tab = 0)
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
        settings.side = step => OpenSettings((settingsTab + step + SettingsTabs.Length) % SettingsTabs.Length);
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

        var tabs = new VisualElement { style = { flexDirection = FlexDirection.Row, marginBottom = 18 } };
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
        d.body.Add(tabs);

        // All three tabs are laid out, side by side, and only the chosen one is shown and takes input. That makes the
        // dialog as high as its highest tab needs, so it keeps its size and its place when the player goes from tab to tab.
        var pages = new VisualElement { style = { flexDirection = FlexDirection.Row } };
        d.body.Add(pages);
        VisualElement Page(int tab, Dialog owner)
        {
            var page = new VisualElement { style = { width = Length.Percent(100), flexShrink = 0 } };
            if (tab == 0) ControlsTab(owner, page);
            else if (tab == 1) SoundsTab(owner, page);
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
        else Fill(hints, Hint("Tab", MoveGlyph()), close);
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
            row.Add(rebinding != act ? Glyph(act, 34)
                : Para(set == 0 ? "Press a key or a mouse button...   Esc cancels" : $"Press a button...   {(scheme == 2 ? "Options" : "Menu")} cancels", 20, Accent));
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
        }
        var reset = Button(d, "Reset to defaults", () => { controls.Reset(set); BuildSettings(); });
        reset.style.alignSelf = Align.FlexStart;
        reset.style.marginTop = 16;
        page.Add(reset);
        var note = Para("These are the controls of practice, the same ones the game has in its own settings. " +
            "Menus and dialogs always take WASD, the arrow keys and the D-pad.", 18, Dim);
        note.style.marginTop = 16;
        page.Add(note);
    }

    // Where the game is, and the import of its sounds.
    void SoundsTab(Dialog d, VisualElement page)
    {
        int sounds = SoundsFound();
        page.Add(Para("Stratagym can play the stratagem sounds and controller haptics of Helldivers 2. They are read from your own " +
            "installed copy of the game and stay on this computer. Nothing from the game comes with Stratagym.", 20, Color.white));
        var state = Para(sounds == 0
            ? "Not imported: Stratagym beeps and a controller gives plain pulses."
            : $"Imported: {sounds} of {GameSounds.Sum(bank => bank.Value.Count)} sounds and {Haptics.Found(soundDir)} of {Haptics.Wanted} haptic effects.", 20, sounds == 0 ? Dim : Accent);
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
        OpenSettings(1);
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
    // screen and dialog to the folder, the menu at several window sizes, then goes through Settings, rebinding and one
    // call-in with key and button presses fed to the Input System as if they came from the devices. What does not react
    // or is not laid out as it should is logged as an error starting with "Shots:". The player's own controls are put
    // back at the end; nothing else that is saved is touched.
    System.Collections.IEnumerator Shots(string dir)
    {
        Application.runInBackground = true; // the window does not need the focus...
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus; // ...and neither do the presses
        Directory.CreateDirectory(dir);
        int count = 0;
        System.Collections.IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(.6f); // until the animations have settled
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{++count:00}-{name}.png"));
            yield return new WaitForSecondsRealtime(.2f);
        }
        void Expect(bool ok, string what) { if (!ok) Debug.LogError("Shots: expected " + what); }

        // --- pictures
        string[] devices = { "keyboard", "xbox", "playstation" };
        for (scheme = 0; scheme < 3; scheme++)
        {
            RefreshMenu();
            yield return Shot("menu-" + devices[scheme]);
        }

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
        OpenSettings(1);
        yield return SettingsShot("sounds");
        typedPath = @"D:\Games\Somewhere else";
        BuildSettings();
        yield return SettingsShot("sounds-wrong-folder");
        typedPath = null;
        OpenSettings(2);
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
        Message("GAME SOUNDS", "Imported 36 sounds and 8 haptic effects from the game.", ("OK", null));
        yield return Shot("import-result");
        Close(Top);
        Message("DELETE LOADOUT", "Delete LOADOUT 2 with its 6 stratagems?", ("Delete", null), ("Cancel", null));
        yield return Shot("delete-loadout");
        Close(Top);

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
        var settled = new WaitForSecondsRealtime(.5f); // a new control is taken a moment after the press, and the dialog then waits a moment more
        string binds = PlayerPrefs.GetString("binds", "");
        controls.Reset(0);
        controls.Reset(1);

        // Settings with the keyboard: Throw goes to F, then Up takes F and Throw gets Up's W in exchange
        yield return Tap(Key.Escape);
        Expect(settings != null, "Esc to open Settings");
        for (int i = 0; i < 5; i++) yield return Tap(Key.S);
        yield return Tap(Key.Space);
        Expect(controls.Listening, "Space on a control to wait for its new key");
        yield return Shot("pressed-waiting-for-a-key");
        yield return Tap(Key.F);
        yield return settled;
        Expect(controls.Path(Act.Throw, 0) == "<Keyboard>/f", "Throw to be on F, it is on " + controls.Path(Act.Throw, 0));
        for (int i = 0; i < 5; i++) yield return Tap(Key.UpArrow);
        yield return Tap(Key.Enter);
        yield return Tap(Key.F);
        yield return settled;
        Expect(controls.Path(Act.Up, 0) == "<Keyboard>/f" && controls.Path(Act.Throw, 0) == "<Keyboard>/w", "Up and Throw to have swapped keys");
        yield return Tap(Key.Space);
        yield return Tap(Key.Escape);
        yield return settled;
        Expect(!controls.Listening && settings != null && controls.Path(Act.Up, 0) == "<Keyboard>/f", "Esc to cancel waiting for a key and nothing else");
        yield return Shot("pressed-keys-swapped");
        for (int i = 0; i < 6; i++) yield return Tap(Key.DownArrow);
        yield return Tap(Key.Space);
        Expect(controls.Path(Act.Up, 0) == "<Keyboard>/w" && controls.Path(Act.Throw, 0) == "<Mouse>/leftButton", "Reset to defaults to put the keys back");
        yield return Tap(Key.D);
        yield return Tap(Key.D);
        Expect(settingsTab == 2, "D twice to go to the About tab");
        yield return Tap(Key.Escape);
        Expect(settings == null && dialogs.Count == 0, "Esc to close Settings");

        // practice with the keyboard and mouse: the arrow keys are not bound, so only W, A, S and D enter the code
        yield return Tap(Key.Enter);
        Expect(playing, "Enter to begin practice");
        InputSystem.QueueStateEvent(keys, new KeyboardState(Key.LeftCtrl));
        yield return null;
        yield return null;
        Expect(open, "holding Ctrl to open the call-in menu");
        yield return Tap(Key.UpArrow, Key.LeftCtrl);
        Expect(presses == 0, "an arrow key to do nothing in practice");
        if (queue.Count == 0) // practice did not start: the rest cannot be done, and the run must still end
        {
            Application.Quit();
            yield break;
        }
        foreach (char c in queue[0].code) yield return Tap(new[] { Key.W, Key.S, Key.A, Key.D }["UDLR".IndexOf(c)], Key.LeftCtrl);
        Expect(armed && errors == 0, "the code on W, A, S and D to arm the stratagem");
        InputSystem.QueueStateEvent(keys, new KeyboardState());
        yield return Shot("pressed-armed");
        InputSystem.QueueStateEvent(Mouse.current, new MouseState().WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
        yield return null;
        yield return null;
        InputSystem.QueueStateEvent(Mouse.current, new MouseState());
        yield return null;
        Expect(done == 1, "the left mouse button to throw");
        yield return Shot("pressed-thrown");

        // a controller: B leaves practice and the hints change over; Up goes to Y in Settings
        var virtualPad = InputSystem.AddDevice<Gamepad>();
        yield return null;
        yield return Push(virtualPad, GamepadButton.East);
        Expect(!playing && scheme == 1, "B on a controller to leave practice and bring up the controller's hints");
        yield return Push(virtualPad, GamepadButton.Select);
        Expect(settings != null, "View to open Settings");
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
        PlayerPrefs.SetString("binds", binds);
        PlayerPrefs.Save();
        Debug.Log("Shots: done");
        Application.Quit();
    }
}
