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
    // A closed window's handle can be reused by another app's window.
    uint lastProcess;

    public ForegroundWindow()
    {
        callback = (_, _, window, _, _, _, _) => Track(window);
        hook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, callback, 0, 0, WINEVENT_OUTOFCONTEXT);
        if (hook == IntPtr.Zero)
        {
            // Without it, the window active at launch would get every Recent paste.
            Log.Write("paste", "Foreground hook failed: a Recent click will only copy");
            return;
        }
        // The hook sees changes only, so the window active at launch counts too.
        Track(GetForegroundWindow());
    }

    /// <summary>False when there is no such window, it is gone, minimized or hidden (the paste would land unseen),
    /// or Windows refused the switch.</summary>
    public bool Restore()
    {
        if (last == IntPtr.Zero || !IsWindow(last) || !IsWindowVisible(last) || IsIconic(last)) return false;
        GetWindowThreadProcessId(last, out var process);
        if (process != lastProcess) return false;
        // Allowed: the menu click left this app in the foreground. Checked after, so the Ctrl+V never goes elsewhere.
        var restored = SetForegroundWindow(last) && GetForegroundWindow() == last;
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
        if (process == ownProcess || !ReturnWindow.Accepts(ClassOf(window))) return;
        last = window;
        lastProcess = process;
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
    static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);
}
