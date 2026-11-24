using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Enums;
using Hangfire;
using Microsoft.Extensions.Logging;

namespace ClaimsModule.Infrastructure.BackgroundJobs;

/// <summary>
/// Spec 12.2: every 15 minutes, flag Draft and Open claims that have not been updated for 48 hours.
/// Only writes SLA_BREACH_DETECTED to the audit log; the status is never changed. A claim is flagged again
/// only if its last SLA_BREACH_DETECTED is at least 24 hours old.
/// </summary>
public sealed class SlaMonitoringJob(
    ISlaMonitoringStore store,
    IAuditLogService audit,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<SlaMonitoringJob> logger)
{
    public const string RecurringJobId = "sla-monitoring";
    public const string Schedule = "*/15 * * * *";
    public static readonly TimeSpan StaleAfter = TimeSpan.FromHours(48);
    public static readonly TimeSpan RepeatAfter = TimeSpan.FromHours(24);

    // Two servers must not scan at once, or both could flag the same claim.
    [DisableConcurrentExecution(timeoutInSeconds: 10 * 60)]
    [AutomaticRetry(Attempts = 0)]
    [JobDisplayName("SLA monitoring")]
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var stale = await store.FindStaleClaimsAsync(now - StaleAfter, now - RepeatAfter, cancellationToken);

        foreach (var tenant in stale.GroupBy(c => c.OrganisationId))
        {
            using var scope = AmbientContext.Begin(tenant.Key);
            foreach (var claim in tenant)
            {
                audit.Record(
                    claim.ClaimId,
                    AuditEventTypes.SlaBreachDetected,
                    "Claim has not been updated in 48 hours",
                    newValue: new
                    {
                        claim.Status,
                        claim.LastUpdatedAt,
                        HoursSinceUpdate = Math.Round((now - claim.LastUpdatedAt).TotalHours, 1)
                    },
                    relatedEntityId: claim.ClaimId,
                    relatedEntityType: "Claim");
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        logger.LogInformation("SLA monitoring flagged {Count} claim(s)", stale.Count);
    }
}
