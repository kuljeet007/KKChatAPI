using Blurhash;
using SkiaSharp;

namespace KKChat_API.Services;

public sealed record ProcessedImageResult(
    byte[] MainBytes,
    byte[] ThumbnailBytes,
    int Width,
    int Height,
    string BlurHash,
    string ContentType);

public interface IImageProcessingService
{
    ProcessedImageResult ProcessImage(ReadOnlySpan<byte> rawBytes, bool isHd);
    string? SniffMimeType(ReadOnlySpan<byte> header, string fallbackExtension);
}

/// <summary>
/// 100% Free MIT SkiaSharp 4 + Blurhash.Core image processor.
/// Automatically strips EXIF/GPS metadata by re-encoding clean decoded pixels.
/// </summary>
public sealed class ImageProcessingService : IImageProcessingService
{
    public ProcessedImageResult ProcessImage(ReadOnlySpan<byte> rawBytes, bool isHd)
    {
        using var original = SKBitmap.Decode(rawBytes)
            ?? throw new InvalidDataException("Invalid or unsupported image payload.");

        var maxDim = isHd ? 2560 : 1280;
        var quality = isHd ? 86 : 75;

        using var resized = ResizeKeepingAspect(original, maxDim);
        using var mainImage = SKImage.FromBitmap(resized);
        using var mainData = mainImage.Encode(SKEncodedImageFormat.Jpeg, quality);

        using var thumb = ResizeKeepingAspect(original, 320);
        using var thumbImage = SKImage.FromBitmap(thumb);
        using var thumbData = thumbImage.Encode(SKEncodedImageFormat.Jpeg, 68);

        var blurHash = ComputeBlurHash(thumb);

        return new ProcessedImageResult(
            mainData.ToArray(),
            thumbData.ToArray(),
            resized.Width,
            resized.Height,
            blurHash,
            "image/jpeg");
    }

    public string? SniffMimeType(ReadOnlySpan<byte> header, string fallbackExtension)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return "image/jpeg";
        if (header.Length >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47)
            return "image/png";
        if (header.Length >= 12 && header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
            header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50)
            return "image/webp";
        if (header.Length >= 4 && header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38)
            return "image/gif";
        if (header.Length >= 4 && header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46)
            return "application/pdf";
        if (header.Length >= 8 && header[4] == 0x66 && header[5] == 0x74 && header[6] == 0x79 && header[7] == 0x70)
            return fallbackExtension.Equals(".m4a", StringComparison.OrdinalIgnoreCase) ? "audio/mp4" : "video/mp4";
        if (header.Length >= 3 && header[0] == 0x49 && header[1] == 0x44 && header[2] == 0x33)
            return "audio/mpeg";
        if (header.Length >= 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04)
            return "application/zip";

        // Reject dangerous executables even if renamed
        if (header.Length >= 2 && header[0] == 0x4D && header[1] == 0x5A)
            return null;

        return fallbackExtension.ToLowerInvariant() switch
        {
            ".txt" => "text/plain",
            ".csv" => "text/csv",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".ogg" => "audio/ogg",
            ".m4a" => "audio/mp4",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            ".pdf" => "application/pdf",
            ".doc" => "application/msword",
            ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            ".xls" => "application/vnd.ms-excel",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".zip" => "application/zip",
            _ => "application/octet-stream"
        };
    }

    private static SKBitmap ResizeKeepingAspect(SKBitmap source, int maxDimension)
    {
        if (source.Width <= maxDimension && source.Height <= maxDimension)
            return source.Copy();

        var ratio = Math.Min((float)maxDimension / source.Width, (float)maxDimension / source.Height);
        var w = Math.Max(1, (int)Math.Round(source.Width * ratio));
        var h = Math.Max(1, (int)Math.Round(source.Height * ratio));

        var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        return source.Resize(info, SKSamplingOptions.Default) ?? source.Copy();
    }

    private static string ComputeBlurHash(SKBitmap thumb)
    {
        const int sampleSize = 32;
        using var tiny = ResizeKeepingAspect(thumb, sampleSize);
        var pixels = new Pixel[tiny.Width, tiny.Height];
        for (var y = 0; y < tiny.Height; y++)
        {
            for (var x = 0; x < tiny.Width; x++)
            {
                var c = tiny.GetPixel(x, y);
                pixels[x, y] = new Pixel(c.Red / 255.0, c.Green / 255.0, c.Blue / 255.0);
            }
        }
        return Core.Encode(pixels, 4, 3);
    }
}
