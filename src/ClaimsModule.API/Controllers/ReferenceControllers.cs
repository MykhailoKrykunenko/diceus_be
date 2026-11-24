using ClaimsModule.API.Auth;
using ClaimsModule.Application.Common.Exceptions;
using ClaimsModule.Application.Features.Reference;
using ClaimsModule.Application.Features.Users;
using ClaimsModule.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClaimsModule.API.Controllers;

/// <summary>Reference data (spec 10.3).</summary>
[ApiController]
[Authorize]
[Route("api/reference")]
[Produces("application/json")]
public sealed class ReferenceController(ISender mediator) : ControllerBase
{
    [HttpGet("cause-of-loss-codes")]
    public Task<IReadOnlyList<CauseOfLossCodeDto>> CauseOfLossCodes([FromQuery] PerilCategory? perilCategory, CancellationToken ct) =>
        mediator.Send(new ListCauseOfLossCodesQuery(perilCategory), ct);

    [HttpGet("claim-statuses")]
    public Task<IReadOnlyList<ClaimStatusDto>> ClaimStatuses(CancellationToken ct) => mediator.Send(new ListClaimStatusesQuery(), ct);
}

/// <summary>Simulated policy lookup (spec 5.5, 10.3; assessment 3.3.2).</summary>
[ApiController]
[Authorize]
[Route("api/policies")]
[Produces("application/json")]
public sealed class PoliciesController(ISender mediator) : ControllerBase
{
    /// <summary>Search by policy number or client name.</summary>
    [HttpGet("search")]
    public Task<IReadOnlyList<PolicyDto>> Search([FromQuery] string? q, [FromQuery] int? take, CancellationToken ct) =>
        mediator.Send(new SearchPoliciesQuery(q, take), ct);

    [HttpGet("{id:guid}/coverage")]
    public Task<PolicyCoverageDto> Coverage(Guid id, CancellationToken ct) => mediator.Send(new GetPolicyCoverageQuery(id), ct);
}

/// <summary>
/// Mock sign-in (spec 3: "a mock authentication service is acceptable"). Lists the seeded users and
/// issues a signed JWT for one of them; the UI uses this for its role switcher.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController(ISender mediator, MockTokenService tokens) : ControllerBase
{
    [HttpGet("users")]
    public Task<IReadOnlyList<UserDto>> Users(CancellationToken ct) => mediator.Send(new ListUsersQuery(), ct);

    [HttpPost("token")]
    public async Task<TokenResponse> Token(TokenRequest request, CancellationToken ct)
    {
        var users = await mediator.Send(new ListUsersQuery(), ct);
        var user = users.FirstOrDefault(u => u.Id == request.UserId
                || string.Equals(u.UserName, request.UserName, StringComparison.OrdinalIgnoreCase))
            ?? throw new NotFoundException("User", request.UserName ?? request.UserId?.ToString() ?? "");

        var (token, expires) = tokens.Issue(user);
        return new TokenResponse(token, expires, user);
    }
}

public sealed record TokenRequest(Guid? UserId, string? UserName);

public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt, UserDto User);
