using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// Claims staff member. Authentication is mocked (spec 3), but users are real rows so that
/// handler assignment, "submitted by" and "approved by" resolve to names and roles.
/// </summary>
public class User : AuditableEntity, ITenantOwned, ISoftDeletable
{
    private User() { }

    public Guid OrganisationId { get; private set; }
    public string UserName { get; private set; } = null!;
    public string DisplayName { get; private set; } = null!;
    public string? Email { get; private set; }
    public UserRole Role { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsDeleted { get; private set; }
}
