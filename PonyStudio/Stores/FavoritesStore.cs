using System.IO;
using PonyStudio.Models;

namespace PonyStudio.Stores;

public sealed class FavoritesStore
{
    private readonly string _filePath;
    private readonly List<string> _pinnedPaths = new();

    public FavoritesStore(string? baseDir = null)
    {
        var dir = baseDir ?? AppDataPaths.AppDataDirectory;
        _filePath = Path.Combine(dir, "pinned_favorites.json");
        Load();
    }

    public List<FolderNode> PinnedFolders()
    {
        var result = new List<FolderNode>();
        foreach (var path in _pinnedPaths)
        {
            if (Directory.Exists(path))
            {
                result.Add(new FolderNode(path, Path.GetFileName(path), "\uE735"));
            }
        }
        return result;
    }

    public bool IsPinned(string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        return _pinnedPaths.Any(p => string.Equals(AppDataPaths.NormalizePathKey(p), key, StringComparison.OrdinalIgnoreCase));
    }

    public void TogglePin(string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        var idx = _pinnedPaths.FindIndex(p => string.Equals(AppDataPaths.NormalizePathKey(p), key, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) _pinnedPaths.RemoveAt(idx);
        else _pinnedPaths.Insert(0, key);
        Save();
    }

    private void Load()
    {
        var decoded = AppDataPaths.ReadJson<List<string>>(_filePath);
        if (decoded != null)
        {
            _pinnedPaths.Clear();
            _pinnedPaths.AddRange(decoded);
        }
    }

    private void Save() => AppDataPaths.WriteJsonAtomic(_filePath, _pinnedPaths);
}
