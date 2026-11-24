namespace ClaimsModule.Infrastructure.Storage;

public enum StorageProvider { LocalFileSystem, AzureBlob }

/// <summary>Storage section of appsettings (BR-D-03): the provider is chosen by configuration.</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    public StorageProvider Provider { get; init; } = StorageProvider.LocalFileSystem;

    /// <summary>Blob container, or the top folder for the local provider.</summary>
    public string ContainerName { get; init; } = "claim-documents";

    public AzureBlobOptions AzureBlob { get; init; } = new();
    public LocalFileSystemOptions LocalFileSystem { get; init; } = new();
}

public sealed class AzureBlobOptions
{
    /// <summary>Account key connection string (also Azurite). SAS links are signed with the account key.</summary>
    public string? ConnectionString { get; init; }

    /// <summary>Alternative to a connection string: https://{account}.blob.core.windows.net with managed identity.
    /// SAS links are then signed with a user delegation key.</summary>
    public string? AccountUrl { get; init; }
}

public sealed class LocalFileSystemOptions
{
    /// <summary>Root folder; files go to {RootPath}/{ContainerName}/{organisationId}/{claimId}/.</summary>
    public string RootPath { get; init; } = "uploads";

    /// <summary>Public base address of the API, used to build absolute download links.</summary>
    public string PublicBaseUrl { get; init; } = "http://localhost:5050";
}
