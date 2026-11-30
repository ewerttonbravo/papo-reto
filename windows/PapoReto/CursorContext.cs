using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using PapoReto.Core;

namespace PapoReto;

/// <summary>The characters on each side of the cursor of the focused field, read over UI Automation: one per side,
/// held only until the paste. Null when the field does not answer in time, is a password or shows no text.</summary>
static class CursorContext
{
    // The whole read, not each call; a responsive app answers in a few ms.
    const int TimeoutMs = 100;
    const int TextPatternId = 10014, IsPasswordPropertyId = 30019, Start = 0, End = 1, Character = 0;

    static Task<IUIAutomation>? automation;

    /// <summary>At launch, so the first dictation does not pay for loading UI Automation. A pool thread is MTA, as
    /// a UIA client should be.</summary>
    public static void Load() => automation = Task.Run(() => (IUIAutomation)new CUIAutomation8());

    public static TextAroundCursor? Read()
    {
        var clock = Stopwatch.StartNew();
        TextAroundCursor? around = null;
        try
        {
            // A thread of its own: one left waiting on a hung app until UIA gives up cannot starve the pool.
            var read = Task.Factory.StartNew(() => ReadNow(automation!.Result), TaskCreationOptions.LongRunning);
            if (read.Wait(TimeoutMs)) around = read.Result;
        }
        catch (Exception)
        {
            // Any failure reads as a field that does not answer.
        }
        // Never the characters: they are what the user is writing.
        Log.Write("cursor", $"Text around cursor {(around is null ? "unknown" : "known")} in {clock.ElapsedMilliseconds} ms");
        return around;
    }

    static TextAroundCursor? ReadNow(IUIAutomation automation)
    {
        var field = automation.GetFocusedElement();
        // A password field answers with its mask, which would put a space into the password.
        if (field.GetCurrentPropertyValue(IsPasswordPropertyId) is true) return null;
        if (field.GetCurrentPattern(TextPatternId) is not IUIAutomationTextPattern pattern) return null;
        var selections = pattern.GetSelection();
        // Several carets get the same paste, but the spacing would fit only one of them.
        if (selections.Length != 1) return null;
        // The paste replaces the selection, so what the text will touch lies outside it.
        var selection = selections.GetElement(0);
        var before = Outside(selection, Start, -1);
        var after = Outside(selection, End, 1);
        // An empty field, or one with an empty stand-in for its text: both get the trailing space of T19.
        if (before is null && after is null) return null;
        return new TextAroundCursor(before?.EnumerateRunes().Last(), after?.EnumerateRunes().First());
    }

    /// <summary>The character just outside one end of the selection; null at the edge of the field or where the field
    /// gives no text, such as an embedded image.</summary>
    static string? Outside(IUIAutomationTextRange selection, int end, int step)
    {
        var range = selection.Clone();
        range.MoveEndpointByRange(end == Start ? End : Start, selection, end);
        if (range.MoveEndpointByUnit(end, Character, step) == 0) return null;
        // Two UTF-16 units, so an emoji comes whole.
        var text = range.GetText(2);
        return text.Length > 0 ? text : null;
    }

    // The vtables of UIAutomationClient.h, in order; a Skip is a method this class never calls. CUIAutomation8: with
    // the older CUIAutomation, Notepad's Edit had no TextPattern on the notebook (W15 smoke test).
    [ComImport, Guid("e22ad333-b25f-460c-83d0-0581107395c9")]
    class CUIAutomation8;

    [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomation
    {
        void Skip1(); void Skip2(); void Skip3(); void Skip4(); void Skip5();
        IUIAutomationElement GetFocusedElement();
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationElement
    {
        void Skip1(); void Skip2(); void Skip3(); void Skip4(); void Skip5(); void Skip6(); void Skip7();
        [return: MarshalAs(UnmanagedType.Struct)] object GetCurrentPropertyValue(int propertyId);
        void Skip9(); void Skip10(); void Skip11(); void Skip12(); void Skip13();
        [return: MarshalAs(UnmanagedType.IUnknown)] object GetCurrentPattern(int patternId);
    }

    [ComImport, Guid("32eba289-3583-42c9-9c59-3b6d9a1e9b6a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationTextPattern
    {
        void Skip1(); void Skip2();
        IUIAutomationTextRangeArray GetSelection();
    }

    [ComImport, Guid("ce4ae76a-e717-4c98-81ea-47371d028eb6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationTextRangeArray
    {
        int Length { get; }
        IUIAutomationTextRange GetElement(int index);
    }

    [ComImport, Guid("a543cc6a-f4ae-494b-8239-c814481187a8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationTextRange
    {
        IUIAutomationTextRange Clone();
        void Skip2(); void Skip3(); void Skip4(); void Skip5(); void Skip6(); void Skip7(); void Skip8(); void Skip9();
        [return: MarshalAs(UnmanagedType.BStr)] string GetText(int maxLength);
        void Skip11();
        int MoveEndpointByUnit(int endpoint, int unit, int count);
        void MoveEndpointByRange(int endpoint, IUIAutomationTextRange source, int sourceEndpoint);
    }
}
