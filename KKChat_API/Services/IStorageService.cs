using KKChat_API.Extensions;
using Microsoft.Extensions.Options;

namespace KKChat_API.Services;

public interface IStorageService
{
    Task<string> SaveAsync(string folder, string extension, Stream content, CancellationToken ct = default);
    Task DeleteAsync(string storageKey, CancellationToken ct = default);
    string GetPublicUrl(string storageKey);
}

/// <summary>
/// Local disk storage implementation for development. Swap cleanly with CloudflareR2StorageService in prod.
/// </summary>
public sealed class LocalStorageService(IOptions<StorageOptions> options) : IStorageService
{
    private readonly string _root = Path.GetFullPath(options.Value.LocalRootPath);

    public async Task<string> SaveAsync(string folder, string extension, Stream content, CancellationToken ct = default)
    {
        var safeExt = extension.StartsWith('.') ? extension : $".{extension}";
        var key = $"{folder}/{Guid.NewGuid():N}{safeExt.ToLowerInvariant()}";
        var fullPath = Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar));

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using var fs = File.Create(fullPath);
        await content.CopyToAsync(fs, ct);
        return key;
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        var fullPath = Path.Combine(_root, storageKey.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(fullPath)) File.Delete(fullPath);
        return Task.CompletedTask;
    }

    public string GetPublicUrl(string storageKey) => $"/ChatMedia/{storageKey.TrimStart('/')}";
}
