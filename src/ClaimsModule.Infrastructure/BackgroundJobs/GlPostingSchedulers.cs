using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Entities;
using Hangfire;
using Microsoft.Extensions.Logging;

namespace ClaimsModule.Infrastructure.BackgroundJobs;

/// <summary>
/// Enqueues <see cref="PostGlReserveChangeJob"/> with BackgroundJob.Enqueue semantics, but only after the
/// unit of work commits: the job must never run for a transaction that was rolled back, and the
/// idempotency key is a computed column that exists only once the row is saved.
/// </summary>
internal sealed class HangfireGlPostingScheduler(IPostCommitActions postCommit, IBackgroundJobClient jobs) : IGlPostingScheduler
{
    public void Schedule(ReserveHistory transaction) =>
        postCommit.Enqueue(_ =>
        {
            jobs.Enqueue<PostGlReserveChangeJob>(job => job.ExecuteAsync(
                transaction.OrganisationId,
                transaction.Id,
                transaction.ClaimId,
                transaction.IdempotencyKey,
                null,
                CancellationToken.None));
            return Task.CompletedTask;
        });
}

/// <summary>Used when background jobs are switched off (tests, tooling). Postings stay Pending.</summary>
internal sealed class DisabledGlPostingScheduler(ILogger<DisabledGlPostingScheduler> logger) : IGlPostingScheduler
{
    public void Schedule(ReserveHistory transaction) =>
        logger.LogInformation("Background jobs are disabled; GL posting for reserve transaction {Id} was not queued", transaction.Id);
}
