using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace TexasApplicatorPortal.Contracts.Applicator;

public sealed class CreateExtensionPairingRequest
{
    [Required]
    public long DraftId { get; set; }
    [MaxLength(128)]
    public string? ExtensionId { get; set; }
}

public sealed record CreateExtensionPairingResponse(
    long PairingId,
    long DraftId,
    string PairingCode,
    string Status,
    DateTime ExpiresAtUtc
);

public sealed class ApproveExtensionPairingRequest
{
    [Required]
    public long PairingId { get; set; }
    [MaxLength(128)]
    public string? ExtensionId { get; set; }
}

public sealed record ExtensionPairingStatusDto(
    long PairingId,
    long DraftId,
    string Status,
    DateTime ExpiresAtUtc,
    DateTime? ApprovedAtUtc,
    DateTime? ExchangedAtUtc
);

public sealed class ExchangeExtensionPairingRequest
{
    [Required, MaxLength(32)]
    public string PairingCode { get; set; } = null!;
    [MaxLength(128)]
    public string? ExtensionId { get; set; }
    [MaxLength(120)]
    public string? DeviceLabel { get; set; }
}

public sealed record ExchangeExtensionPairingResponse(
    string ExtensionSessionToken,
    DateTime ExpiresAtUtc,
    long DraftId,
    string DraftReferenceCode,
    string TargetType,
    string TargetPortalUrl,
    string? AppliedPresetName
);

public sealed record ExtensionSessionDto(
    long SessionId,
    long DraftId,
    string DraftReferenceCode,
    string TargetType,
    string TargetPortalUrl,
    string? AppliedPresetName,
    string? ExtensionId,
    string? DeviceLabel,
    DateTime ExpiresAtUtc,
    DateTime? LastUsedAtUtc
);

public sealed class RevokeExtensionSessionRequest
{
    public long? SessionId { get; set; }
    public long? DraftId { get; set; }
}

public sealed record ExtensionApplicantSummaryDto(
    long Id,
    int SortOrder,
    string DisplayName,
    string MaskedPassportNumber,
    string? NationalityCode,
    string? Nationality,
    bool IsHumanVerified,
    bool MrzVerified
);

public sealed record ExtensionDraftDto(
    long DraftId,
    string ReferenceCode,
    string TargetType,
    string TargetPortalUrl,
    string Stage,
    string? AppliedPresetName,
    string? ApplicationCountryCode,
    string? VisaType,
    string? EntryCount,
    string? VisaValidity,
    string? ApplicationFor,
    string? VfsCenter,
    string? SaudiMission,
    string? PortOfEntry,
    string? PurposeOfVisit,
    string? TransportMode,
    string? InvitationNumber,
    string? SponsorIdentificationNumber,
    string? CustomerEmail,
    string? CustomerPhone,
    int ApplicantCount,
    int VerifiedApplicantCount,
    bool HasUnverifiedApplicants,
    IReadOnlyList<ExtensionApplicantSummaryDto> VerifiedApplicants
);

public sealed record ExtensionApplicantPayloadDto(
    long Id,
    int SortOrder,
    bool IsHumanVerified,
    bool MrzVerified,
    string MaskedPassportNumber,
    string RequestedSection,
    string? FirstName,
    string? SecondName,
    string? OtherName,
    string? LastName,
    string? Gender,
    string? MaritalStatus,
    string? Religion,
    string? NationalityCode,
    string? Nationality,
    string? DateOfBirth,
    string? PlaceOfBirth,
    string? PassportNumber,
    string? IssueDate,
    string? ExpiryDate,
    string? PlaceOfIssue,
    string? PassportType,
    bool? HasArabicPassport,
    string? Occupation,
    string? Qualification,
    string? SourceOfDegree,
    string? PhoneCountryCode,
    string? PhoneNumber,
    string? Email,
    string? PortOfEntry,
    string? PurposeOfVisit,
    string? TransportMode,
    string? City,
    string? District,
    string? AddressLine1,
    string? AddressLine2,
    string? PostalCode
);

public sealed class ExtensionActivityRequest
{
    [Required, MaxLength(64)]
    public string EventType { get; set; } = null!;
    [MaxLength(40)]
    public string? StepName { get; set; }
    public long? ApplicantId { get; set; }
    public int? FilledCount { get; set; }
    public int? SkippedCount { get; set; }
    public int? ConflictCount { get; set; }
}
