using ClaimsModule.Domain.Common;
using ClaimsModule.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace ClaimsModule.Persistence.Configurations;

/// <summary>Shared column conventions from spec section 15.1, applied by each IEntityTypeConfiguration.</summary>
internal static class ConfigurationConventions
{
    public const string SequentialGuid = "NEWSEQUENTIALID()";

    // Column lengths (spec 15.1)
    public const int CodeLength = 50;
    public const int NameLength = 255;

    // Shadow property names: technical audit columns the domain never reads.
    public const string UserCreated = nameof(UserCreated);
    public const string UserModified = nameof(UserModified);
    public const string DeletedAt = nameof(DeletedAt);

    /// <summary>
    /// PK: UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(), column named {Entity}Id.
    /// EF also generates the value client-side with its SQL Server sequential GUID generator, so a key
    /// exists as soon as an entity is tracked (domain event handlers need it before the INSERT).
    /// The column default still covers rows inserted outside EF (seed scripts, the claim number MERGE).
    /// </summary>
    public static EntityTypeBuilder<T> HasSequentialGuidKey<T>(this EntityTypeBuilder<T> builder, string columnName)
        where T : Entity
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id)
            .HasColumnName(columnName)
            .HasDefaultValueSql(SequentialGuid)
            .ValueGeneratedOnAdd()
            .HasValueGenerator<SequentialGuidValueGenerator>();
        return builder;
    }

    /// <summary>CreatedAt NOT NULL, UpdatedAt NULL, plus shadow UserCreated / UserModified.</summary>
    public static EntityTypeBuilder<T> HasAuditColumns<T>(this EntityTypeBuilder<T> builder)
        where T : AuditableEntity
    {
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt);
        return builder.HasAuditUserColumns();
    }

    /// <summary>Shadow UserCreated / UserModified for tables whose CreatedAt is declared on the entity itself.</summary>
    public static EntityTypeBuilder<T> HasAuditUserColumns<T>(this EntityTypeBuilder<T> builder)
        where T : class
    {
        builder.Property<Guid?>(UserCreated);
        builder.Property<Guid?>(UserModified);
        return builder;
    }

    /// <summary>IsDeleted BIT NOT NULL DEFAULT 0 + shadow DeletedAt DATETIMEOFFSET(7) NULL. The filter is added globally.</summary>
    public static EntityTypeBuilder<T> HasSoftDelete<T>(this EntityTypeBuilder<T> builder)
        where T : class, ISoftDeletable
    {
        builder.Property(e => e.IsDeleted).IsRequired();
        builder.Property<DateTimeOffset?>(DeletedAt);
        return builder;
    }

    /// <summary>OrganisationId UNIQUEIDENTIFIER NOT NULL with an FK to Organisations.</summary>
    public static EntityTypeBuilder<T> HasTenant<T>(this EntityTypeBuilder<T> builder)
        where T : class, ITenantOwned
    {
        builder.Property(e => e.OrganisationId).IsRequired();
        builder.HasOne<Organisation>()
            .WithMany()
            .HasForeignKey(e => e.OrganisationId)
            .OnDelete(DeleteBehavior.Restrict);
        return builder;
    }

    /// <summary>Optional FK to Users without a navigation (who submitted / approved / uploaded).</summary>
    public static EntityTypeBuilder<T> HasUserReference<T>(this EntityTypeBuilder<T> builder, System.Linq.Expressions.Expression<Func<T, object?>> foreignKey)
        where T : class
    {
        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(foreignKey!)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        return builder;
    }
}
