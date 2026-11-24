using ClaimsModule.Application.Features.Claims;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Application.Features.Reserves;

public sealed record ReserveTransactionDto
{
    public Guid Id { get; init; }
    public Guid ReserveComponentId { get; init; }
    public Guid ClaimId { get; init; }
    public ReserveComponentType Component { get; init; }
    public ReserveTransactionType TransactionType { get; init; }
    public decimal Amount { get; init; }
    public decimal? PreviousBalance { get; init; }
    public decimal? NewBalance { get; init; }
    public ReserveApprovalStatus ApprovalStatus { get; init; }
    public UserRole? RequiredApprovalRole { get; init; }
    public string ChangeReason { get; init; } = null!;
    public Guid? SubmittedByUserId { get; init; }
    public string? SubmittedByName { get; init; }
    public Guid? ApprovedByUserId { get; init; }
    public string? ApprovedByName { get; init; }
    public DateTimeOffset? ApprovedAt { get; init; }
    public Guid? RejectedByUserId { get; init; }
    public string? RejectedByName { get; init; }
    public DateTimeOffset? RejectedAt { get; init; }
    public string? RejectionReason { get; init; }
    public DateTimeOffset? CancelledAt { get; init; }
    public GlPostingStatus PostingStatus { get; init; }
    public string? PostingJobId { get; init; }
    public DateTimeOffset? PostedAt { get; init; }
    public int ChangeSequence { get; init; }
    public string IdempotencyKey { get; init; } = null!;
    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record ClaimReservesDto(
    IReadOnlyList<ReserveComponentSummaryDto> Components,
    decimal TotalApproved,
    decimal TotalPending,
    bool ReserveLimitOverride,
    IReadOnlyList<ReserveTransactionDto> Transactions);

/// <summary>Result of a submission: the transaction plus non-blocking warnings (e.g. BR-R-05).</summary>
public sealed record ReserveSubmissionDto(ReserveTransactionDto Transaction, IReadOnlyList<string> Warnings);
