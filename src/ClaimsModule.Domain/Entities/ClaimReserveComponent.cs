using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Domain.Events;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// One reserve line per component type per claim (spec 9.5). Carries its own RowVer, so two
/// concurrent changes to the same component cannot both win. Business checks that need the
/// whole claim (policy linked, claim cap, override) live on <see cref="Claim"/>, which calls in here.
/// </summary>
public class ClaimReserveComponent : AggregateRoot, ITenantOwned, ISoftDeletable
{
    private readonly List<ReserveHistory> _history = [];

    private ClaimReserveComponent() { }

    internal ClaimReserveComponent(Claim claim, ReserveComponentType component)
    {
        OrganisationId = claim.OrganisationId;
        ClaimId = claim.Id;
        Component = component;
        Status = ReserveComponentStatus.Active;
    }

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

    public bool AllowsNegativeBalance => Component == ReserveComponentType.SubrogationRecoverable;

    public decimal PendingAmount => _history.Where(h => h.IsPending).Sum(h => h.Amount);

    public ReserveHistory GetTransaction(Guid transactionId) =>
        _history.SingleOrDefault(h => h.Id == transactionId)
        ?? throw new DomainException("TransactionId", "Reserve transaction was not found on this claim.");

    internal ReserveHistory Submit(
        ReserveTransactionType type, decimal amount, string reason, Guid? submittedBy, UserRole? requiredRole, DateTimeOffset now)
    {
        LastChangeSequence++;
        var transaction = new ReserveHistory(this, LastChangeSequence, type, amount, reason, submittedBy, requiredRole, now);
        _history.Add(transaction);
        Raise(new ReserveTransactionSubmitted(this, transaction, now));

        if (requiredRole is null)
        {
            ApplyEffective(transaction, ReserveApprovalStatus.AutoApproved, approvedBy: null, now);
        }

        return transaction;
    }

    internal void Approve(ReserveHistory transaction, Guid approvedBy, DateTimeOffset now) =>
        ApplyEffective(transaction, ReserveApprovalStatus.Approved, approvedBy, now);

    internal void Reject(ReserveHistory transaction, Guid rejectedBy, string reason, DateTimeOffset now)
    {
        transaction.MarkRejected(rejectedBy, reason, now);
        Touch(now);
        Raise(new ReserveTransactionRejected(this, transaction, now));
    }

    internal void Retract(ReserveHistory transaction, DateTimeOffset now)
    {
        transaction.MarkCancelled(now);
        Touch(now);
        Raise(new ReserveTransactionRetracted(this, transaction, now));
    }

    internal void RequeuePosting(ReserveHistory transaction, DateTimeOffset now)
    {
        transaction.RequeuePosting();
        Touch(now);
        Raise(new ReservePostingRequeued(this, transaction, now));
    }

    /// <summary>Balance after applying <paramref name="delta"/>, or a rule violation if it would go negative.</summary>
    internal void EnsureBalanceAllows(decimal delta)
    {
        if (!AllowsNegativeBalance && CurrentAmount + delta < 0)
        {
            throw new DomainException("ReserveAmount",
                $"{Component} reserve cannot go below zero (current balance {CurrentAmount:0.00}, change {delta:0.00}).", "BR-R-01");
        }
    }

    private void ApplyEffective(ReserveHistory transaction, ReserveApprovalStatus status, Guid? approvedBy, DateTimeOffset now)
    {
        EnsureBalanceAllows(transaction.Amount);
        transaction.MarkEffective(status, CurrentAmount, approvedBy, now);
        CurrentAmount += transaction.Amount;
        Touch(now);
        Raise(new ReserveTransactionApproved(this, transaction, now));
    }
}
