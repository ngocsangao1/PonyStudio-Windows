using System.IO;
using System.Text;
using System.Text.Json.Serialization;
using PonyStudio.Models;
using PonyStudio.Services;

namespace PonyStudio.Stores;

public sealed class CaseTagData
{
    [JsonPropertyName("availableTags")]
    public List<string> AvailableTags { get; set; } = new();

    [JsonPropertyName("folderTags")]
    public Dictionary<string, List<string>> FolderTags { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class CaseTagStore
{
    public static readonly string[] DefaultTags =
    {
        "Môi dày",
        "Hô xương",
        "Cắn ngược",
        "Cắn sâu",
        "Cắn hở",
        "Cười hở lợi",
        "Chen chúc",
        "Nhổ răng 4",
        "Không nhổ răng",
        "Trẻ em"
    };

    private readonly string _filePath;
    private CaseTagData _data;

    public CaseTagStore(string? baseDir = null)
    {
        var dir = baseDir ?? AppDataPaths.AppDataDirectory;
        _filePath = Path.Combine(dir, "case_tags.json");
        _data = new CaseTagData { AvailableTags = new List<string>(DefaultTags) };
        Load();
    }

    public IReadOnlyList<string> AllTags() => _data.AvailableTags;

    public IReadOnlyList<string> TagsFor(string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        return _data.FolderTags.TryGetValue(key, out var list) ? list : Array.Empty<string>();
    }

    public bool HasTag(string tag, string folderPath) =>
        TagsFor(folderPath).Contains(tag, StringComparer.OrdinalIgnoreCase);

    public void ToggleTag(string tag, string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        if (!_data.FolderTags.TryGetValue(key, out var list))
        {
            list = new List<string>();
            _data.FolderTags[key] = list;
        }

        var idx = list.FindIndex(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) list.RemoveAt(idx);
        else list.Add(tag);

        if (list.Count == 0) _data.FolderTags.Remove(key);
        Save();
    }

    public string? AddTag(string rawName)
    {
        var trimmed = rawName.Trim().Normalize(NormalizationForm.FormC);
        if (string.IsNullOrEmpty(trimmed)) return null;
        var existing = _data.AvailableTags.FirstOrDefault(t => string.Equals(t, trimmed, StringComparison.OrdinalIgnoreCase));
        if (existing != null) return existing;
        _data.AvailableTags.Add(trimmed);
        Save();
        return trimmed;
    }

    public bool RenameTag(string oldName, string rawNewName)
    {
        var newName = rawNewName.Trim().Normalize(NormalizationForm.FormC);
        if (string.IsNullOrEmpty(newName) || oldName == newName) return false;
        var idx = _data.AvailableTags.IndexOf(oldName);
        if (idx < 0) return false;

        bool conflicts = _data.AvailableTags.Where((_, i) => i != idx)
            .Any(name => string.Equals(name, newName, StringComparison.OrdinalIgnoreCase));
        if (conflicts) return false;

        _data.AvailableTags[idx] = newName;
        foreach (var key in _data.FolderTags.Keys.ToList())
        {
            var list = _data.FolderTags[key];
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == oldName) list[i] = newName;
            }
        }
        Save();
        return true;
    }

    public void DeleteTag(string name)
    {
        _data.AvailableTags.RemoveAll(t => t == name);
        foreach (var key in _data.FolderTags.Keys.ToList())
        {
            var filtered = _data.FolderTags[key].Where(t => t != name).ToList();
            if (filtered.Count == 0) _data.FolderTags.Remove(key);
            else _data.FolderTags[key] = filtered;
        }
        Save();
    }

    public int FolderCount(string tag) =>
        _data.FolderTags.Values.Count(list => list.Contains(tag, StringComparer.OrdinalIgnoreCase));

    public List<FolderNode> FoldersMatchingTags(ISet<string> selectedTags)
    {
        if (selectedTags.Count == 0) return new List<FolderNode>();
        var results = new List<FolderNode>();
        foreach (var (path, assigned) in _data.FolderTags)
        {
            if (!selectedTags.All(t => assigned.Contains(t, StringComparer.OrdinalIgnoreCase))) continue;
            if (!Directory.Exists(path)) continue;
            results.Add(new FolderNode(path));
        }
        results.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name));
        return results;
    }

    public List<FolderNode> FoldersMatchingSearchQuery(string searchQuery)
    {
        var tokens = FileSystemService.SearchTokens(searchQuery);
        if (tokens.Count == 0) return new List<FolderNode>();
        var results = new List<FolderNode>();
        foreach (var (path, assigned) in _data.FolderTags)
        {
            if (assigned.Count == 0) continue;
            var combined = FileSystemService.SearchKey(string.Join(" ", assigned));
            if (!tokens.All(t => combined.Contains(t, StringComparison.Ordinal))) continue;
            if (!Directory.Exists(path)) continue;
            results.Add(new FolderNode(path));
        }
        results.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name));
        return results;
    }

    private void Load()
    {
        var decoded = AppDataPaths.ReadJson<CaseTagData>(_filePath);
        if (decoded != null)
        {
            var normalized = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (path, tags) in decoded.FolderTags)
            {
                normalized[AppDataPaths.NormalizePathKey(path)] = tags;
            }
            _data = new CaseTagData
            {
                AvailableTags = decoded.AvailableTags.Count > 0 ? decoded.AvailableTags : new List<string>(DefaultTags),
                FolderTags = normalized
            };
        }
        else
        {
            Save();
        }
    }

    private void Save() => AppDataPaths.WriteJsonAtomic(_filePath, _data);
}
