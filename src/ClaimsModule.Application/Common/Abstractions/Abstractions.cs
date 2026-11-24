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
    /// <summary>Publishes pending domain events (their handlers write audit rows in the same save), then saves.</summary>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="work"/> inside one database transaction (with the SQL Server retry strategy)
    /// and commits only if it completes. Needed when raw SQL (claim number counter) and EF changes
    /// must commit or roll back together. Post-commit actions run after the commit.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);
}

/// <summary>
/// Work that must only happen once data is committed, such as enqueuing a Hangfire job for a row
/// that would not exist if the transaction rolled back.
/// </summary>
public interface IPostCommitActions
{
    void Enqueue(Func<CancellationToken, Task> action);
}

/// <summary>Atomic, gap-free claim number allocation (spec 5.3, BR-C-04).</summary>
public interface IClaimNumberGenerator
{
    /// <summary>Allocates the next CLM-{YYYY}-{0000000}. Must be called inside <see cref="IUnitOfWork.ExecuteInTransactionAsync{T}"/>.</summary>
    Task<string> NextAsync(Guid organisationId, int year, CancellationToken cancellationToken = default);
}

/// <summary>
/// The only way to write ClaimAuditLog (spec 14.2). Rows join the current unit of work, so an audit
/// entry commits or rolls back together with the change it describes.
/// </summary>
public interface IAuditLogService
{
    void Record(
        Guid claimId,
        string eventType,
        string description,
        object? oldValue = null,
        object? newValue = null,
        Guid? relatedEntityId = null,
        string? relatedEntityType = null);
}

/// <summary>Queues the simulated GL posting for an effective reserve transaction (spec 6.5, 12.1).</summary>
public interface IGlPostingScheduler
{
    /// <summary>Enqueues after commit; the job reads the idempotency key the database derived.</summary>
    void Schedule(Domain.Entities.ReserveHistory transaction);
}
