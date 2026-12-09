using System;
using System.Buffers.Binary;
using System.IO;
using SkiaSharp;

namespace CRM.EndPoint.FrontEnd.Services.Images;

public sealed record ImageOptimizationOptions(int MaxSide, int MaxBytes, int InitialQuality, int MinimumQuality, long MaxInputPixels)
{
    public static ImageOptimizationOptions Profile { get; } = new(400, 50 * 1024, 80, 60, 16_000_000);
}

/// <summary>Produces a metadata-free, single-frame square WebP with hard size and dimension limits.</summary>
public static class ImageOptimizer
{
    public static byte[] OptimizeSquareWebp(byte[] input, ImageOptimizationOptions options)
    {
        if (input is null || input.Length == 0) throw new InvalidDataException("Empty image.");
        if (options.MaxSide < 1 || options.MaxBytes < 1 || options.MaxInputPixels < 1 ||
            options.MinimumQuality < 0 || options.InitialQuality > 100 || options.MinimumQuality > options.InitialQuality)
            throw new ArgumentOutOfRangeException(nameof(options));

        using var data = SKData.CreateCopy(input);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp) ||
            codec.FrameCount != 1)
            throw new InvalidDataException("Unsupported or animated image.");

        var info = codec.Info;
        if (info.Width < 1 || info.Height < 1 || (long)info.Width * info.Height > options.MaxInputPixels)
            throw new InvalidDataException("Image dimensions exceed the decoding limit.");

        var alpha = info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
        var bitmapInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Bgra8888, alpha);
        using var decoded = new SKBitmap(bitmapInfo);
        if (decoded.GetPixels() == IntPtr.Zero || codec.GetPixels(bitmapInfo, decoded.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException("The image could not be decoded completely.");

        if (codec.EncodedFormat == SKEncodedImageFormat.Webp && codec.EncodedOrigin == SKEncodedOrigin.TopLeft &&
            info.Width == info.Height && info.Width <= options.MaxSide && input.Length <= options.MaxBytes &&
            IsMetadataFreeWebp(input))
            return input;

        var side = Math.Min(options.MaxSide, Math.Min(info.Width, info.Height));
        while (true)
        {
            using var output = RenderSquare(decoded, codec.EncodedOrigin, side);
            for (var quality = options.InitialQuality; ; quality = Math.Max(options.MinimumQuality, quality - 5))
            {
                using var encoded = output.Encode(SKEncodedImageFormat.Webp, quality);
                if (encoded is null) throw new InvalidDataException("WebP encoding failed.");
                if (encoded.Size > 0 && encoded.Size <= options.MaxBytes)
                    return encoded.ToArray();
                if (quality == options.MinimumQuality) break;
            }

            if (side == 1) throw new InvalidDataException("The image cannot meet the size limit.");
            side = Math.Max(1, (int)Math.Floor(side * 0.85));
        }
    }

    private static SKBitmap RenderSquare(SKBitmap input, SKEncodedOrigin origin, int side)
    {
        var output = new SKBitmap(side, side, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(side / 2f, side / 2f);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180); break;
            case SKEncodedOrigin.BottomLeft: canvas.Scale(1, -1); break;
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;
            case SKEncodedOrigin.RightTop: canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.RotateDegrees(90); canvas.Scale(-1, 1); break;
            case SKEncodedOrigin.LeftBottom: canvas.RotateDegrees(-90); break;
        }

        var sourceSide = Math.Min(input.Width, input.Height);
        var left = (input.Width - sourceSide) / 2f;
        var top = (input.Height - sourceSide) / 2f;
        var source = new SKRect(left, top, left + sourceSide, top + sourceSide);
        var target = new SKRect(-side / 2f, -side / 2f, side / 2f, side / 2f);
        using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
        canvas.DrawBitmap(input, source, target, paint);
        canvas.Flush();
        return output;
    }

    // Only allow the image payload, alpha and extended header. Reject metadata,
    // animation, unknown chunks, malformed lengths and trailing bytes.
    private static bool IsMetadataFreeWebp(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 20 || !bytes[..4].SequenceEqual("RIFF"u8) ||
            !bytes.Slice(8, 4).SequenceEqual("WEBP"u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(4, 4)) != (uint)(bytes.Length - 8))
            return false;

        var imageChunks = 0;
        var offset = 12;
        while (offset < bytes.Length)
        {
            if (bytes.Length - offset < 8) return false;
            var type = bytes.Slice(offset, 4);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset + 4, 4));
            var paddedLength = (long)length + (length & 1);
            if (paddedLength > bytes.Length - offset - 8) return false;

            if (type.SequenceEqual("VP8 "u8) || type.SequenceEqual("VP8L"u8))
                imageChunks++;
            else if (type.SequenceEqual("VP8X"u8))
            {
                if (length != 10 || (bytes[offset + 8] & ~0x10) != 0) return false;
            }
            else if (!type.SequenceEqual("ALPH"u8))
                return false;

            offset += 8 + (int)paddedLength;
        }
        return imageChunks == 1;
    }
}
