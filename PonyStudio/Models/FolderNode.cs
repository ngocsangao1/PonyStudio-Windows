using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace PonyStudio.Models;

public sealed class FolderNode : INotifyPropertyChanged
{
    private bool _isExpanded;
    private bool _isSelected;
    private bool _hasLoadedChildren;
    private ImageSource? _previewCollage;

    public string FullPath { get; }
    public string Name { get; }
    public string IconGlyph { get; }
    public string ParentFolderName { get; }
    public ObservableCollection<FolderNode> Children { get; } = new();
    public ObservableCollection<string> CaseTags { get; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        set { if (_isExpanded != value) { _isExpanded = value; OnPropertyChanged(); } }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public bool HasLoadedChildren
    {
        get => _hasLoadedChildren;
        set { if (_hasLoadedChildren != value) { _hasLoadedChildren = value; OnPropertyChanged(); } }
    }

    public ImageSource? PreviewCollage
    {
        get => _previewCollage;
        set { if (!ReferenceEquals(_previewCollage, value)) { _previewCollage = value; OnPropertyChanged(); } }
    }

    public FolderNode(string fullPath, string? name = null, string iconGlyph = "\uE8B7")
    {
        FullPath = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (FullPath.Length == 2 && FullPath[1] == ':')
        {
            FullPath += Path.DirectorySeparatorChar;
        }
        Name = string.IsNullOrWhiteSpace(name)
            ? (Path.GetFileName(FullPath) is { Length: > 0 } fn ? fn : FullPath)
            : name;
        IconGlyph = iconGlyph;
        var parent = Directory.GetParent(FullPath);
        ParentFolderName = parent?.Name ?? string.Empty;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
