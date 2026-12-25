using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Application.Features.Applicator;

public sealed class PrintPendingService : IPrintPendingService
{
    private readonly IApplicatorDbContext _db;
    private readonly ISalesVisaPrintQueueClient _salesClient;
    private readonly IDraftService _draftService;
    private readonly IApplicatorBrowserSessionService? _sessions;

    public PrintPendingService(
        IApplicatorDbContext db,
        ISalesVisaPrintQueueClient salesClient,
        IDraftService draftService,
        IApplicatorBrowserSessionService? sessions = null)
    {
        _db = db;
        _salesClient = salesClient;
        _draftService = draftService;
        _sessions = sessions;
    }

    public async Task<PrintPendingVisaListResponse> ListPrintPendingAsync(
        long userId,
        string role,
        string? search = null,
        CancellationToken ct = default)
    {
        var fetch = await _salesClient.GetApprovedBahrainApplicantsAsync(search, 1, 200, ct);
        if (!fetch.Configured || !fetch.Reachable)
        {
            return new PrintPendingVisaListResponse(
                Array.Empty<PrintPendingVisaItemDto>(),
                0,
                0,
                0,
                fetch.Configured,
                fetch.Reachable,
                fetch.ErrorMessage);
        }

        var items = fetch.Items;
        var visaIds = items.Select(i => i.VisaApplicationId).Distinct().ToList();

        var draftQuery = _db.Drafts
            .AsNoTracking()
            .Where(d => d.TargetType == ApplicatorTargets.BahrainVisaPayPrint
                        && d.Stage != ApplicatorStages.Cancelled
                        && d.SourceSalesVisaId.HasValue
                        && visaIds.Contains(d.SourceSalesVisaId.Value));

        if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            draftQuery = draftQuery.Where(d => d.OperatorUserId == userId);
        }

        var matchingDrafts = await draftQuery
            .OrderByDescending(d => d.UpdatedAtUtc)
            .ThenByDescending(d => d.Id)
            .ToListAsync(ct);

        var draftLookup = new Dictionary<(long VisaId, long? AppId), ApplicatorDraft>();
        foreach (var d in matchingDrafts)
        {
            var key = (d.SourceSalesVisaId!.Value, d.SourceSalesApplicantId);
            draftLookup.TryAdd(key, d);
        }

        var enriched = new List<PrintPendingVisaItemDto>(items.Count);
        int missingCount = 0;
        int preparedCount = 0;

        foreach (var item in items)
        {
            ApplicatorDraft? existingDraft = null;
            if (!draftLookup.TryGetValue((item.VisaApplicationId, item.ApplicantId), out existingDraft))
            {
                draftLookup.TryGetValue((item.VisaApplicationId, null), out existingDraft);
            }

            if (string.IsNullOrWhiteSpace(item.PassportNo) ||
                string.IsNullOrWhiteSpace(item.Nationality) ||
                string.IsNullOrWhiteSpace(item.DateOfBirth) ||
                string.IsNullOrWhiteSpace(item.GovtFeeReference))
            {
                missingCount++;
            }

            if (existingDraft != null)
            {
                preparedCount++;
            }

            enriched.Add(item with
            {
                ExistingDraftId = existingDraft?.Id,
                ExistingDraftStage = existingDraft?.Stage,
                HasActiveBrowserSession = existingDraft != null && (_sessions?.HasActiveSession(existingDraft.Id) ?? false)
            });
        }

        return new PrintPendingVisaListResponse(
            enriched,
            enriched.Count,
            missingCount,
            preparedCount,
            SalesPortalConfigured: true,
            SalesPortalReachable: true,
            Notice: null);
    }

    public async Task<ApplicatorDraftDetailDto> PrepareDraftForPrintAsync(
        long visaApplicationId,
        long? applicantId,
        long userId,
        string role,
        CancellationToken ct = default)
    {
        if (!_salesClient.IsConfigured)
            throw new InvalidOperationException("SalesPortal integration is not configured.");

        var detail = await _salesClient.GetVisaApplicationDetailAsync(visaApplicationId, ct)
                     ?? throw new KeyNotFoundException($"Visa application #{visaApplicationId} not found in Sales Portal.");

        var normProc = (detail.ProcessingStatus ?? string.Empty).Trim().ToLowerInvariant();
        if (normProc != "approved")
        {
            throw new InvalidOperationException(
                $"Visa {detail.DocumentNumber ?? $"#{detail.Id}"} is currently '{detail.ProcessingStatus}'. Only Approved Bahrain visas can be prepared for Pay & Print.");
        }

        if (detail.Applicants.Count == 0)
        {
            throw new InvalidOperationException("No applicants found on this visa booking.");
        }

        var targetApplicant = applicantId.HasValue
            ? detail.Applicants.FirstOrDefault(a => a.Id == applicantId.Value)
              ?? throw new KeyNotFoundException($"Applicant #{applicantId.Value} not found on visa #{visaApplicationId}.")
            : detail.Applicants[0];

        var existingQuery = _db.Drafts
            .Include(d => d.Applicants)
            .Include(d => d.StepLogs)
            .Where(d => d.TargetType == ApplicatorTargets.BahrainVisaPayPrint
                        && d.Stage != ApplicatorStages.Cancelled
                        && d.SourceSalesVisaId == visaApplicationId
                        && (d.SourceSalesApplicantId == targetApplicant.Id || d.SourceSalesApplicantId == null));

        if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            existingQuery = existingQuery.Where(d => d.OperatorUserId == userId);
        }

        var existing = await existingQuery
            .OrderByDescending(d => d.UpdatedAtUtc)
            .ThenByDescending(d => d.Id)
            .FirstOrDefaultAsync(ct);

        var cleanDoc = string.IsNullOrWhiteSpace(detail.DocumentNumber) ? $"#{detail.Id}" : detail.DocumentNumber.Trim();
        var govRef = string.IsNullOrWhiteSpace(targetApplicant.GovtFeeReference)
            ? detail.Applicants.Select(a => a.GovtFeeReference).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r))
            : targetApplicant.GovtFeeReference;
        var dob = targetApplicant.Dob.HasValue ? DateOnly.FromDateTime(targetApplicant.Dob.Value.Date) : (DateOnly?)null;
        var hasCompleteFields = !string.IsNullOrWhiteSpace(targetApplicant.PassportNo)
                                && !string.IsNullOrWhiteSpace(targetApplicant.Nationality)
                                && dob.HasValue
                                && !string.IsNullOrWhiteSpace(govRef);

        if (existing != null)
        {
            var now = DateTime.UtcNow;
            existing.SourceSalesVisaId = detail.Id;
            existing.SourceSalesApplicantId = targetApplicant.Id;
            if (!string.IsNullOrWhiteSpace(govRef))
                existing.ExternalReferenceNo = TrimOrNull(govRef, 120);
            if (!string.IsNullOrWhiteSpace(targetApplicant.EmailId) && string.IsNullOrWhiteSpace(existing.CustomerEmail))
                existing.CustomerEmail = TrimOrNull(targetApplicant.EmailId, 200);
            if (!string.IsNullOrWhiteSpace(targetApplicant.ContactNo) && string.IsNullOrWhiteSpace(existing.CustomerPhone))
                existing.CustomerPhone = TrimOrNull(targetApplicant.ContactNo, 40);

            var existingApp = existing.Applicants.OrderBy(a => a.SortOrder).ThenBy(a => a.Id).FirstOrDefault();
            if (existingApp == null)
            {
                existingApp = new ApplicatorApplicant
                {
                    DraftId = existing.Id,
                    SortOrder = 1,
                    CreatedAtUtc = now
                };
                _db.Applicants.Add(existingApp);
            }

            PopulateApplicantFromSales(existingApp, targetApplicant, dob, now);
            existing.UpdatedAtUtc = now;
            await _db.SaveChangesAsync(ct);

            return (await _draftService.GetDraftAsync(existing.Id, userId, role, ct))!;
        }

        var nowUtc = DateTime.UtcNow;
        var refCode = $"BHRPRT-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";
        var draft = new ApplicatorDraft
        {
            ReferenceCode = refCode,
            TargetType = ApplicatorTargets.BahrainVisaPayPrint,
            Stage = hasCompleteFields ? ApplicatorStages.OcrVerified : ApplicatorStages.DraftCreated,
            OperatorUserId = userId,
            VisaCategory = TrimOrNull(detail.VisaPackName, 120) ?? "Bahrain Visa Pay & Print",
            CustomerEmail = TrimOrNull(targetApplicant.EmailId, 200),
            CustomerPhone = TrimOrNull(targetApplicant.ContactNo, 40),
            ExternalReferenceNo = TrimOrNull(govRef, 120),
            SourceSalesVisaId = detail.Id,
            SourceSalesApplicantId = targetApplicant.Id,
            Notes = TrimOrNull($"Prepared from Sales Approved booking {cleanDoc}" +
                               (!string.IsNullOrWhiteSpace(detail.HeadName) ? $" ({detail.HeadName})" : string.Empty), 1000),
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };

        var applicant = new ApplicatorApplicant
        {
            SortOrder = 1,
            CreatedAtUtc = nowUtc
        };
        PopulateApplicantFromSales(applicant, targetApplicant, dob, nowUtc);
        draft.Applicants.Add(applicant);

        draft.StepLogs.Add(new ApplicatorStepLog
        {
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = $"Prepared Pay & Print draft for Sales Visa {cleanDoc} (Govt Ref: {govRef ?? "Missing"}).",
            CreatedAtUtc = nowUtc
        });

        _db.Drafts.Add(draft);
        await _db.SaveChangesAsync(ct);

        return (await _draftService.GetDraftAsync(draft.Id, userId, role, ct))!;
    }

    private static void PopulateApplicantFromSales(
        ApplicatorApplicant target,
        SalesVisaApplicantForPrintDto source,
        DateOnly? dob,
        DateTime nowUtc)
    {
        var gender = InferGenderFromPrefix(source.Prefix);
        target.Prefix = TrimOrNull(source.Prefix, 16);
        target.FirstName = TrimOrNull(source.FName, 120) ?? target.FirstName ?? "Applicant";
        target.LastName = TrimOrNull(source.LName, 120) ?? target.LastName ?? "Unknown";
        target.PassportNumber = TrimOrNull(source.PassportNo?.ToUpperInvariant(), 32);
        target.Nationality = TrimOrNull(source.Nationality, 80);
        target.DateOfBirth = dob;
        if (!string.IsNullOrWhiteSpace(gender))
            target.Gender = gender;
        target.PhoneNumber = TrimOrNull(source.ContactNo, 40) ?? target.PhoneNumber;
        target.Email = TrimOrNull(source.EmailId, 200) ?? target.Email;
        target.IsHumanVerified = !string.IsNullOrWhiteSpace(target.PassportNumber)
                                 && !string.IsNullOrWhiteSpace(target.Nationality)
                                 && target.DateOfBirth.HasValue;
        target.OcrConfidence = "SalesPortal";
        target.OcrWarningsJson = "[]";
        target.FieldProvenanceJson = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["firstName"] = "Sales Portal",
            ["lastName"] = "Sales Portal",
            ["passportNumber"] = "Sales Portal",
            ["nationality"] = "Sales Portal",
            ["dateOfBirth"] = "Sales Portal"
        });
        target.UpdatedAtUtc = nowUtc;
    }

    private static string InferGenderFromPrefix(string? prefix)
    {
        var p = (prefix ?? string.Empty).Trim().TrimEnd('.').ToLowerInvariant();
        return p switch
        {
            "mr" or "master" or "mstr" => "Male",
            "mrs" or "ms" or "miss" => "Female",
            _ => string.Empty
        };
    }

    private static string? TrimOrNull(string? val, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(val)) return null;
        var t = val.Trim();
        return t.Length > maxLen ? t[..maxLen] : t;
    }
}
