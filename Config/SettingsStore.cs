using System;
using System.IO;
using System.Text.Json;
using IconLibraryManager.Models;

namespace IconLibraryManager.Config;

public sealed class SettingsStore
{
    private readonly string _path;

    public SettingsStore(string dataRoot) => _path = Path.Combine(dataRoot, "Config", "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException) { }
        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings));
    }
}
