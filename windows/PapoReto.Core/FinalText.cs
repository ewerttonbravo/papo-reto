using System.Text;

namespace PapoReto.Core;

/// <summary>The characters next to the cursor in the focused field: null before at its start, null after at its end
/// or when that side does not answer. Runes, so an emoji counts whole.</summary>
public sealed record TextAroundCursor(Rune? Before, Rune? After);

public static class FinalText
{
    /// <summary>The text that goes to the user; null means there is nothing to deliver.</summary>
    public static string? Of(string transcription)
    {
        var text = transcription.Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>What goes to the cursor: a space before unless whitespace precedes it.</summary>
    public static string ToPaste(string text, TextAroundCursor? around)
    {
        var leading = around?.Before is { } before && !Rune.IsWhiteSpace(before);
        return (leading ? " " : "") + text;
    }
}
