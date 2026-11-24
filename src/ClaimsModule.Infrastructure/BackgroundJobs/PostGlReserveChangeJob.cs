using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Enums;
using Hangfire;
using Hangfire.Server;
using Microsoft.Extensions.Logging;

namespace ClaimsModule.Infrastructure.BackgroundJobs;

/// <summary>
/// Simulated General Ledger posting for one effective reserve transaction (spec 6.5, 12.1).
/// </summary>
/// <remarks>
/// Idempotency: the job is keyed by Reserve:{ReserveComponentId}:Change:{ChangeSequence}. Inside one
/// transaction it first moves PostingStatus to Posted with a conditional UPDATE (only from Pending or
/// Failed); only the run that actually changed the row writes the GL_POSTING_SIMULATED audit entry.
/// A duplicate or concurrent run finds nothing to update and exits, so re-running never duplicates
/// the audit trail. If the job throws, the transaction rolls back both the status and the audit row.
/// </remarks>
public sealed class PostGlReserveChangeJob(
    IReservePostingStore postings,
    IAuditLogService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<PostGlReserveChangeJob> logger)
{
    public const int RetryAttempts = 5;

    [AutomaticRetry(Attempts = RetryAttempts, OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    [JobDisplayName("GL posting {3}")]
    public async Task ExecuteAsync(
        Guid organisationId, Guid reserveHistoryId, Guid claimId, string idempotencyKey,
        PerformContext? context, CancellationToken cancellationToken)
    {
        var jobId = context?.BackgroundJob.Id ?? "inline";
        using var scope = AmbientContext.Begin(organisationId);

        try
        {
            await PostAsync(reserveHistoryId, claimId, idempotencyKey, jobId, cancellationToken);
        }
        catch (Exception ex) when (IsLastAttempt(context))
        {
            logger.LogError(ex, "GL posting {IdempotencyKey} failed after all retries", idempotencyKey);
            await MarkFailedAsync(reserveHistoryId, claimId, idempotencyKey, jobId, ex, cancellationToken);
        }
    }

    private async Task PostAsync(Guid reserveHistoryId, Guid claimId, string idempotencyKey, string jobId, CancellationToken ct)
    {
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var candidate = await postings.GetAsync(reserveHistoryId, token);
            if (candidate is null || candidate.ClaimId != claimId || candidate.IdempotencyKey != idempotencyKey)
            {
                logger.LogWarning("GL posting {IdempotencyKey} does not match a reserve transaction; skipped", idempotencyKey);
                return false;
            }

            if (candidate.PostingStatus == GlPostingStatus.Posted)
            {
                logger.LogInformation("GL posting {IdempotencyKey} already posted; nothing to do", idempotencyKey);
                return false;
            }

            if (!await postings.TryMarkPostedAsync(reserveHistoryId, jobId, clock.GetUtcNow(), token))
            {
                // Not effective, cancelled, or another run posted it a moment ago.
                return false;
            }

            audit.Record(
                claimId,
                AuditEventTypes.GlPostingSimulated,
                $"GL posting simulated: Dr Change in Outstanding Reserves / Cr Outstanding Loss Reserves, Amount = {candidate.Amount:N2}.",
                newValue: new
                {
                    IdempotencyKey = idempotencyKey,
                    Component = candidate.Component.ToString(),
                    Debit = "Change in Outstanding Reserves",
                    Credit = "Outstanding Loss Reserves",
                    candidate.Amount,
                    JobId = jobId
                },
                relatedEntityId: reserveHistoryId,
                relatedEntityType: "ReserveHistory");

            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);
    }

    private async Task MarkFailedAsync(Guid reserveHistoryId, Guid claimId, string idempotencyKey, string jobId, Exception error, CancellationToken ct)
    {
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            if (!await postings.TryMarkFailedAsync(reserveHistoryId, jobId, clock.GetUtcNow(), token))
            {
                return false;
            }

            audit.Record(claimId, AuditEventTypes.GlPostingFailed,
                $"GL posting failed after {RetryAttempts} retries: {error.Message}",
                newValue: new { IdempotencyKey = idempotencyKey, Reason = error.Message, JobId = jobId },
                relatedEntityId: reserveHistoryId, relatedEntityType: "ReserveHistory");

            await unitOfWork.SaveChangesAsync(token);
            return true;
        }, ct);
    }

    private static bool IsLastAttempt(PerformContext? context) =>
        context is not null && context.GetJobParameter<int>("RetryCount") >= RetryAttempts;
}
