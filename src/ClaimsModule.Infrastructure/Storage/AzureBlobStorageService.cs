using Azure.Identity;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using ClaimsModule.Application.Common.Abstractions;
using Microsoft.Extensions.Options;

namespace ClaimsModule.Infrastructure.Storage;

/// <summary>
/// Azure Blob Storage provider (spec 13). The container is private; the browser reads a document through a
/// read-only SAS link that expires after the requested lifetime. With a connection string the link is signed
/// with the account key; with AccountUrl and managed identity it is signed with a user delegation key.
/// </summary>
public sealed class AzureBlobStorageService : IStorageService
{
    private readonly BlobContainerClient _container;
    private readonly BlobServiceClient _service;
    private readonly TimeProvider _clock;
    private bool _containerReady;

    public AzureBlobStorageService(IOptions<StorageOptions> options, TimeProvider clock)
    {
        var settings = options.Value;
        _service = !string.IsNullOrWhiteSpace(settings.AzureBlob.ConnectionString)
            ? new BlobServiceClient(settings.AzureBlob.ConnectionString)
            : new BlobServiceClient(
                new Uri(settings.AzureBlob.AccountUrl ?? throw new InvalidOperationException(
                    "Storage:AzureBlob needs either ConnectionString or AccountUrl.")),
                new DefaultAzureCredential());
        _container = _service.GetBlobContainerClient(settings.ContainerName);
        _clock = clock;
    }

    public async Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        await EnsureContainerAsync(cancellationToken);
        await _container.GetBlobClient(path).UploadAsync(content, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType }
        }, cancellationToken);
    }

    public async Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default) =>
        (await _container.GetBlobClient(path).ExistsAsync(cancellationToken)).Value;

    public Task DeleteAsync(string path, CancellationToken cancellationToken = default) =>
        _container.GetBlobClient(path).DeleteIfExistsAsync(cancellationToken: cancellationToken);

    public async Task<Uri> GetReadUrlAsync(string path, TimeSpan lifetime, CancellationToken cancellationToken = default)
    {
        var blob = _container.GetBlobClient(path);
        var now = _clock.GetUtcNow();
        var sas = new BlobSasBuilder(BlobSasPermissions.Read, now + lifetime)
        {
            BlobContainerName = _container.Name,
            BlobName = path,
            Resource = "b",
            StartsOn = now.AddMinutes(-5) // tolerate clock skew between API and storage
        };

        if (blob.CanGenerateSasUri)
        {
            return blob.GenerateSasUri(sas);
        }

        var key = await _service.GetUserDelegationKeyAsync(now.AddMinutes(-5), now + lifetime, cancellationToken);
        return new BlobUriBuilder(blob.Uri)
        {
            Sas = sas.ToSasQueryParameters(key.Value, _service.AccountName)
        }.ToUri();
    }

    private async Task EnsureContainerAsync(CancellationToken cancellationToken)
    {
        if (_containerReady)
        {
            return;
        }

        await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: cancellationToken);
        _containerReady = true;
    }
}
