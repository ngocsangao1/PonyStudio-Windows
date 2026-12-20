using System.Windows.Media;

namespace PonyStudio.Models;

public enum ColorLabel
{
    None = 0,
    Red = 1,
    Orange = 2,
    Yellow = 3,
    Green = 4,
    Blue = 5,
    Purple = 6,
    Gray = 7
}

public static class ColorLabelExtensions
{
    public static string Title(this ColorLabel label) => label switch
    {
        ColorLabel.None => "Không nhãn",
        ColorLabel.Red => "Đỏ",
        ColorLabel.Orange => "Cam",
        ColorLabel.Yellow => "Vàng",
        ColorLabel.Green => "Xanh lá",
        ColorLabel.Blue => "Xanh dương",
        ColorLabel.Purple => "Tím",
        ColorLabel.Gray => "Xám",
        _ => "Không nhãn"
    };

    public static Color ToMediaColor(this ColorLabel label) => label switch
    {
        ColorLabel.Red => Color.FromRgb(217, 69, 69),
        ColorLabel.Orange => Color.FromRgb(230, 133, 51),
        ColorLabel.Yellow => Color.FromRgb(224, 199, 61),
        ColorLabel.Green => Color.FromRgb(77, 184, 97),
        ColorLabel.Blue => Color.FromRgb(69, 138, 224),
        ColorLabel.Purple => Color.FromRgb(158, 92, 209),
        ColorLabel.Gray => Color.FromRgb(143, 148, 158),
        _ => Colors.Transparent
    };

    public static SolidColorBrush ToBrush(this ColorLabel label)
    {
        var brush = new SolidColorBrush(label.ToMediaColor());
        brush.Freeze();
        return brush;
    }
}
