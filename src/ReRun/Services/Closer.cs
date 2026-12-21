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

    /// <summary>
    /// Closes the items and returns every result. Blocking work runs off the calling thread, and
    /// each result is also reported through <paramref name="itemDone"/> as soon as that item is
    /// finished, so the UI can show progress while the rest are still closing.
    /// </summary>
    public async Task<List<CloseResult>> FreeAsync(
        IReadOnlyList<ScanItem> items, TimeSpan gracefulTimeout, IProgress<string>? progress,
        IProgress<CloseResult>? itemDone = null, CancellationToken ct = default)
    {
        var results = new List<CloseResult>();
        void Done(CloseResult r)
        {
            results.Add(r);
            itemDone?.Report(r);
        }

        var apps = items.Where(i => i.Kind == ItemKind.Application).ToList();
        var background = items.Where(i => i.Kind == ItemKind.BackgroundProcess).ToList();
        var services = items.Where(i => i.Kind == ItemKind.Service).ToList();

        if (apps.Count > 0)
            await Task.Run(() => CloseAppsAsync(apps, gracefulTimeout, progress, Done, ct), ct);

        foreach (var item in background)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Ending {item.Name}...");
            Done(await Task.Run(() => KillGroup(item, forced: false), ct));
        }

        foreach (var item in services)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Stopping service {item.Name}...");
            Done(await Task.Run(() => StopService(item), ct));
        }

        return results;
    }

    private static async Task CloseAppsAsync(
        List<ScanItem> apps, TimeSpan timeout, IProgress<string>? progress, Action<CloseResult> done, CancellationToken ct)
    {
        progress?.Report($"Asking {apps.Count} app(s) to close...");

        // Ask every app to close at the same time so the timeout is shared, not per app.
        var windows = WindowEnumerator.GetAppWindows();
        foreach (var app in apps)
        {
            var appWindows = app.Pids
                .SelectMany(pid => windows.TryGetValue(pid, out var hwnds) ? hwnds : [])
                .Distinct()
                .ToList();

            // Remember it so Restore can bring it back minimized instead of in front.
            app.WasMinimized = appWindows.Count > 0 && appWindows.All(NativeMethods.IsIconic);

            foreach (var hwnd in appWindows)
                NativeMethods.PostMessage(hwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }

        // Report each app as soon as it has closed on its own, instead of waiting for all of them.
        var pending = new List<ScanItem>(apps);
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            foreach (var app in pending.Where(a => !AnyAlive(a.Pids)).ToList())
            {
                pending.Remove(app);
                done(KillGroup(app, forced: false));
            }
            if (pending.Count == 0 || DateTime.UtcNow >= deadline)
                break;
            progress?.Report($"Waiting for {pending.Count} app(s) to close: {string.Join(", ", pending.Select(a => a.Name))}");
            await Task.Delay(250, ct);
        }

        foreach (var app in pending)
        {
            ct.ThrowIfCancellationRequested();
            bool forced = AnyAlive(app.Pids);
            if (forced)
                progress?.Report($"{app.Name} did not close in time, forcing it...");
            done(KillGroup(app, forced));
        }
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
