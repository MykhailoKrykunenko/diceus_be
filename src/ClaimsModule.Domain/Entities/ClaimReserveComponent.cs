using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// One reserve line per component type per claim (spec 9.5). It is its own aggregate root
/// (own RowVer), so concurrent reserve changes on the same component serialise on it.
/// </summary>
public class ClaimReserveComponent : AggregateRoot, ITenantOwned, ISoftDeletable
{
    private readonly List<ReserveHistory> _history = [];

    private ClaimReserveComponent() { }

    public Guid OrganisationId { get; private set; }
    public Guid ClaimId { get; private set; }
    public ReserveComponentType Component { get; private set; }

    /// <summary>
    /// Projection of the ledger: sum of AutoApproved + Approved transactions in ReserveHistory.
    /// Stored as a column and changed only together with the history row, guarded by RowVer.
    /// ReserveHistory remains the source of truth.
    /// </summary>
    public decimal CurrentAmount { get; private set; }

    /// <summary>Last allocated ChangeSequence; the next transaction takes LastChangeSequence + 1.</summary>
    public int LastChangeSequence { get; private set; }

    public ReserveComponentStatus Status { get; private set; }
    public string? Notes { get; private set; }
    public bool IsDeleted { get; private set; }

    public IReadOnlyCollection<ReserveHistory> History => _history.AsReadOnly();
}
