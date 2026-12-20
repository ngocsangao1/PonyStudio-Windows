using System.IO;

namespace PonyStudio.Stores;

/// <summary>
/// ACDSee-compatible original backup manager.
/// Recognizes BOTH PonyStudio's `.PonyStudio_Originals` (Hidden on Windows) AND ACDSee's `[Originals]`.
/// </summary>
public static class OriginalBackupStore
{
    public const string PonyFolderName = ".PonyStudio_Originals";
    public const string AcdseeFolderName = "[Originals]";

    public static string PonyBackupPath(string photoPath)
    {
        var dir = Path.GetDirectoryName(photoPath) ?? string.Empty;
        return Path.Combine(dir, PonyFolderName, Path.GetFileName(photoPath));
    }

    public static string AcdseeBackupPath(string photoPath)
    {
        var dir = Path.GetDirectoryName(photoPath) ?? string.Empty;
        return Path.Combine(dir, AcdseeFolderName, Path.GetFileName(photoPath));
    }

    public static string? ExistingBackupPath(string photoPath)
    {
        var pony = PonyBackupPath(photoPath);
        if (File.Exists(pony)) return pony;
        var acdsee = AcdseeBackupPath(photoPath);
        if (File.Exists(acdsee)) return acdsee;
        return null;
    }

    public static bool HasBackup(string photoPath) => ExistingBackupPath(photoPath) != null;

    public static string SourceOriginalPath(string photoPath) => ExistingBackupPath(photoPath) ?? photoPath;

    public static bool EnsureBackupExists(string photoPath)
    {
        if (ExistingBackupPath(photoPath) != null) return true;
        try
        {
            var backup = PonyBackupPath(photoPath);
            var backupDir = Path.GetDirectoryName(backup)!;
            var dirInfo = Directory.CreateDirectory(backupDir);
            dirInfo.Attributes |= FileAttributes.Hidden;
            File.Copy(photoPath, backup, overwrite: false);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool RestoreOriginal(string photoPath)
    {
        var backup = ExistingBackupPath(photoPath);
        if (backup == null) return false;
        try
        {
            File.Copy(backup, photoPath, overwrite: true);
            File.Delete(backup);
            var leftover = ExistingBackupPath(photoPath);
            if (leftover != null)
            {
                try { File.Delete(leftover); } catch { }
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static void MigrateBackup(string oldPhotoPath, string newPhotoPath)
    {
        try
        {
            var oldPony = PonyBackupPath(oldPhotoPath);
            if (File.Exists(oldPony))
            {
                File.Move(oldPony, PonyBackupPath(newPhotoPath), overwrite: true);
            }
            var oldAcd = AcdseeBackupPath(oldPhotoPath);
            if (File.Exists(oldAcd))
            {
                File.Move(oldAcd, AcdseeBackupPath(newPhotoPath), overwrite: true);
            }
        }
        catch
        {
            // Best-effort migration
        }
    }
}
