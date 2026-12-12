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
        public bool everything;  // the app's own loadout (D-018): every stratagem is in it and stays in it, only the order is the player's
        public int length;       // what the player chose as the length of a mission with it, see MissionLengths; 0: nothing yet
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

    // The most stratagems a call-in menu holds in the game, mission stratagems included. A loadout up to this size is
    // practised like in the game, with every stratagem in the menu all the time. A larger one is there to go through
    // everything: a stratagem leaves the menu once it is thrown and comes back when all have had their turn (D-013).
    const int GameSized = 12;

    // Practice is a mission with an end (D-017), and the player says how long it is when it begins (D-022): one of these
    // numbers of call-ins, or one turn through the whole loadout. The choice is kept with the loadout. Until there is
    // one, a mission is MissionSize call-ins, or one turn through a loadout that holds more than that.
    const int MissionSize = 20, WholeLoadout = -1;
    static readonly int[] MissionLengths = { 10, 20, 30, 50, 100, WholeLoadout };

    readonly List<Strat> strats = new List<Strat>();
    readonly List<Loadout> loadouts = new List<Loadout>();
    readonly List<Strat> queue = new List<Strat>();
    readonly List<Strat> left = new List<Strat>(); // of this turn through the loadout: the stratagems not thrown yet
    readonly List<(Strat s, float t)> times = new List<(Strat, float)>(); // of this mission: every call-in and how long it took
    readonly List<Row> rows = new List<Row>();
    readonly List<(float t0, float dur, System.Action<float> step, object tag)> tweens = new List<(float, float, System.Action<float>, object)>();
    readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(); // the game's sounds, by name; null: not imported
    readonly Dictionary<string, List<AudioClip>> own = new Dictionary<string, List<AudioClip>>(); // the app's own sounds, by kind
    readonly Dictionary<string, int> lastOwn = new Dictionary<string, int>(); // which of them a kind played last
    readonly Dictionary<float, AudioClip> beeps = new Dictionary<float, AudioClip>();
    string soundDir;
    Task<string> importTask, findTask; // findTask: the search for the game in the Steam libraries, started at launch
    volatile float importProgress; // 0..1, set by the import off the main thread
    volatile string importStage;

    VisualElement menu, play, loadoutRow, orderRow, grid, queueRow, arrowRow, curIcon, flash, menuHints, settingsHint, playHints, promptRow, liberatedBar;
    Label cursorLabel, nameLabel, timerLabel, streakLabel, statsLabel, liberatedLabel, missionLabel;
    AudioSource audioSrc;
    AudioSource[] hum; // the armed ball's two looping layers
    AudioSource[] voices; // for the app's own sounds, taken in turn: each of them plays at a pitch of its own
    int voice;
    // A check of a build (`-ownsounds`): the game's sounds and music are left out even where they are imported, so the
    // app sounds as it does on a PC without the game.
    bool ownOnly;
    Haptics haptics;
    Music music;
    bool musicOn; // the player's setting of the music: it plays at the game's own level or not at all
    Controls controls;
    Gamepad pad; // the pad used last, null while the keyboard is: haptics go there
    int humId; // goes up whenever the hum starts or stops, so a fade still running leaves the next hum alone
    bool wasFullScreen;
    float windowAskedAt; // when the app was last sent back from full screen to a window, see UpdateFullScreen
    // The app stays in the tray (D-025). tray: the player's setting, which full screen follows. checkRun: a check of
    // a build, which has no icon there whatever the setting says: it must not meet the player's own copy of the app.
    // inTray: the window is hidden. leaving: the player chose Quit, so closing the window is not hiding it.
    bool tray, trayShortcut, checkRun, inTray, leaving;
    float quietUntil; // no input before this time: the keys of the shortcut are still down when the window comes up
    static bool startHidden; // started by Windows (Tray.HiddenArg): straight to the tray, see HideAfterStart
    int windowWidth, windowHeight; // the window while the app is not in full screen, to come back to: its size...
    bool windowMaximized;          // ...and whether it is maximized
    Strat cursor;
    int cur; // active loadout
    readonly List<Label> categoryLabels = new List<Label>(); // of the menu grid, in the order of the categories, see FitGrid
    int scheme, promptState = -1; // scheme: 0 keyboard, 1 Xbox pad, 2 PlayStation pad (whichever was used last)
    bool dualSense = true; // of a PlayStation controller: a DualSense, or one from before it, whose buttons are drawn differently
    bool playing, open, armed;
    bool keepOpen; // self test: the call-in menu stays on screen without the player holding its button
    char heldDir; // the direction that is being held in a menu, see Nav
    float nextRepeat, shownAt, errorUntil, total, best;
    int done, presses, errors, streak, bestStreak;
    int goal; // the call-ins of this mission
    string typed = ""; // arrows entered since the call-in menu was opened

    // the checks of a build, see CLAUDE.md
    static bool CheckRun(string[] args) => args.Contains("-selftest") || args.Contains("-shots") || args.Contains("-import") || args.Contains("-ownsounds");

    // The first of the app's code that Unity runs: its window exists by then and is not shown yet. There is one
    // Stratagym: started again while it is in the tray, the app asks the copy there to show itself and ends. Started
    // by Windows, its window is never shown: it goes straight to the tray (Tray.StartHidden).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Early()
    {
        var args = System.Environment.GetCommandLineArgs();
        if (!Tray.Supported || CheckRun(args) || PlayerPrefs.GetInt("tray", 1) != 1) return;
        bool quietly = args.Contains(Tray.HiddenArg);
        if (Tray.ShowOther(quietly))
        {
            System.Diagnostics.Process.GetCurrentProcess().Kill(); // nothing was started yet that would have to be ended
            return;
        }
        if (!quietly) return;
        // An app that was left in full screen, by a version without the tray, starts in front of the player this
        // once and becomes a window there (UpdateFullScreen): Unity cannot take a hidden window out of full screen.
        // The mode is Unity's own setting: 0 and 1 are its two kinds of full screen.
        if (PlayerPrefs.GetInt("Screenmanager Fullscreen mode", 3) <= 1) return;
        startHidden = true;
        Application.runInBackground = true; // a hidden window has no focus, and the app has to get through its start without it
        Tray.StartHidden();
    }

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
        voices = Enumerable.Range(0, 8).Select(_ => gameObject.AddComponent<AudioSource>()).ToArray();
        var args = System.Environment.GetCommandLineArgs();
        ownOnly = args.Contains("-ownsounds");
        LoadOwnSounds();
        soundDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Sounds");
        haptics = new Haptics(soundDir);
        musicOn = PlayerPrefs.GetInt("musicOn", 1) == 1;
        music = new Music(gameObject, soundDir) { Volume = MusicLevel };
        wasFullScreen = FullScreen;
        controls = new Controls();
        FileDrop.Start();
        checkRun = CheckRun(args);
        tray = Tray.Supported && PlayerPrefs.GetInt("tray", 1) == 1;
        trayShortcut = PlayerPrefs.GetInt("trayShortcut", 1) == 1;
        Application.wantsToQuit += WantsToQuit;
        if (tray && !checkRun)
        {
            Tray.Start(trayShortcut);
            Tray.MendStart();
        }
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
            if (f.Length != 2 && f.Length != 3) continue; // name, stratagems and, once the player chose one, the length of a mission
            int length = f.Length == 3 && int.TryParse(f[2], out int chosen) && MissionLengths.Contains(chosen) ? chosen : 0;
            // a name that is not in the list any more is dropped
            loadouts.Add(new Loadout { name = f[0], set = f[1].Split('|').Where(n => strats.Any(s => s.name == n)).Distinct().ToList(), length = length });
        }
        // ALL is the app's own loadout: always there, always first, always every stratagem. What is saved of it is the
        // order; a stratagem the app has learnt since then goes to its end.
        var active = loadouts.Count > 0 ? loadouts[Mathf.Clamp(PlayerPrefs.GetInt("cur", 0), 0, loadouts.Count - 1)] : null;
        var all = loadouts.FirstOrDefault(l => l.name == "ALL") ?? new Loadout { name = "ALL", set = new List<string>() };
        loadouts.RemoveAll(l => l.name == "ALL");
        all.set.AddRange(strats.Select(s => s.name).Where(n => !all.set.Contains(n)).ToList());
        all.everything = true;
        loadouts.Insert(0, all);
        cur = Mathf.Max(0, loadouts.IndexOf(active));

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
                s.tile.RegisterCallback<ClickEvent>(_ => { if (dialogs.Count > 0) return; cursor = strat; if (!loadouts[cur].everything) Toggle(strat); RefreshMenu(); });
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
        // How far the mission is, in the game's words for a planet: a bar along the top edge with the figures under its
        // ends. It lies over the screen instead of taking a row of it: the call-in menu needs the height.
        var liberated = new VisualElement { pickingMode = PickingMode.Ignore, style = { position = Position.Absolute, left = 0, right = 0, top = 0 } };
        var track = new VisualElement { style = { height = 8, backgroundColor = new Color(1, 1, 1, .12f) } };
        track.Add(liberatedBar = new VisualElement { style = { height = Length.Percent(100), width = 0, backgroundColor = Accent } });
        liberated.Add(track);
        var figures = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, marginTop = 4 } };
        figures.Add(liberatedLabel = Text("", 24, Accent));
        figures.Add(missionLabel = Text("", 24, Dim));
        liberated.Add(figures);
        play.Add(liberated);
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

        if (startHidden) StartCoroutine(HideAfterStart());
    }

    // A hidden start goes to the tray once the menu is drawn, not before: what a window shows in the moment it comes
    // up is the last picture drawn in it, and that would be Unity's splash screen. Until then nothing of the app
    // runs (Update), so the music is not even read. Asked for meanwhile, the window stays.
    System.Collections.IEnumerator HideAfterStart()
    {
        while (!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
        for (int i = 0; i < 3; i++) yield return null;
        startHidden = false;
        if (Tray.Held) ToTray(false);
        if (!inTray) Tray.Unhide(); // the player asked for the window, or there is no icon to come back by
        Application.runInBackground = false; // from here on the app stands still while it is not looked at
    }

    void Update()
    {
        if (startHidden) return;
        if (Tray.TakeHideRequest()) ToTray(false);
        if (inTray)
        {
            if (Tray.Hidden) return; // the app is only its icon: nothing reacts, a controller is the game's now
            FromTray();
        }
        controls.Update();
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

        UpdateFullScreen();
        music.Update();
        if (importTask != null && importTask.IsCompleted) FinishImport();
        if (FileDrop.Dropped.Count > 0)
        {
            string dropped = FileDrop.Dropped[0];
            FileDrop.Dropped.Clear();
            if (!playing && importTask == null) GameDropped(dropped);
        }

        // Ctrl and Alt held together are the shortcut of the tray on its way in: its arrows are not for the app, which
        // would move its cursor with them, or count them as a code gone wrong
        var keyboard = Keyboard.current;
        bool shortcutHeld = Tray.Running && trayShortcut && keyboard != null && keyboard.ctrlKey.isPressed && keyboard.altKey.isPressed;
        if (shortcutHeld || Time.unscaledTime < quietUntil) { } // quietUntil: just back from the tray
        else if (dialogs.Count > 0) UpdateDialogs(); // a dialog keeps the screen under it from getting any input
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
        Application.wantsToQuit -= WantsToQuit;
        Tray.Stop();
    }

    void OnApplicationFocus(bool focus)
    {
        if (!focus) haptics?.Stop(); // the hum would go on in the player's hands while they are in another window
    }

    // --------------------------------------------------------- full screen

    // Full screen is a window without a border over the whole display, at the display's own resolution. Unity keeps
    // the mode from one start to the next by itself, and switches it by itself on Alt+Enter: so the mode is read from
    // Unity every frame instead of being kept here, and only the window to come back to is ours: its size, or that it
    // was maximized (a mode of its own for Unity, and not full screen for us) (D-015).
    // The display is asked for its size as mainWindowDisplayInfo: Screen.currentResolution is the size of the window
    // while that is maximized, and full screen made from it would be the window's picture stretched over the display.
    static bool FullScreen => Screen.fullScreenMode == FullScreenMode.FullScreenWindow || Screen.fullScreenMode == FullScreenMode.ExclusiveFullScreen;

    void SetFullScreen(bool on)
    {
        if (on == FullScreen) return;
        if (on && tray) return; // in the tray's keeping the app is a window (D-025)
        if (on)
        {
            var display = Screen.mainWindowDisplayInfo; // the display the window is on
            Screen.SetResolution(display.width, display.height, FullScreenMode.FullScreenWindow);
        }
        else if (PlayerPrefs.GetInt("windowMaximized", 0) == 1) Screen.fullScreenMode = FullScreenMode.MaximizedWindow;
        else Screen.SetResolution(PlayerPrefs.GetInt("windowWidth", 1280), PlayerPrefs.GetInt("windowHeight", 720), FullScreenMode.Windowed);
    }

    void UpdateFullScreen()
    {
        var keys = Keyboard.current;
        // F11, unless the player gave that key to a control of practice or is giving it to one right now
        if (keys != null && keys.f11Key.wasPressedThisFrame && !controls.Listening && !controls.Taken("<Keyboard>/f11"))
        {
            if (tray && !FullScreen) Refused();
            else SetFullScreen(!FullScreen);
        }
        // In the tray's keeping and in full screen all the same: left so by a version without the tray, or by
        // Unity's own Alt+Enter, which does not ask. Back to the window, once a second until the mode has changed.
        // Only here and only with the focus, where the window is in front of the player: Unity cannot change the
        // mode of a window that is hidden, and shows it trying (found on 2026-12-11 with a hidden start of an app
        // left in full screen), and without the focus it puts the change off until it has it.
        if (tray && FullScreen && Application.isFocused && Time.unscaledTime >= windowAskedAt)
        {
            windowAskedAt = Time.unscaledTime + 1;
            SetFullScreen(false);
        }

        bool full = FullScreen, maximized = Screen.fullScreenMode == FullScreenMode.MaximizedWindow;
        var display = Screen.mainWindowDisplayInfo;
        // ponytail: a plain window as large as the display is taken for a frame on the way into full screen and not
        // kept. No such frame was seen (mode and size change together); drop the test if it ever gets in the way.
        if (!full && (maximized || Screen.width != display.width || Screen.height != display.height))
        {
            windowWidth = Screen.width;
            windowHeight = Screen.height;
            windowMaximized = maximized;
        }
        if (full == wasFullScreen) return;
        wasFullScreen = full;
        if (full && windowWidth > 0)
        {
            PlayerPrefs.SetInt("windowWidth", windowWidth);
            PlayerPrefs.SetInt("windowHeight", windowHeight);
            PlayerPrefs.SetInt("windowMaximized", windowMaximized ? 1 : 0);
            PlayerPrefs.Save();
        }
        if (settings != null) BuildSettings(); // its switch shows the mode
    }

    // ----------------------------------------------------------------- tray

    // The app stays in the tray (D-025, Tray.cs): closing its window hides it, and so does the shortcut that brings it
    // up. It ends when the player says Quit, in the menu of its icon or in Settings, and when Windows shuts down.
    bool WantsToQuit()
    {
        if (leaving || !Tray.Running || Tray.Quitting) return true;
        ToTray(true);
        return false;
    }

    // Hides the window. From then on Unity stands still, because the window has no focus: so everything that must
    // not go on is put away here. The window goes first, the rest takes a moment. A mission stays as it is.
    // closed: the player closed the window, and is told once where the app went.
    void ToTray(bool closed)
    {
        if (inTray || !Tray.Running) return;
        inTray = true;
        controls.CancelRebind();
        StopSounds();
        Hum(false);
        haptics.Release(); // the pad is the game's now
        Tray.Hide();
        music.Unload(); // a quarter of a gigabyte that the game can use
        if (closed && PlayerPrefs.GetInt("trayTold", 0) == 0)
        {
            PlayerPrefs.SetInt("trayTold", 1);
            PlayerPrefs.Save();
            Tray.Tell("Stratagym is still running", trayShortcut
                ? "Hold Ctrl + Alt and enter Reinforce (\u2191 \u2193 \u2192 \u2190 \u2191) to bring it back, or click this icon. Right-click the icon to quit."
                : "Click this icon to bring it back. Right-click it to quit.");
        }
        System.GC.Collect();
        Tray.Rest();
    }

    // The window is back, by the shortcut, the icon or a second start of the app. The music starts over. A mission
    // goes on with the stratagem it stood at, its clock started again and its code to be entered from the beginning.
    void FromTray()
    {
        inTray = false;
        music.Reload();
        quietUntil = Time.unscaledTime + .3f;
        if (!playing || victory != null) return;
        typed = "";
        open = armed = false;
        shownAt = Time.unscaledTime;
        RefreshList();
    }

    void SetTray(bool on)
    {
        tray = on;
        PlayerPrefs.SetInt("tray", on ? 1 : 0);
        PlayerPrefs.Save();
        if (on) SetFullScreen(false);
        if (checkRun) return;
        if (on) Tray.Start(trayShortcut);
        else
        {
            Tray.Stop();
            Tray.StartsWithWindows = false; // a start by Windows is a hidden one, and there would be nothing to show it
        }
    }

    void SetTrayShortcut(bool on)
    {
        Tray.Shortcut = trayShortcut = on;
        PlayerPrefs.SetInt("trayShortcut", on ? 1 : 0);
        PlayerPrefs.Save();
    }

    // what cannot be done as things are: a short red flash and the error sound
    void Refused()
    {
        Flash(Bad, .1f);
        Play("error", 3, 180);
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
        PlayerPrefs.SetString("loadouts", string.Join("\n", loadouts.Select(l => l.name + "\t" + string.Join("|", l.set) + (l.length != 0 ? "\t" + l.length : ""))));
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

    // What cannot be done: a short red flash and the error sound. In ALL a line says why, where the name of the
    // cursor's stratagem is, until the menu is drawn again.
    void Refuse()
    {
        Flash(Bad, .1f);
        Play("error", 3, 180);
        if (loadouts[cur].everything) cursorLabel.text = "ALL always holds every stratagem. Make a new loadout to choose your own.";
    }

    void DeleteLoadout()
    {
        if (loadouts[cur].everything) { Refuse(); return; }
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
        bool whole = loadouts[cur].everything, refused = false; // nothing is switched off in ALL
        if (controls.Pressed(Act.Delete)) DeleteLoadout();
        if (controls.Pressed(Act.Toggle))
        {
            if (whole) refused = true;
            else { Toggle(cursor); changed = true; }
        }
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
        if (controls.Pressed(Act.Category) && whole) refused = true;
        else if (controls.Pressed(Act.Category))
        {
            var group = strats.Where(s => s.cat == cursor.cat).ToList();
            bool on = !group.All(On);
            foreach (var s in group.Where(s => On(s) != on)) Toggle(s, true);
            Play("select", 3, 660); // one sound for the whole category, not one per stratagem
            changed = true;
        }
        if (changed) RefreshMenu();
        if (refused) Refuse(); // after the menu was drawn: its line stays until the next change

        // blinking cursor
        Border(cursor.tile, Color.Lerp(Color.white, Accent, .5f + .5f * Mathf.Sin(Time.unscaledTime * 10)));

        if (dialogs.Count > 0) return; // the delete question came up
        if (controls.Pressed(Act.Settings)) OpenSettings();
        else if (controls.Pressed(Act.Begin)) Begin();
    }

    // Begin asks how long the mission is to be before it starts: AskMission, Trainer.Dialogs.cs.
    void Begin()
    {
        if (strats.Any(On)) { Play("select", 3, 520); AskMission(); }
        else { Flash(Bad); Play("error", 3, 180); }
    }

    // The length of a mission with a loadout as one of MissionLengths: what the player chose, or what it is until then.
    int LengthOption(Loadout l) => l.length != 0 ? l.length : DefaultLength(l);

    static int DefaultLength(Loadout l) => l.set.Count > MissionSize ? WholeLoadout : MissionSize;

    static int CallIns(int option, Loadout l) => option == WholeLoadout ? Mathf.Max(1, l.set.Count) : option;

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
        bool whole = loadouts[cur].everything; // ALL: nothing to switch on or off, and it cannot be deleted
        if (!whole) loadoutRow.Add(OnClick(Hint("Delete", Act.Delete), DeleteLoadout));

        cursorLabel.text = cursor.name;
        Fill(settingsHint, Hint("Settings", Act.Settings));
        if (whole) Fill(menuHints, Hint("Move", MoveGlyph()), Hint("Order", Act.Earlier, Act.Later), OnClick(Hint("Begin", Act.Begin), Begin));
        else Fill(menuHints, Hint("Move", MoveGlyph()), Hint("Toggle", Act.Toggle), Hint("Category", Act.Category),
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
        StopSounds();
        Hum(false);
        haptics.Stop();
        // the game's own music of its menu, and of choosing stratagems before a drop (D-012)
        music.Play(on ? "loadout" : "menu");
        menu.style.display = on ? DisplayStyle.None : DisplayStyle.Flex;
        play.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
        var shown = on ? play : menu;
        Tween(.25f, t => { shown.style.opacity = t; shown.style.translate = new Translate(0, 30 * (1 - t) * (1 - t)); });
        if (!on) { RefreshMenu(); return; }
        queue.Clear();
        left.Clear();
        left.AddRange(Pool());
        times.Clear();
        goal = CallIns(LengthOption(loadouts[cur]), loadouts[cur]);
        done = presses = errors = streak = bestStreak = 0;
        total = 0;
        best = float.MaxValue;
        streakLabel.text = " ";
        promptState = -1; // the controls may have been rebound since the prompt was last drawn
        RefreshPlayHints();
        BuildList();
        ShowNext();
        RefreshStats();
    }

    // The call-in menu: the whole loadout, or what is left of it in this turn where the thrown ones leave (GameSized).
    // The rows are as large as their number allows, so the menu of a large loadout grows as it empties.
    void BuildList()
    {
        arrowRow.Clear();
        rows.Clear();
        var pool = Pool();
        if (pool.Count > GameSized) pool = pool.Where(left.Contains).ToList();
        bool compact = pool.Count > 45; // big loadouts: smaller rows, no names, so everything still fits
        float k = pool.Count <= GameSized ? 1.5f : 1; // game-sized loadouts get bigger rows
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
        for (int i = 0; i < Mathf.Min(6, goal - done); i++) // towards the end of the mission the row runs out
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
        if (controls.Pressed(Act.Leave)) { SetPlaying(false); Play("back", 3, 520); return; }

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
        else if (MenuOnPress) // one press opens the menu, the next one closes it
        {
            if (controls.Pressed(Act.Menu)) open = !open;
            // B on a controller closes it as well: it is what a player presses to get rid of a menu, and here it
            // used to end the mission instead (D-020). Esc never gets this far, it leaves practice.
            else if (controls.Pressed(Act.Back)) open = false;
        }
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
            if (typed != "") { typed = ""; RefreshList(); } // closing the menu cancels the code, like in the game
            return;
        }

        char d = controls.Entered(); // on the game's default or on the player's own control for the direction (D-019)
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
        bestStreak = Mathf.Max(bestStreak, streak);
        total += t;
        best = Mathf.Min(best, t);
        times.Add((queue[0], t));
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
        // The queue is one shuffled turn through the loadout after the other, so what was thrown is of the turn that
        // `left` holds; after the last one of a turn everything is back.
        left.Remove(queue[0]);
        if (left.Count == 0) left.AddRange(Pool());
        queue.RemoveAt(0);
        RefreshStats();
        if (done >= goal) // the mission is over: the screen empties under its summary
        {
            open = armed = false;
            queueRow.Clear();
            nameLabel.text = streakLabel.text = " ";
            arrowRow.style.visibility = Visibility.Hidden;
            SetPrompt(0);
            ShowVictory();
            return;
        }
        if (Pool().Count > GameSized) BuildList(); // the menu of a large loadout changes with every throw
        ShowNext();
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
        liberatedBar.style.width = Length.Percent(100f * done / goal);
        liberatedLabel.text = $"{100 * done / goal}% LIBERATED";
        missionLabel.text = $"{done} / {goal}";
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

    // What plays at a moment of the app is, in this order: the game's own sound, if the player imported the game's
    // sounds; else the app's own sound of that kind (D-023); else a beep, for a kind the app has no sound of.
    // "Import game sounds" fills the Sounds folder next to the exe from the player's own Helldivers 2 install with the
    // sounds named in GameSounds; a file there without a number covers all variants of its kind. The import brings
    // the game's music to the same folder; that has a player of its own (Music.cs).
    const float Flight = 2.4f; // a thrown ball lands after about this long, and the game cuts the throw sound there

    // how loud the game mixes each kind of sound, in dB against the arrow sounds: the volume offsets on the sound,
    // on the folders above it and on its busses in the sound banks, added up
    static readonly Dictionary<string, float> Mix = new Dictionary<string, float>
    {
        { "complete", -7 }, { "armed", -9 }, { "throw", -3 }, { "open", -20 }, { "close", -20 },
        { "select", -27 }, { "tab", -23 }, { "back", -17 },
    };

    // The app's own sounds: the files of Resources/Sfx, named <kind><number> like the game's in the Sounds folder.
    // A kind has as many variants as it has files. Which one plays is drawn each time, never the same twice in a
    // row, and it comes out a little higher or lower and a little quieter each time, so that a sound heard often is
    // not the same every time. `input` is one note: the steps of a code play it up a scale (InputSteps).
    // A file goes in as it was made: Fitted cuts the silence around its sound and brings it to the level of its
    // kind. That level is the one the game's own sounds of the kind have as the app plays them, measured on an import
    // (the loudest 20 ms, in dB below full scale), so the two sets sit alike against the music. `complete` is the
    // exception: the game's is quieter, under its hum, and here it is what marks the moment.
    static readonly Dictionary<string, float> OwnLevel = new Dictionary<string, float>
    {
        { "input", -21 }, { "error", -21 }, { "back", -23 }, { "complete", -26 }, { "throw", -27 }, { "tab", -29 },
        { "open", -31 }, { "select", -37 }, { "close", -38 }, { "armed", -42 },
    };

    // In semitones from the note of the file, for the steps of a code: a major scale from that note up to its
    // octave, which is what the last arrow plays, however long the code is.
    // ponytail: placed for the file there is, a low note (about 260 Hz) that only gets too low to hear well when
    // played under its own pitch. A high note wants the scale under it; reading the pitch of the file would place it.
    static readonly int[] InputSteps = { 0, 2, 4, 5, 7, 9, 11, 12 };

    static readonly char[] Digits = "0123456789".ToCharArray();

    void LoadOwnSounds()
    {
        foreach (var clip in Resources.LoadAll<AudioClip>("Sfx").OrderBy(c => c.name, System.StringComparer.Ordinal))
        {
            string kind = clip.name.TrimEnd(Digits);
            if (!OwnLevel.TryGetValue(kind, out float level)) continue;
            if (!own.TryGetValue(kind, out var files)) own[kind] = files = new List<AudioClip>();
            files.Add(Fitted(clip, level, kind != "armed", ownOnly));
        }
        Debug.Log("Own sounds: " + (own.Count == 0 ? "none" : string.Join(", ", own.Select(k => $"{k.Key} {k.Value.Count}"))));
    }

    // An own sound made ready to play: its loudest 20 ms at the level given and, unless it is a loop, which has to
    // stay whole, without the silence before and after its sound. A file Unity does not give the samples of is
    // played as it is: Unity gives them with the import settings it sets by itself (Decompress On Load), and those
    // are the ones the files have.
    static AudioClip Fitted(AudioClip clip, float levelDb, bool trim, bool report)
    {
        int channels = clip.channels, rate = clip.frequency, frames = clip.samples;
        var data = new float[frames * channels];
        // Unity does not load the samples with the clip unless the file is set to Preload Audio Data
        bool loaded = clip.loadType == AudioClipLoadType.DecompressOnLoad &&
            (clip.loadState == AudioDataLoadState.Loaded || clip.LoadAudioData()) && clip.GetData(data, 0);
        float peak = 0;
        foreach (float sample in data) peak = Mathf.Max(peak, Mathf.Abs(sample));
        if (!loaded || peak <= 0)
        {
            Debug.LogWarning($"Own sound {clip.name}: Unity gives no samples of it, it plays as it is");
            return clip;
        }
        int window = Mathf.Min(frames, rate / 50);
        double loudest = 0;
        for (int at = 0; at + window <= frames; at += window)
        {
            double sum = 0;
            for (int i = at * channels; i < (at + window) * channels; i++) sum += data[i] * data[i];
            loudest = System.Math.Max(loudest, sum / (window * channels));
        }
        float gain = Mathf.Min(Mathf.Pow(10, levelDb / 20) / Mathf.Sqrt((float)loudest), .98f / peak);

        int first = 0, last = frames - 1;
        if (trim)
        {
            bool Sounds(int frame, float above)
            {
                for (int c = 0; c < channels; c++)
                    if (Mathf.Abs(data[frame * channels + c]) > above) return true;
                return false;
            }
            while (first < last && !Sounds(first, peak * .01f)) first++; // 40 dB under the peak: the sound starts
            while (last > first && !Sounds(last, peak * .003f)) last--;  // 50 dB under it: the sound is over
            first = Mathf.Max(0, first - rate / 500);
            last = Mathf.Min(frames - 1, last + rate / 100);
        }
        int length = last - first + 1, fade = trim ? Mathf.Min(length, rate / 200) : 0;
        var fitted = new float[length * channels];
        for (int i = 0; i < fitted.Length; i++)
        {
            int toEnd = length - 1 - i / channels;
            fitted[i] = data[first * channels + i] * gain * (toEnd < fade ? toEnd / (float)fade : 1);
        }
        var made = AudioClip.Create(clip.name, length, channels, rate, false);
        made.SetData(fitted, 0);
        if (report)
            Debug.Log(System.FormattableString.Invariant(
                $"Own sound {clip.name}: {frames * 1000 / rate} ms, starts at {first * 1000 / rate} ms, {length * 1000 / rate} ms kept, gain {20 * Mathf.Log10(gain):0.0} dB, peak then {20 * Mathf.Log10(peak * gain):0.0} dB"));
        return made;
    }

    void Play(string kind, int variants, float beepHz) => Play(kind + Random.Range(1, variants + 1), beepHz);

    // beepHz 0: no stand-in beep, the moment is silent where neither the game's sound nor one of the app's is there
    void Play(string name, float beepHz)
    {
        string kind = name.TrimEnd(Digits);
        haptics.Play(kind); // the haptic of the same kind, if there is one
        var clip = GameClip(name);
        if (clip != null) audioSrc.PlayOneShot(clip);
        else if (own.TryGetValue(kind, out var files)) PlayOwn(kind, files, name);
        else if (beepHz > 0) audioSrc.PlayOneShot(Beep(beepHz));
    }

    void PlayOwn(string kind, List<AudioClip> files, string name)
    {
        var source = voices[voice = (voice + 1) % voices.Length];
        if (kind == "input") // one note: the number in the name is the step of the code
        {
            int.TryParse(name.Substring(kind.Length), out int step);
            source.pitch = Mathf.Pow(2, InputSteps[Mathf.Clamp(step, 1, InputSteps.Length) - 1] / 12f);
            source.PlayOneShot(files[0]);
            return;
        }
        lastOwn.TryGetValue(kind, out int before);
        int which = files.Count == 1 ? 0 : (before + Random.Range(1, files.Count)) % files.Count; // any but the one before
        lastOwn[kind] = which;
        // `complete` sounds together with the last arrow's note and has to stay in tune with it
        source.pitch = kind == "complete" ? 1 : Random.Range(.96f, 1.04f);
        source.PlayOneShot(files[which], Random.Range(.8f, 1f));
    }

    // The game's sound of that name from the Sounds folder, at the game's level; null if it was not imported.
    AudioClip GameClip(string name)
    {
        if (ownOnly) return null;
        if (clips.TryGetValue(name, out var clip)) return clip;
        string kind = name.TrimEnd(Digits);
        Mix.TryGetValue(kind, out float db);
        float gain = Mathf.Pow(10, db / 20), cut = kind == "throw" ? Flight : 0;
        clip = LoadWav(Path.Combine(soundDir, name + ".wav"), cut, gain);
        if (clip == null) clip = LoadWav(Path.Combine(soundDir, kind + ".wav"), cut, gain);
        return clips[name] = clip;
    }

    AudioClip Beep(float hz)
    {
        if (beeps.TryGetValue(hz, out var clip)) return clip;
        const int rate = 44100, n = rate / 12;
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Sin(2 * Mathf.PI * hz * i / rate) * (1 - i / (float)n) * .3f;
        clip = AudioClip.Create("beep", n, 1, rate, false);
        clip.SetData(data, 0);
        return beeps[hz] = clip;
    }

    void StopSounds()
    {
        audioSrc.Stop();
        foreach (var source in voices) source.Stop();
    }

    // the armed ball hums from the moment the code is complete until it is thrown
    void Hum(bool on)
    {
        humId++;
        for (int i = 0; i < hum.Length; i++)
        {
            hum[i].Stop();
            hum[i].clip = !on ? null : GameClip("armed" + (i + 1)) ?? (own.TryGetValue("armed", out var loops) && i < loops.Count ? loops[i] : null);
            hum[i].volume = 1;
            if (hum[i].clip != null) hum[i].Play();
        }
        if (on) haptics.Play("armed", true);
    }

    // A sound of the Sounds folder at its volume; one longer than maxSeconds (if given) is cut there and fades out before.
    static AudioClip LoadWav(string path, float maxSeconds, float gain)
    {
        var samples = Wav.Read(path, out int channels, out int rate);
        if (samples == null) return null;
        int frames = samples.Length / channels;
        bool cut = maxSeconds > 0 && frames > maxSeconds * rate;
        if (cut) frames = (int)(maxSeconds * rate);
        int fade = cut ? rate / 2 : 0;
        System.Array.Resize(ref samples, frames * channels);
        for (int i = 0; i < samples.Length; i++)
        {
            int toEnd = frames - i / channels;
            samples[i] *= toEnd < fade ? gain * toEnd / fade : gain;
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
        if (game == null) { OpenSettings(TabSounds); return; } // the Game sounds tab says that the game was not found and takes its folder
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
        music.Reload();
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

            // the sounds of the banks, then the banks as they are (the haptic presets are in there), then the music,
            // which the game keeps in files of its own, one for every recording
            string banks = $"content/audio/{{{string.Join(",", GameSounds.Keys)}}}.wwise_bank";
            var passes = new[]
            {
                (what: "Reading the game's sounds", files: banks, format: "wav"),
                (what: "Reading the game's haptic presets", files: banks, format: "wwise"),
                (what: "Reading the game's music", files: $"content/audio/{{{string.Join(",", Music.Media)}}}.wwise_stream", format: "wav"),
            };
            for (int pass = 0; pass < passes.Length; pass++)
            {
                float span = .9f / passes.Length, from = pass * span; // of the progress bar; the last tenth is the copying below
                string what = passes[pass].what;
                report(from, what + "...");
                var start = new System.Diagnostics.ProcessStartInfo(filediver,
                    $"--gamedir \"{game}\" -o \"{temp}\" -i \"{passes[pass].files}\" --audio-format {passes[pass].format}")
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
            int pieces = Music.Import(Path.Combine(temp, "content", "audio"), dest);
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            report(1, "Done.");

            if (found == 0) return "Could not read the game's sounds (filediver may need an update for this game version).";
            string Count(int have, int of, string things) => have == of ? $"{have} {things}" : $"{have} of {of} {things}";
            string got = $"{Count(found, wanted, "sounds")}, {Count(pieces, Music.Wanted, "pieces of music")} and {Count(effects, Haptics.Wanted, "haptic effects")}";
            return found == wanted && pieces == Music.Wanted && effects == Haptics.Wanted
                ? $"Imported {got} from the game."
                : $"Imported {got}, the rest was not found (changed by a game update?).";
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

    // What a hint shows for a key: a short name where the key's own is long; any other key shows the name it has on the
    // player's keyboard layout.
    static readonly Dictionary<string, string> KeyNames = new Dictionary<string, string>
    {
        { "leftCtrl", "Ctrl" }, { "rightCtrl", "R Ctrl" }, { "leftShift", "Shift" }, { "rightShift", "R Shift" }, { "leftAlt", "Alt" }, { "rightAlt", "R Alt" },
        { "escape", "Esc" }, { "delete", "Del" }, { "backspace", "Bksp" }, { "capsLock", "Caps" }, { "enter", "Enter" }, { "space", "Space" }, { "tab", "Tab" },
        { "leftButton", "LMB" }, { "rightButton", "RMB" }, { "middleButton", "MMB" }, { "backButton", "Mouse 4" }, { "forwardButton", "Mouse 5" },
    };

    // What a hint shows for a control of a controller: a picture, never a name (D-021). The pictures are files of
    // Kenney's Input Prompts in Resources/Glyphs, see THIRD_PARTY_NOTICES.md. For each control the file for an Xbox
    // controller and the one for a DualSense; a PlayStation controller from before the DualSense has its own pictures
    // of what changed since (PadPicture). A direction of the D-pad or of a stick is the file of the whole with the
    // direction after it.
    static readonly Dictionary<string, string[]> PadGlyphs = new Dictionary<string, string[]>
    {
        { "buttonSouth", new[] { "xbox_button_color_a", "playstation_button_color_cross" } }, { "buttonEast", new[] { "xbox_button_color_b", "playstation_button_color_circle" } },
        { "buttonWest", new[] { "xbox_button_color_x", "playstation_button_color_square" } }, { "buttonNorth", new[] { "xbox_button_color_y", "playstation_button_color_triangle" } },
        { "leftShoulder", new[] { "xbox_lb", "playstation_trigger_l1" } }, { "rightShoulder", new[] { "xbox_rb", "playstation_trigger_r1" } },
        { "leftTrigger", new[] { "xbox_lt", "playstation_trigger_l2" } }, { "rightTrigger", new[] { "xbox_rt", "playstation_trigger_r2" } },
        { "leftTriggerButton", new[] { "xbox_lt", "playstation_trigger_l2" } }, { "rightTriggerButton", new[] { "xbox_rt", "playstation_trigger_r2" } },
        { "leftStickPress", new[] { "xbox_stick_l_press", "playstation_button_l3" } }, { "rightStickPress", new[] { "xbox_stick_r_press", "playstation_button_r3" } },
        { "select", new[] { "xbox_button_view", "playstation5_button_create" } }, { "start", new[] { "xbox_button_menu", "playstation5_button_options" } },
        { "touchpadButton", new[] { null, "playstation5_touchpad_press" } },
        { "dpad", new[] { "xbox_dpad", "playstation_dpad" } }, { "leftStick", new[] { "xbox_stick_l", "playstation_stick_l" } }, { "rightStick", new[] { "xbox_stick_r", "playstation_stick_r" } },
    };

    readonly Dictionary<string, Texture2D> pictures = new Dictionary<string, Texture2D>();

    int SchemeOf(Gamepad g)
    {
        if (!(g is DualShockGamepad)) return 1;
        dualSense = g.layout.Contains("DualSense");
        return 2;
    }

    // The picture of a control on the controller used last, for "buttonSouth", "dpad/up" or "leftStick": null where
    // there is none.
    Texture2D PadPicture(string control)
    {
        int slash = control.IndexOf('/');
        if (!PadGlyphs.TryGetValue(slash < 0 ? control : control.Substring(0, slash), out var files)) return null;
        string file = files[scheme == 2 ? 1 : 0];
        if (file == null) return null;
        // before the DualSense the button left of the touchpad was Share, and Options and the touchpad had another shape
        if (!dualSense) file = file.Replace("playstation5", "playstation4").Replace("_create", "_share");
        if (slash >= 0) file += "_" + control.Substring(slash + 1);
        if (!pictures.TryGetValue(file, out var picture)) pictures[file] = picture = Resources.Load<Texture2D>("Glyphs/" + file);
        return picture;
    }

    // A picture of the pack in the place of a key cap of that size. The drawing takes the middle three quarters of its
    // file: the file is drawn a third larger than its place in the row and hangs over on every side, so that a button
    // is as large as a key and a row is as high as it was.
    static VisualElement Picture(Texture2D picture, int size)
    {
        var box = new VisualElement { style = { width = size, height = size, flexShrink = 0 } };
        box.style.marginLeft = box.style.marginRight = 3;
        var drawn = new VisualElement { pickingMode = PickingMode.Ignore, style = { position = Position.Absolute, backgroundImage = picture } };
        drawn.style.left = drawn.style.right = drawn.style.top = drawn.style.bottom = -size / 6f;
        box.Add(drawn);
        return box;
    }

    // what an action is bound to on whatever the player touched last, drawn as a key cap or as the picture of a button
    VisualElement Glyph(Act a, int size = 32)
    {
        string path = controls.Path(a, scheme == 0 ? 0 : 1);
        // a PlayStation controller has what is on Start on its touchpad as well, and that is the one shown (D-020)
        return Glyph(scheme == 2 && path == Controls.PadStart ? Controls.Touchpad : path, size);
    }

    // The same for a control path. "<Gamepad>/dpad" and "<Gamepad>/leftStick" are the whole D-pad and the whole stick.
    VisualElement Glyph(string path, int size)
    {
        string control = path.Substring(path.IndexOf('/') + 1);
        if (path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>"))
            return control.EndsWith("Arrow") ? Cap("", size, char.ToUpperInvariant(control[0])) : Cap(KeyName(path), size);
        var picture = PadPicture(control);
        if (picture != null) return Picture(picture, size);
        // ponytail: a control the pack has no picture of here (a paddle, a button of some other kind of controller) shows
        // its name on a cap; add its picture when someone has such a controller
        return Cap(InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice), size);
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
    static VisualElement Cap(string name, int size, char arrow = '\0')
    {
        var cap = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, justifyContent = Justify.Center, height = size, minWidth = size, flexShrink = 0 } };
        cap.style.marginLeft = cap.style.marginRight = 3;
        cap.style.paddingLeft = cap.style.paddingRight = name == "" ? 0 : size * .25f;
        cap.style.backgroundColor = new Color(1, 1, 1, .1f);
        cap.style.borderLeftWidth = cap.style.borderRightWidth = cap.style.borderTopWidth = cap.style.borderBottomWidth = 2;
        Border(cap, new Color(1, 1, 1, .35f));
        cap.style.borderTopLeftRadius = cap.style.borderTopRightRadius = cap.style.borderBottomLeftRadius = cap.style.borderBottomRightRadius = size * .2f;
        if (name != "")
        {
            var label = Text(name, (int)(size * .56f), Color.white);
            label.style.marginLeft = label.style.marginRight = label.style.marginTop = label.style.marginBottom = 0;
            label.style.paddingLeft = label.style.paddingRight = label.style.paddingTop = label.style.paddingBottom = 0;
            label.style.whiteSpace = WhiteSpace.NoWrap;
            cap.Add(label);
        }
        if (arrow != 0) cap.Add(new Arrow(arrow, (int)(size * .5f), 1) { color = Color.white });
        return cap;
    }

    // moving around the menu and the dialogs, which is fixed (see Nav): the letters of the W, A, S and D keys, or the D-pad
    VisualElement MoveGlyph(int size = 32) => scheme != 0
        ? Glyph("<Gamepad>/dpad", size)
        : Cap(string.Concat(new[] { "w", "a", "s", "d" }.Select(key => KeyName("<Keyboard>/" + key))), size);

    // The four directions of practice on the device used last: the game's default, which is always there, unless the
    // player's own controls have taken all of it, and then what the player has next to it (D-019).
    VisualElement[] DirGlyphs()
    {
        int set = scheme == 0 ? 0 : 1;
        var order = new[] { 0, 2, 1, 3 }; // up, left, down, right: the way W, A, S and D are said
        var glyphs = new List<VisualElement>();
        if (!Controls.Fixed.All(f => controls.Taken(f[set]))) glyphs.AddRange(DirGlyphs(order.Select(i => Controls.Fixed[i][set]).ToList()));
        glyphs.AddRange(DirGlyphs(order.Select(i => controls.Path(Act.Up + i, set)).ToList()));
        return glyphs.ToArray();
    }

    // four controls as one glyph where they belong together (four letter keys, the arrow keys, the D-pad, a stick), else each on its own
    VisualElement[] DirGlyphs(List<string> paths)
    {
        string all = string.Join(" ", paths.Select(p => p.Substring(p.IndexOf('/') + 1)));
        if (all == "dpad/up dpad/left dpad/down dpad/right") return new[] { Glyph("<Gamepad>/dpad", 32) };
        if (all == "leftStick/up leftStick/left leftStick/down leftStick/right") return new[] { Glyph("<Gamepad>/leftStick", 32) };
        if (all == "rightStick/up rightStick/left rightStick/down rightStick/right") return new[] { Glyph("<Gamepad>/rightStick", 32) };
        if (all == "upArrow leftArrow downArrow rightArrow")
        {
            var arrows = Cap("", 32);
            arrows.style.paddingLeft = arrows.style.paddingRight = 4;
            foreach (char dir in "ULDR") arrows.Add(new Arrow(dir, 14, 1) { color = Color.white });
            return new[] { arrows };
        }
        if (paths.All(p => p.StartsWith("<Keyboard>") && KeyName(p).Length == 1))
            return new[] { Cap(string.Concat(paths.Select(KeyName)), 32) };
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

    // the input type of the Stratagem menu control on whatever the player touched last
    bool MenuOnPress => controls.MenuType(scheme == 0 ? 0 : 1) == Controls.Press;

    void RefreshPlayHints() =>
        Fill(playHints, Hint(MenuOnPress ? "Press" : "Hold", Act.Menu), Hint("Input", DirGlyphs()), Hint("Throw", Act.Throw), Hint("Back", Act.Leave));

    void SetPrompt(int state) // 0 nothing, 1 open the menu, 2 throw
    {
        if (state == promptState) return;
        promptState = state;
        promptRow.Clear();
        if (state == 0) return;
        promptRow.Add(Text(state == 2 ? "THROW!" : MenuOnPress ? "PRESS" : "PRESS AND HOLD", 32, Accent));
        var glyph = Glyph(state == 1 ? Act.Menu : Act.Throw, 46);
        glyph.style.marginLeft = 14;
        promptRow.Add(glyph);
    }

    // --------------------------------------------------------------- input

    // Practice and the menu's own buttons go through Controls. What follows is only for moving around the menu and the
    // dialogs, which takes WASD, the arrow keys, the D-pad and the left stick whatever the player set for practice
    // (D-008, D-014).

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
        if (d == 0) d = controls.StickPushed; // the left stick went to a direction: that is a press of it
        if (d != 0) { heldDir = d; nextRepeat = Time.unscaledTime + .35f; }
        else if (heldDir != 0 && (DirState("UDLR".IndexOf(heldDir), true) || controls.Stick == heldDir))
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
