using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Domain.Events;
using ClaimsModule.Domain.Services;
using static ClaimsModule.Domain.Tests.ClaimBuilder;

namespace ClaimsModule.Domain.Tests;

public sealed class ReserveTests
{
    [Theory]
    [InlineData(10_000, null)]
    [InlineData(10_000.01, UserRole.Supervisor)]
    [InlineData(100_000, UserRole.Supervisor)]
    [InlineData(100_000.01, UserRole.Manager)]
    [InlineData(-50_000, UserRole.Supervisor)]
    public void Authority_threshold_applies_to_the_size_of_one_transaction(double amount, UserRole? expected) =>
        Assert.Equal(expected, ReserveAuthority.RequiredApprovalRole((decimal)amount));

    [Fact]
    public void Small_reserve_is_auto_approved_and_applied_to_the_balance()
    {
        var claim = NewClaim();
        var transaction = claim.Submit(ReserveComponentType.Indemnity, 10_000m, Handler);

        Assert.Equal(ReserveApprovalStatus.AutoApproved, transaction.ApprovalStatus);
        Assert.Equal(GlPostingStatus.Pending, transaction.PostingStatus);
        Assert.Equal(0m, transaction.PreviousBalance);
        Assert.Equal(10_000m, transaction.NewBalance);
        Assert.Equal(10_000m, claim.ReserveComponents.Single().CurrentAmount);
        Assert.Equal(1, transaction.ChangeSequence);
        Assert.Contains(claim.ReserveComponents.Single().DomainEvents, e => e is ReserveTransactionApproved);
    }

    [Fact]
    public void Large_reserve_waits_for_approval_and_does_not_move_the_balance()
    {
        var claim = NewClaim();
        var transaction = claim.Submit(ReserveComponentType.Indemnity, 25_000m, Handler);

        Assert.Equal(ReserveApprovalStatus.PendingApproval, transaction.ApprovalStatus);
        Assert.Equal(UserRole.Supervisor, transaction.RequiredApprovalRole);
        Assert.Equal(GlPostingStatus.NotQueued, transaction.PostingStatus);
        Assert.Null(transaction.NewBalance);
        Assert.Equal(0m, claim.ReserveComponents.Single().CurrentAmount);
        Assert.DoesNotContain(claim.ReserveComponents.Single().DomainEvents, e => e is ReserveTransactionApproved);
    }

    [Fact]
    public void Self_approval_is_rejected_even_with_enough_authority()
    {
        var claim = NewClaim();
        var transaction = claim.Submit(ReserveComponentType.Indemnity, 25_000m, Supervisor);

        var error = Assert.Throws<DomainException>(() => claim.ApproveReserve(transaction.Id, Supervisor, UserRole.Supervisor, Now));
        Assert.Equal("Self-approval is not permitted.", error.Errors["ReserveApproval"].Single());
    }

    [Fact]
    public void Supervisor_cannot_approve_above_100k_but_a_manager_can()
    {
        var claim = NewClaim();
        var transaction = claim.Submit(ReserveComponentType.Indemnity, 150_000m, Handler);

        var error = Assert.Throws<DomainException>(() => claim.ApproveReserve(transaction.Id, Supervisor, UserRole.Supervisor, Now));
        Assert.Equal(ClaimRules.NoAuthority, error.Errors["ReserveApproval"].Single());

        claim.ApproveReserve(transaction.Id, Manager, UserRole.Manager, Now);
        Assert.Equal(ReserveApprovalStatus.Approved, transaction.ApprovalStatus);
        Assert.Equal(Manager, transaction.ApprovedByUserId);
        Assert.Equal(150_000m, transaction.NewBalance);
    }

    [Fact]
    public void Handler_cannot_approve()
    {
        var claim = NewClaim();
        var transaction = claim.Submit(ReserveComponentType.Expense, 12_000m, Handler);

        Assert.Throws<DomainException>(() => claim.ApproveReserve(transaction.Id, OtherHandler, UserRole.Handler, Now));
    }

    [Fact]
    public void Rejected_reserve_stays_in_history_and_can_be_resubmitted()
    {
        var claim = NewClaim();
        var first = claim.Submit(ReserveComponentType.Indemnity, 40_000m, Handler);
        claim.RejectReserve(first.Id, Supervisor, UserRole.Supervisor, "Estimate not supported", Now);

        var second = claim.Submit(ReserveComponentType.Indemnity, 30_000m, Handler);

        var component = claim.ReserveComponents.Single();
        Assert.Equal(2, component.History.Count);
        Assert.Equal(ReserveApprovalStatus.Rejected, first.ApprovalStatus);
        Assert.Equal(GlPostingStatus.Cancelled, first.PostingStatus);
        Assert.Equal(2, second.ChangeSequence);
    }

    [Fact]
    public void Only_the_submitter_can_retract_and_only_while_pending()
    {
        var claim = NewClaim();
        var transaction = claim.Submit(ReserveComponentType.Indemnity, 40_000m, Handler);

        Assert.Throws<DomainException>(() => claim.RetractReserve(transaction.Id, OtherHandler, Now));

        claim.RetractReserve(transaction.Id, Handler, Now);
        Assert.Equal(ReserveApprovalStatus.Cancelled, transaction.ApprovalStatus);
        Assert.Throws<DomainException>(() => claim.ApproveReserve(transaction.Id, Supervisor, UserRole.Supervisor, Now));
    }

    [Fact]
    public void Reserves_are_blocked_until_a_policy_is_linked()
    {
        var claim = NewClaim(noPolicy: true);
        Assert.Contains(claim.ValidationIssues, i => i.RuleCode == ClaimRules.NoPolicyLinked);

        var error = Assert.Throws<DomainException>(() => claim.Submit(ReserveComponentType.Indemnity, 1_000m, Handler));
        Assert.Equal(ClaimRules.NoPolicyLinked, error.RuleCode);
    }

    [Fact]
    public void Only_subrogation_may_be_negative()
    {
        var claim = NewClaim();
        Assert.Throws<DomainException>(() => claim.Submit(ReserveComponentType.Indemnity, -500m, Handler));

        var recovery = claim.Submit(ReserveComponentType.SubrogationRecoverable, -8_000m, Handler);
        Assert.Equal(ReserveApprovalStatus.AutoApproved, recovery.ApprovalStatus);
        Assert.Equal(-8_000m, claim.ReserveComponents.Single().CurrentAmount);
    }

    [Fact]
    public void Adjustment_cannot_take_a_balance_below_zero_and_reverse_zeroes_it()
    {
        var claim = NewClaim();
        claim.Submit(ReserveComponentType.Expense, 5_000m, Handler);

        Assert.Throws<DomainException>(() => claim.Submit(ReserveComponentType.Expense, -6_000m, Handler, ReserveTransactionType.Adjust));

        var down = claim.Submit(ReserveComponentType.Expense, -2_000m, Handler, ReserveTransactionType.Adjust);
        Assert.Equal(3_000m, down.NewBalance);

        var reverse = claim.Submit(ReserveComponentType.Expense, 0m, Handler, ReserveTransactionType.Reverse);
        Assert.Equal(-3_000m, reverse.Amount);
        Assert.Equal(0m, claim.ReserveComponents.Single().CurrentAmount);
    }

    [Fact]
    public void Exceeding_the_claim_cap_needs_a_manager_and_the_override_flag()
    {
        var claim = NewClaim();
        var big = claim.Submit(ReserveComponentType.Indemnity, 9_995_000m, Handler);
        claim.ApproveReserve(big.Id, Manager, UserRole.Manager, Now);

        var submission = claim.SubmitReserve(ReserveComponentType.Expense, ReserveTransactionType.Add, 8_000m, "Expert fees", Handler, Now);
        SetId(submission.Transaction);
        Assert.Equal(UserRole.Manager, submission.Transaction.RequiredApprovalRole);
        Assert.Contains(ClaimRules.ReserveCapExceeded, submission.Warnings);

        var blocked = Assert.Throws<DomainException>(() => claim.ApproveReserve(submission.Transaction.Id, Manager, UserRole.Manager, Now));
        Assert.Equal("BR-R-05", blocked.RuleCode);

        Assert.Throws<DomainException>(() => claim.SetReserveLimitOverride(Supervisor, UserRole.Supervisor, Now));
        claim.SetReserveLimitOverride(Manager, UserRole.Manager, Now);
        claim.ApproveReserve(submission.Transaction.Id, Manager, UserRole.Manager, Now);

        Assert.Equal(10_003_000m, claim.ApprovedGrossReserves);
    }
}
