using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PonyStudio.Models;
using PonyStudio.Stores;
using SkiaSharp;

namespace PonyStudio.Services;

public sealed class ImageEditorEngine
{
    public static ImageEditorEngine Shared { get; } = new();

    private readonly object _lutLock = new();
    private ColorEQSettings? _cachedColorEQKey;
    private float[]? _cachedColorEQLut;
    private const int LutDim = 32;

    private ImageEditorEngine() { }

    public static SKBitmap? LoadOrientedBitmap(string photoPath, int maxDimension = 0)
    {
        try
        {
            if (!File.Exists(photoPath)) return null;
            using var stream = new FileStream(photoPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var codec = SKCodec.Create(stream);
            if (codec == null) return null;

            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            if (maxDimension > 0 && Math.Max(info.Width, info.Height) > maxDimension)
            {
                float scale = (float)maxDimension / Math.Max(info.Width, info.Height);
                var scaledSize = codec.GetScaledDimensions(scale);
                info = new SKImageInfo(Math.Max(1, scaledSize.Width), Math.Max(1, scaledSize.Height), SKColorType.Bgra8888, SKAlphaType.Premul);
            }

            var raw = new SKBitmap(info);
            var res = codec.GetPixels(info, raw.GetPixels());
            if (res != SKCodecResult.Success && res != SKCodecResult.IncompleteInput)
            {
                raw.Dispose();
                return null;
            }

            var oriented = ApplyEncodedOrigin(raw, codec.EncodedOrigin);
            if (!ReferenceEquals(oriented, raw)) raw.Dispose();

            if (maxDimension > 0 && Math.Max(oriented.Width, oriented.Height) > maxDimension)
            {
                float scale = (float)maxDimension / Math.Max(oriented.Width, oriented.Height);
                int nw = Math.Max(1, (int)Math.Round(oriented.Width * scale));
                int nh = Math.Max(1, (int)Math.Round(oriented.Height * scale));
                var resized = oriented.Resize(new SKImageInfo(nw, nh, SKColorType.Bgra8888, SKAlphaType.Premul), SKFilterQuality.Medium);
                if (resized != null)
                {
                    oriented.Dispose();
                    return resized;
                }
            }

            return oriented;
        }
        catch
        {
            return null;
        }
    }

    private static SKBitmap ApplyEncodedOrigin(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft || origin == SKEncodedOrigin.Default)
            return bitmap;

        bool swapWH = origin is SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftBottom
            or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom;
        int w = swapWH ? bitmap.Height : bitmap.Width;
        int h = swapWH ? bitmap.Width : bitmap.Height;

        var dst = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dst);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, w / 2f, h / 2f);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, w / 2f, h / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, w / 2f, h / 2f);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Translate(w, 0);
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(w, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(0, h);
                canvas.RotateDegrees(270);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, h);
                canvas.RotateDegrees(270);
                break;
        }
        canvas.DrawBitmap(bitmap, 0, 0);
        return dst;
    }

    public static BitmapSource? ToBitmapSource(SKBitmap bitmap)
    {
        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0) return null;
        SKBitmap working = bitmap;
        bool disposeWorking = false;
        if (bitmap.ColorType != SKColorType.Bgra8888)
        {
            working = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var c = new SKCanvas(working);
            c.DrawBitmap(bitmap, 0, 0);
            disposeWorking = true;
        }

        try
        {
            int stride = working.RowBytes;
            int size = stride * working.Height;
            var pixels = new byte[size];
            Marshal.Copy(working.GetPixels(), pixels, 0, size);
            var bs = BitmapSource.Create(
                working.Width,
                working.Height,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                pixels,
                stride);
            bs.Freeze();
            return bs;
        }
        finally
        {
            if (disposeWorking) working.Dispose();
        }
    }

    public (int R, int G, int B)? SampleAverageRgb(SKBitmap bitmap, double normalizedX, double normalizedY, int radius = 2)
    {
        int w = bitmap.Width;
        int h = bitmap.Height;
        if (w <= 0 || h <= 0) return null;

        double u = Math.Clamp(normalizedX, 0.0, 1.0);
        double v = Math.Clamp(normalizedY, 0.0, 1.0);
        int cx = Math.Clamp((int)Math.Round(u * (w - 1)), 0, w - 1);
        int cy = Math.Clamp((int)Math.Round(v * (h - 1)), 0, h - 1);

        int minX = Math.Max(0, cx - radius);
        int maxX = Math.Min(w - 1, cx + radius);
        int minY = Math.Max(0, cy - radius);
        int maxY = Math.Min(h - 1, cy + radius);

        long sumR = 0, sumG = 0, sumB = 0;
        int count = 0;
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                var px = bitmap.GetPixel(x, y);
                sumR += px.Red;
                sumG += px.Green;
                sumB += px.Blue;
                count++;
            }
        }
        if (count == 0) return null;
        return ((int)(sumR / count), (int)(sumG / count), (int)(sumB / count));
    }

    /// <summary>
    /// Exact ACDSee-style White Balance neutralizer matching macOS PonyStudio.
    /// </summary>
    public (double Temperature, double Tint) ComputeWhiteBalance(int r8, int g8, int b8)
    {
        double r = Math.Max(0.02, r8 / 255.0);
        double g = Math.Max(0.02, g8 / 255.0);
        double b = Math.Max(0.02, b8 / 255.0);

        double tempLog = Math.Log2(b / r);
        double temperature = Math.Clamp(Math.Round(tempLog * 78.0), -100.0, 100.0);

        double rbAvg = Math.Max(0.02, (r + b) * 0.5);
        double tintLog = Math.Log2(g / rbAvg);
        double tint = Math.Clamp(Math.Round(tintLog * 115.0), -100.0, 100.0);

        return (temperature, tint);
    }

    /// <summary>
    /// Computes inscribed rectangle dimensions inside a rotated W x H frame (zero black corners).
    /// </summary>
    public static (double Width, double Height) ComputeInscribedRect(double w, double h, double angleDegrees)
    {
        double rad = Math.Abs(angleDegrees) * Math.PI / 180.0;
        double absSin = Math.Abs(Math.Sin(rad));
        double absCos = Math.Abs(Math.Cos(rad));
        double denomW = w * absCos + h * absSin;
        double denomH = w * absSin + h * absCos;
        if (denomW <= 1 || denomH <= 1) return (w, h);
        double scale = Math.Min(w / denomW, h / denomH);
        return (Math.Max(16, w * scale), Math.Max(16, h * scale));
    }

    public SKBitmap Render(SKBitmap source, EditRecipe recipe, bool applyCrop = true, bool applyStraighten = true)
    {
        if (recipe.IsDefault)
        {
            return source.Copy();
        }

        SKBitmap current = source.Copy();

        // 1. 90-degree quarter turns (clockwise)
        int turns = ((recipe.RotationQuarterTurns % 4) + 4) % 4;
        if (turns != 0)
        {
            var next = RotateQuarterTurns(current, turns);
            current.Dispose();
            current = next;
        }

        // 2. Flip Horizontal / Vertical
        if (recipe.FlipHorizontal || recipe.FlipVertical)
        {
            var next = FlipBitmap(current, recipe.FlipHorizontal, recipe.FlipVertical);
            current.Dispose();
            current = next;
        }

        // 2.5 Perspective Correction
        if (recipe.HasPerspective)
        {
            var next = ApplyPerspective(current, recipe);
            current.Dispose();
            current = next;
        }

        // 3. Fine Straighten rotation (-45 .. +45 deg)
        bool didApplyCrop = false;
        if (applyStraighten && Math.Abs(recipe.StraightenAngle) > 0.05)
        {
            var next = ApplyStraightenAndOptionalCrop(current, recipe, applyCrop, out didApplyCrop);
            current.Dispose();
            current = next;
        }

        // 4. Pixel color adjustments (White Balance, Exposure, Brightness, Contrast, Shadows/Highlights, Highlight Recovery, Color EQ 3D LUT)
        ApplyColorPipelineInPlace(current, recipe);

        // 5. Normalized Crop (top-down coordinates)
        if (!didApplyCrop && applyCrop && recipe.HasCrop && current.Width > 10 && current.Height > 10)
        {
            double left = Math.Clamp(recipe.CropLeft, 0.0, 0.95);
            double right = Math.Clamp(recipe.CropRight, 0.0, 0.95 - left);
            double top = Math.Clamp(recipe.CropTop, 0.0, 0.95);
            double bottom = Math.Clamp(recipe.CropBottom, 0.0, 0.95 - top);

            int x = (int)Math.Round(current.Width * left);
            int y = (int)Math.Round(current.Height * top);
            int cw = Math.Max(8, (int)Math.Round(current.Width * (1.0 - left - right)));
            int ch = Math.Max(8, (int)Math.Round(current.Height * (1.0 - top - bottom)));
            x = Math.Clamp(x, 0, current.Width - 1);
            y = Math.Clamp(y, 0, current.Height - 1);
            cw = Math.Min(cw, current.Width - x);
            ch = Math.Min(ch, current.Height - y);

            var cropped = CropBitmap(current, new SKRectI(x, y, x + cw, y + ch));
            current.Dispose();
            current = cropped;
        }

        return current;
    }

    public bool SaveEditedToDisplayFile(string displayPath, EditRecipe recipe)
    {
        var ext = Path.GetExtension(displayPath).TrimStart('.').ToLowerInvariant();
        if (FileSystemService.RawImageExtensions.Contains(ext)) return false;

        if (!OriginalBackupStore.EnsureBackupExists(displayPath)) return false;
        var originalPath = OriginalBackupStore.SourceOriginalPath(displayPath);

        using var source = LoadOrientedBitmap(originalPath, 0);
        if (source == null) return false;

        using var rendered = Render(source, recipe, applyCrop: true, applyStraighten: true);
        var wpfBitmap = ToBitmapSource(rendered);
        if (wpfBitmap == null) return false;

        // Preserve original EXIF metadata via WIC (reset Orientation to 1 since we already applied orientation)
        BitmapMetadata? preservedMeta = TryExtractPreservedMetadata(originalPath);

        var dir = Path.GetDirectoryName(displayPath) ?? string.Empty;
        var tempPath = Path.Combine(dir, $".ponystudio_tmp_{Guid.NewGuid():N}.{ext}");
        try
        {
            BitmapEncoder encoder = ext switch
            {
                "png" => new PngBitmapEncoder(),
                "tif" or "tiff" => new TiffBitmapEncoder(),
                _ => new JpegBitmapEncoder { QualityLevel = 94 }
            };

            BitmapFrame frame;
            try
            {
                frame = preservedMeta != null && ext is "jpg" or "jpeg" or "jpe" or "tif" or "tiff"
                    ? BitmapFrame.Create(wpfBitmap, null, preservedMeta, null)
                    : BitmapFrame.Create(wpfBitmap);
            }
            catch
            {
                frame = BitmapFrame.Create(wpfBitmap);
            }

            encoder.Frames.Add(frame);
            using (var outStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                encoder.Save(outStream);
            }

            File.Move(tempPath, displayPath, overwrite: true);
            ThumbnailCache.Shared.Invalidate(displayPath);
            return true;
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            return false;
        }
    }

    public bool Export(string sourcePath, string destinationPath, EditRecipe recipe, ExportFormat format, int jpegQuality = 92)
    {
        try
        {
            var originalPath = OriginalBackupStore.SourceOriginalPath(sourcePath);
            using var source = LoadOrientedBitmap(originalPath, 0);
            if (source == null) return false;

            using var rendered = Render(source, recipe, applyCrop: true, applyStraighten: true);
            var wpfBitmap = ToBitmapSource(rendered);
            if (wpfBitmap == null) return false;

            BitmapEncoder encoder = format == ExportFormat.Png
                ? new PngBitmapEncoder()
                : new JpegBitmapEncoder { QualityLevel = jpegQuality };

            BitmapMetadata? preservedMeta = format == ExportFormat.Jpeg ? TryExtractPreservedMetadata(originalPath) : null;
            BitmapFrame frame;
            try
            {
                frame = preservedMeta != null
                    ? BitmapFrame.Create(wpfBitmap, null, preservedMeta, null)
                    : BitmapFrame.Create(wpfBitmap);
            }
            catch
            {
                frame = BitmapFrame.Create(wpfBitmap);
            }

            encoder.Frames.Add(frame);
            var dir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using var fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
            encoder.Save(fs);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static BitmapMetadata? TryExtractPreservedMetadata(string originalPath)
    {
        try
        {
            using var fs = new FileStream(originalPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count > 0 && decoder.Frames[0].Metadata is BitmapMetadata rawMeta)
            {
                var clone = rawMeta.Clone() as BitmapMetadata;
                if (clone != null)
                {
                    try { clone.SetQuery("/app1/ifd/{ushort=274}", (ushort)1); } catch { }
                    try { clone.SetQuery("System.Photo.Orientation", (ushort)1); } catch { }
                    return clone;
                }
            }
        }
        catch { }
        return null;
    }

    private static SKBitmap RotateQuarterTurns(SKBitmap src, int turns)
    {
        bool swap = turns is 1 or 3;
        int w = swap ? src.Height : src.Width;
        int h = swap ? src.Width : src.Height;
        var dst = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dst);
        canvas.Translate(w / 2f, h / 2f);
        canvas.RotateDegrees(turns * 90f);
        canvas.Translate(-src.Width / 2f, -src.Height / 2f);
        canvas.DrawBitmap(src, 0, 0);
        return dst;
    }

    private static SKBitmap FlipBitmap(SKBitmap src, bool flipH, bool flipV)
    {
        var dst = new SKBitmap(src.Width, src.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dst);
        canvas.Scale(flipH ? -1f : 1f, flipV ? -1f : 1f, src.Width / 2f, src.Height / 2f);
        canvas.DrawBitmap(src, 0, 0);
        return dst;
    }

    private static SKBitmap ApplyPerspective(SKBitmap src, EditRecipe recipe)
    {
        float w = src.Width;
        float h = src.Height;
        if (w <= 16 || h <= 16) return src.Copy();

        float v = (float)(Math.Clamp(recipe.PerspectiveVertical, -100, 100) / 100.0);
        float hz = (float)(Math.Clamp(recipe.PerspectiveHorizontal, -100, 100) / 100.0);
        float vs = (float)(Math.Clamp(recipe.PerspectiveVerticalShear, -100, 100) / 100.0);
        float hs = (float)(Math.Clamp(recipe.PerspectiveHorizontalShear, -100, 100) / 100.0);

        float dv = v * 0.22f * w;
        float dh = hz * 0.22f * h;
        float dhs = hs * 0.20f * w;
        float dvs = vs * 0.20f * h;

        // Top-down coordinates matching Mac CoreImage bottom-up mapping
        var tl = new SKPoint(-dv + dhs, dh + dvs);
        var tr = new SKPoint(w + dv + dhs, -dh - dvs);
        var bl = new SKPoint(dv - dhs, h - dh + dvs);
        var br = new SKPoint(w - dv - dhs, h + dh - dvs);

        float safeLeft = Math.Max(tl.X, bl.X);
        float safeRight = Math.Min(tr.X, br.X);
        float safeTop = Math.Max(tl.Y, tr.Y);
        float safeBottom = Math.Min(bl.Y, br.Y);

        int outW = Math.Max(16, (int)Math.Round(safeRight - safeLeft));
        int outH = Math.Max(16, (int)Math.Round(safeBottom - safeTop));

        var dst = new SKBitmap(outW, outH, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dst);
        canvas.Translate(-safeLeft, -safeTop);

        if (TryComputeHomography(
            new[] { new SKPoint(0, 0), new SKPoint(w, 0), new SKPoint(w, h), new SKPoint(0, h) },
            new[] { tl, tr, br, bl },
            out var matrix))
        {
            canvas.Concat(ref matrix);
        }

        using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
        canvas.DrawBitmap(src, 0, 0, paint);
        return dst;
    }

    private static bool TryComputeHomography(SKPoint[] s, SKPoint[] d, out SKMatrix matrix)
    {
        // Solve 8x8 linear system for projective transform
        double[,] a = new double[8, 9];
        for (int i = 0; i < 4; i++)
        {
            double sx = s[i].X, sy = s[i].Y, dx = d[i].X, dy = d[i].Y;
            a[2 * i, 0] = sx; a[2 * i, 1] = sy; a[2 * i, 2] = 1;
            a[2 * i, 6] = -dx * sx; a[2 * i, 7] = -dx * sy; a[2 * i, 8] = dx;

            a[2 * i + 1, 3] = sx; a[2 * i + 1, 4] = sy; a[2 * i + 1, 5] = 1;
            a[2 * i + 1, 6] = -dy * sx; a[2 * i + 1, 7] = -dy * sy; a[2 * i + 1, 8] = dy;
        }

        for (int col = 0; col < 8; col++)
        {
            int pivot = col;
            for (int r = col + 1; r < 8; r++)
            {
                if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col])) pivot = r;
            }
            if (Math.Abs(a[pivot, col]) < 1e-9)
            {
                matrix = SKMatrix.Identity;
                return false;
            }
            if (pivot != col)
            {
                for (int k = col; k < 9; k++) (a[col, k], a[pivot, k]) = (a[pivot, k], a[col, k]);
            }
            double div = a[col, col];
            for (int k = col; k < 9; k++) a[col, k] /= div;
            for (int r = 0; r < 8; r++)
            {
                if (r == col) continue;
                double factor = a[r, col];
                for (int k = col; k < 9; k++) a[r, k] -= factor * a[col, k];
            }
        }

        matrix = new SKMatrix(
            (float)a[0, 8], (float)a[1, 8], (float)a[2, 8],
            (float)a[3, 8], (float)a[4, 8], (float)a[5, 8],
            (float)a[6, 8], (float)a[7, 8], 1f);
        return true;
    }

    private static SKBitmap ApplyStraightenAndOptionalCrop(SKBitmap src, EditRecipe recipe, bool applyCrop, out bool didApplyCrop)
    {
        didApplyCrop = false;
        double w = src.Width;
        double h = src.Height;
        double angle = recipe.StraightenAngle;

        if (applyCrop && recipe.HasCrop && w > 10 && h > 10)
        {
            double left = Math.Clamp(recipe.CropLeft, -0.35, 0.95);
            double right = Math.Clamp(recipe.CropRight, -0.35, 0.95 - left);
            double top = Math.Clamp(recipe.CropTop, -0.35, 0.95);
            double bottom = Math.Clamp(recipe.CropBottom, -0.35, 0.95 - top);

            int outW = Math.Max(8, (int)Math.Round(w * (1.0 - left - right)));
            int outH = Math.Max(8, (int)Math.Round(h * (1.0 - top - bottom)));
            float cropX = (float)(w * left);
            float cropY = (float)(h * top);

            var dst = new SKBitmap(outW, outH, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(dst);
            canvas.Clear(SKColors.Black);
            canvas.Translate(-cropX, -cropY);
            canvas.RotateDegrees((float)angle, (float)(w / 2.0), (float)(h / 2.0));
            using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
            canvas.DrawBitmap(src, 0, 0, paint);
            didApplyCrop = true;
            return dst;
        }
        else
        {
            var (cropW, cropH) = ComputeInscribedRect(w, h, angle);
            int outW = Math.Max(16, (int)Math.Round(cropW));
            int outH = Math.Max(16, (int)Math.Round(cropH));

            var dst = new SKBitmap(outW, outH, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(dst);
            canvas.Translate(outW / 2f, outH / 2f);
            canvas.RotateDegrees((float)angle);
            canvas.Translate(-(float)(w / 2.0), -(float)(h / 2.0));
            using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
            canvas.DrawBitmap(src, 0, 0, paint);
            return dst;
        }
    }

    private static SKBitmap CropBitmap(SKBitmap src, SKRectI rect)
    {
        var dst = new SKBitmap(rect.Width, rect.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(dst);
        canvas.DrawBitmap(src, rect, new SKRect(0, 0, rect.Width, rect.Height));
        return dst;
    }

    private unsafe void ApplyColorPipelineInPlace(SKBitmap bmp, EditRecipe recipe)
    {
        double wbFactor = Math.Clamp(recipe.WbStrength / 100.0, 0.0, 1.0);
        double effTemp = recipe.WbTemperature * wbFactor;
        double effTint = recipe.WbTint * wbFactor;
        bool hasWB = Math.Abs(effTemp) > 0.1 || Math.Abs(effTint) > 0.1;

        // Per-channel gains calibrated to match Mac CIFilter.temperatureAndTint & ComputeWhiteBalance
        float wbR = 1f, wbG = 1f, wbB = 1f;
        if (hasWB)
        {
            wbR = (float)Math.Pow(2.0, effTemp / 156.0);
            wbB = (float)Math.Pow(2.0, -effTemp / 156.0);
            wbG = (float)Math.Pow(2.0, -effTint / 115.0);
            // Keep overall luminance balanced
            float avg = (wbR + wbG + wbB) / 3f;
            if (avg > 0.01f)
            {
                wbR /= avg;
                wbG /= avg;
                wbB /= avg;
            }
        }

        bool hasExp = Math.Abs(recipe.Exposure) > 0.005;
        float expGain = hasExp ? (float)Math.Pow(2.0, recipe.Exposure) : 1f;

        bool hasBC = Math.Abs(recipe.Brightness) > 0.005 || Math.Abs(recipe.Contrast - 1.0) > 0.005;
        float bright = (float)recipe.Brightness;
        float contrast = (float)recipe.Contrast;

        float shadows = (float)recipe.Shadows;
        float highlights = (float)recipe.Highlights;
        float recNorm = (float)Math.Clamp(recipe.HighlightRecovery / 100.0, 0.0, 1.0);
        bool hasTone = Math.Abs(shadows) > 0.005 || Math.Abs(highlights) > 0.005 || recNorm > 0.005;

        bool hasColorEQ = recipe.ColorEQ != null && !recipe.ColorEQ.IsDefault;
        float[]? lut = hasColorEQ ? GetOrBuildColorEQLut(recipe.ColorEQ!) : null;

        if (!hasWB && !hasExp && !hasBC && !hasTone && !hasColorEQ) return;

        int w = bmp.Width;
        int h = bmp.Height;
        int stride = bmp.RowBytes;
        IntPtr basePtr = bmp.GetPixels();

        Parallel.For(0, h, y =>
        {
            byte* row = (byte*)basePtr + y * stride;
            for (int x = 0; x < w; x++)
            {
                int idx = x * 4;
                float b = row[idx] / 255f;
                float g = row[idx + 1] / 255f;
                float r = row[idx + 2] / 255f;

                if (hasWB)
                {
                    r = Math.Clamp(r * wbR, 0f, 1f);
                    g = Math.Clamp(g * wbG, 0f, 1f);
                    b = Math.Clamp(b * wbB, 0f, 1f);
                }

                if (hasExp)
                {
                    r = Math.Clamp(r * expGain, 0f, 1f);
                    g = Math.Clamp(g * expGain, 0f, 1f);
                    b = Math.Clamp(b * expGain, 0f, 1f);
                }

                if (hasBC)
                {
                    r = Math.Clamp((r - 0.5f) * contrast + 0.5f + bright, 0f, 1f);
                    g = Math.Clamp((g - 0.5f) * contrast + 0.5f + bright, 0f, 1f);
                    b = Math.Clamp((b - 0.5f) * contrast + 0.5f + bright, 0f, 1f);
                }

                if (hasTone)
                {
                    float lum = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                    float delta = 0f;

                    if (Math.Abs(shadows) > 0.005f)
                    {
                        float shadowMask = (1f - lum) * (1f - lum);
                        delta += shadows * 0.35f * shadowMask;
                    }

                    if (Math.Abs(highlights) > 0.005f || recNorm > 0.005f)
                    {
                        float hiMask = lum * lum;
                        delta += highlights * 0.35f * hiMask;
                        if (recNorm > 0.005f && lum > 0.5f)
                        {
                            // Smooth highlight shoulder roll-off matching Mac's tone curve
                            float t = (lum - 0.5f) * 2f; // 0..1 for lum 0.5..1.0
                            float shoulderDrop = recNorm * (0.08f * t * t + 0.11f * t * t * t);
                            delta -= shoulderDrop;
                        }
                    }

                    if (Math.Abs(delta) > 0.0001f)
                    {
                        r = Math.Clamp(r + delta, 0f, 1f);
                        g = Math.Clamp(g + delta, 0f, 1f);
                        b = Math.Clamp(b + delta, 0f, 1f);
                    }
                }

                if (lut != null)
                {
                    SampleLut3D(lut, r, g, b, out r, out g, out b);
                }

                row[idx] = (byte)Math.Clamp((int)Math.Round(b * 255f), 0, 255);
                row[idx + 1] = (byte)Math.Clamp((int)Math.Round(g * 255f), 0, 255);
                row[idx + 2] = (byte)Math.Clamp((int)Math.Round(r * 255f), 0, 255);
            }
        });
    }

    private static void SampleLut3D(float[] lut, float r, float g, float b, out float outR, out float outG, out float outB)
    {
        const int n = LutDim;
        float rf = r * (n - 1);
        float gf = g * (n - 1);
        float bf = b * (n - 1);

        int r0 = Math.Clamp((int)rf, 0, n - 2);
        int g0 = Math.Clamp((int)gf, 0, n - 2);
        int b0 = Math.Clamp((int)bf, 0, n - 2);
        int r1 = r0 + 1, g1 = g0 + 1, b1 = b0 + 1;

        float dr = rf - r0;
        float dg = gf - g0;
        float db = bf - b0;

        int i000 = ((b0 * n + g0) * n + r0) * 3;
        int i100 = ((b0 * n + g0) * n + r1) * 3;
        int i010 = ((b0 * n + g1) * n + r0) * 3;
        int i110 = ((b0 * n + g1) * n + r1) * 3;
        int i001 = ((b1 * n + g0) * n + r0) * 3;
        int i101 = ((b1 * n + g0) * n + r1) * 3;
        int i011 = ((b1 * n + g1) * n + r0) * 3;
        int i111 = ((b1 * n + g1) * n + r1) * 3;

        float w000 = (1 - dr) * (1 - dg) * (1 - db);
        float w100 = dr * (1 - dg) * (1 - db);
        float w010 = (1 - dr) * dg * (1 - db);
        float w110 = dr * dg * (1 - db);
        float w001 = (1 - dr) * (1 - dg) * db;
        float w101 = dr * (1 - dg) * db;
        float w011 = (1 - dr) * dg * db;
        float w111 = dr * dg * db;

        outR = Math.Clamp(
            lut[i000] * w000 + lut[i100] * w100 + lut[i010] * w010 + lut[i110] * w110 +
            lut[i001] * w001 + lut[i101] * w101 + lut[i011] * w011 + lut[i111] * w111, 0f, 1f);
        outG = Math.Clamp(
            lut[i000 + 1] * w000 + lut[i100 + 1] * w100 + lut[i010 + 1] * w010 + lut[i110 + 1] * w110 +
            lut[i001 + 1] * w001 + lut[i101 + 1] * w101 + lut[i011 + 1] * w011 + lut[i111 + 1] * w111, 0f, 1f);
        outB = Math.Clamp(
            lut[i000 + 2] * w000 + lut[i100 + 2] * w100 + lut[i010 + 2] * w010 + lut[i110 + 2] * w110 +
            lut[i001 + 2] * w001 + lut[i101 + 2] * w101 + lut[i011 + 2] * w011 + lut[i111 + 2] * w111, 0f, 1f);
    }

    public float[] GetOrBuildColorEQLut(ColorEQSettings eq)
    {
        lock (_lutLock)
        {
            if (_cachedColorEQKey != null && _cachedColorEQKey.Equals(eq) && _cachedColorEQLut != null)
            {
                return _cachedColorEQLut;
            }
        }

        eq.EnsureLength();
        const int n = LutDim;
        float[] centers = { 0, 30, 60, 120, 180, 240, 280, 320, 360 };
        float[] sat = eq.Saturation.Select(v => (float)(v / 100.0)).ToArray();
        float[] bri = eq.Brightness.Select(v => (float)(v / 100.0)).ToArray();
        float[] hue = eq.Hue.Select(v => (float)(v / 100.0)).ToArray();
        float[] con = eq.Contrast.Select(v => (float)(v / 100.0)).ToArray();
        float[] bal = eq.Balance.Select(v => (float)(v / 100.0)).ToArray();

        var table = new float[n * n * n * 3];
        float denom = n - 1;
        int offset = 0;

        for (int bIdx = 0; bIdx < n; bIdx++)
        {
            float b = bIdx / denom;
            for (int gIdx = 0; gIdx < n; gIdx++)
            {
                float g = gIdx / denom;
                for (int rIdx = 0; rIdx < n; rIdx++)
                {
                    float r = rIdx / denom;
                    float maxC = Math.Max(r, Math.Max(g, b));
                    float minC = Math.Min(r, Math.Min(g, b));
                    float delta = maxC - minC;
                    float l = (maxC + minC) * 0.5f;

                    if (delta < 0.0005f)
                    {
                        table[offset] = r;
                        table[offset + 1] = g;
                        table[offset + 2] = b;
                        offset += 3;
                        continue;
                    }

                    float s = delta / (1f - Math.Abs(2f * l - 1f));
                    float h;
                    if (maxC == r) h = 60f * (((g - b) / delta) % 6f);
                    else if (maxC == g) h = 60f * (((b - r) / delta) + 2f);
                    else h = 60f * (((r - g) / delta) + 4f);
                    if (h < 0) h += 360f;

                    int band = 0;
                    while (band < 7 && h >= centers[band + 1]) band++;
                    int nextBand = (band + 1) % 8;
                    float span = centers[band + 1] - centers[band];
                    float t = Math.Clamp((h - centers[band]) / span, 0f, 1f);
                    float w1 = t * t * (3f - 2f * t);
                    float w0 = 1f - w1;

                    float dSat = w0 * sat[band] + w1 * sat[nextBand];
                    float dBri = w0 * bri[band] + w1 * bri[nextBand];
                    float dHue = w0 * hue[band] + w1 * hue[nextBand];
                    float dCon = w0 * con[band] + w1 * con[nextBand];
                    float dBal = w0 * bal[band] + w1 * bal[nextBand];

                    float satMask = Math.Min(1f, s / 0.08f);

                    float hOut = (h + dHue * 30f * satMask) % 360f;
                    if (hOut < 0) hOut += 360f;

                    float sOut = dSat >= 0
                        ? s + (1f - s) * (dSat * 0.85f) * satMask
                        : s * (1f + dSat);
                    sOut = Math.Clamp(sOut, 0f, 1f);

                    float midWeight = 1f - Math.Abs(2f * l - 1f) * 0.35f;
                    float lOut = Math.Clamp(l + dBri * 0.35f * satMask * midWeight, 0f, 1f);

                    if (Math.Abs(dCon) > 0.001f || Math.Abs(dBal) > 0.001f)
                    {
                        float pivot = 0.5f + dBal * 0.25f;
                        float cFactor = dCon >= 0 ? (1f + dCon * 1.1f) : (1f + dCon * 0.75f);
                        float effContrast = 1f + (cFactor - 1f) * satMask;
                        lOut = Math.Clamp(pivot + (lOut - pivot) * effContrast, 0f, 1f);
                    }

                    float c = (1f - Math.Abs(2f * lOut - 1f)) * sOut;
                    float x = c * (1f - Math.Abs(((hOut / 60f) % 2f) - 1f));
                    float m = lOut - c * 0.5f;

                    float r1, g1, b1;
                    if (hOut < 60) (r1, g1, b1) = (c, x, 0);
                    else if (hOut < 120) (r1, g1, b1) = (x, c, 0);
                    else if (hOut < 180) (r1, g1, b1) = (0, c, x);
                    else if (hOut < 240) (r1, g1, b1) = (0, x, c);
                    else if (hOut < 300) (r1, g1, b1) = (x, 0, c);
                    else (r1, g1, b1) = (c, 0, x);

                    table[offset] = Math.Clamp(r1 + m, 0f, 1f);
                    table[offset + 1] = Math.Clamp(g1 + m, 0f, 1f);
                    table[offset + 2] = Math.Clamp(b1 + m, 0f, 1f);
                    offset += 3;
                }
            }
        }

        lock (_lutLock)
        {
            _cachedColorEQKey = eq.Clone();
            _cachedColorEQLut = table;
        }
        return table;
    }
}
