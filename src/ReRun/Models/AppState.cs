namespace ReRun.Models;

/// <summary>Everything ReRun remembers between runs.</summary>
public sealed class AppState
{
    /// <summary>Keys of the items the user selected for closing.</summary>
    public HashSet<string> SelectedKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Items closed by ReRun that have not been restored yet.</summary>
    public List<ClosedItem> ClosedItems { get; set; } = [];

    /// <summary>Seconds to wait for apps to close gracefully before force-killing them.</summary>
    public int GracefulTimeoutSeconds { get; set; } = 5;

    /// <summary>Total RAM freed across all ReRun runs, in bytes.</summary>
    public long LifetimeFreedBytes { get; set; }
}
