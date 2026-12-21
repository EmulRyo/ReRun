using System.Windows.Media;

namespace ReRun.Models;

/// <summary>
/// One row in the scan list: a group of processes sharing the same executable, or a service.
/// </summary>
public sealed class ScanItem : ObservableObject
{
    private bool _isSelected;

    public required string Key { get; init; }
    public required ItemKind Kind { get; init; }
    public required string Name { get; init; }
    public string Description { get; init; } = "";

    /// <summary>Executable path (processes) or service binary path (services).</summary>
    public string? ExePath { get; init; }

    /// <summary>Arguments of the root process, used to relaunch it.</summary>
    public string? Arguments { get; init; }

    public string? WorkingDirectory { get; init; }

    /// <summary>AppUserModelID for packaged (Store / UWP) apps.</summary>
    public string? Aumid { get; init; }

    public string? ServiceName { get; init; }

    /// <summary>Key of the listed program that started this one (it is one of its helpers), if any.</summary>
    public string? ParentKey { get; set; }

    public IReadOnlyList<int> Pids { get; init; } = [];

    public long MemoryBytes { get; init; }

    /// <summary>Set when closing: every window of the app was minimized.</summary>
    public bool WasMinimized { get; set; }

    /// <summary>True for services hosted in a process shared with other services.</summary>
    public bool IsSharedMemory { get; init; }

    public ImageSource? Icon { get; set; }

    public int ProcessCount => Pids.Count;

    public string MemoryText => IsSharedMemory ? "shared" : Services.ByteFormatter.Format(MemoryBytes);

    public string DetailText => Kind == ItemKind.Service
        ? (IsSharedMemory ? "Shared service host" : "Service")
        : ProcessCount == 1 ? "1 process" : $"{ProcessCount} processes";

    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    public ClosedItem ToClosedItem() => new()
    {
        Kind = Kind,
        Key = Key,
        DisplayName = Name,
        ExePath = ExePath,
        Arguments = Arguments,
        WorkingDirectory = WorkingDirectory,
        Aumid = Aumid,
        ServiceName = ServiceName,
        WasMinimized = WasMinimized,
        LaunchedByKey = ParentKey,
        ClosedAt = DateTime.Now,
    };
}
