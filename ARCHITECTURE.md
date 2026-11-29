# Claims Module: Architecture

> Status: complete and deployed. Backend (database, domain model, CQRS handlers, API, documents,
> GL posting and SLA jobs), Angular front end ([diceus_fe](https://github.com/MykhailoKrykunenko/diceus_fe)),
> CI/CD with GitHub Actions and Azure deployment. Live: [API / Swagger](https://diceus-claims-api-akwsgk.azurewebsites.net/swagger),
> [front end](https://polite-field-0fe47b40f.4.azurestaticapps.net). How AI was used: [AI-WORKFLOW.md](AI-WORKFLOW.md).

## 1. Solution structure

```
ClaimsModule.sln
├── src/
│   ├── ClaimsModule.Domain          Entities, enums, domain events. No dependencies.
│   ├── ClaimsModule.Application     MediatR commands/queries, FluentValidation, AutoMapper profiles,
│   │                                abstractions (IUnitOfWork, ICurrentUser, ICurrentTenant, IClaimNumberGenerator).
│   ├── ClaimsModule.Persistence     EF Core DbContext, IEntityTypeConfiguration classes, migrations,
│   │                                seed data, save interceptor, claim number generator.
│   ├── ClaimsModule.Infrastructure  External services: document storage (Azure Blob / local), Hangfire jobs.
│   └── ClaimsModule.API             Controllers, middleware, mock JWT, request context (user / tenant / correlation id).
├── tests/
│   ├── ClaimsModule.Domain.Tests        Unit tests: state machine, reserve authority, rules.
│   ├── ClaimsModule.Persistence.Tests   Schema tests against a real SQL Server (LocalDB).
│   └── ClaimsModule.Api.Tests           End-to-end HTTP tests (WebApplicationFactory + LocalDB).
├── db/InitialCreate.sql             Idempotent script generated from the migrations (schema + seed).
├── db/deploy/app-user.sql           Least-privilege SQL user for the API (run by the pipeline).
├── infra/                           Bicep template and one-time Azure + GitHub setup script.
├── .github/workflows/               CI (build, tests on SQL Server) and backend deployment.
└── docker-compose.yml               SQL Server 2022 + Azurite for local development.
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
| PK `UNIQUEIDENTIFIER DEFAULT NEWSEQUENTIALID()` | `HasSequentialGuidKey("{Entity}Id")`. The column default is `NEWSEQUENTIALID()`; EF also generates the value client-side with its SQL Server sequential GUID generator (decision 21). |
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

9. **`Amount` is a signed delta; balances are filled when the transaction takes effect.** `PreviousBalance` / `NewBalance` are NULL while pending and set on auto-approval or approval, so they are correct even if other transactions were approved in between. A check constraint enforces `NewBalance = PreviousBalance + Amount`. API semantics: `Add` opens or increases a component (amount > 0, or non-zero for `SubrogationRecoverable`); `Adjust` carries a signed non-zero delta; `Reverse` ignores the amount and brings the component back to zero. The authority threshold applies to `|Amount|` of the single transaction (spec 6.3), so a large decrease also needs approval. A change that would take a non-subrogation balance below zero is rejected at submission and again at approval, because other transactions may have been approved in between.

10. **`CurrentAmount` is stored, not computed on read.** The FRS calls it "computed". It is a projection of `ReserveHistory` updated in the same transaction as the ledger row, protected by the component's `RowVer`, so concurrent approvals cannot lose an update. Pending amounts are summed from the ledger when needed. A check constraint keeps it non-negative except for `SubrogationRecoverable`.

11. **`ReserveId` in the idempotency key means `ReserveComponentId`.** `ChangeSequence` is monotonic per component, so the pair `Reserve:{ReserveComponentId}:Change:{ChangeSequence}` identifies one change. It is a **persisted computed column** with a unique index: the database derives it, it cannot drift from the row, and it exists even when component and first transaction are inserted in one save. `(ReserveComponentId, ChangeSequence)` is also unique, and `ClaimReserveComponents.LastChangeSequence` (under `RowVer`) allocates the next number.

12. **No soft delete on `ReserveHistory` and `ClaimAuditLog`.** The FRS asks for soft delete on all transactional tables, but these two are ledgers: deleting a row (even softly) would falsify balances or history. Corrections are new rows (`Reverse` transaction, new audit event).

13. **Audit log append-only, enforced three times.** (a) Written only through `IAuditLogService`; (b) the save interceptor throws on any update or delete of an `IAppendOnly` entity; (c) an `INSTEAD OF UPDATE, DELETE` trigger in SQL Server rejects tampering from any client. Spec 14.2 also asks that the application account has no UPDATE/DELETE rights; in Azure SQL that is a `DENY UPDATE, DELETE ON dbo.ClaimAuditLog TO <app user>` in the deployment step, since the migration does not know the deployment's user name. No FK on `CreatedByUserId`, so system actors (Hangfire) and future user clean-up never block the log.

14. **Claim numbers: counter table + `MERGE ... WITH (HOLDLOCK) ... OUTPUT`.** The FRS allows a `SEQUENCE` or a counter table but also says "no gaps". A `SEQUENCE` leaks values on rollback, so a counter row per `(OrganisationId, Year)` is incremented inside the claim-creation transaction: a failed insert rolls the number back. `HOLDLOCK` serialises concurrent callers and makes the first claim of a year safe. The cost is that claim creations in one tenant serialise on that row until commit, which is acceptable at FNOL volumes. The generator refuses to run outside a transaction. The counter resets each year because the year is part of the number. Soft-deleted claims keep their numbers, and the unique index on `(OrganisationId, ClaimNumber)` is not filtered by `IsDeleted`. A check constraint enforces the `CLM-YYYY-NNNNNNN` format.

15. **Validation issues are persisted (`ClaimValidationIssues`).** The FRS says warnings must be "resolved or acknowledged" before Draft → Open, critical issues block opening and closing (CC-02), and there is a `VALIDATION_ISSUE_ADDED` audit event. That needs state per issue: `Open / Acknowledged / Resolved`, who and when.

16. **Two kinds of "removed" for parties.** `IsActive = false` is the business removal from spec 10.1 (still shown as inactive in the Parties tab, audited as `PARTY_REMOVED`); `IsDeleted` is the technical soft delete. The "last active Claimant" check uses `(ClaimId, PartyRole, IsActive)`, which is indexed.

17. **Reference data is per tenant.** BR-C-05 speaks of "the organisation's directory", so `CauseOfLossCodes`, `Policies`, `Users` and `ClaimStatusTransitions` carry `OrganisationId`. `LossEvents` references cause codes through the composite key `(OrganisationId, Code)`, so a claim can never point at another tenant's code.

18. **Policy status is seeded but dates are authoritative.** `POL-2024-001002` ended on 2026-05-31 and is seeded as `Expired`. BR-C-02 compares the loss date with `EffectiveDate` / `ExpirationDate` (`Policy.Covers`), never with `Status`.

19. **Manager override (BR-R-05) is stored on the claim**: `ReserveLimitOverride`, `ReserveLimitOverrideByUserId`, `ReserveLimitOverrideAt`, with an audit event.

20. **AutoMapper 16** is used because 14.x has known high-severity advisories. Versions 15+ need a licence key (free Community licence); it is read from `AutoMapper:LicenseKey`, and without one AutoMapper only logs a warning. **MediatR stays on 12.5**, the last version under the original licence, as the assessment asks for 12+.

21. **Keys are generated client-side as sequential GUIDs; the database default stays.** Domain events are dispatched inside the save, before the INSERT, and their audit rows need the claim's key. EF's `SequentialGuidValueGenerator` produces GUIDs ordered the way SQL Server sorts them, so the index benefit of `NEWSEQUENTIALID()` is kept, and the column default still serves rows written outside EF.

22. **FNOL rejects what cannot be stored and persists what is merely incomplete.** The FRS lists "loss date in the future", "invalid cause code" and "no claimant" all as Critical. It also says a claim with critical issues stays in Draft, and its error example (10.4) is a 422 for a future loss date. Resolution: request-level rules (future loss date, description under 20 characters, unknown or inactive cause code, unknown policy) are FluentValidation rules in the MediatR pipeline and return 422 with nothing stored. Completeness gaps that a Draft may legitimately have become persisted `ClaimValidationIssues`: no Claimant (Critical, BR-C-03), no policy (Warning, BR-C-06), loss date outside the policy period (Warning, BR-C-02), no risk objects (Warning). Issues resolve themselves when the data is fixed; warnings can also be acknowledged with a note. `POST /api/claims/{id}/validate` re-runs the rules (spec 5.4) and also re-checks the cause code, which may have been deactivated since FNOL.

23. **Draft to Open assigns the handler.** The FRS says an Open claim has an assigned handler. If none was given at FNOL, the user who opens the claim becomes the handler.

24. **`ClosureReason` holds the reason a claim ended**, for both Closed and Withdrawn. Every status change also writes its reason to the audit log.

25. **Reopened is passed through, not stayed in.** Closed to Reopened needs Supervisor and a reason; the claim then moves straight on to Open in the same save, and both changes are audited. Reopened to Open is marked `AUTOMATIC` in the transitions table and cannot be requested by a client.

26. **Closing with open reserves (CC-04) needs an explicit confirmation.** If any component still has a positive balance, closing is refused with a `CC-04` entry until the request sends `confirmOpenReserves: true` and a non-empty reason, which is stored as the closure note.

27. **The claim cap (BR-R-05) counts gross exposure.** The $10,000,000 limit is checked against the sum of approved positive balances, excluding `SubrogationRecoverable`, so an expected recovery cannot be used to lift the cap. A submission that would cross the cap always needs a Manager (even under $10,000) and returns a warning. Approval is refused until a Manager sets the override on the claim (`POST /api/claims/{id}/reserve-limit-override`).

28. **Rejecting needs the same authority as approving.** The FRS gives approve and reject to Supervisor or Manager, so a Supervisor cannot reject a transaction that needs Manager approval. Rejecting your own transaction is allowed; retracting is the normal route for that.

29. **Reserve and party changes touch the claim.** They update the claim's `UpdatedAt`, which moves its `RowVer`. Two concurrent reserve operations on one claim therefore cannot both pass the cap check: the second gets HTTP 409. It also restarts the SLA clock, since the claim was worked on.

30. **GL jobs are enqueued after commit.** The job must never run for a transaction that rolled back, and the idempotency key is a computed column that exists only after the INSERT. Event handlers register the enqueue with `IPostCommitActions`, and the unit of work runs those actions after the commit. If the process dies in between, the posting stays `Pending` and visible; a sweep job for that case is a possible addition.

31. **`Idempotency-Key` is handled by middleware.** For POST, PUT and DELETE under `/api`, the first request stores an in-progress record (unique per tenant and key) and then its response. A repeat with the same body replays it with `Idempotent-Replayed: true`; a repeat while the first is still running gets 409; the same key with a different body gets 422. Responses with status 500 or above are not stored, so the client can retry. Records expire after 24 hours.

32. **Mock authentication issues real JWTs.** `POST /api/auth/token` signs a token for one of the seeded users (claims `sub`, `role`, `org`, `name`). The API validates Bearer tokens normally, so moving to a real identity provider changes configuration, not code. The signing key comes from `Jwt:SigningKey`; `appsettings.Development.json` holds a local-only key.

33. **Documents keep the spec path and never overwrite.** Files go to `claim-documents/{organisationId}/{claimId}/{sanitisedFilename}` (BR-D-01). Because two uploads may share a name, a repeat gets ` (2)`, ` (3)` and so on before the extension. Sanitising keeps only the last path segment, collapses `..`, and allows letters, digits, space and `.-_()`.

34. **Bytes first, then metadata, with compensation.** The upload handler stores the file before saving the `ClaimDocuments` row, so a row never points at a missing file. If the save fails, the file is deleted again. Uploads are allowed in any claim status, because paperwork often arrives after closure.

35. **Upload validation checks type and extension together.** Only PDF, JPEG, PNG, DOCX, XLSX, TXT and CSV up to 50 MB are accepted, and the file extension must match the declared content type, so `photo.png` sent as `application/pdf` is refused.

36. **The local provider imitates SAS links.** With `Storage:Provider = LocalFileSystem`, a download link is `/api/files/{token}`, where the token is the storage path sealed with ASP.NET Data Protection and limited to one hour. It needs no Bearer token, like a SAS link, and a changed or expired token gets 404. With Azure Blob the link is a real read-only SAS, signed with the account key, or with a user delegation key under managed identity.

37. **The SLA job scans all tenants on purpose.** It is a system job, so it bypasses the tenant filter (not the soft-delete check) and writes each organisation's audit rows inside that tenant's scope. "Not updated for 48 hours" uses `UpdatedAt`, or `CreatedAt` for claims never updated; party, reserve and document activity counts as an update (decision 29). The job never changes status (decision 3), skips claims flagged in the last 24 hours, and runs with `DisableConcurrentExecution` so two servers cannot flag the same claim twice.

38. **`PUT /api/claims/{id}/reserves/{reserveId}` sets a target amount.** The assessment asks for "change the amount"; the request carries the new amount and the server records an `Adjust` for the difference, with the authority check on that difference. Asking for the current amount is a 422.

39. **Validation error keys are the spec's field names.** Validators use `OverridePropertyName`, so errors arrive under `LossDate`, `ReserveAmount`, `PolicyId`, `File` and so on, matching spec 8 and 10.4.

## 5. CQRS flow

```
HTTP request
  -> CorrelationIdMiddleware (X-Correlation-Id) -> JWT authentication -> IdempotencyMiddleware
  -> Controller (thin: route + body to a command or query)
  -> MediatR pipeline: ValidationBehaviour runs the FluentValidation validators (422 on failure)
  -> Command handler
       loads the aggregate through IClaimRepository
       calls a domain method (Claim.SubmitReserve, Claim.ChangeStatus, ...) that enforces the rules and raises events
       IUnitOfWork.SaveChangesAsync:
         1. publish domain events through MediatR
              AuditTrailHandlers -> IAuditLogService adds ClaimAuditLog rows to the same context
              GlPostingHandlers  -> IGlPostingScheduler registers a post-commit enqueue
         2. one SaveChanges (interceptor stamps audit columns, tenant, soft delete)
         3. after commit: post-commit actions (Hangfire enqueue)
  -> Query handler
       IReadStore: untracked IQueryable + AutoMapper ProjectTo, so only the needed columns are read
  -> ApiExceptionHandler
       ValidationException / DomainException -> 422 (spec 10.4 body, plus ruleCode / allowedTransitions)
       NotFoundException -> 404, ConcurrencyConflictException -> 409, UnauthenticatedException -> 401
```

Commands change state; queries only read. The Application layer has no EF Core reference.
`CreateClaimCommand` runs inside `ExecuteInTransactionAsync`, because the claim number counter is raw SQL that
must commit or roll back with the claim. Under the retry strategy a transient failure restarts the whole unit
with a cleared change tracker.

## 6. Domain events

| Event | Raised by | Handled by |
|---|---|---|
| `ClaimCreated` | `Claim.Register` | Audit `CLAIM_CREATED` |
| `ClaimStatusChanged` | `Claim.ChangeStatus` | Audit `STATUS_CHANGED`, plus `CLAIM_CLOSED` / `CLAIM_REOPENED` |
| `ClaimPolicyLinked` | `Claim.LinkPolicy` | Audit `POLICY_LINKED` |
| `ClaimPartyAdded` / `ClaimPartyRemoved` | `Claim.AddParty` / `RemoveParty` | Audit `PARTY_ADDED` / `PARTY_REMOVED` |
| `ValidationIssueRaised` / `ValidationIssueAcknowledged` | issue sync / `AcknowledgeIssue` | Audit `VALIDATION_ISSUE_ADDED` / `VALIDATION_ISSUE_ACKNOWLEDGED` |
| `ReserveLimitOverrideSet` | `Claim.SetReserveLimitOverride` | Audit `RESERVE_LIMIT_OVERRIDE_SET` |
| `ReserveTransactionSubmitted` | `ClaimReserveComponent.Submit` | Audit `RESERVE_CREATED` |
| `ReserveTransactionApproved` | auto-approval or `Approve` | Audit `RESERVE_AUTO_APPROVED` / `RESERVE_APPROVED`; schedule the GL job |
| `ReserveTransactionRejected` / `Retracted` | `Reject` / `Retract` | Audit `RESERVE_REJECTED` (reason in OldValue) / `RESERVE_RETRACTED` |
| `ReservePostingRequeued` | `Claim.RetryReservePosting` | Audit `GL_POSTING_REQUEUED`; schedule the GL job again |

Events carry entity references, and handlers read keys at dispatch time. Dispatch repeats until no handler
raises new events (bounded at 10 rounds).

## 7. Background jobs

**`PostGlReserveChangeJob`** (Hangfire fire-and-forget, `[AutomaticRetry(Attempts = 5)]`). Arguments: organisation,
`ReserveHistoryId`, `ClaimId`, `IdempotencyKey`. It runs inside an `AmbientContext` scope for its tenant, so query
filters and audit stamping work without an HTTP request. In one transaction it:

1. loads the transaction, and skips it if it does not exist, does not match the key, or is already `Posted`;
2. runs `UPDATE ReserveHistory SET PostingStatus = 'Posted', PostingJobId, PostedAt WHERE id = @id AND ApprovalStatus IN (AutoApproved, Approved) AND PostingStatus IN (Pending, Failed)`;
3. only if that UPDATE changed a row, writes the `GL_POSTING_SIMULATED` audit entry (Dr "Change in Outstanding Reserves" / Cr "Outstanding Loss Reserves", amount, key, job id) and commits.

A re-run, or two runs at the same moment, find nothing to update and exit, so the audit trail never gets a duplicate.
If the body throws, the transaction rolls back the status and the audit row together, and Hangfire retries.
On the last retry the job sets `PostingStatus = Failed` and writes `GL_POSTING_FAILED`; `POST .../reserves/{txnId}/retry-posting`
queues it again.

**`SlaMonitoringJob`** (recurring, `*/15 * * * *` UTC, registered at start-up): finds Draft and Open claims not updated
for 48 hours whose last `SLA_BREACH_DETECTED` is older than 24 hours (one query, using the
`(OrganisationId, Status, UpdatedAt)` and `(ClaimId, EventType, CreatedAt)` indexes), and writes
"Claim has not been updated in 48 hours" to each one's audit log. Status is not changed. See decision 37.

Hangfire keeps its state in the `HangFire` schema of the same database and creates those tables itself.
`BackgroundJobs:Enabled = false` switches it off (used by the tests); the dashboard is at `/hangfire` in Development only.

## 8. Persistence mechanics

- **Unit of Work.** `ClaimsDbContext` implements `IUnitOfWork`: event dispatch, one SaveChanges, post-commit actions. `ExecuteInTransactionAsync` wraps work in one transaction under the SQL Server retry strategy.
- **Repositories** load whole aggregates for commands (`IClaimRepository.GetForUpdateAsync`, split query). Reads use `IReadStore`.
- **Save interceptor** (`AuditingSaveChangesInterceptor`): stamps `CreatedAt` / `UpdatedAt` / `UserCreated` / `UserModified`, stamps `OrganisationId` on insert and forbids changing it, converts deletes into soft deletes, rejects changes to append-only rows.
- **Query filters** are built once per entity type from the `ITenantOwned` / `ISoftDeletable` markers and read the tenant from the context instance, so each request sees only its organisation.

## 9. API surface

| Area | Endpoints |
|---|---|
| Auth (mock) | `GET /api/auth/users`, `POST /api/auth/token` |
| Claims | `POST /api/claims`, `GET /api/claims`, `GET /api/claims/{id}`, `PUT /api/claims/{id}/status`, `GET /api/claims/{id}/audit`, `PUT /api/claims/{id}/policy`, `PUT /api/claims/{id}/notes`, `POST /api/claims/{id}/validate`, `POST /api/claims/{id}/validation-issues/{issueId}/acknowledge`, `POST /api/claims/{id}/reserve-limit-override` |
| Parties | `POST /api/claims/{id}/parties`, `DELETE /api/claims/{id}/parties/{partyId}` |
| Reserves | `POST /api/claims/{id}/reserves`, `PUT /api/claims/{id}/reserves/{reserveId}`, `GET /api/claims/{id}/reserves`, `POST .../reserves/{txnId}/approve`, `.../reject`, `.../retract`, `.../retry-posting` |
| Documents | `POST /api/claims/{id}/documents` (multipart), `GET /api/claims/{id}/documents` (with one-hour links), `GET /api/files/{token}` (local provider only) |
| Reference | `GET /api/reference/cause-of-loss-codes?perilCategory=`, `GET /api/reference/claim-statuses`, `GET /api/policies/search?q=`, `GET /api/policies/{id}/coverage` |

Role checks happen in two places. `[Authorize(Roles = ...)]` on approve, reject and override gives a handler 403 straight away;
the domain then checks the exact authority for the amount (422 with the spec message) and self-approval.

## 10. Verification

- `ClaimsModule.Domain.Tests` (26): authority thresholds, auto-approval, pending without a balance change, self-approval, Supervisor vs Manager limits, reject and resubmit, retract by the submitter only, policy required before reserves, negative balances only for subrogation, adjust and reverse, the claim cap with override, and the state machine (invalid transitions with the allowed list, open conditions, acknowledged warnings, withdrawal reason, pending payment, closure CC-01 to CC-04, reopen to open, last-claimant protection).
- `ClaimsModule.Persistence.Tests` (6): gap-free parallel claim numbers, rollback, soft delete, tenant isolation, append-only audit (EF and SQL trigger), computed idempotency key.
- `ClaimsModule.Api.Tests` (19): file-name sanitising; document upload, de-duplicated names, listing with a working one-hour link that rejects a tampered token, `DOCUMENT_UPLOADED` audit; refused file types; the SLA job flags a stale claim once across two runs and leaves its status alone; `PUT` reserve as an adjustment with authority; 401 without a token; FNOL in one call with its audit trail; 422 body in the spec format; invalid transition lists the allowed statuses; an expired-policy warning blocks opening until acknowledged; supervisor approval, 403 for a handler, 422 for self-approval, reserve totals; the GL job run twice writes one audit row; `Idempotency-Key` replay, and reuse with a different body; reference data and policy search.
- Manual check with Hangfire running: an FNOL with a $4,000 initial reserve was auto-approved and posted by a real Hangfire job within seconds.

## 11. Azure architecture and delivery

```
Browser ──> Static Web App (Angular, Free)
   │
   └──HTTPS + Bearer JWT──> App Service (Linux, .NET 9, F1 Free; B1 + Always On optional)
                               ├─ API + Swagger + Hangfire server (GL posting, SLA monitoring)
                               ├─ managed identity ──> Key Vault (connection string, JWT key, licence)
                               ├─ managed identity ──> Blob Storage "claim-documents" (private)
                               └─ SQL login claims_app ──> Azure SQL (business data + HangFire schema)
Browser ──user delegation SAS (1 h, read-only)──> Blob Storage
```

- **Infrastructure as code:** `infra/main.bicep` describes every resource, setting and role assignment; `infra/setup-azure.ps1` deploys it once and wires GitHub to Azure.
- **No stored cloud credentials:** GitHub Actions signs in with OpenID Connect; the API reaches Key Vault and Storage with its managed identity; the storage account has shared keys turned off.
- **Least privilege in SQL:** migrations run as the administrator from the pipeline only. The API's `claims_app` user can read and write data, create tables only in its own `HangFire` schema, and is denied UPDATE and DELETE on the audit log (decision 13).
- **Pipeline:** CI runs every test against SQL Server 2022 in a container and fails on vulnerable packages or on a model change without a migration. Deployment runs only after CI passes on `main`: EF Core migration bundle, app user script, App Service deployment, then a smoke test of `/health` (which includes a database check), Swagger and an anonymous API call. The runner's IP is allowed through the SQL firewall only for the migration steps.
- **Checked locally:** the Bicep template compiles; both workflows pass actionlint (with shellcheck); the full test suite passes against SQL Server 2022 in Docker; the migration bundle and `app-user.sql` applied twice to a fresh database, and the API running as `claims_app` passed `/health`, created a claim, posted a GL job through Hangfire (which created its tables in its own schema), while `UPDATE ClaimAuditLog` and `CREATE TABLE dbo.*` were refused for that user.

## 12. Front end

Separate repository [diceus_fe](https://github.com/MykhailoKrykunenko/diceus_fe), deployed to the Static Web App.

| Concern | Choice and reason |
|---|---|
| Framework | Angular 22, standalone components, signals, zoneless change detection, `OnPush` everywhere. |
| UI | Angular Material 3 with a custom palette (navy primary, amber tertiary); status chip colours follow spec 11.1. |
| State | Services + signals, no NgRx: each screen has a small store (`claims-list.store.ts`, `claim-detail.store.ts`). The state is per screen and short-lived, so a global store would add ceremony without benefit. |
| API access | Only through the typed layer in `core/api` (`ApiClient`, `ClaimsApi`, `ReferenceApi`); models mirror the backend DTOs and enums. `ApiClient` turns errors into `ApiError` (with the 422 field errors) and shows a snackbar with a severity level. |
| Auth (mock) | `AuthService` gets a JWT from `POST /api/auth/token` for the chosen seeded user; `authInterceptor` adds `Bearer` to every API call and retries once on 401. The role switcher is in the toolbar. Approve / Reject are rendered only for Supervisor and Manager; the server re-checks. |
| Routing | Lazy route sets `claims-list`, `fnol-intake`, `claim-detail` (spec 11.4). The selected detail tab is kept in `?tab=` so links and Back restore it. |
| Forms | Reactive Forms. FNOL is a 3-step stepper; each step is validated before Next, which is disabled with the first error as a tooltip. Server 422 errors are mapped back onto the fields. The authority indicator reuses the same thresholds as the backend (`shared/domain/reserve-authority.ts`). |
| i18n | Transloco; every UI text, including enum labels, is in `public/i18n/en.json`. |
| Runtime config | `config.json` (`apiBaseUrl`) is read before bootstrap, so one build runs against any API; the pipeline writes it. |
| Structure | `core/` (singletons), `shared/` (domain helpers, form parts, UI), `features/` (lazy screens). Each component has its own folder with `.ts` / `.html` / `.scss`; folders export through `index.ts`, imports use `@core/*` and `@shared/*`, and ESLint `no-restricted-imports` forbids deep imports. |
| Quality gates | ESLint (angular-eslint + template accessibility), Stylelint, Prettier, Vitest; Husky + lint-staged on pre-commit; `npm run check` runs all of them in CI before the build. |

Deliberate deviation: spec 11.3 says Download opens the SAS link in a new tab. The client downloads the file through
the fresh one-hour link and saves it in place, falling back to opening the link if the storage refuses a cross-origin
request. Bytes still never pass through the API.

## 13. Next steps

- A sweep job for GL postings left `Pending` after a crash (decision 30); Application Insights.
- B1 with Always On (`-AppServiceSku B1`) for a production-like environment, so the SLA job runs while nobody uses the app.
