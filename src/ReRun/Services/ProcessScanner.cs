using System.Diagnostics;
using System.IO;
using ReRun.Models;

namespace ReRun.Services;

/// <summary>Groups user-session processes by executable and classifies them as apps or background processes.</summary>
public static class ProcessScanner
{
    public static string KeyFor(string exePath, string? aumid) =>
        string.IsNullOrEmpty(aumid) ? "exe:" + exePath.ToLowerInvariant() : "aumid:" + aumid.ToLowerInvariant();

    public static List<ScanItem> Scan(ProcessSnapshot snapshot)
    {
        int ownPid = Environment.ProcessId;
        int ownSession = Process.GetCurrentProcess().SessionId;
        var windows = WindowEnumerator.GetAppWindows();

        var candidates = snapshot.Processes
            .Where(p => p.Pid != ownPid && p.SessionId == ownSession && p.SessionId != 0 && !string.IsNullOrEmpty(p.ExePath))
            .GroupBy(p => KeyFor(p.ExePath!, p.Aumid));

        var items = new List<ScanItem>();
        var roots = new Dictionary<string, ProcInfo>();
        foreach (var group in candidates)
        {
            var procs = group.ToList();
            var first = procs[0];
            bool hasWindow = procs.Any(p => windows.ContainsKey(p.Pid));

            if (procs.Any(p => !SafetyFilter.IsProcessSafeToShow(p.Name, p.ExePath, hasWindow)))
                continue;

            var pidSet = procs.Select(p => p.Pid).ToHashSet();
            var root = procs
                .Where(p => !pidSet.Contains(p.ParentPid))
                .OrderBy(p => p.StartTime ?? DateTime.MaxValue)
                .FirstOrDefault() ?? first;
            roots[group.Key] = root;

            string exePath = first.ExePath!;
            items.Add(new ScanItem
            {
                Key = group.Key,
                Kind = hasWindow ? ItemKind.Application : ItemKind.BackgroundProcess,
                Name = GetDisplayName(exePath, first.Name),
                Description = exePath,
                ExePath = exePath,
                Arguments = CommandLineHelper.GetArguments(root.CommandLine, exePath),
                WorkingDirectory = Path.GetDirectoryName(exePath),
                Aumid = first.Aumid,
                Pids = procs.Select(p => p.Pid).ToList(),
                MemoryBytes = procs.Sum(p => p.WorkingSet),
                Icon = IconCache.Get(exePath),
            });
        }

        var shown = items.Select(i => i.Key).ToHashSet();
        var byPid = snapshot.Processes.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());
        foreach (var item in items)
            item.ParentKey = FindParentKey(roots[item.Key], byPid, shown);
        return items;
    }

    /// <summary>
    /// The key of the listed program whose process started <paramref name="root"/>, or null.
    /// Such a helper (a daemon, a renderer, a crash handler...) is started by that program with
    /// arguments and context of its own, so it should come back through it and not on its own.
    /// </summary>
    private static string? FindParentKey(ProcInfo root, Dictionary<int, ProcInfo> byPid, HashSet<string> shownKeys)
    {
        if (!byPid.TryGetValue(root.ParentPid, out var parent) || string.IsNullOrEmpty(parent.ExePath))
            return null;
        // The parent exited and its PID was reused by a newer process.
        if (parent.StartTime is { } ps && root.StartTime is { } rs && ps > rs)
            return null;
        string key = KeyFor(parent.ExePath, parent.Aumid);
        return shownKeys.Contains(key) ? key : null;
    }

    private static string GetDisplayName(string exePath, string processName)
    {
        try
        {
            var desc = FileVersionInfo.GetVersionInfo(exePath).FileDescription;
            if (!string.IsNullOrWhiteSpace(desc))
                return desc.Trim();
        }
        catch
        {
            // Ignore: fall back to the process name.
        }
        return processName;
    }
}
