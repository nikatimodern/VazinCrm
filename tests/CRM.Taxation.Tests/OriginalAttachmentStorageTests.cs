using CRM.EndPoint.FrontEnd.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using SkiaSharp;
using Xunit;

namespace CRM.Taxation.Tests;

public sealed class OriginalAttachmentStorageTests
{
    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg, "jpg")]
    [InlineData(SKEncodedImageFormat.Png, "png")]
    public void FinancialAttachmentPreservesExactOriginalBytes(SKEncodedImageFormat format, string extension)
    {
        var root = Path.Combine(Path.GetTempPath(), "crm-attachment-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var image = new SKBitmap(800, 600);
            var random = new Random(31);
            for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
                image.SetPixel(x, y, new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)));
            using var encoded = image.Encode(format, 95);
            var original = encoded.ToArray();
            Assert.True(original.Length > 50 * 1024);

            var saver = new FileSaver(new TestEnvironment(root), new DateTimeServices());
            var url = saver.CreateFileAtt1(original, "receipt", extension, "AcceptedPreFactorImg");

            Assert.Equal("/Uploaded/AcceptedPreFactorImg/receipt." + extension, url);
            var saved = File.ReadAllBytes(Path.Combine(root, "Uploaded", "AcceptedPreFactorImg", "receipt." + extension));
            Assert.Equal(original.Length, saved.Length);
            Assert.Equal(original, saved);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private sealed class TestEnvironment(string root) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "CRM.Tests";
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = root;
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
    }
}
