using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Application.Common.Interfaces;

public interface IApplicatorDbContext
{
    DbSet<ApplicatorUser> Users { get; }
    DbSet<ApplicatorDraft> Drafts { get; }
    DbSet<ApplicatorApplicant> Applicants { get; }
    DbSet<ApplicatorStepLog> StepLogs { get; }
    DbSet<ApplicatorOcrUsageLog> OcrUsageLogs { get; }
    DbSet<ApplicatorPreset> Presets { get; }
    DbSet<ApplicatorPaymentCard> PaymentCards { get; }
    DbSet<ApplicatorExtensionPairing> ExtensionPairings { get; }
    DbSet<ApplicatorExtensionSession> ExtensionSessions { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
