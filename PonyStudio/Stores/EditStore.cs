using System.IO;
using PonyStudio.Models;

namespace PonyStudio.Stores;

public sealed class EditStore
{
    private readonly string _filePath;
    private readonly Dictionary<string, EditRecipe> _recipes = new(StringComparer.OrdinalIgnoreCase);

    public EditStore(string? baseDir = null)
    {
        var dir = baseDir ?? AppDataPaths.AppDataDirectory;
        _filePath = Path.Combine(dir, "edit_recipes.json");
        Load();
    }

    public EditRecipe GetRecipe(string photoPath)
    {
        var key = AppDataPaths.NormalizePathKey(photoPath);
        if (_recipes.TryGetValue(key, out var rec))
        {
            rec.ColorEQ ??= new ColorEQSettings();
            rec.ColorEQ.EnsureLength();
            return rec.Clone();
        }
        return new EditRecipe();
    }

    public bool HasEdits(string photoPath)
    {
        var key = AppDataPaths.NormalizePathKey(photoPath);
        return _recipes.TryGetValue(key, out var rec) && !rec.IsDefault;
    }

    public void SaveRecipe(EditRecipe recipe, string photoPath)
    {
        var key = AppDataPaths.NormalizePathKey(photoPath);
        if (recipe.IsDefault)
        {
            _recipes.Remove(key);
        }
        else
        {
            _recipes[key] = recipe.Clone();
        }
        Save();
    }

    public void RevertToOriginal(string photoPath)
    {
        var key = AppDataPaths.NormalizePathKey(photoPath);
        if (_recipes.Remove(key))
        {
            Save();
        }
    }

    public void MigratePath(string oldPath, string newPath)
    {
        var oldKey = AppDataPaths.NormalizePathKey(oldPath);
        var newKey = AppDataPaths.NormalizePathKey(newPath);
        if (_recipes.Remove(oldKey, out var rec))
        {
            _recipes[newKey] = rec;
            Save();
        }
    }

    private void Load()
    {
        var decoded = AppDataPaths.ReadJson<Dictionary<string, EditRecipe>>(_filePath);
        if (decoded == null) return;
        _recipes.Clear();
        foreach (var (k, v) in decoded)
        {
            v.ColorEQ ??= new ColorEQSettings();
            v.ColorEQ.EnsureLength();
            _recipes[AppDataPaths.NormalizePathKey(k)] = v;
        }
    }

    private void Save() => AppDataPaths.WriteJsonAtomic(_filePath, _recipes);
}
