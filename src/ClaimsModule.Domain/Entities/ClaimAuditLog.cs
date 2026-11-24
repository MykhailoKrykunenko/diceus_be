using ClaimsModule.Domain.Common;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// Immutable event journal (spec 9.8 / 14). Append-only: no UpdatedAt, no soft delete.
/// Enforced three times: written only through IAuditLogService, rejected by the save interceptor
/// on update or delete, and blocked by an INSTEAD OF UPDATE, DELETE trigger in SQL Server.
/// </summary>
public class ClaimAuditLog : Entity, ITenantOwned, IAppendOnly
{
    private ClaimAuditLog() { }

    public ClaimAuditLog(
        Guid organisationId,
        Guid claimId,
        string eventType,
        string description,
        DateTimeOffset createdAt,
        Guid? createdByUserId,
        Guid? correlationId,
        string? oldValue = null,
        string? newValue = null,
        Guid? relatedEntityId = null,
        string? relatedEntityType = null)
    {
        OrganisationId = organisationId;
        ClaimId = claimId;
        EventType = eventType;
        Description = description;
        CreatedAt = createdAt;
        CreatedByUserId = createdByUserId;
        CorrelationId = correlationId;
        OldValue = oldValue;
        NewValue = newValue;
        RelatedEntityId = relatedEntityId;
        RelatedEntityType = relatedEntityType;
    }

    public Guid OrganisationId { get; private set; }
    public Guid ClaimId { get; private set; }
    public string EventType { get; private set; } = null!;
    public string Description { get; private set; } = null!;

    /// <summary>JSON snapshots before and after.</summary>
    public string? OldValue { get; private set; }
    public string? NewValue { get; private set; }

    public Guid? RelatedEntityId { get; private set; }
    public string? RelatedEntityType { get; private set; }
    public Guid? CorrelationId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Null means a system actor (Hangfire job).</summary>
    public Guid? CreatedByUserId { get; private set; }
}
