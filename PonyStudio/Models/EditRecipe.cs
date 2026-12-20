using System.Text.Json.Serialization;

namespace PonyStudio.Models;

public enum WhiteBalancePreset
{
    AsShot,
    Daylight,
    Cloudy,
    Shade,
    Tungsten,
    Fluorescent,
    Flash,
    Custom
}

public static class WhiteBalancePresetHelper
{
    public static string DisplayName(this WhiteBalancePreset preset) => preset switch
    {
        WhiteBalancePreset.AsShot => "As Shot",
        WhiteBalancePreset.Daylight => "Daylight",
        WhiteBalancePreset.Cloudy => "Cloudy",
        WhiteBalancePreset.Shade => "Shade",
        WhiteBalancePreset.Tungsten => "Tungsten",
        WhiteBalancePreset.Fluorescent => "Fluorescent",
        WhiteBalancePreset.Flash => "Flash",
        WhiteBalancePreset.Custom => "Custom",
        _ => "Custom"
    };

    public static (double Temperature, double Tint)? Values(this WhiteBalancePreset preset) => preset switch
    {
        WhiteBalancePreset.AsShot => (0, 0),
        WhiteBalancePreset.Daylight => (8, 2),
        WhiteBalancePreset.Cloudy => (24, 6),
        WhiteBalancePreset.Shade => (38, 8),
        WhiteBalancePreset.Tungsten => (-32, -4),
        WhiteBalancePreset.Fluorescent => (-14, 16),
        WhiteBalancePreset.Flash => (12, 4),
        WhiteBalancePreset.Custom => null,
        _ => null
    };

    public static WhiteBalancePreset Matching(double temperature, double tint)
    {
        foreach (var preset in Enum.GetValues<WhiteBalancePreset>())
        {
            var v = preset.Values();
            if (v.HasValue && Math.Abs(v.Value.Temperature - temperature) < 0.5 && Math.Abs(v.Value.Tint - tint) < 0.5)
            {
                return preset;
            }
        }
        return WhiteBalancePreset.Custom;
    }
}

public enum ColorEQChannel
{
    Red = 0,
    Orange = 1,
    Yellow = 2,
    Green = 3,
    Aqua = 4,
    Blue = 5,
    Purple = 6,
    Magenta = 7
}

public enum ColorEQTab
{
    Saturation,
    Brightness,
    Hue,
    Contrast
}

public sealed class ColorEQSettings : IEquatable<ColorEQSettings>
{
    [JsonPropertyName("saturation")]
    public double[] Saturation { get; set; } = new double[8];

    [JsonPropertyName("brightness")]
    public double[] Brightness { get; set; } = new double[8];

    [JsonPropertyName("hue")]
    public double[] Hue { get; set; } = new double[8];

    [JsonPropertyName("contrast")]
    public double[] Contrast { get; set; } = new double[8];

    [JsonPropertyName("balance")]
    public double[] Balance { get; set; } = new double[8];

    [JsonIgnore]
    public bool IsDefault =>
        Saturation.All(v => Math.Abs(v) < 0.1) &&
        Brightness.All(v => Math.Abs(v) < 0.1) &&
        Hue.All(v => Math.Abs(v) < 0.1) &&
        Contrast.All(v => Math.Abs(v) < 0.1) &&
        Balance.All(v => Math.Abs(v) < 0.1);

    public void EnsureLength()
    {
        Saturation = Ensure8(Saturation);
        Brightness = Ensure8(Brightness);
        Hue = Ensure8(Hue);
        Contrast = Ensure8(Contrast);
        Balance = Ensure8(Balance);
    }

    private static double[] Ensure8(double[]? arr)
    {
        if (arr is { Length: 8 }) return arr;
        var res = new double[8];
        if (arr != null) Array.Copy(arr, res, Math.Min(8, arr.Length));
        return res;
    }

    public void ResetAll()
    {
        Saturation = new double[8];
        Brightness = new double[8];
        Hue = new double[8];
        Contrast = new double[8];
        Balance = new double[8];
    }

    public void ResetTab(ColorEQTab tab)
    {
        switch (tab)
        {
            case ColorEQTab.Saturation:
                Saturation = new double[8];
                break;
            case ColorEQTab.Brightness:
                Brightness = new double[8];
                break;
            case ColorEQTab.Hue:
                Hue = new double[8];
                break;
            case ColorEQTab.Contrast:
                Contrast = new double[8];
                Balance = new double[8];
                break;
        }
    }

    public ColorEQSettings Clone() => new()
    {
        Saturation = (double[])Saturation.Clone(),
        Brightness = (double[])Brightness.Clone(),
        Hue = (double[])Hue.Clone(),
        Contrast = (double[])Contrast.Clone(),
        Balance = (double[])Balance.Clone()
    };

    public bool Equals(ColorEQSettings? other)
    {
        if (other is null) return false;
        return ArrayEquals(Saturation, other.Saturation) &&
               ArrayEquals(Brightness, other.Brightness) &&
               ArrayEquals(Hue, other.Hue) &&
               ArrayEquals(Contrast, other.Contrast) &&
               ArrayEquals(Balance, other.Balance);
    }

    public override bool Equals(object? obj) => Equals(obj as ColorEQSettings);

    public override int GetHashCode()
    {
        var hc = new HashCode();
        foreach (var v in Saturation) hc.Add(v);
        foreach (var v in Brightness) hc.Add(v);
        foreach (var v in Hue) hc.Add(v);
        foreach (var v in Contrast) hc.Add(v);
        foreach (var v in Balance) hc.Add(v);
        return hc.ToHashCode();
    }

    private static bool ArrayEquals(double[] a, double[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (Math.Abs(a[i] - b[i]) > 1e-6) return false;
        }
        return true;
    }
}

public sealed class EditRecipe : IEquatable<EditRecipe>
{
    [JsonPropertyName("rotationQuarterTurns")]
    public int RotationQuarterTurns { get; set; }

    [JsonPropertyName("straightenAngle")]
    public double StraightenAngle { get; set; }

    [JsonPropertyName("flipHorizontal")]
    public bool FlipHorizontal { get; set; }

    [JsonPropertyName("flipVertical")]
    public bool FlipVertical { get; set; }

    [JsonPropertyName("cropLeft")]
    public double CropLeft { get; set; }

    [JsonPropertyName("cropTop")]
    public double CropTop { get; set; }

    [JsonPropertyName("cropRight")]
    public double CropRight { get; set; }

    [JsonPropertyName("cropBottom")]
    public double CropBottom { get; set; }

    [JsonPropertyName("perspectiveVertical")]
    public double PerspectiveVertical { get; set; }

    [JsonPropertyName("perspectiveHorizontal")]
    public double PerspectiveHorizontal { get; set; }

    [JsonPropertyName("perspectiveVerticalShear")]
    public double PerspectiveVerticalShear { get; set; }

    [JsonPropertyName("perspectiveHorizontalShear")]
    public double PerspectiveHorizontalShear { get; set; }

    [JsonPropertyName("exposure")]
    public double Exposure { get; set; }

    [JsonPropertyName("highlightRecovery")]
    public double HighlightRecovery { get; set; }

    [JsonPropertyName("brightness")]
    public double Brightness { get; set; }

    [JsonPropertyName("contrast")]
    public double Contrast { get; set; } = 1.0;

    [JsonPropertyName("shadows")]
    public double Shadows { get; set; }

    [JsonPropertyName("highlights")]
    public double Highlights { get; set; }

    [JsonPropertyName("wbTemperature")]
    public double WbTemperature { get; set; }

    [JsonPropertyName("wbTint")]
    public double WbTint { get; set; }

    [JsonPropertyName("wbStrength")]
    public double WbStrength { get; set; } = 100.0;

    [JsonPropertyName("colorEQ")]
    public ColorEQSettings ColorEQ { get; set; } = new();

    [JsonIgnore]
    public bool IsDefault => Equals(new EditRecipe());

    [JsonIgnore]
    public bool HasCrop => CropLeft > 0.001 || CropTop > 0.001 || CropRight > 0.001 || CropBottom > 0.001;

    [JsonIgnore]
    public bool HasPerspective =>
        Math.Abs(PerspectiveVertical) > 0.1 ||
        Math.Abs(PerspectiveHorizontal) > 0.1 ||
        Math.Abs(PerspectiveVerticalShear) > 0.1 ||
        Math.Abs(PerspectiveHorizontalShear) > 0.1;

    [JsonIgnore]
    public bool HasWhiteBalance =>
        Math.Abs(WbTemperature) > 0.1 ||
        Math.Abs(WbTint) > 0.1 ||
        Math.Abs(WbStrength - 100.0) > 0.1;

    public void ResetCrop()
    {
        CropLeft = 0;
        CropTop = 0;
        CropRight = 0;
        CropBottom = 0;
    }

    public void ResetPerspective()
    {
        PerspectiveVertical = 0;
        PerspectiveHorizontal = 0;
        PerspectiveVerticalShear = 0;
        PerspectiveHorizontalShear = 0;
    }

    public void ResetLight()
    {
        Exposure = 0;
        HighlightRecovery = 0;
        Brightness = 0;
        Contrast = 1.0;
        Shadows = 0;
        Highlights = 0;
    }

    public void ResetWhiteBalance()
    {
        WbTemperature = 0;
        WbTint = 0;
        WbStrength = 100.0;
    }

    public EditRecipe Clone() => new()
    {
        RotationQuarterTurns = RotationQuarterTurns,
        StraightenAngle = StraightenAngle,
        FlipHorizontal = FlipHorizontal,
        FlipVertical = FlipVertical,
        CropLeft = CropLeft,
        CropTop = CropTop,
        CropRight = CropRight,
        CropBottom = CropBottom,
        PerspectiveVertical = PerspectiveVertical,
        PerspectiveHorizontal = PerspectiveHorizontal,
        PerspectiveVerticalShear = PerspectiveVerticalShear,
        PerspectiveHorizontalShear = PerspectiveHorizontalShear,
        Exposure = Exposure,
        HighlightRecovery = HighlightRecovery,
        Brightness = Brightness,
        Contrast = Contrast,
        Shadows = Shadows,
        Highlights = Highlights,
        WbTemperature = WbTemperature,
        WbTint = WbTint,
        WbStrength = WbStrength,
        ColorEQ = (ColorEQ ?? new ColorEQSettings()).Clone()
    };

    public bool Equals(EditRecipe? other)
    {
        if (other is null) return false;
        return RotationQuarterTurns == other.RotationQuarterTurns &&
               Math.Abs(StraightenAngle - other.StraightenAngle) < 1e-6 &&
               FlipHorizontal == other.FlipHorizontal &&
               FlipVertical == other.FlipVertical &&
               Math.Abs(CropLeft - other.CropLeft) < 1e-6 &&
               Math.Abs(CropTop - other.CropTop) < 1e-6 &&
               Math.Abs(CropRight - other.CropRight) < 1e-6 &&
               Math.Abs(CropBottom - other.CropBottom) < 1e-6 &&
               Math.Abs(PerspectiveVertical - other.PerspectiveVertical) < 1e-6 &&
               Math.Abs(PerspectiveHorizontal - other.PerspectiveHorizontal) < 1e-6 &&
               Math.Abs(PerspectiveVerticalShear - other.PerspectiveVerticalShear) < 1e-6 &&
               Math.Abs(PerspectiveHorizontalShear - other.PerspectiveHorizontalShear) < 1e-6 &&
               Math.Abs(Exposure - other.Exposure) < 1e-6 &&
               Math.Abs(HighlightRecovery - other.HighlightRecovery) < 1e-6 &&
               Math.Abs(Brightness - other.Brightness) < 1e-6 &&
               Math.Abs(Contrast - other.Contrast) < 1e-6 &&
               Math.Abs(Shadows - other.Shadows) < 1e-6 &&
               Math.Abs(Highlights - other.Highlights) < 1e-6 &&
               Math.Abs(WbTemperature - other.WbTemperature) < 1e-6 &&
               Math.Abs(WbTint - other.WbTint) < 1e-6 &&
               Math.Abs(WbStrength - other.WbStrength) < 1e-6 &&
               (ColorEQ ?? new ColorEQSettings()).Equals(other.ColorEQ ?? new ColorEQSettings());
    }

    public override bool Equals(object? obj) => Equals(obj as EditRecipe);

    public override int GetHashCode() => HashCode.Combine(RotationQuarterTurns, StraightenAngle, CropLeft, Exposure, WbTemperature, ColorEQ);
}
