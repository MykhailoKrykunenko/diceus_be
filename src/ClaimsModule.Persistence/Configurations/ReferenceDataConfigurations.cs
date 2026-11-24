using ClaimsModule.Domain.Entities;
using ClaimsModule.Persistence.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static ClaimsModule.Persistence.Configurations.ConfigurationConventions;

namespace ClaimsModule.Persistence.Configurations;

internal sealed class OrganisationConfiguration : IEntityTypeConfiguration<Organisation>
{
    public void Configure(EntityTypeBuilder<Organisation> builder)
    {
        builder.ToTable("Organisations");
        builder.HasSequentialGuidKey("OrganisationId").HasAuditColumns().HasSoftDelete();

        builder.Property(e => e.Name).HasMaxLength(NameLength).IsRequired();
        builder.Property(e => e.Code).HasMaxLength(CodeLength).IsRequired();
        builder.HasIndex(e => e.Code).IsUnique();

        builder.HasData(SeedData.Organisations());
    }
}

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasSequentialGuidKey("UserId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.UserName).HasMaxLength(100).IsRequired();
        builder.Property(e => e.DisplayName).HasMaxLength(NameLength).IsRequired();
        builder.Property(e => e.Email).HasMaxLength(NameLength);
        builder.Property(e => e.Role).IsRequired();

        builder.HasIndex(e => new { e.OrganisationId, e.UserName }).IsUnique();

        builder.HasData(SeedData.Users());
    }
}

internal sealed class PolicyConfiguration : IEntityTypeConfiguration<Policy>
{
    public void Configure(EntityTypeBuilder<Policy> builder)
    {
        builder.ToTable("Policies", t =>
            t.HasCheckConstraint("CK_Policies_Period", "[ExpirationDate] >= [EffectiveDate]"));
        builder.HasSequentialGuidKey("PolicyId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.PolicyNumber).HasMaxLength(CodeLength).IsRequired();
        builder.Property(e => e.ClientName).HasMaxLength(NameLength).IsRequired();
        builder.Property(e => e.EffectiveDate).HasColumnType("date");
        builder.Property(e => e.ExpirationDate).HasColumnType("date");
        builder.Property(e => e.Status).IsRequired();

        // EF primitive collection: stored as a JSON array in NVARCHAR(MAX), queryable with OPENJSON.
        builder.PrimitiveCollection(e => e.CoverageTypes).IsRequired();

        builder.HasIndex(e => new { e.OrganisationId, e.PolicyNumber }).IsUnique();
        builder.HasIndex(e => new { e.OrganisationId, e.ClientName });

        builder.HasData(SeedData.Policies());
    }
}

internal sealed class CauseOfLossCodeConfiguration : IEntityTypeConfiguration<CauseOfLossCode>
{
    public void Configure(EntityTypeBuilder<CauseOfLossCode> builder)
    {
        builder.ToTable("CauseOfLossCodes");
        builder.HasSequentialGuidKey("CauseOfLossCodeId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.Code).HasMaxLength(CodeLength).IsRequired();
        builder.Property(e => e.Name).HasMaxLength(NameLength).IsRequired();
        builder.Property(e => e.PerilCategory).IsRequired();
        builder.Property(e => e.Description);
        builder.Property(e => e.IsActive).IsRequired();

        // (OrganisationId, Code) is the alternate key LossEvents point at: codes are unique per tenant.
        builder.HasAlternateKey(e => new { e.OrganisationId, e.Code });
        builder.HasIndex(e => new { e.OrganisationId, e.PerilCategory, e.SortOrder });

        builder.HasData(SeedData.CauseOfLossCodes());
    }
}

internal sealed class ClaimStatusTransitionConfiguration : IEntityTypeConfiguration<ClaimStatusTransition>
{
    public void Configure(EntityTypeBuilder<ClaimStatusTransition> builder)
    {
        builder.ToTable("ClaimStatusTransitions", t =>
            t.HasCheckConstraint("CK_ClaimStatusTransitions_NotSelf", "[FromStatus] <> [ToStatus]"));
        builder.HasSequentialGuidKey("ClaimStatusTransitionId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.FromStatus).IsRequired();
        builder.Property(e => e.ToStatus).IsRequired();
        builder.Property(e => e.GuardCode).HasMaxLength(CodeLength);
        builder.Property(e => e.Description).HasMaxLength(500);

        builder.HasIndex(e => new { e.OrganisationId, e.FromStatus, e.ToStatus })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");

        builder.HasData(SeedData.ClaimStatusTransitions());
    }
}
