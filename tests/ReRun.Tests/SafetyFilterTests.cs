using ReRun.Services;

namespace ReRun.Tests;

public class SafetyFilterTests
{
    private static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    [Theory]
    [InlineData("lsass")]
    [InlineData("csrss.exe")]
    [InlineData("svchost")]
    [InlineData("explorer")]
    [InlineData("dwm")]
    [InlineData("MsMpEng")]
    [InlineData("winlogon")]
    public void CriticalProcesses_AreHidden(string name)
    {
        Assert.False(SafetyFilter.IsProcessSafeToShow(name, @"C:\Somewhere\" + name, hasWindow: true));
    }

    [Fact]
    public void ThirdPartyApp_IsShown()
    {
        Assert.True(SafetyFilter.IsProcessSafeToShow("chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", hasWindow: true));
        Assert.True(SafetyFilter.IsProcessSafeToShow("OneDrive", @"C:\Users\x\AppData\Local\Microsoft\OneDrive\OneDrive.exe", hasWindow: false));
    }

    [Fact]
    public void WindowsBinaryWithoutWindow_IsHidden_ButWithWindow_IsShown()
    {
        string notepad = Path.Combine(Win, "notepad.exe");
        Assert.False(SafetyFilter.IsProcessSafeToShow("notepad", notepad, hasWindow: false));
        Assert.True(SafetyFilter.IsProcessSafeToShow("notepad", notepad, hasWindow: true));
    }

    [Fact]
    public void SystemApps_AreHidden()
    {
        string path = Path.Combine(Win, @"SystemApps\Foo\Foo.exe");
        Assert.False(SafetyFilter.IsProcessSafeToShow("Foo", path, hasWindow: true));
    }

    [Fact]
    public void ProcessWithoutPath_IsHidden()
    {
        Assert.False(SafetyFilter.IsProcessSafeToShow("Something", null, hasWindow: true));
    }

    [Theory]
    [InlineData("RpcSs")]
    [InlineData("Winmgmt")]
    [InlineData("Audiosrv")]
    [InlineData("WinDefend")]
    public void CriticalServices_AreHidden(string name)
    {
        Assert.False(SafetyFilter.IsServiceSafeToShow(name, @"C:\Program Files\Fake\fake.exe"));
    }

    [Fact]
    public void PerUserServices_AreHidden()
    {
        Assert.False(SafetyFilter.IsServiceSafeToShow("CDPUserSvc_4a1b2c", @"C:\Program Files\x.exe"));
    }

    [Fact]
    public void CuratedWindowsService_IsShown()
    {
        Assert.True(SafetyFilter.IsServiceSafeToShow("Spooler", Path.Combine(Win, @"System32\spoolsv.exe")));
    }

    [Fact]
    public void UnknownWindowsService_IsHidden_ThirdPartyService_IsShown()
    {
        Assert.False(SafetyFilter.IsServiceSafeToShow("SomeWinSvc", Path.Combine(Win, @"System32\svchost.exe") + " -k netsvcs"));
        Assert.True(SafetyFilter.IsServiceSafeToShow("SteamClientService", "\"C:\\Program Files (x86)\\Common Files\\Steam\\steamservice.exe\" /RunAsService"));
    }

    [Fact]
    public void DefenderBinaries_AreHidden()
    {
        string pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        string helper = Path.Combine(pd, @"Microsoft\Windows Defender\Platform\4.18.1-0\SomeNewHelper.exe");
        Assert.False(SafetyFilter.IsProcessSafeToShow("SomeNewHelper", helper, hasWindow: false));
        Assert.False(SafetyFilter.IsServiceSafeToShow("SomeDefenderSvc", "\"" + helper + "\""));
    }
}
