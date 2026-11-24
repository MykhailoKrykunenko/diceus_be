using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Domain.Events;
using ClaimsModule.Domain.Services;

namespace ClaimsModule.Domain.Entities;

/// <summary>
/// Central aggregate root (spec 9.1). Owns the loss event, parties, risk objects, validation
/// issues and the reserve components, and enforces every rule that needs the whole claim:
/// the state machine, closure conditions, policy-before-reserves and the per-claim reserve cap.
/// </summary>
public class Claim : AggregateRoot, ITenantOwned, ISoftDeletable
{
    private readonly List<ClaimParty> _parties = [];
    private readonly List<ClaimRiskObject> _riskObjects = [];
    private readonly List<ClaimReserveComponent> _reserveComponents = [];
    private readonly List<ClaimDocument> _documents = [];
    private readonly List<ClaimValidationIssue> _validationIssues = [];

    private Claim() { }

    public Claim(Guid organisationId, string claimNumber, DateTimeOffset reportedDate, Policy? policy, LossEvent lossEvent)
    {
        OrganisationId = organisationId;
        ClaimNumber = claimNumber;
        ReportedDate = reportedDate;
        Status = ClaimStatus.Draft;
        LossEvent = lossEvent;
        if (policy is not null)
        {
            AttachPolicy(policy);
        }
    }

    /// <summary>FNOL: creates the claim in Draft and raises <see cref="ClaimCreated"/>.</summary>
    public static Claim Register(
        Guid organisationId,
        string claimNumber,
        DateTimeOffset reportedDate,
        Policy? policy,
        LossEvent lossEvent,
        string? claimType,
        ClaimSeverity? severity,
        Guid? assignedHandlerId,
        string? notes,
        DateTimeOffset now)
    {
        var claim = new Claim(organisationId, claimNumber, reportedDate, policy, lossEvent)
        {
            ClaimType = claimType,
            Severity = severity,
            AssignedHandlerId = assignedHandlerId,
            Notes = notes
        };
        claim.Raise(new ClaimCreated(claim, now));
        return claim;
    }

    public Guid OrganisationId { get; private set; }

    /// <summary>CLM-{YYYY}-{0000000}. Unique per organisation, never reused (soft-deleted rows keep it).</summary>
    public string ClaimNumber { get; private set; } = null!;

    public Guid? PolicyId { get; private set; }
    public Policy? Policy { get; private set; }

    /// <summary>Denormalised from Policy for list display and search.</summary>
    public string? PolicyNumber { get; private set; }
    public string? ClientName { get; private set; }

    /// <summary>Line of business the claim falls under (one of the policy coverage types, e.g. Vehicle).</summary>
    public string? ClaimType { get; private set; }

    public ClaimStatus Status { get; private set; }
    public ClaimSeverity? Severity { get; private set; }
    public DateTimeOffset ReportedDate { get; private set; }

    public Guid? AssignedHandlerId { get; private set; }
    public User? AssignedHandler { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Reason the claim ended: closure note or withdrawal reason.</summary>
    public string? ClosureReason { get; private set; }

    /// <summary>BR-R-05: manager override allowing approved reserves above the per-claim cap.</summary>
    public bool ReserveLimitOverride { get; private set; }
    public Guid? ReserveLimitOverrideByUserId { get; private set; }
    public DateTimeOffset? ReserveLimitOverrideAt { get; private set; }

    public string? Notes { get; private set; }
    public bool IsDeleted { get; private set; }

    public LossEvent LossEvent { get; private set; } = null!;
    public IReadOnlyCollection<ClaimParty> Parties => _parties.AsReadOnly();
    public IReadOnlyCollection<ClaimRiskObject> RiskObjects => _riskObjects.AsReadOnly();
    public IReadOnlyCollection<ClaimReserveComponent> ReserveComponents => _reserveComponents.AsReadOnly();
    public IReadOnlyCollection<ClaimDocument> Documents => _documents.AsReadOnly();
    public IReadOnlyCollection<ClaimValidationIssue> ValidationIssues => _validationIssues.AsReadOnly();

    public bool IsTerminal => Status is ClaimStatus.Closed or ClaimStatus.Withdrawn;

    public bool HasActiveClaimant => _parties.Any(p => p.IsActive && p.PartyRole == PartyRole.Claimant);

    /// <summary>Gross approved exposure used for the BR-R-05 cap. Recoveries do not lower it.</summary>
    public decimal ApprovedGrossReserves =>
        _reserveComponents.Where(c => !c.AllowsNegativeBalance).Sum(c => Math.Max(c.CurrentAmount, 0m));

    // ------------------------------------------------------------------ parties and risk objects

    public ClaimParty AddParty(PartyDetails details, DateTimeOffset now)
    {
        EnsureNotTerminal();
        var party = new ClaimParty(this, details);
        _parties.Add(party);
        Touch(now);
        Raise(new ClaimPartyAdded(this, party, now));
        SyncFinding(ClaimRules.NoClaimantFinding, holds: !HasActiveClaimant, userId: null, now);
        return party;
    }

    /// <summary>Spec 10.1: soft-removes the party (IsActive = false); the last Claimant cannot be removed.</summary>
    public ClaimParty RemoveParty(Guid partyId, DateTimeOffset now)
    {
        EnsureNotTerminal();
        var party = _parties.SingleOrDefault(p => p.Id == partyId && p.IsActive)
            ?? throw new DomainException("PartyId", "Active party was not found on this claim.");

        if (party.PartyRole == PartyRole.Claimant
            && _parties.Count(p => p.IsActive && p.PartyRole == PartyRole.Claimant) == 1)
        {
            throw new DomainException("ClaimParties", "The last Claimant party cannot be removed.", ClaimRules.NoClaimant);
        }

        party.Deactivate();
        Touch(now);
        Raise(new ClaimPartyRemoved(this, party, now));
        return party;
    }

    public ClaimRiskObject AddRiskObject(
        AssetType assetType, string assetDescription, string? damageDescription, string? assetReference, bool isPrimary, DateTimeOffset now)
    {
        EnsureNotTerminal();
        if (isPrimary)
        {
            _riskObjects.ForEach(r => r.ClearPrimary());
        }

        var riskObject = new ClaimRiskObject(this, assetType, assetDescription, damageDescription, assetReference,
            isPrimary || _riskObjects.Count == 0);
        _riskObjects.Add(riskObject);
        Touch(now);
        SyncFinding(ClaimRules.NoRiskObjectsFinding, holds: false, userId: null, now);
        return riskObject;
    }

    // ------------------------------------------------------------------ documents

    /// <summary>
    /// Records an uploaded document (spec 13). Allowed in any status: paperwork often arrives after closure.
    /// The file itself is already in storage at <paramref name="blobPath"/>.
    /// </summary>
    public ClaimDocument AddDocument(
        DocumentType documentType, string documentName, string blobPath, string contentType, long fileSizeBytes,
        Guid? uploadedBy, string? notes, DateTimeOffset now)
    {
        var document = new ClaimDocument(this, documentType, documentName, blobPath, contentType, fileSizeBytes, uploadedBy, notes, now);
        _documents.Add(document);
        Touch(now);
        Raise(new ClaimDocumentUploaded(this, document, now));
        return document;
    }

    // ------------------------------------------------------------------ policy, notes, override

    public void LinkPolicy(Policy policy, DateTimeOffset now)
    {
        EnsureNotTerminal();
        if (PolicyId == policy.Id)
        {
            return;
        }

        if (_reserveComponents.Count != 0)
        {
            throw new DomainException("PolicyId", "The policy cannot be changed once reserves exist on the claim.");
        }

        AttachPolicy(policy);
        Touch(now);
        Raise(new ClaimPolicyLinked(this, policy, now));
    }

    public void UpdateNotes(string? notes, DateTimeOffset now)
    {
        Notes = notes;
        Touch(now);
    }

    /// <summary>BR-R-05: only a Manager may allow approved reserves above the per-claim cap.</summary>
    public void SetReserveLimitOverride(Guid managerId, UserRole? role, DateTimeOffset now)
    {
        if (!role.IsAtLeast(UserRole.Manager))
        {
            throw new DomainException("ReserveLimitOverride", "Only a Manager can set the reserve limit override.");
        }

        if (ReserveLimitOverride)
        {
            return;
        }

        ReserveLimitOverride = true;
        ReserveLimitOverrideByUserId = managerId;
        ReserveLimitOverrideAt = now;
        Touch(now);
        Raise(new ReserveLimitOverrideSet(this, now));
    }

    // ------------------------------------------------------------------ validation issues

    /// <summary>
    /// Re-runs the persisted claim rules: raises new findings as Open issues and resolves issues
    /// whose rule no longer holds. Acknowledged warnings stay acknowledged while they still hold.
    /// </summary>
    public IReadOnlyCollection<ClaimValidationIssue> ReevaluateIssues(bool causeOfLossCodeActive, Guid? userId, DateTimeOffset now)
    {
        SyncFinding(ClaimRules.NoClaimantFinding, !HasActiveClaimant, userId, now);
        SyncFinding(ClaimRules.NoPolicyFinding, PolicyId is null, userId, now);
        SyncFinding(ClaimRules.OutsidePolicyFinding, Policy is not null && !Policy.Covers(LossEvent.LossDate), userId, now);
        SyncFinding(ClaimRules.CauseInvalidFinding, !causeOfLossCodeActive, userId, now);
        SyncFinding(ClaimRules.NoRiskObjectsFinding, _riskObjects.Count == 0, userId, now);
        return ValidationIssues;
    }

    public ClaimValidationIssue AcknowledgeIssue(Guid issueId, Guid? userId, string note, DateTimeOffset now)
    {
        var issue = _validationIssues.SingleOrDefault(i => i.Id == issueId && i.IsOutstanding)
            ?? throw new DomainException("ValidationIssue", "Open validation issue was not found on this claim.");
        issue.Acknowledge(userId, note, now);
        Touch(now);
        Raise(new ValidationIssueAcknowledged(this, issue, now));
        return issue;
    }

    private void SyncFinding(ValidationFinding finding, bool holds, Guid? userId, DateTimeOffset now)
    {
        var existing = _validationIssues.Where(i => i.RuleCode == finding.RuleCode && i.Status != ValidationIssueStatus.Resolved).ToList();

        if (holds && existing.Count == 0)
        {
            var issue = new ClaimValidationIssue(this, finding);
            _validationIssues.Add(issue);
            Raise(new ValidationIssueRaised(this, issue, now));
        }
        else if (!holds)
        {
            existing.ForEach(i => i.Resolve(userId, "Rule no longer applies.", now));
        }
    }

    // ------------------------------------------------------------------ status workflow

    /// <summary>
    /// Applies a status transition (spec 4.2, 4.3, 7.3). <paramref name="transitions"/> is the configured
    /// state machine; guards that need claim data are evaluated here. Reopened moves straight on to Open.
    /// </summary>
    public void ChangeStatus(ClaimStatus target, StatusChangeRequest request, IReadOnlyCollection<ClaimStatusTransition> transitions)
    {
        var transition = transitions.SingleOrDefault(t => t.FromStatus == Status && t.ToStatus == target);
        if (transition is null || transition.GuardCode == "AUTOMATIC")
        {
            var error = new DomainException("StatusTransition", $"Transition from {Status} to {target} is not permitted.", "BR-ST-01");
            error.Extensions["allowedTransitions"] = AllowedTransitions(transitions).Select(s => s.ToString()).ToArray();
            throw error;
        }

        var errors = new Dictionary<string, List<string>>();

        if (transition.RequiredRole is { } requiredRole && !request.ActorRole.IsAtLeast(requiredRole))
        {
            Add(errors, "Role", $"The {requiredRole} role is required to move a claim from {Status} to {target}.");
        }

        if (transition.RequiresReason && string.IsNullOrWhiteSpace(request.Reason))
        {
            Add(errors, "Reason", $"A reason is required to move a claim to {target}.");
        }

        switch (transition.GuardCode)
        {
            case "OPEN_CONDITIONS":
                CheckOpenConditions(errors);
                break;
            case "HAS_APPROVED_RESERVE":
                if (!_reserveComponents.SelectMany(c => c.History).Any(h => h.IsEffective))
                {
                    Add(errors, "Reserves", "At least one approved reserve is required.");
                }
                break;
            case "CLOSURE_CONDITIONS":
                CheckClosureConditions(request, errors);
                break;
        }

        if (errors.Count != 0)
        {
            throw new DomainException(
                errors.ToDictionary(e => e.Key, e => e.Value.ToArray()),
                $"Claim cannot move from {Status} to {target}.",
                target == ClaimStatus.Closed ? "BR-ST-03" : "BR-ST-02");
        }

        Apply(target, request);

        if (target == ClaimStatus.Reopened)
        {
            // BR-ST-04: a reopened claim becomes Open immediately.
            Apply(ClaimStatus.Open, request);
        }
    }

    public IReadOnlyCollection<ClaimStatus> AllowedTransitions(IEnumerable<ClaimStatusTransition> transitions) =>
        transitions.Where(t => t.FromStatus == Status && t.GuardCode != "AUTOMATIC").Select(t => t.ToStatus).ToList();

    private void CheckOpenConditions(Dictionary<string, List<string>> errors)
    {
        if (!HasActiveClaimant)
        {
            Add(errors, "ClaimParties", ClaimRules.NoClaimantFinding.Message);
        }

        foreach (var issue in _validationIssues.Where(i => i.IsOutstanding && i.RuleCode != ClaimRules.NoClaimant))
        {
            Add(errors, issue.Field ?? "ValidationIssues", issue.Severity == ValidationSeverity.Critical
                ? issue.Message
                : $"{issue.Message} Resolve or acknowledge this warning before opening the claim.");
        }
    }

    private void CheckClosureConditions(StatusChangeRequest request, Dictionary<string, List<string>> errors)
    {
        const string prefix = "Claim cannot be closed — ";

        if (_reserveComponents.SelectMany(c => c.History).Any(h => h.IsPending))
        {
            Add(errors, "CC-01", prefix + "CC-01 (no reserve transactions pending approval) is not satisfied.");
        }

        if (_validationIssues.Any(i => i.IsOutstanding && i.Severity == ValidationSeverity.Critical))
        {
            Add(errors, "CC-02", prefix + "CC-02 (no unresolved critical validation issues) is not satisfied.");
        }

        if (!HasActiveClaimant)
        {
            Add(errors, "CC-03", prefix + "CC-03 (at least one Claimant party) is not satisfied.");
        }

        var openReserves = _reserveComponents.Where(c => c.CurrentAmount > 0).Sum(c => c.CurrentAmount);
        if (openReserves > 0 && (!request.ConfirmOpenReserves || string.IsNullOrWhiteSpace(request.Reason)))
        {
            Add(errors, "CC-04",
                $"Open reserves of {openReserves:0.00} remain. Confirm closing with open reserves and give a justification note.");
        }
    }

    private void Apply(ClaimStatus target, StatusChangeRequest request)
    {
        var from = Status;
        Status = target;

        switch (target)
        {
            case ClaimStatus.Open when from == ClaimStatus.Draft && AssignedHandlerId is null:
                AssignedHandlerId = request.ActorUserId;
                break;
            case ClaimStatus.Closed or ClaimStatus.Withdrawn:
                ClosedAt = request.Now;
                ClosureReason = request.Reason;
                break;
            case ClaimStatus.Reopened:
                ClosedAt = null;
                ClosureReason = null;
                break;
        }

        Touch(request.Now);
        Raise(new ClaimStatusChanged(this, from, target, request.Reason, request.Now));
    }

    // ------------------------------------------------------------------ reserves

    /// <summary>
    /// Opens or changes a reserve component (spec 6, BR-R-01/02/05, BR-C-06). Small transactions are
    /// approved at once; larger ones wait for the role given by <see cref="ReserveAuthority"/>.
    /// </summary>
    public ReserveSubmission SubmitReserve(
        ReserveComponentType componentType,
        ReserveTransactionType transactionType,
        decimal? amount,
        string changeReason,
        Guid? submittedBy,
        DateTimeOffset now)
    {
        if (Id == Guid.Empty)
        {
            throw new InvalidOperationException("Add the claim to its repository before submitting reserves, so its key is assigned.");
        }

        EnsureNotTerminal();
        if (PolicyId is null)
        {
            throw new DomainException("PolicyId", ClaimRules.NoPolicyForReserves, ClaimRules.NoPolicyLinked);
        }

        var component = _reserveComponents.SingleOrDefault(c => c.Component == componentType);
        var delta = ResolveDelta(component, componentType, transactionType, amount);

        component ??= OpenComponent(componentType);
        component.EnsureBalanceAllows(delta);

        var requiredRole = ReserveAuthority.RequiredApprovalRole(delta);
        var exceedsCap = WouldExceedCap(component, delta);
        if (exceedsCap)
        {
            // BR-R-05: above the cap a Manager must approve, whatever the transaction size.
            requiredRole = UserRole.Manager;
        }

        var transaction = component.Submit(transactionType, delta, changeReason.Trim(), submittedBy, requiredRole, now);
        Touch(now);

        var warnings = new List<string>();
        if (exceedsCap && !ReserveLimitOverride)
        {
            warnings.Add(ClaimRules.ReserveCapExceeded);
        }

        return new ReserveSubmission(component, transaction, warnings);
    }

    /// <summary>
    /// PUT semantics for a reserve (assessment 3.3.3): set the component to <paramref name="newAmount"/>.
    /// Recorded as an Adjust transaction for the difference, with the usual authority checks.
    /// </summary>
    public ReserveSubmission SetReserveAmount(Guid componentId, decimal newAmount, string changeReason, Guid? submittedBy, DateTimeOffset now)
    {
        var component = _reserveComponents.SingleOrDefault(c => c.Id == componentId)
            ?? throw new DomainException("ReserveComponentId", "Reserve component was not found on this claim.");

        var delta = newAmount - component.CurrentAmount;
        if (delta == 0)
        {
            throw new DomainException("ReserveAmount", $"The {component.Component} reserve is already {newAmount:0.00}.");
        }

        return SubmitReserve(component.Component, ReserveTransactionType.Adjust, delta, changeReason, submittedBy, now);
    }

    public ReserveHistory ApproveReserve(Guid transactionId, Guid approverId, UserRole? approverRole, DateTimeOffset now)
    {
        EnsureNotTerminal();
        var (component, transaction) = FindPending(transactionId);

        if (transaction.SubmittedByUserId == approverId)
        {
            throw new DomainException("ReserveApproval", ClaimRules.SelfApproval, "BR-R-03");
        }

        EnsureAuthority(transaction, approverRole);

        if (WouldExceedCap(component, transaction.Amount) && !ReserveLimitOverride)
        {
            throw new DomainException("ReserveAmount", ClaimRules.ReserveCapExceeded, "BR-R-05");
        }

        component.Approve(transaction, approverId, now);
        Touch(now);
        return transaction;
    }

    public ReserveHistory RejectReserve(Guid transactionId, Guid rejectorId, UserRole? rejectorRole, string reason, DateTimeOffset now)
    {
        var (component, transaction) = FindPending(transactionId);
        EnsureAuthority(transaction, rejectorRole);
        component.Reject(transaction, rejectorId, reason.Trim(), now);
        Touch(now);
        return transaction;
    }

    /// <summary>Spec 6.4: only the submitter may retract, and only while it is pending.</summary>
    public ReserveHistory RetractReserve(Guid transactionId, Guid userId, DateTimeOffset now)
    {
        var (component, transaction) = FindPending(transactionId);
        if (transaction.SubmittedByUserId != userId)
        {
            throw new DomainException("ReserveRetract", "Only the user who submitted this reserve transaction can retract it.");
        }

        component.Retract(transaction, now);
        Touch(now);
        return transaction;
    }

    /// <summary>Puts a transaction whose GL posting failed back in the queue (retry button, spec 11.3).</summary>
    public ReserveHistory RetryReservePosting(Guid transactionId, DateTimeOffset now)
    {
        var component = _reserveComponents.SingleOrDefault(c => c.History.Any(h => h.Id == transactionId))
            ?? throw new DomainException("TransactionId", "Reserve transaction was not found on this claim.");
        var transaction = component.GetTransaction(transactionId);
        if (transaction.PostingStatus != GlPostingStatus.Failed)
        {
            throw new DomainException("PostingStatus", "Only failed GL postings can be retried.");
        }

        component.RequeuePosting(transaction, now);
        Touch(now);
        return transaction;
    }

    private static decimal ResolveDelta(
        ClaimReserveComponent? component, ReserveComponentType componentType, ReserveTransactionType type, decimal? amount)
    {
        var allowsNegative = componentType == ReserveComponentType.SubrogationRecoverable;
        switch (type)
        {
            case ReserveTransactionType.Add:
                if (amount is null || amount == 0 || (!allowsNegative && amount < 0))
                {
                    throw new DomainException("ReserveAmount", ClaimRules.ReserveAmountMustBePositive, "BR-R-01");
                }
                return amount.Value;

            case ReserveTransactionType.Adjust:
                if (component is null)
                {
                    throw new DomainException("ReserveComponent", $"There is no {componentType} reserve to adjust; use Add to open it.");
                }
                if (amount is null || amount == 0)
                {
                    throw new DomainException("ReserveAmount", "Adjustment amount must not be zero.", "BR-R-01");
                }
                return amount.Value;

            case ReserveTransactionType.Reverse:
                if (component is null || component.CurrentAmount == 0)
                {
                    throw new DomainException("ReserveComponent", $"There is no outstanding {componentType} reserve to reverse.");
                }
                return -component.CurrentAmount;

            default:
                throw new DomainException("TransactionType", "Invalid reserve transaction type.");
        }
    }

    private ClaimReserveComponent OpenComponent(ReserveComponentType componentType)
    {
        var component = new ClaimReserveComponent(this, componentType);
        _reserveComponents.Add(component);
        return component;
    }

    private bool WouldExceedCap(ClaimReserveComponent component, decimal delta)
    {
        if (component.AllowsNegativeBalance || delta <= 0)
        {
            return false;
        }

        return ApprovedGrossReserves + delta > ReserveAuthority.ClaimReserveCap;
    }

    private (ClaimReserveComponent Component, ReserveHistory Transaction) FindPending(Guid transactionId)
    {
        var component = _reserveComponents.SingleOrDefault(c => c.History.Any(h => h.Id == transactionId))
            ?? throw new DomainException("TransactionId", "Reserve transaction was not found on this claim.");
        var transaction = component.GetTransaction(transactionId);
        if (!transaction.IsPending)
        {
            throw new DomainException("ApprovalStatus",
                $"Reserve transaction is {transaction.ApprovalStatus}; only PendingApproval transactions can be changed.");
        }

        return (component, transaction);
    }

    private static void EnsureAuthority(ReserveHistory transaction, UserRole? role)
    {
        var required = transaction.RequiredApprovalRole ?? UserRole.Supervisor;
        if (!role.IsAtLeast(UserRole.Supervisor) || !role.IsAtLeast(required))
        {
            throw new DomainException("ReserveApproval", ClaimRules.NoAuthority, "BR-R-02");
        }
    }

    // ------------------------------------------------------------------ helpers

    private void AttachPolicy(Policy policy)
    {
        PolicyId = policy.Id;
        Policy = policy;
        PolicyNumber = policy.PolicyNumber;
        ClientName = policy.ClientName;
    }

    private void EnsureNotTerminal()
    {
        if (IsTerminal)
        {
            throw new DomainException("Status", $"Claim is {Status}; it cannot be changed. Reopen it first.");
        }
    }

    private static void Add(Dictionary<string, List<string>> errors, string key, string message)
    {
        if (!errors.TryGetValue(key, out var list))
        {
            errors[key] = list = [];
        }

        list.Add(message);
    }
}

/// <summary>Who asks for a status change, why, and whether open reserves are knowingly left (CC-04).</summary>
public sealed record StatusChangeRequest(
    Guid? ActorUserId,
    UserRole? ActorRole,
    string? Reason,
    bool ConfirmOpenReserves,
    DateTimeOffset Now);

/// <summary>Result of a reserve submission, with non-blocking warnings (BR-R-05).</summary>
public sealed record ReserveSubmission(ClaimReserveComponent Component, ReserveHistory Transaction, IReadOnlyList<string> Warnings);
