using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Persistence.Seed;

/// <summary>
/// Reference data seeded by migrations through HasData (spec 15.4: not in application start-up code).
/// GUIDs here are fixed so migrations are reproducible; application logic never references them
/// directly. The default organisation and mock users are wired in through configuration instead.
/// </summary>
public static class SeedData
{
    public static readonly Guid DefaultOrganisationId = Guid.Parse("6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01");

    public static readonly Guid HandlerAliceId = Guid.Parse("a1000000-0000-4000-8000-000000000001");
    public static readonly Guid HandlerBenId = Guid.Parse("a1000000-0000-4000-8000-000000000002");
    public static readonly Guid SupervisorCarolId = Guid.Parse("a1000000-0000-4000-8000-000000000003");
    public static readonly Guid ManagerDavidId = Guid.Parse("a1000000-0000-4000-8000-000000000004");

    /// <summary>Fixed timestamp so re-running migrations produces identical data.</summary>
    private static readonly DateTimeOffset SeededAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static object[] Organisations() =>
    [
        new
        {
            Id = DefaultOrganisationId,
            Name = "DICEUS Demo Insurance",
            Code = "DICEUS-DEMO",
            IsDeleted = false,
            CreatedAt = SeededAt
        }
    ];

    public static object[] Users() =>
    [
        User(HandlerAliceId, "alice.handler", "Alice Handler", UserRole.Handler),
        User(HandlerBenId, "ben.handler", "Ben Handler", UserRole.Handler),
        User(SupervisorCarolId, "carol.supervisor", "Carol Supervisor", UserRole.Supervisor),
        User(ManagerDavidId, "david.manager", "David Manager", UserRole.Manager)
    ];

    public static object[] Policies() =>
    [
        Policy("b2000000-0000-4000-8000-000000000001", "POL-2024-001001", "Meridian Transport LLC",
            new(2024, 1, 1), new(2026, 12, 31), PolicyStatus.Active, "Vehicle", "Cargo"),
        Policy("b2000000-0000-4000-8000-000000000002", "POL-2024-001002", "Harborview Properties Inc",
            new(2024, 6, 1), new(2026, 5, 31), PolicyStatus.Expired, "Property", "Liability"),
        Policy("b2000000-0000-4000-8000-000000000003", "POL-2025-002001", "Coastal Builders Group",
            new(2025, 3, 1), new(2027, 2, 28), PolicyStatus.Active, "Property", "Equipment"),
        Policy("b2000000-0000-4000-8000-000000000004", "POL-2025-002002", "Stanton Medical Group",
            new(2025, 1, 1), new(2026, 12, 31), PolicyStatus.Active, "Liability", "Vehicle"),
        Policy("b2000000-0000-4000-8000-000000000005", "POL-2023-000099", "Archived Corp",
            new(2020, 1, 1), new(2021, 12, 31), PolicyStatus.Expired, "Property")
    ];

    public static object[] CauseOfLossCodes() =>
    [
        Cause("c3000000-0000-4000-8000-000000000001", "COL-FIRE", "Fire", PerilCategory.Property, "Structure or property fire", 10),
        Cause("c3000000-0000-4000-8000-000000000002", "COL-FLOOD", "Flood", PerilCategory.Weather, "External water ingress", 20),
        Cause("c3000000-0000-4000-8000-000000000003", "COL-THEFT", "Theft", PerilCategory.Crime, "Burglary, robbery", 30),
        Cause("c3000000-0000-4000-8000-000000000004", "COL-VEH-COL", "Vehicle Collision", PerilCategory.Auto, "Collision with another vehicle or object", 40),
        Cause("c3000000-0000-4000-8000-000000000005", "COL-VEH-COMP", "Vehicle Comprehensive", PerilCategory.Auto, "Weather, theft, vandalism", 50),
        Cause("c3000000-0000-4000-8000-000000000006", "COL-LIAB", "Third Party Liability", PerilCategory.Liability, "Bodily injury or property damage to a third party", 60),
        Cause("c3000000-0000-4000-8000-000000000007", "COL-EQUIP", "Equipment Breakdown", PerilCategory.Equipment, "Mechanical or electrical failure", 70),
        Cause("c3000000-0000-4000-8000-000000000008", "COL-WIND", "Wind / Storm", PerilCategory.Weather, "Wind, hail, hurricane", 80),
        Cause("c3000000-0000-4000-8000-000000000009", "COL-INJURY", "Bodily Injury", PerilCategory.Liability, "Injury to the claimant", 90),
        Cause("c3000000-0000-4000-8000-000000000010", "COL-OTHER", "Other / Unknown", PerilCategory.General, "For uncategorised losses", 100)
    ];

    /// <summary>The state machine of spec 4.2. Anything not listed here is rejected with 422.</summary>
    public static object[] ClaimStatusTransitions() =>
    [
        Transition(1, ClaimStatus.Draft, ClaimStatus.Open, guard: "OPEN_CONDITIONS",
            description: "No open Critical issues, warnings resolved or acknowledged, at least one active Claimant."),
        Transition(2, ClaimStatus.Open, ClaimStatus.UnderInvestigation),
        Transition(3, ClaimStatus.Open, ClaimStatus.PendingPayment, guard: "HAS_APPROVED_RESERVE",
            description: "At least one reserve transaction is Approved or AutoApproved."),
        Transition(4, ClaimStatus.Open, ClaimStatus.Closed, guard: "CLOSURE_CONDITIONS",
            description: "CC-01..CC-04."),
        Transition(5, ClaimStatus.Open, ClaimStatus.Withdrawn, requiresReason: true),
        Transition(6, ClaimStatus.UnderInvestigation, ClaimStatus.Open),
        Transition(7, ClaimStatus.UnderInvestigation, ClaimStatus.PendingPayment, guard: "HAS_APPROVED_RESERVE"),
        Transition(8, ClaimStatus.UnderInvestigation, ClaimStatus.Closed, guard: "CLOSURE_CONDITIONS"),
        Transition(9, ClaimStatus.UnderInvestigation, ClaimStatus.Withdrawn, requiresReason: true),
        Transition(10, ClaimStatus.PendingPayment, ClaimStatus.Closed, guard: "CLOSURE_CONDITIONS"),
        Transition(11, ClaimStatus.Closed, ClaimStatus.Reopened, role: UserRole.Supervisor, requiresReason: true),
        Transition(12, ClaimStatus.Reopened, ClaimStatus.Open, guard: "AUTOMATIC",
            description: "Applied by the system straight after Reopened (BR-ST-04).")
    ];

    private static object User(Guid id, string userName, string displayName, UserRole role) => new
    {
        Id = id,
        OrganisationId = DefaultOrganisationId,
        UserName = userName,
        DisplayName = displayName,
        Email = $"{userName}@example.com",
        Role = role,
        IsActive = true,
        IsDeleted = false,
        CreatedAt = SeededAt
    };

    private static object Policy(
        string id, string number, string client, DateOnly from, DateOnly to, PolicyStatus status, params string[] coverage) => new
    {
        Id = Guid.Parse(id),
        OrganisationId = DefaultOrganisationId,
        PolicyNumber = number,
        ClientName = client,
        EffectiveDate = from,
        ExpirationDate = to,
        Status = status,
        CoverageTypes = coverage.ToList(),
        IsDeleted = false,
        CreatedAt = SeededAt
    };

    private static object Cause(string id, string code, string name, PerilCategory category, string description, int sortOrder) => new
    {
        Id = Guid.Parse(id),
        OrganisationId = DefaultOrganisationId,
        Code = code,
        Name = name,
        PerilCategory = category,
        Description = description,
        IsActive = true,
        SortOrder = sortOrder,
        IsDeleted = false,
        CreatedAt = SeededAt
    };

    private static object Transition(
        int n, ClaimStatus from, ClaimStatus to, UserRole? role = null, bool requiresReason = false,
        string? guard = null, string? description = null) => new
    {
        Id = Guid.Parse($"d4000000-0000-4000-8000-{n:D12}"),
        OrganisationId = DefaultOrganisationId,
        FromStatus = from,
        ToStatus = to,
        RequiredRole = role,
        RequiresReason = requiresReason,
        GuardCode = guard,
        Description = description,
        SortOrder = n * 10,
        IsDeleted = false,
        CreatedAt = SeededAt
    };
}
