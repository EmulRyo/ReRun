using ReRun.Services;

namespace ReRun.Tests;

public class CommandLineHelperTests
{
    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --flag value", "C:\\Program Files\\App\\app.exe", "--flag value")]
    [InlineData("\"C:\\Program Files\\App\\app.exe\"", "C:\\Program Files\\App\\app.exe", "")]
    [InlineData("C:\\Program Files\\App\\app.exe --x", "C:\\Program Files\\App\\app.exe", "--x")]
    [InlineData("app.exe -a -b", null, "-a -b")]
    [InlineData("", null, "")]
    [InlineData(null, null, "")]
    public void GetArguments(string? cmd, string? exe, string expected)
    {
        Assert.Equal(expected, CommandLineHelper.GetArguments(cmd, exe));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\Svc\\svc.exe\" /service", "C:\\Program Files\\Svc\\svc.exe")]
    [InlineData("C:\\Program Files\\Svc\\svc.exe /service", "C:\\Program Files\\Svc\\svc.exe")]
    [InlineData("C:\\Windows\\system32\\svchost.exe -k netsvcs -p", "C:\\Windows\\system32\\svchost.exe")]
    public void GetExecutable(string cmd, string expected)
    {
        Assert.Equal(expected, CommandLineHelper.GetExecutable(cmd));
    }
}
