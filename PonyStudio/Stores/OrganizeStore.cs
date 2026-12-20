using System.IO;
using System.Text.Json.Serialization;
using PonyStudio.Models;

namespace PonyStudio.Stores;

public sealed class PhotoOrganizationRecord : IEquatable<PhotoOrganizationRecord>
{
    [JsonPropertyName("rating")]
    public int Rating { get; set; }

    [JsonPropertyName("colorLabel")]
    public ColorLabel ColorLabel { get; set; } = ColorLabel.None;

    [JsonPropertyName("isTagged")]
    public bool IsTagged { get; set; }

    [JsonPropertyName("keywords")]
    public List<string> Keywords { get; set; } = new();

    [JsonPropertyName("categories")]
    public List<string> Categories { get; set; } = new();

    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;

    [JsonIgnore]
    public bool IsDefault =>
        Rating == 0 &&
        ColorLabel == ColorLabel.None &&
        !IsTagged &&
        Keywords.Count == 0 &&
        Categories.Count == 0 &&
        string.IsNullOrEmpty(Note);

    public PhotoOrganizationRecord Clone() => new()
    {
        Rating = Rating,
        ColorLabel = ColorLabel,
        IsTagged = IsTagged,
        Keywords = new List<string>(Keywords),
        Categories = new List<string>(Categories),
        Note = Note
    };

    public bool Equals(PhotoOrganizationRecord? other) =>
        other != null &&
        Rating == other.Rating &&
        ColorLabel == other.ColorLabel &&
        IsTagged == other.IsTagged &&
        Note == other.Note &&
        Keywords.SequenceEqual(other.Keywords) &&
        Categories.SequenceEqual(other.Categories);

    public override bool Equals(object? obj) => Equals(obj as PhotoOrganizationRecord);
    public override int GetHashCode() => HashCode.Combine(Rating, ColorLabel, IsTagged, Note);
}

public sealed class OrganizeStore
{
    public static readonly string[] OrthodonticQuickTags =
    {
        "Ngoài mặt",
        "Trong miệng",
        "X-quang",
        "Nụ cười",
        "Góc nghiêng",
        "Trước ĐT",
        "Đang ĐT",
        "Sau ĐT"
    };

    private readonly string _filePath;
    private readonly string _folderNotesPath;
    private readonly Dictionary<string, PhotoOrganizationRecord> _records = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _folderNotes = new(StringComparer.OrdinalIgnoreCase);

    public OrganizeStore(string? baseDir = null)
    {
        var dir = baseDir ?? AppDataPaths.AppDataDirectory;
        _filePath = Path.Combine(dir, "organize_metadata.json");
        _folderNotesPath = Path.Combine(dir, "patient_notes.json");
        Load();
    }

    public PhotoOrganizationRecord GetRecord(string photoPath)
    {
        var key = AppDataPaths.NormalizePathKey(photoPath);
        return _records.TryGetValue(key, out var rec) ? rec.Clone() : new PhotoOrganizationRecord();
    }

    public void Update(string photoPath, Action<PhotoOrganizationRecord> mutate)
    {
        var key = AppDataPaths.NormalizePathKey(photoPath);
        var current = _records.TryGetValue(key, out var rec) ? rec.Clone() : new PhotoOrganizationRecord();
        mutate(current);
        if (current.IsDefault)
        {
            _records.Remove(key);
        }
        else
        {
            _records[key] = current;
        }
        Save();
    }

    public string GetFolderNote(string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        return _folderNotes.TryGetValue(key, out var note) ? note : string.Empty;
    }

    public void SetFolderNote(string note, string folderPath)
    {
        var key = AppDataPaths.NormalizePathKey(folderPath);
        if (string.IsNullOrWhiteSpace(note))
        {
            _folderNotes.Remove(key);
        }
        else
        {
            _folderNotes[key] = note;
        }
        SaveFolderNotes();
    }

    public void MigratePath(string oldPath, string newPath)
    {
        var oldKey = AppDataPaths.NormalizePathKey(oldPath);
        var newKey = AppDataPaths.NormalizePathKey(newPath);
        if (_records.Remove(oldKey, out var rec))
        {
            _records[newKey] = rec;
            Save();
        }
    }

    private void Load()
    {
        var recs = AppDataPaths.ReadJson<Dictionary<string, PhotoOrganizationRecord>>(_filePath);
        if (recs != null)
        {
            _records.Clear();
            foreach (var (k, v) in recs)
            {
                _records[AppDataPaths.NormalizePathKey(k)] = v;
            }
        }
        var notes = AppDataPaths.ReadJson<Dictionary<string, string>>(_folderNotesPath);
        if (notes != null)
        {
            _folderNotes.Clear();
            foreach (var (k, v) in notes)
            {
                _folderNotes[AppDataPaths.NormalizePathKey(k)] = v;
            }
        }
    }

    private void Save() => AppDataPaths.WriteJsonAtomic(_filePath, _records);
    private void SaveFolderNotes() => AppDataPaths.WriteJsonAtomic(_folderNotesPath, _folderNotes);
}
