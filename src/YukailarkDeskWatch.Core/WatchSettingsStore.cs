using System.Text.Json;

namespace YukailarkDeskWatch.Core;

public sealed class WatchSettingsStore
{
    private readonly string path;
    public WatchSettingsStore(string? directory = null) => path = Path.Combine(directory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YukailarkDeskWatch"), "settings.json");

    public bool LoadNotifications()
    {
        if (!File.Exists(path)) return true;
        return JsonSerializer.Deserialize<Settings>(File.ReadAllText(path))?.Notifications ?? true;
    }

    public void SaveNotifications(bool enabled)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new Settings(enabled)));
        File.Move(temporary, path, true);
    }

    private sealed record Settings(bool Notifications);
}
