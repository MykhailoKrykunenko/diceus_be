using ClaimsModule.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using static ClaimsModule.Persistence.Configurations.ConfigurationConventions;

namespace ClaimsModule.Persistence.Configurations;

internal sealed class ClaimConfiguration : IEntityTypeConfiguration<Claim>
{
    public void Configure(EntityTypeBuilder<Claim> builder)
    {
        builder.ToTable("Claims", t =>
            t.HasCheckConstraint(
                "CK_Claims_ClaimNumber_Format",
                "[ClaimNumber] LIKE 'CLM-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9][0-9][0-9][0-9]'"));

        builder.HasSequentialGuidKey("ClaimId").HasAuditColumns().HasSoftDelete().HasTenant();
        builder.Property(e => e.RowVer).IsRowVersion();

        builder.Property(e => e.ClaimNumber).HasMaxLength(CodeLength).IsRequired();
        builder.Property(e => e.PolicyNumber).HasMaxLength(CodeLength);
        builder.Property(e => e.ClientName).HasMaxLength(NameLength);
        builder.Property(e => e.ClaimType).HasMaxLength(CodeLength);
        builder.Property(e => e.Status).IsRequired();
        builder.Property(e => e.ReportedDate).IsRequired();
        builder.Property(e => e.ClosureReason);
        builder.Property(e => e.Notes);

        builder.HasOne(e => e.Policy)
            .WithMany()
            .HasForeignKey(e => e.PolicyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.AssignedHandler)
            .WithMany()
            .HasForeignKey(e => e.AssignedHandlerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasUserReference(e => e.ReserveLimitOverrideByUserId);

        builder.HasOne(e => e.LossEvent)
            .WithOne()
            .HasForeignKey<LossEvent>(e => e.ClaimId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(e => e.Parties).WithOne().HasForeignKey(e => e.ClaimId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.RiskObjects).WithOne().HasForeignKey(e => e.ClaimId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.ReserveComponents).WithOne().HasForeignKey(e => e.ClaimId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.Documents).WithOne().HasForeignKey(e => e.ClaimId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(e => e.ValidationIssues).WithOne().HasForeignKey(e => e.ClaimId).OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(e => e.Parties).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.RiskObjects).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.ReserveComponents).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.Documents).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(e => e.ValidationIssues).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(e => e.DomainEvents);

        // Not filtered by IsDeleted: soft-deleted claims keep their number (BR-C-04).
        builder.HasIndex(e => new { e.OrganisationId, e.ClaimNumber }).IsUnique();
        // Dashboard filter by status, and SLA scan (Status in Draft/Open and UpdatedAt older than 48h).
        builder.HasIndex(e => new { e.OrganisationId, e.Status, e.UpdatedAt });
        builder.HasIndex(e => new { e.OrganisationId, e.ClientName });
    }
}

internal sealed class LossEventConfiguration : IEntityTypeConfiguration<LossEvent>
{
    public void Configure(EntityTypeBuilder<LossEvent> builder)
    {
        builder.ToTable("LossEvents", t =>
            t.HasCheckConstraint("CK_LossEvents_EstimatedLossAmount", "[EstimatedLossAmount] IS NULL OR [EstimatedLossAmount] >= 0"));
        builder.HasSequentialGuidKey("LossEventId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.LossDate).IsRequired();
        builder.Property(e => e.LossDescription).IsRequired();
        builder.Property(e => e.LossLocation).HasMaxLength(500);
        builder.Property(e => e.CauseOfLossCode).HasMaxLength(CodeLength).IsRequired();
        builder.Property(e => e.ReportDate).IsRequired();
        builder.Property(e => e.PoliceReportNumber).HasMaxLength(100);

        // Composite FK keeps a claim from referencing another tenant's code.
        builder.HasOne(e => e.Cause)
            .WithMany()
            .HasForeignKey(e => new { e.OrganisationId, e.CauseOfLossCode })
            .HasPrincipalKey(c => new { c.OrganisationId, c.Code })
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(e => new { e.OrganisationId, e.LossDate });
    }
}

internal sealed class ClaimPartyConfiguration : IEntityTypeConfiguration<ClaimParty>
{
    public void Configure(EntityTypeBuilder<ClaimParty> builder)
    {
        builder.ToTable("ClaimParties", t => t.HasCheckConstraint(
            "CK_ClaimParties_Name",
            "([PartyType] = 'Person' AND ([FirstName] IS NOT NULL OR [LastName] IS NOT NULL)) " +
            "OR ([PartyType] = 'Company' AND [CompanyName] IS NOT NULL)"));
        builder.HasSequentialGuidKey("ClaimPartyId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.PartyRole).IsRequired();
        builder.Property(e => e.PartyType).HasMaxLength(20).IsRequired();
        builder.Property(e => e.FirstName).HasMaxLength(100);
        builder.Property(e => e.LastName).HasMaxLength(100);
        builder.Property(e => e.CompanyName).HasMaxLength(NameLength);
        builder.Property(e => e.Email).HasMaxLength(NameLength);
        builder.Property(e => e.Phone).HasMaxLength(50);
        builder.Property(e => e.Notes);

        // "Is there an active Claimant?" is asked on every Draft to Open and party removal.
        builder.HasIndex(e => new { e.ClaimId, e.PartyRole, e.IsActive });
    }
}

internal sealed class ClaimRiskObjectConfiguration : IEntityTypeConfiguration<ClaimRiskObject>
{
    public void Configure(EntityTypeBuilder<ClaimRiskObject> builder)
    {
        builder.ToTable("ClaimRiskObjects");
        builder.HasSequentialGuidKey("ClaimRiskObjectId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.AssetType).IsRequired();
        builder.Property(e => e.AssetDescription).HasMaxLength(500).IsRequired();
        builder.Property(e => e.DamageDescription);
        builder.Property(e => e.AssetReference).HasMaxLength(NameLength);
    }
}

internal sealed class ClaimDocumentConfiguration : IEntityTypeConfiguration<ClaimDocument>
{
    public void Configure(EntityTypeBuilder<ClaimDocument> builder)
    {
        builder.ToTable("ClaimDocuments", t =>
            t.HasCheckConstraint("CK_ClaimDocuments_FileSize", "[FileSizeBytes] >= 0"));
        builder.HasSequentialGuidKey("ClaimDocumentId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.DocumentType).HasMaxLength(100).IsRequired();
        builder.Property(e => e.DocumentName).HasMaxLength(NameLength).IsRequired();
        builder.Property(e => e.BlobPath).HasMaxLength(500).IsRequired();
        builder.Property(e => e.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(e => e.UploadedAt).IsRequired();
        builder.Property(e => e.Notes).HasMaxLength(500);

        builder.HasUserReference(e => e.UploadedByUserId);
        builder.HasIndex(e => new { e.ClaimId, e.UploadedAt });
    }
}

internal sealed class ClaimValidationIssueConfiguration : IEntityTypeConfiguration<ClaimValidationIssue>
{
    public void Configure(EntityTypeBuilder<ClaimValidationIssue> builder)
    {
        builder.ToTable("ClaimValidationIssues");
        builder.HasSequentialGuidKey("ClaimValidationIssueId").HasAuditColumns().HasSoftDelete().HasTenant();

        builder.Property(e => e.RuleCode).HasMaxLength(CodeLength).IsRequired();
        builder.Property(e => e.Field).HasMaxLength(100);
        builder.Property(e => e.Severity).IsRequired();
        builder.Property(e => e.Message).HasMaxLength(1000).IsRequired();
        builder.Property(e => e.Status).IsRequired();
        builder.Property(e => e.ResolutionNote).HasMaxLength(1000);

        builder.HasUserReference(e => e.ResolvedByUserId);

        // Gate checks: "any open Critical issue on this claim?"
        builder.HasIndex(e => new { e.ClaimId, e.Status, e.Severity });
    }
}
