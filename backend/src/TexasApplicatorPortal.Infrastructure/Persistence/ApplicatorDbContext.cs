using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Persistence;

public sealed class ApplicatorDbContext : DbContext, IApplicatorDbContext
{
    public ApplicatorDbContext(DbContextOptions<ApplicatorDbContext> options) : base(options)
    {
    }

    public DbSet<ApplicatorUser> Users { get; set; } = null!;
    public DbSet<ApplicatorDraft> Drafts { get; set; } = null!;
    public DbSet<ApplicatorApplicant> Applicants { get; set; } = null!;
    public DbSet<ApplicatorStepLog> StepLogs { get; set; } = null!;
    public DbSet<ApplicatorOcrUsageLog> OcrUsageLogs { get; set; } = null!;
    public DbSet<ApplicatorPreset> Presets { get; set; } = null!;
    public DbSet<ApplicatorPaymentCard> PaymentCards { get; set; } = null!;
    public DbSet<ApplicatorExtensionPairing> ExtensionPairings { get; set; } = null!;
    public DbSet<ApplicatorExtensionSession> ExtensionSessions { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ApplicatorUser>(entity =>
        {
            entity.ToTable("applicator_users");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Email).IsUnique();
            entity.Property(e => e.Name).IsRequired().HasMaxLength(120);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(256);
            entity.Property(e => e.PasswordHash).IsRequired();
            entity.Property(e => e.Role).IsRequired().HasMaxLength(32).HasDefaultValue("Operator");
        });

        modelBuilder.Entity<ApplicatorDraft>(entity =>
        {
            entity.ToTable("applicator_drafts");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ReferenceCode).IsUnique();
            entity.HasIndex(e => new { e.OperatorUserId, e.UpdatedAtUtc });
            entity.HasIndex(e => new { e.TargetType, e.SourceSalesVisaId, e.SourceSalesApplicantId });
            entity.Property(e => e.ReferenceCode).IsRequired().HasMaxLength(40);
            entity.Property(e => e.TargetType).IsRequired().HasMaxLength(32);
            entity.Property(e => e.Stage).IsRequired().HasMaxLength(40);
            entity.Property(e => e.CustomerEmail).HasMaxLength(200);
            entity.Property(e => e.CustomerPhone).HasMaxLength(40);
            entity.Property(e => e.VisaCategory).HasMaxLength(120);
            entity.Property(e => e.VfsCenter).HasMaxLength(120);
            entity.Property(e => e.AppliedPresetName).HasMaxLength(120);
            entity.Property(e => e.ApplicationCountryCode).HasMaxLength(80);
            entity.Property(e => e.VisaType).HasMaxLength(120);
            entity.Property(e => e.EntryCount).HasMaxLength(40);
            entity.Property(e => e.VisaValidity).HasMaxLength(60);
            entity.Property(e => e.ApplicationFor).HasMaxLength(60);
            entity.Property(e => e.SaudiMission).HasMaxLength(160);
            entity.Property(e => e.PortOfEntry).HasMaxLength(120);
            entity.Property(e => e.PurposeOfVisit).HasMaxLength(200);
            entity.Property(e => e.TransportMode).HasMaxLength(60);
            entity.Property(e => e.InvitationNumber).HasMaxLength(80);
            entity.Property(e => e.SponsorIdentificationNumber).HasMaxLength(80);
            entity.Property(e => e.HotelOrHostAddress).HasMaxLength(400);
            entity.Property(e => e.PauseReason).HasMaxLength(500);
            entity.Property(e => e.ExternalReferenceNo).HasMaxLength(120);
            entity.Property(e => e.Notes).HasMaxLength(1000);

            entity.HasOne(e => e.OperatorUser)
                .WithMany()
                .HasForeignKey(e => e.OperatorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApplicatorApplicant>(entity =>
        {
            entity.ToTable("applicator_applicants");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.DraftId, e.SortOrder });
            entity.Property(e => e.Prefix).HasMaxLength(16);
            entity.Property(e => e.FirstName).HasMaxLength(120);
            entity.Property(e => e.SecondName).HasMaxLength(120);
            entity.Property(e => e.OtherName).HasMaxLength(120);
            entity.Property(e => e.LastName).HasMaxLength(120);
            entity.Property(e => e.PassportNumber).HasMaxLength(32);
            entity.Property(e => e.PlaceOfBirth).HasMaxLength(120);
            entity.Property(e => e.PlaceOfIssue).HasMaxLength(120);
            entity.Property(e => e.PassportType).HasMaxLength(60);
            entity.Property(e => e.NationalityCode).HasMaxLength(10);
            entity.Property(e => e.Nationality).HasMaxLength(80);
            entity.Property(e => e.IssuingCountryCode).HasMaxLength(10);
            entity.Property(e => e.Gender).HasMaxLength(8);
            entity.Property(e => e.MaritalStatus).HasMaxLength(40);
            entity.Property(e => e.Religion).HasMaxLength(60);
            entity.Property(e => e.Occupation).HasMaxLength(120);
            entity.Property(e => e.Qualification).HasMaxLength(120);
            entity.Property(e => e.SourceOfDegree).HasMaxLength(160);
            entity.Property(e => e.PhoneCountryCode).HasMaxLength(16);
            entity.Property(e => e.PhoneNumber).HasMaxLength(40);
            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.PortOfEntry).HasMaxLength(120);
            entity.Property(e => e.PurposeOfVisit).HasMaxLength(200);
            entity.Property(e => e.TransportMode).HasMaxLength(60);
            entity.Property(e => e.City).HasMaxLength(120);
            entity.Property(e => e.District).HasMaxLength(120);
            entity.Property(e => e.AddressLine1).HasMaxLength(250);
            entity.Property(e => e.AddressLine2).HasMaxLength(250);
            entity.Property(e => e.PostalCode).HasMaxLength(32);
            entity.Property(e => e.OcrConfidence).HasMaxLength(20);
            entity.Property(e => e.PassportFileName).HasMaxLength(255);
            entity.Property(e => e.PassportFilePath).HasMaxLength(500);

            entity.HasOne(e => e.Draft)
                .WithMany(d => d.Applicants)
                .HasForeignKey(e => e.DraftId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ApplicatorStepLog>(entity =>
        {
            entity.ToTable("applicator_step_logs");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.DraftId, e.CreatedAtUtc });
            entity.Property(e => e.Stage).IsRequired().HasMaxLength(40);
            entity.Property(e => e.Message).IsRequired().HasMaxLength(500);
            entity.Property(e => e.Details).HasMaxLength(1000);

            entity.HasOne(e => e.Draft)
                .WithMany(d => d.StepLogs)
                .HasForeignKey(e => e.DraftId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ApplicatorOcrUsageLog>(entity =>
        {
            entity.ToTable("applicator_ocr_usage_logs");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CreatedAtUtc);
            entity.Property(e => e.EngineUsed).IsRequired().HasMaxLength(80);
            entity.Property(e => e.ErrorSummary).HasMaxLength(500);
        });

        modelBuilder.Entity<ApplicatorPreset>(entity =>
        {
            entity.ToTable("applicator_presets");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.TargetType, e.IsActive, e.IsDefault });
            entity.Property(e => e.Name).IsRequired().HasMaxLength(120);
            entity.Property(e => e.TargetType).IsRequired().HasMaxLength(32);
            entity.Property(e => e.ApplicationCountryCode).HasMaxLength(80);
            entity.Property(e => e.VisaType).HasMaxLength(120);
            entity.Property(e => e.EntryCount).HasMaxLength(40);
            entity.Property(e => e.VisaValidity).HasMaxLength(60);
            entity.Property(e => e.ApplicationFor).HasMaxLength(60);
            entity.Property(e => e.VfsCenter).HasMaxLength(120);
            entity.Property(e => e.SaudiMission).HasMaxLength(160);
            entity.Property(e => e.PortOfEntry).HasMaxLength(120);
            entity.Property(e => e.PurposeOfVisit).HasMaxLength(200);
            entity.Property(e => e.TransportMode).HasMaxLength(60);
            entity.Property(e => e.CreatedBy).HasMaxLength(120);
        });

        modelBuilder.Entity<ApplicatorExtensionPairing>(entity =>
        {
            entity.ToTable("applicator_extension_pairings");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.PairingCodeHash).IsUnique();
            entity.HasIndex(e => new { e.DraftId, e.OperatorUserId, e.Status });
            entity.Property(e => e.PairingCodeHash).IsRequired().HasMaxLength(128);
            entity.Property(e => e.ExtensionId).HasMaxLength(128);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(32);

            entity.HasOne(e => e.Draft)
                .WithMany()
                .HasForeignKey(e => e.DraftId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.OperatorUser)
                .WithMany()
                .HasForeignKey(e => e.OperatorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApplicatorExtensionSession>(entity =>
        {
            entity.ToTable("applicator_extension_sessions");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.SessionTokenHash).IsUnique();
            entity.HasIndex(e => new { e.DraftId, e.OperatorUserId, e.IsRevoked });
            entity.Property(e => e.SessionTokenHash).IsRequired().HasMaxLength(128);
            entity.Property(e => e.ExtensionId).HasMaxLength(128);
            entity.Property(e => e.DeviceLabel).HasMaxLength(120);

            entity.HasOne(e => e.Draft)
                .WithMany()
                .HasForeignKey(e => e.DraftId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.OperatorUser)
                .WithMany()
                .HasForeignKey(e => e.OperatorUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApplicatorPaymentCard>(b =>
        {
            b.ToTable("applicator_payment_cards");
            b.HasKey(x => x.Id);
            b.Property(x => x.Label).HasMaxLength(100).IsRequired();
            b.Property(x => x.CardholderName).HasMaxLength(120).IsRequired();
            b.Property(x => x.EncryptedCardNumber).HasMaxLength(512).IsRequired();
            b.Property(x => x.CardNonce).HasMaxLength(24).IsRequired();
            b.Property(x => x.CardTag).HasMaxLength(24).IsRequired();
            b.Property(x => x.Last4).HasMaxLength(4).IsRequired();
            b.Property(x => x.CardBrand).HasMaxLength(32).IsRequired();
            b.Property(x => x.ExpiryMonth).HasMaxLength(2).IsRequired();
            b.Property(x => x.ExpiryYear).HasMaxLength(4).IsRequired();
            b.Property(x => x.CreatedBy).HasMaxLength(150);
            b.HasIndex(x => new { x.IsActive, x.IsDefault });
        });

        base.OnModelCreating(modelBuilder);
    }
}

public sealed class ApplicatorDbContextFactory : IDesignTimeDbContextFactory<ApplicatorDbContext>
{
    public ApplicatorDbContext CreateDbContext(string[] args)
    {
        var opts = new DbContextOptionsBuilder<ApplicatorDbContext>();
        opts.UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=TexasApplicatorPortalDb;Trusted_Connection=True;TrustServerCertificate=True;");
        return new ApplicatorDbContext(opts.Options);
    }
}
