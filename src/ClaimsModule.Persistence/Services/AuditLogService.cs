using System.Text.Json;
using System.Text.Json.Serialization;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Entities;

namespace ClaimsModule.Persistence.Services;

/// <summary>
/// The single writer of ClaimAuditLog (spec 14.2). Stamps tenant, user, correlation id and UTC time,
/// serialises old/new values to JSON, and adds the row to the current unit of work.
/// </summary>
public sealed class AuditLogService(
    ClaimsDbContext db,
    ICurrentTenant tenant,
    ICurrentUser user,
    ICorrelationContext correlation,
    TimeProvider clock) : IAuditLogService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public void Record(
        Guid claimId,
        string eventType,
        string description,
        object? oldValue = null,
        object? newValue = null,
        Guid? relatedEntityId = null,
        string? relatedEntityType = null)
    {
        db.ClaimAuditLog.Add(new ClaimAuditLog(
            tenant.OrganisationId,
            claimId,
            eventType,
            description,
            clock.GetUtcNow(),
            user.UserId,
            correlation.CorrelationId,
            Serialize(oldValue),
            Serialize(newValue),
            relatedEntityId,
            relatedEntityType));
    }

    private static string? Serialize(object? value) => value switch
    {
        null => null,
        string s => s,
        _ => JsonSerializer.Serialize(value, Json)
    };
}
