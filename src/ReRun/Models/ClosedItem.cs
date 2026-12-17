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
