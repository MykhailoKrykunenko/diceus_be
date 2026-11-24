using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>Damaged asset (spec 9.4). Flat: asset type + description, no deep hierarchy.</summary>
public class ClaimRiskObject : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private ClaimRiskObject() { }

    internal ClaimRiskObject(Claim claim, AssetType assetType, string assetDescription, string? damageDescription,
        string? assetReference, bool isPrimary)
    {
        OrganisationId = claim.OrganisationId;
        ClaimId = claim.Id;
        AssetType = assetType;
        AssetDescription = assetDescription.Trim();
        DamageDescription = damageDescription;
        AssetReference = assetReference?.Trim();
        IsPrimary = isPrimary;
    }

    public Guid OrganisationId { get; private set; }
    public Guid ClaimId { get; private set; }
    public AssetType AssetType { get; private set; }
    public string AssetDescription { get; private set; } = null!;
    public string? DamageDescription { get; private set; }
    public string? AssetReference { get; private set; }
    public bool IsPrimary { get; private set; }
    public bool IsDeleted { get; private set; }

    internal void ClearPrimary() => IsPrimary = false;
}
