using ClaimsModule.Domain.Common;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// Stored response for a write request sent with an Idempotency-Key header (spec 10).
/// A repeat with the same key and the same request hash replays the stored response;
/// the same key with a different body is rejected.
/// </summary>
public class IdempotencyRecord : Entity, ITenantOwned
{
    private IdempotencyRecord() { }

    public IdempotencyRecord(
        Guid organisationId, string key, Guid? userId, string method, string path, string requestHash, DateTimeOffset now, TimeSpan retention)
    {
        OrganisationId = organisationId;
        IdempotencyKey = key;
        UserId = userId;
        RequestMethod = method;
        RequestPath = path;
        RequestHash = requestHash;
        CreatedAt = now;
        ExpiresAt = now + retention;
    }

    public Guid OrganisationId { get; private set; }
    public string IdempotencyKey { get; private set; } = null!;
    public Guid? UserId { get; private set; }
    public string RequestMethod { get; private set; } = null!;
    public string RequestPath { get; private set; } = null!;
    public string RequestHash { get; private set; } = null!;
    public int? ResponseStatusCode { get; private set; }
    public string? ResponseBody { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public bool IsCompleted => CompletedAt is not null;

    public void Complete(int statusCode, string? body, DateTimeOffset now)
    {
        ResponseStatusCode = statusCode;
        ResponseBody = body;
        CompletedAt = now;
    }
}
