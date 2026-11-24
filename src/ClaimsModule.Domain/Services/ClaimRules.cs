using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Services;

/// <summary>Rule codes and messages (spec 7 and 8). Messages are kept verbatim from the spec.</summary>
public static class ClaimRules
{
    public const string LossDateInFuture = "BR-C-01";
    public const string LossDateOutsidePolicy = "BR-C-02";
    public const string NoClaimant = "BR-C-03";
    public const string CauseOfLossInvalid = "BR-C-05";
    public const string NoPolicyLinked = "BR-C-06";
    public const string LossDescriptionTooShort = "BR-C-07";
    public const string NoRiskObjects = "W-RISK-01";

    public const int MinLossDescriptionLength = 20;

    public static readonly ValidationFinding NoClaimantFinding = new(
        NoClaimant, "ClaimParties", ValidationSeverity.Critical,
        "At least one Claimant party is required to open a claim.");

    public static readonly ValidationFinding NoPolicyFinding = new(
        NoPolicyLinked, "PolicyId", ValidationSeverity.Warning,
        "No policy linked. Policy must be associated before reserves can be set.");

    public static readonly ValidationFinding OutsidePolicyFinding = new(
        LossDateOutsidePolicy, "LossDate", ValidationSeverity.Warning,
        "Loss date is outside the policy effective period.");

    public static readonly ValidationFinding CauseInvalidFinding = new(
        CauseOfLossInvalid, "CauseOfLossCode", ValidationSeverity.Critical,
        "Cause of loss code is not recognised or is inactive.");

    public static readonly ValidationFinding NoRiskObjectsFinding = new(
        NoRiskObjects, "RiskObjects", ValidationSeverity.Warning,
        "No risk objects recorded for this claim.");

    public const string NoPolicyForReserves =
        "No policy linked — claim requires policy association before financial actions are permitted.";
    public const string ReserveAmountMustBePositive = "Reserve amount must be greater than zero.";
    public const string ReserveCapExceeded = "Total reserves will exceed $10,000,000. Manager override required.";
    public const string SelfApproval = "Self-approval is not permitted.";
    public const string NoAuthority = "Your role does not have authority to approve this reserve amount.";
}
