using ReRun.Models;
using ReRun.Services;

namespace ReRun.Tests;

public sealed class StateStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ReRunTests_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Load_WhenMissing_ReturnsDefaults()
    {
        var state = new StateStore(Path.Combine(_dir, "state.json")).Load();
        Assert.Empty(state.SelectedKeys);
        Assert.Empty(state.ClosedItems);
        Assert.Equal(5, state.GracefulTimeoutSeconds);
    }

    [Fact]
    public void SaveAndLoad_RoundTrips()
    {
        var store = new StateStore(Path.Combine(_dir, "state.json"));
        var state = new AppState { GracefulTimeoutSeconds = 9, LifetimeFreedBytes = 12345 };
        state.SelectedKeys.Add("exe:c:\\apps\\a.exe");
        state.SelectedKeys.Add("svc:spooler");
        state.ClosedItems.Add(new ClosedItem
        {
            Kind = ItemKind.Application,
            Key = "exe:c:\\apps\\a.exe",
            DisplayName = "App A",
            ExePath = @"C:\Apps\a.exe",
            Arguments = "--x",
            WorkingDirectory = @"C:\Apps",
            ClosedAt = new DateTime(2026, 1, 2, 3, 4, 5),
        });
        state.ClosedItems.Add(new ClosedItem { Kind = ItemKind.Service, Key = "svc:spooler", DisplayName = "Print Spooler", ServiceName = "Spooler" });

        store.Save(state);
        var loaded = store.Load();

        Assert.Equal(9, loaded.GracefulTimeoutSeconds);
        Assert.Equal(12345, loaded.LifetimeFreedBytes);
        Assert.Contains("EXE:C:\\APPS\\A.EXE", loaded.SelectedKeys); // case-insensitive
        Assert.Contains("svc:spooler", loaded.SelectedKeys);
        Assert.Equal(2, loaded.ClosedItems.Count);
        var app = loaded.ClosedItems[0];
        Assert.Equal(ItemKind.Application, app.Kind);
        Assert.Equal(@"C:\Apps\a.exe", app.ExePath);
        Assert.Equal("--x", app.Arguments);
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5), app.ClosedAt);
        Assert.Equal("Spooler", loaded.ClosedItems[1].ServiceName);
    }

    [Fact]
    public void Load_WhenCorrupt_ReturnsDefaultsAndKeepsBackup()
    {
        Directory.CreateDirectory(_dir);
        string path = Path.Combine(_dir, "state.json");
        File.WriteAllText(path, "{ not json");

        var state = new StateStore(path).Load();

        Assert.Empty(state.ClosedItems);
        Assert.True(File.Exists(path + ".bad"));
    }
}
