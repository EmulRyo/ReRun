using ReRun.Models;
using ReRun.Services;
using Xunit.Abstractions;

namespace ReRun.Tests;

/// <summary>Runs the real scanners on this machine and checks nothing critical is listed.</summary>
public class ScannerIntegrationTests(ITestOutputHelper output)
{
    private static readonly string[] MustNeverAppear =
        ["lsass", "csrss", "winlogon", "wininit", "services", "smss", "svchost", "dwm", "explorer", "System", "MsMpEng", "DefenderSessionHelper"];

    [Fact]
    public void RealScan_ListsNoCriticalProcessesOrServices()
    {
        var snapshot = ProcessSnapshot.Take();
        Assert.NotEmpty(snapshot.Processes);

        var processes = ProcessScanner.Scan(snapshot);
        var services = ServiceScanner.Scan(snapshot);

        foreach (var item in processes)
        {
            output.WriteLine($"{item.Kind,-18} {item.MemoryText,10}  {item.Name}  [{item.ExePath}] args='{item.Arguments}' aumid={item.Aumid}");
            string exeName = Path.GetFileNameWithoutExtension(item.ExePath!);
            Assert.DoesNotContain(exeName, MustNeverAppear, StringComparer.OrdinalIgnoreCase);
        }
        foreach (var item in services)
        {
            output.WriteLine($"{item.Kind,-18} {item.MemoryText,10}  {item.Name} ({item.ServiceName})");
            Assert.NotEqual(ItemKind.Application, item.Kind);
            Assert.DoesNotContain(item.ServiceName!, new[] { "RpcSs", "Winmgmt", "EventLog", "Audiosrv", "WinDefend" }, StringComparer.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(processes, i => i.Pids.Contains(Environment.ProcessId));
    }

    [Fact]
    public void MemoryInfo_ReportsSaneValues()
    {
        var m = MemoryInfo.Get();
        Assert.True(m.TotalBytes > 0);
        Assert.InRange(m.AvailableBytes, 1, m.TotalBytes);
    }
}
