using CRM.EndPoint.FrontEnd.Services.Images;
using SkiaSharp;
using Xunit;

namespace CRM.Taxation.Tests;

public sealed class ProfileImageOptimizerTests
{
    [Theory]
    [InlineData(1200, 800, 400)]
    [InlineData(72, 90, 72)]
    public void ConvertsJpegToSquareWebpWithoutUpscaling(int width, int height, int expectedSide)
    {
        using var original = new SKBitmap(width, height);
        original.Erase(SKColors.Coral);
        using var jpeg = original.Encode(SKEncodedImageFormat.Jpeg, 95);

        var result = ImageOptimizer.OptimizeSquareWebp(jpeg.ToArray(), ImageOptimizationOptions.Profile);

        using var data = SKData.CreateCopy(result);
        using var codec = SKCodec.Create(data);
        Assert.NotNull(codec);
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.Equal(expectedSide, codec.Info.Width);
        Assert.Equal(expectedSide, codec.Info.Height);
        Assert.InRange(result.Length, 1, 50 * 1024);
    }

    [Fact]
    public void EnforcesByteLimitOnDetailedImage()
    {
        using var bitmap = new SKBitmap(400, 400);
        var random = new Random(17);
        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
            bitmap.SetPixel(x, y, new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)));
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);

        var result = ImageOptimizer.OptimizeSquareWebp(png.ToArray(), ImageOptimizationOptions.Profile);

        Assert.InRange(result.Length, 1, 50 * 1024);
        using var data = SKData.CreateCopy(result);
        using var codec = SKCodec.Create(data);
        Assert.Equal(SKEncodedImageFormat.Webp, codec.EncodedFormat);
        Assert.InRange(codec.Info.Width, 1, 400);
        Assert.Equal(codec.Info.Width, codec.Info.Height);
    }

    [Fact]
    public void CompliantWebpIsNotReencoded()
    {
        using var bitmap = new SKBitmap(120, 120);
        bitmap.Erase(SKColors.SteelBlue);
        using var webp = bitmap.Encode(SKEncodedImageFormat.Webp, 80);
        var input = webp.ToArray();

        var result = ImageOptimizer.OptimizeSquareWebp(input, ImageOptimizationOptions.Profile);

        Assert.Same(input, result);
    }

    [Fact]
    public void RejectsNonImageAndExcessivePixelCount()
    {
        Assert.Throws<InvalidDataException>(() =>
            ImageOptimizer.OptimizeSquareWebp([1, 2, 3], ImageOptimizationOptions.Profile));

        using var bitmap = new SKBitmap(100, 100);
        bitmap.Erase(SKColors.Black);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var restricted = ImageOptimizationOptions.Profile with { MaxInputPixels = 9_999 };
        Assert.Throws<InvalidDataException>(() =>
            ImageOptimizer.OptimizeSquareWebp(png.ToArray(), restricted));
    }
}
