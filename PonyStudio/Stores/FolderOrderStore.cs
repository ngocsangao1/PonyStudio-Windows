using System.IO;
using System.Text;

namespace PonyStudio.Stores;

/// <summary>
/// Persists manual (custom) photo order per folder in folder_orders.json.
/// Compatible with macOS PonyStudio JSON schema.
/// </summary>
public sealed class FolderOrderStore
{
    private readonly string _filePath;
    private readonly Dictionary<string, List<string>> _orders = new(StringComparer.OrdinalIgnoreCase);

    public FolderOrderStore(string? baseDir = null)
    {
        var dir = baseDir ?? AppDataPaths.AppDataDirectory;
        _filePath = Path.Combine(dir, "folder_orders.json");
        Load();
    }

    public bool HasCustomOrder(string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        return _orders.TryGetValue(key, out var list) && list.Count > 0;
    }

    public IReadOnlyList<string>? GetCustomOrder(string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        return _orders.TryGetValue(key, out var list) ? list : null;
    }

    public void SaveOrder(IEnumerable<string> fileNames, string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        _orders[key] = fileNames.Select(f => f.Normalize(NormalizationForm.FormC)).ToList();
        Save();
    }

    public void ClearOrder(string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        if (_orders.Remove(key))
        {
            Save();
        }
    }

    public void RenameFile(string oldName, string newName, string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        if (!_orders.TryGetValue(key, out var list)) return;
        var oldNorm = oldName.Normalize(NormalizationForm.FormC);
        var idx = list.FindIndex(f => string.Equals(f.Normalize(NormalizationForm.FormC), oldNorm, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            list[idx] = newName.Normalize(NormalizationForm.FormC);
            Save();
        }
    }

    private void Load()
    {
        var decoded = AppDataPaths.ReadJson<Dictionary<string, List<string>>>(_filePath);
        if (decoded == null) return;
        _orders.Clear();
        foreach (var (k, v) in decoded)
        {
            var key = AppDataPaths.NormalizePathKey(k);
            _orders[key] = v.Select(x => x.Normalize(NormalizationForm.FormC)).ToList();
        }
    }

    private void Save() => AppDataPaths.WriteJsonAtomic(_filePath, _orders);
}
