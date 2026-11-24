using System.Reflection;
using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;

namespace ClaimsModule.Domain.Tests;

/// <summary>Builds claims in memory. Keys are normally assigned by EF on tracking, so tests set them by reflection.</summary>
internal static class ClaimBuilder
{
    public static readonly Guid Org = Guid.NewGuid();
    public static readonly Guid Handler = Guid.NewGuid();
    public static readonly Guid OtherHandler = Guid.NewGuid();
    public static readonly Guid Supervisor = Guid.NewGuid();
    public static readonly Guid Manager = Guid.NewGuid();
    public static readonly DateTimeOffset Now = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

    public static Policy ActivePolicy() => Policy(new DateOnly(2024, 1, 1), new DateOnly(2026, 12, 31));

    public static Policy ExpiredPolicy() => Policy(new DateOnly(2020, 1, 1), new DateOnly(2021, 12, 31));

    public static Claim NewClaim(Policy? policy = null, bool withClaimant = true, bool withRiskObject = true, bool noPolicy = false)
    {
        policy ??= noPolicy ? null : ActivePolicy();
        var loss = new LossEvent(Org, Now.AddDays(-3), "Rear-end collision at a junction on the ring road.", "COL-VEH-COL",
            "Ring road", 5_000m, Now, null);
        var claim = Claim.Register(Org, "CLM-2026-0000001", Now, policy, loss, "Vehicle", ClaimSeverity.Standard, null, null, Now);
        SetId(claim);

        if (withClaimant)
        {
            var party = claim.AddParty(new PartyDetails(PartyRole.Claimant, PartyType.Person, "Jane", "Doe", null, null, null, null), Now);
            SetId(party);
        }

        if (withRiskObject)
        {
            claim.AddRiskObject(AssetType.Vehicle, "2022 Ford Transit", "Rear bumper", "AB12 CDE", true, Now);
        }

        claim.ReevaluateIssues(causeOfLossCodeActive: true, Handler, Now);
        claim.ValidationIssues.ToList().ForEach(SetId);
        return claim;
    }

    /// <summary>Submits a reserve and gives the new rows keys, as EF would on save.</summary>
    public static ReserveHistory Submit(this Claim claim, ReserveComponentType component, decimal amount, Guid by,
        ReserveTransactionType type = ReserveTransactionType.Add)
    {
        var submission = claim.SubmitReserve(component, type, amount, "Initial estimate", by, Now);
        if (submission.Component.Id == Guid.Empty)
        {
            SetId(submission.Component);
        }

        SetId(submission.Transaction);
        return submission.Transaction;
    }

    public static IReadOnlyCollection<ClaimStatusTransition> StateMachine()
    {
        var rows = new (ClaimStatus From, ClaimStatus To, UserRole? Role, bool Reason, string? Guard)[]
        {
            (ClaimStatus.Draft, ClaimStatus.Open, null, false, "OPEN_CONDITIONS"),
            (ClaimStatus.Open, ClaimStatus.UnderInvestigation, null, false, null),
            (ClaimStatus.Open, ClaimStatus.PendingPayment, null, false, "HAS_APPROVED_RESERVE"),
            (ClaimStatus.Open, ClaimStatus.Closed, null, false, "CLOSURE_CONDITIONS"),
            (ClaimStatus.Open, ClaimStatus.Withdrawn, null, true, null),
            (ClaimStatus.UnderInvestigation, ClaimStatus.Open, null, false, null),
            (ClaimStatus.UnderInvestigation, ClaimStatus.PendingPayment, null, false, "HAS_APPROVED_RESERVE"),
            (ClaimStatus.UnderInvestigation, ClaimStatus.Closed, null, false, "CLOSURE_CONDITIONS"),
            (ClaimStatus.UnderInvestigation, ClaimStatus.Withdrawn, null, true, null),
            (ClaimStatus.PendingPayment, ClaimStatus.Closed, null, false, "CLOSURE_CONDITIONS"),
            (ClaimStatus.Closed, ClaimStatus.Reopened, UserRole.Supervisor, true, null),
            (ClaimStatus.Reopened, ClaimStatus.Open, null, false, "AUTOMATIC")
        };

        return rows.Select((r, i) => Create<ClaimStatusTransition>(new Dictionary<string, object?>
        {
            ["FromStatus"] = r.From,
            ["ToStatus"] = r.To,
            ["RequiredRole"] = r.Role,
            ["RequiresReason"] = r.Reason,
            ["GuardCode"] = r.Guard,
            ["SortOrder"] = i
        })).ToList();
    }

    public static StatusChangeRequest By(Guid user, UserRole role, string? reason = null, bool confirm = false) =>
        new(user, role, reason, confirm, Now);

    public static void SetId(Entity entity)
    {
        typeof(Entity).GetProperty(nameof(Entity.Id))!.SetValue(entity, Guid.NewGuid());
    }

    private static Policy Policy(DateOnly from, DateOnly to)
    {
        var policy = Create<Policy>(new Dictionary<string, object?>
        {
            ["OrganisationId"] = Org,
            ["PolicyNumber"] = "POL-TEST-0001",
            ["ClientName"] = "Test Client Ltd",
            ["EffectiveDate"] = from,
            ["ExpirationDate"] = to,
            ["Status"] = PolicyStatus.Active
        });
        SetId(policy);
        return policy;
    }

    private static T Create<T>(Dictionary<string, object?> values) where T : class
    {
        var instance = (T)Activator.CreateInstance(typeof(T), nonPublic: true)!;
        foreach (var (name, value) in values)
        {
            typeof(T).GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!.SetValue(instance, value);
        }

        return instance;
    }
}
