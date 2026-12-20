using System.IO;
using System.Text.Json.Serialization;

namespace PonyStudio.Stores;

public sealed class AppSettingsData
{
    [JsonPropertyName("lastOpenedFolderPath")]
    public string? LastOpenedFolderPath { get; set; }

    [JsonPropertyName("thumbnailSize")]
    public double ThumbnailSize { get; set; } = 175.0;
}

public sealed class AppSettingsStore
{
    private readonly string _filePath;
    public AppSettingsData Settings { get; private set; }

    public AppSettingsStore(string? baseDir = null)
    {
        var dir = baseDir ?? AppDataPaths.AppDataDirectory;
        _filePath = Path.Combine(dir, "app_settings.json");
        Settings = AppDataPaths.ReadJson<AppSettingsData>(_filePath) ?? new AppSettingsData();
    }

    public void Save() => AppDataPaths.WriteJsonAtomic(_filePath, Settings);
}
