using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>Document metadata (spec 9.7). Bytes live in blob storage under BlobPath.</summary>
public class ClaimDocument : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private ClaimDocument() { }

    public Guid OrganisationId { get; private set; }
    public Guid ClaimId { get; private set; }
    public DocumentType DocumentType { get; private set; }

    /// <summary>Sanitised file name as stored.</summary>
    public string DocumentName { get; private set; } = null!;

    /// <summary>{organisationId}/{claimId}/{sanitisedFilename} inside the claim-documents container.</summary>
    public string BlobPath { get; private set; } = null!;

    public string ContentType { get; private set; } = null!;
    public long FileSizeBytes { get; private set; }
    public DateTimeOffset UploadedAt { get; private set; }
    public Guid? UploadedByUserId { get; private set; }
    public string? Notes { get; private set; }
    public bool IsDeleted { get; private set; }
}
