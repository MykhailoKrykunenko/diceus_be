using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Events;

public sealed record ClaimCreated(Claim Claim, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ClaimStatusChanged(
    Claim Claim, ClaimStatus From, ClaimStatus To, string? Reason, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ClaimPolicyLinked(Claim Claim, Policy Policy, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ClaimPartyAdded(Claim Claim, ClaimParty Party, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ClaimPartyRemoved(Claim Claim, ClaimParty Party, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ClaimDocumentUploaded(Claim Claim, ClaimDocument Document, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ValidationIssueRaised(Claim Claim, ClaimValidationIssue Issue, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ValidationIssueAcknowledged(Claim Claim, ClaimValidationIssue Issue, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ReserveLimitOverrideSet(Claim Claim, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ReserveTransactionSubmitted(
    ClaimReserveComponent Component, ReserveHistory Transaction, DateTimeOffset OccurredAt) : IDomainEvent;

/// <summary>Raised for both auto-approval and manual approval; the transaction status tells which.</summary>
public sealed record ReserveTransactionApproved(
    ClaimReserveComponent Component, ReserveHistory Transaction, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ReserveTransactionRejected(
    ClaimReserveComponent Component, ReserveHistory Transaction, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ReserveTransactionRetracted(
    ClaimReserveComponent Component, ReserveHistory Transaction, DateTimeOffset OccurredAt) : IDomainEvent;

public sealed record ReservePostingRequeued(
    ClaimReserveComponent Component, ReserveHistory Transaction, DateTimeOffset OccurredAt) : IDomainEvent;
