using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace TexasApplicatorPortal.Contracts.Applicator;

public sealed record LoginRequest([Required] string Email, [Required] string Password);

public sealed record LoginResponse(
    string AccessToken,
    DateTime ExpiresAtUtc,
    ApplicatorUserDto User
);

public sealed record ApplicatorUserDto(
    long Id,
    string Name,
    string Email,
    string Role
);

public sealed record PassportOcrStatusDto(
    bool IsAvailable,
    string Engine,
    string Endpoint,
    bool HasSeparateApiKey,
    int CallsToday,
    int DailySoftLimit,
    string? Error = null
);

public sealed record PassportOcrResultDto(
    string Prefix,
    string FirstName,
    string LastName,
    string FullName,
    string PassportNumber,
    string DateOfBirth,
    string IssueDate,
    string ExpiryDate,
    string NationalityCode,
    string Nationality,
    string IssuingCountryCode,
    string Gender,
    string MrzLine1,
    string MrzLine2,
    bool MrzVerified,
    bool PassportCheckValid,
    bool DobCheckValid,
    bool ExpiryCheckValid,
    bool CompositeCheckValid,
    string Confidence,
    bool IsExpired,
    bool ExpiresWithinSixMonths,
    IReadOnlyList<string> Warnings,
    string EngineUsed,
    string? PlaceOfBirth = null,
    string? PlaceOfIssue = null,
    string? PassportType = null,
    string? AdditionalGivenNames = null,
    IReadOnlyDictionary<string, string>? FieldProvenance = null
);

public sealed record ApplicatorApplicantDto(
    long Id,
    int SortOrder,
    string? Prefix,
    string? FirstName,
    string? LastName,
    string? PassportNumber,
    string? DateOfBirth,
    string? IssueDate,
    string? ExpiryDate,
    string? NationalityCode,
    string? Nationality,
    string? IssuingCountryCode,
    string? Gender,
    bool MrzVerified,
    string? OcrConfidence,
    IReadOnlyList<string> OcrWarnings,
    bool IsHumanVerified,
    string? PassportFileName,
    string? SecondName = null,
    string? OtherName = null,
    string? PlaceOfBirth = null,
    string? PlaceOfIssue = null,
    string? PassportType = null,
    bool? HasArabicPassport = null,
    string? MaritalStatus = null,
    string? Religion = null,
    string? Occupation = null,
    string? Qualification = null,
    string? SourceOfDegree = null,
    string? PhoneCountryCode = null,
    string? PhoneNumber = null,
    string? Email = null,
    string? PortOfEntry = null,
    string? PurposeOfVisit = null,
    string? TransportMode = null,
    string? City = null,
    string? District = null,
    string? AddressLine1 = null,
    string? AddressLine2 = null,
    string? PostalCode = null,
    IReadOnlyDictionary<string, string>? FieldProvenance = null
);

public sealed record ApplicatorStepLogDto(
    long Id,
    string Stage,
    string Message,
    string? Details,
    DateTime CreatedAtUtc
);

public sealed record ApplicatorDraftSummaryDto(
    long Id,
    string ReferenceCode,
    string TargetType,
    string Stage,
    string? PrimaryApplicantName,
    int ApplicantCount,
    string? VisaCategory,
    string? VfsCenter,
    string? PauseReason,
    string? ExternalReferenceNo,
    bool HasActiveBrowserSession,
    DateTime UpdatedAtUtc,
    long? SourceSalesVisaId = null,
    long? SourceSalesApplicantId = null
);

public sealed record ApplicatorDraftDetailDto(
    long Id,
    string ReferenceCode,
    string TargetType,
    string Stage,
    string? CustomerEmail,
    string? CustomerPhone,
    string? VisaCategory,
    string? VfsCenter,
    string? PreferredDateFrom,
    string? PreferredDateTo,
    string? TravelDate,
    string? HotelOrHostAddress,
    string? PauseReason,
    string? ExternalReferenceNo,
    string? Notes,
    bool HasActiveBrowserSession,
    string? ActiveBrowserUrl,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    DateTime? CompletedAtUtc,
    IReadOnlyList<ApplicatorApplicantDto> Applicants,
    IReadOnlyList<ApplicatorStepLogDto> StepLogs,
    string? TargetPortalUrl = null,
    string? DefaultBrowserMode = null,
    long? AppliedPresetId = null,
    string? AppliedPresetName = null,
    string? ApplicationCountryCode = null,
    string? VisaType = null,
    string? EntryCount = null,
    string? VisaValidity = null,
    string? ApplicationFor = null,
    string? SaudiMission = null,
    string? PortOfEntry = null,
    string? PurposeOfVisit = null,
    string? TransportMode = null,
    string? InvitationNumber = null,
    string? SponsorIdentificationNumber = null,
    long? SourceSalesVisaId = null,
    long? SourceSalesApplicantId = null
);

public sealed record ApplicatorTargetConfigDto(
    string TargetType,
    string EntryUrl,
    string DefaultBrowserMode
);

public sealed record PassportFileDownloadResult(
    byte[] Content,
    string ContentType,
    string SafeFileName
);

public sealed class CreateDraftRequest
{
    [Required]
    public string TargetType { get; set; } = "BahrainVisa";
    public string? VisaCategory { get; set; }
    public string? VfsCenter { get; set; }
    public string? CustomerEmail { get; set; }
    public string? CustomerPhone { get; set; }
    public string? Notes { get; set; }
    public string? ExternalReferenceNo { get; set; }
    public long? PresetId { get; set; }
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
}

public sealed class UpdateDraftRequest
{
    public string? TargetType { get; set; }
    public string? CustomerEmail { get; set; }
    public string? CustomerPhone { get; set; }
    public string? VisaCategory { get; set; }
    public string? VfsCenter { get; set; }
    public string? PreferredDateFrom { get; set; }
    public string? PreferredDateTo { get; set; }
    public string? TravelDate { get; set; }
    public string? HotelOrHostAddress { get; set; }
    public string? ExternalReferenceNo { get; set; }
    public string? Notes { get; set; }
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
}

public sealed class UpsertApplicantRequest
{
    public string? Prefix { get; set; }
    [Required] public string FirstName { get; set; } = null!;
    public string? SecondName { get; set; }
    public string? OtherName { get; set; }
    [Required] public string LastName { get; set; } = null!;
    [Required] public string PassportNumber { get; set; } = null!;
    [Required] public string DateOfBirth { get; set; } = null!;
    public string? IssueDate { get; set; }
    [Required] public string ExpiryDate { get; set; } = null!;
    public string? PlaceOfBirth { get; set; }
    public string? PlaceOfIssue { get; set; }
    public string? PassportType { get; set; }
    public bool? HasArabicPassport { get; set; }
    public string? NationalityCode { get; set; }
    [Required] public string Nationality { get; set; } = null!;
    public string? IssuingCountryCode { get; set; }
    public string? Gender { get; set; }
    public string? MaritalStatus { get; set; }
    public string? Religion { get; set; }
    public string? Occupation { get; set; }
    public string? Qualification { get; set; }
    public string? SourceOfDegree { get; set; }
    public string? PhoneCountryCode { get; set; }
    public string? PhoneNumber { get; set; }
    public string? Email { get; set; }
    public string? PortOfEntry { get; set; }
    public string? PurposeOfVisit { get; set; }
    public string? TransportMode { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public string? AddressLine1 { get; set; }
    public string? AddressLine2 { get; set; }
    public string? PostalCode { get; set; }
    public bool IsHumanVerified { get; set; } = true;
    public bool ConfirmIdentityReverification { get; set; } = false;
}

public sealed record ApplicatorPresetDto(
    long Id,
    string Name,
    string TargetType,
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
    bool IsDefault,
    bool IsActive,
    string? CreatedBy,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc
);

public sealed class UpsertPresetRequest
{
    [Required, MaxLength(120)] public string Name { get; set; } = null!;
    public string TargetType { get; set; } = "SaudiVfs";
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
}

public sealed record ApplyPresetRequest(long PresetId);

public sealed record StartSessionResponse(
    long DraftId,
    string SessionStatus,
    string Stage,
    string? CurrentUrl,
    string? PauseReason,
    string Message
);

public sealed record BrowserStepActionRequest(
    string Action, // "AutoFill", "PauseForHuman", "MarkFinalReview", "MarkPayment", "Complete", "Cancel"
    string? PauseReason = null,
    string? ExternalReferenceNo = null
);

public sealed record BrowserSessionStatusDto(
    long DraftId,
    bool IsActive,
    string Stage,
    string? CurrentUrl,
    string? PageTitle,
    string? PauseReason,
    bool CaptchaOrSecurityDetected,
    DateTime? StartedAtUtc
);

public sealed record BrowserSessionPdfResult(
    byte[] Content,
    string ContentType,
    string FileName,
    string Source // "Download" | "PagePrintPdf"
);

public sealed record PrintPendingVisaItemDto(
    long VisaApplicationId,
    long ApplicantId,
    string DocumentNumber,
    string HeadName,
    string ClientType,
    string SalesmanName,
    string? VisaPackName,
    string ProcessingStatus,
    string PaymentStatus,
    string? Prefix,
    string? FirstName,
    string? LastName,
    string ApplicantFullName,
    string? Gender,
    string? PassportNo,
    string? Nationality,
    string? DateOfBirth,
    string? GovtFeeReference,
    DateTime? CreatedAtUtc,
    long? ExistingDraftId = null,
    string? ExistingDraftStage = null,
    bool HasActiveBrowserSession = false
);

public sealed record PrintPendingVisaListResponse(
    IReadOnlyList<PrintPendingVisaItemDto> Items,
    int TotalCount,
    int MissingGovtDataCount,
    int PreparedDraftCount,
    bool SalesPortalConfigured,
    bool SalesPortalReachable,
    string? Notice = null
);

public sealed record PreparePrintDraftRequest(long? ApplicantId = null);

public sealed record PaymentCardSummaryDto(
    long Id,
    string Label,
    string CardholderName,
    string MaskedCardNumber,
    string Last4,
    string CardBrand,
    string ExpiryMonth,
    string ExpiryYear,
    bool IsDefault,
    bool IsActive,
    string? CreatedBy,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc
);

public sealed class UpsertPaymentCardRequest
{
    [Required, MaxLength(100)] public string Label { get; set; } = null!;
    [Required, MaxLength(120)] public string CardholderName { get; set; } = null!;
    [MaxLength(32)] public string? CardNumber { get; set; }
    [Required, MaxLength(4)] public string ExpiryMonth { get; set; } = null!;
    [Required, MaxLength(4)] public string ExpiryYear { get; set; } = null!;
    public bool IsDefault { get; set; }
}

public sealed record FillPaymentCardRequest(long? CardId = null);

public sealed record FillPaymentCardResponse(
    long DraftId,
    long CardId,
    string CardLabel,
    string MaskedCardNumber,
    int FilledFieldCount,
    IReadOnlyList<string> FilledFields,
    string Message
);
