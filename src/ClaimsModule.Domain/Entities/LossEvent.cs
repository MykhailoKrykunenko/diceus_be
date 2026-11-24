using ClaimsModule.Domain.Common;

namespace ClaimsModule.Domain.Entities;

/// <summary>The incident behind the claim (spec 9.2). Exactly one per claim (1:1, unique ClaimId).</summary>
public class LossEvent : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private LossEvent() { }

    public LossEvent(
        Guid organisationId,
        DateTimeOffset lossDate,
        string lossDescription,
        string causeOfLossCode,
        string? lossLocation,
        decimal? estimatedLossAmount,
        DateTimeOffset reportDate,
        string? policeReportNumber)
    {
        OrganisationId = organisationId;
        LossDate = lossDate;
        LossDescription = lossDescription;
        CauseOfLossCode = causeOfLossCode;
        LossLocation = lossLocation;
        EstimatedLossAmount = estimatedLossAmount;
        ReportDate = reportDate;
        PoliceReportNumber = policeReportNumber;
    }

    public Guid OrganisationId { get; private set; }
    public Guid ClaimId { get; private set; }
    public DateTimeOffset LossDate { get; private set; }
    public string LossDescription { get; private set; } = null!;
    public string? LossLocation { get; private set; }

    /// <summary>FK to CauseOfLossCodes on (OrganisationId, Code).</summary>
    public string CauseOfLossCode { get; private set; } = null!;
    public CauseOfLossCode Cause { get; private set; } = null!;

    public decimal? EstimatedLossAmount { get; private set; }
    public DateTimeOffset ReportDate { get; private set; }
    public string? PoliceReportNumber { get; private set; }
    public bool IsDeleted { get; private set; }
}
