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
}
