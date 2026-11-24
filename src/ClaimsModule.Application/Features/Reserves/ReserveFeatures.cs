using AutoMapper;
using AutoMapper.QueryableExtensions;
using ClaimsModule.Application.Common;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Application.Common.Exceptions;
using ClaimsModule.Application.Features.Claims;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Domain.Services;
using FluentValidation;
using MediatR;

namespace ClaimsModule.Application.Features.Reserves;

// ---------------------------------------------------------------- POST /api/claims/{id}/reserves

/// <summary>
/// Opens or changes a reserve component (spec 10.2). <see cref="Amount"/> is a signed delta for Add and
/// Adjust and is ignored for Reverse, which brings the component back to zero.
/// </summary>
public sealed record SubmitReserveCommand(
    Guid ClaimId,
    ReserveComponentType Component,
    decimal? Amount,
    string ChangeReason,
    ReserveTransactionType TransactionType) : IRequest<ReserveSubmissionDto>;

public sealed class SubmitReserveValidator : AbstractValidator<SubmitReserveCommand>
{
    public SubmitReserveValidator()
    {
        RuleFor(c => c.Component).IsInEnum().WithMessage("Invalid reserve component type.");
        RuleFor(c => c.TransactionType).IsInEnum().WithMessage("Invalid reserve transaction type.");
        RuleFor(c => c.ChangeReason).NotEmpty().WithMessage("A change reason is required.").MaximumLength(500);

        RuleFor(c => c.Amount)
            .Must((c, amount) => amount > 0 || (c.Component == ReserveComponentType.SubrogationRecoverable && amount is not null && amount != 0))
            .When(c => c.TransactionType == ReserveTransactionType.Add)
            .OverridePropertyName("ReserveAmount").WithMessage(ClaimRules.ReserveAmountMustBePositive);

        RuleFor(c => c.Amount)
            .Must(amount => amount is not null && amount != 0)
            .When(c => c.TransactionType == ReserveTransactionType.Adjust)
            .OverridePropertyName("ReserveAmount").WithMessage("Adjustment amount must not be zero.");

        RuleFor(c => c.Amount)
            .Must(amount => amount is null || Math.Abs(amount.Value) < 1_000_000_000_000m)
            .OverridePropertyName("ReserveAmount").WithMessage("Reserve amount is out of range.");
    }
}

internal sealed class SubmitReserveHandler(IClaimRepository claims, IUnitOfWork unitOfWork, ICurrentUser user, TimeProvider clock, IMapper mapper)
    : IRequestHandler<SubmitReserveCommand, ReserveSubmissionDto>
{
    public async Task<ReserveSubmissionDto> Handle(SubmitReserveCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        var submission = claim.SubmitReserve(
            command.Component, command.TransactionType, command.Amount, command.ChangeReason, user.RequireUserId(), clock.GetUtcNow());

        await unitOfWork.SaveChangesAsync(ct);
        return new ReserveSubmissionDto(mapper.Map<ReserveTransactionDto>(submission.Transaction), submission.Warnings);
    }
}

// ---------------------------------------------------------------- PUT /api/claims/{id}/reserves/{reserveId}

/// <summary>
/// Assessment 3.3.3: change a component's amount. Takes the new target amount and records an Adjust
/// transaction for the difference, re-checking authority on that difference.
/// </summary>
public sealed record UpdateReserveAmountCommand(Guid ClaimId, Guid ReserveComponentId, decimal NewAmount, string ChangeReason)
    : IRequest<ReserveSubmissionDto>;

public sealed class UpdateReserveAmountValidator : AbstractValidator<UpdateReserveAmountCommand>
{
    public UpdateReserveAmountValidator()
    {
        RuleFor(c => c.ChangeReason).NotEmpty().WithMessage("A change reason is required.").MaximumLength(500);
        RuleFor(c => c.NewAmount).Must(a => Math.Abs(a) < 1_000_000_000_000m).OverridePropertyName("ReserveAmount").WithMessage("Reserve amount is out of range.");
    }
}

internal sealed class UpdateReserveAmountHandler(IClaimRepository claims, IUnitOfWork unitOfWork, ICurrentUser user, TimeProvider clock, IMapper mapper)
    : IRequestHandler<UpdateReserveAmountCommand, ReserveSubmissionDto>
{
    public async Task<ReserveSubmissionDto> Handle(UpdateReserveAmountCommand command, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(command.ClaimId, ct);
        var submission = claim.SetReserveAmount(command.ReserveComponentId, command.NewAmount, command.ChangeReason,
            user.RequireUserId(), clock.GetUtcNow());

        await unitOfWork.SaveChangesAsync(ct);
        return new ReserveSubmissionDto(mapper.Map<ReserveTransactionDto>(submission.Transaction), submission.Warnings);
    }
}

// ---------------------------------------------------------------- approve / reject / retract / retry posting

public sealed record ApproveReserveCommand(Guid ClaimId, Guid TransactionId) : IRequest<ReserveTransactionDto>;

public sealed record RejectReserveCommand(Guid ClaimId, Guid TransactionId, string RejectionReason) : IRequest<ReserveTransactionDto>;

public sealed record RetractReserveCommand(Guid ClaimId, Guid TransactionId) : IRequest<ReserveTransactionDto>;

public sealed record RetryReservePostingCommand(Guid ClaimId, Guid TransactionId) : IRequest<ReserveTransactionDto>;

public sealed class RejectReserveValidator : AbstractValidator<RejectReserveCommand>
{
    public RejectReserveValidator() =>
        RuleFor(c => c.RejectionReason).NotEmpty().WithMessage("A rejection reason is required.").MaximumLength(2000);
}

internal sealed class ReserveDecisionHandlers(IClaimRepository claims, IUnitOfWork unitOfWork, ICurrentUser user, TimeProvider clock, IMapper mapper)
    : IRequestHandler<ApproveReserveCommand, ReserveTransactionDto>,
      IRequestHandler<RejectReserveCommand, ReserveTransactionDto>,
      IRequestHandler<RetractReserveCommand, ReserveTransactionDto>,
      IRequestHandler<RetryReservePostingCommand, ReserveTransactionDto>
{
    public Task<ReserveTransactionDto> Handle(ApproveReserveCommand c, CancellationToken ct) =>
        Run(c.ClaimId, claim => claim.ApproveReserve(c.TransactionId, user.RequireUserId(), user.Role, clock.GetUtcNow()), ct);

    public Task<ReserveTransactionDto> Handle(RejectReserveCommand c, CancellationToken ct) =>
        Run(c.ClaimId, claim => claim.RejectReserve(c.TransactionId, user.RequireUserId(), user.Role, c.RejectionReason, clock.GetUtcNow()), ct);

    public Task<ReserveTransactionDto> Handle(RetractReserveCommand c, CancellationToken ct) =>
        Run(c.ClaimId, claim => claim.RetractReserve(c.TransactionId, user.RequireUserId(), clock.GetUtcNow()), ct);

    public Task<ReserveTransactionDto> Handle(RetryReservePostingCommand c, CancellationToken ct) =>
        Run(c.ClaimId, claim => claim.RetryReservePosting(c.TransactionId, clock.GetUtcNow()), ct);

    private async Task<ReserveTransactionDto> Run(Guid claimId, Func<Claim, ReserveHistory> action, CancellationToken ct)
    {
        var claim = await claims.LoadAsync(claimId, ct);
        var transaction = action(claim);
        await unitOfWork.SaveChangesAsync(ct);
        return mapper.Map<ReserveTransactionDto>(transaction);
    }
}

// ---------------------------------------------------------------- GET /api/claims/{id}/reserves

public sealed record GetClaimReservesQuery(Guid ClaimId) : IRequest<ClaimReservesDto>;

internal sealed class GetClaimReservesHandler(IReadStore store, IMapper mapper) : IRequestHandler<GetClaimReservesQuery, ClaimReservesDto>
{
    public async Task<ClaimReservesDto> Handle(GetClaimReservesQuery request, CancellationToken ct)
    {
        var claim = await store.FirstOrDefaultAsync(
                store.Query<Claim>().Where(c => c.Id == request.ClaimId).Select(c => new { c.Id, c.ReserveLimitOverride }), ct)
            ?? throw new NotFoundException(nameof(Claim), request.ClaimId);

        var components = await store.ToListAsync(
            store.Query<ClaimReserveComponent>().Where(c => c.ClaimId == request.ClaimId).OrderBy(c => c.Component)
                .ProjectTo<ReserveComponentSummaryDto>(mapper.ConfigurationProvider), ct);

        var transactions = await store.ToListAsync(
            store.Query<ReserveHistory>().Where(h => h.ClaimId == request.ClaimId)
                .OrderByDescending(h => h.CreatedAt).ThenByDescending(h => h.ChangeSequence)
                .ProjectTo<ReserveTransactionDto>(mapper.ConfigurationProvider), ct);

        var names = await UserNames.LoadAsync(store,
            transactions.SelectMany(t => new[] { t.SubmittedByUserId, t.ApprovedByUserId, t.RejectedByUserId }), ct);

        var named = transactions.Select(t => t with
        {
            SubmittedByName = Name(names, t.SubmittedByUserId),
            ApprovedByName = Name(names, t.ApprovedByUserId),
            RejectedByName = Name(names, t.RejectedByUserId)
        }).ToList();

        return new ClaimReservesDto(
            components,
            components.Sum(c => c.CurrentAmount),
            components.Sum(c => c.PendingAmount),
            claim.ReserveLimitOverride,
            named);
    }

    private static string? Name(Dictionary<Guid, string> names, Guid? id) => id is { } value ? names.GetValueOrDefault(value) : null;
}
