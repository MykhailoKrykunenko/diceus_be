using AutoMapper;
using AutoMapper.QueryableExtensions;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Application.Common.Exceptions;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using MediatR;

namespace ClaimsModule.Application.Features.Reference;

public sealed record CauseOfLossCodeDto(Guid Id, string Code, string Name, PerilCategory PerilCategory, string? Description, int SortOrder);

public sealed record ClaimStatusDto(ClaimStatus Status, IReadOnlyList<ClaimStatusTransitionDto> AllowedTransitions);

public sealed record ClaimStatusTransitionDto(ClaimStatus ToStatus, UserRole? RequiredRole, bool RequiresReason, string? GuardCode, string? Description);

public sealed record PolicyDto(
    Guid Id, string PolicyNumber, string ClientName, DateOnly EffectiveDate, DateOnly ExpirationDate,
    PolicyStatus Status, IReadOnlyList<string> CoverageTypes);

public sealed record PolicyCoverageDto(Guid PolicyId, string PolicyNumber, IReadOnlyList<string> CoverageTypes, DateOnly EffectiveDate, DateOnly ExpirationDate);

// ---------------------------------------------------------------- GET /api/reference/cause-of-loss-codes

public sealed record ListCauseOfLossCodesQuery(PerilCategory? PerilCategory) : IRequest<IReadOnlyList<CauseOfLossCodeDto>>;

internal sealed class ListCauseOfLossCodesHandler(IReadStore store, IMapper mapper)
    : IRequestHandler<ListCauseOfLossCodesQuery, IReadOnlyList<CauseOfLossCodeDto>>
{
    public async Task<IReadOnlyList<CauseOfLossCodeDto>> Handle(ListCauseOfLossCodesQuery request, CancellationToken ct)
    {
        var query = store.Query<CauseOfLossCode>().Where(c => c.IsActive);
        if (request.PerilCategory is { } category)
        {
            query = query.Where(c => c.PerilCategory == category);
        }

        return await store.ToListAsync(
            query.OrderBy(c => c.SortOrder).ThenBy(c => c.Code).ProjectTo<CauseOfLossCodeDto>(mapper.ConfigurationProvider), ct);
    }
}

// ---------------------------------------------------------------- GET /api/reference/claim-statuses

public sealed record ListClaimStatusesQuery : IRequest<IReadOnlyList<ClaimStatusDto>>;

internal sealed class ListClaimStatusesHandler(IClaimStatusTransitionRepository transitions)
    : IRequestHandler<ListClaimStatusesQuery, IReadOnlyList<ClaimStatusDto>>
{
    public async Task<IReadOnlyList<ClaimStatusDto>> Handle(ListClaimStatusesQuery request, CancellationToken ct)
    {
        var all = await transitions.GetAllAsync(ct);
        return Enum.GetValues<ClaimStatus>()
            .Select(status => new ClaimStatusDto(
                status,
                all.Where(t => t.FromStatus == status)
                    .OrderBy(t => t.SortOrder)
                    .Select(t => new ClaimStatusTransitionDto(t.ToStatus, t.RequiredRole, t.RequiresReason, t.GuardCode, t.Description))
                    .ToList()))
            .ToList();
    }
}

// ---------------------------------------------------------------- GET /api/policies/search

public sealed record SearchPoliciesQuery(string? Q, int? Take) : IRequest<IReadOnlyList<PolicyDto>>;

internal sealed class SearchPoliciesHandler(IReadStore store, IMapper mapper)
    : IRequestHandler<SearchPoliciesQuery, IReadOnlyList<PolicyDto>>
{
    public async Task<IReadOnlyList<PolicyDto>> Handle(SearchPoliciesQuery request, CancellationToken ct)
    {
        var query = store.Query<Policy>();
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var term = request.Q.Trim();
            query = query.Where(p => p.PolicyNumber.Contains(term) || p.ClientName.Contains(term));
        }

        return await store.ToListAsync(
            query.OrderBy(p => p.PolicyNumber).Take(Math.Clamp(request.Take ?? 20, 1, 50))
                .ProjectTo<PolicyDto>(mapper.ConfigurationProvider), ct);
    }
}

// ---------------------------------------------------------------- GET /api/policies/{id}/coverage

public sealed record GetPolicyCoverageQuery(Guid PolicyId) : IRequest<PolicyCoverageDto>;

internal sealed class GetPolicyCoverageHandler(IReadStore store) : IRequestHandler<GetPolicyCoverageQuery, PolicyCoverageDto>
{
    public async Task<PolicyCoverageDto> Handle(GetPolicyCoverageQuery request, CancellationToken ct)
    {
        var policy = await store.FirstOrDefaultAsync(store.Query<Policy>().Where(p => p.Id == request.PolicyId), ct)
            ?? throw new NotFoundException(nameof(Policy), request.PolicyId);
        return new PolicyCoverageDto(policy.Id, policy.PolicyNumber, policy.CoverageTypes, policy.EffectiveDate, policy.ExpirationDate);
    }
}
