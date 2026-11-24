namespace ClaimsModule.Domain.Enums;

// All enums are stored as NVARCHAR strings (value conversion), never as integers,
// so the data stays readable and reordering members cannot corrupt it.

public enum ClaimStatus
{
    Draft,
    Open,
    UnderInvestigation,
    PendingPayment,
    Closed,
    Reopened,
    Withdrawn
}

public enum ClaimSeverity { Minor, Standard, Critical, Catastrophic }

public enum PartyRole { Claimant, Insured, ThirdParty, Witness, Attorney }

public enum PartyType { Person, Company }

public enum AssetType { Vehicle, Property, Person, Equipment, Other }

public enum ReserveComponentType { Indemnity, Expense, ALAE, SubrogationRecoverable }

public enum ReserveComponentStatus { Active, Closed }

public enum ReserveTransactionType { Add, Adjust, Reverse }

public enum ReserveApprovalStatus { AutoApproved, PendingApproval, Approved, Rejected, Cancelled }

/// <summary>NotQueued: waiting for approval, no GL job yet. Pending: job queued. Cancelled: rejected or retracted.</summary>
public enum GlPostingStatus { NotQueued, Pending, Posted, Failed, Cancelled }

public enum PolicyStatus { Active, Expired, Cancelled }

public enum PerilCategory { Property, Auto, Liability, Weather, Equipment, Crime, General }

public enum UserRole { Handler, Supervisor, Manager }

public enum DocumentType { PoliceReport, MedicalReport, Invoice, Photo, Estimate, Correspondence, Other }

public enum ValidationSeverity { Warning, Critical }

public enum ValidationIssueStatus { Open, Acknowledged, Resolved }
