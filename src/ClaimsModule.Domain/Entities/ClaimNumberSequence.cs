using ClaimsModule.Domain.Common;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// Gap-free claim number counter, one row per (organisation, year).
/// Incremented atomically with MERGE ... OUTPUT inside the claim-creation transaction,
/// so a rolled-back claim also rolls back its number (no gaps, no reuse).
/// </summary>
public class ClaimNumberSequence : Entity, ITenantOwned
{
    private ClaimNumberSequence() { }

    public Guid OrganisationId { get; private set; }
    public int Year { get; private set; }
    public int LastValue { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
}
