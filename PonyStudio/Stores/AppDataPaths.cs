using System.IO;
using System.Text;
using System.Text.Json;

namespace PonyStudio.Stores;

public static class AppDataPaths
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string AppDataDirectory
    {
        get
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                baseDir = Path.GetTempPath();
            }
            var dir = Path.Combine(baseDir, "PonyStudio");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    public static string NormalizePathKey(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        try
        {
            var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (full.Length == 2 && full[1] == ':')
            {
                full += Path.DirectorySeparatorChar;
            }
            return full.Normalize(NormalizationForm.FormC);
        }
        catch
        {
            return path.Normalize(NormalizationForm.FormC);
        }
    }

    public static void WriteJsonAtomic<T>(string filePath, T value)
    {
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = JsonSerializer.Serialize(value, JsonOptions);
            var tmp = filePath + ".tmp_" + Guid.NewGuid().ToString("N");
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, filePath, overwrite: true);
        }
        catch
        {
            // Ignore transient IO failures during background saves
        }
    }

    public static T? ReadJson<T>(string filePath)
    {
        try
        {
            if (!File.Exists(filePath)) return default;
            var json = File.ReadAllText(filePath, Encoding.UTF8);
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch
        {
            return default;
        }
    }
}
