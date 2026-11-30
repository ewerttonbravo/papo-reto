namespace PapoReto.Core.Tests;

public class DictationHistoryTests
{
    [Fact]
    public void HistoryListsTheNewestDictationFirst()
    {
        var history = new DictationHistory();
        history.Add("Bom dia.");
        history.Add("Boa tarde.");
        Assert.Equal(["Boa tarde.", "Bom dia."], history.Entries);
    }

    [Fact]
    public void EleventhDictationDropsTheOldest()
    {
        var history = new DictationHistory();
        for (var n = 1; n <= 11; n++) history.Add($"Ditado {n}");
        Assert.Equal(Enumerable.Range(2, 10).Reverse().Select(n => $"Ditado {n}"), history.Entries);
    }

    [Fact]
    public void TenDictationsAreAllKept()
    {
        var history = new DictationHistory();
        for (var n = 1; n <= 10; n++) history.Add($"Ditado {n}");
        Assert.Equal(Enumerable.Range(1, 10).Reverse().Select(n => $"Ditado {n}"), history.Entries);
    }

    [Fact]
    public void DictationUpTo35CharactersIsTheWholeTitle()
    {
        var text = new string('a', 35);
        Assert.Equal(text, DictationHistory.Title(text));
    }

    [Fact]
    public void LongerDictationIsCutAt35WithAnEllipsis() =>
        Assert.Equal(new string('a', 35) + "…", DictationHistory.Title(new string('a', 35) + "b"));

    [Fact]
    public void CutTitleDropsTheSpaceBeforeTheEllipsis() =>
        Assert.Equal(new string('a', 34) + "…", DictationHistory.Title(new string('a', 34) + " de vendas"));

    [Fact]
    public void CutTitleKeepsAnEmojiWhole() =>
        Assert.Equal(new string('a', 34) + "😀…", DictationHistory.Title(new string('a', 34) + "😀b"));
}
