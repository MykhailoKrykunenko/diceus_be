using AutoMapper;
using ClaimsModule.Application.Common;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Application.Common.Exceptions;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using FluentValidation;
using MediatR;

namespace ClaimsModule.Application.Features.Claims;

/// <summary>Shared loading for commands on an existing claim.</summary>
internal static class ClaimLoader
{
    public static async Task<Claim> LoadAsync(this IClaimRepository claims, Guid claimId, CancellationToken ct) =>
        await claims.GetForUpdateAsync(claimId, ct) ?? throw new NotFoundException(nameof(Claim), claimId);
}

// ---------------------------------------------------------------- PUT /api/claims/{id}/status

public sealed record ChangeClaimStatusCommand(Guid ClaimId, ClaimStatus TargetStatus, string? Reason, bool ConfirmOpenReserves)
    : IRequest<ClaimStatusChangedDto>;

public sealed record ClaimStatusChangedDto(Guid ClaimId, ClaimStatus Status, IReadOnlyList<ClaimStatus> AllowedTransitions);

public sealed class ChangeClaimStatusValidator : AbstractValidator<ChangeClaimStatusCommand>
{
    public ChangeClaimStatusValidator()
    {
        RuleFor(c => c.TargetStatus).IsInEnum();
        RuleFor(c => c.Reason).MaximumLength(2000);
    }
}

internal sealed class ChangeClaimStatusHandler(
    IClaimRepository claims,
    IClaimStatusTransitionRepository transitions,
    IUnitOfWork unitOfWork,
    ICurrentUser user,
    TimeProvider clock) : IRequestHandler<ChangeClaimStatusCommand, ClaimStatusChangedDto>
{
    public async Task<ClaimStatusChangedDto> Handle(ChangeClaimStatusCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        var stateMachine = await transitions.GetAllAsync(ct);

        claim.ChangeStatus(
            command.TargetStatus,
            new StatusChangeRequest(user.RequireUserId(), user.Role, command.Reason?.Trim(), command.ConfirmOpenReserves, clock.GetUtcNow()),
            stateMachine);

        await unitOfWork.SaveChangesAsync(ct);
        return new ClaimStatusChangedDto(claim.Id, claim.Status, claim.AllowedTransitions(stateMachine).ToList());
    }
}

// ---------------------------------------------------------------- POST /api/claims/{id}/parties

public sealed record AddClaimPartyCommand(Guid ClaimId, PartyInput Party) : IRequest<ClaimPartyDto>;

public sealed class AddClaimPartyValidator : AbstractValidator<AddClaimPartyCommand>
{
    public AddClaimPartyValidator() => RuleFor(c => c.Party).NotNull().SetValidator(new PartyInputValidator());
}

internal sealed class AddClaimPartyHandler(IClaimRepository claims, IUnitOfWork unitOfWork, TimeProvider clock, IMapper mapper)
    : IRequestHandler<AddClaimPartyCommand, ClaimPartyDto>
{
    public async Task<ClaimPartyDto> Handle(AddClaimPartyCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        var p = command.Party;
        var party = claim.AddParty(
            new PartyDetails(p.PartyRole, p.PartyType, p.FirstName, p.LastName, p.CompanyName, p.Email, p.Phone, p.Notes),
            clock.GetUtcNow());

        await unitOfWork.SaveChangesAsync(ct);
        return mapper.Map<ClaimPartyDto>(party);
    }
}

// ---------------------------------------------------------------- DELETE /api/claims/{id}/parties/{partyId}

public sealed record RemoveClaimPartyCommand(Guid ClaimId, Guid PartyId) : IRequest;

internal sealed class RemoveClaimPartyHandler(IClaimRepository claims, IUnitOfWork unitOfWork, TimeProvider clock)
    : IRequestHandler<RemoveClaimPartyCommand>
{
    public async Task Handle(RemoveClaimPartyCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        claim.RemoveParty(command.PartyId, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }
}

// ---------------------------------------------------------------- POST /api/claims/{id}/validate

/// <summary>Spec 5.4: re-runs the claim rules on demand and returns the current issues.</summary>
public sealed record ValidateClaimCommand(Guid ClaimId) : IRequest<IReadOnlyList<ValidationIssueDto>>;

internal sealed class ValidateClaimHandler(
    IClaimRepository claims, ICauseOfLossCodeRepository causes, IUnitOfWork unitOfWork, ICurrentUser user, TimeProvider clock, IMapper mapper)
    : IRequestHandler<ValidateClaimCommand, IReadOnlyList<ValidationIssueDto>>
{
    public async Task<IReadOnlyList<ValidationIssueDto>> Handle(ValidateClaimCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        var causeActive = await causes.IsActiveAsync(claim.LossEvent.CauseOfLossCode, ct);
        claim.ReevaluateIssues(causeActive, user.UserId, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return mapper.Map<List<ValidationIssueDto>>(claim.ValidationIssues.OrderByDescending(i => i.CreatedAt));
    }
}

// ---------------------------------------------------------------- POST /api/claims/{id}/validation-issues/{issueId}/acknowledge

/// <summary>BR-C-02: a warning must be resolved or acknowledged before Draft to Open.</summary>
public sealed record AcknowledgeValidationIssueCommand(Guid ClaimId, Guid IssueId, string Note) : IRequest<ValidationIssueDto>;

public sealed class AcknowledgeValidationIssueValidator : AbstractValidator<AcknowledgeValidationIssueCommand>
{
    public AcknowledgeValidationIssueValidator() =>
        RuleFor(c => c.Note).NotEmpty().WithMessage("A note explaining the acknowledgement is required.").MaximumLength(1000);
}

internal sealed class AcknowledgeValidationIssueHandler(
    IClaimRepository claims, IUnitOfWork unitOfWork, ICurrentUser user, TimeProvider clock, IMapper mapper)
    : IRequestHandler<AcknowledgeValidationIssueCommand, ValidationIssueDto>
{
    public async Task<ValidationIssueDto> Handle(AcknowledgeValidationIssueCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        var issue = claim.AcknowledgeIssue(command.IssueId, user.RequireUserId(), command.Note.Trim(), clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return mapper.Map<ValidationIssueDto>(issue);
    }
}

// ---------------------------------------------------------------- PUT /api/claims/{id}/policy

/// <summary>BR-C-06: links a policy to a claim registered without one, which unblocks reserves.</summary>
public sealed record LinkClaimPolicyCommand(Guid ClaimId, Guid PolicyId) : IRequest<IReadOnlyList<ValidationIssueDto>>;

internal sealed class LinkClaimPolicyHandler(
    IClaimRepository claims, IPolicyRepository policies, ICauseOfLossCodeRepository causes, IUnitOfWork unitOfWork,
    ICurrentUser user, TimeProvider clock, IMapper mapper)
    : IRequestHandler<LinkClaimPolicyCommand, IReadOnlyList<ValidationIssueDto>>
{
    public async Task<IReadOnlyList<ValidationIssueDto>> Handle(LinkClaimPolicyCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        var policy = await policies.GetAsync(command.PolicyId, ct) ?? throw new NotFoundException(nameof(Policy), command.PolicyId);
        var now = clock.GetUtcNow();

        claim.LinkPolicy(policy, now);
        claim.ReevaluateIssues(await causes.IsActiveAsync(claim.LossEvent.CauseOfLossCode, ct), user.UserId, now);

        await unitOfWork.SaveChangesAsync(ct);
        return mapper.Map<List<ValidationIssueDto>>(claim.ValidationIssues.Where(i => i.IsOutstanding));
    }
}

// ---------------------------------------------------------------- PUT /api/claims/{id}/notes

public sealed record UpdateClaimNotesCommand(Guid ClaimId, string? Notes) : IRequest;

internal sealed class UpdateClaimNotesHandler(IClaimRepository claims, IUnitOfWork unitOfWork, TimeProvider clock)
    : IRequestHandler<UpdateClaimNotesCommand>
{
    public async Task Handle(UpdateClaimNotesCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        claim.UpdateNotes(command.Notes, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }
}

// ---------------------------------------------------------------- POST /api/claims/{id}/reserve-limit-override

/// <summary>BR-R-05: Manager allows approved reserves above $10,000,000 on this claim.</summary>
public sealed record SetReserveLimitOverrideCommand(Guid ClaimId) : IRequest;

internal sealed class SetReserveLimitOverrideHandler(IClaimRepository claims, IUnitOfWork unitOfWork, ICurrentUser user, TimeProvider clock)
    : IRequestHandler<SetReserveLimitOverrideCommand>
{
    public async Task Handle(SetReserveLimitOverrideCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        claim.SetReserveLimitOverride(user.RequireUserId(), user.Role, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
    }
}
