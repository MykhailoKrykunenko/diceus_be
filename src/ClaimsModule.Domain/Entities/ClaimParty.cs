using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>Person or company involved in the claim (spec 9.3).</summary>
/// <remarks>
/// IsActive = false is the business "removed from claim" (PARTY_REMOVED, still visible as inactive).
/// IsDeleted is the technical soft delete that hides the row entirely.
/// </remarks>
public class ClaimParty : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private ClaimParty() { }

    public Guid OrganisationId { get; private set; }
    public Guid ClaimId { get; private set; }
    public PartyRole PartyRole { get; private set; }
    public PartyType PartyType { get; private set; }
    public string? FirstName { get; private set; }
    public string? LastName { get; private set; }
    public string? CompanyName { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? Notes { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsDeleted { get; private set; }
}
