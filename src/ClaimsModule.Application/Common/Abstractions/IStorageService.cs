namespace ClaimsModule.Application.Common.Abstractions;

/// <summary>
/// Document storage (spec 7.4 BR-D-01..03, section 13). Implementations: Azure Blob Storage and the local
/// file system, chosen by Storage:Provider. Paths are relative to the claim-documents container:
/// {organisationId}/{claimId}/{sanitisedFilename}.
/// </summary>
public interface IStorageService
{
    Task SaveAsync(string path, Stream content, string contentType, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(string path, CancellationToken cancellationToken = default);

    Task DeleteAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>
    /// Short-lived, read-only link the browser opens directly (SAS for Azure, a signed local URL otherwise).
    /// The document bytes never pass through the API (BR-D-02).
    /// </summary>
    Task<Uri> GetReadUrlAsync(string path, TimeSpan lifetime, CancellationToken cancellationToken = default);
}

/// <summary>Finds claims the SLA job should flag (spec 12.2). Crosses tenants on purpose: the job runs for all.</summary>
public interface ISlaMonitoringStore
{
    Task<IReadOnlyList<SlaBreachCandidate>> FindStaleClaimsAsync(
        DateTimeOffset notUpdatedSince, DateTimeOffset suppressIfAlertedSince, CancellationToken cancellationToken = default);
}

public sealed record SlaBreachCandidate(Guid OrganisationId, Guid ClaimId, string ClaimNumber, string Status, DateTimeOffset LastUpdatedAt);

