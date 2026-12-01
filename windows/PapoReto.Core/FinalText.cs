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

    /// <summary>What goes to the cursor: a space before unless whitespace precedes it, a space after only before a
    /// letter or number. A field that cannot be read (null) gets one at the end, as in T19.</summary>
    public static string ToPaste(string text, TextAroundCursor? around)
    {
        if (around is null) return text + " ";
        var leading = around.Before is { } before && !Rune.IsWhiteSpace(before);
        var trailing = around.After is { } after && (Rune.IsLetter(after) || Rune.IsNumber(after));
        return (leading ? " " : "") + text + (trailing ? " " : "");
    }
}
