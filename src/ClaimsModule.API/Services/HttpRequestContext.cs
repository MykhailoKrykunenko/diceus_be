using System.Security.Claims;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.API.Services;

/// <summary>
/// Resolves user, tenant and correlation id from the current HTTP request.
/// The user comes from the (mock) JWT; the tenant from the "org" claim, falling back to
/// Tenancy:DefaultOrganisationId in configuration (no GUIDs hard-coded in application logic).
/// </summary>
public sealed class HttpRequestContext(IHttpContextAccessor accessor, IConfiguration configuration)
    : ICurrentUser, ICurrentTenant, ICorrelationContext
{
    public const string CorrelationHeader = "X-Correlation-Id";

    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? UserId =>
        Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? Principal?.FindFirstValue("sub"), out var id)
            ? id
            : null;

    public UserRole? Role =>
        Enum.TryParse<UserRole>(Principal?.FindFirstValue(ClaimTypes.Role), ignoreCase: true, out var role) ? role : null;

    public Guid OrganisationId =>
        Guid.TryParse(Principal?.FindFirstValue("org"), out var org)
            ? org
            : configuration.GetValue<Guid>("Tenancy:DefaultOrganisationId");

    public Guid? CorrelationId =>
        Guid.TryParse(accessor.HttpContext?.Request.Headers[CorrelationHeader].FirstOrDefault(), out var id)
            ? id
            : null;
}
