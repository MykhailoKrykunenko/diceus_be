using System.Linq.Expressions;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClaimsModule.Persistence;

public sealed class ClaimsDbContext(DbContextOptions<ClaimsDbContext> options, ICurrentTenant tenant)
    : DbContext(options), IUnitOfWork
{
    public DbSet<Organisation> Organisations => Set<Organisation>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<CauseOfLossCode> CauseOfLossCodes => Set<CauseOfLossCode>();
    public DbSet<ClaimStatusTransition> ClaimStatusTransitions => Set<ClaimStatusTransition>();
    public DbSet<Claim> Claims => Set<Claim>();
    public DbSet<LossEvent> LossEvents => Set<LossEvent>();
    public DbSet<ClaimParty> ClaimParties => Set<ClaimParty>();
    public DbSet<ClaimRiskObject> ClaimRiskObjects => Set<ClaimRiskObject>();
    public DbSet<ClaimReserveComponent> ClaimReserveComponents => Set<ClaimReserveComponent>();
    public DbSet<ReserveHistory> ReserveHistory => Set<ReserveHistory>();
    public DbSet<ClaimDocument> ClaimDocuments => Set<ClaimDocument>();
    public DbSet<ClaimValidationIssue> ClaimValidationIssues => Set<ClaimValidationIssue>();
    public DbSet<ClaimAuditLog> ClaimAuditLog => Set<ClaimAuditLog>();
    public DbSet<ClaimNumberSequence> ClaimNumberSequences => Set<ClaimNumberSequence>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    /// <summary>Read by the global query filter; EF re-evaluates it for every query on this context instance.</summary>
    public Guid CurrentOrganisationId => tenant.OrganisationId;

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Money: DECIMAL(19,4) everywhere, never money/float (spec 15.1).
        configurationBuilder.Properties<decimal>().HavePrecision(19, 4);

        // Enums as NVARCHAR(50) strings (value conversion).
        StoreAsString<ClaimStatus>(configurationBuilder);
        StoreAsString<ClaimSeverity>(configurationBuilder);
        StoreAsString<PartyRole>(configurationBuilder);
        StoreAsString<PartyType>(configurationBuilder);
        StoreAsString<AssetType>(configurationBuilder);
        StoreAsString<ReserveComponentType>(configurationBuilder);
        StoreAsString<ReserveComponentStatus>(configurationBuilder);
        StoreAsString<ReserveTransactionType>(configurationBuilder);
        StoreAsString<ReserveApprovalStatus>(configurationBuilder);
        StoreAsString<GlPostingStatus>(configurationBuilder);
        StoreAsString<PolicyStatus>(configurationBuilder);
        StoreAsString<PerilCategory>(configurationBuilder);
        StoreAsString<UserRole>(configurationBuilder);
        StoreAsString<DocumentType>(configurationBuilder);
        StoreAsString<ValidationSeverity>(configurationBuilder);
        StoreAsString<ValidationIssueStatus>(configurationBuilder);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClaimsDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            // BIT NOT NULL DEFAULT 0 (spec 15.1). A false default is safe with EF's sentinel:
            // true is always sent explicitly, false falls back to the column default.
            foreach (var property in entityType.GetProperties().Where(p => p.ClrType == typeof(bool)))
            {
                property.SetDefaultValue(false);
            }

            var filter = BuildGlobalFilter(entityType.ClrType);
            if (filter is not null)
            {
                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(filter);
            }
        }
    }

    /// <summary>
    /// One combined filter per entity: tenant isolation and soft delete (EF allows a single filter per type).
    /// Use IgnoreQueryFilters() deliberately, e.g. for the claim number uniqueness check across deleted rows.
    /// </summary>
    private LambdaExpression? BuildGlobalFilter(Type clrType)
    {
        var isTenantOwned = typeof(ITenantOwned).IsAssignableFrom(clrType);
        var isSoftDeletable = typeof(ISoftDeletable).IsAssignableFrom(clrType);
        if (!isTenantOwned && !isSoftDeletable)
        {
            return null;
        }

        var entity = Expression.Parameter(clrType, "e");
        Expression? body = null;

        if (isSoftDeletable)
        {
            body = Expression.Not(Expression.Property(entity, nameof(ISoftDeletable.IsDeleted)));
        }

        if (isTenantOwned)
        {
            var sameTenant = Expression.Equal(
                Expression.Property(entity, nameof(ITenantOwned.OrganisationId)),
                Expression.Property(Expression.Constant(this), nameof(CurrentOrganisationId)));
            body = body is null ? sameTenant : Expression.AndAlso(body, sameTenant);
        }

        return Expression.Lambda(body!, entity);
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is not null)
        {
            return await work(cancellationToken);
        }

        // The retry strategy re-runs the whole unit, so the work delegate must be safe to repeat.
        var strategy = Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await Database.BeginTransactionAsync(ct);
            var result = await work(ct);
            await transaction.CommitAsync(ct);
            return result;
        }, cancellationToken);
    }

    private static void StoreAsString<TEnum>(ModelConfigurationBuilder builder) where TEnum : struct, Enum =>
        builder.Properties<TEnum>().HaveConversion<string>().HaveMaxLength(ConfigurationsMaxCodeLength);

    private const int ConfigurationsMaxCodeLength = 50;
}
