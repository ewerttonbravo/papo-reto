namespace PapoReto.Core;

public static class ReturnWindow
{
    // The taskbar and the hidden icons' flyout take the focus when the tray menu opens; Start, search and Quick
    // Settings close when the tray is clicked, and the desktop has no text field.
    static readonly HashSet<string> Shell =
    [
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "Windows.UI.Core.CoreWindow", "ControlCenterWindow", "Progman", "WorkerW",
    ];

    /// <summary>Whether a Recent click may give the focus back to a window of this class before pasting.</summary>
    public static bool Accepts(string className) => !Shell.Contains(className);
}
