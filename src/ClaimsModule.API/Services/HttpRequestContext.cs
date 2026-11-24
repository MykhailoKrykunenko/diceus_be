using System.Security.Claims;
using ClaimsModule.API.Auth;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.API.Services;

/// <summary>
/// Resolves user, tenant and correlation id for the current request. Inside a background job the
/// <see cref="AmbientContext"/> scope wins. Otherwise the user comes from the (mock) JWT and the tenant
/// from its "org" claim, falling back to Tenancy:DefaultOrganisationId (no GUIDs hard-coded in logic).
/// </summary>
public sealed class HttpRequestContext(IHttpContextAccessor accessor, IConfiguration configuration)
    : ICurrentUser, ICurrentTenant, ICorrelationContext
{
    public const string CorrelationHeader = "X-Correlation-Id";

    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId
    {
        get
        {
            if (AmbientContext.IsActive)
            {
                return AmbientContext.UserId;
            }

            var value = Principal?.FindFirstValue(JwtClaims.Subject);
            return Guid.TryParse(value, out var id) ? id : null;
        }
    }

    public UserRole? Role =>
        !AmbientContext.IsActive && Enum.TryParse<UserRole>(Principal?.FindFirstValue(JwtClaims.Role), ignoreCase: true, out var role)
            ? role
            : null;

    public Guid OrganisationId =>
        AmbientContext.OrganisationId
        ?? (Guid.TryParse(Principal?.FindFirstValue(JwtClaims.Organisation), out var org)
            ? org
            : configuration.GetValue<Guid>("Tenancy:DefaultOrganisationId"));

    public Guid? CorrelationId =>
        Guid.TryParse(accessor.HttpContext?.Request.Headers[CorrelationHeader].FirstOrDefault(), out var id) ? id : null;
}
