using PonyStudio.Models;
using PonyStudio.Services;
using SkiaSharp;
using Xunit;

namespace PonyStudio.Tests;

public class ImageEditorEngineTests
{
    [Fact]
    public void ComputeWhiteBalance_WarmCastProducesNegativeTemperature()
    {
        // Warm yellow/red cast (R > B) -> negative temperature to cool it down
        var (temp, tint) = ImageEditorEngine.Shared.ComputeWhiteBalance(230, 200, 150);
        Assert.True(temp < 0);
        Assert.InRange(tint, -100, 100);
    }

    [Fact]
    public void ComputeWhiteBalance_NeutralGrayProducesZero()
    {
        var (temp, tint) = ImageEditorEngine.Shared.ComputeWhiteBalance(180, 180, 180);
        Assert.Equal(0, temp);
        Assert.Equal(0, tint);
    }

    [Fact]
    public void ComputeInscribedRect_ShrinksWhenRotated()
    {
        var (w, h) = ImageEditorEngine.ComputeInscribedRect(1000, 800, 10.0);
        Assert.True(w < 1000 && w > 500);
        Assert.True(h < 800 && h > 400);
    }

    [Fact]
    public void Render_AppliesCropRotateAndColorEQWithoutError()
    {
        using var src = new SKBitmap(200, 100, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var c = new SKCanvas(src))
        {
            c.Clear(new SKColor(220, 180, 160));
        }

        var recipe = new EditRecipe
        {
            RotationQuarterTurns = 1,
            Exposure = 0.25,
            HighlightRecovery = 40,
            WbTemperature = -15,
            CropLeft = 0.1,
            CropRight = 0.1
        };
        recipe.ColorEQ.Saturation[0] = 20;

        using var output = ImageEditorEngine.Shared.Render(src, recipe, applyCrop: true, applyStraighten: true);
        Assert.True(output.Width > 0);
        Assert.True(output.Height > 0);
        // Rotated 90 deg -> original 200x100 becomes 100x200, then cropped 20% width -> ~80x200
        Assert.InRange(output.Width, 76, 84);
        Assert.Equal(200, output.Height);
    }
}
