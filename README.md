# Claims Module: FNOL and Reserve Management

A vertical slice of an insurance claims system: First Notice of Loss intake, the claim status workflow,
reserves with authority-based approval, simulated General Ledger posting, supporting documents and an
append-only audit log. Backend in .NET 9 (Clean Architecture, CQRS with MediatR, EF Core, Hangfire);
CI/CD with GitHub Actions to Azure; the Angular front end is in progress.

Design and the reasoning behind it: [ARCHITECTURE.md](ARCHITECTURE.md).

## Prerequisites

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 9.0.3xx | pinned in `global.json` |
| SQL Server | LocalDB, SQL Server 2022 or Azure SQL | LocalDB ships with Visual Studio; Docker works too |
| Docker | optional | `docker-compose.yml` starts SQL Server and Azurite |

`dotnet-ef` is a local tool: run `dotnet tool restore` once.

## Run locally (LocalDB)

```powershell
dotnet tool restore
dotnet ef database update -p src/ClaimsModule.Persistence -s src/ClaimsModule.Persistence
dotnet run --project src/ClaimsModule.API
```

Swagger opens at http://localhost:5050/swagger. The Hangfire dashboard is at http://localhost:5050/hangfire (Development only).

### Signing in (mock authentication)

1. `GET /api/auth/users` lists the seeded users.
2. `POST /api/auth/token` with `{ "userName": "alice.handler" }` returns a JWT.
3. In Swagger, click **Authorize** and paste the `accessToken`.

| User | Role | Can approve |
|---|---|---|
| `alice.handler`, `ben.handler` | Handler | nothing (reserves up to $10,000 are auto-approved) |
| `carol.supervisor` | Supervisor | up to $100,000 |
| `david.manager` | Manager | up to $10,000,000, plus the claim limit override |

Nobody can approve their own reserve transaction.

## Run with Docker (SQL Server + Azurite)

```powershell
docker compose up -d
$env:ConnectionStrings__ClaimsDb = "Server=localhost,14333;Database=ClaimsModule;User Id=sa;Password=Claims_Dev_Pass123!;TrustServerCertificate=True"
$env:Storage__Provider = "AzureBlob"
$env:Storage__AzureBlob__ConnectionString = "UseDevelopmentStorage=true"
dotnet ef database update -p src/ClaimsModule.Persistence -s src/ClaimsModule.Persistence
dotnet run --project src/ClaimsModule.API
```

## Configuration

Settings come from `appsettings.json`, environment variables (`Section__Key`) or user secrets.
Never put real keys in `appsettings.json`; locally use `dotnet user-secrets set "<key>" "<value>" --project src/ClaimsModule.API`.

| Key | Example | Purpose |
|---|---|---|
| `ConnectionStrings:ClaimsDb` | `Server=(localdb)\MSSQLLocalDB;Database=ClaimsModule;Trusted_Connection=True;TrustServerCertificate=True` | Database for the app and Hangfire |
| `Tenancy:DefaultOrganisationId` | `6f1c2a3e-8b4d-4c11-9e2a-0d5b7c3f9a01` | Tenant when a token carries no `org` claim (the seeded organisation) |
| `Jwt:SigningKey` | 32+ random characters | Signs mock JWTs. A local-only key is in `appsettings.Development.json` |
| `Jwt:Issuer`, `Jwt:Audience`, `Jwt:LifetimeMinutes` | `claims-module`, `claims-module-ui`, `480` | Token settings |
| `AutoMapper:LicenseKey` | (secret) | AutoMapper Community licence; without it AutoMapper only logs a warning |
| `BackgroundJobs:Enabled` | `true` | Turns Hangfire on or off |
| `Storage:Provider` | `LocalFileSystem` or `AzureBlob` | Document storage provider |
| `Storage:ContainerName` | `claim-documents` | Blob container / top folder |
| `Storage:AzureBlob:ConnectionString` | `UseDevelopmentStorage=true` | Azure Storage with account key (or Azurite) |
| `Storage:AzureBlob:AccountUrl` | `https://<account>.blob.core.windows.net` | Alternative: managed identity, SAS signed with a user delegation key |
| `Storage:LocalFileSystem:RootPath` | `uploads` | Folder for the local provider |
| `Storage:LocalFileSystem:PublicBaseUrl` | `http://localhost:5050` | Base of download links for the local provider |
| `Cors:Origins` | `["http://localhost:4200"]` | Front-end origins |

## Database, migrations and seed data

- Schema and seed data come only from EF Core migrations (`src/ClaimsModule.Persistence/Migrations`). `dotnet ef database update` builds a clean database from scratch.
- Seeded through `HasData`: one organisation, four users, the five policies of spec 5.5, the ten cause-of-loss codes of spec 5.6, and the twelve status transitions of spec 4.2.
- `db/InitialCreate.sql` is the same migration as an idempotent SQL script. Regenerate it with
  `dotnet ef migrations script -i -p src/ClaimsModule.Persistence -s src/ClaimsModule.Persistence -o db/InitialCreate.sql`.
- `db/deploy/app-user.sql` creates the least-privilege `claims_app` user (with `DENY UPDATE, DELETE` on the audit log); the deployment pipeline runs it after every migration.
- Hangfire creates its own tables in the `HangFire` schema on first start.

## Tests

```powershell
dotnet test
```

Integration tests create a throw-away database on LocalDB (set `CLAIMS_TEST_SQLSERVER` to use another server, without a database name) and delete it afterwards.

| Project | What it covers |
|---|---|
| `ClaimsModule.Domain.Tests` | State machine, closure conditions, reserve authority, self-approval, claim cap |
| `ClaimsModule.Persistence.Tests` | Gap-free claim numbers under concurrency, soft delete, tenant isolation, append-only audit log |
| `ClaimsModule.Api.Tests` | End-to-end HTTP: FNOL, 422 error format, approvals, GL job idempotency, Idempotency-Key, documents, SLA job |

## Implemented

- **FNOL** (`POST /api/claims`): claim, loss event, parties, risk objects and an optional initial reserve in one transaction, with a gap-free `CLM-YYYY-NNNNNNN` number.
- **Claims list and detail** with filters and paging, audit log, validation issues, policy linking, notes.
- **Status workflow** from a configurable state machine: invalid transitions return 422 with the allowed next statuses; opening and closing check their conditions.
- **Reserves**: open, adjust, reverse, set a new amount; auto-approval up to $10,000, Supervisor up to $100,000, Manager above; reject, retract; $10,000,000 claim limit with a Manager override.
- **GL posting simulation**: an idempotent Hangfire job per approved reserve transaction.
- **Documents**: upload to Azure Blob or the local file system, one-hour read-only download links.
- **SLA monitoring**: a Hangfire job every 15 minutes flags claims not updated for 48 hours.
- **Audit log**: every significant action, append-only, with correlation ids.
- **API conventions**: mock JWT auth, 422 error body per spec, `Idempotency-Key` support, Swagger.

## CI/CD and Azure deployment

### Pipelines (GitHub Actions)

| Workflow | Trigger | What it does |
|---|---|---|
| `.github/workflows/ci.yml` | push to `main`, pull requests | Build, vulnerable-package check, "migrations match the model" check, all tests against SQL Server 2022 in a service container |
| `.github/workflows/deploy-backend.yml` | CI succeeded on `main`, or by hand | Publish the API and an EF Core migration bundle; open the SQL firewall for the runner; apply migrations; ensure the least-privilege `claims_app` user; close the firewall; deploy to App Service; smoke-test `/health`, Swagger and `/api/auth/users` |

Azure sign-in uses OpenID Connect (federated credentials), so no Azure password or publish profile is stored in GitHub.

### Azure resources (`infra/main.bicep`)

| Resource | Tier | Role |
|---|---|---|
| App Service (Linux, .NET 9) | F1 Free by default (works on Free Trial); B1 with `-AppServiceSku B1` | API, Swagger, Hangfire jobs |
| Azure SQL Database | Basic | Data and Hangfire state |
| Storage account | Standard LRS | `claim-documents` container, private, Entra ID only (no account keys) |
| Key Vault | Standard, RBAC | Connection string, JWT key, AutoMapper licence, read by the API through Key Vault references |
| Static Web App | Free | Front end (next step) |

The API's managed identity has *Key Vault Secrets User* on the vault and *Storage Blob Data Contributor* on the
storage account; document links are user delegation SAS. The API connects to SQL as `claims_app`
(`db/deploy/app-user.sql`): read/write on business tables, its own `HangFire` schema, and `DENY UPDATE, DELETE` on the
audit log. Migrations run as the SQL administrator from the pipeline only.

### First-time setup

Needs Azure CLI (`az login`), Owner or User Access Administrator on the subscription, and optionally GitHub CLI (`gh auth login`).

```powershell
./infra/setup-azure.ps1 -SubscriptionId <subscription-guid> -ResourceGroup rg-diceus-claims -NamePrefix diceus-claims -GitHubRepo <owner>/<repo>
```

The script deploys the Bicep template with generated secrets, creates the GitHub Actions identity with federated
credentials for `main` and the `production` environment (Contributor on the resource group only), and sets the
repository variables and secrets (or prints them if `gh` is missing). Then push to `main`, or run
"Deploy backend to Azure" by hand.

Resources go to `-Location` (default `swedencentral`; West Europe often refuses new subscriptions with
"region is currently not accepting new customers"). The Static Web App takes `-StaticWebAppLocation`
(default `eastus2`), since it exists only in a few regions.

Running cost is about 5 USD per month (SQL Basic) on F1. F1 has no Always On: the app sleeps after about 20 idle minutes and wakes on the next request, so the recurring SLA job runs only while it is awake; GL posting jobs are unaffected because a request wakes the app. Free Trial subscriptions have a B1 quota of 0. With `-AppServiceSku B1` (about 13 USD per month more) Always On and App Service health checks are enabled.
