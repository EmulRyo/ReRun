namespace ReRun.Services;

public static class CommandLineHelper
{
    /// <summary>
    /// Returns the arguments part of a full command line (everything after the executable).
    /// Handles quoted executables, unquoted executables containing spaces, and plain tokens.
    /// </summary>
    public static string GetArguments(string? commandLine, string? exePath)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
            return "";

        var cmd = commandLine.TrimStart();

        if (cmd.StartsWith('"'))
        {
            int close = cmd.IndexOf('"', 1);
            return close < 0 ? "" : cmd[(close + 1)..].Trim();
        }

        if (!string.IsNullOrEmpty(exePath) && cmd.StartsWith(exePath, StringComparison.OrdinalIgnoreCase))
            return cmd[exePath.Length..].Trim();

        int space = cmd.IndexOfAny([' ', '\t']);
        return space < 0 ? "" : cmd[(space + 1)..].Trim();
    }

    /// <summary>Extracts the executable path from a service ImagePath / PathName value.</summary>
    public static string? GetExecutable(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
            return null;

        var cmd = Environment.ExpandEnvironmentVariables(commandLine.Trim());
        if (cmd.StartsWith('"'))
        {
            int close = cmd.IndexOf('"', 1);
            return close < 0 ? cmd.Trim('"') : cmd[1..close];
        }

        int exe = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exe >= 0)
            return cmd[..(exe + 4)];

        int space = cmd.IndexOf(' ');
        return space < 0 ? cmd : cmd[..space];
    }
}
