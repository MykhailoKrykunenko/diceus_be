using AutoMapper;
using AutoMapper.QueryableExtensions;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Application.Common.Exceptions;
using ClaimsModule.Application.Common.Models;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using FluentValidation;
using MediatR;

namespace ClaimsModule.Application.Features.Claims;

// ---------------------------------------------------------------- GET /api/claims

public sealed record ListClaimsQuery : IRequest<PagedResult<ClaimListItemDto>>
{
    public IReadOnlyList<ClaimStatus>? Status { get; init; }
    public DateTimeOffset? DateFrom { get; init; }
    public DateTimeOffset? DateTo { get; init; }
    public Guid? AssignedHandlerId { get; init; }

    /// <summary>Free-text handler search (dashboard filter in spec 11.1).</summary>
    public string? Handler { get; init; }

    public string? CauseOfLossCode { get; init; }
    public Guid? PolicyId { get; init; }

    /// <summary>Part of the claim number, client name or policy number.</summary>
    public string? Search { get; init; }

    public int? Page { get; init; }
    public int? PageSize { get; init; }
}

public sealed class ListClaimsValidator : AbstractValidator<ListClaimsQuery>
{
    public ListClaimsValidator()
    {
        RuleFor(q => q.DateTo).GreaterThanOrEqualTo(q => q.DateFrom)
            .When(q => q.DateFrom is not null && q.DateTo is not null)
            .WithMessage("dateTo must not be before dateFrom.");
        RuleForEach(q => q.Status).IsInEnum();
        RuleFor(q => q.Search).MaximumLength(100);
    }
}

internal sealed class ListClaimsHandler(IReadStore store, IMapper mapper)
    : IRequestHandler<ListClaimsQuery, PagedResult<ClaimListItemDto>>
{
    public async Task<PagedResult<ClaimListItemDto>> Handle(ListClaimsQuery request, CancellationToken ct)
    {
        var (page, pageSize) = Paging.Normalise(request.Page, request.PageSize);
        var query = store.Query<Claim>();

        if (request.Status is { Count: > 0 } statuses)
        {
            query = query.Where(c => statuses.Contains(c.Status));
        }

        if (request.DateFrom is { } from)
        {
            query = query.Where(c => c.LossEvent.LossDate >= from);
        }

        if (request.DateTo is { } to)
        {
            query = query.Where(c => c.LossEvent.LossDate <= to);
        }

        if (request.AssignedHandlerId is { } handlerId)
        {
            query = query.Where(c => c.AssignedHandlerId == handlerId);
        }

        if (!string.IsNullOrWhiteSpace(request.Handler))
        {
            var handler = request.Handler.Trim();
            query = query.Where(c => c.AssignedHandler != null &&
                (c.AssignedHandler.DisplayName.Contains(handler) || c.AssignedHandler.UserName.Contains(handler)));
        }

        if (!string.IsNullOrWhiteSpace(request.CauseOfLossCode))
        {
            query = query.Where(c => c.LossEvent.CauseOfLossCode == request.CauseOfLossCode);
        }

        if (request.PolicyId is { } policyId)
        {
            query = query.Where(c => c.PolicyId == policyId);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(c => c.ClaimNumber.Contains(term)
                || (c.ClientName != null && c.ClientName.Contains(term))
                || (c.PolicyNumber != null && c.PolicyNumber.Contains(term)));
        }

        var total = await store.CountAsync(query, ct);
        var items = await store.ToListAsync(
            query.OrderByDescending(c => c.ReportedDate).ThenByDescending(c => c.ClaimNumber)
                .Skip((page - 1) * pageSize).Take(pageSize)
                .ProjectTo<ClaimListItemDto>(mapper.ConfigurationProvider), ct);

        return new PagedResult<ClaimListItemDto>(items, page, pageSize, total);
    }
}

// ---------------------------------------------------------------- GET /api/claims/{id}

public sealed record GetClaimQuery(Guid ClaimId) : IRequest<ClaimDetailDto>;

internal sealed class GetClaimHandler(IReadStore store, IMapper mapper, IClaimStatusTransitionRepository transitions)
    : IRequestHandler<GetClaimQuery, ClaimDetailDto>
{
    private const int RecentAuditEntries = 10;

    public async Task<ClaimDetailDto> Handle(GetClaimQuery request, CancellationToken ct)
    {
        var claim = await store.FirstOrDefaultAsync(
                store.Query<Claim>().Where(c => c.Id == request.ClaimId).ProjectTo<ClaimDetailDto>(mapper.ConfigurationProvider), ct)
            ?? throw new NotFoundException(nameof(Claim), request.ClaimId);

        var all = await transitions.GetAllAsync(ct);
        claim.AllowedTransitions = all
            .Where(t => t.FromStatus == claim.Status && t.GuardCode != "AUTOMATIC")
            .OrderBy(t => t.SortOrder)
            .Select(t => t.ToStatus)
            .ToList();

        claim.RecentAudit = await AuditQueries.LoadPageAsync(store, mapper, request.ClaimId, 0, RecentAuditEntries, ct);
        return claim;
    }
}

// ---------------------------------------------------------------- GET /api/claims/{id}/audit

public sealed record GetClaimAuditLogQuery(Guid ClaimId, int? Page, int? PageSize) : IRequest<PagedResult<AuditEntryDto>>;

internal sealed class GetClaimAuditLogHandler(IReadStore store, IMapper mapper)
    : IRequestHandler<GetClaimAuditLogQuery, PagedResult<AuditEntryDto>>
{
    public async Task<PagedResult<AuditEntryDto>> Handle(GetClaimAuditLogQuery request, CancellationToken ct)
    {
        if (!await store.AnyAsync(store.Query<Claim>().Where(c => c.Id == request.ClaimId), ct))
        {
            throw new NotFoundException(nameof(Claim), request.ClaimId);
        }

        var (page, pageSize) = Paging.Normalise(request.Page, request.PageSize);
        var total = await store.CountAsync(store.Query<ClaimAuditLog>().Where(a => a.ClaimId == request.ClaimId), ct);
        var items = await AuditQueries.LoadPageAsync(store, mapper, request.ClaimId, (page - 1) * pageSize, pageSize, ct);
        return new PagedResult<AuditEntryDto>(items, page, pageSize, total);
    }
}

internal static class AuditQueries
{
    /// <summary>Newest first (spec 10.1), with the acting user's display name; null user means the system.</summary>
    public static async Task<IReadOnlyList<AuditEntryDto>> LoadPageAsync(
        IReadStore store, IMapper mapper, Guid claimId, int skip, int take, CancellationToken ct)
    {
        var entries = await store.ToListAsync(
            store.Query<ClaimAuditLog>()
                .Where(a => a.ClaimId == claimId)
                .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
                .Skip(skip).Take(take)
                .ProjectTo<AuditEntryDto>(mapper.ConfigurationProvider), ct);

        var names = await UserNames.LoadAsync(store, entries.Select(e => e.CreatedByUserId), ct);
        return entries.Select(e => e with { CreatedByName = e.CreatedByUserId is { } id ? names.GetValueOrDefault(id) : "System" }).ToList();
    }
}

internal static class UserNames
{
    public static async Task<Dictionary<Guid, string>> LoadAsync(IReadStore store, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var distinct = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (distinct.Count == 0)
        {
            return [];
        }

        var users = await store.ToListAsync(
            store.Query<User>().Where(u => distinct.Contains(u.Id)).Select(u => new { u.Id, u.DisplayName }), ct);
        return users.ToDictionary(u => u.Id, u => u.DisplayName);
    }
}
