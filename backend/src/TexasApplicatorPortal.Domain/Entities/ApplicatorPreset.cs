using System;

namespace TexasApplicatorPortal.Domain.Entities;

public sealed class ApplicatorPreset
{
    public long Id { get; set; }
    public string Name { get; set; } = null!;
    public string TargetType { get; set; } = ApplicatorTargets.SaudiVfs;

    public string? ApplicationCountryCode { get; set; }
    public string? VisaType { get; set; }
    public string? EntryCount { get; set; }
    public string? VisaValidity { get; set; }
    public string? ApplicationFor { get; set; }
    public string? VfsCenter { get; set; }
    public string? SaudiMission { get; set; }
    public string? PortOfEntry { get; set; }
    public string? PurposeOfVisit { get; set; }
    public string? TransportMode { get; set; }

    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public long? CreatedByUserId { get; set; }
    public string? CreatedBy { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
