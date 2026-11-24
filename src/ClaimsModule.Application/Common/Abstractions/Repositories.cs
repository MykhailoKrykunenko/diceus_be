using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Application.Common.Abstractions;

/// <summary>Write-side access to the claim aggregate. Reads for screens go through <see cref="IReadStore"/>.</summary>
public interface IClaimRepository
{
    /// <summary>Loads the whole aggregate (loss event, policy, parties, risk objects, issues, reserves with history) for a change.</summary>
    Task<Claim?> GetForUpdateAsync(Guid claimId, CancellationToken cancellationToken = default);

    /// <summary>Starts tracking a new claim; its key is assigned immediately.</summary>
    void Add(Claim claim);
}

public interface IPolicyRepository
{
    Task<Policy?> GetAsync(Guid policyId, CancellationToken cancellationToken = default);
}

public interface ICauseOfLossCodeRepository
{
    Task<bool> IsActiveAsync(string code, CancellationToken cancellationToken = default);
}

public interface IClaimStatusTransitionRepository
{
    Task<IReadOnlyCollection<ClaimStatusTransition>> GetAllAsync(CancellationToken cancellationToken = default);
}

public interface IUserRepository
{
    Task<User?> GetActiveAsync(Guid userId, CancellationToken cancellationToken = default);
}

/// <summary>Snapshot the GL job needs. Posting status is moved by conditional updates, not by loading the aggregate.</summary>
public sealed record PostingCandidate(
    Guid ReserveHistoryId,
    Guid ClaimId,
    ReserveComponentType Component,
    decimal Amount,
    string IdempotencyKey,
    ReserveApprovalStatus ApprovalStatus,
    GlPostingStatus PostingStatus);

/// <summary>
/// Used by the GL posting job (spec 12.1). The Try* methods are single conditional UPDATEs, so two
/// concurrent runs of the same job cannot both post: only one sees a row change.
/// </summary>
public interface IReservePostingStore
{
    Task<PostingCandidate?> GetAsync(Guid reserveHistoryId, CancellationToken cancellationToken = default);

    Task<bool> TryMarkPostedAsync(Guid reserveHistoryId, string jobId, DateTimeOffset now, CancellationToken cancellationToken = default);

    Task<bool> TryMarkFailedAsync(Guid reserveHistoryId, string jobId, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>Idempotency-Key storage (spec 10). Used by the API middleware.</summary>
public interface IIdempotencyStore
{
    Task<IdempotencyRecord?> FindAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>Inserts the in-progress marker. Returns false if another request inserted the same key first.</summary>
    Task<bool> TryStartAsync(IdempotencyRecord record, CancellationToken cancellationToken = default);

    Task CompleteAsync(IdempotencyRecord record, int statusCode, string? responseBody, DateTimeOffset now, CancellationToken cancellationToken = default);

    Task AbandonAsync(IdempotencyRecord record, CancellationToken cancellationToken = default);
}
