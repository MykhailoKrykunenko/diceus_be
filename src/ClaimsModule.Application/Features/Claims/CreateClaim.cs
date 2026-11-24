using AutoMapper;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Application.Features.Reserves;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Domain.Services;
using FluentValidation;
using MediatR;

namespace ClaimsModule.Application.Features.Claims;

/// <summary>
/// POST /api/claims: FNOL (spec 5, 10.1). Everything is created in one transaction: the claim number,
/// loss event, parties, risk objects, validation issues, the optional initial reserve and the audit rows.
/// </summary>
public sealed record CreateClaimCommand : IRequest<ClaimCreatedDto>
{
    public Guid? PolicyId { get; init; }
    public DateTimeOffset LossDate { get; init; }
    public string LossDescription { get; init; } = "";
    public string CauseOfLossCode { get; init; } = "";
    public string? LossLocation { get; init; }
    public decimal? EstimatedLossAmount { get; init; }
    public string? PoliceReportNumber { get; init; }

    /// <summary>When the FNOL was received; defaults to now.</summary>
    public DateTimeOffset? ReportedDate { get; init; }

    public string? ClaimType { get; init; }
    public ClaimSeverity? Severity { get; init; }
    public Guid? AssignedHandlerId { get; init; }
    public string? Notes { get; init; }
    public IReadOnlyList<PartyInput> Parties { get; init; } = [];
    public IReadOnlyList<RiskObjectInput> RiskObjects { get; init; } = [];
    public InitialReserveInput? InitialReserve { get; init; }
}

public sealed record InitialReserveInput(ReserveComponentType Component, decimal Amount, string? ChangeReason);

public sealed record ClaimCreatedDto(
    Guid Id,
    string ClaimNumber,
    ClaimStatus Status,
    IReadOnlyList<ValidationIssueDto> ValidationIssues,
    ReserveSubmissionDto? InitialReserve);

/// <summary>
/// Request-level rules. A request that breaks them is rejected with 422 and nothing is stored.
/// Completeness gaps that a Draft may legitimately have (no claimant yet, no policy, loss date outside
/// the policy period, no risk objects) are not errors here: they become persisted validation issues.
/// </summary>
public sealed class CreateClaimValidator : AbstractValidator<CreateClaimCommand>
{
    public CreateClaimValidator(TimeProvider clock, ICauseOfLossCodeRepository causes, IPolicyRepository policies, IUserRepository users)
    {
        RuleFor(c => c.LossDate)
            .NotEqual(default(DateTimeOffset)).WithMessage("Loss date is required.")
            .Must(d => d <= clock.GetUtcNow()).WithMessage("Loss date cannot be in the future.")
            .WithErrorCode(ClaimRules.LossDateInFuture);

        RuleFor(c => c.LossDescription)
            .Must(d => !string.IsNullOrWhiteSpace(d) && d.Trim().Length >= ClaimRules.MinLossDescriptionLength)
            .WithMessage("Loss description is required and must be at least 20 characters.")
            .WithErrorCode(ClaimRules.LossDescriptionTooShort);

        RuleFor(c => c.CauseOfLossCode)
            .NotEmpty().WithMessage("Cause of loss code is not recognised or is inactive.")
            .MustAsync((code, ct) => causes.IsActiveAsync(code, ct)).WithMessage("Cause of loss code is not recognised or is inactive.")
            .WithErrorCode(ClaimRules.CauseOfLossInvalid);

        RuleFor(c => c.PolicyId)
            .MustAsync(async (id, ct) => await policies.GetAsync(id!.Value, ct) is not null)
            .When(c => c.PolicyId is not null)
            .WithMessage("Policy was not found.");

        RuleFor(c => c.AssignedHandlerId)
            .MustAsync(async (id, ct) => await users.GetActiveAsync(id!.Value, ct) is not null)
            .When(c => c.AssignedHandlerId is not null)
            .WithMessage("Assigned handler was not found.");

        RuleFor(c => c.ReportedDate)
            .Must(d => d <= clock.GetUtcNow()).When(c => c.ReportedDate is not null)
            .WithMessage("Reported date cannot be in the future.");

        RuleFor(c => c.ReportedDate)
            .Must((c, d) => d >= c.LossDate).When(c => c.ReportedDate is not null)
            .WithMessage("Reported date cannot be before the loss date.");

        RuleFor(c => c.EstimatedLossAmount).GreaterThanOrEqualTo(0).When(c => c.EstimatedLossAmount is not null);
        RuleFor(c => c.LossLocation).MaximumLength(500);
        RuleFor(c => c.PoliceReportNumber).MaximumLength(100);
        RuleFor(c => c.ClaimType).MaximumLength(50);
        RuleFor(c => c.Severity).IsInEnum().When(c => c.Severity is not null);

        RuleForEach(c => c.Parties).SetValidator(new PartyInputValidator());
        RuleForEach(c => c.RiskObjects).SetValidator(new RiskObjectInputValidator());

        When(c => c.InitialReserve is not null, () =>
        {
            RuleFor(c => c.PolicyId)
                .NotNull().OverridePropertyName("PolicyId")
                .WithMessage(ClaimRules.NoPolicyForReserves)
                .WithErrorCode(ClaimRules.NoPolicyLinked);

            RuleFor(c => c.InitialReserve!.Component).IsInEnum().WithMessage("Invalid reserve component type.");

            RuleFor(c => c.InitialReserve!.Amount)
                .Must((c, amount) => amount > 0 || (c.InitialReserve!.Component == ReserveComponentType.SubrogationRecoverable && amount != 0))
                .OverridePropertyName("ReserveAmount")
                .WithMessage(ClaimRules.ReserveAmountMustBePositive);

            RuleFor(c => c.InitialReserve!.ChangeReason).MaximumLength(500);
        });
    }
}

public sealed class PartyInputValidator : AbstractValidator<PartyInput>
{
    public PartyInputValidator()
    {
        RuleFor(p => p.PartyRole).IsInEnum();
        RuleFor(p => p.PartyType).IsInEnum();
        RuleFor(p => p)
            .Must(p => !string.IsNullOrWhiteSpace(p.FirstName) || !string.IsNullOrWhiteSpace(p.LastName))
            .When(p => p.PartyType == PartyType.Person)
            .OverridePropertyName("LastName").WithMessage("A person party needs a first or last name.");
        RuleFor(p => p.CompanyName)
            .NotEmpty().When(p => p.PartyType == PartyType.Company)
            .WithMessage("A company party needs a company name.");
        RuleFor(p => p.FirstName).MaximumLength(100);
        RuleFor(p => p.LastName).MaximumLength(100);
        RuleFor(p => p.CompanyName).MaximumLength(255);
        RuleFor(p => p.Email).MaximumLength(255).EmailAddress().When(p => !string.IsNullOrWhiteSpace(p.Email));
        RuleFor(p => p.Phone).MaximumLength(50);
    }
}

public sealed class RiskObjectInputValidator : AbstractValidator<RiskObjectInput>
{
    public RiskObjectInputValidator()
    {
        RuleFor(r => r.AssetType).IsInEnum();
        RuleFor(r => r.AssetDescription).NotEmpty().MaximumLength(500);
        RuleFor(r => r.AssetReference).MaximumLength(255);
    }
}

internal sealed class CreateClaimHandler(
    IUnitOfWork unitOfWork,
    IClaimRepository claims,
    IPolicyRepository policies,
    IClaimNumberGenerator claimNumbers,
    ICurrentTenant tenant,
    ICurrentUser currentUser,
    TimeProvider clock,
    IMapper mapper) : IRequestHandler<CreateClaimCommand, ClaimCreatedDto>
{
    public Task<ClaimCreatedDto> Handle(CreateClaimCommand command, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var now = clock.GetUtcNow();
            var reportedDate = command.ReportedDate ?? now;
            var policy = command.PolicyId is { } policyId ? await policies.GetAsync(policyId, ct) : null;

            // Allocated inside the transaction: if anything below fails, the number is rolled back too.
            var claimNumber = await claimNumbers.NextAsync(tenant.OrganisationId, reportedDate.UtcDateTime.Year, ct);

            var lossEvent = new LossEvent(
                tenant.OrganisationId,
                command.LossDate.ToUniversalTime(),
                command.LossDescription.Trim(),
                command.CauseOfLossCode.Trim(),
                command.LossLocation?.Trim(),
                command.EstimatedLossAmount,
                reportedDate.ToUniversalTime(),
                command.PoliceReportNumber?.Trim());

            var claim = Claim.Register(
                tenant.OrganisationId, claimNumber, reportedDate.ToUniversalTime(), policy, lossEvent,
                command.ClaimType, command.Severity, command.AssignedHandlerId, command.Notes, now);
            claims.Add(claim);

            foreach (var party in command.Parties)
            {
                claim.AddParty(new PartyDetails(party.PartyRole, party.PartyType, party.FirstName, party.LastName,
                    party.CompanyName, party.Email, party.Phone, party.Notes), now);
            }

            foreach (var riskObject in command.RiskObjects)
            {
                claim.AddRiskObject(riskObject.AssetType, riskObject.AssetDescription, riskObject.DamageDescription,
                    riskObject.AssetReference, riskObject.IsPrimary, now);
            }

            // The validator already proved the cause code is active.
            claim.ReevaluateIssues(causeOfLossCodeActive: true, currentUser.UserId, now);

            ReserveSubmission? submission = null;
            if (command.InitialReserve is { } reserve)
            {
                submission = claim.SubmitReserve(
                    reserve.Component, ReserveTransactionType.Add, reserve.Amount,
                    string.IsNullOrWhiteSpace(reserve.ChangeReason) ? "Initial reserve at FNOL" : reserve.ChangeReason,
                    currentUser.UserId, now);
            }

            await unitOfWork.SaveChangesAsync(ct);

            return new ClaimCreatedDto(
                claim.Id,
                claim.ClaimNumber,
                claim.Status,
                mapper.Map<List<ValidationIssueDto>>(claim.ValidationIssues.Where(i => i.IsOutstanding)),
                submission is null
                    ? null
                    : new ReserveSubmissionDto(mapper.Map<ReserveTransactionDto>(submission.Transaction), submission.Warnings));
        }, cancellationToken);
}
