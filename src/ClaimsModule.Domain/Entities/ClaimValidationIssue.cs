using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// A persisted validation finding on a claim (spec 5.4, BR-C-02, BR-C-06, CC-02).
/// Critical issues block Draft to Open and closing until Resolved; Warnings must be
/// Resolved or Acknowledged before Draft to Open. Issues are resolved automatically
/// when the claim no longer breaks the rule.
/// </summary>
public class ClaimValidationIssue : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private ClaimValidationIssue() { }

    internal ClaimValidationIssue(Claim claim, ValidationFinding finding)
    {
        OrganisationId = claim.OrganisationId;
        ClaimId = claim.Id;
        RuleCode = finding.RuleCode;
        Field = finding.Field;
        Severity = finding.Severity;
        Message = finding.Message;
        Status = ValidationIssueStatus.Open;
    }

    public Guid OrganisationId { get; private set; }
    public Guid ClaimId { get; private set; }

    /// <summary>Business rule that raised it, e.g. BR-C-02.</summary>
    public string RuleCode { get; private set; } = null!;

    /// <summary>Field the issue is about, e.g. LossDate.</summary>
    public string? Field { get; private set; }

    public ValidationSeverity Severity { get; private set; }
    public string Message { get; private set; } = null!;
    public ValidationIssueStatus Status { get; private set; }
    public Guid? ResolvedByUserId { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }
    public string? ResolutionNote { get; private set; }
    public bool IsDeleted { get; private set; }

    /// <summary>Still counts against the claim: Open, or a Critical that cannot be acknowledged away.</summary>
    public bool IsOutstanding => Status == ValidationIssueStatus.Open;

    internal void Resolve(Guid? userId, string note, DateTimeOffset now)
    {
        Status = ValidationIssueStatus.Resolved;
        ResolvedByUserId = userId;
        ResolvedAt = now;
        ResolutionNote = note;
    }

    internal void Acknowledge(Guid? userId, string note, DateTimeOffset now)
    {
        if (Severity == ValidationSeverity.Critical)
        {
            throw new DomainException("ValidationIssue", "Critical issues cannot be acknowledged; fix the underlying data instead.");
        }

        Status = ValidationIssueStatus.Acknowledged;
        ResolvedByUserId = userId;
        ResolvedAt = now;
        ResolutionNote = note;
    }
}

/// <summary>Outcome of evaluating one claim rule.</summary>
public sealed record ValidationFinding(string RuleCode, string Field, ValidationSeverity Severity, string Message);
