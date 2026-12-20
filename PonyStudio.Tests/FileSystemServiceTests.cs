using PonyStudio.Services;
using Xunit;

namespace PonyStudio.Tests;

public class FileSystemServiceTests
{
    [Fact]
    public void SearchKey_NormalizesVietnameseDiacriticsAndD()
    {
        Assert.Equal("26-14 nguyen xuan dao", FileSystemService.SearchKey("26-14 Nguyễn Xuân Đạo"));
        Assert.Equal("dieu hien", FileSystemService.SearchKey("Diệu Hiền"));
        Assert.Equal("dieu hien", FileSystemService.SearchKey("dieu hien"));
    }

    [Fact]
    public void FolderMatchRank_PreventsFalsePositiveWholeWordMatches()
    {
        // "thu" followed by another token must match whole word "thu", not inside "thủy"
        var rankMatch = FileSystemService.FolderMatchRank("26-29 Nguyễn Thu Thủy", "thu thuy", exactPhraseOnly: false);
        var rankExact = FileSystemService.FolderMatchRank("26-29 Nguyễn Thu Thủy", "Thu Thủy", exactPhraseOnly: false);
        var rankMiss = FileSystemService.FolderMatchRank("26-29 Nguyễn Văn Thủy", "thu thuy", exactPhraseOnly: false);

        Assert.NotNull(rankMatch);
        Assert.Equal(0, rankExact);
        Assert.Null(rankMiss);
    }
}
