using System.Collections.Generic;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Application.Features.Applicator;

public interface IDedicatedPassportOcrService
{
    Task<PassportOcrStatusDto> GetStatusAsync(CancellationToken ct = default);
    Task<PassportOcrResultDto> ExtractAndRecordAsync(
        long userId,
        long? draftId,
        byte[] fileBytes,
        string fileName,
        string? contentType,
        CancellationToken ct = default);
}

public interface IDraftService
{
    Task<IReadOnlyList<ApplicatorDraftSummaryDto>> ListDraftsAsync(long userId, string role, CancellationToken ct = default);
    Task<ApplicatorDraftDetailDto?> GetDraftAsync(long draftId, long userId, string role, CancellationToken ct = default);
    Task<ApplicatorDraftDetailDto> CreateDraftAsync(long userId, CreateDraftRequest request, CancellationToken ct = default);
    Task<ApplicatorDraftDetailDto?> UpdateDraftAsync(long draftId, long userId, string role, UpdateDraftRequest request, CancellationToken ct = default);
    Task<ApplicatorApplicantDto> UploadPassportAndExtractAsync(
        long draftId,
        long userId,
        string role,
        byte[] fileBytes,
        string fileName,
        string? contentType,
        CancellationToken ct = default);
    Task<ApplicatorApplicantDto?> UploadAdditionalPassportPageAsync(
        long draftId,
        long applicantId,
        long userId,
        string role,
        byte[] fileBytes,
        string fileName,
        string? contentType,
        CancellationToken ct = default);
    Task<ApplicatorApplicantDto?> UpdateApplicantAsync(
        long draftId,
        long applicantId,
        long userId,
        string role,
        UpsertApplicantRequest request,
        CancellationToken ct = default);
    Task<bool> DeleteApplicantAsync(long draftId, long applicantId, long userId, string role, CancellationToken ct = default);
    Task<PassportFileDownloadResult?> DownloadPassportAsync(long draftId, long applicantId, long userId, string role, CancellationToken ct = default);
    Task<ApplicatorDraftDetailDto?> ApplyPresetAsync(long draftId, long presetId, long userId, string role, CancellationToken ct = default);
}

public interface IPresetService
{
    Task<IReadOnlyList<ApplicatorPresetDto>> ListPresetsAsync(string? targetType = null, bool includeInactive = false, CancellationToken ct = default);
    Task<ApplicatorPresetDto?> GetPresetAsync(long id, CancellationToken ct = default);
    Task<ApplicatorPresetDto> CreatePresetAsync(long userId, string userName, UpsertPresetRequest request, CancellationToken ct = default);
    Task<ApplicatorPresetDto?> UpdatePresetAsync(long id, UpsertPresetRequest request, CancellationToken ct = default);
    Task<ApplicatorPresetDto?> DuplicatePresetAsync(long id, long userId, string userName, CancellationToken ct = default);
    Task<bool> DeactivatePresetAsync(long id, CancellationToken ct = default);
    Task<ApplicatorPresetDto?> SetDefaultPresetAsync(long id, CancellationToken ct = default);
}

public interface IApplicatorBrowserSessionService
{
    bool HasActiveSession(long draftId);
    string? GetActiveUrl(long draftId);
    Task<BrowserSessionStatusDto> GetStatusAsync(long draftId, long userId, string role, CancellationToken ct = default);
    Task<StartSessionResponse> StartSessionAsync(long draftId, long userId, string role, CancellationToken ct = default);
    Task<StartSessionResponse> ExecuteGuidedStepAsync(
        long draftId,
        long userId,
        string role,
        BrowserStepActionRequest request,
        CancellationToken ct = default);
    Task CloseSessionAsync(long draftId, long userId, string role, CancellationToken ct = default);
    Task AttachWebSocketAsync(long draftId, long userId, string role, WebSocket socket, CancellationToken ct);
    Task<BrowserSessionPdfResult> CapturePdfAsync(long draftId, long userId, string role, CancellationToken ct = default);
    Task<FillPaymentCardResponse> FillPaymentCardAsync(long draftId, long userId, string role, long? cardId = null, CancellationToken ct = default);
    object GetDiagnosticsSnapshot();
}

public interface IPaymentCardService
{
    Task<IReadOnlyList<PaymentCardSummaryDto>> ListCardsAsync(bool includeInactive = false, CancellationToken ct = default);
    Task<PaymentCardSummaryDto?> GetCardAsync(long id, CancellationToken ct = default);
    Task<PaymentCardSummaryDto> CreateCardAsync(long actorUserId, string actorName, UpsertPaymentCardRequest request, CancellationToken ct = default);
    Task<PaymentCardSummaryDto?> UpdateCardAsync(long id, string actorName, UpsertPaymentCardRequest request, CancellationToken ct = default);
    Task<PaymentCardSummaryDto?> SetDefaultCardAsync(long id, CancellationToken ct = default);
    Task<bool> DeactivateCardAsync(long id, CancellationToken ct = default);
    Task<DecryptedPaymentCardForAutofill?> GetCardForAutofillAsync(long? cardId = null, CancellationToken ct = default);
}

public sealed record DecryptedPaymentCardForAutofill(
    long Id,
    string Label,
    string CardholderName,
    string CardNumber,
    string ExpiryMonth,
    string ExpiryYear,
    string MaskedCardNumber
);

public interface ISalesVisaPrintQueueClient
{
    bool IsConfigured { get; }

    Task<SalesPrintPendingFetchResult> GetApprovedBahrainApplicantsAsync(
        string? search = null,
        int page = 1,
        int pageSize = 200,
        CancellationToken ct = default);

    Task<SalesVisaApplicationDetailForPrintDto?> GetVisaApplicationDetailAsync(
        long visaApplicationId,
        CancellationToken ct = default);
}

public interface IPrintPendingService
{
    Task<PrintPendingVisaListResponse> ListPrintPendingAsync(
        long userId,
        string role,
        string? search = null,
        CancellationToken ct = default);

    Task<ApplicatorDraftDetailDto> PrepareDraftForPrintAsync(
        long visaApplicationId,
        long? applicantId,
        long userId,
        string role,
        CancellationToken ct = default);
}

public sealed record SalesVisaApplicationDetailForPrintDto(
    long Id,
    string? DocumentNumber,
    string? VisaPackName,
    string? ClientType,
    string? HeadName,
    string? ProcessingStatus,
    string? PaymentStatus,
    IReadOnlyList<SalesVisaApplicantForPrintDto> Applicants
);

public sealed record SalesVisaApplicantForPrintDto(
    long Id,
    string? Prefix,
    string? FName,
    string? LName,
    System.DateTime? Dob,
    string? Nationality,
    string? ContactNo,
    string? EmailId,
    string? PassportNo,
    string? GovtFeeReference
);

public sealed record SalesPrintPendingFetchResult(
    bool Configured,
    bool Reachable,
    IReadOnlyList<PrintPendingVisaItemDto> Items,
    string? ErrorMessage = null
);

public sealed record AdapterStepOutcome(
    string NextStage,
    string? CurrentUrl,
    string? PauseReason,
    string LogMessage
);
