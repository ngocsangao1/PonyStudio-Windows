using System.IO;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Jpeg;
using MetadataExtractor.Formats.Png;
using PonyStudio.Models;
using SkiaSharp;

namespace PonyStudio.Services;

public static class MetadataService
{
    public static PhotoExifMetadata ReadExif(string photoPath)
    {
        var meta = new PhotoExifMetadata();
        try
        {
            if (!File.Exists(photoPath)) return meta;
            var directories = ImageMetadataReader.ReadMetadata(photoPath);

            var ifd0 = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
            var subIfd = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();

            meta.CameraMake = ifd0?.GetDescription(ExifDirectoryBase.TagMake)?.Trim();
            meta.CameraModel = ifd0?.GetDescription(ExifDirectoryBase.TagModel)?.Trim();
            meta.LensModel = subIfd?.GetDescription(ExifDirectoryBase.TagLensModel)?.Trim();

            if (subIfd != null)
            {
                if (subIfd.TryGetInt32(ExifDirectoryBase.TagIsoEquivalent, out var iso))
                    meta.Iso = iso;
                if (subIfd.TryGetDouble(ExifDirectoryBase.TagFNumber, out var fNum))
                    meta.Aperture = fNum;
                if (subIfd.TryGetDouble(ExifDirectoryBase.TagExposureTime, out var expTime))
                    meta.ShutterSpeed = expTime;
                if (subIfd.TryGetDouble(ExifDirectoryBase.TagExposureBias, out var expBias))
                    meta.ExposureBias = expBias;
                if (subIfd.TryGetDouble(ExifDirectoryBase.TagFocalLength, out var fl))
                    meta.FocalLength = fl;

                meta.DateTimeOriginal =
                    subIfd.GetDescription(ExifDirectoryBase.TagDateTimeOriginal)
                    ?? subIfd.GetDescription(ExifDirectoryBase.TagDateTimeDigitized)
                    ?? ifd0?.GetDescription(ExifDirectoryBase.TagDateTime);

                if (subIfd.TryGetInt32(ExifDirectoryBase.TagFlash, out var flash))
                    meta.FlashFired = (flash & 1) == 1;
                if (subIfd.TryGetInt32(ExifDirectoryBase.TagWhiteBalanceMode, out var wb))
                    meta.WhiteBalance = wb == 0 ? "Auto" : "Manual";
                if (subIfd.TryGetInt32(ExifDirectoryBase.TagExifImageWidth, out var ew) && ew > 0)
                    meta.PixelWidth = ew;
                if (subIfd.TryGetInt32(ExifDirectoryBase.TagExifImageHeight, out var eh) && eh > 0)
                    meta.PixelHeight = eh;
            }
            else if (ifd0 != null)
            {
                meta.DateTimeOriginal = ifd0.GetDescription(ExifDirectoryBase.TagDateTime);
            }

            if (meta.PixelWidth is null or <= 0 || meta.PixelHeight is null or <= 0)
            {
                var jpeg = directories.OfType<JpegDirectory>().FirstOrDefault();
                if (jpeg != null)
                {
                    if (jpeg.TryGetInt32(JpegDirectory.TagImageWidth, out var jw)) meta.PixelWidth = jw;
                    if (jpeg.TryGetInt32(JpegDirectory.TagImageHeight, out var jh)) meta.PixelHeight = jh;
                }
                var png = directories.OfType<PngDirectory>().FirstOrDefault();
                if (png != null && (meta.PixelWidth is null or <= 0))
                {
                    if (png.TryGetInt32(PngDirectory.TagImageWidth, out var pw)) meta.PixelWidth = pw;
                    if (png.TryGetInt32(PngDirectory.TagImageHeight, out var ph)) meta.PixelHeight = ph;
                }
            }

            if (meta.PixelWidth is null or <= 0 || meta.PixelHeight is null or <= 0)
            {
                using var codec = SKCodec.Create(photoPath);
                if (codec != null)
                {
                    meta.PixelWidth = codec.Info.Width;
                    meta.PixelHeight = codec.Info.Height;
                }
            }
        }
        catch
        {
            // Best-effort EXIF extraction
        }

        return meta;
    }

    public static HistogramData ComputeHistogram(string photoPath, int bins = 64)
    {
        try
        {
            if (!File.Exists(photoPath)) return HistogramData.Empty;
            using var bitmap = ImageEditorEngine.LoadOrientedBitmap(photoPath, 160);
            if (bitmap == null) return HistogramData.Empty;
            return ComputeHistogram(bitmap, bins);
        }
        catch
        {
            return HistogramData.Empty;
        }
    }

    public static HistogramData ComputeHistogram(SKBitmap bitmap, int bins = 64)
    {
        int w = bitmap.Width;
        int h = bitmap.Height;
        if (w <= 0 || h <= 0) return HistogramData.Empty;

        int[] rBins = new int[bins];
        int[] gBins = new int[bins];
        int[] bBins = new int[bins];
        int[] lBins = new int[bins];

        int stepX = Math.Max(1, w / 160);
        int stepY = Math.Max(1, h / 160);

        for (int y = 0; y < h; y += stepY)
        {
            for (int x = 0; x < w; x += stepX)
            {
                var c = bitmap.GetPixel(x, y);
                int r = c.Red;
                int g = c.Green;
                int b = c.Blue;
                int lum = (int)(0.2126 * r + 0.7152 * g + 0.0722 * b);

                rBins[Math.Min(bins - 1, r * bins / 256)]++;
                gBins[Math.Min(bins - 1, g * bins / 256)]++;
                bBins[Math.Min(bins - 1, b * bins / 256)]++;
                lBins[Math.Min(bins - 1, lum * bins / 256)]++;
            }
        }

        int interiorMax = 1;
        for (int i = 1; i < bins - 1; i++)
        {
            interiorMax = Math.Max(interiorMax, rBins[i]);
            interiorMax = Math.Max(interiorMax, gBins[i]);
            interiorMax = Math.Max(interiorMax, bBins[i]);
        }

        float norm = interiorMax;
        float[] rF = new float[bins];
        float[] gF = new float[bins];
        float[] bF = new float[bins];
        float[] lF = new float[bins];

        for (int i = 0; i < bins; i++)
        {
            rF[i] = Math.Min(1f, rBins[i] / norm);
            gF[i] = Math.Min(1f, gBins[i] / norm);
            bF[i] = Math.Min(1f, bBins[i] / norm);
            lF[i] = Math.Min(1f, lBins[i] / norm);
        }

        return new HistogramData(rF, gF, bF, lF);
    }
}
