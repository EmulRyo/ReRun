using ReRun.Models;

namespace ReRun.Services;

public enum RestoreOutcome { Launched, AlreadyRunning, Failed }

public sealed record RestoreResult(ClosedItem Item, RestoreOutcome Outcome, string Message);

/// <summary>Answers "is this closed item running right now?".</summary>
public interface IRunningState
{
    bool IsRunning(ClosedItem item);
}

/// <summary>Starts programs and services.</summary>
public interface ILauncher
{
    void LaunchProgram(ClosedItem item);
    void StartService(string serviceName);
}

/// <summary>Relaunches closed items, skipping anything that is already running.</summary>
public sealed class Restorer(Func<IRunningState> runningStateFactory, ILauncher launcher)
{
    /// <summary>Services first (reverse of the order they were stopped), then background processes, then apps.</summary>
    public static IEnumerable<ClosedItem> OrderForRestore(IEnumerable<ClosedItem> items)
    {
        var list = items.ToList();
        var services = list.Where(i => i.Kind == ItemKind.Service).Reverse();
        var background = list.Where(i => i.Kind == ItemKind.BackgroundProcess);
        var apps = list.Where(i => i.Kind == ItemKind.Application);
        return services.Concat(background).Concat(apps);
    }

    public List<RestoreResult> Restore(IEnumerable<ClosedItem> items, IProgress<string>? progress = null)
    {
        var state = runningStateFactory();
        var results = new List<RestoreResult>();
        var launchedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in OrderForRestore(items))
        {
            // Duplicate entries, or a service that was started as a dependency of another one.
            if (launchedKeys.Contains(item.Key) || state.IsRunning(item))
            {
                results.Add(new RestoreResult(item, RestoreOutcome.AlreadyRunning, $"{item.DisplayName} is already running."));
                continue;
            }

            try
            {
                progress?.Report($"Starting {item.DisplayName}...");
                if (item.Kind == ItemKind.Service)
                {
                    if (string.IsNullOrEmpty(item.ServiceName))
                        throw new InvalidOperationException("Missing service name.");
                    launcher.StartService(item.ServiceName);
                    // Starting a service can start others it depends on.
                    state = runningStateFactory();
                }
                else
                {
                    launcher.LaunchProgram(item);
                }
                launchedKeys.Add(item.Key);
                results.Add(new RestoreResult(item, RestoreOutcome.Launched, $"{item.DisplayName} started."));
            }
            catch (Exception ex)
            {
                results.Add(new RestoreResult(item, RestoreOutcome.Failed, $"Could not start {item.DisplayName}: {ex.Message}"));
            }
        }
        return results;
    }
}
