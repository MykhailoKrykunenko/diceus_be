using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>Simulated policy (spec 5.5 / 9.10). Seeded, read-only for the claims module.</summary>
public class Policy : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private Policy() { }

    public Guid OrganisationId { get; private set; }
    public string PolicyNumber { get; private set; } = null!;
    public string ClientName { get; private set; } = null!;
    public DateOnly EffectiveDate { get; private set; }
    public DateOnly ExpirationDate { get; private set; }
    public PolicyStatus Status { get; private set; }

    /// <summary>Stored as a JSON array (EF primitive collection), e.g. ["Vehicle","Cargo"].</summary>
    public List<string> CoverageTypes { get; private set; } = [];

    public bool IsDeleted { get; private set; }

    /// <summary>BR-C-02: is the loss date inside the policy period (inclusive, by calendar date in UTC)?</summary>
    public bool Covers(DateTimeOffset lossDate)
    {
        var day = DateOnly.FromDateTime(lossDate.UtcDateTime);
        return day >= EffectiveDate && day <= ExpirationDate;
    }
}
