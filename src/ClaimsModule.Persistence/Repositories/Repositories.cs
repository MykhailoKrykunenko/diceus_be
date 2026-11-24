using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClaimsModule.Persistence.Repositories;

internal sealed class ClaimRepository(ClaimsDbContext db) : IClaimRepository
{
    public Task<Claim?> GetForUpdateAsync(Guid claimId, CancellationToken cancellationToken = default) =>
        db.Claims
            .Include(c => c.LossEvent)
            .Include(c => c.Policy)
            .Include(c => c.Parties)
            .Include(c => c.RiskObjects)
            .Include(c => c.ValidationIssues)
            .Include(c => c.ReserveComponents).ThenInclude(r => r.History)
            .AsSplitQuery()
            .SingleOrDefaultAsync(c => c.Id == claimId, cancellationToken);

    public void Add(Claim claim) => db.Claims.Add(claim);
}

internal sealed class PolicyRepository(ClaimsDbContext db) : IPolicyRepository
{
    public Task<Policy?> GetAsync(Guid policyId, CancellationToken cancellationToken = default) =>
        db.Policies.SingleOrDefaultAsync(p => p.Id == policyId, cancellationToken);
}

internal sealed class CauseOfLossCodeRepository(ClaimsDbContext db) : ICauseOfLossCodeRepository
{
    public Task<bool> IsActiveAsync(string code, CancellationToken cancellationToken = default) =>
        db.CauseOfLossCodes.AsNoTracking().AnyAsync(c => c.Code == code && c.IsActive, cancellationToken);
}

internal sealed class ClaimStatusTransitionRepository(ClaimsDbContext db) : IClaimStatusTransitionRepository
{
    public async Task<IReadOnlyCollection<ClaimStatusTransition>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await db.ClaimStatusTransitions.AsNoTracking().OrderBy(t => t.SortOrder).ToListAsync(cancellationToken);
}

internal sealed class UserRepository(ClaimsDbContext db) : IUserRepository
{
    public Task<User?> GetActiveAsync(Guid userId, CancellationToken cancellationToken = default) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId && u.IsActive, cancellationToken);
}

internal sealed class ReservePostingStore(ClaimsDbContext db) : IReservePostingStore
{
    private static readonly ReserveApprovalStatus[] Effective = [ReserveApprovalStatus.AutoApproved, ReserveApprovalStatus.Approved];
    private static readonly GlPostingStatus[] Postable = [GlPostingStatus.Pending, GlPostingStatus.Failed];

    public Task<PostingCandidate?> GetAsync(Guid reserveHistoryId, CancellationToken cancellationToken = default) =>
        db.ReserveHistory.AsNoTracking()
            .Where(h => h.Id == reserveHistoryId)
            .Select(h => new PostingCandidate(h.Id, h.ClaimId, h.ReserveComponent.Component, h.Amount, h.IdempotencyKey,
                h.ApprovalStatus, h.PostingStatus))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> TryMarkPostedAsync(Guid reserveHistoryId, string jobId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        await db.ReserveHistory
            .Where(h => h.Id == reserveHistoryId && Effective.Contains(h.ApprovalStatus) && Postable.Contains(h.PostingStatus))
            .ExecuteUpdateAsync(s => s
                .SetProperty(h => h.PostingStatus, GlPostingStatus.Posted)
                .SetProperty(h => h.PostingJobId, jobId)
                .SetProperty(h => h.PostedAt, now)
                .SetProperty(h => h.UpdatedAt, now), cancellationToken) == 1;

    public async Task<bool> TryMarkFailedAsync(Guid reserveHistoryId, string jobId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        await db.ReserveHistory
            .Where(h => h.Id == reserveHistoryId && h.PostingStatus == GlPostingStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(h => h.PostingStatus, GlPostingStatus.Failed)
                .SetProperty(h => h.PostingJobId, jobId)
                .SetProperty(h => h.UpdatedAt, now), cancellationToken) == 1;
}

internal sealed class IdempotencyStore(ClaimsDbContext db) : IIdempotencyStore
{
    public Task<IdempotencyRecord?> FindAsync(string key, CancellationToken cancellationToken = default) =>
        db.IdempotencyRecords.AsNoTracking().SingleOrDefaultAsync(r => r.IdempotencyKey == key, cancellationToken);

    public async Task<bool> TryStartAsync(IdempotencyRecord record, CancellationToken cancellationToken = default)
    {
        db.IdempotencyRecords.Add(record);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException)
        {
            // Unique (OrganisationId, IdempotencyKey): another request with this key got there first.
            db.Entry(record).State = EntityState.Detached;
            return false;
        }
    }

    public async Task CompleteAsync(IdempotencyRecord record, int statusCode, string? responseBody, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        // Written with a direct UPDATE so it never picks up unrelated changes left in the tracker by a failed handler.
        await db.IdempotencyRecords.Where(r => r.Id == record.Id).ExecuteUpdateAsync(s => s
            .SetProperty(r => r.ResponseStatusCode, statusCode)
            .SetProperty(r => r.ResponseBody, responseBody)
            .SetProperty(r => r.CompletedAt, now), cancellationToken);
    }

    public Task AbandonAsync(IdempotencyRecord record, CancellationToken cancellationToken = default) =>
        db.IdempotencyRecords.Where(r => r.Id == record.Id).ExecuteDeleteAsync(cancellationToken);
}
