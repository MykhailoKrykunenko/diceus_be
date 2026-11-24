using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// Reserve ledger row (spec 6.6 / 9.6). The money facts are insert-only: Amount, ChangeSequence,
/// TransactionType and ChangeReason never change. Only the workflow columns move forward
/// (ApprovalStatus, approver or rejector, balances once effective, PostingStatus, PostingJobId).
/// </summary>
public class ReserveHistory : Entity, ITenantOwned
{
    private ReserveHistory() { }

    internal ReserveHistory(
        ClaimReserveComponent component,
        int changeSequence,
        ReserveTransactionType transactionType,
        decimal amount,
        string changeReason,
        Guid? submittedByUserId,
        UserRole? requiredApprovalRole,
        DateTimeOffset now)
    {
        OrganisationId = component.OrganisationId;
        ClaimId = component.ClaimId;
        ReserveComponent = component;
        ChangeSequence = changeSequence;
        TransactionType = transactionType;
        Amount = amount;
        ChangeReason = changeReason;
        SubmittedByUserId = submittedByUserId;
        RequiredApprovalRole = requiredApprovalRole;
        CreatedAt = now;
        ApprovalStatus = ReserveApprovalStatus.PendingApproval;
        PostingStatus = GlPostingStatus.NotQueued;
    }

    public Guid OrganisationId { get; private set; }
    public Guid ReserveComponentId { get; private set; }
    public Guid ClaimId { get; private set; }

    public ReserveTransactionType TransactionType { get; private set; }

    /// <summary>Signed delta applied to the component balance (+ increase, - decrease).</summary>
    public decimal Amount { get; private set; }

    /// <summary>Balance before and after. Filled when the transaction becomes effective (auto-approval or approval).</summary>
    public decimal? PreviousBalance { get; private set; }
    public decimal? NewBalance { get; private set; }

    public ReserveApprovalStatus ApprovalStatus { get; private set; }

    /// <summary>Lowest role able to approve, derived from |Amount| at submission (spec 6.3). Null when auto-approved.</summary>
    public UserRole? RequiredApprovalRole { get; private set; }

    public Guid? ApprovedByUserId { get; private set; }
    public DateTimeOffset? ApprovedAt { get; private set; }
    public Guid? RejectedByUserId { get; private set; }
    public DateTimeOffset? RejectedAt { get; private set; }
    public string? RejectionReason { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }

    public string ChangeReason { get; private set; } = null!;

    public GlPostingStatus PostingStatus { get; private set; }
    public string? PostingJobId { get; private set; }
    public DateTimeOffset? PostedAt { get; private set; }

    /// <summary>Monotonic per component, starting at 1.</summary>
    public int ChangeSequence { get; private set; }

    /// <summary>Reserve:{ReserveComponentId}:Change:{ChangeSequence}. Persisted computed column, unique.</summary>
    public string IdempotencyKey { get; private set; } = null!;

    public Guid? SubmittedByUserId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    public ClaimReserveComponent ReserveComponent { get; private set; } = null!;

    public bool IsPending => ApprovalStatus == ReserveApprovalStatus.PendingApproval;

    public bool IsEffective => ApprovalStatus is ReserveApprovalStatus.AutoApproved or ReserveApprovalStatus.Approved;

    internal void MarkEffective(ReserveApprovalStatus status, decimal previousBalance, Guid? approvedBy, DateTimeOffset now)
    {
        ApprovalStatus = status;
        PreviousBalance = previousBalance;
        NewBalance = previousBalance + Amount;
        PostingStatus = GlPostingStatus.Pending;
        if (status == ReserveApprovalStatus.Approved)
        {
            ApprovedByUserId = approvedBy;
            ApprovedAt = now;
        }
    }

    internal void MarkRejected(Guid rejectedBy, string reason, DateTimeOffset now)
    {
        ApprovalStatus = ReserveApprovalStatus.Rejected;
        RejectedByUserId = rejectedBy;
        RejectedAt = now;
        RejectionReason = reason;
        PostingStatus = GlPostingStatus.Cancelled;
    }

    internal void MarkCancelled(DateTimeOffset now)
    {
        ApprovalStatus = ReserveApprovalStatus.Cancelled;
        CancelledAt = now;
        PostingStatus = GlPostingStatus.Cancelled;
    }

    internal void RequeuePosting() => PostingStatus = GlPostingStatus.Pending;
}
