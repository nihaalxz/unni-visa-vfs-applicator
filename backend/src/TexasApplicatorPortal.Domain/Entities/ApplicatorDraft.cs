using System;
using System.Collections.Generic;

namespace TexasApplicatorPortal.Domain.Entities;

public sealed class ApplicatorDraft
{
    public long Id { get; set; }
    public string ReferenceCode { get; set; } = null!;
    public string TargetType { get; set; } = ApplicatorTargets.BahrainVisa;
    public string Stage { get; set; } = ApplicatorStages.DraftCreated;

    public long OperatorUserId { get; set; }
    public string? CustomerEmail { get; set; }
    public string? CustomerPhone { get; set; }
    public string? VisaCategory { get; set; }
    public string? VfsCenter { get; set; }
    public long? AppliedPresetId { get; set; }
    public string? AppliedPresetName { get; set; }
    public string? ApplicationCountryCode { get; set; }
    public string? VisaType { get; set; }
    public string? EntryCount { get; set; }
    public string? VisaValidity { get; set; }
    public string? ApplicationFor { get; set; }
    public string? SaudiMission { get; set; }
    public string? PortOfEntry { get; set; }
    public string? PurposeOfVisit { get; set; }
    public string? TransportMode { get; set; }
    public string? InvitationNumber { get; set; }
    public string? SponsorIdentificationNumber { get; set; }
    public DateOnly? PreferredDateFrom { get; set; }
    public DateOnly? PreferredDateTo { get; set; }
    public DateOnly? TravelDate { get; set; }
    public string? HotelOrHostAddress { get; set; }

    public string? PauseReason { get; set; }
    public string? ExternalReferenceNo { get; set; }
    public string? Notes { get; set; }
    public long? SourceSalesVisaId { get; set; }
    public long? SourceSalesApplicantId { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAtUtc { get; set; }

    public ApplicatorUser OperatorUser { get; set; } = null!;
    public ICollection<ApplicatorApplicant> Applicants { get; set; } = new List<ApplicatorApplicant>();
    public ICollection<ApplicatorStepLog> StepLogs { get; set; } = new List<ApplicatorStepLog>();
}
