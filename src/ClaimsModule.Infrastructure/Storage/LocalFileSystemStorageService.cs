using ClaimsModule.Application.Common.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace ClaimsModule.Infrastructure.Storage;

/// <summary>
/// Local fallback when Azure Blob is not configured (BR-D-03): files go under
/// {RootPath}/{ContainerName}/{organisationId}/{claimId}/. Download links work like SAS links: the path is
/// sealed in a time-limited, tamper-proof token (ASP.NET Data Protection) that the API's
/// /api/files/{token} endpoint accepts without a Bearer token until it expires.
/// </summary>
public sealed class LocalFileSystemStorageService(IOptions<StorageOptions> options, IDataProtectionProvider dataProtection)
    : IStorageService
{
    public const string ProtectorPurpose = "ClaimsModule.LocalDocumentLinks";

    private readonly string _root = Path.GetFullPath(Path.Combine(options.Value.LocalFileSystem.RootPath, options.Value.ContainerName));
    private readonly ITimeLimitedDataProtector _protector = dataProtection.CreateProtector(ProtectorPurpose).ToTimeLimitedDataProtector();

    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        var fullPath = Resolve(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await using var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, cancellationToken);
    }

    public Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default) => Task.FromResult(File.Exists(Resolve(path)));

    public Task DeleteAsync(string path, CancellationToken cancellationToken = default)
    {
        File.Delete(Resolve(path));
        return Task.CompletedTask;
    }

    public Task<Uri> GetReadUrlAsync(string path, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        var token = _protector.Protect(path, lifetime);
        var baseUrl = options.Value.LocalFileSystem.PublicBaseUrl.TrimEnd('/');
        return Task.FromResult(new Uri($"{baseUrl}/api/files/{Uri.EscapeDataString(token)}"));
    }

    /// <summary>Used by the download endpoint: validates the token and returns the file's full path, or null.</summary>
    public string? ResolveToken(string token)
    {
        try
        {
            var path = _protector.Unprotect(token);
            var fullPath = Resolve(path);
            return File.Exists(fullPath) ? fullPath : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null; // tampered or expired
        }
    }

    /// <summary>Maps a storage path into the root and refuses anything that would escape it.</summary>
    private string Resolve(string path)
    {
        var fullPath = Path.GetFullPath(Path.Combine(_root, path));
        if (!fullPath.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Storage path escapes the storage root.");
        }

        return fullPath;
    }
}
