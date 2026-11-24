using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Common;

public static class UserRoleExtensions
{
    /// <summary>Roles are hierarchical: Manager includes Supervisor includes Handler (spec 3).</summary>
    public static bool IsAtLeast(this UserRole role, UserRole required) => role >= required;

    public static bool IsAtLeast(this UserRole? role, UserRole required) => role is not null && role.Value >= required;
}
