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
}
