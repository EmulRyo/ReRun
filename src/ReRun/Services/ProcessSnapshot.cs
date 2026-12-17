using System.Diagnostics;
using System.Management;
using System.Text;
using ReRun.Interop;

namespace ReRun.Services;

public sealed record ProcInfo(
    int Pid,
    int ParentPid,
    string Name,
    string? ExePath,
    string? CommandLine,
    int SessionId,
    long WorkingSet,
    DateTime? StartTime,
    string? Aumid);

/// <summary>A point-in-time view of all running processes with the details ReRun needs.</summary>
public sealed class ProcessSnapshot
{
    public IReadOnlyList<ProcInfo> Processes { get; }

    private ProcessSnapshot(IReadOnlyList<ProcInfo> processes) => Processes = processes;

    /// <param name="includeCommandLines">Query WMI for parent PIDs and command lines (slower).</param>
    public static ProcessSnapshot Take(bool includeCommandLines = true)
    {
        var wmi = includeCommandLines ? QueryWmi() : new Dictionary<int, (int ParentPid, string? Path, string? CommandLine)>();
        var list = new List<ProcInfo>();

        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                try
                {
                    int pid = p.Id;
                    if (pid == 0 || pid == 4) continue;

                    wmi.TryGetValue(pid, out var w);
                    string? path = QueryImagePath(pid, out var aumid) ?? w.Path;

                    DateTime? start = null;
                    try { start = p.StartTime; } catch { /* access denied */ }

                    list.Add(new ProcInfo(
                        pid,
                        w.ParentPid,
                        p.ProcessName,
                        path,
                        w.CommandLine,
                        p.SessionId,
                        p.WorkingSet64,
                        start,
                        aumid));
                }
                catch
                {
                    // The process exited while enumerating or is inaccessible.
                }
            }
        }

        return new ProcessSnapshot(list);
    }

    private static Dictionary<int, (int ParentPid, string? Path, string? CommandLine)> QueryWmi()
    {
        var result = new Dictionary<int, (int, string?, string?)>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId, ParentProcessId, ExecutablePath, CommandLine FROM Win32_Process");
            using var collection = searcher.Get();
            foreach (ManagementObject mo in collection)
            {
                using (mo)
                {
                    int pid = Convert.ToInt32(mo["ProcessId"]);
                    int ppid = Convert.ToInt32(mo["ParentProcessId"]);
                    result[pid] = (ppid, mo["ExecutablePath"] as string, mo["CommandLine"] as string);
                }
            }
        }
        catch
        {
            // WMI unavailable: continue with partial information.
        }
        return result;
    }

    /// <summary>Gets the full image path and the AppUserModelID (packaged apps only).</summary>
    public static string? QueryImagePath(int pid, out string? aumid)
    {
        aumid = null;
        IntPtr h = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero)
            return null;
        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            string? path = NativeMethods.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;

            uint len = 0;
            int rc = NativeMethods.GetApplicationUserModelId(h, ref len, null);
            if (rc != NativeMethods.APPMODEL_ERROR_NO_APPLICATION && len > 0)
            {
                var idSb = new StringBuilder((int)len);
                if (NativeMethods.GetApplicationUserModelId(h, ref len, idSb) == 0)
                    aumid = idSb.ToString();
            }
            return path;
        }
        finally
        {
            NativeMethods.CloseHandle(h);
        }
    }
}
