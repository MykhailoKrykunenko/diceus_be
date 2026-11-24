using ClaimsModule.Domain.Common;

namespace ClaimsModule.Domain.Entities;

/// <summary>Tenant. Every business row carries OrganisationId pointing here.</summary>
public class Organisation : AuditableEntity, ISoftDeletable
{
    private Organisation() { }

    public string Name { get; private set; } = null!;
    public string Code { get; private set; } = null!;
    public bool IsDeleted { get; private set; }
}
