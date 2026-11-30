using System.Runtime.InteropServices;
using System.Text;
using PapoReto.Core;

namespace PapoReto;

/// <summary>The last window of another app that had the focus: opening the tray menu takes it away, and a Recent click
/// gives it back before pasting. Event-driven, on the UI thread, whose message loop delivers the hook's calls.</summary>
sealed class ForegroundWindow : IDisposable
{
    const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0;
    readonly uint ownProcess = (uint)Environment.ProcessId;
    // A field: the hook calls it until Dispose, and a collected delegate would crash the app.
    readonly WinEventProc callback;
    readonly IntPtr hook;
    IntPtr last;

    public ForegroundWindow()
    {
        callback = (_, _, window, _, _, _, _) => Track(window);
        hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, callback, 0, 0, WINEVENT_OUTOFCONTEXT);
        if (hook == IntPtr.Zero) Log.Write("paste", "Foreground hook failed: a Recent click will only copy");
        // The hook sees changes only, so the window active at launch counts too.
        Track(GetForegroundWindow());
    }

    /// <summary>False when there is no such window, it is gone, or Windows refused the switch.</summary>
    public bool Restore()
    {
        if (last == IntPtr.Zero || !IsWindow(last)) return false;
        // Allowed: the menu click left this app in the foreground.
        var restored = SetForegroundWindow(last);
        // The class only: a window's title can carry what the user is writing.
        Log.Write("paste", $"Focus back to {ClassOf(last)}: {restored}");
        return restored;
    }

    public void Dispose()
    {
        if (hook != IntPtr.Zero) UnhookWinEvent(hook);
    }

    void Track(IntPtr window)
    {
        if (window == IntPtr.Zero) return;
        GetWindowThreadProcessId(window, out var process);
        if (process != ownProcess && ReturnWindow.Accepts(ClassOf(window))) last = window;
    }

    static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    delegate void WinEventProc(IntPtr hook, uint e, IntPtr window, int obj, int child, uint thread, uint time);

    [DllImport("user32.dll")]
    static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    static extern bool UnhookWinEvent(IntPtr hook);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
}
