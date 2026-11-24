using ClaimsModule.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static ClaimsModule.Persistence.Configurations.ConfigurationConventions;

namespace ClaimsModule.Persistence.Configurations;

internal sealed class ClaimReserveComponentConfiguration : IEntityTypeConfiguration<ClaimReserveComponent>
{
    public void Configure(EntityTypeBuilder<ClaimReserveComponent> builder)
    {
        builder.ToTable("ClaimReserveComponents", t =>
        {
            // Only SubrogationRecoverable may carry a negative balance (spec 6.2).
            t.HasCheckConstraint(
                "CK_ClaimReserveComponents_CurrentAmount",
                "[CurrentAmount] >= 0 OR [Component] = 'SubrogationRecoverable'");
            t.HasCheckConstraint("CK_ClaimReserveComponents_LastChangeSequence", "[LastChangeSequence] >= 0");
        });

        builder.HasSequentialGuidKey("ReserveComponentId").HasAuditColumns().HasSoftDelete().HasTenant();
        builder.Property(e => e.RowVer).IsRowVersion();

        builder.Property(e => e.Component).IsRequired();
        builder.Property(e => e.CurrentAmount).IsRequired().HasDefaultValue(0m);
        builder.Property(e => e.LastChangeSequence).IsRequired().HasDefaultValue(0);
        builder.Property(e => e.Status).IsRequired();
        builder.Property(e => e.Notes);

        builder.HasMany(e => e.History)
            .WithOne(h => h.ReserveComponent)
            .HasForeignKey(h => h.ReserveComponentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(e => e.History).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(e => e.DomainEvents);

        // One line per component type per claim.
        builder.HasIndex(e => new { e.ClaimId, e.Component })
            .IsUnique()
            .HasFilter("[IsDeleted] = 0");
    }
}

internal sealed class ReserveHistoryConfiguration : IEntityTypeConfiguration<ReserveHistory>
{
    public void Configure(EntityTypeBuilder<ReserveHistory> builder)
    {
        builder.ToTable("ReserveHistory", t =>
        {
            t.HasCheckConstraint("CK_ReserveHistory_Amount_NonZero", "[Amount] <> 0");
            t.HasCheckConstraint("CK_ReserveHistory_ChangeSequence", "[ChangeSequence] >= 1");
            t.HasCheckConstraint(
                "CK_ReserveHistory_Balance",
                "([PreviousBalance] IS NULL AND [NewBalance] IS NULL) " +
                "OR ([PreviousBalance] IS NOT NULL AND [NewBalance] = [PreviousBalance] + [Amount])");
            t.HasCheckConstraint(
                "CK_ReserveHistory_Rejection",
                "[ApprovalStatus] <> 'Rejected' OR ([RejectedByUserId] IS NOT NULL AND [RejectedAt] IS NOT NULL)");
        });

        builder.HasSequentialGuidKey("ReserveHistoryId").HasAuditUserColumns().HasTenant();

        builder.Property(e => e.TransactionType).IsRequired();
        builder.Property(e => e.Amount).IsRequired();
        builder.Property(e => e.ApprovalStatus).IsRequired();
        builder.Property(e => e.RequiredApprovalRole);
        builder.Property(e => e.RejectionReason);
        builder.Property(e => e.ChangeReason).HasMaxLength(500).IsRequired();
        builder.Property(e => e.PostingStatus).IsRequired();
        builder.Property(e => e.PostingJobId).HasMaxLength(100);
        builder.Property(e => e.ChangeSequence).IsRequired();
        builder.Property(e => e.CreatedAt).IsRequired();
        builder.Property(e => e.UpdatedAt);

        // Reserve:{ReserveComponentId}:Change:{ChangeSequence} is derived by the database, so it can
        // never disagree with the row and is known even when the component is inserted in the same save.
        builder.Property(e => e.IdempotencyKey)
            .HasMaxLength(200)
            .HasComputedColumnSql(
                "CONCAT(N'Reserve:', LOWER(CONVERT(NVARCHAR(36), [ReserveComponentId])), N':Change:', [ChangeSequence])",
                stored: true);

        // Denormalised ClaimId (spec 9.6). NoAction: Claims already cascades through ClaimReserveComponents.
        builder.HasOne<Claim>()
            .WithMany()
            .HasForeignKey(e => e.ClaimId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasUserReference(e => e.SubmittedByUserId);
        builder.HasUserReference(e => e.ApprovedByUserId);
        builder.HasUserReference(e => e.RejectedByUserId);

        builder.HasIndex(e => e.IdempotencyKey).IsUnique();
        builder.HasIndex(e => new { e.ReserveComponentId, e.ChangeSequence }).IsUnique();
        builder.HasIndex(e => new { e.ClaimId, e.CreatedAt });
        builder.HasIndex(e => new { e.ClaimId, e.ApprovalStatus })
            .HasFilter("[ApprovalStatus] = 'PendingApproval'");
        builder.HasIndex(e => e.PostingStatus)
            .HasFilter("[PostingStatus] IN ('Pending', 'Failed')");
    }
}
