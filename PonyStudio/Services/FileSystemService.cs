using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using PonyStudio.Models;

namespace PonyStudio.Services;

public sealed class NaturalStringComparer : IComparer<string>
{
    public static readonly NaturalStringComparer Instance = new();

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string psz1, string psz2);

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        try
        {
            return StrCmpLogicalW(x, y);
        }
        catch
        {
            return string.Compare(x, y, StringComparison.CurrentCultureIgnoreCase);
        }
    }
}

public static class FileSystemService
{
    public static readonly HashSet<string> StandardImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "jpg", "jpeg", "jpe", "png", "heic", "heif", "webp",
        "tif", "tiff", "gif", "bmp", "psd", "exr", "hdr", "tga", "jp2", "ico"
    };

    public static readonly HashSet<string> RawImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "cr2", "cr3", "crw", "nef", "nrw", "arw", "sr2", "srf",
        "raf", "orf", "dng", "rw2", "rwl", "pef", "3fr", "fff",
        "iiq", "erf", "mrw", "mos", "dcr", "srw", "raw"
    };

    public static readonly HashSet<string> SupportedExtensions =
        new(StandardImageExtensions.Union(RawImageExtensions), StringComparer.OrdinalIgnoreCase);

    public static List<FolderNode> DefaultFavorites()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidates = new (string Name, string Path, string Glyph)[]
        {
            ("Pictures", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uEB9F"),
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "\uE7F4"),
            ("Downloads", Path.Combine(userProfile, "Downloads"), "\uE896"),
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5"),
            (Path.GetFileName(userProfile), userProfile, "\uE80F")
        };

        var result = new List<FolderNode>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, path, glyph) in candidates)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) continue;
            if (seen.Add(path))
            {
                result.Add(new FolderNode(path, name, glyph));
            }
        }
        return result;
    }

    public static List<FolderNode> DefaultLocalRoots()
    {
        var roots = new List<FolderNode>();
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady) continue;
                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                    ? drive.Name.TrimEnd('\\')
                    : $"{drive.VolumeLabel} ({drive.Name.TrimEnd('\\')})";
                roots.Add(new FolderNode(drive.RootDirectory.FullName, label, "\uEDA2"));
            }
        }
        catch
        {
            // Fallback to user profile
        }

        if (roots.Count == 0)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (Directory.Exists(home))
            {
                roots.Add(new FolderNode(home, Path.GetFileName(home), "\uE80F"));
            }
        }
        return roots;
    }

    /// <summary>
    /// Normalizes Vietnamese text (NFC/NFD + diacritics + đ/Đ + lowercase) so searching
    /// "dieu hien", "Diệu Hiền", or "25-75" always matches reliably.
    /// </summary>
    public static string SearchKey(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var nfd = text.Replace('đ', 'd').Replace('Đ', 'd').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(nfd.Length);
        foreach (var ch in nfd)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }
        return sb.ToString().Normalize(NormalizationForm.FormC).Trim();
    }

    public static List<string> SearchTokens(string text)
    {
        var key = SearchKey(text);
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in key)
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
            }
            else if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        return tokens;
    }

    public static string ExactDiacriticPhrase(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var lower = text.Normalize(NormalizationForm.FormC).ToLower(CultureInfo.GetCultureInfo("vi-VN"));
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in lower)
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
            }
            else if (current.Length > 0)
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        return string.Join(" ", tokens);
    }

    public static int? FolderMatchRank(string folderName, string rawQuery, bool exactPhraseOnly)
    {
        var queryTokens = SearchTokens(rawQuery);
        if (queryTokens.Count == 0) return null;
        var nameTokens = SearchTokens(folderName);
        if (nameTokens.Count == 0) return null;

        var queryPhrase = string.Join(" ", queryTokens);
        var namePhrase = string.Join(" ", nameTokens);
        var paddedName = $" {namePhrase} ";

        var exactQuery = ExactDiacriticPhrase(rawQuery);
        var exactName = $" {ExactDiacriticPhrase(folderName)} ";

        bool hasExactDiacriticPhrase = !string.IsNullOrEmpty(exactQuery) &&
                                       exactName.Contains($" {exactQuery} ", StringComparison.Ordinal);
        bool hasWholePhrase = paddedName.Contains($" {queryPhrase} ", StringComparison.Ordinal);
        bool hasPrefixPhrase = paddedName.Contains($" {queryPhrase}", StringComparison.Ordinal);

        if (exactPhraseOnly)
        {
            if (hasExactDiacriticPhrase) return 0;
            if (hasWholePhrase) return 1;
            if (hasPrefixPhrase) return 2;
            return null;
        }

        for (int i = 0; i < queryTokens.Count - 1; i++)
        {
            if (!nameTokens.Contains(queryTokens[i])) return null;
        }

        var lastToken = queryTokens[^1];
        bool matchesLastWhole = nameTokens.Contains(lastToken);
        bool matchesLastPrefix = matchesLastWhole || nameTokens.Any(t => t.StartsWith(lastToken, StringComparison.Ordinal));
        if (!matchesLastPrefix) return null;

        if (hasExactDiacriticPhrase) return 0;
        if (hasWholePhrase) return 1;
        if (hasPrefixPhrase) return 2;
        return matchesLastWhole ? 3 : 4;
    }

    public static List<FolderNode> SortFoldersByRelevance(List<FolderNode> folders, string rawQuery, bool exactPhraseOnly)
    {
        return folders
            .Select(node =>
            {
                int rank = FolderMatchRank(node.Name, rawQuery, exactPhraseOnly) ?? 5;
                int year = int.TryParse(node.ParentFolderName, out var y) ? y : 0;
                return (node, rank, year);
            })
            .OrderBy(x => x.rank)
            .ThenByDescending(x => x.year)
            .ThenBy(x => x.node.Name, NaturalStringComparer.Instance)
            .Select(x => x.node)
            .ToList();
    }

    public static List<string> SmartFallbackSearchRoots(string currentFolder, IEnumerable<FolderNode> pinnedFolders)
    {
        var roots = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { currentFolder };

        void AppendIfNew(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                var full = Path.GetFullPath(path);
                if (full.Length <= 3) return; // Don't scan entire C:\ root automatically
                if (Directory.Exists(full) && seen.Add(full))
                {
                    roots.Add(full);
                }
            }
            catch { }
        }

        var parent = Directory.GetParent(currentFolder);
        var grandParent = parent?.Parent;
        AppendIfNew(parent?.FullName);
        AppendIfNew(grandParent?.FullName);

        foreach (var fav in pinnedFolders)
        {
            AppendIfNew(fav.FullPath);
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        AppendIfNew(Path.Combine(home, "Bệnh nhân"));
        AppendIfNew(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Bệnh nhân"));
        AppendIfNew(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Bệnh nhân"));

        return roots;
    }

    public static List<FolderNode> SearchSubfolders(
        IEnumerable<string> roots,
        string rawQuery,
        bool exactPhraseOnly = false,
        int maxDepth = 3,
        int limit = 120)
    {
        var combined = new List<FolderNode>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            var hits = SearchSubfolders(root, rawQuery, exactPhraseOnly, maxDepth, limit - combined.Count);
            foreach (var node in hits)
            {
                if (seen.Add(node.FullPath))
                {
                    combined.Add(node);
                    if (combined.Count >= limit) break;
                }
            }
            if (combined.Count >= limit) break;
        }

        return SortFoldersByRelevance(combined, rawQuery, exactPhraseOnly);
    }

    public static List<FolderNode> SearchSubfolders(
        string rootPath,
        string rawQuery,
        bool exactPhraseOnly = false,
        int maxDepth = 3,
        int limit = 120)
    {
        if (SearchTokens(rawQuery).Count == 0 || !Directory.Exists(rootPath))
            return new List<FolderNode>();

        var results = new List<FolderNode>();
        var queue = new Queue<(string Path, int Depth)>();
        queue.Enqueue((rootPath, 0));

        while (queue.Count > 0 && results.Count < limit)
        {
            var (dirPath, depth) = queue.Dequeue();
            if (depth >= maxDepth) continue;

            IEnumerable<string> subdirs;
            try
            {
                subdirs = Directory.EnumerateDirectories(dirPath);
            }
            catch
            {
                continue;
            }

            foreach (var child in subdirs)
            {
                var name = Path.GetFileName(child);
                if (IsIgnoredFolder(name, child)) continue;

                if (FolderMatchRank(name, rawQuery, exactPhraseOnly) != null)
                {
                    results.Add(new FolderNode(child, name));
                    if (results.Count >= limit) break;
                }

                if (depth + 1 < maxDepth)
                {
                    queue.Enqueue((child, depth + 1));
                }
            }
        }

        return SortFoldersByRelevance(results, rawQuery, exactPhraseOnly);
    }

    public static List<FolderNode> ChildFolders(string folderPath)
    {
        var dirs = new List<FolderNode>();
        try
        {
            foreach (var child in Directory.EnumerateDirectories(folderPath))
            {
                var name = Path.GetFileName(child);
                if (IsIgnoredFolder(name, child)) continue;
                dirs.Add(new FolderNode(child, name));
            }
        }
        catch
        {
            // Access denied or unreadable directory
        }

        dirs.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.Name, b.Name));
        return dirs;
    }

    public static List<PhotoItem> ScanPhotos(string folderPath)
    {
        var items = new List<PhotoItem>();
        try
        {
            var dirInfo = new DirectoryInfo(folderPath);
            if (!dirInfo.Exists) return items;

            foreach (var file in dirInfo.EnumerateFiles())
            {
                if ((file.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                var ext = file.Extension.TrimStart('.').ToLowerInvariant();
                if (!SupportedExtensions.Contains(ext)) continue;

                items.Add(new PhotoItem(
                    file.FullName,
                    file.Name,
                    ext,
                    file.Length,
                    file.LastWriteTime,
                    file.CreationTime,
                    RawImageExtensions.Contains(ext)
                ));
            }
        }
        catch
        {
            // Ignore unreadable directories
        }

        return items;
    }

    private static bool IsIgnoredFolder(string name, string fullPath)
    {
        if (string.IsNullOrEmpty(name)) return true;
        if (name.StartsWith(".", StringComparison.Ordinal)) return true;
        if (string.Equals(name, "[Originals]", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(name, ".PonyStudio_Originals", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(name, "$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(name, "System Volume Information", StringComparison.OrdinalIgnoreCase)) return true;
        try
        {
            var attrs = File.GetAttributes(fullPath);
            if ((attrs & (FileAttributes.Hidden | FileAttributes.System)) != 0) return true;
        }
        catch { return true; }
        return false;
    }

    public static void RevealInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
            else if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
        }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_SILENT = 0x0004;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

    /// <summary>
    /// Safely moves files to Windows Recycle Bin (never permanently deletes patient data).
    /// </summary>
    public static bool MoveToRecycleBin(IEnumerable<string> paths)
    {
        var list = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        if (list.Count == 0) return false;

        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = string.Join('\0', list) + "\0\0",
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT
        };

        return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
    }
}
