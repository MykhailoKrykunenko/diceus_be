-- Spec 14.2: the application account must not be able to UPDATE or DELETE audit rows.
-- Run once per environment after `dotnet ef database update`, as an administrator.
-- Replace claims_app with the database user the API connects as (in Azure SQL with managed identity:
-- the App Service name, created with CREATE USER [<app-name>] FROM EXTERNAL PROVIDER).
--
-- This is the third layer of protection: the API only writes through IAuditLogService, the EF save
-- interceptor rejects changes to ClaimAuditLog rows, and the TR_ClaimAuditLog_AppendOnly trigger
-- rejects UPDATE and DELETE from any client.

DECLARE @appUser sysname = N'claims_app';

IF DATABASE_PRINCIPAL_ID(@appUser) IS NULL
    THROW 50001, 'Database user not found. Set @appUser to the account the API uses.', 1;

DECLARE @sql nvarchar(max) = N'
GRANT SELECT, INSERT ON [dbo].[ClaimAuditLog] TO ' + QUOTENAME(@appUser) + N';
DENY UPDATE, DELETE ON [dbo].[ClaimAuditLog] TO ' + QUOTENAME(@appUser) + N';';

EXEC sys.sp_executesql @sql;
