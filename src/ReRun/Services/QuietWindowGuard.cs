using ReRun.Interop;
using ReRun.Models;

namespace ReRun.Services;

/// <summary>
/// Many programs ignore the "start minimized" request (Electron, Chromium, Qt...). For a while
/// after relaunching one that should stay out of the way, this minimizes any window it opens,
/// once per window, so the user can still bring it back afterwards.
/// </summary>
public static class QuietWindowGuard
{
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);

    public static void Watch(ClosedItem item, TimeSpan? duration = null)
    {
        if (string.IsNullOrEmpty(item.ExePath) && string.IsNullOrEmpty(item.Aumid))
            return;
        _ = Task.Run(() => WatchAsync(item.ExePath, item.Aumid, duration ?? DefaultDuration));
    }

    private static async Task WatchAsync(string? exePath, string? aumid, TimeSpan duration)
    {
        var handled = new HashSet<IntPtr>();
        var pidMatches = new Dictionary<int, bool>();
        var deadline = DateTime.UtcNow + duration;

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                foreach (var (pid, hwnds) in WindowEnumerator.GetAppWindows())
                {
                    if (!pidMatches.TryGetValue(pid, out bool matches))
                        pidMatches[pid] = matches = Matches(pid, exePath, aumid);
                    if (!matches) continue;

                    foreach (var hwnd in hwnds)
                    {
                        if (!handled.Add(hwnd)) continue;
                        if (!NativeMethods.IsIconic(hwnd))
                            NativeMethods.ShowWindowAsync(hwnd, NativeMethods.SW_MINIMIZE);
                    }
                }
            }
            catch
            {
                // Windows come and go while enumerating; try again on the next pass.
            }
            await Task.Delay(PollInterval);
        }
    }

    private static bool Matches(int pid, string? exePath, string? aumid)
    {
        string? path = ProcessSnapshot.QueryImagePath(pid, out var procAumid);
        if (!string.IsNullOrEmpty(aumid))
            return string.Equals(procAumid, aumid, StringComparison.OrdinalIgnoreCase);
        return !string.IsNullOrEmpty(path) && string.Equals(path, exePath, StringComparison.OrdinalIgnoreCase);
    }
}
