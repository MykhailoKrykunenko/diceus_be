using ClaimsModule.Infrastructure.Storage;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace ClaimsModule.API.Controllers;

/// <summary>
/// Download links of the local storage provider only (BR-D-03). The token itself is the permission: it is
/// tamper-proof and expires after an hour, like a SAS link, so the browser can open it in a new tab without
/// a Bearer token. With Azure Blob the links point at Azure and this endpoint is not used.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/files")]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class FilesController(IServiceProvider services) : ControllerBase
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    [HttpGet("{token}")]
    public IActionResult Download(string token)
    {
        var storage = services.GetService<LocalFileSystemStorageService>();
        var fullPath = storage?.ResolveToken(token);
        if (fullPath is null)
        {
            return NotFound();
        }

        var contentType = ContentTypes.TryGetContentType(fullPath, out var type) ? type : "application/octet-stream";
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(fullPath, contentType, Path.GetFileName(fullPath), enableRangeProcessing: true);
    }
}
