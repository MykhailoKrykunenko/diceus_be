using System.Linq.Expressions;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Application.Common.Exceptions;
using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Entities;
using ClaimsModule.Domain.Enums;
using ClaimsModule.Persistence.Services;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ClaimsModule.Persistence;

/// <summary>
/// EF Core context and the Unit of Work. A save publishes the domain events raised on tracked aggregates
/// (their handlers add audit rows to this same context), writes everything in one SaveChanges, and only
/// then runs post-commit actions such as enqueuing Hangfire jobs.
/// </summary>
public sealed class ClaimsDbContext(
    DbContextOptions<ClaimsDbContext> options,
    ICurrentTenant tenant,
    IPublisher? publisher = null,
    PostCommitQueue? postCommit = null)
    : DbContext(options), IUnitOfWork
{
    private const int MaxEventRounds = 10;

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

    // ------------------------------------------------------------------ unit of work

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await DispatchDomainEventsAsync(cancellationToken);

        int written;
        try
        {
            written = await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(ex);
        }

        if (Database.CurrentTransaction is null && postCommit is not null)
        {
            await postCommit.FlushAsync(cancellationToken);
        }

        return written;
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
    {
        if (Database.CurrentTransaction is not null)
        {
            return await work(cancellationToken);
        }

        var attempt = 0;
        var strategy = Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async ct =>
        {
            if (attempt++ > 0)
            {
                // A transient failure rolled the transaction back; start the retry from a clean tracker
                // so entities added by the failed attempt are not inserted twice.
                ChangeTracker.Clear();
                postCommit?.Clear();
            }

            await using var transaction = await Database.BeginTransactionAsync(ct);
            var value = await work(ct);
            await transaction.CommitAsync(ct);
            return value;
        }, cancellationToken);

        if (postCommit is not null)
        {
            await postCommit.FlushAsync(cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Publishes events until handlers raise no more (bounded, to catch accidental cycles). Keys are
    /// generated client-side, so DetectChanges gives new entities their ids before handlers read them.
    /// </summary>
    private async Task DispatchDomainEventsAsync(CancellationToken cancellationToken)
    {
        if (publisher is null)
        {
            return;
        }

        for (var round = 0; round < MaxEventRounds; round++)
        {
            ChangeTracker.DetectChanges();
            var roots = ChangeTracker.Entries<AggregateRoot>()
                .Select(e => e.Entity)
                .Where(e => e.DomainEvents.Count != 0)
                .ToList();

            if (roots.Count == 0)
            {
                return;
            }

            var events = roots.SelectMany(r => r.DomainEvents).OrderBy(e => e.OccurredAt).ToList();
            roots.ForEach(r => r.ClearDomainEvents());

            foreach (var domainEvent in events)
            {
                await publisher.Publish(domainEvent, cancellationToken);
            }
        }

        throw new InvalidOperationException($"Domain events were still being raised after {MaxEventRounds} rounds.");
    }

    // ------------------------------------------------------------------ model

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
    /// Use IgnoreQueryFilters() deliberately, e.g. to look at soft-deleted rows.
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

    private static void StoreAsString<TEnum>(ModelConfigurationBuilder builder) where TEnum : struct, Enum =>
        builder.Properties<TEnum>().HaveConversion<string>().HaveMaxLength(50);
}
