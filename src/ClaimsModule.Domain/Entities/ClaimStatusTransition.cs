using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// One allowed edge of the claim state machine (spec 4.2), stored as data per organisation.
/// The table answers "is this edge allowed and who may take it"; the guard conditions
/// (closure checks, approved reserve, claimant present) stay in domain code, named by GuardCode.
/// </summary>
public class ClaimStatusTransition : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private ClaimStatusTransition() { }

    public Guid OrganisationId { get; private set; }
    public ClaimStatus FromStatus { get; private set; }
    public ClaimStatus ToStatus { get; private set; }

    /// <summary>Lowest role allowed to take the transition (roles are hierarchical). Null = any role.</summary>
    public UserRole? RequiredRole { get; private set; }

    /// <summary>A free-text reason / reason code must accompany the transition.</summary>
    public bool RequiresReason { get; private set; }

    /// <summary>Name of the domain guard evaluated before the transition, e.g. "CLOSURE_CONDITIONS".</summary>
    public string? GuardCode { get; private set; }

    public string? Description { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsDeleted { get; private set; }
}
