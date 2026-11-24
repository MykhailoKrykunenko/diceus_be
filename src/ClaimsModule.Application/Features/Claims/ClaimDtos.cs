using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Application.Features.Claims;

public sealed record ClaimListItemDto
{
    public Guid Id { get; init; }
    public string ClaimNumber { get; init; } = null!;
    public string? PolicyNumber { get; init; }
    public string? ClientName { get; init; }
    public DateTimeOffset LossDate { get; init; }
    public string CauseOfLossCode { get; init; } = null!;
    public string CauseOfLossName { get; init; } = null!;
    public ClaimStatus Status { get; init; }
    public ClaimSeverity? Severity { get; init; }
    public DateTimeOffset ReportedDate { get; init; }
    public Guid? AssignedHandlerId { get; init; }
    public string? AssignedHandlerName { get; init; }
    public decimal TotalReserves { get; init; }
}

public sealed record ClaimDetailDto
{
    public Guid Id { get; init; }
    public string ClaimNumber { get; init; } = null!;
    public ClaimStatus Status { get; init; }
    public ClaimSeverity? Severity { get; init; }
    public string? ClaimType { get; init; }
    public Guid? PolicyId { get; init; }
    public string? PolicyNumber { get; init; }
    public string? ClientName { get; init; }
    public DateOnly? PolicyEffectiveDate { get; init; }
    public DateOnly? PolicyExpirationDate { get; init; }
    public DateTimeOffset ReportedDate { get; init; }
    public Guid? AssignedHandlerId { get; init; }
    public string? AssignedHandlerName { get; init; }
    public DateTimeOffset? ClosedAt { get; init; }
    public string? ClosureReason { get; init; }
    public bool ReserveLimitOverride { get; init; }
    public string? Notes { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public byte[] RowVer { get; init; } = [];
    public LossEventDto LossEvent { get; init; } = null!;
    public IReadOnlyList<ClaimPartyDto> Parties { get; init; } = [];
    public IReadOnlyList<RiskObjectDto> RiskObjects { get; init; } = [];
    public IReadOnlyList<ValidationIssueDto> ValidationIssues { get; init; } = [];
    public IReadOnlyList<ReserveComponentSummaryDto> Reserves { get; init; } = [];
    public IReadOnlyList<DocumentSummaryDto> Documents { get; init; } = [];
    public IReadOnlyList<ClaimStatus> AllowedTransitions { get; set; } = [];
    public IReadOnlyList<AuditEntryDto> RecentAudit { get; set; } = [];
}

public sealed record LossEventDto
{
    public DateTimeOffset LossDate { get; init; }
    public string LossDescription { get; init; } = null!;
    public string? LossLocation { get; init; }
    public string CauseOfLossCode { get; init; } = null!;
    public string CauseOfLossName { get; init; } = null!;
    public PerilCategory PerilCategory { get; init; }
    public decimal? EstimatedLossAmount { get; init; }
    public DateTimeOffset ReportDate { get; init; }
    public string? PoliceReportNumber { get; init; }
}

public sealed record ClaimPartyDto
{
    public Guid Id { get; init; }
    public PartyRole PartyRole { get; init; }
    public PartyType PartyType { get; init; }
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? CompanyName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? Notes { get; init; }
    public bool IsActive { get; init; }
}

public sealed record RiskObjectDto
{
    public Guid Id { get; init; }
    public AssetType AssetType { get; init; }
    public string AssetDescription { get; init; } = null!;
    public string? DamageDescription { get; init; }
    public string? AssetReference { get; init; }
    public bool IsPrimary { get; init; }
}

public sealed record ValidationIssueDto
{
    public Guid Id { get; init; }
    public string RuleCode { get; init; } = null!;
    public string? Field { get; init; }
    public ValidationSeverity Severity { get; init; }
    public string Message { get; init; } = null!;
    public ValidationIssueStatus Status { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ResolvedAt { get; init; }
    public string? ResolutionNote { get; init; }
}

public sealed record ReserveComponentSummaryDto
{
    public Guid Id { get; init; }
    public ReserveComponentType Component { get; init; }
    public decimal CurrentAmount { get; init; }
    public decimal PendingAmount { get; init; }
    public ReserveComponentStatus Status { get; init; }
}

public sealed record DocumentSummaryDto
{
    public Guid Id { get; init; }
    public DocumentType DocumentType { get; init; }
    public string DocumentName { get; init; } = null!;
    public string ContentType { get; init; } = null!;
    public long FileSizeBytes { get; init; }
    public DateTimeOffset UploadedAt { get; init; }
    public Guid? UploadedByUserId { get; init; }
}

public sealed record AuditEntryDto
{
    public Guid Id { get; init; }
    public string EventType { get; init; } = null!;
    public string Description { get; init; } = null!;
    public string? OldValue { get; init; }
    public string? NewValue { get; init; }
    public Guid? RelatedEntityId { get; init; }
    public string? RelatedEntityType { get; init; }
    public Guid? CorrelationId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public Guid? CreatedByUserId { get; init; }
    public string? CreatedByName { get; init; }
}

/// <summary>Input for a party, shared by FNOL and POST /parties.</summary>
public sealed record PartyInput(
    PartyRole PartyRole,
    PartyType PartyType,
    string? FirstName,
    string? LastName,
    string? CompanyName,
    string? Email,
    string? Phone,
    string? Notes);

public sealed record RiskObjectInput(
    AssetType AssetType,
    string AssetDescription,
    string? DamageDescription,
    string? AssetReference,
    bool IsPrimary);
