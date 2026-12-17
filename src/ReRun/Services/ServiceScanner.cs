using System.Management;
using ReRun.Models;

namespace ReRun.Services;

/// <summary>Lists running Windows services that can be stopped safely.</summary>
public static class ServiceScanner
{
    public static string KeyFor(string serviceName) => "svc:" + serviceName.ToLowerInvariant();

    public static List<ScanItem> Scan(ProcessSnapshot snapshot)
    {
        var rows = new List<(string Name, string DisplayName, string? Path, int Pid, string? Description)>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT Name, DisplayName, PathName, ProcessId, Description, AcceptStop FROM Win32_Service WHERE State = 'Running'");
            using var collection = searcher.Get();
            foreach (ManagementObject mo in collection)
            {
                using (mo)
                {
                    if (mo["AcceptStop"] is not true)
                        continue;
                    rows.Add((
                        (string)mo["Name"],
                        mo["DisplayName"] as string ?? (string)mo["Name"],
                        mo["PathName"] as string,
                        Convert.ToInt32(mo["ProcessId"]),
                        mo["Description"] as string));
                }
            }
        }
        catch
        {
            return [];
        }

        var servicesPerPid = rows.GroupBy(r => r.Pid).ToDictionary(g => g.Key, g => g.Count());
        var memoryByPid = snapshot.Processes.ToDictionary(p => p.Pid, p => p.WorkingSet);

        var items = new List<ScanItem>();
        foreach (var r in rows)
        {
            if (!SafetyFilter.IsServiceSafeToShow(r.Name, r.Path))
                continue;

            bool shared = servicesPerPid.GetValueOrDefault(r.Pid) > 1;
            var exe = CommandLineHelper.GetExecutable(r.Path);
            items.Add(new ScanItem
            {
                Key = KeyFor(r.Name),
                Kind = ItemKind.Service,
                Name = r.DisplayName,
                Description = string.IsNullOrWhiteSpace(r.Description) ? r.Name : $"{r.Name} — {r.Description}",
                ExePath = exe,
                ServiceName = r.Name,
                Pids = r.Pid > 0 ? [r.Pid] : [],
                MemoryBytes = shared ? 0 : memoryByPid.GetValueOrDefault(r.Pid),
                IsSharedMemory = shared,
                Icon = IconCache.Get(exe),
            });
        }
        return items;
    }
}
