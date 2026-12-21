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

/// <summary>
/// How long to wait after launching a program for it to start its own helper processes, before
/// deciding whether the next item still needs launching. Launching a helper the program already
/// started makes most single-instance apps bring their window to the front.
/// </summary>
/// <param name="HelperWait">
/// How long a helper that is known to be started by another program (see
/// <see cref="ClosedItem.LaunchedByKey"/>) is given to appear after that program was handled.
/// </param>
public sealed record SettleTiming(TimeSpan QuietPeriod, TimeSpan MaxWait, TimeSpan PollInterval, TimeSpan HelperWait = default)
{
    public static readonly SettleTiming Default = new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(15));
    public static readonly SettleTiming None = new(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero);
}

/// <summary>Relaunches closed items, skipping anything that is already running.</summary>
public sealed class Restorer(Func<IRunningState> runningStateFactory, ILauncher launcher, SettleTiming? settle = null)
{
    private readonly SettleTiming _settle = settle ?? SettleTiming.Default;

    /// <summary>
    /// Services first (reverse of the order they were stopped), then background processes, then
    /// apps; a program that starts helpers of its own always comes before those helpers.
    /// </summary>
    public static IEnumerable<ClosedItem> OrderForRestore(IEnumerable<ClosedItem> items)
    {
        var list = items.ToList();
        var services = list.Where(i => i.Kind == ItemKind.Service).Reverse();
        var programs = list.Where(i => i.Kind == ItemKind.BackgroundProcess)
            .Concat(list.Where(i => i.Kind == ItemKind.Application))
            .ToList();
        return services.Concat(ParentsFirst(programs));
    }

    private static List<ClosedItem> ParentsFirst(List<ClosedItem> programs)
    {
        var byKey = new Dictionary<string, ClosedItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in programs)
            byKey.TryAdd(p.Key, p);

        var result = new List<ClosedItem>();
        var visited = new HashSet<ClosedItem>(ReferenceEqualityComparer.Instance);
        void Visit(ClosedItem item)
        {
            if (!visited.Add(item)) return;
            if (item.LaunchedByKey is { } parentKey && byKey.TryGetValue(parentKey, out var parent))
                Visit(parent);
            result.Add(item);
        }
        foreach (var p in programs)
            Visit(p);
        return result;
    }

    public List<RestoreResult> Restore(IEnumerable<ClosedItem> items, IProgress<string>? progress = null)
    {
        var state = runningStateFactory();
        var results = new List<RestoreResult>();
        var launchedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var ordered = OrderForRestore(items).ToList();
        var programKeys = ordered.Where(i => i.Kind != ItemKind.Service).Select(i => i.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // When each program was handled, and its name, so its helpers can wait for it to start them.
        var handled = new Dictionary<string, (DateTime At, bool Failed, string Name)>(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < ordered.Count; index++)
        {
            var item = ordered[index];
            bool isProgram = item.Kind != ItemKind.Service;

            // A program launched earlier (or a service) may have started this one in the meantime.
            if (isProgram && index > 0)
                state = runningStateFactory();

            // Duplicate entries, or a service that was started as a dependency of another one.
            if (launchedKeys.Contains(item.Key) || state.IsRunning(item))
            {
                results.Add(new RestoreResult(item, RestoreOutcome.AlreadyRunning, $"{item.DisplayName} is already running."));
                if (isProgram) handled.TryAdd(item.Key, (DateTime.UtcNow, false, item.DisplayName));
                continue;
            }

            // A helper of another program being restored comes back through that program: started
            // on its own it would lack the arguments and context the program gives it.
            if (isProgram && item.LaunchedByKey is { } parentKey && programKeys.Contains(parentKey)
                && !string.Equals(parentKey, item.Key, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(RestoreHelper(item, handled.GetValueOrDefault(parentKey)));
                handled.TryAdd(item.Key, (DateTime.UtcNow, results[^1].Outcome == RestoreOutcome.Failed, item.DisplayName));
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
                if (isProgram) handled.TryAdd(item.Key, (DateTime.UtcNow, false, item.DisplayName));
                results.Add(new RestoreResult(item, RestoreOutcome.Launched, $"{item.DisplayName} started."));

                // Programs and services often start helper programs of their own a moment later.
                WaitForSettle(ordered.Skip(index + 1).Where(i => i.Kind != ItemKind.Service && !launchedKeys.Contains(i.Key)).ToList());
            }
            catch (Exception ex)
            {
                if (isProgram) handled.TryAdd(item.Key, (DateTime.UtcNow, true, item.DisplayName));
                results.Add(new RestoreResult(item, RestoreOutcome.Failed, $"Could not start {item.DisplayName}: {ex.Message}"));
            }
        }
        return results;
    }

    /// <summary>
    /// Waits for the program that starts <paramref name="helper"/> to start it, instead of
    /// launching the helper directly.
    /// </summary>
    private RestoreResult RestoreHelper(ClosedItem helper, (DateTime At, bool Failed, string Name) parent)
    {
        string parentName = parent.Name ?? helper.LaunchedByKey!;
        if (parent.Failed)
            return new RestoreResult(helper, RestoreOutcome.Failed,
                $"{helper.DisplayName} was not started: {parentName}, which starts it, could not start.");

        var deadline = (parent.At == default ? DateTime.UtcNow : parent.At) + _settle.HelperWait;
        while (true)
        {
            if (runningStateFactory().IsRunning(helper))
                return new RestoreResult(helper, RestoreOutcome.AlreadyRunning, $"{helper.DisplayName} was started by {parentName}.");
            if (DateTime.UtcNow >= deadline)
                break;
            Thread.Sleep(_settle.PollInterval > TimeSpan.Zero ? _settle.PollInterval : TimeSpan.FromMilliseconds(250));
        }
        return new RestoreResult(helper, RestoreOutcome.Failed,
            $"{helper.DisplayName} did not start. It is normally started by {parentName}, so it was not launched on its own.");
    }

    /// <summary>
    /// Waits until none of the still-pending programs has started on its own for a quiet period
    /// (or the maximum wait has passed), so they are not launched a second time.
    /// </summary>
    private void WaitForSettle(List<ClosedItem> pending)
    {
        if (pending.Count == 0 || _settle.QuietPeriod <= TimeSpan.Zero)
            return;

        var start = DateTime.UtcNow;
        var lastChange = start;
        int lastRunning = CountRunning(pending);
        while (lastRunning < pending.Count)
        {
            var now = DateTime.UtcNow;
            if (now - start >= _settle.MaxWait || now - lastChange >= _settle.QuietPeriod)
                break;
            Thread.Sleep(_settle.PollInterval);
            int running = CountRunning(pending);
            if (running != lastRunning)
            {
                lastRunning = running;
                lastChange = DateTime.UtcNow;
            }
        }
    }

    private int CountRunning(List<ClosedItem> items)
    {
        var state = runningStateFactory();
        return items.Count(state.IsRunning);
    }
}
