using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ReRun.Models;

namespace ReRun.Services;

/// <summary>Loads and saves <see cref="AppState"/> as JSON.</summary>
public sealed class StateStore(string filePath)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly object _lock = new();

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReRun", "state.json");

    public string FilePath { get; } = filePath;

    public StateStore() : this(DefaultPath) { }

    public AppState Load()
    {
        lock (_lock)
        {
            if (!File.Exists(FilePath))
                return new AppState();
            try
            {
                var state = JsonSerializer.Deserialize<AppState>(File.ReadAllText(FilePath), Options) ?? new AppState();
                // Restore case-insensitive comparison lost during deserialization.
                state.SelectedKeys = new HashSet<string>(state.SelectedKeys, StringComparer.OrdinalIgnoreCase);
                return state;
            }
            catch (Exception)
            {
                // Keep the broken file for inspection and start fresh.
                try { File.Copy(FilePath, FilePath + ".bad", overwrite: true); } catch { }
                return new AppState();
            }
        }
    }

    public void Save(AppState state)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(state, Options));
            File.Move(tmp, FilePath, overwrite: true);
        }
    }
}
