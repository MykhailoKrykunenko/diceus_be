-- Least-privilege database user for the API (spec 14.2). Run by the deployment pipeline after the
-- migrations, as the server administrator, against the ClaimsModule database. Idempotent.
-- __APP_PASSWORD__ is replaced by the pipeline from a secret; it must not contain single quotes.
--
-- What the API can do:
--   * read and write business tables (db_datareader, db_datawriter);
--   * create Hangfire's own tables, but only inside the HangFire schema it owns;
--   * never UPDATE or DELETE ClaimAuditLog (explicit DENY; the trigger blocks it too).
-- Schema changes (EF migrations) are run by the pipeline with the administrator login, not by the API.

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'claims_app')
    CREATE USER [claims_app] WITH PASSWORD = N'__APP_PASSWORD__';
ELSE
    ALTER USER [claims_app] WITH PASSWORD = N'__APP_PASSWORD__';

ALTER ROLE db_datareader ADD MEMBER [claims_app];
ALTER ROLE db_datawriter ADD MEMBER [claims_app];

IF SCHEMA_ID(N'HangFire') IS NULL
    EXEC (N'CREATE SCHEMA [HangFire] AUTHORIZATION [claims_app]');
ELSE
    ALTER AUTHORIZATION ON SCHEMA::[HangFire] TO [claims_app];

GRANT CREATE TABLE TO [claims_app];

DENY UPDATE, DELETE ON [dbo].[ClaimAuditLog] TO [claims_app];
