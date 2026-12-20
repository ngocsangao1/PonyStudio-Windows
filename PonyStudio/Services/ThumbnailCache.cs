using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PonyStudio.Stores;
using SkiaSharp;

namespace PonyStudio.Services;

/// <summary>
/// Thread-safe LRU thumbnail & preview cache with bounded concurrency (4 thumbnail threads, 2 full-image threads).
/// Always decodes crisp thumbnails (560-760px) from actual image pixels, never blurry 160x120 EXIF thumbnails.
/// </summary>
public sealed class ThumbnailCache
{
    public static ThumbnailCache Shared { get; } = new();

    private readonly SemaphoreSlim _thumbGate = new(4, 4);
    private readonly SemaphoreSlim _fullGate = new(2, 2);

    private readonly object _lock = new();
    private readonly Dictionary<string, LinkedListNode<(string Key, BitmapSource Image)>> _map = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<(string Key, BitmapSource Image)> _lru = new();
    private const int MaxEntries = 420;

    private ThumbnailCache() { }

    public void Invalidate(string photoPath)
    {
        lock (_lock)
        {
            var keysToRemove = _map.Keys.Where(k => k.StartsWith(photoPath + "|", StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var k in keysToRemove)
            {
                if (_map.Remove(k, out var node))
                {
                    _lru.Remove(node);
                }
            }
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _map.Clear();
            _lru.Clear();
        }
    }

    public async Task<BitmapSource?> LoadThumbnailAsync(string photoPath, int maxPixelSize = 600, CancellationToken ct = default)
    {
        var key = $"{photoPath}|{maxPixelSize}";
        if (TryGetCached(key, out var cached)) return cached;

        await _thumbGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (TryGetCached(key, out cached)) return cached;

            var bmp = DecodeBitmapSource(photoPath, maxPixelSize);
            if (bmp != null)
            {
                PutCached(key, bmp);
            }
            return bmp;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            _thumbGate.Release();
        }
    }

    public async Task<BitmapSource?> LoadFullImageAsync(string photoPath, int maxPixelSize = 2400, CancellationToken ct = default)
    {
        await _fullGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            return DecodeBitmapSource(photoPath, maxPixelSize);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            _fullGate.Release();
        }
    }

    /// <summary>
    /// Generates a 2x2 collage preview for a patient subfolder using the first 4 photos
    /// strictly following Custom Sort order (if saved) then natural filename order.
    /// </summary>
    public async Task<BitmapSource?> LoadFolderCollageAsync(string folderPath, FolderOrderStore orderStore, CancellationToken ct = default)
    {
        var key = $"FOLDER_2X2|{folderPath}";
        if (TryGetCached(key, out var cached)) return cached;

        await _thumbGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (TryGetCached(key, out cached)) return cached;

            var photos = FileSystemService.ScanPhotos(folderPath);
            if (photos.Count == 0) return null;

            var customOrder = orderStore.GetCustomOrder(folderPath);
            if (customOrder is { Count: > 0 })
            {
                var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < customOrder.Count; i++)
                {
                    rank.TryAdd(customOrder[i], i);
                }
                photos.Sort((a, b) =>
                {
                    bool ha = rank.TryGetValue(a.FileName, out int ia);
                    bool hb = rank.TryGetValue(b.FileName, out int ib);
                    if (ha && hb) return ia.CompareTo(ib);
                    if (ha) return -1;
                    if (hb) return 1;
                    return NaturalStringComparer.Instance.Compare(a.FileName, b.FileName);
                });
            }
            else
            {
                photos.Sort((a, b) => NaturalStringComparer.Instance.Compare(a.FileName, b.FileName));
            }

            var top4 = photos.Take(4).ToList();
            const int tile = 140;
            const int gap = 4;
            int total = tile * 2 + gap;

            using var surface = SKSurface.Create(new SKImageInfo(total, total, SKColorType.Bgra8888, SKAlphaType.Premul));
            var canvas = surface.Canvas;
            canvas.Clear(new SKColor(34, 48, 68));

            var rects = new[]
            {
                new SKRect(0, 0, tile, tile),
                new SKRect(tile + gap, 0, total, tile),
                new SKRect(0, tile + gap, tile, total),
                new SKRect(tile + gap, tile + gap, total, total)
            };

            using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.Medium };
            for (int i = 0; i < top4.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                using var sk = ImageEditorEngine.LoadOrientedBitmap(top4[i].FullPath, 240);
                if (sk == null) continue;
                var dst = rects[i];
                var src = CenterCropRect(sk.Width, sk.Height, dst.Width / dst.Height);
                canvas.DrawBitmap(sk, src, dst, paint);
            }

            using var snap = surface.Snapshot();
            using var finalBmp = SKBitmap.FromImage(snap);
            var wpf = ImageEditorEngine.ToBitmapSource(finalBmp);
            if (wpf != null) PutCached(key, wpf);
            return wpf;
        }
        catch
        {
            return null;
        }
        finally
        {
            _thumbGate.Release();
        }
    }

    private static SKRect CenterCropRect(int w, int h, float targetAspect)
    {
        float srcAspect = (float)w / Math.Max(1, h);
        if (srcAspect > targetAspect)
        {
            float cropW = h * targetAspect;
            float x = (w - cropW) * 0.5f;
            return new SKRect(x, 0, x + cropW, h);
        }
        else
        {
            float cropH = w / targetAspect;
            float y = (h - cropH) * 0.5f;
            return new SKRect(0, y, w, y + cropH);
        }
    }

    private static BitmapSource? DecodeBitmapSource(string photoPath, int maxPixelSize)
    {
        try
        {
            if (!File.Exists(photoPath)) return null;

            // Use SkiaSharp with EXIF orientation handling for consistent orientation & crisp scaling
            using var sk = ImageEditorEngine.LoadOrientedBitmap(photoPath, maxPixelSize);
            if (sk != null)
            {
                return ImageEditorEngine.ToBitmapSource(sk);
            }

            // Fallback to WIC BitmapImage (supports HEIC/RAW when Windows codecs are installed)
            using var fs = new FileStream(photoPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bi.DecodePixelWidth = maxPixelSize;
            bi.StreamSource = fs;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch
        {
            return null;
        }
    }

    private bool TryGetCached(string key, out BitmapSource? image)
    {
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                image = node.Value.Image;
                return true;
            }
            image = null;
            return false;
        }
    }

    private void PutCached(string key, BitmapSource image)
    {
        lock (_lock)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                _lru.Remove(existing);
                _map.Remove(key);
            }
            var node = _lru.AddFirst((key, image));
            _map[key] = node;
            while (_lru.Count > MaxEntries)
            {
                var last = _lru.Last;
                if (last == null) break;
                _map.Remove(last.Value.Key);
                _lru.RemoveLast();
            }
        }
    }
}
