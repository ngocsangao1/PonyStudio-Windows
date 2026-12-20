using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace PonyStudio.Models;

public sealed class PhotoExifMetadata
{
    public string? CameraMake { get; set; }
    public string? CameraModel { get; set; }
    public string? LensModel { get; set; }
    public int? PixelWidth { get; set; }
    public int? PixelHeight { get; set; }
    public int? Iso { get; set; }
    public double? Aperture { get; set; }
    public double? ShutterSpeed { get; set; }
    public double? ExposureBias { get; set; }
    public double? FocalLength { get; set; }
    public string? DateTimeOriginal { get; set; }
    public string? ColorProfile { get; set; }
    public bool? FlashFired { get; set; }
    public string? WhiteBalance { get; set; }

    public DateTime? DateTaken
    {
        get
        {
            if (string.IsNullOrWhiteSpace(DateTimeOriginal)) return null;
            var raw = DateTimeOriginal.Trim();
            string[] formats =
            {
                "yyyy:MM:dd HH:mm:ss",
                "yyyy-MM-dd HH:mm:ss",
                "yyyy:MM:dd HH:mm:ss.fff",
                "yyyy-MM-ddTHH:mm:ss"
            };
            foreach (var fmt in formats)
            {
                if (DateTime.TryParseExact(raw, fmt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                {
                    return dt;
                }
            }
            return DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fallback)
                ? fallback
                : null;
        }
    }

    public string CameraDisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(CameraModel))
            {
                if (!string.IsNullOrWhiteSpace(CameraMake) &&
                    !CameraModel.StartsWith(CameraMake, StringComparison.OrdinalIgnoreCase))
                {
                    return $"{CameraMake} {CameraModel}";
                }
                return CameraModel;
            }
            return string.IsNullOrWhiteSpace(CameraMake) ? "—" : CameraMake;
        }
    }

    public string DimensionsText => (PixelWidth > 0 && PixelHeight > 0) ? $"{PixelWidth} × {PixelHeight}" : "—";
    public string IsoText => Iso.HasValue ? $"ISO {Iso.Value}" : "—";
    public string ApertureText => Aperture.HasValue ? $"ƒ/{Aperture.Value:0.#}" : "—";
    public string FocalLengthText => FocalLength.HasValue ? $"{FocalLength.Value:0} mm" : "—";

    public string ShutterText
    {
        get
        {
            if (!ShutterSpeed.HasValue || ShutterSpeed.Value <= 0) return "—";
            var s = ShutterSpeed.Value;
            if (s >= 1.0) return $"{s:0.#} s";
            var denom = Math.Max(1, (int)Math.Round(1.0 / s));
            return $"1/{denom} s";
        }
    }

    public string ExposureBiasText
    {
        get
        {
            if (!ExposureBias.HasValue || Math.Abs(ExposureBias.Value) < 0.01) return "0 eV";
            return $"{ExposureBias.Value:+0.0;-0.0} eV";
        }
    }
}

public sealed class HistogramData
{
    public float[] Red { get; }
    public float[] Green { get; }
    public float[] Blue { get; }
    public float[] Luminance { get; }

    public HistogramData(float[] red, float[] green, float[] blue, float[] luminance)
    {
        Red = red;
        Green = green;
        Blue = blue;
        Luminance = luminance;
    }

    public static HistogramData Empty { get; } = new(new float[64], new float[64], new float[64], new float[64]);
}

public sealed class PhotoItem : INotifyPropertyChanged
{
    private ImageSource? _thumbnail;
    private bool _isSelected;
    private bool _isTagged;
    private bool _hasEdits;
    private int _rating;
    private ColorLabel _colorLabel = ColorLabel.None;
    private bool _isDropTargetLeading;
    private bool _isDropTargetTrailing;

    public string FullPath { get; }
    public string FileName { get; }
    public string FileExtension { get; }
    public long FileSize { get; }
    public DateTime DateModified { get; }
    public DateTime DateCreated { get; }
    public bool IsRaw { get; }

    public string FormatBadge
    {
        get
        {
            var ext = FileExtension.ToUpperInvariant();
            if (ext == "JPEG") return "JPG";
            if (ext == "TIFF") return "TIF";
            return ext;
        }
    }

    public string FormattedSize
    {
        get
        {
            if (FileSize < 1024) return $"{FileSize} B";
            if (FileSize < 1024 * 1024) return $"{FileSize / 1024.0:0.#} KB";
            return $"{FileSize / (1024.0 * 1024.0):0.00} MB";
        }
    }

    public ImageSource? Thumbnail
    {
        get => _thumbnail;
        set { if (!ReferenceEquals(_thumbnail, value)) { _thumbnail = value; OnPropertyChanged(); } }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    public bool IsTagged
    {
        get => _isTagged;
        set { if (_isTagged != value) { _isTagged = value; OnPropertyChanged(); } }
    }

    public bool HasEdits
    {
        get => _hasEdits;
        set { if (_hasEdits != value) { _hasEdits = value; OnPropertyChanged(); } }
    }

    public int Rating
    {
        get => _rating;
        set { if (_rating != value) { _rating = value; OnPropertyChanged(); OnPropertyChanged(nameof(RatingStars)); } }
    }

    public string RatingStars => Rating > 0 ? new string('★', Rating) : string.Empty;

    public ColorLabel ColorLabel
    {
        get => _colorLabel;
        set
        {
            if (_colorLabel != value)
            {
                _colorLabel = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ColorLabelBrush));
                OnPropertyChanged(nameof(HasColorLabel));
            }
        }
    }

    public bool HasColorLabel => ColorLabel != ColorLabel.None;
    public SolidColorBrush ColorLabelBrush => ColorLabel.ToBrush();

    public bool IsDropTargetLeading
    {
        get => _isDropTargetLeading;
        set { if (_isDropTargetLeading != value) { _isDropTargetLeading = value; OnPropertyChanged(); } }
    }

    public bool IsDropTargetTrailing
    {
        get => _isDropTargetTrailing;
        set { if (_isDropTargetTrailing != value) { _isDropTargetTrailing = value; OnPropertyChanged(); } }
    }

    public PhotoItem(string fullPath, string fileName, string fileExtension, long fileSize, DateTime dateModified, DateTime dateCreated, bool isRaw)
    {
        FullPath = fullPath;
        FileName = fileName;
        FileExtension = fileExtension;
        FileSize = fileSize;
        DateModified = dateModified;
        DateCreated = dateCreated;
        IsRaw = isRaw;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
