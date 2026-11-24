using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Application.Common.Exceptions;

namespace ClaimsModule.Application.Common;

public static class CurrentUserExtensions
{
    /// <summary>The caller's user id, or 401 when the request is anonymous.</summary>
    public static Guid RequireUserId(this ICurrentUser user) => user.UserId ?? throw new UnauthenticatedException();
}
