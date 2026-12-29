using System.Security.Cryptography;
using KKChat_API.Extensions;
using KKChat_API.Hubs;
using KKChat_API.Models.Common;
using KKChat_API.Repositories;
using KKChat_API.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace KKChat_API.Controllers.V1;

public sealed record InitUploadRequest(string FileName, string MimeType, long TotalSizeBytes, int TotalChunks);

[Authorize]
[Route("api/v1")]
public sealed class MediaController(
    IMediaRepository mediaRepo,
    IStorageService storage,
    IImageProcessingService imageProcessor,
    ILinkPreviewService linkPreview,
    IOptions<StorageOptions> storageOptions,
    IHubContext<ChatHub> chatHub,
    TimeProvider timeProvider) : ApiControllerBase
{
    private readonly string _mediaRoot = Path.GetFullPath(storageOptions.Value.LocalRootPath);

    [HttpPost("media/upload")]
    [RequestSizeLimit(100 * 1024 * 1024)] // 100 MB direct upload; >100 MB uses chunked API up to 2 GB
    public async Task<IActionResult> Upload(
        IFormFile file,
        [FromQuery] bool isHd = false,
        [FromQuery] bool isEncrypted = false,
        CancellationToken ct = default)
    {
        if (file.Length == 0)
            return ToProblem(ApiError.BadRequest("EMPTY_FILE", "File is empty."));

        await using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var raw = ms.ToArray();

        var ext = Path.GetExtension(file.FileName);
        var sniffed = isEncrypted ? "application/octet-stream" : imageProcessor.SniffMimeType(raw.AsSpan(0, Math.Min(32, raw.Length)), ext);
        if (sniffed is null)
            return ToProblem(ApiError.BadRequest("DISALLOWED_FILE", "Executable files are not allowed."));

        var sha256 = Convert.ToHexStringLower(SHA256.HashData(raw));

        // Process unencrypted images via MIT SkiaSharp (EXIF strip + resize + thumbnail + BlurHash)
        if (!isEncrypted && sniffed is "image/jpeg" or "image/png" or "image/webp")
        {
            try
            {
                var processed = imageProcessor.ProcessImage(raw, isHd);
                await using var mainStream = new MemoryStream(processed.MainBytes);
                await using var thumbStream = new MemoryStream(processed.ThumbnailBytes);

                var mainKey = await storage.SaveAsync("images", ".jpg", mainStream, ct);
                var thumbKey = await storage.SaveAsync("thumbs", ".jpg", thumbStream, ct);

                return Ok(new
                {
                    storageKey = mainKey,
                    url = $"/api/v1/media/{mainKey}",
                    thumbnailUrl = $"/api/v1/media/{thumbKey}",
                    mimeType = processed.ContentType,
                    fileName = Path.GetFileName(file.FileName),
                    fileSizeBytes = processed.MainBytes.LongLength,
                    width = processed.Width,
                    height = processed.Height,
                    blurHash = processed.BlurHash,
                    contentHashSha256 = sha256,
                    isHd,
                    isEncrypted
                });
            }
            catch (InvalidDataException)
            {
                return ToProblem(ApiError.BadRequest("INVALID_IMAGE", "Could not decode image."));
            }
        }

        // Video, voice, audio, doc, or zero-knowledge encrypted blob
        var folder = sniffed.StartsWith("video/") ? "videos"
            : sniffed.StartsWith("audio/") ? "audio"
            : isEncrypted ? "encrypted" : "docs";

        await using var uploadStream = new MemoryStream(raw);
        var key = await storage.SaveAsync(folder, string.IsNullOrEmpty(ext) ? ".bin" : ext, uploadStream, ct);

        return Ok(new
        {
            storageKey = key,
            url = $"/api/v1/media/{key}",
            thumbnailUrl = (string?)null,
            mimeType = sniffed,
            fileName = Path.GetFileName(file.FileName),
            fileSizeBytes = raw.LongLength,
            width = (int?)null,
            height = (int?)null,
            blurHash = (string?)null,
            contentHashSha256 = sha256,
            isHd,
            isEncrypted
        });
    }

    [HttpPost("media/upload-init")]
    public async Task<IActionResult> InitChunkedUpload([FromBody] InitUploadRequest req, CancellationToken ct)
    {
        if (req.TotalSizeBytes <= 0 || req.TotalSizeBytes > 2L * 1024 * 1024 * 1024)
            return ToProblem(ApiError.BadRequest("INVALID_SIZE", "File must be between 1 byte and 2 GB."));
        if (req.TotalChunks < 1 || req.TotalChunks > 2048)
            return ToProblem(ApiError.BadRequest("INVALID_CHUNKS", "Invalid chunk count."));

        var tempFolder = Path.Combine(_mediaRoot, "_chunks", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);
        var expires = timeProvider.GetUtcNow().UtcDateTime.AddHours(6);

        var session = await mediaRepo.InitUploadSessionAsync(
            CurrentUserId, Path.GetFileName(req.FileName), req.MimeType, req.TotalSizeBytes, req.TotalChunks, tempFolder, expires, ct);
        return Ok(new { uploadId = session.Id, expiresAt = session.ExpiresAt });
    }

    [HttpPut("media/upload-chunk/{uploadId:guid}/{chunkIndex:int}")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadChunk(Guid uploadId, int chunkIndex, CancellationToken ct)
    {
        var session = await mediaRepo.GetUploadSessionAsync(uploadId, CurrentUserId, ct);
        if (session is null || session.Status != 1)
            return ToProblem(ApiError.NotFound("UPLOAD_NOT_FOUND", "Upload session not found or already closed."));
        if (chunkIndex < 0 || chunkIndex >= session.TotalChunks)
            return ToProblem(ApiError.BadRequest("INVALID_CHUNK", "Chunk index out of range."));

        var chunkPath = Path.Combine(session.TempFolder, $"{chunkIndex:D5}.part");
        await using var fs = System.IO.File.Create(chunkPath);
        await Request.Body.CopyToAsync(fs, ct);
        return Ok(new { uploadId, chunkIndex, received = true });
    }

    [HttpPost("media/upload-complete/{uploadId:guid}")]
    public async Task<IActionResult> CompleteChunkedUpload(Guid uploadId, CancellationToken ct)
    {
        var session = await mediaRepo.GetUploadSessionAsync(uploadId, CurrentUserId, ct);
        if (session is null || session.Status != 1)
            return ToProblem(ApiError.NotFound("UPLOAD_NOT_FOUND", "Upload session not found."));

        var ext = Path.GetExtension(session.FileName);
        var finalKey = $"files/{Guid.NewGuid():N}{(string.IsNullOrEmpty(ext) ? ".bin" : ext.ToLowerInvariant())}";
        var finalPath = Path.Combine(_mediaRoot, finalKey.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);

        await using (var dest = System.IO.File.Create(finalPath))
        {
            for (var i = 0; i < session.TotalChunks; i++)
            {
                var part = Path.Combine(session.TempFolder, $"{i:D5}.part");
                if (!System.IO.File.Exists(part))
                    return ToProblem(ApiError.BadRequest("MISSING_CHUNK", $"Chunk {i} is missing."));
                await using var src = System.IO.File.OpenRead(part);
                await src.CopyToAsync(dest, ct);
            }
        }

        if (Directory.Exists(session.TempFolder))
            Directory.Delete(session.TempFolder, recursive: true);

        await mediaRepo.CompleteUploadSessionAsync(uploadId, CurrentUserId, finalKey, ct);
        return Ok(new { storageKey = finalKey, url = $"/api/v1/media/{finalKey}", fileName = session.FileName });
    }

    /// <summary>
    /// Streams stored media with HTTP 206 Partial Content Range support (essential for smooth video/audio seeking!).
    /// </summary>
    [HttpGet("media/{**storageKey}")]
    [AllowAnonymous]
    public IActionResult StreamMedia(string storageKey)
    {
        var safePath = Path.GetFullPath(Path.Combine(_mediaRoot, storageKey.Replace('/', Path.DirectorySeparatorChar)));
        if (!safePath.StartsWith(_mediaRoot, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(safePath))
            return NotFound();

        var ext = Path.GetExtension(safePath).ToLowerInvariant();
        var contentType = ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            ".m4a" => "audio/mp4",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".ogg" => "audio/ogg",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
        };

        return PhysicalFile(safePath, contentType, enableRangeProcessing: true);
    }

    [HttpGet("conversations/{conversationId:guid}/media")]
    public async Task<IActionResult> GetSharedMedia(Guid conversationId, [FromQuery] string type = "image", CancellationToken ct = default)
    {
        var allowed = type is "image" or "video" or "audio" or "doc" ? type : "image";
        return Ok(await mediaRepo.GetSharedMediaAsync(CurrentUserId, conversationId, allowed, ct));
    }

    [HttpPost("messages/{messageId:long}/view-once-open")]
    public async Task<IActionResult> OpenViewOnce(long messageId, CancellationToken ct)
    {
        var res = await mediaRepo.OpenViewOnceAsync(CurrentUserId, messageId, ct);
        if (!res.Allowed || res.ConversationId is null)
            return ToProblem(ApiError.Forbidden("VIEW_ONCE_UNAVAILABLE", "This view-once media has already been opened or is unavailable."));

        if (!string.IsNullOrEmpty(res.StorageKey))
            await storage.DeleteAsync(res.StorageKey, ct);

        await chatHub.Clients.Group($"conv:{res.ConversationId}").SendAsync("ViewOnceOpened", new
        {
            conversationId = res.ConversationId,
            messageId,
            openedBy = CurrentUserId
        }, ct);

        return Ok(new { opened = true, messageId });
    }

    [HttpGet("link-preview")]
    public async Task<IActionResult> GetLinkPreview([FromQuery] string url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(url))
            return ToProblem(ApiError.BadRequest("MISSING_URL", "URL is required."));

        var preview = await linkPreview.FetchAsync(url.Trim(), ct);
        return preview is not null ? Ok(preview) : NoContent();
    }

    [HttpGet("stickers/packs")]
    public async Task<IActionResult> GetStickerPacks(CancellationToken ct)
    {
        var rows = await mediaRepo.GetStickerPacksAsync(ct);
        var packs = rows
            .GroupBy(r => new { r.PackId, r.Name, r.Author, r.CoverUrl })
            .Select(g => new
            {
                id = g.Key.PackId,
                name = g.Key.Name,
                author = g.Key.Author,
                coverUrl = g.Key.CoverUrl,
                stickers = g.Where(x => x.StickerId.HasValue).Select(x => new
                {
                    id = x.StickerId,
                    url = x.Url,
                    emojiTag = x.EmojiTag,
                    isAnimated = x.IsAnimated ?? false
                })
            });
        return Ok(packs);
    }
}
