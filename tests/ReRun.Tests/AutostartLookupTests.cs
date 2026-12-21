using ReRun.Models;
using ReRun.Services;

namespace ReRun.Tests;

public class AutostartLookupTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --minimized", "C:\\Program Files\\App\\app.exe", "--minimized")]
    [InlineData("C:\\Tools\\tray.exe /background /silent", "C:\\Tools\\tray.exe", "/background /silent")]
    [InlineData("\"C:\\Program Files\\App\\app.exe\"", "C:\\Program Files\\App\\app.exe", "")]
    public void ParseRunValue(string value, string exe, string args)
    {
        var (parsedExe, parsedArgs) = AutostartLookup.ParseRunValue(value);
        Assert.Equal(exe, parsedExe);
        Assert.Equal(args, parsedArgs);
    }

    [Fact]
    public void Match_FindsArgumentsForTheSameExecutable_IgnoringCase()
    {
        var entries = new (string?, string?)[]
        {
            ("C:\\Other\\other.exe", "-x"),
            ("C:\\App\\App.exe", ""),
            ("c:\\app\\app.exe", "--start-minimized"),
        };

        Assert.Equal("--start-minimized", AutostartLookup.Match(entries, "C:\\App\\app.exe"));
        Assert.Null(AutostartLookup.Match(entries, "C:\\Missing\\missing.exe"));
    }

    [Theory]
    [InlineData(ItemKind.Application, false, false)]
    [InlineData(ItemKind.Application, true, true)]
    [InlineData(ItemKind.BackgroundProcess, false, true)]
    [InlineData(ItemKind.Service, true, false)]
    public void StartQuietly(ItemKind kind, bool wasMinimized, bool expected)
    {
        var item = new ClosedItem { Kind = kind, WasMinimized = wasMinimized };
        Assert.Equal(expected, item.StartQuietly);
    }
}
