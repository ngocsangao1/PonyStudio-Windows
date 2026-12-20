using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PonyStudio.Models;
using PonyStudio.Services;
using PonyStudio.Stores;
using SkiaSharp;

namespace PonyStudio.State;

public sealed class CaseTagDisplayItem
{
    public string Name { get; set; } = string.Empty;
    public int Count { get; set; }
    public bool IsSelected { get; set; }
}

public sealed class AppState : INotifyPropertyChanged
{
    public FolderOrderStore FolderOrderStore { get; } = new();
    public CaseTagStore CaseTagStore { get; } = new();
    public EditStore EditStore { get; } = new();
    public OrganizeStore OrganizeStore { get; } = new();
    public FavoritesStore FavoritesStore { get; } = new();
    public AppSettingsStore SettingsStore { get; } = new();

    private AppMode _activeMode = AppMode.Manage;
    private string _currentFolder = string.Empty;
    private readonly List<string> _history = new();
    private int _historyIndex = -1;

    private bool _showLeftSidebar = true;
    private bool _showRightSidebar; // Default OFF matching Mac spec
    private bool _favoritesExpanded = true;
    private bool _caseTagsExpanded = true;
    private bool _localExpanded = true;
    private InspectorTab _inspectorTab = InspectorTab.Organize;
    private ManageFocusArea _manageFocusArea = ManageFocusArea.Browser;

    private string _searchText = string.Empty;
    private bool _searchExactMatch;
    private PhotoSortField _sortField = PhotoSortField.Name;
    private bool _sortAscending = true;
    private int _filterMinRating;
    private ColorLabel? _filterColorLabel;
    private bool _filterTaggedOnly;
    private double _thumbnailSize = 175.0;

    private bool _isScanning;
    private bool _isSavingDevelop;
    private string? _toastMessage;
    private string _statusBarText = string.Empty;

    private PhotoItem? _selectedPhoto;
    private PhotoExifMetadata _selectedExif = new();
    private HistogramData _selectedHistogram = HistogramData.Empty;
    private string _currentFolderNote = string.Empty;
    private string _selectedPhotoNote = string.Empty;

    // View mode
    private ImageSource? _viewModeImage;
    private bool _viewModeShowFilmstrip = true;

    // Compare mode (50/50 split)
    private readonly string?[] _compareSlotPaths = new string?[2];
    private ImageSource? _compareLeftImage;
    private ImageSource? _compareRightImage;
    private int _compareActiveSlot;
    private bool _compareSyncZoom = true;

    // Develop mode
    private SKBitmap? _developBaseBitmap;
    private SKBitmap? _developPreWbBitmap;
    private ImageSource? _developPreviewImage;
    private ImageSource? _developOriginalImage;
    private string? _developLoadedPhotoPath;
    private EditRecipe _developDraftRecipe = new();
    private EditRecipe _developSessionInitialRecipe = new();
    private bool _developHasUnsavedChanges;
    private bool _developShowOriginal;
    private bool _developCropMode;
    private bool _developWBPickerMode;
    private bool _developColorEQExpanded = true;
    private ColorEQTab _developColorEQTab = ColorEQTab.Saturation;
    private EditRecipe? _copiedRecipe;

    private CancellationTokenSource? _scanCts;
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _metadataCts;
    private CancellationTokenSource? _viewCts;
    private CancellationTokenSource? _developCts;
    private CancellationTokenSource? _toastCts;

    public ObservableCollection<FolderNode> Favorites { get; } = new();
    public ObservableCollection<FolderNode> LocalRoots { get; } = new();
    public ObservableCollection<CaseTagDisplayItem> CaseTagItems { get; } = new();
    public HashSet<string> SelectedCaseTags { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<FolderNode> DisplayedSubfolders { get; } = new();
    public ObservableCollection<PhotoItem> DisplayedPhotos { get; } = new();
    private List<FolderNode> _allSubfolders = new();
    private List<PhotoItem> _allPhotos = new();

    public HashSet<string> SelectedPhotoPaths { get; } = new(StringComparer.OrdinalIgnoreCase);
    private string? _selectionAnchorPath;

    public event Action? RequestSidebarScrollToSelected;
    public event Action? DevelopRecipeChanged;
    public event Action? CompareImagesChanged;

    public AppState()
    {
        _thumbnailSize = Math.Clamp(SettingsStore.Settings.ThumbnailSize, 64, 420);
        ReloadFavorites();
        ReloadLocalRoots();
        RefreshCaseTagItems();

        var initial = SettingsStore.Settings.LastOpenedFolderPath;
        if (string.IsNullOrWhiteSpace(initial) || !Directory.Exists(initial))
        {
            initial = Favorites.FirstOrDefault()?.FullPath
                      ?? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        }
        if (string.IsNullOrWhiteSpace(initial) || !Directory.Exists(initial))
        {
            initial = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        Navigate(initial, recordHistory: true);
    }

    // Properties
    public AppMode ActiveMode
    {
        get => _activeMode;
        set
        {
            if (_activeMode == value) return;
            var old = _activeMode;
            if (old == AppMode.Develop && value != AppMode.Develop)
            {
                AutoSaveDevelopIfNeeded();
                DevelopCropMode = false;
                DevelopWBPickerMode = false;
            }
            _activeMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsManageMode));
            OnPropertyChanged(nameof(IsViewMode));
            OnPropertyChanged(nameof(IsCompareMode));
            OnPropertyChanged(nameof(IsDevelopMode));

            if (value == AppMode.View) _ = LoadViewModeImageAsync();
            else if (value == AppMode.Compare) EnsureCompareSlotsLoaded();
            else if (value == AppMode.Develop) _ = LoadDevelopSessionAsync();
        }
    }

    public bool IsManageMode => ActiveMode == AppMode.Manage;
    public bool IsViewMode => ActiveMode == AppMode.View;
    public bool IsCompareMode => ActiveMode == AppMode.Compare;
    public bool IsDevelopMode => ActiveMode == AppMode.Develop;

    public string CurrentFolder
    {
        get => _currentFolder;
        private set
        {
            if (_currentFolder != value)
            {
                _currentFolder = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(WindowTitle));
                OnPropertyChanged(nameof(CurrentFolderName));
                OnPropertyChanged(nameof(IsCurrentFolderPinned));
            }
        }
    }

    public string CurrentFolderName =>
        string.IsNullOrWhiteSpace(CurrentFolder)
            ? "PonyStudio"
            : (Path.GetFileName(CurrentFolder) is { Length: > 0 } n ? n : CurrentFolder);

    public string WindowTitle => $"{CurrentFolderName} — PonyStudio";
    public bool IsCurrentFolderPinned => !string.IsNullOrEmpty(CurrentFolder) && FavoritesStore.IsPinned(CurrentFolder);
    public bool CanGoBack => _historyIndex > 0;
    public bool CanGoForward => _historyIndex >= 0 && _historyIndex < _history.Count - 1;

    public bool ShowLeftSidebar { get => _showLeftSidebar; set { if (_showLeftSidebar != value) { _showLeftSidebar = value; OnPropertyChanged(); } } }
    public bool ShowRightSidebar { get => _showRightSidebar; set { if (_showRightSidebar != value) { _showRightSidebar = value; OnPropertyChanged(); } } }
    public bool FavoritesExpanded { get => _favoritesExpanded; set { if (_favoritesExpanded != value) { _favoritesExpanded = value; OnPropertyChanged(); } } }
    public bool CaseTagsExpanded { get => _caseTagsExpanded; set { if (_caseTagsExpanded != value) { _caseTagsExpanded = value; OnPropertyChanged(); } } }
    public bool LocalExpanded { get => _localExpanded; set { if (_localExpanded != value) { _localExpanded = value; OnPropertyChanged(); } } }
    public InspectorTab InspectorTab { get => _inspectorTab; set { if (_inspectorTab != value) { _inspectorTab = value; OnPropertyChanged(); } } }
    public ManageFocusArea ManageFocusArea { get => _manageFocusArea; set { if (_manageFocusArea != value) { _manageFocusArea = value; OnPropertyChanged(); } } }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (_searchText != value)
            {
                _searchText = value ?? string.Empty;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSearchText));
                if (!string.IsNullOrEmpty(_searchText) && ActiveMode != AppMode.Manage)
                {
                    ActiveMode = AppMode.Manage;
                }
                _ = ApplyFiltersAndSearchAsync();
            }
        }
    }

    public bool HasSearchText => !string.IsNullOrEmpty(SearchText);
    public bool HasCaseTagFilter => SelectedCaseTags.Count > 0;
    public string ActiveCaseTagBannerText => SelectedCaseTags.Count == 0
        ? string.Empty
        : $"Đang lọc theo nhãn (VÀ): {string.Join(" + ", SelectedCaseTags)} ({DisplayedSubfolders.Count} ca bệnh)";

    public bool SearchExactMatch
    {
        get => _searchExactMatch;
        set { if (_searchExactMatch != value) { _searchExactMatch = value; OnPropertyChanged(); _ = ApplyFiltersAndSearchAsync(); } }
    }

    public PhotoSortField SortField
    {
        get => _sortField;
        set { if (_sortField != value) { _sortField = value; OnPropertyChanged(); RebuildDisplayedPhotos(); } }
    }

    public bool SortAscending
    {
        get => _sortAscending;
        set { if (_sortAscending != value) { _sortAscending = value; OnPropertyChanged(); RebuildDisplayedPhotos(); } }
    }

    public int FilterMinRating
    {
        get => _filterMinRating;
        set { if (_filterMinRating != value) { _filterMinRating = value; OnPropertyChanged(); RebuildDisplayedPhotos(); } }
    }

    public ColorLabel? FilterColorLabel
    {
        get => _filterColorLabel;
        set { if (_filterColorLabel != value) { _filterColorLabel = value; OnPropertyChanged(); RebuildDisplayedPhotos(); } }
    }

    public bool FilterTaggedOnly
    {
        get => _filterTaggedOnly;
        set { if (_filterTaggedOnly != value) { _filterTaggedOnly = value; OnPropertyChanged(); RebuildDisplayedPhotos(); } }
    }

    public double ThumbnailSize
    {
        get => _thumbnailSize;
        set
        {
            var clamped = Math.Clamp(value, 64, 420);
            if (Math.Abs(_thumbnailSize - clamped) > 0.5)
            {
                _thumbnailSize = clamped;
                OnPropertyChanged();
                SettingsStore.Settings.ThumbnailSize = clamped;
                SettingsStore.Save();
            }
        }
    }

    public bool IsScanning { get => _isScanning; private set { if (_isScanning != value) { _isScanning = value; OnPropertyChanged(); } } }
    public bool IsSavingDevelop { get => _isSavingDevelop; private set { if (_isSavingDevelop != value) { _isSavingDevelop = value; OnPropertyChanged(); } } }
    public string? ToastMessage { get => _toastMessage; private set { if (_toastMessage != value) { _toastMessage = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasToast)); } } }
    public bool HasToast => !string.IsNullOrEmpty(ToastMessage);

    public string StatusBarText { get => _statusBarText; private set { if (_statusBarText != value) { _statusBarText = value; OnPropertyChanged(); } } }

    public PhotoItem? SelectedPhoto
    {
        get => _selectedPhoto;
        private set
        {
            if (!ReferenceEquals(_selectedPhoto, value))
            {
                _selectedPhoto = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSelectedPhoto));
                _selectedPhotoNote = value != null ? OrganizeStore.GetRecord(value.FullPath).Note : string.Empty;
                OnPropertyChanged(nameof(SelectedPhotoNote));
                _ = LoadSelectedPhotoMetadataAsync();
                UpdateStatusBar();
            }
        }
    }

    public bool HasSelectedPhoto => SelectedPhoto != null;
    public PhotoExifMetadata SelectedExif { get => _selectedExif; private set { _selectedExif = value; OnPropertyChanged(); UpdateStatusBar(); } }
    public HistogramData SelectedHistogram { get => _selectedHistogram; private set { _selectedHistogram = value; OnPropertyChanged(); } }

    public string CurrentFolderNote
    {
        get => _currentFolderNote;
        set
        {
            if (_currentFolderNote != value)
            {
                _currentFolderNote = value ?? string.Empty;
                OnPropertyChanged();
                if (!string.IsNullOrEmpty(CurrentFolder))
                {
                    OrganizeStore.SetFolderNote(_currentFolderNote, CurrentFolder);
                }
            }
        }
    }

    public string SelectedPhotoNote
    {
        get => _selectedPhotoNote;
        set
        {
            if (_selectedPhotoNote != value)
            {
                _selectedPhotoNote = value ?? string.Empty;
                OnPropertyChanged();
                if (SelectedPhoto != null)
                {
                    OrganizeStore.Update(SelectedPhoto.FullPath, r => r.Note = _selectedPhotoNote);
                }
            }
        }
    }

    public ImageSource? ViewModeImage { get => _viewModeImage; private set { _viewModeImage = value; OnPropertyChanged(); } }
    public bool ViewModeShowFilmstrip { get => _viewModeShowFilmstrip; set { if (_viewModeShowFilmstrip != value) { _viewModeShowFilmstrip = value; OnPropertyChanged(); } } }

    public ImageSource? CompareLeftImage { get => _compareLeftImage; private set { _compareLeftImage = value; OnPropertyChanged(); } }
    public ImageSource? CompareRightImage { get => _compareRightImage; private set { _compareRightImage = value; OnPropertyChanged(); } }
    public string CompareLeftTitle => _compareSlotPaths[0] != null ? Path.GetFileName(_compareSlotPaths[0]) : "Chưa chọn ảnh trái";
    public string CompareRightTitle => _compareSlotPaths[1] != null ? Path.GetFileName(_compareSlotPaths[1]) : "Chưa chọn ảnh phải";
    public int CompareActiveSlot { get => _compareActiveSlot; set { if (_compareActiveSlot != value) { _compareActiveSlot = value; OnPropertyChanged(); } } }
    public bool CompareSyncZoom { get => _compareSyncZoom; set { if (_compareSyncZoom != value) { _compareSyncZoom = value; OnPropertyChanged(); } } }

    public EditRecipe DevelopDraftRecipe => _developDraftRecipe;
    public ImageSource? DevelopPreviewImage { get => _developPreviewImage; private set { _developPreviewImage = value; OnPropertyChanged(); } }
    public ImageSource? DevelopOriginalImage { get => _developOriginalImage; private set { _developOriginalImage = value; OnPropertyChanged(); } }
    public bool DevelopShowOriginal { get => _developShowOriginal; set { if (_developShowOriginal != value) { _developShowOriginal = value; OnPropertyChanged(); } } }
    public bool DevelopCropMode
    {
        get => _developCropMode;
        set
        {
            if (_developCropMode != value)
            {
                _developCropMode = value;
                if (value) DevelopWBPickerMode = false;
                OnPropertyChanged();
                ScheduleDevelopRender();
            }
        }
    }

    public bool DevelopWBPickerMode
    {
        get => _developWBPickerMode;
        set
        {
            if (_developWBPickerMode != value)
            {
                _developWBPickerMode = value;
                if (value) DevelopCropMode = false;
                OnPropertyChanged();
            }
        }
    }

    public bool DevelopColorEQExpanded { get => _developColorEQExpanded; set { if (_developColorEQExpanded != value) { _developColorEQExpanded = value; OnPropertyChanged(); } } }
    public ColorEQTab DevelopColorEQTab { get => _developColorEQTab; set { if (_developColorEQTab != value) { _developColorEQTab = value; OnPropertyChanged(); } } }
    public bool HasCopiedRecipe => _copiedRecipe != null;

    // Navigation & Sidebar
    public void ReloadFavorites()
    {
        Favorites.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pinned in FavoritesStore.PinnedFolders())
        {
            if (seen.Add(pinned.FullPath)) Favorites.Add(pinned);
        }
        foreach (var def in FileSystemService.DefaultFavorites())
        {
            if (seen.Add(def.FullPath)) Favorites.Add(def);
        }
        OnPropertyChanged(nameof(IsCurrentFolderPinned));
    }

    public void ReloadLocalRoots()
    {
        LocalRoots.Clear();
        foreach (var root in FileSystemService.DefaultLocalRoots())
        {
            LocalRoots.Add(root);
        }
    }

    public void EnsureChildrenLoaded(FolderNode node)
    {
        if (node.HasLoadedChildren) return;
        node.HasLoadedChildren = true;
        node.Children.Clear();
        foreach (var child in FileSystemService.ChildFolders(node.FullPath))
        {
            node.Children.Add(child);
        }
    }

    public void Navigate(string folderPath, bool recordHistory = true)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return;
        var norm = AppDataPaths.NormalizePathKey(folderPath);

        // Clicking the already-open folder does NOT reload/flicker, just focuses sidebar & clears photo highlight
        if (string.Equals(norm, CurrentFolder, StringComparison.OrdinalIgnoreCase) && SelectedCaseTags.Count == 0 && string.IsNullOrEmpty(SearchText))
        {
            ManageFocusArea = ManageFocusArea.Sidebar;
            ClearSelection();
            return;
        }

        if (ActiveMode == AppMode.Develop)
        {
            AutoSaveDevelopIfNeeded();
        }

        SelectedCaseTags.Clear();
        RefreshCaseTagItems();
        OnPropertyChanged(nameof(HasCaseTagFilter));
        OnPropertyChanged(nameof(ActiveCaseTagBannerText));

        if (!string.IsNullOrEmpty(_searchText))
        {
            _searchText = string.Empty;
            OnPropertyChanged(nameof(SearchText));
            OnPropertyChanged(nameof(HasSearchText));
        }

        CurrentFolder = norm;
        SettingsStore.Settings.LastOpenedFolderPath = norm;
        SettingsStore.Save();

        _currentFolderNote = OrganizeStore.GetFolderNote(norm);
        OnPropertyChanged(nameof(CurrentFolderNote));

        if (recordHistory)
        {
            if (_historyIndex < _history.Count - 1)
            {
                _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
            }
            if (_history.Count == 0 || !string.Equals(_history[^1], norm, StringComparison.OrdinalIgnoreCase))
            {
                _history.Add(norm);
                _historyIndex = _history.Count - 1;
            }
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoForward));
        }

        ExpandAndSelectInLocalTree(norm);
        _ = ScanCurrentFolderAsync();
    }

    public void GoBack()
    {
        if (!CanGoBack) return;
        _historyIndex--;
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        Navigate(_history[_historyIndex], recordHistory: false);
    }

    public void GoForward()
    {
        if (!CanGoForward) return;
        _historyIndex++;
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        Navigate(_history[_historyIndex], recordHistory: false);
    }

    public void RefreshCurrentFolder()
    {
        ThumbnailCache.Shared.Clear();
        _ = ScanCurrentFolderAsync();
        ShowToast("Đã làm mới thư mục");
    }

    private void ExpandAndSelectInLocalTree(string targetPath)
    {
        ClearTreeSelection(LocalRoots);
        foreach (var root in LocalRoots)
        {
            if (TryExpandPath(root, targetPath))
            {
                RequestSidebarScrollToSelected?.Invoke();
                return;
            }
        }
    }

    private static void ClearTreeSelection(IEnumerable<FolderNode> nodes)
    {
        foreach (var n in nodes)
        {
            n.IsSelected = false;
            ClearTreeSelection(n.Children);
        }
    }

    private bool TryExpandPath(FolderNode current, string targetPath)
    {
        var curNorm = AppDataPaths.NormalizePathKey(current.FullPath);
        if (string.Equals(curNorm, targetPath, StringComparison.OrdinalIgnoreCase))
        {
            current.IsSelected = true;
            return true;
        }

        var prefix = curNorm.EndsWith(Path.DirectorySeparatorChar) ? curNorm : curNorm + Path.DirectorySeparatorChar;
        if (!targetPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        EnsureChildrenLoaded(current);
        current.IsExpanded = true;
        foreach (var child in current.Children)
        {
            if (TryExpandPath(child, targetPath)) return true;
        }
        return false;
    }

    public List<FolderNode> GetVisibleLocalTreeNodes()
    {
        var list = new List<FolderNode>();
        void Walk(IEnumerable<FolderNode> nodes)
        {
            foreach (var n in nodes)
            {
                list.Add(n);
                if (n.IsExpanded) Walk(n.Children);
            }
        }
        Walk(LocalRoots);
        return list;
    }

    public bool StepSidebarFolder(int delta)
    {
        var visible = GetVisibleLocalTreeNodes();
        if (visible.Count == 0) return false;
        int idx = visible.FindIndex(n => string.Equals(n.FullPath, CurrentFolder, StringComparison.OrdinalIgnoreCase));
        int next = idx < 0 ? 0 : Math.Clamp(idx + delta, 0, visible.Count - 1);
        if (next == idx) return false;
        Navigate(visible[next].FullPath);
        ManageFocusArea = ManageFocusArea.Sidebar;
        return true;
    }

    private async Task ScanCurrentFolderAsync()
    {
        _scanCts?.Cancel();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;
        var folder = CurrentFolder;

        IsScanning = true;
        try
        {
            var (subs, photos) = await Task.Run(() =>
            {
                var s = FileSystemService.ChildFolders(folder);
                var p = FileSystemService.ScanPhotos(folder);
                return (s, p);
            }, ct);

            if (ct.IsCancellationRequested) return;

            foreach (var p in photos)
            {
                var rec = OrganizeStore.GetRecord(p.FullPath);
                p.Rating = rec.Rating;
                p.ColorLabel = rec.ColorLabel;
                p.IsTagged = rec.IsTagged;
                p.HasEdits = EditStore.HasEdits(p.FullPath) || OriginalBackupStore.HasBackup(p.FullPath);
            }

            foreach (var sub in subs)
            {
                PopulateFolderTags(sub);
            }

            _allSubfolders = subs;
            _allPhotos = photos;

            // Auto-switch to Custom sort if folder has saved custom order
            _sortField = FolderOrderStore.HasCustomOrder(folder) ? PhotoSortField.Custom : PhotoSortField.Name;
            OnPropertyChanged(nameof(SortField));

            SelectedPhotoPaths.Clear();
            SelectedPhoto = null;
            RebuildDisplayedSubfolders(_allSubfolders);
            RebuildDisplayedPhotos();

            _ = LoadFolderCollagesAsync(DisplayedSubfolders.ToList(), ct);
            _ = LoadThumbnailsAsync(DisplayedPhotos.ToList(), ct);
        }
        catch (OperationCanceledException) { }
        finally
        {
            IsScanning = false;
            UpdateStatusBar();
        }
    }

    private void PopulateFolderTags(FolderNode node)
    {
        node.CaseTags.Clear();
        foreach (var t in CaseTagStore.TagsFor(node.FullPath))
        {
            node.CaseTags.Add(t);
        }
    }

    private async Task LoadFolderCollagesAsync(List<FolderNode> folders, CancellationToken ct)
    {
        foreach (var f in folders)
        {
            if (ct.IsCancellationRequested) return;
            var img = await ThumbnailCache.Shared.LoadFolderCollageAsync(f.FullPath, FolderOrderStore, ct);
            if (img != null && !ct.IsCancellationRequested)
            {
                f.PreviewCollage = img;
            }
        }
    }

    private async Task LoadThumbnailsAsync(List<PhotoItem> photos, CancellationToken ct)
    {
        foreach (var p in photos)
        {
            if (ct.IsCancellationRequested) return;
            var bmp = await ThumbnailCache.Shared.LoadThumbnailAsync(p.FullPath, 600, ct);
            if (bmp != null && !ct.IsCancellationRequested)
            {
                p.Thumbnail = bmp;
            }
        }
    }

    private void RebuildDisplayedSubfolders(List<FolderNode> folders)
    {
        DisplayedSubfolders.Clear();
        foreach (var f in folders)
        {
            PopulateFolderTags(f);
            DisplayedSubfolders.Add(f);
        }
        OnPropertyChanged(nameof(ActiveCaseTagBannerText));
        UpdateStatusBar();
    }

    public void RebuildDisplayedPhotos()
    {
        IEnumerable<PhotoItem> query = _allPhotos;

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var tokens = FileSystemService.SearchTokens(SearchText);
            if (tokens.Count > 0)
            {
                query = query.Where(p =>
                {
                    var note = OrganizeStore.GetRecord(p.FullPath).Note;
                    var combined = FileSystemService.SearchKey($"{p.FileName} {note}");
                    return tokens.All(t => combined.Contains(t, StringComparison.Ordinal));
                });
            }
        }

        if (FilterMinRating > 0) query = query.Where(p => p.Rating >= FilterMinRating);
        if (FilterColorLabel.HasValue && FilterColorLabel.Value != ColorLabel.None)
            query = query.Where(p => p.ColorLabel == FilterColorLabel.Value);
        if (FilterTaggedOnly) query = query.Where(p => p.IsTagged);

        var list = query.ToList();

        if (SortField == PhotoSortField.Custom)
        {
            var order = FolderOrderStore.GetCustomOrder(CurrentFolder);
            if (order is { Count: > 0 })
            {
                var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < order.Count; i++) rank.TryAdd(order[i], i);
                list.Sort((a, b) =>
                {
                    bool ha = rank.TryGetValue(a.FileName, out int ia);
                    bool hb = rank.TryGetValue(b.FileName, out int ib);
                    if (ha && hb) return ia.CompareTo(ib);
                    if (ha) return -1;
                    if (hb) return 1;
                    return NaturalStringComparer.Instance.Compare(a.FileName, b.FileName);
                });
            }
            else
            {
                list.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.FileName, b.FileName));
            }
        }
        else
        {
            Comparison<PhotoItem> cmp = SortField switch
            {
                PhotoSortField.Name => (a, b) => NaturalStringComparer.Instance.Compare(a.FileName, b.FileName),
                PhotoSortField.DateModified => (a, b) => a.DateModified.CompareTo(b.DateModified),
                PhotoSortField.DateCreated => (a, b) => a.DateCreated.CompareTo(b.DateCreated),
                PhotoSortField.FileSize => (a, b) => a.FileSize.CompareTo(b.FileSize),
                PhotoSortField.Format => (a, b) => string.Compare(a.FormatBadge, b.FormatBadge, StringComparison.OrdinalIgnoreCase),
                PhotoSortField.Rating => (a, b) => a.Rating.CompareTo(b.Rating),
                _ => (a, b) => NaturalStringComparer.Instance.Compare(a.FileName, b.FileName)
            };
            list.Sort((a, b) => SortAscending ? cmp(a, b) : cmp(b, a));
        }

        DisplayedPhotos.Clear();
        foreach (var p in list)
        {
            p.IsSelected = SelectedPhotoPaths.Contains(p.FullPath);
            DisplayedPhotos.Add(p);
        }
        UpdateStatusBar();
    }

    private async Task ApplyFiltersAndSearchAsync()
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var ct = _searchCts.Token;

        RebuildDisplayedPhotos();

        if (SelectedCaseTags.Count > 0)
        {
            var matched = CaseTagStore.FoldersMatchingTags(SelectedCaseTags);
            RebuildDisplayedSubfolders(matched);
            _ = LoadFolderCollagesAsync(matched, ct);
            return;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            RebuildDisplayedSubfolders(_allSubfolders);
            return;
        }

        var raw = SearchText;
        var exact = SearchExactMatch;
        var current = CurrentFolder;
        var pinned = FavoritesStore.PinnedFolders();

        try
        {
            await Task.Delay(120, ct);
            var matchedFolders = await Task.Run(() =>
            {
                var hits = FileSystemService.SearchSubfolders(current, raw, exact, maxDepth: 3, limit: 100);
                if (hits.Count == 0)
                {
                    var fallbackRoots = FileSystemService.SmartFallbackSearchRoots(current, pinned);
                    hits = FileSystemService.SearchSubfolders(fallbackRoots, raw, exact, maxDepth: 3, limit: 100);
                }

                // Also merge folders matching Case Tags
                var tagHits = CaseTagStore.FoldersMatchingSearchQuery(raw);
                var seen = new HashSet<string>(hits.Select(h => h.FullPath), StringComparer.OrdinalIgnoreCase);
                foreach (var th in tagHits)
                {
                    if (seen.Add(th.FullPath)) hits.Add(th);
                }
                return hits;
            }, ct);

            if (ct.IsCancellationRequested) return;
            RebuildDisplayedSubfolders(matchedFolders);
            _ = LoadFolderCollagesAsync(matchedFolders, ct);
        }
        catch (OperationCanceledException) { }
    }

    // Case Tags
    public void RefreshCaseTagItems()
    {
        CaseTagItems.Clear();
        foreach (var tag in CaseTagStore.AllTags())
        {
            CaseTagItems.Add(new CaseTagDisplayItem
            {
                Name = tag,
                Count = CaseTagStore.FolderCount(tag),
                IsSelected = SelectedCaseTags.Contains(tag)
            });
        }
        OnPropertyChanged(nameof(HasCaseTagFilter));
        OnPropertyChanged(nameof(ActiveCaseTagBannerText));
    }

    public void ClickCaseTag(string tag, bool isCtrlHeld)
    {
        if (isCtrlHeld)
        {
            if (!SelectedCaseTags.Add(tag)) SelectedCaseTags.Remove(tag);
        }
        else
        {
            if (SelectedCaseTags.Count == 1 && SelectedCaseTags.Contains(tag))
            {
                SelectedCaseTags.Clear();
            }
            else
            {
                SelectedCaseTags.Clear();
                SelectedCaseTags.Add(tag);
            }
        }

        ActiveMode = AppMode.Manage;
        RefreshCaseTagItems();
        _ = ApplyFiltersAndSearchAsync();
    }

    public void ClearCaseTagFilter()
    {
        SelectedCaseTags.Clear();
        RefreshCaseTagItems();
        _ = ApplyFiltersAndSearchAsync();
    }

    public void AddCaseTag(string name)
    {
        if (CaseTagStore.AddTag(name) != null)
        {
            RefreshCaseTagItems();
            ShowToast($"Đã thêm nhãn \"{name.Trim()}\"");
        }
    }

    public void RenameCaseTag(string oldName, string newName)
    {
        if (CaseTagStore.RenameTag(oldName, newName))
        {
            if (SelectedCaseTags.Remove(oldName)) SelectedCaseTags.Add(newName.Trim());
            RefreshCaseTagItems();
            foreach (var f in DisplayedSubfolders) PopulateFolderTags(f);
            ShowToast($"Đã đổi tên nhãn thành \"{newName.Trim()}\"");
        }
    }

    public void DeleteCaseTag(string name)
    {
        CaseTagStore.DeleteTag(name);
        SelectedCaseTags.Remove(name);
        RefreshCaseTagItems();
        foreach (var f in DisplayedSubfolders) PopulateFolderTags(f);
        if (SelectedCaseTags.Count == 0) _ = ApplyFiltersAndSearchAsync();
        ShowToast($"Đã xóa nhãn \"{name}\"");
    }

    public void ToggleCaseTagForFolder(string tag, string folderPath)
    {
        CaseTagStore.ToggleTag(tag, folderPath);
        RefreshCaseTagItems();
        foreach (var f in DisplayedSubfolders.Where(x => string.Equals(x.FullPath, folderPath, StringComparison.OrdinalIgnoreCase)))
        {
            PopulateFolderTags(f);
        }
    }

    public void TogglePinFavorite(string folderPath)
    {
        FavoritesStore.TogglePin(folderPath);
        ReloadFavorites();
        ShowToast(FavoritesStore.IsPinned(folderPath) ? "Đã ghim vào Favorites" : "Đã bỏ ghim Favorites");
    }

    // Selection & Custom Sort Drag-and-Drop
    public void ClickPhoto(PhotoItem item, bool isCtrl, bool isShift)
    {
        ManageFocusArea = ManageFocusArea.Browser;

        if (isShift && _selectionAnchorPath != null)
        {
            int anchorIdx = DisplayedPhotos.ToList().FindIndex(p => string.Equals(p.FullPath, _selectionAnchorPath, StringComparison.OrdinalIgnoreCase));
            int targetIdx = DisplayedPhotos.IndexOf(item);
            if (anchorIdx >= 0 && targetIdx >= 0)
            {
                int min = Math.Min(anchorIdx, targetIdx);
                int max = Math.Max(anchorIdx, targetIdx);
                if (!isCtrl) SelectedPhotoPaths.Clear();
                for (int i = min; i <= max; i++) SelectedPhotoPaths.Add(DisplayedPhotos[i].FullPath);
            }
        }
        else if (isCtrl)
        {
            if (!SelectedPhotoPaths.Add(item.FullPath))
            {
                SelectedPhotoPaths.Remove(item.FullPath);
            }
            _selectionAnchorPath = item.FullPath;
        }
        else
        {
            SelectedPhotoPaths.Clear();
            SelectedPhotoPaths.Add(item.FullPath);
            _selectionAnchorPath = item.FullPath;
        }

        SyncSelectionVisuals(item);
        if (ActiveMode == AppMode.View) _ = LoadViewModeImageAsync();
        else if (ActiveMode == AppMode.Develop)
        {
            AutoSaveDevelopIfNeeded();
            _ = LoadDevelopSessionAsync();
        }
    }

    public void SetSelectionFromMarquee(IEnumerable<PhotoItem> hits)
    {
        ManageFocusArea = ManageFocusArea.Browser;
        SelectedPhotoPaths.Clear();
        PhotoItem? first = null;
        foreach (var h in hits)
        {
            first ??= h;
            SelectedPhotoPaths.Add(h.FullPath);
        }
        SyncSelectionVisuals(first);
    }

    public void ClearSelection()
    {
        SelectedPhotoPaths.Clear();
        SyncSelectionVisuals(null);
    }

    private void SyncSelectionVisuals(PhotoItem? primary)
    {
        foreach (var p in DisplayedPhotos)
        {
            p.IsSelected = SelectedPhotoPaths.Contains(p.FullPath);
        }
        SelectedPhoto = primary != null && SelectedPhotoPaths.Contains(primary.FullPath)
            ? primary
            : DisplayedPhotos.FirstOrDefault(p => SelectedPhotoPaths.Contains(p.FullPath));
        UpdateStatusBar();
    }

    public void SelectNextPhoto()
    {
        if (DisplayedPhotos.Count == 0) return;
        int idx = SelectedPhoto != null ? DisplayedPhotos.IndexOf(SelectedPhoto) : -1;
        int next = Math.Min(DisplayedPhotos.Count - 1, idx + 1);
        ClickPhoto(DisplayedPhotos[next], false, false);
    }

    public void SelectPreviousPhoto()
    {
        if (DisplayedPhotos.Count == 0) return;
        int idx = SelectedPhoto != null ? DisplayedPhotos.IndexOf(SelectedPhoto) : DisplayedPhotos.Count;
        int prev = Math.Max(0, idx - 1);
        ClickPhoto(DisplayedPhotos[prev], false, false);
    }

    public void StepPhotoVertically(int rowDelta, int columns)
    {
        if (DisplayedPhotos.Count == 0 || columns <= 0) return;
        int idx = SelectedPhoto != null ? DisplayedPhotos.IndexOf(SelectedPhoto) : 0;
        int next = Math.Clamp(idx + rowDelta * columns, 0, DisplayedPhotos.Count - 1);
        ClickPhoto(DisplayedPhotos[next], false, false);
    }

    /// <summary>
    /// Reorders 1 or multiple selected photos to before/after `target` and saves permanently to folder_orders.json.
    /// </summary>
    public void MovePhotosByDrag(IReadOnlyList<string> draggedPaths, PhotoItem target, DropEdge edge)
    {
        if (draggedPaths.Count == 0) return;
        var draggedSet = new HashSet<string>(draggedPaths, StringComparer.OrdinalIgnoreCase);
        if (draggedSet.Contains(target.FullPath)) return;

        var currentList = DisplayedPhotos.ToList();
        var movingItems = currentList.Where(p => draggedSet.Contains(p.FullPath)).ToList();
        if (movingItems.Count == 0) return;

        var remaining = currentList.Where(p => !draggedSet.Contains(p.FullPath)).ToList();
        int targetIdx = remaining.FindIndex(p => string.Equals(p.FullPath, target.FullPath, StringComparison.OrdinalIgnoreCase));
        if (targetIdx < 0) return;
        if (edge == DropEdge.Trailing) targetIdx++;

        remaining.InsertRange(targetIdx, movingItems);

        FolderOrderStore.SaveOrder(remaining.Select(p => p.FileName), CurrentFolder);
        _sortField = PhotoSortField.Custom;
        OnPropertyChanged(nameof(SortField));

        DisplayedPhotos.Clear();
        foreach (var p in remaining)
        {
            p.IsDropTargetLeading = false;
            p.IsDropTargetTrailing = false;
            DisplayedPhotos.Add(p);
        }

        ShowToast(movingItems.Count > 1
            ? $"Đã sắp xếp lại {movingItems.Count} ảnh (Thủ công)"
            : "Đã lưu thứ tự ảnh thủ công");
    }

    // File operations
    public bool CreatePatientFolder(string folderName)
    {
        var clean = folderName.Trim();
        if (string.IsNullOrEmpty(clean) || string.IsNullOrEmpty(CurrentFolder)) return false;
        try
        {
            var newPath = Path.Combine(CurrentFolder, clean);
            Directory.CreateDirectory(newPath);
            _ = ScanCurrentFolderAsync();
            ShowToast($"Đã tạo thư mục \"{clean}\"");
            return true;
        }
        catch (Exception ex)
        {
            ShowToast($"Không tạo được thư mục: {ex.Message}");
            return false;
        }
    }

    public bool RenamePhoto(PhotoItem item, string newFileName)
    {
        var clean = newFileName.Trim();
        if (string.IsNullOrEmpty(clean)) return false;
        if (!Path.HasExtension(clean)) clean += Path.GetExtension(item.FileName);

        var dir = Path.GetDirectoryName(item.FullPath) ?? CurrentFolder;
        var newPath = Path.Combine(dir, clean);
        if (File.Exists(newPath))
        {
            ShowToast("Tên file đã tồn tại.");
            return false;
        }

        try
        {
            File.Move(item.FullPath, newPath);
            FolderOrderStore.RenameFile(item.FileName, clean, dir);
            OrganizeStore.MigratePath(item.FullPath, newPath);
            EditStore.MigratePath(item.FullPath, newPath);
            OriginalBackupStore.MigrateBackup(item.FullPath, newPath);
            ThumbnailCache.Shared.Invalidate(item.FullPath);
            _ = ScanCurrentFolderAsync();
            ShowToast($"Đã đổi tên thành \"{clean}\"");
            return true;
        }
        catch (Exception ex)
        {
            ShowToast($"Lỗi đổi tên: {ex.Message}");
            return false;
        }
    }

    public void DeleteSelectedPhotosToRecycleBin()
    {
        var targets = DisplayedPhotos.Where(p => SelectedPhotoPaths.Contains(p.FullPath)).ToList();
        if (targets.Count == 0) return;

        if (FileSystemService.MoveToRecycleBin(targets.Select(t => t.FullPath)))
        {
            foreach (var t in targets)
            {
                _allPhotos.Remove(t);
                DisplayedPhotos.Remove(t);
                SelectedPhotoPaths.Remove(t.FullPath);
                ThumbnailCache.Shared.Invalidate(t.FullPath);
            }
            SelectedPhoto = null;
            UpdateStatusBar();
            ShowToast($"Đã chuyển {targets.Count} ảnh vào Thùng rác (Recycle Bin)");
        }
    }

    public void CopySelectedPhotosToClipboard()
    {
        var paths = DisplayedPhotos.Where(p => SelectedPhotoPaths.Contains(p.FullPath)).Select(p => p.FullPath).ToList();
        if (paths.Count == 0) return;
        var sc = new StringCollection();
        sc.AddRange(paths.ToArray());
        Clipboard.SetFileDropList(sc);
        ShowToast($"Đã chép {paths.Count} ảnh vào Clipboard");
    }

    public void PastePhotosFromClipboard()
    {
        if (string.IsNullOrEmpty(CurrentFolder) || !Clipboard.ContainsFileDropList()) return;
        var files = Clipboard.GetFileDropList();
        int copied = 0;
        foreach (string? src in files)
        {
            if (string.IsNullOrEmpty(src) || !File.Exists(src)) continue;
            var ext = Path.GetExtension(src).TrimStart('.').ToLowerInvariant();
            if (!FileSystemService.SupportedExtensions.Contains(ext)) continue;

            var name = Path.GetFileNameWithoutExtension(src);
            var fullExt = Path.GetExtension(src);
            var dest = Path.Combine(CurrentFolder, name + fullExt);
            int counter = 1;
            while (File.Exists(dest))
            {
                dest = Path.Combine(CurrentFolder, $"{name}_{counter++}{fullExt}");
            }
            try
            {
                File.Copy(src, dest);
                copied++;
            }
            catch { }
        }

        if (copied > 0)
        {
            _ = ScanCurrentFolderAsync();
            ShowToast($"Đã dán {copied} ảnh vào thư mục hiện tại");
        }
    }

    public async Task BatchExportPhotosAsync(string destinationFolder)
    {
        var tagged = DisplayedPhotos.Where(p => p.IsTagged).ToList();
        var list = tagged.Count > 0 ? tagged : DisplayedPhotos.ToList();
        if (list.Count == 0)
        {
            ShowToast("Không có ảnh để xuất.");
            return;
        }

        ShowToast($"Đang xuất {list.Count} ảnh...");
        int exported = await Task.Run(() =>
        {
            int count = 0;
            Directory.CreateDirectory(destinationFolder);
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                var baseName = Path.GetFileNameWithoutExtension(p.FileName);
                var dest = Path.Combine(destinationFolder, $"{i + 1:D2}_{baseName}.jpg");
                var recipe = EditStore.GetRecipe(p.FullPath);
                if (!recipe.IsDefault || p.IsRaw)
                {
                    if (ImageEditorEngine.Shared.Export(p.FullPath, dest, recipe, ExportFormat.Jpeg, 94))
                        count++;
                }
                else
                {
                    try
                    {
                        var ext = Path.GetExtension(p.FileName);
                        File.Copy(p.FullPath, Path.Combine(destinationFolder, $"{i + 1:D2}_{baseName}{ext}"), overwrite: true);
                        count++;
                    }
                    catch { }
                }
            }
            return count;
        });

        ShowToast($"Đã xuất thành công {exported}/{list.Count} ảnh theo đúng thứ tự!");
    }

    // Quick Rotate / Flip (supports multiple selected photos)
    public async Task QuickTransformSelectedAsync(Action<EditRecipe> transform, string label)
    {
        var targets = DisplayedPhotos.Where(p => SelectedPhotoPaths.Contains(p.FullPath)).ToList();
        if (targets.Count == 0 && SelectedPhoto != null) targets.Add(SelectedPhoto);
        if (targets.Count == 0) return;

        if (ActiveMode == AppMode.Develop && SelectedPhoto != null)
        {
            transform(_developDraftRecipe);
            _developHasUnsavedChanges = true;
            DevelopRecipeChanged?.Invoke();
            ScheduleDevelopRender();
            return;
        }

        int saved = 0;
        await Task.Run(() =>
        {
            foreach (var p in targets)
            {
                var rec = EditStore.GetRecipe(p.FullPath);
                transform(rec);
                if (ImageEditorEngine.Shared.SaveEditedToDisplayFile(p.FullPath, rec))
                {
                    EditStore.SaveRecipe(rec, p.FullPath);
                    saved++;
                }
            }
        });

        foreach (var p in targets)
        {
            p.HasEdits = true;
            var bmp = await ThumbnailCache.Shared.LoadThumbnailAsync(p.FullPath, 600);
            if (bmp != null) p.Thumbnail = bmp;
        }

        if (ActiveMode == AppMode.View) _ = LoadViewModeImageAsync();
        ShowToast($"Đã {label} ({saved} ảnh)");
    }

    // Organize metadata updates
    public void SetSelectedRating(int rating)
    {
        var targets = GetSelectedOrPrimary();
        foreach (var p in targets)
        {
            p.Rating = rating;
            OrganizeStore.Update(p.FullPath, r => r.Rating = rating);
        }
    }

    public void SetSelectedColorLabel(ColorLabel label)
    {
        var targets = GetSelectedOrPrimary();
        foreach (var p in targets)
        {
            p.ColorLabel = label;
            OrganizeStore.Update(p.FullPath, r => r.ColorLabel = label);
        }
    }

    public void ToggleFlag(PhotoItem item)
    {
        item.IsTagged = !item.IsTagged;
        OrganizeStore.Update(item.FullPath, r => r.IsTagged = item.IsTagged);
    }

    public void ToggleSelectedFlag()
    {
        var targets = GetSelectedOrPrimary();
        if (targets.Count == 0) return;
        bool newVal = !targets[0].IsTagged;
        foreach (var p in targets)
        {
            p.IsTagged = newVal;
            OrganizeStore.Update(p.FullPath, r => r.IsTagged = newVal);
        }
    }

    private List<PhotoItem> GetSelectedOrPrimary()
    {
        var list = DisplayedPhotos.Where(p => SelectedPhotoPaths.Contains(p.FullPath)).ToList();
        if (list.Count == 0 && SelectedPhoto != null) list.Add(SelectedPhoto);
        return list;
    }

    // Metadata & Status Bar
    private async Task LoadSelectedPhotoMetadataAsync()
    {
        _metadataCts?.Cancel();
        _metadataCts = new CancellationTokenSource();
        var ct = _metadataCts.Token;

        var photo = SelectedPhoto;
        if (photo == null)
        {
            SelectedExif = new PhotoExifMetadata();
            SelectedHistogram = HistogramData.Empty;
            return;
        }

        try
        {
            var (exif, hist) = await Task.Run(() =>
            {
                var e = MetadataService.ReadExif(photo.FullPath);
                var h = MetadataService.ComputeHistogram(photo.FullPath);
                return (e, h);
            }, ct);

            if (ct.IsCancellationRequested) return;
            SelectedExif = exif;
            SelectedHistogram = hist;
        }
        catch (OperationCanceledException) { }
    }

    public void UpdateStatusBar()
    {
        if (SelectedPhoto == null)
        {
            StatusBarText = $"{DisplayedSubfolders.Count} thư mục, {DisplayedPhotos.Count} ảnh";
            return;
        }

        var parts = new List<string>();
        if (SelectedPhotoPaths.Count > 1)
        {
            parts.Add($"Đã chọn {SelectedPhotoPaths.Count} ảnh");
        }

        // Prioritize EXIF DateTimeOriginal -> DateTimeDigitized -> DateCreated (NEVER DateModified!)
        var dateTaken = SelectedExif.DateTaken ?? SelectedPhoto.DateCreated;
        parts.Add(dateTaken.ToString("d-M-yyyy, HH:mm:ss"));
        parts.Add(SelectedPhoto.FileName);
        parts.Add(SelectedPhoto.FormattedSize);

        if (SelectedExif.PixelWidth > 0 && SelectedExif.PixelHeight > 0)
            parts.Add(SelectedExif.DimensionsText);
        if (SelectedExif.Iso.HasValue)
            parts.Add(SelectedExif.IsoText);
        if (SelectedExif.FocalLength.HasValue)
            parts.Add(SelectedExif.FocalLengthText);
        if (SelectedExif.Aperture.HasValue)
            parts.Add(SelectedExif.ApertureText);
        if (SelectedExif.ShutterSpeed.HasValue)
            parts.Add(SelectedExif.ShutterText);

        StatusBarText = string.Join(", ", parts);
    }

    // View Mode
    private async Task LoadViewModeImageAsync()
    {
        _viewCts?.Cancel();
        _viewCts = new CancellationTokenSource();
        var ct = _viewCts.Token;

        var photo = SelectedPhoto ?? DisplayedPhotos.FirstOrDefault();
        if (photo == null)
        {
            ViewModeImage = null;
            return;
        }
        if (SelectedPhoto == null) ClickPhoto(photo, false, false);

        var img = await ThumbnailCache.Shared.LoadFullImageAsync(photo.FullPath, 2400, ct);
        if (!ct.IsCancellationRequested)
        {
            ViewModeImage = img;
        }
    }

    // Compare Mode
    public void OpenSelectedInCompareMode()
    {
        var selected = DisplayedPhotos.Where(p => SelectedPhotoPaths.Contains(p.FullPath)).ToList();
        if (selected.Count >= 2)
        {
            _compareSlotPaths[0] = selected[0].FullPath;
            _compareSlotPaths[1] = selected[1].FullPath;
        }
        else if (DisplayedPhotos.Count >= 2)
        {
            int idx = SelectedPhoto != null ? DisplayedPhotos.IndexOf(SelectedPhoto) : 0;
            int idx2 = (idx + 1) % DisplayedPhotos.Count;
            _compareSlotPaths[0] = DisplayedPhotos[idx].FullPath;
            _compareSlotPaths[1] = DisplayedPhotos[idx2].FullPath;
        }
        else if (DisplayedPhotos.Count == 1)
        {
            _compareSlotPaths[0] = DisplayedPhotos[0].FullPath;
            _compareSlotPaths[1] = DisplayedPhotos[0].FullPath;
        }

        ActiveMode = AppMode.Compare;
        _ = LoadCompareSlotAsync(0);
        _ = LoadCompareSlotAsync(1);
    }

    private void EnsureCompareSlotsLoaded()
    {
        if (_compareSlotPaths[0] == null && DisplayedPhotos.Count > 0)
        {
            OpenSelectedInCompareMode();
            return;
        }
        _ = LoadCompareSlotAsync(0);
        _ = LoadCompareSlotAsync(1);
    }

    public void AssignCompareSlot(int slot, PhotoItem photo)
    {
        if (slot is < 0 or > 1) return;
        _compareSlotPaths[slot] = photo.FullPath;
        OnPropertyChanged(nameof(CompareLeftTitle));
        OnPropertyChanged(nameof(CompareRightTitle));
        _ = LoadCompareSlotAsync(slot);
    }

    private async Task LoadCompareSlotAsync(int slot)
    {
        var path = _compareSlotPaths[slot];
        OnPropertyChanged(nameof(CompareLeftTitle));
        OnPropertyChanged(nameof(CompareRightTitle));
        if (string.IsNullOrEmpty(path)) return;

        var img = await ThumbnailCache.Shared.LoadFullImageAsync(path, 2200);
        if (slot == 0) CompareLeftImage = img;
        else CompareRightImage = img;
        CompareImagesChanged?.Invoke();
    }

    // Develop Mode
    public async Task LoadDevelopSessionAsync()
    {
        var photo = SelectedPhoto ?? DisplayedPhotos.FirstOrDefault();
        if (photo == null) return;
        if (SelectedPhoto == null) ClickPhoto(photo, false, false);

        _developLoadedPhotoPath = photo.FullPath;
        _developDraftRecipe = EditStore.GetRecipe(photo.FullPath);
        _developSessionInitialRecipe = _developDraftRecipe.Clone();
        _developHasUnsavedChanges = false;
        DevelopShowOriginal = false;
        DevelopRecipeChanged?.Invoke();

        var sourcePath = OriginalBackupStore.SourceOriginalPath(photo.FullPath);
        var loaded = await Task.Run(() => ImageEditorEngine.LoadOrientedBitmap(sourcePath, 2400));
        if (loaded == null) return;

        _developBaseBitmap?.Dispose();
        _developBaseBitmap = loaded;
        DevelopOriginalImage = ImageEditorEngine.ToBitmapSource(loaded);
        ScheduleDevelopRender();
    }

    public void NotifyDevelopRecipeEdited()
    {
        _developHasUnsavedChanges = true;
        DevelopRecipeChanged?.Invoke();
        ScheduleDevelopRender();
    }

    public void ScheduleDevelopRender()
    {
        if (_developBaseBitmap == null) return;
        _developCts?.Cancel();
        _developCts = new CancellationTokenSource();
        var ct = _developCts.Token;

        var recipeSnapshot = _developDraftRecipe.Clone();
        bool applyCrop = !DevelopCropMode;
        bool applyStraighten = !DevelopCropMode;

        _ = Task.Run(() =>
        {
            if (ct.IsCancellationRequested || _developBaseBitmap == null) return;

            // Keep a pre-WB bitmap for Eyedropper so repeated clicks never compound color shifts!
            var preWbRecipe = recipeSnapshot.Clone();
            preWbRecipe.ResetWhiteBalance();
            var preWb = ImageEditorEngine.Shared.Render(_developBaseBitmap, preWbRecipe, applyCrop, applyStraighten);

            using var rendered = ImageEditorEngine.Shared.Render(_developBaseBitmap, recipeSnapshot, applyCrop, applyStraighten);
            var wpf = ImageEditorEngine.ToBitmapSource(rendered);
            var hist = MetadataService.ComputeHistogram(rendered);

            if (ct.IsCancellationRequested)
            {
                preWb.Dispose();
                return;
            }

            Application.Current.Dispatcher.Invoke(() =>
            {
                if (ct.IsCancellationRequested)
                {
                    preWb.Dispose();
                    return;
                }
                _developPreWbBitmap?.Dispose();
                _developPreWbBitmap = preWb;
                DevelopPreviewImage = wpf;
                SelectedHistogram = hist;
            });
        }, ct);
    }

    public (int R, int G, int B)? SampleWhiteBalanceColor(double normX, double normY)
    {
        var bmp = _developPreWbBitmap ?? _developBaseBitmap;
        if (bmp == null) return null;
        return ImageEditorEngine.Shared.SampleAverageRgb(bmp, normX, normY, radius: 2);
    }

    public void ApplyWhiteBalanceEyedropper(double normX, double normY)
    {
        var rgb = SampleWhiteBalanceColor(normX, normY);
        if (!rgb.HasValue) return;
        var (temp, tint) = ImageEditorEngine.Shared.ComputeWhiteBalance(rgb.Value.R, rgb.Value.G, rgb.Value.B);
        _developDraftRecipe.WbTemperature = temp;
        _developDraftRecipe.WbTint = tint;
        NotifyDevelopRecipeEdited();
        ShowToast($"Cân bằng trắng: Temp {temp:+0;-0;0}, Tint {tint:+0;-0;0}");
    }

    public async Task SaveDevelopChangesAsync()
    {
        if (string.IsNullOrEmpty(_developLoadedPhotoPath)) return;
        var path = _developLoadedPhotoPath;
        var recipe = _developDraftRecipe.Clone();

        IsSavingDevelop = true;
        bool ok = await Task.Run(() =>
        {
            if (recipe.IsDefault)
            {
                if (OriginalBackupStore.HasBackup(path))
                    OriginalBackupStore.RestoreOriginal(path);
                EditStore.RevertToOriginal(path);
                return true;
            }
            bool saved = ImageEditorEngine.Shared.SaveEditedToDisplayFile(path, recipe);
            if (saved) EditStore.SaveRecipe(recipe, path);
            return saved;
        });

        IsSavingDevelop = false;
        if (ok)
        {
            _developHasUnsavedChanges = false;
            _developSessionInitialRecipe = recipe.Clone();
            var item = DisplayedPhotos.FirstOrDefault(p => string.Equals(p.FullPath, path, StringComparison.OrdinalIgnoreCase));
            if (item != null)
            {
                item.HasEdits = !recipe.IsDefault;
                var bmp = await ThumbnailCache.Shared.LoadThumbnailAsync(path, 600);
                if (bmp != null) item.Thumbnail = bmp;
            }
            ShowToast("Đã lưu chỉnh sửa (ảnh gốc được bảo toàn an toàn)");
        }
        else
        {
            ShowToast("Không thể lưu file này (ảnh RAW chỉ xuất ra file mới).");
        }
    }

    public void AutoSaveDevelopIfNeeded()
    {
        if (!_developHasUnsavedChanges || string.IsNullOrEmpty(_developLoadedPhotoPath)) return;
        if (_developDraftRecipe.Equals(_developSessionInitialRecipe)) return;
        _ = SaveDevelopChangesAsync();
    }

    public void CancelDevelopSession()
    {
        _developDraftRecipe = _developSessionInitialRecipe.Clone();
        _developHasUnsavedChanges = false;
        DevelopCropMode = false;
        DevelopWBPickerMode = false;
        DevelopRecipeChanged?.Invoke();
        ActiveMode = AppMode.Manage;
        ShowToast("Đã hủy thay đổi phiên chỉnh sửa");
    }

    public async Task RevertCurrentDevelopToOriginalAsync()
    {
        var path = _developLoadedPhotoPath ?? SelectedPhoto?.FullPath;
        if (string.IsNullOrEmpty(path)) return;

        await Task.Run(() =>
        {
            OriginalBackupStore.RestoreOriginal(path);
            EditStore.RevertToOriginal(path);
            ThumbnailCache.Shared.Invalidate(path);
        });

        _developDraftRecipe = new EditRecipe();
        _developSessionInitialRecipe = new EditRecipe();
        _developHasUnsavedChanges = false;
        DevelopRecipeChanged?.Invoke();
        ScheduleDevelopRender();

        var item = DisplayedPhotos.FirstOrDefault(p => string.Equals(p.FullPath, path, StringComparison.OrdinalIgnoreCase));
        if (item != null)
        {
            item.HasEdits = false;
            var bmp = await ThumbnailCache.Shared.LoadThumbnailAsync(path, 600);
            if (bmp != null) item.Thumbnail = bmp;
        }
        ShowToast("Đã khôi phục 100% ảnh gốc ban đầu!");
    }

    public void CopyCurrentRecipe()
    {
        _copiedRecipe = _developDraftRecipe.Clone();
        OnPropertyChanged(nameof(HasCopiedRecipe));
        ShowToast("Đã chép công thức chỉnh sửa");
    }

    public async Task PasteCopiedRecipeAsync()
    {
        if (_copiedRecipe == null) return;
        var tagged = DisplayedPhotos.Where(p => p.IsTagged).ToList();
        if (tagged.Count > 0 && ActiveMode == AppMode.Manage)
        {
            var recipe = _copiedRecipe.Clone();
            int count = await Task.Run(() =>
            {
                int c = 0;
                foreach (var p in tagged)
                {
                    if (ImageEditorEngine.Shared.SaveEditedToDisplayFile(p.FullPath, recipe))
                    {
                        EditStore.SaveRecipe(recipe, p.FullPath);
                        c++;
                    }
                }
                return c;
            });
            foreach (var p in tagged)
            {
                p.HasEdits = true;
                var bmp = await ThumbnailCache.Shared.LoadThumbnailAsync(p.FullPath, 600);
                if (bmp != null) p.Thumbnail = bmp;
            }
            ShowToast($"Đã dán chỉnh sửa cho {count} ảnh đã đánh dấu ✓");
        }
        else
        {
            _developDraftRecipe = _copiedRecipe.Clone();
            NotifyDevelopRecipeEdited();
            ShowToast("Đã dán công thức chỉnh sửa");
        }
    }

    public void ShowToast(string message)
    {
        ToastMessage = message;
        _toastCts?.Cancel();
        _toastCts = new CancellationTokenSource();
        var ct = _toastCts.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(2600, ct);
                if (!ct.IsCancellationRequested)
                {
                    Application.Current?.Dispatcher.Invoke(() => ToastMessage = null);
                }
            }
            catch (OperationCanceledException) { }
        });
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
