using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.UIElements;

// Whole app: loadout menu + practice screen, built in code with UI Toolkit.
// Spawns itself at startup, so the scene needs nothing in it.
// The dialogs over the two screens (messages, import progress, Settings) are in Trainer.Dialogs.cs.
public partial class Trainer : MonoBehaviour
{
    class Strat
    {
        public string cat, name, code;
        public Texture2D icon;
        public VisualElement tile;
    }

    class Row // one line of the call-in menu
    {
        public Strat s;
        public VisualElement el;
        public List<Arrow> arrows = new List<Arrow>();
    }

    class Loadout
    {
        public string name;
        public List<string> set; // stratagem names in the order they appear in the call-in menu
    }

    class Arrow : VisualElement
    {
        public Color color;

        public Arrow(char dir, int size, int margin)
        {
            style.width = style.height = size;
            style.marginLeft = style.marginRight = margin;
            style.rotate = new Rotate(Angle.Degrees("URDL".IndexOf(dir) * 90));
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext m) // block arrow pointing up, rotated by style
        {
            float w = contentRect.width, h = contentRect.height;
            var p = m.painter2D;
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(new Vector2(w * .5f, 0));
            p.LineTo(new Vector2(w, h * .5f));
            p.LineTo(new Vector2(w * .7f, h * .5f));
            p.LineTo(new Vector2(w * .7f, h));
            p.LineTo(new Vector2(w * .3f, h));
            p.LineTo(new Vector2(w * .3f, h * .5f));
            p.LineTo(new Vector2(0, h * .5f));
            p.ClosePath();
            p.Fill();
        }
    }

    static readonly Color Bg = new Color(.07f, .08f, .09f), Dim = new Color(.38f, .4f, .43f),
        Accent = new Color(1f, .85f, .2f), Bad = new Color(.95f, .25f, .2f);

    // the menus are moved through with these whatever practice is bound to
    static readonly Key[] Wasd = { Key.W, Key.S, Key.A, Key.D },
        Arrows = { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow };

    // menu grid: the column of category names, the space between categories, the space a tile takes on top of its size
    // (Icon gives it a margin of 4 on every side)
    const int CategoryWidth = 158, CategoryGap = 10, TileGap = 8;

    readonly List<Strat> strats = new List<Strat>();
    readonly List<Loadout> loadouts = new List<Loadout>();
    readonly List<Strat> queue = new List<Strat>();
    readonly List<Row> rows = new List<Row>();
    readonly List<(float t0, float dur, System.Action<float> step, object tag)> tweens = new List<(float, float, System.Action<float>, object)>();
    readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    string soundDir;
    Task<string> importTask, findTask; // findTask: the search for the game in the Steam libraries, started at launch
    volatile float importProgress; // 0..1, set by the import off the main thread
    volatile string importStage;

    VisualElement menu, play, loadoutRow, orderRow, grid, queueRow, arrowRow, curIcon, flash, menuHints, settingsHint, playHints, promptRow;
    Label cursorLabel, nameLabel, timerLabel, streakLabel, statsLabel;
    AudioSource audioSrc;
    AudioSource[] hum; // the armed ball's two looping layers
    Haptics haptics;
    Controls controls;
    Gamepad pad; // the pad used last, null while the keyboard is: haptics go there
    int humId; // goes up whenever the hum starts or stops, so a fade still running leaves the next hum alone
    Strat cursor;
    int cur; // active loadout
    readonly List<Label> categoryLabels = new List<Label>(); // of the menu grid, in the order of the categories, see FitGrid
    int scheme, promptState = -1; // scheme: 0 keyboard, 1 Xbox pad, 2 PlayStation pad (whichever was used last)
    string psSelect = "Share";
    bool playing, open, armed;
    bool keepOpen; // self test: the call-in menu stays on screen without the player holding its button
    char heldDir;
    float nextRepeat, shownAt, errorUntil, total, best;
    int done, presses, errors, streak;
    string typed = ""; // arrows entered since the call-in menu was opened

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("Trainer");
        go.SetActive(false);
        var ps = ScriptableObject.CreateInstance<PanelSettings>();
        ps.themeStyleSheet = Resources.Load<ThemeStyleSheet>("Theme");
        ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        ps.referenceResolution = new Vector2Int(1920, 1080);
        ps.match = .5f;
        go.AddComponent<UIDocument>().panelSettings = ps;
        go.AddComponent<AudioSource>();
        go.AddComponent<Trainer>();
        go.SetActive(true);
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern System.UIntPtr SetTimer(System.IntPtr window, System.UIntPtr id, uint ms, System.IntPtr callback);
#endif

    void Start()
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        // Windows calls a window hung once its thread has not looked at its messages for 5 s, and then blinks a stand-in for
        // it in the taskbar. This Unity (6000.3.7f1) only looks while something is waiting there, and nothing is while the
        // player uses just the pad. A timer puts a message there every second: it means nothing, but it keeps Unity looking.
        SetTimer(System.IntPtr.Zero, System.UIntPtr.Zero, 1000, System.IntPtr.Zero);
#endif
        audioSrc = GetComponent<AudioSource>();
        hum = new[] { gameObject.AddComponent<AudioSource>(), gameObject.AddComponent<AudioSource>() };
        foreach (var h in hum) h.loop = true;
        soundDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Sounds");
        haptics = new Haptics(soundDir);
        controls = new Controls();
        FileDrop.Start();
        findTask = Task.Run(FindGame);
        foreach (var line in Resources.Load<TextAsset>("stratagems").text.Split('\n'))
        {
            var f = line.Trim().Split('|');
            if (f.Length < 3 || f.Length > 4 || line.StartsWith("#")) continue;
            // the icon is named after the stratagem, unless the line names the icon it shares with another one
            var slug = f.Length == 4 ? f[3] : Regex.Replace(f[1].ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            var icon = Resources.Load<Texture2D>("Icons/" + slug);
            if (icon != null) strats.Add(new Strat { cat = f[0], name = f[1], code = f[2], icon = icon }); // without an icon it is left out (D-010)
        }
        cursor = strats[0];
        if (Gamepad.current != null) scheme = SchemeOf(pad = Gamepad.current);

        foreach (var line in PlayerPrefs.GetString("loadouts", "").Split('\n'))
        {
            var f = line.Split('\t');
            if (f.Length == 2) // a name that is not in the list any more is dropped
                loadouts.Add(new Loadout { name = f[0], set = f[1].Split('|').Where(n => strats.Any(s => s.name == n)).Distinct().ToList() });
        }
        if (loadouts.Count == 0)
            loadouts.Add(new Loadout { name = "ALL", set = strats.Select(s => s.name).ToList() });
        cur = Mathf.Clamp(PlayerPrefs.GetInt("cur", 0), 0, loadouts.Count - 1);

        var root = GetComponent<UIDocument>().rootVisualElement;
        root.style.backgroundColor = Bg;
        root.style.paddingLeft = root.style.paddingRight = 40;
        root.style.paddingTop = root.style.paddingBottom = 24;

        // --- menu: every part keeps the height it needs, except the grid of stratagems, which gets what is left over
        menu = new VisualElement { style = { flexGrow = 1 } };
        var head = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, flexShrink = 0 } };
        head.Add(Text("STRATAGYM", 40, Accent));
        head.Add(loadoutRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, justifyContent = Justify.Center, alignItems = Align.Center, flexGrow = 1, flexBasis = 0, marginLeft = 24, marginRight = 24 } });
        head.Add(settingsHint = new VisualElement { style = { flexShrink = 0 } });
        settingsHint.RegisterCallback<ClickEvent>(_ => { if (dialogs.Count == 0) OpenSettings(); });
        menu.Add(head);
        // The loadout in call-in menu order. The height it keeps while it is empty is on a box around the row: with it
        // on the wrapping row itself, a loadout that fills several lines made the row that high for every line.
        var orderBox = new VisualElement { style = { minHeight = 58, marginTop = 6, flexShrink = 0 } };
        orderBox.Add(orderRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, justifyContent = Justify.Center } });
        menu.Add(orderBox);
        // the grid's children have no layout of their own: FitGrid gives every category name and tile its place
        grid = new VisualElement { style = { flexGrow = 1, flexBasis = 0 } };
        foreach (var group in strats.GroupBy(s => s.cat))
        {
            var header = Text(group.Key.ToUpperInvariant(), 20, Dim);
            header.style.position = Position.Absolute;
            header.style.width = CategoryWidth - 8; // a label has a margin of 4 on its sides: the names start in line with the title
            header.style.marginTop = header.style.marginBottom = 0;
            header.style.unityTextAlign = TextAnchor.MiddleLeft;
            categoryLabels.Add(header);
            grid.Add(header);
            foreach (var s in group)
            {
                var strat = s;
                s.tile = Icon(s, 84);
                s.tile.style.position = Position.Absolute;
                s.tile.RegisterCallback<ClickEvent>(_ => { if (dialogs.Count > 0) return; cursor = strat; Toggle(strat); RefreshMenu(); });
                grid.Add(s.tile);
            }
        }
        grid.RegisterCallback<GeometryChangedEvent>(_ => FitGrid());
        menu.Add(grid);
        menu.Add(cursorLabel = Text("", 24, Accent));
        menu.Add(menuHints = HintRow());
        var note = Text("Unofficial fan-made tool, not affiliated with Arrowhead Game Studios or Sony Interactive Entertainment.", 15, Dim);
        note.style.marginTop = 6;
        menu.Add(note);
        cursorLabel.style.flexShrink = menuHints.style.flexShrink = note.style.flexShrink = 0;
        root.Add(menu);

        // --- practice
        play = new VisualElement { style = { flexGrow = 1, alignItems = Align.Center, justifyContent = Justify.Center } };
        play.Add(streakLabel = Text("", 34, Accent));
        play.Add(queueRow = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.FlexEnd, marginTop = 10 } });
        play.Add(nameLabel = Text("", 40, Color.white));

        play.Add(promptRow = HintRow());
        promptRow.style.height = 56;
        // the call-in menu: every stratagem of the loadout with its code, in columns
        play.Add(arrowRow = new VisualElement { style = { flexDirection = FlexDirection.Column, flexWrap = Wrap.Wrap, alignContent = Align.Center, height = 490, alignSelf = Align.Stretch } });
        play.Add(timerLabel = Text("", 36, Color.white));
        play.Add(statsLabel = Text("", 24, Dim));
        play.Add(playHints = HintRow());
        playHints.style.opacity = .6f;
        playHints.style.marginTop = 10;
        root.Add(play);

        root.Add(dialogLayer = new VisualElement { style = { position = Position.Absolute, alignItems = Align.Center, justifyContent = Justify.Center, backgroundColor = new Color(0, 0, 0, .72f), display = DisplayStyle.None } });
        dialogLayer.style.left = dialogLayer.style.right = dialogLayer.style.top = dialogLayer.style.bottom = 0;

        flash = new VisualElement { pickingMode = PickingMode.Ignore };
        flash.style.position = Position.Absolute;
        flash.style.left = flash.style.right = flash.style.top = flash.style.bottom = 0;
        root.Add(flash);

        SetPlaying(false);

        // checks of a build, see CLAUDE.md: `-import` runs the game sound import, `-selftest` jumps into practice, arms one
        // stratagem and throws it a moment later, `-shots <folder>` saves a picture of every screen and dialog
        var args = System.Environment.GetCommandLineArgs();
        int shots = System.Array.IndexOf(args, "-shots");
        if (shots >= 0 && shots + 1 < args.Length) StartCoroutine(Shots(args[shots + 1]));
        else if (!args.Contains("-selftest") && !args.Contains("-import")) AskAboutSounds();
        if (args.Contains("-import")) StartImport(); // same as the button in Settings
        if (args.Contains("-selftest"))
        {
            keepOpen = true;
            SetPlaying(true);
            // a moment in, when the window is up and a plugged-in pad has its haptics: the check can be heard and felt
            root.schedule.Execute(() =>
            {
                armed = true;
                Play("complete", 4, 990);
                Hum(true);
                root.schedule.Execute(Throw).StartingIn(1500);
            }).StartingIn(1000);
        }
    }

    void Update()
    {
        // show hints for whatever the player touched last
        int s = scheme;
        if (pad != null && !pad.added) pad = null; // unplugged
        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) { s = 0; pad = null; }
        foreach (var g in Gamepad.all)
            if (g.wasUpdatedThisFrame && g.allControls.Any(c => c is ButtonControl b && b.wasPressedThisFrame))
                s = SchemeOf(pad = g);
        haptics.Update(pad);
        if (s != scheme)
        {
            scheme = s;
            promptState = -1;
            controls.CancelRebind(); // it was waiting for the other kind of device
            if (playing) RefreshPlayHints();
            else RefreshMenu();
            if (dialogs.Count > 0) Top.refresh?.Invoke();
        }

        if (importTask != null && importTask.IsCompleted) FinishImport();
        if (FileDrop.Dropped.Count > 0)
        {
            string dropped = FileDrop.Dropped[0];
            FileDrop.Dropped.Clear();
            if (!playing && importTask == null) GameDropped(dropped);
        }

        if (dialogs.Count > 0) UpdateDialogs(); // a dialog keeps the screen under it from getting any input
        else if (playing) UpdatePlay();
        else UpdateMenu();

        for (int i = tweens.Count - 1; i >= 0; i--)
        {
            var (t0, dur, step, _) = tweens[i];
            float t = Mathf.Clamp01((Time.unscaledTime - t0) / dur);
            step(t);
            if (t >= 1) tweens.RemoveAt(i);
        }
    }

    void OnDestroy()
    {
        haptics?.Dispose();
        controls?.Dispose();
        FileDrop.Stop();
    }

    void OnApplicationFocus(bool focus)
    {
        if (!focus) haptics?.Stop(); // the hum would go on in the player's hands while they are in another window
    }

    // ---------------------------------------------------------------- menu

    bool On(Strat s) => loadouts[cur].set.Contains(s.name);

    // the active loadout in its own order
    List<Strat> Pool() => loadouts[cur].set.Select(n => strats.FirstOrDefault(s => s.name == n)).Where(s => s != null).ToList();

    void Toggle(Strat s, bool quiet = false)
    {
        var set = loadouts[cur].set;
        if (!set.Remove(s.name)) set.Add(s.name);
        if (!quiet) Play("select", 3, 660);
        PunchTile(s, .7f);
        Save();
    }

    void Save()
    {
        PlayerPrefs.SetString("loadouts", string.Join("\n", loadouts.Select(l => l.name + "\t" + string.Join("|", l.set))));
        PlayerPrefs.SetInt("cur", cur);
        PlayerPrefs.Save();
    }

    void SwitchLoadout(int index)
    {
        cur = Mathf.Clamp(index, 0, loadouts.Count - 1);
        Play("tab", 3, 520);
        Save();
        // The tiles of the loadout pop in, all at the same moment: one after the other took over a second for a large
        // loadout. What the switch before this one left running on the tiles ends here.
        tweens.RemoveAll(t => t.tag == grid);
        foreach (var s in strats)
        {
            Scale(s.tile, s == cursor ? 1.1f : 1);
            if (On(s)) PunchTile(s, 1.35f);
        }
    }

    void NewLoadout()
    {
        int n = 1;
        while (loadouts.Any(l => l.name == "LOADOUT " + n)) n++;
        loadouts.Add(new Loadout { name = "LOADOUT " + n, set = new List<string>() });
        SwitchLoadout(loadouts.Count - 1);
    }

    void DeleteLoadout()
    {
        if (loadouts.Count < 2) return; // one always stays
        var loadout = loadouts[cur];
        Message("DELETE LOADOUT", $"Delete {loadout.name} with its {loadout.set.Count} stratagems?",
            ("Delete", () =>
            {
                loadouts.Remove(loadout);
                SwitchLoadout(cur);
                Flash(Bad);
            }),
            ("Cancel", null));
    }

    // The grid never scrolls: its tiles get the largest size at which every category still fits into the space the grid
    // has, and every tile and category name is put in its place here, the rows in the middle of that space.
    // Rows that wrap by themselves (flex-wrap) do not work for this: with the interface scaled to the window Unity snaps
    // margins to whole pixels, a row then holds fewer tiles than was worked out, and the grid grows over its neighbours.
    void FitGrid()
    {
        float width = grid.contentRect.width - CategoryWidth, height = grid.contentRect.height;
        if (float.IsNaN(width) || width <= 0 || height <= 0) return; // not laid out, e.g. hidden during practice
        var groups = strats.GroupBy(s => s.cat).Select(g => g.ToList()).ToList();
        int size = 96, perRow;
        float total;
        while (true)
        {
            perRow = Mathf.Max(1, (int)(width / (size + TileGap)));
            total = groups.Sum(g => (g.Count + perRow - 1) / perRow) * (size + TileGap) + (groups.Count - 1) * CategoryGap;
            if (total <= height || size <= 24) break; // a window too small even for the smallest tiles: the rest hangs out below
            size -= 2;
        }

        float pitch = size + TileGap, y = Mathf.Max(0, (height - total) / 2);
        for (int g = 0; g < groups.Count; g++)
        {
            int rows = (groups[g].Count + perRow - 1) / perRow;
            categoryLabels[g].style.top = y;
            categoryLabels[g].style.height = rows * pitch;
            for (int i = 0; i < groups[g].Count; i++)
            {
                var tile = groups[g][i].tile;
                tile.style.left = CategoryWidth + i % perRow * pitch;
                tile.style.top = y + i / perRow * pitch;
                tile.style.width = tile.style.height = size;
            }
            y += rows * pitch + CategoryGap;
        }
    }

    // Whether every tile lies inside the grid's part of the menu: the check of `-shots` at different window sizes.
    bool GridFits()
    {
        var box = grid.worldBound;
        return strats.All(s =>
        {
            var tile = s.tile.parent.LocalToWorld(s.tile.layout); // without the tile's own scale: the cursor's is drawn larger
            return tile.xMin >= box.xMin - .5f && tile.xMax <= box.xMax + .5f && tile.yMin >= box.yMin - .5f && tile.yMax <= box.yMax + .5f;
        });
    }

    void UpdateMenu()
    {
        char d = Nav();
        var old = cursor;
        int i = strats.IndexOf(cursor);
        if (d == 'L' || d == 'R') cursor = strats[Mathf.Clamp(i + (d == 'R' ? 1 : -1), 0, strats.Count - 1)];
        else if (d != 0)
        {
            // nearest row above/below, then nearest column in it
            var c = cursor.tile.worldBound.center;
            int sign = d == 'D' ? 1 : -1;
            cursor = strats.Where(s => (s.tile.worldBound.center.y - c.y) * sign > 1)
                .OrderBy(s => Mathf.Abs(s.tile.worldBound.center.y - c.y) * 10000 + Mathf.Abs(s.tile.worldBound.center.x - c.x))
                .FirstOrDefault() ?? cursor;
        }
        bool changed = cursor != old;
        if (changed) PunchTile(cursor, 1.3f);

        if (controls.Pressed(Act.Prev)) { SwitchLoadout(cur - 1); changed = true; }
        if (controls.Pressed(Act.Next)) { SwitchLoadout(cur + 1); changed = true; }
        if (controls.Pressed(Act.New)) { NewLoadout(); changed = true; }
        if (controls.Pressed(Act.Delete)) DeleteLoadout();
        if (controls.Pressed(Act.Toggle)) { Toggle(cursor); changed = true; }
        int shift = controls.Pressed(Act.Earlier) ? -1 : controls.Pressed(Act.Later) ? 1 : 0;
        if (shift != 0) // move the stratagem under the cursor earlier/later in the loadout
        {
            var order = loadouts[cur].set;
            int at = order.IndexOf(cursor.name), to = at + shift;
            if (at >= 0 && to >= 0 && to < order.Count)
            {
                (order[at], order[to]) = (order[to], order[at]);
                Play("select", 3, 660);
                Save();
                changed = true;
            }
            else { Flash(Bad, .1f); Play("error", 3, 180); }
        }
        if (controls.Pressed(Act.Category))
        {
            var group = strats.Where(s => s.cat == cursor.cat).ToList();
            bool on = !group.All(On);
            foreach (var s in group.Where(s => On(s) != on)) Toggle(s, true);
            Play("select", 3, 660); // one sound for the whole category, not one per stratagem
            changed = true;
        }
        if (changed) RefreshMenu();

        // blinking cursor
        Border(cursor.tile, Color.Lerp(Color.white, Accent, .5f + .5f * Mathf.Sin(Time.unscaledTime * 10)));

        if (dialogs.Count > 0) return; // the delete question came up
        if (controls.Pressed(Act.Settings)) OpenSettings();
        else if (controls.Pressed(Act.Begin)) Begin();
    }

    void Begin()
    {
        if (strats.Any(On)) { SetPlaying(true); Play("select", 3, 520); }
        else { Flash(Bad); Play("error", 3, 180); }
    }

    void RefreshMenu()
    {
        foreach (var s in strats)
        {
            s.tile.style.opacity = On(s) ? 1 : .25f;
            Border(s.tile, On(s) ? Accent : Color.clear);
            Scale(s.tile, s == cursor ? 1.1f : 1);
        }

        // the loadout in call-in menu order; the cursor's stratagem is outlined
        orderRow.Clear();
        var pool = Pool();
        foreach (var s in pool)
        {
            var e = Icon(s, pool.Count <= 30 ? 44 : 20);
            Border(e, s == cursor ? Color.white : Color.clear);
            if (s == cursor) Punch(e, 1.3f);
            orderRow.Add(e);
        }

        // the loadouts as tabs, between the buttons that step through them, then what can be done with a loadout
        loadoutRow.Clear();
        loadoutRow.Add(OnClick(Glyph(Act.Prev), () => SwitchLoadout(cur - 1)));
        for (int i = 0; i < loadouts.Count; i++)
        {
            int index = i;
            var tab = Text($"{loadouts[i].name}  ·  {loadouts[i].set.Count}", 24, i == cur ? Bg : Dim);
            tab.style.backgroundColor = i == cur ? Accent : new Color(1, 1, 1, .06f);
            tab.style.paddingLeft = tab.style.paddingRight = 16;
            tab.style.paddingTop = tab.style.paddingBottom = 6;
            tab.style.marginLeft = tab.style.marginRight = tab.style.marginTop = tab.style.marginBottom = 4;
            loadoutRow.Add(OnClick(tab, () => SwitchLoadout(index)));
        }
        loadoutRow.Add(OnClick(Glyph(Act.Next), () => SwitchLoadout(cur + 1)));
        loadoutRow.Add(OnClick(Hint("New", Act.New), NewLoadout));
        if (loadouts.Count > 1) loadoutRow.Add(OnClick(Hint("Delete", Act.Delete), DeleteLoadout));

        cursorLabel.text = cursor.name;
        Fill(settingsHint, Hint("Settings", Act.Settings));
        Fill(menuHints, Hint("Move", MoveGlyph()), Hint("Toggle", Act.Toggle), Hint("Category", Act.Category),
            Hint("Order", Act.Earlier, Act.Later), OnClick(Hint("Begin", Act.Begin), Begin));
    }

    // for the mouse: the menu's own buttons do nothing while a dialog is up
    VisualElement OnClick(VisualElement e, System.Action act)
    {
        e.RegisterCallback<ClickEvent>(_ =>
        {
            if (dialogs.Count > 0) return;
            act();
            if (!playing) RefreshMenu();
        });
        return e;
    }

    // ------------------------------------------------------------ practice

    void SetPlaying(bool on)
    {
        playing = on;
        audioSrc.Stop();
        Hum(false);
        haptics.Stop();
        menu.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
        play.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        var shown = on ? play : menu;
        Tween(.25f, t => { shown.style.opacity = t; shown.style.translate = new Translate(0, 30 * (1 - t) * (1 - t)); });
        if (!on) { RefreshMenu(); return; }
        queue.Clear();
        done = presses = errors = streak = 0;
        total = 0;
        best = float.MaxValue;
        streakLabel.text = " ";
        promptState = -1; // the controls may have been rebound since the prompt was last drawn
        RefreshPlayHints();
        BuildList();
        ShowNext();
        RefreshStats();
    }

    void BuildList()
    {
        arrowRow.Clear();
        rows.Clear();
        var pool = Pool();
        bool compact = pool.Count > 45; // big loadouts: smaller rows, no names, so everything still fits
        float k = pool.Count <= 12 ? 1.5f : 1; // game-sized loadouts get bigger rows
        foreach (var s in pool)
        {
            var row = new Row { s = s };
            row.el = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, height = compact ? 30 : 54 * k, width = compact ? 220 : 330 * k } };
            row.el.Add(Icon(s, compact ? 22 : (int)(40 * k)));
            var col = new VisualElement { style = { marginLeft = 6 } };
            if (!compact)
            {
                var name = Text(s.name, (int)(15 * k), Color.white);
                name.style.unityTextAlign = TextAnchor.MiddleLeft;
                name.style.whiteSpace = WhiteSpace.NoWrap;
                col.Add(name);
            }
            var code = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            foreach (char c in s.code)
            {
                var a = new Arrow(c, compact ? 16 : (int)(22 * k), 1);
                row.arrows.Add(a);
                code.Add(a);
            }
            col.Add(code);
            row.el.Add(col);
            arrowRow.Add(row.el);
            rows.Add(row);
        }
    }

    void ShowNext()
    {
        var pool = Pool();
        while (queue.Count < 6) // shuffle bag: every selected stratagem comes up before any repeats
            queue.AddRange(pool.OrderBy(_ => Random.value));
        typed = "";
        open = armed = false; // the call-in menu has to be opened again for every stratagem
        shownAt = Time.unscaledTime;
        nameLabel.text = queue[0].name;

        queueRow.Clear();
        for (int i = 0; i < 6; i++)
        {
            var e = Icon(queue[i], i == 0 ? 140 : 60);
            e.style.opacity = i == 0 ? 1 : .45f;
            queueRow.Add(e);
            if (i == 0) Border(curIcon = e, Accent);
        }
        Punch(curIcon, .5f, 1, .25f);
        Tween(.25f, t =>
        {
            queueRow.style.translate = new Translate(90 * (1 - t) * (1 - t), 0);
            nameLabel.style.opacity = t;
        });
        RefreshList();
    }

    void UpdatePlay()
    {
        if (controls.Pressed(Act.Back)) { SetPlaying(false); Play("back", 3, 520); return; }

        float now = Time.unscaledTime;
        timerLabel.text = (now - shownAt).ToString("0.00");
        promptRow.style.opacity = .55f + .45f * Mathf.Sin(now * 12);

        if (armed) // code entered, the menu closes and the stratagem is in hand: throw it
        {
            SetPrompt(2);
            arrowRow.style.visibility = Visibility.Hidden;
            Scale(curIcon, 1 + .06f * Mathf.Sin(now * 14));
            if (controls.Pressed(Act.Throw)) Throw();
            return;
        }

        bool wasOpen = open;
        if (keepOpen) open = true;
        else if (!controls.Held(Act.Menu)) open = false;
        else if (controls.Pressed(Act.Menu)) open = true; // needs a fresh press, holding over from the last one does not count
        if (wasOpen && !open) Play("close", 3, 0);
        if (open && !wasOpen)
        {
            Play("open", 3, 520);
            for (int i = 0; i < rows.Count; i++) // the list slides in
            {
                var el = rows[i].el;
                Tween(.15f, t => el.style.translate = new Translate(-40 * (1 - t) * (1 - t), 0), i * .006f);
            }
        }
        arrowRow.style.visibility = open ? Visibility.Visible : Visibility.Hidden;
        SetPrompt(open ? 0 : 1);
        if (!open)
        {
            if (typed != "") { typed = ""; RefreshList(); } // letting go cancels the code, like in the game
            return;
        }

        char d = '\0'; // only what the player bound to the four directions counts here
        for (int i = 0; i < 4 && d == 0; i++)
            if (controls.Pressed(Act.Up + i)) d = "UDLR"[i];
        if (d == 0) return;
        presses++;
        string next = typed + d;
        var live = rows.Where(r => r.s.code.StartsWith(next)).ToList(); // every stratagem still matching lights up
        var called = live.FirstOrDefault(r => r.s.code == next);
        if (live.Count > 0 && (called == null || called.s.code == queue[0].code))
        {
            typed = next;
            // the game has one sound per step of the code; the last arrow gets the top one, a stinger and the armed ball's hum
            Play("input" + (called != null ? 8 : Mathf.Min(typed.Length, 8)), 660);
            foreach (var r in live) Punch(r.arrows[typed.Length - 1], 1.7f);
            if (called != null)
            {
                armed = true;
                Play("complete", 4, 990);
                Hum(true);
                Flash(Accent, .12f);
            }
        }
        else // nothing has this code, or it called in a different stratagem than the one asked for
        {
            errors++;
            streak = 0;
            typed = "";
            errorUntil = now + .25f;
            arrowRow.schedule.Execute(RefreshList).StartingIn(270);
            streakLabel.style.color = Bad;
            streakLabel.text = called != null ? "WRONG ONE:  " + called.s.name.ToUpperInvariant() : " ";
            Play("error", 3, 180);
            Flash(Bad);
            Tween(.3f, t => arrowRow.style.translate = new Translate(Mathf.Sin(t * 40) * 16 * (1 - t), 0));
        }
        RefreshList();
        RefreshStats();
    }
    void Throw()
    {
        float t = Time.unscaledTime - shownAt;
        done++;
        streak++;
        total += t;
        best = Mathf.Min(best, t);
        int fading = humId; // the ball flies off: its hum drops away with the distance instead of cutting out
        Tween(.6f, k =>
        {
            if (fading != humId) return;
            foreach (var h in hum) h.volume = (1 - k) * (1 - k);
            if (k >= 1) Hum(false);
        });
        Play("throw", 4, 330);
        haptics.Stop(); // the game has no haptic for the throw itself, it only ends the armed ball's
        Flash(Accent);

        // the thrown icon flies off while the next one slides in
        var ghost = Icon(queue[0], 140);
        var at = play.WorldToLocal(curIcon.worldBound.position);
        ghost.style.position = Position.Absolute;
        ghost.style.left = at.x - 4;
        ghost.style.top = at.y - 4;
        play.Add(ghost);
        Tween(.45f, k =>
        {
            ghost.style.translate = new Translate(260 * k, -520 * k * k);
            ghost.style.rotate = new Rotate(Angle.Degrees(200 * k));
            Scale(ghost, 1 - .7f * k);
            ghost.style.opacity = 1 - k;
            if (k >= 1) ghost.RemoveFromHierarchy();
        });

        streakLabel.style.color = Accent;
        streakLabel.text = streak > 1 ? $"STREAK  x{streak}" : " ";
        Punch(streakLabel, 1.6f, 1, .3f);
        Punch(timerLabel, 1.3f);
        queue.RemoveAt(0);
        ShowNext();
        RefreshStats();
    }

    void RefreshList()
    {
        bool error = Time.unscaledTime < errorUntil;
        foreach (var r in rows)
        {
            bool live = r.s.code.StartsWith(typed);
            r.el.style.opacity = live ? 1 : .22f;
            for (int i = 0; i < r.arrows.Count; i++)
            {
                r.arrows[i].color = error ? Bad : live && i < typed.Length ? Accent : new Color(.8f, .82f, .85f);
                r.arrows[i].MarkDirtyRepaint();
            }
        }
    }
    void RefreshStats()
    {
        statsLabel.text = done == 0
            ? " "
            : $"{done} thrown   ·   avg {total / done:0.00}s   ·   best {best:0.00}s   ·   " +
              $"accuracy {100 * (presses - errors) / Mathf.Max(1, presses)}%   ·   {errors} mistakes";
    }

    // ----------------------------------------------------------- animation

    // step(t) is called every frame with t going 0..1; a delayed tween sits at t=0 until it starts. The tag is for
    // tweens that have to be stopped together (the tiles of the menu grid, see SwitchLoadout).
    void Tween(float dur, System.Action<float> step, float delay = 0, object tag = null)
    {
        step(0);
        tweens.Add((Time.unscaledTime + delay, dur, step, tag));
    }

    void Punch(VisualElement e, float from, float to = 1, float dur = .18f, float delay = 0) =>
        Tween(dur, t => Scale(e, Mathf.Lerp(from, to, 1 - (1 - t) * (1 - t))), delay);

    // settles on whatever size the tile should have by then (the cursor may have moved on)
    void PunchTile(Strat s, float from) =>
        Tween(.18f, t => Scale(s.tile, Mathf.Lerp(from, s == cursor ? 1.1f : 1, 1 - (1 - t) * (1 - t))), 0, grid);

    void Flash(Color c, float strength = .22f) =>
        Tween(.35f, t => flash.style.backgroundColor = new Color(c.r, c.g, c.b, strength * (1 - t)));

    static void Scale(VisualElement e, float s) => e.style.scale = new Scale(new Vector2(s, s));

    // --------------------------------------------------------------- sound

    // WAV files in the Sounds folder next to the exe replace the beeps. "Import game sounds" fills that folder from the player's
    // own Helldivers 2 install with the sounds named in GameSounds; a file without a number covers all variants of its kind.
    const float Flight = 2.4f; // a thrown ball lands after about this long, and the game cuts the throw sound there

    // how loud the game mixes each kind of sound, in dB against the arrow sounds: the volume offsets on the sound,
    // on the folders above it and on its busses in the sound banks, added up
    static readonly Dictionary<string, float> Mix = new Dictionary<string, float>
    {
        { "complete", -7 }, { "armed", -9 }, { "throw", -3 }, { "open", -20 }, { "close", -20 },
        { "select", -27 }, { "tab", -23 }, { "back", -17 },
    };

    void Play(string kind, int variants, float beepHz) => Play(kind + Random.Range(1, variants + 1), beepHz);

    void Play(string name, float beepHz)
    {
        var clip = Clip(name, beepHz);
        if (clip != null) audioSrc.PlayOneShot(clip);
        haptics.Play(name.TrimEnd("0123456789".ToCharArray())); // the haptic of the same kind, if there is one
    }

    // beepHz 0: no stand-in beep, the sound is simply left out when the game's file is not there
    AudioClip Clip(string name, float beepHz)
    {
        if (clips.TryGetValue(name, out var clip)) return clip;
        string kind = name.TrimEnd("0123456789".ToCharArray());
        Mix.TryGetValue(kind, out float db);
        float gain = Mathf.Pow(10, db / 20), cut = kind == "throw" ? Flight : 0;
        clip = LoadWav(Path.Combine(soundDir, name + ".wav"), cut, gain);
        if (clip == null) clip = LoadWav(Path.Combine(soundDir, kind + ".wav"), cut, gain);
        if (clip == null && beepHz > 0)
        {
            const int rate = 44100, n = rate / 12;
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Sin(2 * Mathf.PI * beepHz * i / rate) * (1 - i / (float)n) * .3f;
            clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
        }
        return clips[name] = clip;
    }

    // the armed ball hums from the moment the code is complete until it is thrown
    void Hum(bool on)
    {
        humId++;
        for (int i = 0; i < hum.Length; i++)
        {
            hum[i].Stop();
            hum[i].clip = on ? Clip("armed" + (i + 1), 0) : null;
            hum[i].volume = 1;
            if (hum[i].clip != null) hum[i].Play();
        }
        if (on) haptics.Play("armed", true);
    }

    static AudioClip LoadWav(string path, float maxSeconds, float gain)
    {
        if (!File.Exists(path)) return null;
        var b = File.ReadAllBytes(path);
        int channels = 0, rate = 0, bits = 0, dataAt = -1, dataLen = 0;
        for (int p = 12; p + 8 <= b.Length;)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, p, 4);
            int size = System.BitConverter.ToInt32(b, p + 4);
            if (id == "fmt ")
            {
                channels = System.BitConverter.ToInt16(b, p + 10);
                rate = System.BitConverter.ToInt32(b, p + 12);
                bits = System.BitConverter.ToInt16(b, p + 22);
            }
            if (id == "data") { dataAt = p + 8; dataLen = Mathf.Min(size, b.Length - dataAt); break; }
            p += 8 + size + (size & 1);
        }
        if (dataAt < 0 || bits != 16 || channels < 1 || rate < 1) return null; // ponytail: 16-bit PCM only (what filediver writes); convert other files first

        int frames = dataLen / 2 / channels;
        bool cut = maxSeconds > 0 && frames > maxSeconds * rate;
        if (cut) frames = (int)(maxSeconds * rate);
        int fade = cut ? rate / 2 : 0;
        var samples = new float[frames * channels];
        for (int i = 0; i < samples.Length; i++)
        {
            float v = System.BitConverter.ToInt16(b, dataAt + i * 2) / 32768f * gain;
            int left = frames - i / channels;
            samples[i] = left < fade ? v * left / fade : v;
        }
        var clip = AudioClip.Create(Path.GetFileName(path), frames, channels, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    // ------------------------------------------------- game sound import

    // media ids inside the game's sound banks, under the game event that plays them
    static readonly Dictionary<string, Dictionary<string, uint>> GameSounds = new Dictionary<string, Dictionary<string, uint>>
    {
        { "foley_player", new Dictionary<string, uint> {
            // strat_stratagem_ball_input_correct: one per step of the code, steps past the 8th reuse the last
            { "input1", 288557781 }, { "input2", 823967616 }, { "input3", 994874312 }, { "input4", 1028354474 },
            { "input5", 936209903 }, { "input6", 989483627 }, { "input7", 915417228 }, { "input8", 965247493 },
            // strat_stratagem_ball_input_incorrect
            { "error1", 915401868 }, { "error2", 926662874 }, { "error3", 655537164 },
            // strat_stratagem_ball_input_complete: input8, one of the stingers and both looping layers, all at once
            { "complete1", 677035305 }, { "complete2", 840653805 }, { "complete3", 432876811 }, { "complete4", 208330694 },
            { "armed1", 316881483 }, { "armed2", 191643849 },
            // strat_stratagem_ball_throw
            { "throw1", 1037098568 }, { "throw2", 193834665 }, { "throw3", 669273335 }, { "throw4", 393835763 },
        } },
        { "ui_mission", new Dictionary<string, uint> {
            // hud_strat_menu_open, hud_strat_menu_close
            { "open1", 900482144 }, { "open2", 698394233 }, { "open3", 498150265 },
            { "close1", 1033620455 }, { "close2", 948171686 }, { "close3", 540871928 },
            // ui_generic_select, ui_generic_tab, ui_generic_back: for this app's own menu
            { "select1", 1060483749 }, { "select2", 1024076362 }, { "select3", 835765185 },
            { "tab1", 161172667 }, { "tab2", 757002905 }, { "tab3", 296085270 },
            { "back1", 831112192 }, { "back2", 1066191662 }, { "back3", 121837391 },
        } },
    };

    // The Helldivers 2 folder: the one the player gave in Settings while the game is still there, else the one found in
    // the Steam libraries. Null: not found, the player has to say where it is.
    string GameDir()
    {
        string given = PlayerPrefs.GetString("gameDir", "");
        return IsGame(given) ? given : findTask.Result;
    }

    static bool IsGame(string dir)
    {
        try { return !string.IsNullOrWhiteSpace(dir) && Directory.Exists(Path.Combine(dir, "data")) && File.Exists(Path.Combine(dir, "bin", "helldivers2.exe")); }
        catch (System.Exception) { return false; } // not a path at all
    }

    // What the player typed or dropped, as the game's folder: the folder itself or one it is in (its data or bin folder,
    // a file in there). Null if that is not Helldivers 2.
    static string AsGameDir(string path)
    {
        path = (path ?? "").Trim().Trim('"');
        try
        {
            for (int up = 0; up < 3 && !string.IsNullOrEmpty(path); up++, path = Path.GetDirectoryName(path))
                if (IsGame(path)) return path;
        }
        catch (System.Exception) { }
        return null;
    }

    // how many of the game's sounds are in the Sounds folder
    int SoundsFound() => GameSounds.Values.SelectMany(bank => bank.Keys).Count(name => File.Exists(Path.Combine(soundDir, name + ".wav")));

    // The app is blocked by a progress dialog while this runs; the result comes up as a message (FinishImport).
    void StartImport()
    {
        if (importTask != null) return;
        string game = GameDir();
        if (game == null) { OpenSettings(1); return; } // the Game sounds tab says that the game was not found and takes its folder
        string filediver = Path.Combine(Application.streamingAssetsPath, "filediver", "filediver.exe");
        string temp = Path.Combine(Application.temporaryCachePath, "filediver-out"), dest = soundDir;
        importProgress = 0;
        importStage = "Starting...";
        ShowProgress();
        importTask = Task.Run(() => Import(game, filediver, temp, dest, (done, stage) => { importProgress = done; importStage = stage; }));
    }

    void FinishImport()
    {
        string result = importTask.Result;
        importTask = null;
        clips.Clear(); // pick up the new files
        haptics.Reload();
        Debug.Log(result);
        Message("GAME SOUNDS", result, ("OK", null));
        Close(progress);
    }

    // Runs off the main thread: has filediver extract the sound banks from the player's own install and keeps the sounds we use.
    static string Import(string game, string filediver, string temp, string dest, System.Action<float, string> report)
    {
        try
        {
            if (!File.Exists(filediver)) return "filediver.exe is missing from the app folder.";

            string[] formats = { "wav", "wwise" }; // the sounds, then the banks as they are: the haptic presets are in there
            for (int pass = 0; pass < formats.Length; pass++)
            {
                float from = pass * .45f, span = .45f; // of the progress bar; the last tenth is the copying below
                string what = pass == 0 ? "Reading the game's sounds" : "Reading the game's haptic presets";
                report(from, what + "...");
                var start = new System.Diagnostics.ProcessStartInfo(filediver,
                    $"--gamedir \"{game}\" -o \"{temp}\" -i \"content/audio/{{{string.Join(",", GameSounds.Keys)}}}.wwise_bank\" --audio-format {formats[pass]}")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                using (var process = System.Diagnostics.Process.Start(start))
                {
                    // filediver says what it is doing on stderr: "[STATUS] Initializing: Processing Data...", then
                    // "[STATUS] File 1/2: content/audio/foley_player.wwise_bank" for every bank
                    string line;
                    while ((line = process.StandardError.ReadLine()) != null)
                    {
                        var file = Regex.Match(line, @"\[STATUS\] File (\d+)/(\d+)");
                        if (file.Success)
                        {
                            float n = int.Parse(file.Groups[1].Value), of = int.Parse(file.Groups[2].Value);
                            report(from + span * (.4f + .6f * (n - 1) / of), $"{what} ({n} of {of})...");
                        }
                        else if (line.Contains("Processing Data")) report(from + span * .15f, what + "...");
                    }
                    process.WaitForExit();
                }
            }
            report(.92f, "Saving the sounds...");

            Directory.CreateDirectory(dest);
            int found = 0, wanted = GameSounds.Sum(bank => bank.Value.Count);
            foreach (var bank in GameSounds)
                foreach (var sound in bank.Value)
                {
                    string file = Path.Combine(temp, "content", "audio", bank.Key + ".bnk.dir", sound.Value + ".wav");
                    if (!File.Exists(file)) continue;
                    File.Copy(file, Path.Combine(dest, sound.Key + ".wav"), true);
                    found++;
                }
            int effects = GameSounds.Keys.Sum(bank => Haptics.Import(Path.Combine(temp, "content", "audio", bank + ".bnk"), bank, dest));
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            report(1, "Done.");

            string felt = effects == Haptics.Wanted ? $"{effects} haptic effects" : $"{effects} of {Haptics.Wanted} haptic effects";
            if (found == wanted) return $"Imported {found} sounds and {felt} from the game.";
            return found == 0
                ? "Could not read the game's sounds (filediver may need an update for this game version)."
                : $"Imported {found} of {wanted} sounds and {felt}, the rest were not found (changed by a game update?).";
        }
        catch (System.Exception e) { return "Import failed: " + e.Message; }
    }

    static string FindGame()
    {
        var libraries = new List<string>();
        foreach (var name in new[] { "ProgramFiles(x86)", "ProgramFiles" })
        {
            string programFiles = System.Environment.GetEnvironmentVariable(name);
            if (programFiles == null) continue;
            string steam = Path.Combine(programFiles, "Steam");
            libraries.Add(steam);
            string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libraries.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
        }
        // ponytail: Steam itself installed outside Program Files is only found via these common folder names; read the registry if people report misses
        foreach (var drive in DriveInfo.GetDrives())
        {
            libraries.Add(Path.Combine(drive.Name, "SteamLibrary"));
            libraries.Add(Path.Combine(drive.Name, "Steam"));
        }
        return libraries.Select(l => Path.Combine(l, "steamapps", "common", "Helldivers 2")).FirstOrDefault(IsGame);
    }

    // --------------------------------------------------------------- hints

    // What a hint shows for a control. Keys: a short name where the key's own is long; any other key shows the name it
    // has on the player's keyboard layout. Pad buttons: the Xbox name, then the PlayStation one (a single lower-case
    // letter is drawn as that face button; null is Share or Create, depending on the pad).
    static readonly Dictionary<string, string> KeyNames = new Dictionary<string, string>
    {
        { "leftCtrl", "Ctrl" }, { "rightCtrl", "R Ctrl" }, { "leftShift", "Shift" }, { "rightShift", "R Shift" }, { "leftAlt", "Alt" }, { "rightAlt", "R Alt" },
        { "escape", "Esc" }, { "delete", "Del" }, { "backspace", "Bksp" }, { "capsLock", "Caps" }, { "enter", "Enter" }, { "space", "Space" }, { "tab", "Tab" },
        { "leftButton", "LMB" }, { "rightButton", "RMB" }, { "middleButton", "MMB" }, { "backButton", "Mouse 4" }, { "forwardButton", "Mouse 5" },
    };

    static readonly Dictionary<string, string[]> PadNames = new Dictionary<string, string[]>
    {
        { "buttonSouth", new[] { "A", "x" } }, { "buttonEast", new[] { "B", "o" } }, { "buttonWest", new[] { "X", "s" } }, { "buttonNorth", new[] { "Y", "t" } },
        { "leftShoulder", new[] { "LB", "L1" } }, { "rightShoulder", new[] { "RB", "R1" } },
        { "leftTrigger", new[] { "LT", "L2" } }, { "rightTrigger", new[] { "RT", "R2" } },
        { "leftTriggerButton", new[] { "LT", "L2" } }, { "rightTriggerButton", new[] { "RT", "R2" } },
        { "leftStickPress", new[] { "LS", "L3" } }, { "rightStickPress", new[] { "RS", "R3" } },
        { "select", new[] { "View", null } }, { "start", new[] { "Menu", "Options" } }, { "touchpadButton", new[] { "Touchpad", "Touchpad" } },
    };

    static readonly Color[] FaceColors = { new Color(.45f, .8f, .35f), new Color(.95f, .35f, .3f), new Color(.35f, .6f, 1f), new Color(1f, .8f, .2f) };

    // D-pad and PlayStation face buttons, drawn so no icon assets are needed.
    // kind: '+' the whole D-pad, 'U' 'D' 'L' 'R' the D-pad with that direction lit, 'x' 'o' 's' 't' a face button
    class Shape : VisualElement
    {
        readonly char kind;

        public Shape(char kind, int size)
        {
            this.kind = kind;
            style.width = style.height = size;
            style.marginLeft = style.marginRight = 3;
            style.flexShrink = 0;
            generateVisualContent += Draw;
        }

        void Draw(MeshGenerationContext m)
        {
            float w = contentRect.width, r = w * .5f, k = w * .24f;
            var c = new Vector2(r, r);
            var p = m.painter2D;
            int arm = "ULDR".IndexOf(kind);
            if (kind == '+' || arm >= 0)
            {
                float a = w / 3, b = 2 * a;
                p.fillColor = arm >= 0 ? new Color(1, 1, 1, .3f) : Color.white;
                p.BeginPath();
                p.MoveTo(new Vector2(a, 0)); p.LineTo(new Vector2(b, 0)); p.LineTo(new Vector2(b, a)); p.LineTo(new Vector2(w, a));
                p.LineTo(new Vector2(w, b)); p.LineTo(new Vector2(b, b)); p.LineTo(new Vector2(b, w)); p.LineTo(new Vector2(a, w));
                p.LineTo(new Vector2(a, b)); p.LineTo(new Vector2(0, b)); p.LineTo(new Vector2(0, a)); p.LineTo(new Vector2(a, a));
                p.ClosePath();
                p.Fill();
                if (arm < 0) return;
                var at = new[] { new Vector2(a, 0), new Vector2(0, a), new Vector2(a, b), new Vector2(b, a) }[arm]; // corner of the lit arm
                p.fillColor = Color.white;
                p.BeginPath();
                p.MoveTo(at); p.LineTo(at + new Vector2(a, 0)); p.LineTo(at + new Vector2(a, a)); p.LineTo(at + new Vector2(0, a));
                p.ClosePath();
                p.Fill();
                return;
            }
            p.lineWidth = Mathf.Max(2, w * .08f);
            p.strokeColor = new Color(1, 1, 1, .35f);
            p.BeginPath(); p.Arc(c, r - p.lineWidth, 0, 360); p.Stroke();
            p.strokeColor = kind == 'x' ? new Color(.55f, .7f, 1f) : kind == 'o' ? new Color(1f, .45f, .4f)
                : kind == 's' ? new Color(.95f, .55f, .8f) : new Color(.4f, .85f, .7f);
            p.BeginPath();
            if (kind == 'x')
            {
                p.MoveTo(c + new Vector2(-k, -k)); p.LineTo(c + new Vector2(k, k));
                p.MoveTo(c + new Vector2(k, -k)); p.LineTo(c + new Vector2(-k, k));
            }
            else if (kind == 'o') p.Arc(c, k * 1.15f, 0, 360);
            else if (kind == 's')
            {
                p.MoveTo(c + new Vector2(-k, -k)); p.LineTo(c + new Vector2(k, -k)); p.LineTo(c + new Vector2(k, k)); p.LineTo(c + new Vector2(-k, k));
                p.ClosePath();
            }
            else
            {
                p.MoveTo(c + new Vector2(0, -k * 1.2f)); p.LineTo(c + new Vector2(k * 1.2f, k * .9f)); p.LineTo(c + new Vector2(-k * 1.2f, k * .9f));
                p.ClosePath();
            }
            p.Stroke();
        }
    }

    int SchemeOf(Gamepad g)
    {
        if (!(g is DualShockGamepad)) return 1;
        psSelect = g.layout.Contains("DualSense") ? "Create" : "Share";
        return 2;
    }

    // what an action is bound to on whatever the player touched last, drawn as a key cap or a pad button
    VisualElement Glyph(Act a, int size = 32) => Glyph(controls.Path(a, scheme == 0 ? 0 : 1), size);

    VisualElement Glyph(string path, int size)
    {
        string control = path.Substring(path.IndexOf('/') + 1);
        if (path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>"))
        {
            if (control.EndsWith("Arrow")) return Cap("", size, Color.white, false, char.ToUpperInvariant(control[0]));
            return Cap(KeyName(path), size, Color.white);
        }

        int ps = scheme == 2 ? 1 : 0;
        if (control.StartsWith("dpad/")) return new Shape(char.ToUpperInvariant(control[5]), size);
        if (control.StartsWith("leftStick/") || control.StartsWith("rightStick/")) // a stick pushed one way
            return Cap(control[0] == 'l' ? "L" : "R", size, Color.white, false, char.ToUpperInvariant(control[control.IndexOf('/') + 1]));
        string name = PadNames.TryGetValue(control, out var names)
            ? names[ps] ?? psSelect
            : InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
        if (ps == 1 && name.Length == 1) return new Shape(name[0], size);
        bool face = name.Length == 1 && "ABXY".Contains(name); // Xbox A/B/X/Y: round, coloured letter
        return Cap(name, size, face ? FaceColors["ABXY".IndexOf(name)] : Color.white, face);
    }

    static string KeyName(string path)
    {
        if (KeyNames.TryGetValue(path.Substring(path.IndexOf('/') + 1), out string name)) return name;
        // from the device, so a key shows the letter it has on the player's layout (the Z key says Y on a QWERTZ keyboard)
        InputControl device = path.StartsWith("<Mouse>") ? (InputControl)Mouse.current : Keyboard.current;
        name = InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice, device);
        return name.Length == 1 ? name.ToUpperInvariant() : name;
    }

    // a key cap: a name, an arrow, or both
    static VisualElement Cap(string name, int size, Color color, bool round = false, char arrow = '\0')
    {
        var cap = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, justifyContent = Justify.Center, height = size, minWidth = size, flexShrink = 0 } };
        cap.style.marginLeft = cap.style.marginRight = 3;
        cap.style.paddingLeft = cap.style.paddingRight = round || name == "" ? 0 : size * .25f;
        cap.style.backgroundColor = new Color(1, 1, 1, .1f);
        cap.style.borderLeftWidth = cap.style.borderRightWidth = cap.style.borderTopWidth = cap.style.borderBottomWidth = 2;
        Border(cap, round ? color : new Color(1, 1, 1, .35f));
        cap.style.borderTopLeftRadius = cap.style.borderTopRightRadius = cap.style.borderBottomLeftRadius = cap.style.borderBottomRightRadius = round ? size * .5f : size * .2f;
        if (name != "")
        {
            var label = Text(name, (int)(size * .56f), color);
            label.style.marginLeft = label.style.marginRight = label.style.marginTop = label.style.marginBottom = 0;
            label.style.paddingLeft = label.style.paddingRight = label.style.paddingTop = label.style.paddingBottom = 0;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            cap.Add(label);
        }
        if (arrow != 0) cap.Add(new Arrow(arrow, (int)(size * .5f), 1) { color = color });
        return cap;
    }

    // moving around the menu and the dialogs, which is fixed (see Nav): the letters of the W, A, S and D keys, or the D-pad
    VisualElement MoveGlyph() => scheme != 0
        ? new Shape('+', 32)
        : Cap(string.Concat(new[] { "w", "a", "s", "d" }.Select(key => KeyName("<Keyboard>/" + key))), 32, Color.white);

    // the four directions of practice: one cap when they are four letter keys or the whole D-pad, else each on its own
    VisualElement[] DirGlyphs()
    {
        int set = scheme == 0 ? 0 : 1;
        var paths = new[] { Act.Up, Act.Left, Act.Down, Act.Right }.Select(a => controls.Path(a, set)).ToList();
        if (set == 1 && string.Join(" ", paths) == "<Gamepad>/dpad/up <Gamepad>/dpad/left <Gamepad>/dpad/down <Gamepad>/dpad/right")
            return new VisualElement[] { new Shape('+', 32) };
        if (set == 0 && paths.All(p => p.StartsWith("<Keyboard>") && KeyName(p).Length == 1))
            return new[] { Cap(string.Concat(paths.Select(KeyName)), 32, Color.white) };
        return paths.Select(p => Glyph(p, 32)).ToArray();
    }

    static VisualElement HintRow() =>
        new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, justifyContent = Justify.Center, alignItems = Align.Center, marginTop = 8, flexShrink = 0 } };

    // a hint: what to press, then what it does
    VisualElement Hint(string text, params Act[] acts) => Hint(text, acts.Select(a => Glyph(a)).ToArray());

    static VisualElement Hint(string text, params VisualElement[] glyphs)
    {
        var item = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginLeft = 14, marginRight = 14, marginTop = 3, marginBottom = 3, flexShrink = 0 } };
        foreach (var glyph in glyphs) item.Add(glyph);
        var caption = Text(text, 20, Color.white);
        caption.style.marginLeft = 6;
        caption.style.whiteSpace = WhiteSpace.NoWrap;
        item.Add(caption);
        return item;
    }

    static void Fill(VisualElement row, params VisualElement[] items)
    {
        row.Clear();
        foreach (var item in items) row.Add(item);
    }

    void RefreshPlayHints() =>
        Fill(playHints, Hint("Hold", Act.Menu), Hint("Input", DirGlyphs()), Hint("Throw", Act.Throw), Hint("Back", Act.Back));

    void SetPrompt(int state) // 0 nothing, 1 open the menu, 2 throw
    {
        if (state == promptState) return;
        promptState = state;
        promptRow.Clear();
        if (state == 0) return;
        promptRow.Add(Text(state == 1 ? "PRESS AND HOLD" : "THROW!", 32, Accent));
        var glyph = Glyph(state == 1 ? Act.Menu : Act.Throw, 46);
        glyph.style.marginLeft = 14;
        promptRow.Add(glyph);
    }

    // --------------------------------------------------------------- input

    // Practice and the menu's own buttons go through Controls. What follows is only for moving around the menu and the
    // dialogs, which takes WASD, the arrow keys and the D-pad whatever the player bound for practice.

    static bool DirState(int i, bool held) // 0 U, 1 D, 2 L, 3 R; any keyboard or gamepad
    {
        var k = Keyboard.current;
        if (k != null && (Is(k[Wasd[i]], held) || Is(k[Arrows[i]], held))) return true;
        foreach (var g in Gamepad.all)
            if (Is(i == 0 ? g.dpad.up : i == 1 ? g.dpad.down : i == 2 ? g.dpad.left : g.dpad.right, held))
                return true;
        return false;
    }

    static bool Is(ButtonControl b, bool held) => held ? b.isPressed : b.wasPressedThisFrame;

    static char Dir()
    {
        for (int i = 0; i < 4; i++)
            if (DirState(i, false)) return "UDLR"[i];
        return '\0';
    }

    // a direction pressed now, or held long enough to repeat
    char Nav()
    {
        char d = Dir();
        if (d != 0) { heldDir = d; nextRepeat = Time.unscaledTime + .35f; }
        else if (heldDir != 0 && DirState("UDLR".IndexOf(heldDir), true))
        {
            if (Time.unscaledTime >= nextRepeat) { d = heldDir; nextRepeat = Time.unscaledTime + .07f; }
        }
        else heldDir = '\0';
        return d;
    }

    // ------------------------------------------------------------- helpers

    static Label Text(string text, int size, Color color) =>
        new Label(text) { style = { fontSize = size, color = color, unityTextAlign = TextAnchor.MiddleCenter, whiteSpace = WhiteSpace.Normal } };

    static VisualElement Icon(Strat s, int size)
    {
        var e = new VisualElement { style = { width = size, height = size, flexShrink = 0, backgroundColor = Color.black, backgroundImage = new StyleBackground(s.icon) } };
        e.style.marginLeft = e.style.marginRight = e.style.marginTop = e.style.marginBottom = 4;
        e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = 3;
        return e;
    }

    static void Border(VisualElement e, Color c) =>
        e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = c;
}
