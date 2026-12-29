using System.Net;
using KKChat_API.Services;
using SkiaSharp;

namespace KKChat_API.Tests;

public sealed class Phase3MediaTests
{
    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.0.0.5", false)]
    [InlineData("172.16.1.10", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)] // AWS/Azure metadata endpoint blocked!
    [InlineData("::1", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("1.1.1.1", true)]
    public void LinkPreview_SSRF_Guard_Blocks_Private_And_Metadata_IPs(string ipText, bool expectedAllowed)
    {
        var ip = IPAddress.Parse(ipText);
        Assert.Equal(expectedAllowed, LinkPreviewService.IsPublicIpAddress(ip));
    }

    [Fact]
    public void ImageProcessing_SniffMime_Detects_Jpeg_Png_And_Blocks_Exe()
    {
        var svc = new ImageProcessingService();

        Assert.Equal("image/jpeg", svc.SniffMimeType([0xFF, 0xD8, 0xFF, 0xE0], ".jpg"));
        Assert.Equal("image/png", svc.SniffMimeType([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], ".png"));
        Assert.Equal("application/pdf", svc.SniffMimeType([0x25, 0x50, 0x44, 0x46], ".pdf"));
        Assert.Null(svc.SniffMimeType([0x4D, 0x5A, 0x90, 0x00], ".jpg")); // Disguised Windows EXE blocked!
    }

    [Fact]
    public void ImageProcessing_SkiaSharp_Resizes_And_Computes_BlurHash()
    {
        using var bmp = new SKBitmap(2000, 1000);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(new SKColor(110, 72, 229)); // KKChat Velvet Amethyst!
        }
        using var img = SKImage.FromBitmap(bmp);
        using var encoded = img.Encode(SKEncodedImageFormat.Png, 90);

        var svc = new ImageProcessingService();
        var processed = svc.ProcessImage(encoded.ToArray(), isHd: false);

        Assert.Equal(1280, processed.Width);
        Assert.Equal(640, processed.Height);
        Assert.Equal("image/jpeg", processed.ContentType);
        Assert.False(string.IsNullOrWhiteSpace(processed.BlurHash));
        Assert.True(processed.ThumbnailBytes.Length > 0);
    }
}
