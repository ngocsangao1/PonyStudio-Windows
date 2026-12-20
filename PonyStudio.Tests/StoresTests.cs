using System.IO;
using PonyStudio.Stores;
using Xunit;

namespace PonyStudio.Tests;

public class StoresTests
{
    [Fact]
    public void FolderOrderStore_SavesAndMigratesRenamedFiles()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "PonyStudioTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var store = new FolderOrderStore(tmp);
            var folder = Path.Combine(tmp, "26-14 Nguyễn Xuân Đạo");
            store.SaveOrder(new[] { "b.jpg", "a.jpg" }, folder);
            store.RenameFile("a.jpg", "a_renamed.jpg", folder);

            var reloaded = new FolderOrderStore(tmp);
            var order = reloaded.GetCustomOrder(folder);
            Assert.NotNull(order);
            Assert.Equal(new[] { "b.jpg", "a_renamed.jpg" }, order);
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void CaseTagStore_Has10DefaultTagsAndSupportsRenameAndDelete()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "PonyStudioTagTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var store = new CaseTagStore(tmp);
            Assert.Equal(10, store.AllTags().Count);

            var patientDir = Path.Combine(tmp, "26-01 Bệnh nhân A");
            Directory.CreateDirectory(patientDir);

            store.ToggleTag("Môi dày", patientDir);
            Assert.True(store.HasTag("Môi dày", patientDir));
            Assert.Equal(1, store.FolderCount("Môi dày"));

            Assert.True(store.RenameTag("Môi dày", "Môi rất dày"));
            Assert.True(store.HasTag("Môi rất dày", patientDir));

            store.DeleteTag("Môi rất dày");
            Assert.False(store.HasTag("Môi rất dày", patientDir));
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    [Fact]
    public void OriginalBackupStore_BacksUpAndRestoresOriginalBytes()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "PonyStudioBackupTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var photo = Path.Combine(tmp, "test.jpg");
            var originalBytes = new byte[] { 1, 2, 3, 4, 5 };
            var editedBytes = new byte[] { 9, 9, 9 };
            File.WriteAllBytes(photo, originalBytes);

            Assert.True(OriginalBackupStore.EnsureBackupExists(photo));
            Assert.True(OriginalBackupStore.HasBackup(photo));

            File.WriteAllBytes(photo, editedBytes);
            Assert.Equal(editedBytes, File.ReadAllBytes(photo));

            Assert.True(OriginalBackupStore.RestoreOriginal(photo));
            Assert.Equal(originalBytes, File.ReadAllBytes(photo));
            Assert.False(OriginalBackupStore.HasBackup(photo));
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }
}
