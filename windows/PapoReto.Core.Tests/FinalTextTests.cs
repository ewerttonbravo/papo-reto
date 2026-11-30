using System.Text;

namespace PapoReto.Core.Tests;

public class FinalTextTests
{
    [Fact]
    public void FinalTextTrimsTheEnds() =>
        Assert.Equal("Olá, mundo.", FinalText.Of(" \n Olá, mundo.\t\r\n"));

    [Theory]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void BlankTranscriptionHasNoFinalText(string transcription) =>
        Assert.Null(FinalText.Of(transcription));

    [Fact]
    public void PastedDictationEndsWithOneSpace() =>
        Assert.Equal("Bom dia, pessoal. ", FinalText.ToPaste("Bom dia, pessoal.", null));

    [Fact]
    public void DictationAfterACharacterStartsWithASpace() =>
        Assert.Equal(" Texto", FinalText.ToPaste("Texto", Around(".", null)));

    [Theory]
    [InlineData(" ")]
    [InlineData("\n")]
    [InlineData("\t")]
    [InlineData(null)]
    public void DictationAfterWhitespaceOrAtTheStartHasNoSpace(string? before) =>
        Assert.Equal("Texto", FinalText.ToPaste("Texto", Around(before, null)));

    [Theory]
    [InlineData("m")]
    [InlineData("É")]
    [InlineData("7")]
    public void DictationBeforeALetterOrNumberEndsWithASpace(string after) =>
        Assert.Equal("Texto ", FinalText.ToPaste("Texto", Around(null, after)));

    [Theory]
    [InlineData(" ")]
    [InlineData("\n")]
    [InlineData(",")]
    [InlineData(".")]
    [InlineData(null)]
    public void DictationBeforeWhitespacePunctuationOrTheEndHasNoTrailingSpace(string? after) =>
        Assert.Equal("Texto", FinalText.ToPaste("Texto", Around(null, after)));

    [Fact]
    public void DictationBetweenTwoWordsHasASpaceOnEachSide() =>
        Assert.Equal(" Texto ", FinalText.ToPaste("Texto", Around("a", "m")));

    // InlineData cannot hold a Rune: each side comes as a one-character string.
    static TextAroundCursor Around(string? before, string? after) => new(RuneOf(before), RuneOf(after));

    static Rune? RuneOf(string? text) => text is null ? null : Rune.GetRuneAt(text, 0);
}
