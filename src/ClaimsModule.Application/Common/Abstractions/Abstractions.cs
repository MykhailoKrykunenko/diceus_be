using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Application.Common.Abstractions;

/// <summary>Tenant of the current request or job. Drives the global query filter and OrganisationId stamping.</summary>
public interface ICurrentTenant
{
    Guid OrganisationId { get; }
}

/// <summary>Caller identity (mock JWT). Null UserId means a system actor such as a Hangfire job.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }
    UserRole? Role { get; }
}

/// <summary>Correlation id of the current HTTP request, copied into every audit row (spec 14.2).</summary>
public interface ICorrelationContext
{
    Guid? CorrelationId { get; }
}

/// <summary>Coordinates one business transaction across repositories.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="work"/> inside one database transaction (with the SQL Server retry strategy)
    /// and commits only if it completes. Needed when raw SQL (claim number counter) and EF changes
    /// must commit or roll back together.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);
}

/// <summary>Atomic, gap-free claim number allocation (spec 5.3, BR-C-04).</summary>
public interface IClaimNumberGenerator
{
    /// <summary>Allocates the next CLM-{YYYY}-{0000000}. Must be called inside <see cref="IUnitOfWork.ExecuteInTransactionAsync{T}"/>.</summary>
    Task<string> NextAsync(Guid organisationId, int year, CancellationToken cancellationToken = default);
}
