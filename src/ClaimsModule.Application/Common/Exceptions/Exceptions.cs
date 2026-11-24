namespace ClaimsModule.Application.Common.Exceptions;

/// <summary>Mapped to HTTP 404.</summary>
public sealed class NotFoundException(string entity, object key)
    : Exception($"{entity} '{key}' was not found.");

/// <summary>Optimistic concurrency conflict (RowVer changed). Mapped to HTTP 409.</summary>
public sealed class ConcurrencyConflictException(Exception inner)
    : Exception("The record was changed by someone else. Reload it and try again.", inner);

/// <summary>Caller is not identified (no user in the token). Mapped to HTTP 401.</summary>
public sealed class UnauthenticatedException() : Exception("A signed-in user is required for this action.");
