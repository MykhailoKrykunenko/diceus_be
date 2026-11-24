using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Services;

/// <summary>Authority thresholds of spec 6.3 / BR-R-02 and the per-claim cap of BR-R-05.</summary>
public static class ReserveAuthority
{
    public const decimal AutoApprovalLimit = 10_000m;
    public const decimal SupervisorLimit = 100_000m;
    public const decimal ClaimReserveCap = 10_000_000m;

    /// <summary>
    /// Lowest role that must approve a single transaction of this size. Null means auto-approval.
    /// The threshold applies to the transaction amount (absolute delta), not the running total.
    /// </summary>
    public static UserRole? RequiredApprovalRole(decimal amount)
    {
        var size = Math.Abs(amount);
        if (size <= AutoApprovalLimit)
        {
            return null;
        }

        return size <= SupervisorLimit ? UserRole.Supervisor : UserRole.Manager;
    }
}
