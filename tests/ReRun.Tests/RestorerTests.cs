using ReRun.Models;
using ReRun.Services;

namespace ReRun.Tests;

public class RestorerTests
{
    private sealed class FakeState(params string[] runningKeys) : IRunningState
    {
        public HashSet<string> Running { get; } = new(runningKeys, StringComparer.OrdinalIgnoreCase);
        public bool IsRunning(ClosedItem item) => Running.Contains(item.Key);
    }

    private sealed class FakeLauncher(FakeState state) : ILauncher
    {
        public List<string> Started { get; } = [];
        public HashSet<string> Failing { get; } = [];
        public Dictionary<string, string[]> ServiceDependencies { get; } = [];
        public Dictionary<string, string[]> SpawnedHelpers { get; } = [];

        public void LaunchProgram(ClosedItem item)
        {
            if (Failing.Contains(item.Key)) throw new InvalidOperationException("boom");
            Started.Add(item.Key);
            state.Running.Add(item.Key);
            foreach (var helper in SpawnedHelpers.GetValueOrDefault(item.Key, []))
                state.Running.Add(helper);
        }

        public void StartService(string serviceName)
        {
            string key = "svc:" + serviceName.ToLowerInvariant();
            Started.Add(key);
            state.Running.Add(key);
            foreach (var dep in ServiceDependencies.GetValueOrDefault(serviceName, []))
                state.Running.Add("svc:" + dep.ToLowerInvariant());
        }
    }

    private static ClosedItem App(string key) => new() { Kind = ItemKind.Application, Key = key, DisplayName = key, ExePath = key };
    private static ClosedItem Bg(string key) => new() { Kind = ItemKind.BackgroundProcess, Key = key, DisplayName = key, ExePath = key };
    private static ClosedItem Svc(string name) => new() { Kind = ItemKind.Service, Key = "svc:" + name.ToLowerInvariant(), DisplayName = name, ServiceName = name };

    [Fact]
    public void SkipsItemsThatAreAlreadyRunning()
    {
        var state = new FakeState("exe:notepad");
        var launcher = new FakeLauncher(state);
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        var results = restorer.Restore([App("exe:notepad"), App("exe:paint")]);

        Assert.Equal(["exe:paint"], launcher.Started);
        Assert.Equal(RestoreOutcome.AlreadyRunning, results.Single(r => r.Item.Key == "exe:notepad").Outcome);
        Assert.Equal(RestoreOutcome.Launched, results.Single(r => r.Item.Key == "exe:paint").Outcome);
    }

    [Fact]
    public void DuplicateEntries_AreLaunchedOnce()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        restorer.Restore([App("exe:a"), App("exe:a")]);

        Assert.Single(launcher.Started);
    }

    [Fact]
    public void Order_IsServicesReversed_ThenBackground_ThenApps()
    {
        var items = new[] { App("exe:app"), Svc("Dependent"), Bg("exe:bg"), Svc("Base") };

        var ordered = Restorer.OrderForRestore(items).Select(i => i.Key).ToList();

        Assert.Equal(["svc:base", "svc:dependent", "exe:bg", "exe:app"], ordered);
    }

    [Fact]
    public void ServiceStartedAsDependency_IsSkipped()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        launcher.ServiceDependencies["Dependent"] = ["Base"];
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        // Stopped order was Base then Dependent → restore order is Dependent first.
        var results = restorer.Restore([Svc("Base"), Svc("Dependent")]);

        Assert.Equal(["svc:dependent"], launcher.Started);
        Assert.Equal(RestoreOutcome.AlreadyRunning, results.Single(r => r.Item.Key == "svc:base").Outcome);
    }

    [Fact]
    public void Failures_AreReported_AndDoNotStopTheBatch()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        launcher.Failing.Add("exe:bad");
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        var results = restorer.Restore([App("exe:bad"), App("exe:good")]);

        Assert.Equal(RestoreOutcome.Failed, results.Single(r => r.Item.Key == "exe:bad").Outcome);
        Assert.Equal(["exe:good"], launcher.Started);
    }

    [Fact]
    public void HelperStartedByAnEarlierProgram_IsNotLaunchedAgain()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        // The background agent starts the main app on its own (or the other way round).
        launcher.SpawnedHelpers["exe:agent"] = ["exe:app"];
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        var results = restorer.Restore([App("exe:app"), Bg("exe:agent")]);

        Assert.Equal(["exe:agent"], launcher.Started);
        Assert.Equal(RestoreOutcome.AlreadyRunning, results.Single(r => r.Item.Key == "exe:app").Outcome);
    }

    [Fact]
    public void WaitsForAHelperThatStartsLate()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        int polls = 0;
        // The agent's helper only shows up on the third look at the running processes.
        IRunningState Factory()
        {
            if (launcher.Started.Contains("exe:agent") && ++polls >= 3)
                state.Running.Add("exe:app");
            return state;
        }
        var timing = new SettleTiming(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(1));
        var restorer = new Restorer(Factory, launcher, timing);

        var results = restorer.Restore([App("exe:app"), Bg("exe:agent")]);

        Assert.Equal(["exe:agent"], launcher.Started);
        Assert.Equal(RestoreOutcome.AlreadyRunning, results.Single(r => r.Item.Key == "exe:app").Outcome);
    }

    private static ClosedItem Helper(string key, string parentKey) =>
        new() { Kind = ItemKind.BackgroundProcess, Key = key, DisplayName = key, ExePath = key, LaunchedByKey = parentKey };

    [Fact]
    public void Order_PutsAProgramBeforeTheHelpersItStarts()
    {
        var items = new[] { Helper("exe:daemon", "exe:ui"), Helper("exe:connect", "exe:daemon"), Bg("exe:ui"), App("exe:other") };

        var ordered = Restorer.OrderForRestore(items).Select(i => i.Key).ToList();

        Assert.Equal(["exe:ui", "exe:daemon", "exe:connect", "exe:other"], ordered);
    }

    [Fact]
    public void Helper_IsStartedByItsParent_NotLaunchedOnItsOwn()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        launcher.SpawnedHelpers["exe:ui"] = ["exe:daemon"];
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        var results = restorer.Restore([Helper("exe:daemon", "exe:ui"), Bg("exe:ui")]);

        Assert.Equal(["exe:ui"], launcher.Started);
        Assert.Equal(RestoreOutcome.AlreadyRunning, results.Single(r => r.Item.Key == "exe:daemon").Outcome);
    }

    [Fact]
    public void Helper_ThatItsParentDoesNotStart_IsReported_NotLaunched()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        var results = restorer.Restore([Bg("exe:ui"), Helper("exe:daemon", "exe:ui")]);

        Assert.Equal(["exe:ui"], launcher.Started);
        Assert.Equal(RestoreOutcome.Failed, results.Single(r => r.Item.Key == "exe:daemon").Outcome);
    }

    [Fact]
    public void Helper_WhoseParentFails_IsNotLaunched()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        launcher.Failing.Add("exe:ui");
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        var results = restorer.Restore([Bg("exe:ui"), Helper("exe:daemon", "exe:ui")]);

        Assert.Empty(launcher.Started);
        Assert.Equal(RestoreOutcome.Failed, results.Single(r => r.Item.Key == "exe:daemon").Outcome);
    }

    [Fact]
    public void Helper_WaitsForAParentThatStartsItLate()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        int polls = 0;
        IRunningState Factory()
        {
            if (launcher.Started.Contains("exe:ui") && ++polls >= 3)
                state.Running.Add("exe:daemon");
            return state;
        }
        var timing = new SettleTiming(TimeSpan.Zero, TimeSpan.Zero, TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(5));
        var restorer = new Restorer(Factory, launcher, timing);

        var results = restorer.Restore([Bg("exe:ui"), Helper("exe:daemon", "exe:ui")]);

        Assert.Equal(["exe:ui"], launcher.Started);
        Assert.Equal(RestoreOutcome.AlreadyRunning, results.Single(r => r.Item.Key == "exe:daemon").Outcome);
    }

    [Fact]
    public void Helper_WhoseParentIsNotBeingRestored_IsLaunchedAsUsual()
    {
        var state = new FakeState();
        var launcher = new FakeLauncher(state);
        var restorer = new Restorer(() => state, launcher, SettleTiming.None);

        restorer.Restore([Helper("exe:daemon", "exe:ui")]);

        Assert.Equal(["exe:daemon"], launcher.Started);
    }
}
