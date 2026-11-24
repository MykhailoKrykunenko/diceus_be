using ClaimsModule.Domain.Entities;
using ClaimsModule.Persistence.Seed;
using ClaimsModule.Persistence.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClaimsModule.Persistence.Tests;

[Collection(DatabaseCollection.Name)]
public sealed class SchemaTests(DatabaseFixture fixture)
{
    // Each test uses its own year so counters do not interfere.

    [Fact]
    public async Task Claim_numbers_are_unique_and_gap_free_under_parallel_requests()
    {
        const int year = 2031;
        const int requests = 40;

        var numbers = await Task.WhenAll(Enumerable.Range(0, requests).Select(async _ =>
        {
            await using var db = fixture.CreateContext();
            var generator = new ClaimNumberGenerator(db, TimeProvider.System);
            return await db.ExecuteInTransactionAsync(ct => generator.NextAsync(SeedData.DefaultOrganisationId, year, ct));
        }));

        var expected = Enumerable.Range(1, requests).Select(n => ClaimNumberGenerator.Format(year, n));
        Assert.Equal(expected.Order(), numbers.Order());
    }

    [Fact]
    public async Task Rolled_back_claim_does_not_consume_a_number()
    {
        const int year = 2032;
        await using var db = fixture.CreateContext();
        var generator = new ClaimNumberGenerator(db, TimeProvider.System);

        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            Assert.Equal("CLM-2032-0000001", await generator.NextAsync(SeedData.DefaultOrganisationId, year));
            await tx.RollbackAsync();
        }

        var next = await db.ExecuteInTransactionAsync(ct => generator.NextAsync(SeedData.DefaultOrganisationId, year, ct));
        Assert.Equal("CLM-2032-0000001", next);
    }

    [Fact]
    public async Task Generator_refuses_to_run_outside_a_transaction()
    {
        await using var db = fixture.CreateContext();
        var generator = new ClaimNumberGenerator(db, TimeProvider.System);

        await Assert.ThrowsAsync<InvalidOperationException>(() => generator.NextAsync(SeedData.DefaultOrganisationId, 2033));
    }

    [Fact]
    public async Task Claim_graph_saves_with_database_keys_tenant_and_audit_columns_and_is_soft_deleted()
    {
        Guid claimId;
        await using (var db = fixture.CreateContext())
        {
            var policy = await db.Policies.SingleAsync(p => p.PolicyNumber == "POL-2024-001001");
            var loss = new LossEvent(Guid.Empty, DateTimeOffset.UtcNow.AddDays(-2), "Rear-end collision on the M6 near junction 4.",
                "COL-VEH-COL", "M6 J4", 12_500.1234m, DateTimeOffset.UtcNow, null);
            var claim = new Claim(Guid.Empty, "CLM-2034-0000001", DateTimeOffset.UtcNow, policy, loss);

            db.Claims.Add(claim);
            await db.SaveChangesAsync();

            claimId = claim.Id;
            Assert.NotEqual(Guid.Empty, claimId);
            Assert.Equal(SeedData.DefaultOrganisationId, claim.OrganisationId);
            Assert.Equal(SeedData.DefaultOrganisationId, loss.OrganisationId);
            Assert.NotEqual(default, claim.CreatedAt);
            Assert.NotEmpty(claim.RowVer);
            Assert.Equal(SeedData.HandlerAliceId, db.Entry(claim).Property<Guid?>("UserCreated").CurrentValue);
        }

        // Another tenant cannot see it.
        await using (var other = fixture.CreateContext(Guid.NewGuid()))
        {
            Assert.False(await other.Claims.AnyAsync(c => c.Id == claimId));
        }

        // Delete becomes a soft delete; the number stays taken.
        await using (var db = fixture.CreateContext())
        {
            var claim = await db.Claims.Include(c => c.LossEvent).SingleAsync(c => c.Id == claimId);
            Assert.Equal(12_500.1234m, claim.LossEvent.EstimatedLossAmount);
            db.Claims.Remove(claim);
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext())
        {
            Assert.False(await db.Claims.AnyAsync(c => c.Id == claimId));
            var deleted = await db.Claims.IgnoreQueryFilters().SingleAsync(c => c.Id == claimId);
            Assert.True(deleted.IsDeleted);
            Assert.NotNull(db.Entry(deleted).Property<DateTimeOffset?>("DeletedAt").CurrentValue);
            Assert.True(await db.LossEvents.IgnoreQueryFilters().AnyAsync(l => l.ClaimId == claimId && l.IsDeleted));
        }
    }

    [Fact]
    public async Task Audit_log_is_append_only_in_ef_and_in_sql()
    {
        await using var db = fixture.CreateContext();
        var claimId = await CreateClaimAsync(db, "CLM-2035-0000001");

        var entry = new ClaimAuditLog(Guid.Empty, claimId, "CLAIM_CREATED", "Claim created", DateTimeOffset.UtcNow,
            SeedData.HandlerAliceId, Guid.NewGuid());
        db.ClaimAuditLog.Add(entry);
        await db.SaveChangesAsync();
        Assert.NotEqual(Guid.Empty, entry.Id);

        db.ClaimAuditLog.Remove(entry);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());

        var sqlError = await Assert.ThrowsAsync<SqlException>(() =>
            db.Database.ExecuteSqlRawAsync("UPDATE ClaimAuditLog SET Description = N'tampered'"));
        Assert.Contains("append-only", sqlError.Message);
        await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM ClaimAuditLog"));
    }

    [Fact]
    public async Task Reserve_idempotency_key_is_derived_by_the_database()
    {
        await using var db = fixture.CreateContext();
        var claimId = await CreateClaimAsync(db, "CLM-2036-0000001");
        var org = SeedData.DefaultOrganisationId;

        var componentId = (await db.Database.SqlQuery<Guid>($"""
            INSERT INTO ClaimReserveComponents (OrganisationId, ClaimId, Component, Status, CreatedAt)
            OUTPUT inserted.ReserveComponentId AS [Value]
            VALUES ({org}, {claimId}, N'Indemnity', N'Active', SYSUTCDATETIME())
            """).ToListAsync()).Single();

        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO ReserveHistory (OrganisationId, ReserveComponentId, ClaimId, TransactionType, Amount,
                ApprovalStatus, ChangeReason, PostingStatus, ChangeSequence, CreatedAt)
            VALUES ({org}, {componentId}, {claimId}, N'Add', 5000, N'AutoApproved', N'Initial reserve', N'Pending', 1, SYSUTCDATETIME())
            """);

        var history = await db.ReserveHistory.SingleAsync(h => h.ReserveComponentId == componentId);
        Assert.Equal($"Reserve:{componentId}:Change:1", history.IdempotencyKey);

        // The same (component, sequence) cannot be written twice.
        await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO ReserveHistory (OrganisationId, ReserveComponentId, ClaimId, TransactionType, Amount,
                ApprovalStatus, ChangeReason, PostingStatus, ChangeSequence, CreatedAt)
            VALUES ({org}, {componentId}, {claimId}, N'Add', 100, N'AutoApproved', N'Duplicate', N'Pending', 1, SYSUTCDATETIME())
            """));
    }

    private static async Task<Guid> CreateClaimAsync(ClaimsDbContext db, string number)
    {
        var loss = new LossEvent(Guid.Empty, DateTimeOffset.UtcNow.AddDays(-1), "Kitchen fire spread to the dining area.",
            "COL-FIRE", null, null, DateTimeOffset.UtcNow, null);
        var claim = new Claim(Guid.Empty, number, DateTimeOffset.UtcNow, null, loss);
        db.Claims.Add(claim);
        await db.SaveChangesAsync();
        return claim.Id;
    }
}
