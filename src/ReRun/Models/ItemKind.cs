namespace ReRun.Models;

public enum ItemKind
{
    /// <summary>A program with at least one visible window.</summary>
    Application,

    /// <summary>A program running in the user session without visible windows.</summary>
    BackgroundProcess,

    /// <summary>A Windows service.</summary>
    Service,
}
