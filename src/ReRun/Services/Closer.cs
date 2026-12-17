using System.Diagnostics;
using System.ServiceProcess;
using ReRun.Interop;
using ReRun.Models;

namespace ReRun.Services;

public sealed record CloseResult(ScanItem Item, bool Success, string Message, IReadOnlyList<ClosedItem> Closed);

/// <summary>
/// Closes the selected items: apps are asked to close gracefully (WM_CLOSE) and force-killed
/// after a timeout, background processes are killed, services are stopped with their dependents.
/// </summary>
public sealed class Closer
{
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromSeconds(30);

    public async Task<List<CloseResult>> FreeAsync(
        IReadOnlyList<ScanItem> items, TimeSpan gracefulTimeout, IProgress<string>? progress, CancellationToken ct = default)
    {
        var results = new List<CloseResult>();

        var apps = items.Where(i => i.Kind == ItemKind.Application).ToList();
        var background = items.Where(i => i.Kind == ItemKind.BackgroundProcess).ToList();
        var services = items.Where(i => i.Kind == ItemKind.Service).ToList();

        if (apps.Count > 0)
            results.AddRange(await CloseAppsAsync(apps, gracefulTimeout, progress, ct));

        foreach (var item in background)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Ending {item.Name}...");
            results.Add(KillGroup(item, forced: false));
        }

        foreach (var item in services)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Stopping service {item.Name}...");
            results.Add(await Task.Run(() => StopService(item), ct));
        }

        return results;
    }

    private static async Task<List<CloseResult>> CloseAppsAsync(
        List<ScanItem> apps, TimeSpan timeout, IProgress<string>? progress, CancellationToken ct)
    {
        progress?.Report($"Asking {apps.Count} app(s) to close...");

        // Ask every app to close at the same time so the timeout is shared, not per app.
        var windows = WindowEnumerator.GetAppWindows();
        foreach (var app in apps)
        {
            foreach (var pid in app.Pids)
            {
                if (!windows.TryGetValue(pid, out var hwnds)) continue;
                foreach (var hwnd in hwnds)
                    NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
        }

        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && apps.Any(a => AnyAlive(a.Pids)))
            await Task.Delay(250, ct);

        var results = new List<CloseResult>();
        foreach (var app in apps)
        {
            bool forced = AnyAlive(app.Pids);
            if (forced)
                progress?.Report($"{app.Name} did not close in time, forcing it...");
            results.Add(KillGroup(app, forced));
        }
        return results;
    }

    /// <summary>Kills every remaining process of the item's executable (but not their unrelated children).</summary>
    private static CloseResult KillGroup(ScanItem item, bool forced)
    {
        var pids = new HashSet<int>(item.Pids);

        // Include processes of the same executable started after the scan (e.g. new helper processes).
        if (!string.IsNullOrEmpty(item.ExePath))
        {
            int session = Process.GetCurrentProcess().SessionId;
            foreach (var p in ProcessSnapshot.Take(includeCommandLines: false).Processes)
            {
                if (p.SessionId == session && string.Equals(p.ExePath, item.ExePath, StringComparison.OrdinalIgnoreCase))
                    pids.Add(p.Pid);
            }
        }
        pids.Remove(Environment.ProcessId);

        var errors = new List<string>();
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.HasExited) continue;
                p.Kill();
                p.WaitForExit(3000);
            }
            catch (ArgumentException)
            {
                // Already exited.
            }
            catch (Exception ex)
            {
                errors.Add(ex.Message);
            }
        }

        bool alive = AnyAlive(pids);
        if (alive)
        {
            return new CloseResult(item, false, $"Could not close {item.Name}: {string.Join("; ", errors.Distinct())}", []);
        }
        string how = item.Kind == ItemKind.Application ? (forced ? "force-closed" : "closed") : "ended";
        return new CloseResult(item, true, $"{item.Name} {how}.", [item.ToClosedItem()]);
    }

    private static CloseResult StopService(ScanItem item)
    {
        var closed = new List<ClosedItem>();
        try
        {
            using var sc = new ServiceController(item.ServiceName!);
            StopRecursive(sc, closed, item);
            return new CloseResult(item, true, $"Service {item.Name} stopped.", closed);
        }
        catch (Exception ex)
        {
            return new CloseResult(item, false, $"Could not stop service {item.Name}: {ex.Message}", closed);
        }
    }

    /// <summary>Stops running dependents first (recording them so they can be restored), then the service.</summary>
    private static void StopRecursive(ServiceController sc, List<ClosedItem> closed, ScanItem? original)
    {
        sc.Refresh();
        if (sc.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.StopPending)
        {
            if (sc.Status == ServiceControllerStatus.StopPending)
                sc.WaitForStatus(ServiceControllerStatus.Stopped, ServiceTimeout);
            return;
        }

        foreach (var dep in sc.DependentServices)
        {
            using (dep)
            {
                if (dep.Status != ServiceControllerStatus.Stopped)
                    StopRecursive(dep, closed, null);
            }
        }

        sc.Stop();
        sc.WaitForStatus(ServiceControllerStatus.Stopped, ServiceTimeout);

        closed.Add(original?.ToClosedItem() ?? new ClosedItem
        {
            Kind = ItemKind.Service,
            Key = ServiceScanner.KeyFor(sc.ServiceName),
            DisplayName = sc.DisplayName,
            ServiceName = sc.ServiceName,
            ClosedAt = DateTime.Now,
        });
    }

    private static bool AnyAlive(IEnumerable<int> pids)
    {
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (!p.HasExited) return true;
            }
            catch
            {
                // Not found → exited.
            }
        }
        return false;
    }
}
