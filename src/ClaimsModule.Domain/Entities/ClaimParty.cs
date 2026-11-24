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

    internal ClaimParty(Claim claim, PartyDetails details)
    {
        if (details.PartyType == PartyType.Person && string.IsNullOrWhiteSpace(details.FirstName) && string.IsNullOrWhiteSpace(details.LastName))
        {
            throw new DomainException("LastName", "A person party needs a first or last name.");
        }

        if (details.PartyType == PartyType.Company && string.IsNullOrWhiteSpace(details.CompanyName))
        {
            throw new DomainException("CompanyName", "A company party needs a company name.");
        }

        OrganisationId = claim.OrganisationId;
        ClaimId = claim.Id;
        PartyRole = details.PartyRole;
        PartyType = details.PartyType;
        FirstName = details.FirstName?.Trim();
        LastName = details.LastName?.Trim();
        CompanyName = details.CompanyName?.Trim();
        Email = details.Email?.Trim();
        Phone = details.Phone?.Trim();
        Notes = details.Notes;
        IsActive = true;
    }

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

    public string DisplayName => PartyType == PartyType.Company
        ? CompanyName!
        : string.Join(' ', new[] { FirstName, LastName }.Where(n => !string.IsNullOrWhiteSpace(n)));

    internal void Deactivate() => IsActive = false;
}

public sealed record PartyDetails(
    PartyRole PartyRole,
    PartyType PartyType,
    string? FirstName,
    string? LastName,
    string? CompanyName,
    string? Email,
    string? Phone,
    string? Notes);
