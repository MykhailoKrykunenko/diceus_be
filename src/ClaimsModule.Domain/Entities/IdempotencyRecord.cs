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
}
