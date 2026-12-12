#Requires -Version 7.0
<#
.SYNOPSIS
Checks the tray mode of a build of Stratagym from outside (Assets/Scripts/Tray.cs, DECISIONS.md
D-025): starts the build, drives it with Win32 calls and simulated key presses, and prints what
it finds, one line "OK" or "FAIL" per check.

.DESCRIPTION
    pwsh tools\tray-check.ps1 -Exe <build>\Stratagym.exe
        the icon, closing the window, the shortcut there and back, a second start, a click on
        the icon, a show while another program is typed in, Quit (about 1 min)
    pwsh tools\tray-check.ps1 -Exe <build>\Stratagym.exe -Steps hiddenstart,quit [-Busy]
        a start by Windows (-tray): the window must never be seen, and the keyboard must be back
        where it was at once; -Busy types into Notepad first (about 30 s)

The checks of the app itself (-selftest, -shots) have no tray, so this is the only check of it.
It needs the desktop: windows of Stratagym and of Notepad come up, and the shortcut is pressed
for real, into a Notepad of the check's own. Do not use the PC while it runs. It refuses to
start while a Stratagym is in the tray. The run uses the registry key of the player's own copy
(CLAUDE.md, "Build and verify"): export the key before and put it back afterwards.

What it cannot check: the shortcut with Helldivers 2 in front, a game run as administrator,
and how the icon, its menu and its note look.

.PARAMETER Exe
The build to check. Not the one in Builds\ while the player's own copy runs from there.
.PARAMETER Log
Where the app writes its log; the lines of the tray are printed at the end.
.PARAMETER Steps
close, shortcut, second, icon, nofocus, quit (the default: all of these), or hiddenstart.
.PARAMETER Shots
A folder for half-size pictures of the window at some of the steps.
.PARAMETER AppArgs
More arguments for the app.
.PARAMETER Busy
With hiddenstart: Notepad is in front and typed in when the app starts.
#>
param(
    [Parameter(Mandatory)][string]$Exe,
    [string]$Log = (Join-Path $env:TEMP 'stratagym-tray-check.log'),
    [string[]]$Steps = @('close', 'shortcut', 'second', 'icon', 'nofocus', 'quit'),
    [string]$Shots = '',
    [string[]]$AppArgs = @(),
    [switch]$Busy
)
$Steps = @($Steps | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ }) # "a,b" of pwsh -File too

Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class W
{
    public delegate bool EnumProc(IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr w, uint m, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr w, int index);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr w, out RECT r);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int l, t, r, b; }

    public static IntPtr Find(uint pid, string cls)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((w, l) =>
        {
            uint p; GetWindowThreadProcessId(w, out p);
            if (p != pid) return true;
            var s = new StringBuilder(64); GetClassName(w, s, 64);
            if (s.ToString() != cls) return true;
            found = w; return false;
        }, IntPtr.Zero);
        return found;
    }
    public static string Describe(IntPtr w)
    {
        if (w == IntPtr.Zero) return "(none)";
        uint p; GetWindowThreadProcessId(w, out p);
        var c = new StringBuilder(64); GetClassName(w, c, 64);
        string name = "?";
        try { name = System.Diagnostics.Process.GetProcessById((int)p).ProcessName; } catch { }
        return name + " [" + c + "]";
    }
    public static void Key(byte vk, byte scan, bool down) { keybd_event(vk, scan, down ? 0u : 2u, UIntPtr.Zero); }
    public static bool Topmost(IntPtr w) { return (GetWindowLong(w, -20) & 8) != 0; }
}
"@

$results = New-Object System.Collections.Generic.List[string]
function Say($ok, $what) { $line = ($(if ($ok) { 'OK   ' } else { 'FAIL ' })) + $what; $results.Add($line); Write-Host $line }
function Note($what) { $results.Add('     ' + $what); Write-Host "     $what" }
function WaitFor([scriptblock]$test, $ms = 5000) { $until = (Get-Date).AddMilliseconds($ms); while ((Get-Date) -lt $until) { if (& $test) { return $true }; Start-Sleep -Milliseconds 50 }; return [bool](& $test) }
function Front($proc) { (New-Object -ComObject WScript.Shell).AppActivate($proc.Id) | Out-Null; Start-Sleep -Milliseconds 400 }
function Cpu($proc, $seconds) { $proc.Refresh(); $a = $proc.TotalProcessorTime; Start-Sleep -Seconds $seconds; $proc.Refresh(); return [math]::Round(($proc.TotalProcessorTime - $a).TotalMilliseconds / ($seconds * 10), 2) }
function Mem($proc) { $proc.Refresh(); return "private $([math]::Round($proc.PrivateMemorySize64 / 1MB)) MB, working set $([math]::Round($proc.WorkingSet64 / 1MB)) MB" }
function Shortcut {
    # Ctrl + Alt held, then W S D A W: up, down, right, left, up
    [W]::Key(0x11, 0x1D, $true); [W]::Key(0x12, 0x38, $true); Start-Sleep -Milliseconds 120
    foreach ($k in @(@(0x57, 0x11), @(0x53, 0x1F), @(0x44, 0x20), @(0x41, 0x1E), @(0x57, 0x11))) {
        [W]::Key($k[0], $k[1], $true); Start-Sleep -Milliseconds 60; [W]::Key($k[0], $k[1], $false); Start-Sleep -Milliseconds 70
    }
    Start-Sleep -Milliseconds 100
    [W]::Key(0x12, 0x38, $false); [W]::Key(0x11, 0x1D, $false)
}
function LogHas($text) { (Test-Path $Log) -and [bool](Select-String -Path $Log -SimpleMatch $text -Quiet) }
function Picture($window, $name) {
    if (-not $Shots) { return }
    Add-Type -AssemblyName System.Drawing
    $r = New-Object W+RECT; [W]::GetWindowRect($window, [ref]$r) | Out-Null
    $w = $r.r - $r.l; $h = $r.b - $r.t
    if ($w -le 0 -or $h -le 0) { return }
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.l, $r.t, 0, 0, $bmp.Size); $g.Dispose()
    $small = New-Object System.Drawing.Bitmap $bmp, ([int]($w / 2)), ([int]($h / 2))
    $small.Save((Join-Path $Shots "$name.png")); $bmp.Dispose(); $small.Dispose()
}

if ([W]::FindWindow('StratagymTray', $null) -ne [IntPtr]::Zero) { Write-Host 'A copy of Stratagym is in the tray already: quit it first.'; exit 2 }
if (Test-Path $Log) { Remove-Item $Log }

$hiddenStart = $Steps -contains 'hiddenstart'
$startArgs = @('-logFile', $Log) + $AppArgs; if ($hiddenStart) { $startArgs = @('-tray') + $startArgs }
if ($Busy) {
    $busyPad = Start-Process notepad -PassThru; Start-Sleep -Milliseconds 1200; Front $busyPad
    foreach ($i in 1..3) { [W]::Key(0x58, 0x2D, $true); Start-Sleep -Milliseconds 40; [W]::Key(0x58, 0x2D, $false); Start-Sleep -Milliseconds 60 }
    Note "in front before the start: $([W]::Describe([W]::GetForegroundWindow()))"
}
$proc = Start-Process $Exe -ArgumentList $startArgs -PassThru
$unity = [IntPtr]::Zero

if ($hiddenStart) {
    # watch the window from the first moment: was it ever seen?
    $seen = 0; $first = $null; $focus = 0; $looks = 0; $foundAt = $null; $watch = [Diagnostics.Stopwatch]::StartNew()
    $before = [W]::GetForegroundWindow()
    while ($watch.ElapsedMilliseconds -lt 12000) {
        if ($unity -eq [IntPtr]::Zero) { $unity = [W]::Find($proc.Id, 'UnityWndClass'); if ($unity -ne [IntPtr]::Zero) { $foundAt = $watch.ElapsedMilliseconds } }
        if ($unity -ne [IntPtr]::Zero) {
            $looks++
            if ([W]::IsWindowVisible($unity)) { $seen++; if ($null -eq $first) { $first = $watch.ElapsedMilliseconds } }
            if ([W]::GetForegroundWindow() -eq $unity) { $focus++ }
        }
        Start-Sleep -Milliseconds 2
    }
    Note "the window exists from $foundAt ms on, looked at $looks times"
    Say ($seen -eq 0) "a start with -tray never shows the window (seen in $seen looks, first at $first ms)"
    Say ($focus -le 2 -and [W]::GetForegroundWindow() -ne $unity) "and the hidden window has the keyboard for a moment at most (had it in $focus of the looks, about 16 ms apart; in front before: $([W]::Describe($before)), after: $([W]::Describe([W]::GetForegroundWindow())))"
    Say (LogHas 'Tray: on') 'the icon is up'
    Say (LogHas 'Tray: hidden') 'the app went to the tray by itself'
    Say (LogHas 'Own sounds') 'the app got through its start while hidden'
    Note "hidden after start: CPU $(Cpu $proc 5)% of one core, $(Mem $proc)"
    $tray = [W]::Find($proc.Id, 'StratagymTray')
    [W]::PostMessage($tray, 0x8002, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Say (WaitFor { [W]::IsWindowVisible($unity) }) 'asked to show itself, the window comes up'
    Front $proc; Start-Sleep -Seconds 2
    Picture $unity 'hiddenstart-shown'
    Note "shown: $(Mem $proc)"
}
else {
    WaitFor { $script:unity = [W]::Find($proc.Id, 'UnityWndClass'); $unity -ne [IntPtr]::Zero -and [W]::IsWindowVisible($unity) } 15000 | Out-Null
    Front $proc
    Say (WaitFor { LogHas 'Tray: on' } 15000) 'the icon is up'
    Start-Sleep -Seconds 9 # the music is read
    Note "in front, music read: CPU $(Cpu $proc 3)% of one core, $(Mem $proc)"
}
$tray = [W]::Find($proc.Id, 'StratagymTray')
Say ($tray -ne [IntPtr]::Zero) 'the tray window is there'

if ($Steps -contains 'close') {
    [W]::PostMessage($unity, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Say (WaitFor { -not [W]::IsWindowVisible($unity) }) 'closing the window hides it'
    Start-Sleep -Seconds 2
    Say (-not $proc.HasExited) 'and the app keeps running'
    Note "hidden: CPU $(Cpu $proc 5)% of one core, $(Mem $proc)"
}

if ($Steps -contains 'shortcut') {
    # a window of the check's own takes the presses, not whatever is on the screen
    $pad = Start-Process notepad -PassThru; Start-Sleep -Milliseconds 1200; Front $pad
    $front = [W]::GetForegroundWindow()
    Note "in front before the shortcut: $([W]::Describe($front))"
    if ([W]::Describe($front) -notlike 'notepad*' -and [W]::Describe($front) -notlike 'Notepad*') { Say $false 'Notepad did not get the focus: the shortcut is not pressed into another program' }
    else {
        Shortcut
        Say (WaitFor { [W]::IsWindowVisible($unity) } 2000) 'the shortcut shows the window'
        Say (WaitFor { [W]::GetForegroundWindow() -eq $unity } 2000) "and gives it the focus (in front: $([W]::Describe([W]::GetForegroundWindow())))"
        Start-Sleep -Seconds 3
        Picture $unity 'shortcut-shown'
        Note "shown again: CPU $(Cpu $proc 3)% of one core, $(Mem $proc)"
        Say (LogHas 'Tray: shown by the shortcut') 'the log says so'
        Shortcut
        Say (WaitFor { -not [W]::IsWindowVisible($unity) } 2000) 'the shortcut again hides the window'
        Start-Sleep -Milliseconds 500
        Say ([W]::GetForegroundWindow() -eq $front) "and what was in front before has the focus back (in front: $([W]::Describe([W]::GetForegroundWindow())))"
    }
    if (-not $pad.HasExited) { $pad.Kill() }
    Get-Process notepad -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -gt (Get-Date).AddMinutes(-1) } | ForEach-Object { $_.Kill() }
}

if ($Steps -contains 'second') {
    if ([W]::IsWindowVisible($unity)) { [W]::PostMessage($unity, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; WaitFor { -not [W]::IsWindowVisible($unity) } | Out-Null }
    $second = Start-Process $Exe -ArgumentList '-logFile', ($Log + '.second') -PassThru
    Say ($second.WaitForExit(8000)) 'a second start of the app ends by itself'
    Say (WaitFor { [W]::IsWindowVisible($unity) } 3000) 'and the first one shows its window'
    Start-Sleep -Milliseconds 800
    Note "in front: $([W]::Describe([W]::GetForegroundWindow())), window kept on top: $([W]::Topmost($unity))"
    Picture $unity 'second-start-shown'
    if (-not $second.HasExited) { $second.Kill() }
}

if ($Steps -contains 'icon') {
    if ([W]::IsWindowVisible($unity)) { [W]::PostMessage($unity, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; WaitFor { -not [W]::IsWindowVisible($unity) } | Out-Null }
    [W]::PostMessage($tray, 0x8001, [IntPtr]1, [IntPtr]0x202) | Out-Null # what a click on the icon sends
    Say (WaitFor { [W]::IsWindowVisible($unity) } 3000) 'a click on the icon shows the window'
    Start-Sleep -Milliseconds 800
    Note "in front: $([W]::Describe([W]::GetForegroundWindow())), window kept on top: $([W]::Topmost($unity))"
    Picture $unity 'icon-shown-without-focus'
    Front $proc; Start-Sleep -Seconds 1
    Say (-not [W]::Topmost($unity)) 'once it has the focus it is an ordinary window again'
    Picture $unity 'icon-shown-in-front'
}

if ($Steps -contains 'nofocus') {
    # shown while another program has the player's attention and Windows refuses the focus: the window has to be seen anyway
    if ([W]::IsWindowVisible($unity)) { [W]::PostMessage($unity, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; WaitFor { -not [W]::IsWindowVisible($unity) } | Out-Null }
    $pad = Start-Process notepad -PassThru; Start-Sleep -Milliseconds 1200; Front $pad
    [W]::Key(0x58, 0x2D, $true); Start-Sleep -Milliseconds 40; [W]::Key(0x58, 0x2D, $false); Start-Sleep -Milliseconds 300
    [W]::PostMessage($tray, 0x8002, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Say (WaitFor { [W]::IsWindowVisible($unity) } 3000) 'asked to show itself while Notepad is typed in, the window comes up'
    Start-Sleep -Milliseconds 1500
    Note "in front: $([W]::Describe([W]::GetForegroundWindow())), window kept on top: $([W]::Topmost($unity))"
    Picture $unity 'shown-without-focus'
    Front $proc; Start-Sleep -Seconds 1
    Say ([W]::GetForegroundWindow() -eq $unity -and -not [W]::Topmost($unity)) 'given the focus, it is an ordinary window again'
    Picture $unity 'shown-then-focused'
    Get-Process notepad -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -gt (Get-Date).AddMinutes(-1) } | ForEach-Object { $_.Kill() }
}

if ($Busy) { Get-Process notepad -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -gt (Get-Date).AddMinutes(-2) } | ForEach-Object { $_.Kill() } }

if ($Steps -contains 'quit') {
    if ([W]::IsWindowVisible($unity)) { [W]::PostMessage($unity, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null; WaitFor { -not [W]::IsWindowVisible($unity) } | Out-Null }
    Start-Sleep -Seconds 1
    # what Quit in the icon's menu does: the app is told that it is to end, then its window is closed
    [W]::PostMessage($tray, 0x11, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Start-Sleep -Milliseconds 200
    [W]::PostMessage($unity, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    Say ($proc.WaitForExit(8000)) 'told to quit while hidden, the app ends'
    Say ([W]::FindWindow('StratagymTray', $null) -eq [IntPtr]::Zero) 'and its tray window is gone'
}

if (-not $proc.HasExited) {
    Note 'the app was still running at the end of the check: closing it'
    [W]::PostMessage($tray, 0x11, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    $proc.CloseMainWindow() | Out-Null
    [W]::PostMessage($unity, 0x10, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
    if (-not $proc.WaitForExit(6000)) { $proc.Kill(); Note 'it had to be killed' }
}
'--- log lines'
Select-String -Path $Log -Pattern '^Tray:|^Music:|Exception|^Error|NullReference|Own sounds:' | ForEach-Object { $_.Line } | Select-Object -First 60
