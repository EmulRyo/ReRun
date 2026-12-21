using System.Text.Json.Serialization;

namespace ReRun.Models;

/// <summary>Something ReRun closed and can relaunch later. Persisted to disk.</summary>
public sealed class ClosedItem : ObservableObject
{
    private bool _isSelected = true;
    private bool _isRunning;

    public ItemKind Kind { get; set; }
    public string Key { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string? ExePath { get; set; }
    public string? Arguments { get; set; }
    public string? WorkingDirectory { get; set; }
    public string? Aumid { get; set; }
    public string? ServiceName { get; set; }
    public DateTime ClosedAt { get; set; }

    /// <summary>
    /// Key of the program that started this one when it was closed. Restore brings it back by
    /// relaunching that program, not by launching it directly.
    /// </summary>
    public string? LaunchedByKey { get; set; }

    /// <summary>True when every window of the app was minimized when ReRun closed it.</summary>
    public bool WasMinimized { get; set; }

    /// <summary>
    /// Relaunch without bringing it to the front: it was minimized, or had no visible window
    /// at all (it lived in the notification area or ran in the background).
    /// </summary>
    [JsonIgnore]
    public bool StartQuietly => Kind == ItemKind.BackgroundProcess || (Kind == ItemKind.Application && WasMinimized);

    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    /// <summary>True when the program or service is currently running again.</summary>
    [JsonIgnore]
    public bool IsRunning
    {
        get => _isRunning;
        set => SetField(ref _isRunning, value);
    }

    [JsonIgnore]
    public string KindLabel => Kind switch
    {
        ItemKind.Application => "App",
        ItemKind.BackgroundProcess => "Process",
        _ => "Service",
    };
}
