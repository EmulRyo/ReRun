using System.IO;
using Microsoft.Win32;

namespace ReRun.Services;

/// <summary>
/// Finds the arguments a program is given when Windows starts it at sign-in (Run registry keys
/// and Startup folders). Tray programs usually get a flag there, such as --minimized or -silent,
/// that keeps their window hidden; without it they assume the user opened them and show it.
/// </summary>
public static class AutostartLookup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunKey32 = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>The autostart arguments for <paramref name="exePath"/>, or null if it has none.</summary>
    public static string? FindArguments(string exePath)
    {
        try
        {
            return Match(EnumerateEntries(), exePath);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>First non-empty arguments of an entry whose executable is <paramref name="exePath"/>.</summary>
    public static string? Match(IEnumerable<(string? Exe, string? Args)> entries, string exePath)
    {
        string target = Normalize(exePath);
        foreach (var (exe, args) in entries)
        {
            if (string.IsNullOrWhiteSpace(exe) || string.IsNullOrWhiteSpace(args))
                continue;
            if (string.Equals(Normalize(exe), target, StringComparison.OrdinalIgnoreCase))
                return args.Trim();
        }
        return null;
    }

    /// <summary>Splits a Run value such as <c>"C:\App\app.exe" --minimized</c> into executable and arguments.</summary>
    public static (string? Exe, string? Args) ParseRunValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return (null, null);
        string expanded = Environment.ExpandEnvironmentVariables(value.Trim());
        string? exe = CommandLineHelper.GetExecutable(expanded);
        return (exe, CommandLineHelper.GetArguments(expanded, exe));
    }

    private static IEnumerable<(string? Exe, string? Args)> EnumerateEntries()
    {
        foreach (var value in RunValues(Registry.CurrentUser, RunKey))
            yield return ParseRunValue(value);
        foreach (var value in RunValues(Registry.LocalMachine, RunKey))
            yield return ParseRunValue(value);
        foreach (var value in RunValues(Registry.LocalMachine, RunKey32))
            yield return ParseRunValue(value);

        foreach (var folder in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup })
        {
            foreach (var shortcut in Shortcuts(Environment.GetFolderPath(folder)))
                yield return shortcut;
        }
    }

    private static List<string> RunValues(RegistryKey root, string path)
    {
        var values = new List<string>();
        try
        {
            using var key = root.OpenSubKey(path);
            if (key is null) return values;
            foreach (var name in key.GetValueNames())
            {
                if (key.GetValue(name) is string s)
                    values.Add(s);
            }
        }
        catch
        {
            // Ignore keys we cannot read.
        }
        return values;
    }

    private static List<(string? Exe, string? Args)> Shortcuts(string folder)
    {
        var result = new List<(string?, string?)>();
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return result;

        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
            return result;

        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            foreach (var lnk in Directory.EnumerateFiles(folder, "*.lnk"))
            {
                try
                {
                    dynamic sc = shell.CreateShortcut(lnk);
                    result.Add(((string)sc.TargetPath, (string)sc.Arguments));
                }
                catch
                {
                    // Ignore broken shortcuts.
                }
            }
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
        return result;
    }

    private static string Normalize(string path)
    {
        try { return Path.GetFullPath(path.Trim().Trim('"')); }
        catch { return path.Trim().Trim('"'); }
    }
}
