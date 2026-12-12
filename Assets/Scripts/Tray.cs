using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

// Stratagym next to the clock (D-025): an icon in the notification area of the taskbar, a window that hides instead
// of closing, and a shortcut that brings it up from anywhere, also from inside the game.
//
// All of it lives on a thread of its own with a window of its own that is never shown. Unity stops its loop while its
// window has no focus (Run In Background is off), and a hidden window never has it: the app costs nothing while it is
// hidden, and what has to wake it cannot be Unity's own code.
//
// The shortcut is Ctrl + Alt held and the code of Reinforce, on W, A, S, D (wherever those keys are on the player's
// layout) or on the arrow keys. Plain Ctrl and the code is what calls in Reinforce in the game, and the app would come
// up over every call for reinforcements. Windows has hot keys of one combination only, and a hot key is taken away
// from every other program: so the first four arrows are only looked at (GetAsyncKeyState, a few hundred times a
// second while Ctrl and Alt are down, thirty times otherwise) and the fifth is a real hot key for as long as the four
// before it stand. The message of a hot key is also what gives a program in the background the right to come to the
// front. Where the hot key cannot be had, the fifth arrow is looked at like the others.
// ponytail: looking instead of raw input, which would lose no press however busy the PC is: raw input can go to one
// window of a process only and Unity's has it. Take it over (Windows.Input.ForwardRawInput) if presses get lost.
//
// Nothing is ever sent to another program, and nothing that is typed is kept: only where the player is in the code.
// Works in a build only, like FileDrop: in the Editor the window is the Editor's.
public static class Tray
{
    // Reinforce: up, down, right, left, up
    public const string Code = "UDRLU";

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    public static readonly bool Supported = true;

    const string ClassName = "StratagymTray", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Stratagym";
    public const string HiddenArg = "-tray"; // on the command line: start hidden, which is how Windows starts the app

    // messages: the icon's, a second start of the app asking this one to show itself, and Windows' own
    const uint WmTray = 0x8001, WmShow = 0x8002, WmShed = 0x8003, WmClose = 0x10, WmQueryEndSession = 0x11, WmHotKey = 0x312, WmNull = 0;
    const uint WmActivate = 6, WmWindowPosChanging = 0x46, WmWindowPosChanged = 0x47;
    const int LeftUp = 0x202, LeftDouble = 0x203, RightUp = 0x205, ContextMenu = 0x7B;
    const int SwHide = 0, SwShow = 5, SwRestore = 9;
    const int VkShift = 0x10, VkControl = 0x11, VkAlt = 0x12, VkLeftWin = 0x5B, VkRightWin = 0x5C;
    const uint ModAlt = 1, ModControl = 2, ModNoRepeat = 0x4000;
    const uint NoSize = 1, NoMove = 2, NoActivate = 0x10;
    static readonly IntPtr Topmost = (IntPtr)(-1), NotTopmost = (IntPtr)(-2), CurrentUser = new IntPtr(unchecked((int)0x80000001));

    // The keys of a direction, in the order U, D, L, R: the arrow keys, and W, S, A, D by their place on the keyboard
    // (scan codes), which is another letter on another layout: the key itself is asked for when Ctrl and Alt go down.
    static readonly int[] ArrowKeys = { 0x26, 0x28, 0x25, 0x27 };
    static readonly uint[] LetterScans = { 0x11, 0x1F, 0x1E, 0x20 };

    static Thread thread;
    static IntPtr unity; // Unity's window
    static volatile IntPtr window; // ours, which is never shown: it owns the icon, the hot keys and the timer of the thread
    static volatile IntPtr back; // the window the shortcut took the focus from: it gets it back when ours hides
    static volatile bool running, hidden, quitting, shortcut, hideAsked;
    static uint taskbarCreated;
    static IntPtr largeIcon, smallIcon;
    // a start that is to be hidden (StartHidden): Unity's own window procedure while ours stands in front of it,
    // what was in front when the app started, whether ours still keeps the window from being shown, and whether the
    // window was made the active one and has not given that up yet
    static IntPtr unityProc, heldBy, before;
    static volatile bool held;
    static bool woke;

    // the thread's own: where the player is in the code
    static readonly int[] keys = new int[8]; // the arrow keys, then the letter keys
    static readonly bool[] was = new bool[8];
    static readonly bool[] hot = new bool[2]; // whether the last arrow of the code is a hot key now: on its arrow key, on its letter key
    static int step, waitingSince, checkAt, restAt, iconAt;
    static bool armed, spent, waiting, raised, iconUp;

    public static bool Running => thread != null;

    // the window is hidden and the app is only its icon
    public static bool Hidden => hidden;

    // a hidden start is under way (StartHidden) and nobody has asked for the window yet
    public static bool Held => held;

    // The app is to end, not to hide: Quit was chosen in the icon's menu, or Windows is shutting down or signing out.
    public static bool Quitting => quitting || GetSystemMetrics(0x2000) != 0; // SM_SHUTTINGDOWN

    // whether the shortcut is listened for
    public static bool Shortcut { get => shortcut; set => shortcut = value; }

    // The main thread asks every frame: the shortcut was entered while the window was in front, which hides it. The
    // main thread does that itself (Hide), after it has put away what must not go on while the app is hidden.
    public static bool TakeHideRequest()
    {
        if (!hideAsked) return false;
        hideAsked = false;
        return true;
    }

    // Main thread, once Unity's window exists. Puts the icon up.
    public static void Start(bool listen)
    {
        if (thread != null) return;
        if (unity == IntPtr.Zero) unity = UnityWindow();
        if (unity == IntPtr.Zero) return;
        shortcut = listen;
        running = true;
        // above the rest of the app: it has next to nothing to do, but a press it looks at late is a press it may miss
        thread = new Thread(Run) { IsBackground = true, Name = "Tray", Priority = System.Threading.ThreadPriority.Highest };
        thread.Start();
    }

    // Main thread. Takes the icon away: the app ends, or the player switched the tray off in Settings, with the window
    // in front of them.
    public static void Stop()
    {
        if (thread == null) return;
        running = false;
        thread.Join(2000);
        thread = null;
        LetGo();
    }

    // Main thread. Hides Unity's window; the icon stays. What the shortcut took the focus from, the game for one, is
    // in front again: it is given the focus first, while this app still has the right to give it.
    public static void Hide()
    {
        if (thread == null || hidden) return;
        hidden = true;
        IntPtr to = back;
        back = IntPtr.Zero;
        if (to != IntPtr.Zero && IsWindow(to) && IsWindowVisible(to))
        {
            if (IsIconic(to)) ShowWindowAsync(to, SwRestore); // a game in exclusive full screen went down when it lost the focus
            SetForegroundWindow(to);
        }
        ShowWindow(unity, SwHide);
        LetGo();
        restAt = Environment.TickCount + 3000; // Unity runs on for a moment and takes memory back: Look gives it up again
        if (restAt == 0) restAt = 1;
        Debug.Log("Tray: hidden");
    }

    // Main thread, before Unity has shown its window: a start that is to be a hidden one (HiddenArg). Unity shows
    // the window in the course of its start whatever state the window is in, and makes it the active one. Until Hide
    // has put the window away for good, its messages go through OnUnityMessage first, which takes "and show it" out
    // of what Unity asks for, and gives the keyboard back as soon as the window has got it (Shed): the window is
    // never seen, not for a moment, and whoever is typing somewhere goes on typing there.
    public static void StartHidden()
    {
        unity = UnityWindow();
        if (unity == IntPtr.Zero || heldBy != IntPtr.Zero) return;
        before = GetForegroundWindow();
        ShowWindow(unity, SwHide);
        held = true;
        heldBy = Marshal.GetFunctionPointerForDelegate(onUnityMessage);
        unityProc = SetWindowLongPtr(unity, -4, heldBy); // GWLP_WNDPROC
    }

    // Main thread. A hidden start that has nothing to bring the window back with (no icon): the window is shown.
    public static void Unhide()
    {
        if (heldBy == IntPtr.Zero) return;
        held = false;
        LetGo();
        ShowWindow(unity, SwShow);
    }

    // Main thread. The window is Unity's alone again, unless something else put itself in front of ours meanwhile:
    // then ours stays where it is and only passes on what comes.
    static void LetGo()
    {
        if (held) Shed();
        held = false;
        if (heldBy == IntPtr.Zero || GetWindowLongPtr(unity, -4) != heldBy) return;
        SetWindowLongPtr(unity, -4, unityProc);
        heldBy = IntPtr.Zero;
    }

    // The hidden window is the active one. If Windows also made it the one in front, a window nobody sees has the
    // keyboard: what was in front before gets it back, or the desktop does. If Windows did not (somebody is typing
    // elsewhere), the window is still the active one of its thread, and that is all Unity goes by: it would run at
    // full speed as if it were looked at. A window of no size takes that over for a moment and is gone again.
    static void Shed()
    {
        woke = false;
        if (GetForegroundWindow() == unity)
        {
            IntPtr to = before != IntPtr.Zero && before != unity && IsWindow(before) && IsWindowVisible(before) ? before : GetShellWindow();
            SetForegroundWindow(to);
        }
        if (GetActiveWindow() != unity) return;
        IntPtr other = CreateWindowEx(0x80, "Static", null, 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, GetModuleHandle(null), IntPtr.Zero); // WS_EX_TOOLWINDOW, WS_POPUP
        SetActiveWindow(other);
        DestroyWindow(other);
    }

    [AOT.MonoPInvokeCallback(typeof(WindowProc))]
    static IntPtr OnUnityMessage(IntPtr w, uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message == WmShed)
        {
            if (held && woke) Shed();
            return IntPtr.Zero; // ours: Unity never hears of it
        }
        if (held && message == WmWindowPosChanging)
        {
            // WINDOWPOS: two handles, x, y, width, height, flags, of which SWP_SHOWWINDOW goes
            int at = 2 * IntPtr.Size + 16, flags = Marshal.ReadInt32(lParam, at);
            if ((flags & 0x40) != 0) Marshal.WriteInt32(lParam, at, flags & ~0x40);
        }
        IntPtr result = CallWindowProc(unityProc, w, message, wParam, lParam);
        if (!held) return result;
        if (message == WmActivate && (wParam.ToInt64() & 0xFFFF) != 0)
        {
            // Shed as soon as Windows is through with what made the window active: when it has put the window in its
            // place, which is what follows, or when this message comes round, if nothing follows
            woke = true;
            PostMessage(w, WmShed, IntPtr.Zero, IntPtr.Zero);
        }
        else if (message == WmWindowPosChanged && woke) Shed();
        return result;
    }

    // The app takes the memory it works in back when it is shown: until then the PC, and the game, can have it.
    public static void Rest() => SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));

    // A note that comes up from the icon, the way Windows shows notifications.
    public static void Tell(string title, string text)
    {
        if (window == IntPtr.Zero) return;
        var icon = Icon(0x10); // NIF_INFO
        icon.info = text;
        icon.infoTitle = title;
        icon.infoFlags = 0x24; // NIIF_USER | NIIF_LARGE_ICON: the app's own icon
        icon.balloonIcon = largeIcon;
        Shell_NotifyIcon(1, ref icon); // NIM_MODIFY
    }

    // Another copy of the app is in the tray already: it is asked to show itself, unless this start was to be a hidden
    // one, and this copy has nothing left to do. A copy started by the player may bring a window to the front, and
    // hands that right on to the copy that has the window.
    public static bool ShowOther(bool quietly)
    {
        IntPtr other = FindWindow(ClassName, null);
        if (other == IntPtr.Zero) return false;
        if (quietly) return true;
        GetWindowThreadProcessId(other, out uint process);
        AllowSetForegroundWindow(process);
        PostMessage(other, WmShow, IntPtr.Zero, IntPtr.Zero);
        return true;
    }

    // "Start with Windows": the app is in the list of programs Windows starts for this user, with HiddenArg. The list
    // itself is what is asked, so the setting cannot say something else than what will happen.
    public static bool StartsWithWindows
    {
        get => (RunEntry() ?? "").IndexOf(ExePath, StringComparison.OrdinalIgnoreCase) >= 0;
        set
        {
            if (!value) { RegDeleteKeyValue(CurrentUser, RunKey, RunName); return; }
            string line = $"\"{ExePath}\" {HiddenArg}";
            RegSetKeyValue(CurrentUser, RunKey, RunName, 1, line, (line.Length + 1) * 2); // REG_SZ, with its closing zero
        }
    }

    // The entry names a file that is not there any more: the app was moved after "Start with Windows" was switched on.
    // The copy that runs now takes the entry over. An entry of another copy that still exists is left alone.
    public static void MendStart()
    {
        string entry = RunEntry();
        if (entry == null || entry.IndexOf(ExePath, StringComparison.OrdinalIgnoreCase) >= 0) return;
        int end = entry.IndexOf('"', 1);
        string path = entry.StartsWith("\"") && end > 0 ? entry.Substring(1, end - 1) : entry;
        if (!System.IO.File.Exists(path)) StartsWithWindows = true;
    }

    static string RunEntry()
    {
        var text = new StringBuilder(1024);
        int size = text.Capacity * 2;
        return RegGetValue(CurrentUser, RunKey, RunName, 2, IntPtr.Zero, text, ref size) == 0 ? text.ToString() : null; // RRF_RT_REG_SZ
    }

    static string exePath;
    static string ExePath
    {
        get
        {
            if (exePath != null) return exePath;
            var path = new StringBuilder(1024);
            GetModuleFileName(IntPtr.Zero, path, path.Capacity);
            return exePath = path.ToString();
        }
    }

    static IntPtr UnityWindow()
    {
        found = IntPtr.Zero;
        EnumThreadWindows(GetCurrentThreadId(), onWindow, IntPtr.Zero);
        return found;
    }

    static IntPtr found;

    [AOT.MonoPInvokeCallback(typeof(EnumProc))]
    static bool OnWindow(IntPtr candidate, IntPtr lParam)
    {
        var name = new StringBuilder(64);
        GetClassName(candidate, name, name.Capacity);
        if (name.ToString() != "UnityWndClass") return true; // keep looking
        found = candidate;
        return false;
    }

    // ---------------------------------------------------------- the thread

    static void Run()
    {
        try
        {
            IntPtr module = GetModuleHandle(null);
            var kind = new WindowClass { size = Marshal.SizeOf<WindowClass>(), proc = Marshal.GetFunctionPointerForDelegate(onMessage), instance = module, name = ClassName };
            RegisterClassEx(ref kind);
            // a window of no size that is never shown, and not a message-only one: those do not hear that the taskbar
            // was started again or that Windows is shutting down, and another copy of the app could not find it
            window = CreateWindowEx(0x80, ClassName, "Stratagym", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero); // WS_EX_TOOLWINDOW, WS_POPUP
            taskbarCreated = RegisterWindowMessage("TaskbarCreated");
            ExtractIconEx(ExePath, 0, out largeIcon, out smallIcon, 1);
            AddIcon();
            Debug.Log("Tray: on" + (shortcut ? ", the shortcut is listened for" : "") + (iconUp ? "" : ", the taskbar does not take the icon yet"));
            while (running)
            {
                // until a message is there, or until it is time to look at the keys again
                MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, armed ? 3u : 30u, 0x4FF, 4); // QS_ALLINPUT, MWMO_INPUTAVAILABLE
                while (PeekMessage(out var message, IntPtr.Zero, 0, 0, 1)) // PM_REMOVE
                {
                    TranslateMessage(ref message);
                    DispatchMessage(ref message);
                }
                Look();
            }
            Disarm();
            Lower();
            var icon = Icon(0);
            Shell_NotifyIcon(2, ref icon); // NIM_DELETE
            iconUp = false;
            IntPtr gone = window;
            window = IntPtr.Zero;
            DestroyWindow(gone);
            UnregisterClass(ClassName, module);
            if (smallIcon != IntPtr.Zero) DestroyIcon(smallIcon);
            if (largeIcon != IntPtr.Zero) DestroyIcon(largeIcon);
            smallIcon = largeIcon = IntPtr.Zero;
        }
        catch (Exception e) { Debug.LogException(e); }
    }

    static IconData Icon(uint flags) => new IconData { size = Marshal.SizeOf<IconData>(), window = window, id = 1, flags = flags };

    // Right after signing in to Windows the taskbar may not be there yet, or too busy to answer: Look tries again
    // until the icon is up. An icon that is there after all, although Windows said no, can be changed: that is asked too.
    static void AddIcon()
    {
        var icon = Icon(7); // NIF_MESSAGE | NIF_ICON | NIF_TIP
        icon.callback = WmTray;
        icon.icon = smallIcon;
        icon.tip = "Stratagym";
        iconUp = Shell_NotifyIcon(0, ref icon) || Shell_NotifyIcon(1, ref icon); // NIM_ADD, NIM_MODIFY
        iconAt = Environment.TickCount + 2000;
    }

    // the delegates are kept in fields so they are not collected while Windows can still call them
    static readonly WindowProc onMessage = OnMessage, onUnityMessage = OnUnityMessage;
    static readonly EnumProc onWindow = OnWindow;

    [AOT.MonoPInvokeCallback(typeof(WindowProc))]
    static IntPtr OnMessage(IntPtr w, uint message, IntPtr wParam, IntPtr lParam)
    {
        try // an exception must not get out into Windows
        {
            if (message == WmTray)
            {
                int what = (int)(lParam.ToInt64() & 0xFFFF);
                if (what == LeftUp || what == LeftDouble) Show(false, "its icon");
                else if (what == RightUp || what == ContextMenu) Menu();
                return IntPtr.Zero;
            }
            if (message == WmShow) { Show(false, "a second start"); return IntPtr.Zero; }
            if (message == WmHotKey) { if (armed && !spent && (hot[0] || hot[1])) Entered("its hot key"); return IntPtr.Zero; }
            if (message == taskbarCreated && taskbarCreated != 0) { AddIcon(); return IntPtr.Zero; } // Explorer was started again: its icons are gone
            if (message == WmQueryEndSession) quitting = true; // Windows is shutting down: the app must not answer by hiding
        }
        catch (Exception e) { Debug.LogException(e); }
        return DefWindowProc(w, message, wParam, lParam);
    }

    static void Menu()
    {
        IntPtr menu = CreatePopupMenu();
        AppendMenu(menu, 0, (UIntPtr)1, shortcut ? "Open Stratagym\tCtrl+Alt+↑↓→←↑" : "Open Stratagym");
        AppendMenu(menu, 0x800, UIntPtr.Zero, null); // MF_SEPARATOR
        AppendMenu(menu, 0, (UIntPtr)2, "Quit");
        SetMenuDefaultItem(menu, 1, 0);
        GetCursorPos(out var at);
        SetForegroundWindow(window); // or the menu stays up when the player clicks somewhere else
        int chosen = TrackPopupMenu(menu, 0x182, at.x, at.y, 0, window, IntPtr.Zero); // TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON
        PostMessage(window, WmNull, IntPtr.Zero, IntPtr.Zero);
        DestroyMenu(menu);
        if (chosen == 1) Show(false, "its menu");
        else if (chosen == 2)
        {
            // Unity ends the way it does when its window is closed, which it also does while it stands still
            quitting = true;
            PostMessage(unity, WmClose, IntPtr.Zero, IntPtr.Zero);
        }
    }

    static void Show(bool byShortcut, string by)
    {
        IntPtr front = GetForegroundWindow();
        if (byShortcut && front != unity && front != window) back = front;
        else if (hidden) back = IntPtr.Zero;
        held = false; // asked for before a hidden start was through: the player comes first
        ShowWindow(unity, IsIconic(unity) ? SwRestore : SwShow);
        hidden = false;
        SetForegroundWindow(unity);
        checkAt = Environment.TickCount + 400; // the focus comes a moment later, if it comes: Look sees to that
        if (checkAt == 0) checkAt = 1;
        Debug.Log("Tray: shown by " + by);
    }

    // Windows did not let the window have the focus: a program in the background may not take it from the one the
    // player is using, and only a hot key or a click on the icon is sure to bring the right. The window is put over
    // the others at least, where a click gives it the focus; Lower takes it down from there again.
    static void Raise()
    {
        SetWindowPos(unity, Topmost, 0, 0, 0, 0, NoMove | NoSize | NoActivate);
        raised = true;
        Debug.Log("Tray: the window did not get the focus, it stays on top until it has it");
    }

    static void Lower()
    {
        if (!raised) return;
        raised = false;
        SetWindowPos(unity, NotTopmost, 0, 0, 0, 0, NoMove | NoSize | NoActivate);
    }

    // The shortcut was entered: it brings the window up, and hides it when it is what the player is looking at.
    // how: what said that the last arrow was pressed, for the log.
    static void Entered(string how)
    {
        Disarm();
        spent = true;
        if (!hidden && GetForegroundWindow() == unity)
        {
            hideAsked = true;
            Debug.Log($"Tray: the shortcut ({how}) hides the window");
        }
        else Show(true, $"the shortcut ({how})");
    }

    static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    // Looks at the keys of the shortcut: every 30 ms, and every 3 ms while Ctrl and Alt are held.
    static void Look()
    {
        if (raised && (hidden || GetForegroundWindow() == unity)) Lower();
        if (checkAt != 0 && unchecked(Environment.TickCount - checkAt) >= 0)
        {
            checkAt = 0;
            if (!hidden && !raised && GetForegroundWindow() != unity) Raise();
        }
        if (restAt != 0 && unchecked(Environment.TickCount - restAt) >= 0)
        {
            restAt = 0;
            if (hidden) Rest();
        }
        if (!iconUp && unchecked(Environment.TickCount - iconAt) >= 0) AddIcon();

        bool held = shortcut && Down(VkControl) && Down(VkAlt) && !Down(VkShift) && !Down(VkLeftWin) && !Down(VkRightWin);
        if (!held)
        {
            // let go with the last arrow down on a hot key whose message did not come (it would have been read before
            // this look): the code was entered all the same
            if (waiting && armed && !spent && shortcut) Entered("its key, let go");
            if (armed) Disarm();
            spent = false;
            return;
        }
        if (spent) return; // the shortcut was just used: Ctrl and Alt have to be let go before it is listened for again

        bool first = !armed;
        if (first)
        {
            armed = true;
            timeBeginPeriod(1); // or "every 3 ms" is every 16
            IntPtr layout = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), out _));
            for (int i = 0; i < 4; i++)
            {
                keys[i] = ArrowKeys[i];
                keys[4 + i] = (int)MapVirtualKeyEx(LetterScans[i], 1, layout); // MAPVK_VSC_TO_VK
            }
        }

        // A key that went down since the last look: it is down now, or Windows says it was pressed in between (which
        // another program that asks about the same key can take away, so it is only an addition). The first look
        // takes a key that is down as pressed just now: the player may be quicker than the 30 ms.
        int pressed = 0;
        for (int k = 0; k < 8; k++)
        {
            int state = keys[k] != 0 ? GetAsyncKeyState(keys[k]) : 0;
            bool down = (state & 0x8000) != 0;
            if (!was[k] && (down || (!first && (state & 1) != 0))) pressed |= 1 << k;
            was[k] = down;
        }
        // two keys in one look: the one the code wants next is taken first
        while (pressed != 0 && armed && !spent)
        {
            int wanted = "UDLR".IndexOf(Code[step]), k = 0;
            if ((pressed & 1 << wanted) != 0) k = wanted;
            else if ((pressed & 1 << (4 + wanted)) != 0) k = 4 + wanted;
            else while ((pressed & 1 << k) == 0) k++;
            pressed &= ~(1 << k);
            Step(k);
        }

        // the last arrow went down on a key that is a hot key, and its message did not come: the press counts anyway
        if (waiting && armed && !spent && unchecked(Environment.TickCount - waitingSince) > 150) Entered("its key");
    }

    static void Step(int k)
    {
        char dir = "UDLR"[k % 4];
        bool last = step == Code.Length - 1;
        if (dir == Code[step])
        {
            if (last && hot[k / 4]) // its hot key will say so, and brings the right to come to the front with it
            {
                waiting = true;
                waitingSince = Environment.TickCount;
                return;
            }
            step++;
        }
        else step = dir == Code[0] ? 1 : 0; // a wrong arrow starts the code over, like in the game

        if (step == Code.Length) { Entered("its key"); return; }
        if (step == Code.Length - 1 && !hot[0] && !hot[1])
        {
            int end = "UDLR".IndexOf(Code[step]);
            hot[0] = RegisterHotKey(window, 1, ModControl | ModAlt | ModNoRepeat, (uint)keys[end]);
            hot[1] = keys[4 + end] != 0 && RegisterHotKey(window, 2, ModControl | ModAlt | ModNoRepeat, (uint)keys[4 + end]);
        }
        else if (step != Code.Length - 1) Cool();
    }

    static void Cool()
    {
        if (hot[0]) UnregisterHotKey(window, 1);
        if (hot[1]) UnregisterHotKey(window, 2);
        hot[0] = hot[1] = waiting = false;
    }

    static void Disarm()
    {
        Cool();
        if (armed) timeEndPeriod(1);
        armed = false;
        step = 0;
        Array.Clear(was, 0, was.Length);
    }

    // ------------------------------------------------------------- Windows

    delegate IntPtr WindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    delegate bool EnumProc(IntPtr window, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WindowClass // WNDCLASSEXW
    {
        public int size;
        public uint style;
        public IntPtr proc;
        public int classExtra, windowExtra;
        public IntPtr instance, icon, cursor, background;
        public string menuName, name;
        public IntPtr smallIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct IconData // NOTIFYICONDATAW
    {
        public int size;
        public IntPtr window;
        public uint id, flags, callback;
        public IntPtr icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip;
        public uint state, stateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info;
        public uint version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string infoTitle;
        public uint infoFlags;
        public Guid guid;
        public IntPtr balloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Message // MSG
    {
        public IntPtr window;
        public uint id;
        public IntPtr wParam, lParam;
        public uint time;
        public int x, y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Point { public int x, y; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassEx(ref WindowClass kind);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool UnregisterClass(string name, IntPtr instance);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint exStyle, string kind, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string kind, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool PeekMessage(out Message message, IntPtr window, uint first, uint last, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref Message message);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DispatchMessage(ref Message message);
    [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr handles, uint ms, uint wake, uint flags);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr window, int how);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "CallWindowProcW")] static extern IntPtr CallWindowProc(IntPtr proc, IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll")] static extern IntPtr SetActiveWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(uint process);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint MapVirtualKeyEx(uint code, uint type, IntPtr layout);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int which);
    [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string text);
    [DllImport("user32.dll")] static extern bool SetMenuDefaultItem(IntPtr menu, uint item, uint byPosition);
    [DllImport("user32.dll")] static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr window, IntPtr rect);
    [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point at);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint what, ref IconData icon);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconEx(string file, int index, out IntPtr large, out IntPtr small, uint count);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetModuleFileName(IntPtr module, StringBuilder name, int max);
    [DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegGetValue(IntPtr key, string subKey, string value, uint flags, IntPtr type, StringBuilder data, ref int size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegSetKeyValue(IntPtr key, string subKey, string value, uint type, string data, int size);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegDeleteKeyValue(IntPtr key, string subKey, string value);
#else
    public static readonly bool Supported = false;
    public const string HiddenArg = "-tray";
    public static bool Running => false;
    public static bool Hidden => false;
    public static bool Held => false;
    public static bool Quitting => false;
    public static bool Shortcut { get; set; }
    public static bool StartsWithWindows { get => false; set { } }
    public static bool TakeHideRequest() => false;
    public static void Start(bool listen) { }
    public static void Stop() { }
    public static void Hide() { }
    public static void StartHidden() { }
    public static void Unhide() { }
    public static void Rest() { }
    public static void Tell(string title, string text) { }
    public static bool ShowOther(bool quietly) => false;
    public static void MendStart() { }
#endif
}
