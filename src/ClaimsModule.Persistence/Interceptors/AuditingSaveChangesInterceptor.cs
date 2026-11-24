using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using static ClaimsModule.Persistence.Configurations.ConfigurationConventions;

namespace ClaimsModule.Persistence.Interceptors;

/// <summary>
/// Applies the cross-cutting column rules on every save so handlers never set them by hand:
/// audit columns, tenant stamping, soft delete instead of DELETE, and the append-only audit log.
/// </summary>
public sealed class AuditingSaveChangesInterceptor(ICurrentUser currentUser, ICurrentTenant currentTenant, TimeProvider clock)
    : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = clock.GetUtcNow();
        var userId = currentUser.UserId;

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            if (entry.Entity is IAppendOnly && entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException(
                    $"{entry.Metadata.ClrType.Name} is append-only; updates and deletes are not permitted (BR-A-01).");
            }

            switch (entry.State)
            {
                case EntityState.Added:
                    StampTenant(entry);
                    SetIfDefault(entry, "CreatedAt", now);
                    SetIfPresent(entry, UserCreated, userId);
                    break;

                case EntityState.Deleted when entry.Entity is ISoftDeletable:
                    entry.State = EntityState.Modified;
                    entry.Property(nameof(ISoftDeletable.IsDeleted)).CurrentValue = true;
                    entry.Property(DeletedAt).CurrentValue = now;
                    StampModified(entry, now, userId);
                    break;

                case EntityState.Modified:
                    GuardTenantUnchanged(entry);
                    StampModified(entry, now, userId);
                    break;
            }
        }
    }

    private void StampTenant(EntityEntry entry)
    {
        if (entry.Entity is not ITenantOwned)
        {
            return;
        }

        var property = entry.Property(nameof(ITenantOwned.OrganisationId));
        if ((Guid)property.CurrentValue! == Guid.Empty)
        {
            property.CurrentValue = currentTenant.OrganisationId;
        }
    }

    private static void GuardTenantUnchanged(EntityEntry entry)
    {
        if (entry.Entity is ITenantOwned && entry.Property(nameof(ITenantOwned.OrganisationId)).IsModified)
        {
            throw new InvalidOperationException("OrganisationId cannot be changed once a row is created.");
        }
    }

    private static void StampModified(EntityEntry entry, DateTimeOffset now, Guid? userId)
    {
        SetIfPresent(entry, "UpdatedAt", (DateTimeOffset?)now);
        SetIfPresent(entry, UserModified, userId);
    }

    private static void SetIfPresent<T>(EntityEntry entry, string propertyName, T value)
    {
        if (entry.Metadata.FindProperty(propertyName) is not null)
        {
            entry.Property(propertyName).CurrentValue = value;
        }
    }

    private static void SetIfDefault(EntityEntry entry, string propertyName, DateTimeOffset value)
    {
        if (entry.Metadata.FindProperty(propertyName) is not null
            && entry.Property(propertyName).CurrentValue is DateTimeOffset current
            && current == default)
        {
            entry.Property(propertyName).CurrentValue = value;
        }
    }
}
