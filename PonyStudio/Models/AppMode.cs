namespace PonyStudio.Models;

public enum AppMode
{
    Manage,
    View,
    Compare,
    Develop
}

public enum BrowserDisplayMode
{
    Grid,
    List
}

public enum PhotoSortField
{
    Custom,
    Name,
    DateModified,
    DateCreated,
    FileSize,
    Format,
    Rating
}

public enum InspectorTab
{
    Organize,
    Properties
}

public enum ManageFocusArea
{
    Sidebar,
    Browser
}

public enum DropEdge
{
    Leading,
    Trailing
}

public enum ExportFormat
{
    Jpeg,
    Png
}

public static class EnumDisplayExtensions
{
    public static string ToDisplayName(this PhotoSortField field) => field switch
    {
        PhotoSortField.Custom => "Thủ công (Custom)",
        PhotoSortField.Name => "Tên file",
        PhotoSortField.DateModified => "Ngày sửa",
        PhotoSortField.DateCreated => "Ngày chụp / tạo",
        PhotoSortField.FileSize => "Dung lượng",
        PhotoSortField.Format => "Định dạng",
        PhotoSortField.Rating => "Đánh giá sao",
        _ => field.ToString()
    };
}
