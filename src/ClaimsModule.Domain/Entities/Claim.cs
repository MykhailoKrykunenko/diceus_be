using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>Central aggregate root: one row per claim (spec 9.1).</summary>
public class Claim : AggregateRoot, ITenantOwned, ISoftDeletable
{
    private readonly List<ClaimParty> _parties = [];
    private readonly List<ClaimRiskObject> _riskObjects = [];
    private readonly List<ClaimReserveComponent> _reserveComponents = [];
    private readonly List<ClaimDocument> _documents = [];
    private readonly List<ClaimValidationIssue> _validationIssues = [];

    private Claim() { }

    public Claim(Guid organisationId, string claimNumber, DateTimeOffset reportedDate, Policy? policy, LossEvent lossEvent)
    {
        OrganisationId = organisationId;
        ClaimNumber = claimNumber;
        ReportedDate = reportedDate;
        Status = ClaimStatus.Draft;
        LossEvent = lossEvent;
        if (policy is not null)
        {
            PolicyId = policy.Id;
            PolicyNumber = policy.PolicyNumber;
            ClientName = policy.ClientName;
        }
    }

    public Guid OrganisationId { get; private set; }

    /// <summary>CLM-{YYYY}-{0000000}. Unique per organisation, never reused (soft-deleted rows keep it).</summary>
    public string ClaimNumber { get; private set; } = null!;

    public Guid? PolicyId { get; private set; }
    public Policy? Policy { get; private set; }

    /// <summary>Denormalised from Policy for list display and search.</summary>
    public string? PolicyNumber { get; private set; }
    public string? ClientName { get; private set; }

    /// <summary>Line of business the claim falls under (one of the policy coverage types, e.g. Vehicle).</summary>
    public string? ClaimType { get; private set; }

    public ClaimStatus Status { get; private set; }
    public ClaimSeverity? Severity { get; private set; }
    public DateTimeOffset ReportedDate { get; private set; }

    public Guid? AssignedHandlerId { get; private set; }
    public User? AssignedHandler { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }
    public string? ClosureReason { get; private set; }

    /// <summary>BR-R-05: manager override allowing approved reserves above the per-claim cap.</summary>
    public bool ReserveLimitOverride { get; private set; }
    public Guid? ReserveLimitOverrideByUserId { get; private set; }
    public DateTimeOffset? ReserveLimitOverrideAt { get; private set; }

    public string? Notes { get; private set; }
    public bool IsDeleted { get; private set; }

    public LossEvent LossEvent { get; private set; } = null!;
    public IReadOnlyCollection<ClaimParty> Parties => _parties.AsReadOnly();
    public IReadOnlyCollection<ClaimRiskObject> RiskObjects => _riskObjects.AsReadOnly();
    public IReadOnlyCollection<ClaimReserveComponent> ReserveComponents => _reserveComponents.AsReadOnly();
    public IReadOnlyCollection<ClaimDocument> Documents => _documents.AsReadOnly();
    public IReadOnlyCollection<ClaimValidationIssue> ValidationIssues => _validationIssues.AsReadOnly();
}
