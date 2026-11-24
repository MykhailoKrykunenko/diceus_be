using ClaimsModule.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static ClaimsModule.Persistence.Configurations.ConfigurationConventions;

namespace ClaimsModule.Persistence.Configurations;

internal sealed class ClaimAuditLogConfiguration : IEntityTypeConfiguration<ClaimAuditLog>
{
    public const string AppendOnlyTrigger = "TR_ClaimAuditLog_AppendOnly";

    public void Configure(EntityTypeBuilder<ClaimAuditLog> builder)
    {
        // Declaring the trigger makes EF avoid OUTPUT without INTO, which SQL Server forbids on tables with triggers.
        builder.ToTable("ClaimAuditLog", t => t.HasTrigger(AppendOnlyTrigger));
        builder.HasSequentialGuidKey("AuditLogId").HasTenant();

        builder.Property(e => e.EventType).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Description).IsRequired();
        builder.Property(e => e.OldValue);
        builder.Property(e => e.NewValue);
        builder.Property(e => e.RelatedEntityType).HasMaxLength(100);
        builder.Property(e => e.CreatedAt).IsRequired();

        // No FK on CreatedByUserId: the log must accept system actors and outlive user records.
        builder.HasOne<Claim>()
            .WithMany()
            .HasForeignKey(e => e.ClaimId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(e => new { e.ClaimId, e.CreatedAt }).IsDescending(false, true);
        // SLA job: "last SLA_BREACH_DETECTED for this claim" without scanning the whole log.
        builder.HasIndex(e => new { e.ClaimId, e.EventType, e.CreatedAt });
    }
}

internal sealed class ClaimNumberSequenceConfiguration : IEntityTypeConfiguration<ClaimNumberSequence>
{
    public void Configure(EntityTypeBuilder<ClaimNumberSequence> builder)
    {
        builder.ToTable("ClaimNumberSequences", t =>
        {
            t.HasCheckConstraint("CK_ClaimNumberSequences_Year", "[Year] BETWEEN 2000 AND 9999");
            t.HasCheckConstraint("CK_ClaimNumberSequences_LastValue", "[LastValue] BETWEEN 0 AND 9999999");
        });
        builder.HasSequentialGuidKey("ClaimNumberSequenceId").HasAuditUserColumns().HasTenant();

        builder.Property(e => e.Year).IsRequired();
        builder.Property(e => e.LastValue).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();

        builder.HasIndex(e => new { e.OrganisationId, e.Year }).IsUnique();
    }
}

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("IdempotencyRecords");
        builder.HasSequentialGuidKey("IdempotencyRecordId").HasAuditUserColumns().HasTenant();
        builder.Property<DateTimeOffset?>("UpdatedAt");

        builder.Property(e => e.IdempotencyKey).HasMaxLength(200).IsRequired();
        builder.Property(e => e.RequestMethod).HasMaxLength(10).IsRequired();
        builder.Property(e => e.RequestPath).HasMaxLength(500).IsRequired();
        builder.Property(e => e.RequestHash).HasMaxLength(64).IsRequired();
        builder.Property(e => e.ResponseBody);
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.ExpiresAt).IsRequired();

        builder.HasIndex(e => new { e.OrganisationId, e.IdempotencyKey }).IsUnique();
        builder.HasIndex(e => e.ExpiresAt);
    }
}
