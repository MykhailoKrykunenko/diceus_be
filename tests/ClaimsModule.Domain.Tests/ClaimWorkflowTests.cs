using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Domain.Events;
using ClaimsModule.Domain.Services;
using static ClaimsModule.Domain.Tests.ClaimBuilder;

namespace ClaimsModule.Domain.Tests;

public sealed class ClaimWorkflowTests
{
    private readonly IReadOnlyCollection<Domain.Entities.ClaimStatusTransition> _machine = StateMachine();

    [Fact]
    public void Registering_a_claim_starts_in_draft_and_raises_ClaimCreated()
    {
        var claim = NewClaim();

        Assert.Equal(ClaimStatus.Draft, claim.Status);
        Assert.Contains(claim.DomainEvents, e => e is ClaimCreated);
        Assert.DoesNotContain(claim.ValidationIssues, i => i.IsOutstanding);
    }

    [Fact]
    public void Missing_claimant_is_a_critical_issue_that_blocks_opening_and_clears_when_a_claimant_is_added()
    {
        var claim = NewClaim(withClaimant: false);
        Assert.Contains(claim.ValidationIssues, i => i.RuleCode == ClaimRules.NoClaimant && i.Severity == ValidationSeverity.Critical);

        var error = Assert.Throws<DomainException>(() => claim.ChangeStatus(ClaimStatus.Open, By(Handler, UserRole.Handler), _machine));
        Assert.Contains("ClaimParties", error.Errors.Keys);

        claim.AddParty(new Entities.PartyDetails(PartyRole.Claimant, PartyType.Company, null, null, "Acme Ltd", null, null, null), Now);
        claim.ChangeStatus(ClaimStatus.Open, By(Handler, UserRole.Handler), _machine);

        Assert.Equal(ClaimStatus.Open, claim.Status);
        Assert.Equal(Handler, claim.AssignedHandlerId);
    }

    [Fact]
    public void Loss_outside_policy_period_is_a_warning_that_must_be_acknowledged_before_opening()
    {
        var claim = NewClaim(ExpiredPolicy());
        var warning = Assert.Single(claim.ValidationIssues, i => i.RuleCode == ClaimRules.LossDateOutsidePolicy);
        Assert.Equal(ValidationSeverity.Warning, warning.Severity);

        Assert.Throws<DomainException>(() => claim.ChangeStatus(ClaimStatus.Open, By(Handler, UserRole.Handler), _machine));

        claim.AcknowledgeIssue(warning.Id, Handler, "Confirmed with underwriting: late renewal.", Now);
        claim.ChangeStatus(ClaimStatus.Open, By(Handler, UserRole.Handler), _machine);
        Assert.Equal(ClaimStatus.Open, claim.Status);
    }

    [Fact]
    public void Transition_outside_the_state_machine_is_rejected_with_allowed_next_statuses()
    {
        var claim = NewClaim();

        var error = Assert.Throws<DomainException>(() => claim.ChangeStatus(ClaimStatus.Closed, By(Handler, UserRole.Handler), _machine));

        Assert.Equal("Transition from Draft to Closed is not permitted.", error.Errors["StatusTransition"].Single());
        Assert.Equal(new[] { "Open" }, (string[])error.Extensions["allowedTransitions"]!);
    }

    [Fact]
    public void Withdrawal_requires_a_reason()
    {
        var claim = OpenClaim();

        var error = Assert.Throws<DomainException>(() => claim.ChangeStatus(ClaimStatus.Withdrawn, By(Handler, UserRole.Handler), _machine));
        Assert.Contains("Reason", error.Errors.Keys);

        claim.ChangeStatus(ClaimStatus.Withdrawn, By(Handler, UserRole.Handler, "Claimant withdrew in writing"), _machine);
        Assert.Equal(ClaimStatus.Withdrawn, claim.Status);
        Assert.Equal("Claimant withdrew in writing", claim.ClosureReason);
    }

    [Fact]
    public void Pending_payment_requires_an_approved_reserve()
    {
        var claim = OpenClaim();
        Assert.Throws<DomainException>(() => claim.ChangeStatus(ClaimStatus.PendingPayment, By(Handler, UserRole.Handler), _machine));

        claim.Submit(ReserveComponentType.Indemnity, 5_000m, Handler);
        claim.ChangeStatus(ClaimStatus.PendingPayment, By(Handler, UserRole.Handler), _machine);
        Assert.Equal(ClaimStatus.PendingPayment, claim.Status);
    }

    [Fact]
    public void Closing_is_blocked_by_pending_reserves_and_needs_confirmation_when_reserves_are_open()
    {
        var claim = OpenClaim();
        claim.Submit(ReserveComponentType.Indemnity, 5_000m, Handler);
        var pending = claim.Submit(ReserveComponentType.Expense, 20_000m, Handler);

        var blocked = Assert.Throws<DomainException>(() => claim.ChangeStatus(ClaimStatus.Closed, By(Handler, UserRole.Handler), _machine));
        Assert.Contains("CC-01", blocked.Errors.Keys);
        Assert.Contains("CC-04", blocked.Errors.Keys);

        claim.RetractReserve(pending.Id, Handler, Now);

        var stillOpen = Assert.Throws<DomainException>(() => claim.ChangeStatus(ClaimStatus.Closed, By(Handler, UserRole.Handler), _machine));
        Assert.Equal(new[] { "CC-04" }, stillOpen.Errors.Keys);

        claim.ChangeStatus(ClaimStatus.Closed, By(Handler, UserRole.Handler, "Settled outside the system", confirm: true), _machine);
        Assert.Equal(ClaimStatus.Closed, claim.Status);
        Assert.Equal(Now, claim.ClosedAt);
    }

    [Fact]
    public void Reopening_needs_a_supervisor_and_goes_straight_to_open()
    {
        var claim = OpenClaim();
        claim.ChangeStatus(ClaimStatus.Closed, By(Handler, UserRole.Handler), _machine);

        var denied = Assert.Throws<DomainException>(() =>
            claim.ChangeStatus(ClaimStatus.Reopened, By(Handler, UserRole.Handler, "New evidence"), _machine));
        Assert.Contains("Role", denied.Errors.Keys);

        claim.ClearDomainEvents();
        claim.ChangeStatus(ClaimStatus.Reopened, By(Supervisor, UserRole.Supervisor, "New evidence"), _machine);

        Assert.Equal(ClaimStatus.Open, claim.Status);
        Assert.Null(claim.ClosedAt);
        var changes = claim.DomainEvents.OfType<ClaimStatusChanged>().Select(e => (e.From, e.To)).ToList();
        Assert.Equal([(ClaimStatus.Closed, ClaimStatus.Reopened), (ClaimStatus.Reopened, ClaimStatus.Open)], changes);
    }

    [Fact]
    public void Reopened_to_open_cannot_be_requested_manually()
    {
        var claim = OpenClaim();
        Assert.DoesNotContain(ClaimStatus.Reopened, claim.AllowedTransitions(_machine));
    }

    [Fact]
    public void The_last_claimant_cannot_be_removed()
    {
        var claim = NewClaim();
        var claimant = claim.Parties.Single();

        var error = Assert.Throws<DomainException>(() => claim.RemoveParty(claimant.Id, Now));
        Assert.Contains("ClaimParties", error.Errors.Keys);

        var second = claim.AddParty(new Entities.PartyDetails(PartyRole.Claimant, PartyType.Person, "John", "Roe", null, null, null, null), Now);
        SetId(second);
        claim.RemoveParty(claimant.Id, Now);

        Assert.False(claimant.IsActive);
        Assert.True(claim.HasActiveClaimant);
    }

    private Entities.Claim OpenClaim()
    {
        var claim = NewClaim();
        claim.ChangeStatus(ClaimStatus.Open, By(Handler, UserRole.Handler), _machine);
        return claim;
    }
}
