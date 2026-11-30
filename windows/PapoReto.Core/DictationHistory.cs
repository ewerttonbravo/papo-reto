namespace PapoReto.Core;

/// <summary>The latest dictations, newest first. Memory only (ADR-034): quitting the app clears it.</summary>
public sealed class DictationHistory
{
    public const int Limit = 10;
    readonly List<string> entries = [];

    public IReadOnlyList<string> Entries => entries;

    public void Add(string text)
    {
        entries.Insert(0, text);
        if (entries.Count > Limit) entries.RemoveAt(Limit);
    }

    /// <summary>The dictation's title in the Recent menu, short enough to keep the menu narrow.</summary>
    public static string Title(string text) => text.Length <= 35 ? text : text[..35].TrimEnd() + "…";
}
