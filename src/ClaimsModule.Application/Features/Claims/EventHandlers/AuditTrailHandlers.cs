using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Domain.Events;
using MediatR;

namespace ClaimsModule.Application.Features.Claims.EventHandlers;

/// <summary>
/// Turns domain events into ClaimAuditLog rows (spec 14.1). Handlers run inside the unit of work's save,
/// so the audit row is committed in the same transaction as the change, or not at all.
/// </summary>
internal sealed class AuditTrailHandlers(IAuditLogService audit) :
    INotificationHandler<ClaimCreated>,
    INotificationHandler<ClaimStatusChanged>,
    INotificationHandler<ClaimPolicyLinked>,
    INotificationHandler<ClaimPartyAdded>,
    INotificationHandler<ClaimPartyRemoved>,
    INotificationHandler<ClaimDocumentUploaded>,
    INotificationHandler<ValidationIssueRaised>,
    INotificationHandler<ValidationIssueAcknowledged>,
    INotificationHandler<ReserveLimitOverrideSet>,
    INotificationHandler<ReserveTransactionSubmitted>,
    INotificationHandler<ReserveTransactionApproved>,
    INotificationHandler<ReserveTransactionRejected>,
    INotificationHandler<ReserveTransactionRetracted>,
    INotificationHandler<ReservePostingRequeued>
{
    public Task Handle(ClaimCreated e, CancellationToken ct)
    {
        var c = e.Claim;
        audit.Record(c.Id, AuditEventTypes.ClaimCreated, $"Claim {c.ClaimNumber} created (FNOL).",
            newValue: new
            {
                c.ClaimNumber,
                c.PolicyNumber,
                c.ClientName,
                c.LossEvent.LossDate,
                c.LossEvent.CauseOfLossCode,
                c.LossEvent.EstimatedLossAmount,
                Status = c.Status.ToString()
            },
            relatedEntityId: c.Id, relatedEntityType: nameof(Claim));
        return Task.CompletedTask;
    }

    public Task Handle(ClaimStatusChanged e, CancellationToken ct)
    {
        var id = e.Claim.Id;
        var reason = string.IsNullOrWhiteSpace(e.Reason) ? "" : $" Reason: {e.Reason}";
        audit.Record(id, AuditEventTypes.StatusChanged, $"Status changed from {e.From} to {e.To}.{reason}",
            oldValue: new { Status = e.From.ToString() },
            newValue: new { Status = e.To.ToString(), e.Reason },
            relatedEntityId: id, relatedEntityType: nameof(Claim));

        switch (e.To)
        {
            case ClaimStatus.Closed:
                audit.Record(id, AuditEventTypes.ClaimClosed, $"Claim closed.{reason}", newValue: new { e.Reason },
                    relatedEntityId: id, relatedEntityType: nameof(Claim));
                break;
            case ClaimStatus.Reopened:
                audit.Record(id, AuditEventTypes.ClaimReopened, $"Claim reopened.{reason}", newValue: new { e.Reason },
                    relatedEntityId: id, relatedEntityType: nameof(Claim));
                break;
        }

        return Task.CompletedTask;
    }

    public Task Handle(ClaimPolicyLinked e, CancellationToken ct)
    {
        audit.Record(e.Claim.Id, AuditEventTypes.PolicyLinked, $"Policy {e.Policy.PolicyNumber} linked to the claim.",
            newValue: new { e.Policy.PolicyNumber, e.Policy.ClientName }, relatedEntityId: e.Policy.Id, relatedEntityType: nameof(Policy));
        return Task.CompletedTask;
    }

    public Task Handle(ClaimPartyAdded e, CancellationToken ct)
    {
        var p = e.Party;
        audit.Record(e.Claim.Id, AuditEventTypes.PartyAdded, $"{p.PartyRole} {p.DisplayName} added.",
            newValue: new { PartyRole = p.PartyRole.ToString(), PartyType = p.PartyType.ToString(), Name = p.DisplayName, p.Email, p.Phone },
            relatedEntityId: p.Id, relatedEntityType: nameof(ClaimParty));
        return Task.CompletedTask;
    }

    public Task Handle(ClaimPartyRemoved e, CancellationToken ct)
    {
        var p = e.Party;
        audit.Record(e.Claim.Id, AuditEventTypes.PartyRemoved, $"{p.PartyRole} {p.DisplayName} removed from the claim.",
            oldValue: new { IsActive = true }, newValue: new { IsActive = false },
            relatedEntityId: p.Id, relatedEntityType: nameof(ClaimParty));
        return Task.CompletedTask;
    }

    public Task Handle(ClaimDocumentUploaded e, CancellationToken ct)
    {
        var d = e.Document;
        audit.Record(e.Claim.Id, AuditEventTypes.DocumentUploaded, $"Document {d.DocumentName} ({d.DocumentType}) uploaded.",
            newValue: new { d.DocumentName, DocumentType = d.DocumentType.ToString(), d.ContentType, d.FileSizeBytes, d.BlobPath },
            relatedEntityId: d.Id, relatedEntityType: nameof(ClaimDocument));
        return Task.CompletedTask;
    }

    public Task Handle(ValidationIssueRaised e, CancellationToken ct)
    {
        var i = e.Issue;
        audit.Record(e.Claim.Id, AuditEventTypes.ValidationIssueAdded, $"{i.Severity}: {i.Message}",
            newValue: new { i.RuleCode, i.Field, Severity = i.Severity.ToString(), i.Message },
            relatedEntityId: i.Id, relatedEntityType: nameof(ClaimValidationIssue));
        return Task.CompletedTask;
    }

    public Task Handle(ValidationIssueAcknowledged e, CancellationToken ct)
    {
        var i = e.Issue;
        audit.Record(e.Claim.Id, AuditEventTypes.ValidationIssueAcknowledged, $"Warning acknowledged: {i.Message}",
            newValue: new { i.RuleCode, Note = i.ResolutionNote }, relatedEntityId: i.Id, relatedEntityType: nameof(ClaimValidationIssue));
        return Task.CompletedTask;
    }

    public Task Handle(ReserveLimitOverrideSet e, CancellationToken ct)
    {
        audit.Record(e.Claim.Id, AuditEventTypes.ReserveLimitOverrideSet,
            "Manager override set: approved reserves may exceed $10,000,000 on this claim.",
            newValue: new { ReserveLimitOverride = true }, relatedEntityId: e.Claim.Id, relatedEntityType: nameof(Claim));
        return Task.CompletedTask;
    }

    public Task Handle(ReserveTransactionSubmitted e, CancellationToken ct)
    {
        var t = e.Transaction;
        var approval = t.RequiredApprovalRole is { } role ? $"awaiting {role} approval" : "within auto-approval authority";
        Record(e.Component, t, AuditEventTypes.ReserveCreated,
            $"{t.TransactionType} {e.Component.Component} reserve of {t.Amount:N2} submitted, {approval}. Reason: {t.ChangeReason}");
        return Task.CompletedTask;
    }

    public Task Handle(ReserveTransactionApproved e, CancellationToken ct)
    {
        var t = e.Transaction;
        var auto = t.ApprovalStatus == ReserveApprovalStatus.AutoApproved;
        Record(e.Component, t, auto ? AuditEventTypes.ReserveAutoApproved : AuditEventTypes.ReserveApproved,
            auto
                ? $"{e.Component.Component} reserve change of {t.Amount:N2} auto-approved (≤ $10,000). New balance {t.NewBalance:N2}."
                : $"{e.Component.Component} reserve change of {t.Amount:N2} approved. New balance {t.NewBalance:N2}.");
        return Task.CompletedTask;
    }

    public Task Handle(ReserveTransactionRejected e, CancellationToken ct)
    {
        var t = e.Transaction;
        // Spec 14.1: for RESERVE_REJECTED, OldValue carries the reason.
        audit.Record(t.ClaimId, AuditEventTypes.ReserveRejected,
            $"{e.Component.Component} reserve change of {t.Amount:N2} rejected. Reason: {t.RejectionReason}",
            oldValue: new { t.RejectionReason },
            newValue: Snapshot(e.Component, t),
            relatedEntityId: t.Id, relatedEntityType: nameof(ReserveHistory));
        return Task.CompletedTask;
    }

    public Task Handle(ReserveTransactionRetracted e, CancellationToken ct)
    {
        var t = e.Transaction;
        Record(e.Component, t, AuditEventTypes.ReserveRetracted,
            $"{e.Component.Component} reserve change of {t.Amount:N2} retracted by the submitter.");
        return Task.CompletedTask;
    }

    public Task Handle(ReservePostingRequeued e, CancellationToken ct)
    {
        var t = e.Transaction;
        Record(e.Component, t, AuditEventTypes.GlPostingRequeued, "Failed GL posting queued again.");
        return Task.CompletedTask;
    }

    private void Record(ClaimReserveComponent component, ReserveHistory t, string eventType, string description) =>
        audit.Record(t.ClaimId, eventType, description, newValue: Snapshot(component, t),
            relatedEntityId: t.Id, relatedEntityType: nameof(ReserveHistory));

    private static object Snapshot(ClaimReserveComponent component, ReserveHistory t) => new
    {
        Component = component.Component.ToString(),
        TransactionType = t.TransactionType.ToString(),
        t.Amount,
        t.PreviousBalance,
        t.NewBalance,
        ApprovalStatus = t.ApprovalStatus.ToString(),
        RequiredApprovalRole = t.RequiredApprovalRole?.ToString(),
        t.ChangeSequence
    };
}

/// <summary>Spec 6.5: GL posting is queued only once a transaction is effective (auto or manual approval).</summary>
internal sealed class GlPostingHandlers(IGlPostingScheduler scheduler) :
    INotificationHandler<ReserveTransactionApproved>,
    INotificationHandler<ReservePostingRequeued>
{
    public Task Handle(ReserveTransactionApproved e, CancellationToken ct)
    {
        scheduler.Schedule(e.Transaction);
        return Task.CompletedTask;
    }

    public Task Handle(ReservePostingRequeued e, CancellationToken ct)
    {
        scheduler.Schedule(e.Transaction);
        return Task.CompletedTask;
    }
}
