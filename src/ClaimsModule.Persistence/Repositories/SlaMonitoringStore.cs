using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClaimsModule.Persistence.Repositories;

/// <summary>
/// Cross-tenant scan for the SLA job. Tenant filters are bypassed on purpose (the job serves every
/// organisation); soft delete is applied by hand. Uses the (OrganisationId, Status, UpdatedAt) index
/// on Claims and the (ClaimId, EventType, CreatedAt) index on ClaimAuditLog.
/// </summary>
internal sealed class SlaMonitoringStore(ClaimsDbContext db) : ISlaMonitoringStore
{
    public async Task<IReadOnlyList<SlaBreachCandidate>> FindStaleClaimsAsync(
        DateTimeOffset notUpdatedSince, DateTimeOffset suppressIfAlertedSince, CancellationToken cancellationToken = default)
    {
        var rows = await db.Claims.IgnoreQueryFilters().AsNoTracking()
            .Where(c => !c.IsDeleted
                && (c.Status == ClaimStatus.Draft || c.Status == ClaimStatus.Open)
                && (c.UpdatedAt ?? c.CreatedAt) < notUpdatedSince
                && !db.ClaimAuditLog.IgnoreQueryFilters().Any(a =>
                    a.ClaimId == c.Id
                    && a.EventType == AuditEventTypes.SlaBreachDetected
                    && a.CreatedAt >= suppressIfAlertedSince))
            .OrderBy(c => c.OrganisationId).ThenBy(c => c.ClaimNumber)
            .Select(c => new { c.OrganisationId, c.Id, c.ClaimNumber, c.Status, LastUpdatedAt = c.UpdatedAt ?? c.CreatedAt })
            .ToListAsync(cancellationToken);

        return rows.Select(r => new SlaBreachCandidate(r.OrganisationId, r.Id, r.ClaimNumber, r.Status.ToString(), r.LastUpdatedAt)).ToList();
    }
}
