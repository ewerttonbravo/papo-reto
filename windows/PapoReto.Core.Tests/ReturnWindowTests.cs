namespace PapoReto.Core.Tests;

public class ReturnWindowTests
{
    [Theory]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    [InlineData("NotifyIconOverflowWindow")]
    [InlineData("TopLevelWindowForOverflowXamlIsland")]
    public void TaskbarIsNotAReturnWindow(string className) => Assert.False(ReturnWindow.Accepts(className));

    [Theory]
    [InlineData("Windows.UI.Core.CoreWindow")]
    [InlineData("ControlCenterWindow")]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    public void StartSearchAndDesktopAreNotReturnWindows(string className) => Assert.False(ReturnWindow.Accepts(className));

    [Theory]
    [InlineData("Notepad")]
    [InlineData("Chrome_WidgetWin_1")]
    public void AppWindowIsAReturnWindow(string className) => Assert.True(ReturnWindow.Accepts(className));
}
