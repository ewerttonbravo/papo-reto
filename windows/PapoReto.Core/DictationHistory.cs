using System.Globalization;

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
    // Counted in characters as the user sees them, like the Swift original, so an emoji is never split.
    public static string Title(string text)
    {
        var characters = new StringInfo(text);
        return characters.LengthInTextElements <= 35 ? text : characters.SubstringByTextElements(0, 35).TrimEnd() + "…";
    }
}
