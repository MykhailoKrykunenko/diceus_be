using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// A persisted validation finding on a claim (spec 5.4, BR-C-02, BR-C-06, CC-02).
/// Critical issues block Draft to Open and closing until Resolved; Warnings must be
/// Resolved or Acknowledged before Draft to Open.
/// </summary>
public class ClaimValidationIssue : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private ClaimValidationIssue() { }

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
}
