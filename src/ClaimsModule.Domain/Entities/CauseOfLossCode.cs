using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>Reference data (spec 5.6 / 9.9). Unique per organisation by Code.</summary>
public class CauseOfLossCode : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private CauseOfLossCode() { }

    public Guid OrganisationId { get; private set; }
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public PerilCategory PerilCategory { get; private set; }
    public string? Description { get; private set; }
    public bool IsActive { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsDeleted { get; private set; }
}
