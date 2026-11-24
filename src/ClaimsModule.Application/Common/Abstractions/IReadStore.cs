namespace ClaimsModule.Application.Common.Abstractions;

/// <summary>
/// Read side of CQRS. Query handlers compose LINQ (usually AutoMapper ProjectTo) over untracked sets
/// and execute it through this interface, so the Application layer needs no EF Core reference.
/// Global filters (tenant, soft delete) still apply.
/// </summary>
public interface IReadStore
{
    IQueryable<T> Query<T>() where T : class;

    Task<List<T>> ToListAsync<T>(IQueryable<T> query, CancellationToken cancellationToken = default);

    Task<T?> FirstOrDefaultAsync<T>(IQueryable<T> query, CancellationToken cancellationToken = default);

    Task<int> CountAsync<T>(IQueryable<T> query, CancellationToken cancellationToken = default);

    Task<bool> AnyAsync<T>(IQueryable<T> query, CancellationToken cancellationToken = default);
}
