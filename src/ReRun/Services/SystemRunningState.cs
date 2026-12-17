using System.ServiceProcess;
using ReRun.Models;

namespace ReRun.Services;

/// <summary>Running state based on a fresh snapshot of processes and services.</summary>
public sealed class SystemRunningState : IRunningState
{
    private readonly HashSet<string> _exePaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _aumids = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _runningServices = new(StringComparer.OrdinalIgnoreCase);

    public SystemRunningState()
    {
        foreach (var p in ProcessSnapshot.Take(includeCommandLines: false).Processes)
        {
            if (p.Pid == Environment.ProcessId) continue;
            if (!string.IsNullOrEmpty(p.ExePath)) _exePaths.Add(p.ExePath);
            if (!string.IsNullOrEmpty(p.Aumid)) _aumids.Add(p.Aumid);
        }

        try
        {
            foreach (var sc in ServiceController.GetServices())
            {
                using (sc)
                {
                    if (sc.Status is ServiceControllerStatus.Running or ServiceControllerStatus.StartPending)
                        _runningServices.Add(sc.ServiceName);
                }
            }
        }
        catch
        {
            // Ignore: treat services as not running.
        }
    }

    public bool IsRunning(ClosedItem item)
    {
        if (item.Kind == ItemKind.Service)
            return item.ServiceName is not null && _runningServices.Contains(item.ServiceName);
        if (!string.IsNullOrEmpty(item.Aumid) && _aumids.Contains(item.Aumid))
            return true;
        return !string.IsNullOrEmpty(item.ExePath) && _exePaths.Contains(item.ExePath);
    }
}
