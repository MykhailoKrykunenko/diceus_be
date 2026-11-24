# Claims Module: Architecture

> Status: solution skeleton and database design are in place. Endpoint business logic,
> Hangfire jobs, blob storage and the Angular front end come next. Sections marked
> *(planned)* describe intent, not yet code.

## 1. Solution structure

```
ClaimsModule.sln
├── src/
│   ├── ClaimsModule.Domain          Entities, enums, domain events. No dependencies.
│   ├── ClaimsModule.Application     MediatR commands/queries, FluentValidation, AutoMapper profiles,
│   │                                abstractions (IUnitOfWork, ICurrentUser, ICurrentTenant, IClaimNumberGenerator).
│   ├── ClaimsModule.Persistence     EF Core DbContext, IEntityTypeConfiguration classes, migrations,
│   │                                seed data, save interceptor, claim number generator.
│   ├── ClaimsModule.Infrastructure  External services: blob storage, Hangfire jobs (planned).
│   └── ClaimsModule.API             Controllers, middleware, request context (user / tenant / correlation id).
├── tests/
│   └── ClaimsModule.Persistence.Tests   Integration tests against a real SQL Server (LocalDB).
└── db/InitialCreate.sql             Idempotent script generated from the migrations (schema + seed).
```

Dependencies point inwards: `API → Application, Persistence, Infrastructure`; `Persistence, Infrastructure → Application → Domain`.
The Application layer has no EF Core reference; it talks to storage through `IUnitOfWork` and repositories.

The assessment (section 2.4) lists five projects, including a separate **Persistence** project, so the
solution follows that layout rather than folding EF Core into Infrastructure.

## 2. Data model

### 2.1 Tables

| Table | Kind | Purpose |
|---|---|---|
| Organisations | reference | Tenant. One seeded organisation. |
| Users | reference | Mock-auth staff (2 handlers, 1 supervisor, 1 manager) so "submitted by / approved by" resolve to names and roles. |
| Policies | reference | Simulated policies from spec 5.5. `CoverageTypes` is a JSON array. |
| CauseOfLossCodes | reference | Spec 5.6, unique per tenant on `(OrganisationId, Code)`. |
| ClaimStatusTransitions | reference | The state machine of spec 4.2 as data (12 edges). |
| **Claims** | aggregate root | One row per claim. `RowVer` for optimistic concurrency. |
| LossEvents | child (1:1) | Loss date, description, location, cause, estimate. |
| ClaimParties | child | Claimant, Insured, ThirdParty, Witness, Attorney. |
| ClaimRiskObjects | child | Damaged assets. |
| **ClaimReserveComponents** | aggregate root | One line per component type per claim. `RowVer`. |
| ReserveHistory | ledger | Every reserve transaction; the source of truth for balances. |
| ClaimDocuments | child | Metadata; bytes are in blob storage. |
| ClaimValidationIssues | child | Persisted Critical / Warning findings that gate transitions. |
| ClaimAuditLog | journal | Append-only event log. |
| ClaimNumberSequences | technical | Gap-free claim number counter per (organisation, year). |
| IdempotencyRecords | technical | Stored responses for `Idempotency-Key` requests. |

### 2.2 Relationships

```
Organisations 1─* (every business table, FK OrganisationId)

Policies 0..1─* Claims *─0..1 Users (AssignedHandler)
Claims 1─1 LossEvents *─1 CauseOfLossCodes   (composite FK: OrganisationId + Code)
Claims 1─* ClaimParties
Claims 1─* ClaimRiskObjects
Claims 1─* ClaimDocuments
Claims 1─* ClaimValidationIssues
Claims 1─* ClaimReserveComponents 1─* ReserveHistory
Claims 1─* ReserveHistory            (denormalised ClaimId, NO ACTION)
Claims 1─* ClaimAuditLog             (NO ACTION: the log outlives anything)
ReserveHistory / ClaimDocuments / ... *─0..1 Users (submitted, approved, rejected, uploaded, resolved by)
```

## 3. Conventions (spec section 15)

| Rule | How it is implemented |
|---|---|
| PK `UNIQUEIDENTIFIER DEFAULT NEWSEQUENTIALID()` | `HasSequentialGuidKey("{Entity}Id")`. Keys are store-generated; EF reads them back after insert. |
| Money `DECIMAL(19,4)` | Model-wide convention `Properties<decimal>().HavePrecision(19, 4)`. |
| Time `DATETIMEOFFSET(7)`, UTC | All timestamps are `DateTimeOffset`; values come from `TimeProvider.GetUtcNow()`. Policy dates are `DATE` (`DateOnly`) as spec 9.10 says. |
| Enums | Stored as `NVARCHAR(50)` strings via value conversion. Readable data, and reordering enum members cannot corrupt it. |
| Booleans `BIT NOT NULL DEFAULT 0` | Model-wide loop sets the default on every `bool`. |
| Soft delete | `IsDeleted` (property) + `DeletedAt` (shadow). The interceptor turns `Remove()` into an update; cascades become soft cascades. |
| Audit columns | `CreatedAt` / `UpdatedAt` are properties (queries need them, e.g. SLA). `UserCreated` / `UserModified` are shadow properties set by the interceptor. |
| Tenant | `OrganisationId NOT NULL` + FK to Organisations on every business table; stamped on insert, immutable afterwards. |
| Global filters | One combined filter per entity: `!IsDeleted && OrganisationId == current tenant`. |
| Concurrency | `RowVer ROWVERSION` on Claims and ClaimReserveComponents. |
| Configuration | Fluent API only (`IEntityTypeConfiguration<T>`), no data annotations. |
| Seed data | `HasData` with fixed GUIDs and timestamps, so migrations are reproducible. Application logic never references seed GUIDs; the default tenant comes from `Tenancy:DefaultOrganisationId`. |

## 4. Decisions where the documents disagree or are silent

1. **`OrganisationId`, not `OrganizationEntityId`.** The FRS (15.1, 9.1) and the assessment (3.2, A.4) use different names. The FRS is the detailed spec and uses `OrganisationId` consistently, so that name is used.

2. **Reserve component types: `Indemnity, Expense, ALAE, SubrogationRecoverable`.** The assessment appendix lists `IndemnityReserve / ExpenseReserve / RecoveryReserve / LitigationReserve`. The FRS (6.2, 9.5) is normative for this task. `ALAE` covers what the appendix calls litigation cost.

3. **SLA job does not change the status.** The assessment (3.5) says to mark claims `SlaBreached`; the FRS (12.2) says explicitly "do not change the status" and lists no `SlaBreached` status in the state machine. Following the FRS: the breach is an audit event only, de-duplicated within 24 h with an index on `(ClaimId, EventType, CreatedAt)`.

4. **Loss data lives in `LossEvents`, not on `Claims`.** The assessment lists `LossDate` and `CauseOfLossCode` as key fields of Claims; the FRS puts them in LossEvents. The model follows the FRS (1:1, unique `ClaimId`). The dashboard joins the two; `(OrganisationId, LossDate)` is indexed for the date filter.

5. **`ClaimType` kept on Claims** (assessment 3.2) as nullable NVARCHAR(50): the line of business, one of the policy's coverage types. The FRS `Severity` column is kept too.

6. **State machine as data: `ClaimStatusTransitions`.** The assessment asks for the table; the FRS defines the edges. Each row says whether the edge exists, the lowest role that may take it, and whether a reason is required. Conditions that need data (closure checks, approved reserve, claimant present) are domain code referenced by `GuardCode`. Draft → Closed is deliberately absent (assessment BR-C-06). The table is per tenant, so an organisation could enable Draft → Open → Closed shortcuts by configuration.

7. **Roles are hierarchical.** Manager ⊇ Supervisor ⊇ Handler (FRS section 3: "everything a handler can, plus..."). `RequiredRole = Supervisor` therefore admits managers too.

8. **Reserve ledger: "insert-only" applies to the money, not to the workflow.** The FRS says reserve rows are never updated, but also that approval changes their status and the GL job sets `PostingStatus = Posted`. Resolution: `Amount`, `ChangeSequence`, `TransactionType`, `ChangeReason` and the submitter never change; workflow columns move forward only (`PendingApproval → Approved | Rejected | Cancelled`, `Pending → Posted | Failed`). Any change to the amount is a new row. Rejected and cancelled rows stay in history.

9. **`Amount` is a signed delta; balances are filled when the transaction takes effect.** `PreviousBalance` / `NewBalance` are NULL while pending and set on auto-approval or approval, so they are correct even if other transactions were approved in between. A check constraint enforces `NewBalance = PreviousBalance + Amount`. Planned API semantics: `Add` and `Adjust` carry a non-zero delta, `Reverse` brings the component back to zero; the authority threshold is applied to `|Amount|` of the single transaction (spec 6.3).

10. **`CurrentAmount` is stored, not computed on read.** The FRS calls it "computed". It is a projection of `ReserveHistory` updated in the same transaction as the ledger row, protected by the component's `RowVer`, so concurrent approvals cannot lose an update. Pending amounts are summed from the ledger when needed. A check constraint keeps it non-negative except for `SubrogationRecoverable`.

11. **`ReserveId` in the idempotency key means `ReserveComponentId`.** `ChangeSequence` is monotonic per component, so the pair `Reserve:{ReserveComponentId}:Change:{ChangeSequence}` identifies one change. It is a **persisted computed column** with a unique index: the database derives it, it cannot drift from the row, and it exists even when component and first transaction are inserted in one save. `(ReserveComponentId, ChangeSequence)` is also unique, and `ClaimReserveComponents.LastChangeSequence` (under `RowVer`) allocates the next number.

12. **No soft delete on `ReserveHistory` and `ClaimAuditLog`.** The FRS asks for soft delete on all transactional tables, but these two are ledgers: deleting a row (even softly) would falsify balances or history. Corrections are new rows (`Reverse` transaction, new audit event).

13. **Audit log append-only, enforced three times.** (a) Written only through `IAuditLogService` *(planned)*; (b) the save interceptor throws on any update or delete of an `IAppendOnly` entity; (c) an `INSTEAD OF UPDATE, DELETE` trigger in SQL Server rejects tampering from any client. Spec 14.2 also asks that the application account has no UPDATE/DELETE rights; in Azure SQL that is a `DENY UPDATE, DELETE ON dbo.ClaimAuditLog TO <app user>` in the deployment step, since the migration does not know the deployment's user name. No FK on `CreatedByUserId`, so system actors (Hangfire) and future user clean-up never block the log.

14. **Claim numbers: counter table + `MERGE ... WITH (HOLDLOCK) ... OUTPUT`.** The FRS allows a `SEQUENCE` or a counter table but also says "no gaps". A `SEQUENCE` leaks values on rollback, so a counter row per `(OrganisationId, Year)` is incremented inside the claim-creation transaction: a failed insert rolls the number back. `HOLDLOCK` serialises concurrent callers and makes the first claim of a year safe. The cost is that claim creations in one tenant serialise on that row until commit, which is acceptable at FNOL volumes. The generator refuses to run outside a transaction. The counter resets each year because the year is part of the number. Soft-deleted claims keep their numbers, and the unique index on `(OrganisationId, ClaimNumber)` is not filtered by `IsDeleted`. A check constraint enforces the `CLM-YYYY-NNNNNNN` format.

15. **Validation issues are persisted (`ClaimValidationIssues`).** The FRS says warnings must be "resolved or acknowledged" before Draft → Open, critical issues block opening and closing (CC-02), and there is a `VALIDATION_ISSUE_ADDED` audit event. That needs state per issue: `Open / Acknowledged / Resolved`, who and when.

16. **Two kinds of "removed" for parties.** `IsActive = false` is the business removal from spec 10.1 (still shown as inactive in the Parties tab, audited as `PARTY_REMOVED`); `IsDeleted` is the technical soft delete. The "last active Claimant" check uses `(ClaimId, PartyRole, IsActive)`, which is indexed.

17. **Reference data is per tenant.** BR-C-05 speaks of "the organisation's directory", so `CauseOfLossCodes`, `Policies`, `Users` and `ClaimStatusTransitions` carry `OrganisationId`. `LossEvents` references cause codes through the composite key `(OrganisationId, Code)`, so a claim can never point at another tenant's code.

18. **Policy status is seeded but dates are authoritative.** `POL-2024-001002` ended on 2026-05-31 and is seeded as `Expired`. BR-C-02 compares the loss date with `EffectiveDate` / `ExpirationDate` (`Policy.Covers`), never with `Status`.

19. **Manager override (BR-R-05) is stored on the claim**: `ReserveLimitOverride`, `ReserveLimitOverrideByUserId`, `ReserveLimitOverrideAt`, with an audit event.

20. **AutoMapper 16** is used because 14.x has known high-severity advisories. Versions 15+ need a licence key (free Community licence); it is read from `AutoMapper:LicenseKey`, and without one AutoMapper only logs a warning. **MediatR stays on 12.5**, the last version under the original licence, as the assessment asks for 12+.

## 5. Persistence mechanics

- **Unit of Work.** `ClaimsDbContext` implements `IUnitOfWork`. `ExecuteInTransactionAsync` wraps work in one transaction under the SQL Server retry strategy; it is needed whenever raw SQL (the claim number counter) and EF changes must commit together.
- **Save interceptor** (`AuditingSaveChangesInterceptor`): stamps `CreatedAt` / `UpdatedAt` / `UserCreated` / `UserModified`, stamps `OrganisationId` on insert and forbids changing it, converts deletes into soft deletes, rejects changes to append-only rows.
- **Query filters** are built once per entity type from the `ITenantOwned` / `ISoftDeletable` markers and read the tenant from the context instance, so each request sees only its organisation. `IgnoreQueryFilters()` is used deliberately (e.g. to show soft-deleted rows in tests).

## 6. Verification so far

`tests/ClaimsModule.Persistence.Tests` builds a fresh database from the migrations and checks:

- 40 parallel claim number allocations produce exactly 1..40 with no duplicates or gaps;
- a rolled-back allocation does not consume a number, and allocation outside a transaction is refused;
- a claim graph saves with database-generated keys, tenant, audit columns and `RowVer`; another tenant cannot see it; deleting it is a soft delete that cascades to the loss event;
- the audit log rejects update and delete both in EF and in raw SQL (trigger);
- `ReserveHistory.IdempotencyKey` is derived by the database and `(component, sequence)` cannot repeat.

## 7. Next steps (planned)

- CQRS handlers for FNOL, status transitions, parties, reserves; domain methods on `Claim` and `ClaimReserveComponent`; domain events (`ClaimCreated`, `ReserveApproved`, ...) dispatched after save and turned into audit rows.
- `IAuditLogService`, error middleware (422 shape of spec 10.4), mock JWT auth, `Idempotency-Key` middleware.
- Hangfire: `PostGLReserveChangeJob` (idempotent on the key above), `SlaMonitoringJob` every 15 minutes.
- `IStorageService` with Azure Blob and local file system implementations.
- Angular front end, CI/CD, Azure deployment.
