using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

// Files and folders dropped on the app's window from Explorer. Unity has no API for that, so on Windows the window is
// told to accept drops and a hook on the main thread's message queue takes the WM_DROPFILES message out of it.
// Works in a build only: in the Editor the window belongs to the Editor.
public static class FileDrop
{
    // paths dropped since the reader last emptied the list; filled on the main thread, between frames
    public static readonly List<string> Dropped = new List<string>();

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    const int GetMessageHook = 3; // WH_GETMESSAGE
    const uint DropFiles = 0x233; // WM_DROPFILES

    [StructLayout(LayoutKind.Sequential)]
    struct Message
    {
        public IntPtr window;
        public uint id;
        public IntPtr wParam, lParam;
        public uint time;
        public int x, y;
    }

    delegate IntPtr HookProc(int code, IntPtr wParam, ref Message message);
    delegate bool WindowProc(IntPtr window, IntPtr lParam);

    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int kind, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, ref Message message);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, WindowProc proc, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("shell32.dll")] static extern void DragAcceptFiles(IntPtr window, bool accept);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint DragQueryFile(IntPtr drop, uint index, StringBuilder name, uint max);
    [DllImport("shell32.dll")] static extern void DragFinish(IntPtr drop);

    // the delegates are kept in fields so they are not collected while Windows can still call them
    static readonly HookProc onMessage = OnMessage;
    static readonly WindowProc onWindow = OnWindow;
    static IntPtr hook, window;

    // Call on the main thread, once the window exists.
    public static void Start()
    {
        if (hook != IntPtr.Zero) return;
        uint thread = GetCurrentThreadId();
        EnumThreadWindows(thread, onWindow, IntPtr.Zero);
        if (window == IntPtr.Zero) return;
        DragAcceptFiles(window, true);
        hook = SetWindowsHookEx(GetMessageHook, onMessage, IntPtr.Zero, thread);
    }

    public static void Stop()
    {
        if (hook == IntPtr.Zero) return;
        UnhookWindowsHookEx(hook);
        DragAcceptFiles(window, false);
        hook = window = IntPtr.Zero;
    }

    [AOT.MonoPInvokeCallback(typeof(WindowProc))]
    static bool OnWindow(IntPtr candidate, IntPtr lParam)
    {
        var name = new StringBuilder(64);
        GetClassName(candidate, name, name.Capacity);
        if (name.ToString() != "UnityWndClass") return true; // keep looking
        window = candidate;
        return false;
    }

    [AOT.MonoPInvokeCallback(typeof(HookProc))]
    static IntPtr OnMessage(int code, IntPtr wParam, ref Message message)
    {
        // code 0: a message is being read; wParam 1: it is being taken off the queue, not just looked at
        if (code == 0 && wParam == (IntPtr)1 && message.id == DropFiles)
        {
            uint count = DragQueryFile(message.wParam, uint.MaxValue, null, 0);
            for (uint i = 0; i < count; i++)
            {
                var name = new StringBuilder(1024);
                DragQueryFile(message.wParam, i, name, (uint)name.Capacity);
                Dropped.Add(name.ToString());
            }
            DragFinish(message.wParam);
        }
        return CallNextHookEx(hook, code, wParam, ref message);
    }
#else
    public static void Start() { }
    public static void Stop() { }
#endif
}
