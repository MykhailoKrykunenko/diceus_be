using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Persistence;
using ClaimsModule.Persistence.Interceptors;
using ClaimsModule.Persistence.Seed;
using Microsoft.EntityFrameworkCore;

namespace ClaimsModule.Persistence.Tests;

/// <summary>
/// Creates a throw-away SQL Server database from the real migrations (LocalDB by default,
/// override with the CLAIMS_TEST_SQLSERVER environment variable) and drops it afterwards.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    private readonly string _connectionString;

    public DatabaseFixture()
    {
        var server = Environment.GetEnvironmentVariable("CLAIMS_TEST_SQLSERVER")
            ?? "Server=(localdb)\\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True";
        _connectionString = $"{server};Database=ClaimsModule_Tests_{Guid.NewGuid():N}";
    }

    public ClaimsDbContext CreateContext(Guid? organisationId = null, Guid? userId = null)
    {
        var tenant = new FixedTenant(organisationId ?? SeedData.DefaultOrganisationId);
        var user = new FixedUser(userId ?? SeedData.HandlerAliceId);
        var options = new DbContextOptionsBuilder<ClaimsDbContext>()
            .UseSqlServer(_connectionString)
            .AddInterceptors(new AuditingSaveChangesInterceptor(user, tenant, TimeProvider.System))
            .Options;
        return new ClaimsDbContext(options, tenant);
    }

    public async Task InitializeAsync()
    {
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = CreateContext();
        await db.Database.EnsureDeletedAsync();
    }

    private sealed record FixedTenant(Guid OrganisationId) : ICurrentTenant;

    private sealed record FixedUser(Guid? UserId) : ICurrentUser
    {
        public UserRole? Role => UserRole.Handler;
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "database";
}
