using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Application.Features.Applicator;

public sealed class DraftService : IDraftService
{
    private readonly IApplicatorDbContext _db;
    private readonly IDedicatedPassportOcrService _ocr;
    private readonly IApplicatorBrowserSessionService? _sessions;
    private readonly BrowserSessionOptions _browserOptions;

    public DraftService(
        IApplicatorDbContext db,
        IDedicatedPassportOcrService ocr,
        IApplicatorBrowserSessionService? sessions = null,
        IOptions<BrowserSessionOptions>? browserOptions = null)
    {
        _db = db;
        _ocr = ocr;
        _sessions = sessions;
        _browserOptions = browserOptions?.Value ?? new BrowserSessionOptions();
    }

    public async Task<IReadOnlyList<ApplicatorDraftSummaryDto>> ListDraftsAsync(long userId, string role, CancellationToken ct = default)
    {
        var query = _db.Drafts
            .AsNoTracking()
            .Include(d => d.Applicants)
            .AsQueryable();

        if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(d => d.OperatorUserId == userId);
        }

        var drafts = await query
            .OrderByDescending(d => d.UpdatedAtUtc)
            .ThenByDescending(d => d.Id)
            .Take(100)
            .ToListAsync(ct);

        return drafts.Select(d =>
        {
            var firstApp = d.Applicants.OrderBy(a => a.SortOrder).ThenBy(a => a.Id).FirstOrDefault();
            var primaryName = firstApp == null
                ? null
                : string.Join(" ", new[] { firstApp.FirstName, firstApp.LastName }.Where(s => !string.IsNullOrWhiteSpace(s)));

            return new ApplicatorDraftSummaryDto(
                d.Id,
                d.ReferenceCode,
                d.TargetType,
                d.Stage,
                string.IsNullOrWhiteSpace(primaryName) ? null : primaryName,
                d.Applicants.Count,
                d.VisaCategory,
                d.VfsCenter,
                d.PauseReason,
                d.ExternalReferenceNo,
                _sessions?.HasActiveSession(d.Id) ?? false,
                DateTime.SpecifyKind(d.UpdatedAtUtc, DateTimeKind.Utc),
                d.SourceSalesVisaId,
                d.SourceSalesApplicantId
            );
        }).ToList();
    }

    public async Task<ApplicatorDraftDetailDto?> GetDraftAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        var draft = await _db.Drafts
            .AsNoTracking()
            .Include(d => d.Applicants)
            .Include(d => d.StepLogs)
            .FirstOrDefaultAsync(d => d.Id == draftId, ct);

        if (draft == null) return null;
        EnsureOwnerOrAdmin(draft, userId, role);

        return MapDetail(draft);
    }

    public async Task<ApplicatorDraftDetailDto> CreateDraftAsync(long userId, CreateDraftRequest request, CancellationToken ct = default)
    {
        var canonicalTarget = NormalizeTargetType(request.TargetType);
        var now = DateTime.UtcNow;
        var prefix = canonicalTarget switch
        {
            ApplicatorTargets.SaudiVfs => "VFSAPP",
            ApplicatorTargets.BahrainVisaCheck => "BHRCHK",
            ApplicatorTargets.BahrainVisaPayPrint => "BHRPRT",
            _ => "BHRAPP"
        };
        var refCode = $"{prefix}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}";

        var draft = new ApplicatorDraft
        {
            ReferenceCode = refCode,
            TargetType = canonicalTarget,
            Stage = ApplicatorStages.DraftCreated,
            OperatorUserId = userId,
            VisaCategory = TrimOrNull(request.VisaCategory, 120),
            VfsCenter = TrimOrNull(request.VfsCenter, 120),
            CustomerEmail = TrimOrNull(request.CustomerEmail, 200),
            CustomerPhone = TrimOrNull(request.CustomerPhone, 40),
            ExternalReferenceNo = TrimOrNull(request.ExternalReferenceNo, 120),
            Notes = TrimOrNull(request.Notes, 1000),
            ApplicationCountryCode = TrimOrNull(request.ApplicationCountryCode, 80),
            VisaType = TrimOrNull(request.VisaType, 120),
            EntryCount = TrimOrNull(request.EntryCount, 40),
            VisaValidity = TrimOrNull(request.VisaValidity, 60),
            ApplicationFor = TrimOrNull(request.ApplicationFor, 60),
            SaudiMission = TrimOrNull(request.SaudiMission, 160),
            PortOfEntry = TrimOrNull(request.PortOfEntry, 120),
            PurposeOfVisit = TrimOrNull(request.PurposeOfVisit, 200),
            TransportMode = TrimOrNull(request.TransportMode, 60),
            InvitationNumber = TrimOrNull(request.InvitationNumber, 80),
            SponsorIdentificationNumber = TrimOrNull(request.SponsorIdentificationNumber, 80),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        if (request.PresetId.HasValue)
        {
            var preset = await _db.Presets.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.PresetId.Value && p.IsActive, ct)
                ?? throw new ArgumentException($"Active preset #{request.PresetId.Value} not found.");

            ApplyPresetSnapshotToDraft(draft, preset, overwriteWithNonEmptyDraftValues: true);
        }

        if (string.IsNullOrWhiteSpace(draft.VisaCategory) && !string.IsNullOrWhiteSpace(draft.VisaType))
            draft.VisaCategory = draft.VisaType;
        if (string.IsNullOrWhiteSpace(draft.VisaType) && !string.IsNullOrWhiteSpace(draft.VisaCategory))
            draft.VisaType = draft.VisaCategory;

        draft.StepLogs.Add(new ApplicatorStepLog
        {
            ActorUserId = userId,
            Stage = ApplicatorStages.DraftCreated,
            Message = draft.AppliedPresetName != null
                ? $"Created {canonicalTarget} guided application draft {refCode} using preset '{draft.AppliedPresetName}'."
                : $"Created {canonicalTarget} guided application draft {refCode}.",
            CreatedAtUtc = now
        });

        _db.Drafts.Add(draft);
        await _db.SaveChangesAsync(ct);

        return MapDetail(draft);
    }

    public async Task<ApplicatorDraftDetailDto?> UpdateDraftAsync(long draftId, long userId, string role, UpdateDraftRequest request, CancellationToken ct = default)
    {
        var draft = await _db.Drafts
            .Include(d => d.Applicants)
            .Include(d => d.StepLogs)
            .FirstOrDefaultAsync(d => d.Id == draftId, ct);

        if (draft == null) return null;
        EnsureOwnerOrAdmin(draft, userId, role);

        if (!string.IsNullOrWhiteSpace(request.TargetType))
            draft.TargetType = NormalizeTargetType(request.TargetType);
        if (request.CustomerEmail != null)
            draft.CustomerEmail = TrimOrNull(request.CustomerEmail, 200);
        if (request.CustomerPhone != null)
            draft.CustomerPhone = TrimOrNull(request.CustomerPhone, 40);
        if (request.VisaCategory != null)
            draft.VisaCategory = TrimOrNull(request.VisaCategory, 120);
        if (request.VfsCenter != null)
            draft.VfsCenter = TrimOrNull(request.VfsCenter, 120);
        if (request.ApplicationCountryCode != null)
            draft.ApplicationCountryCode = TrimOrNull(request.ApplicationCountryCode, 80);
        if (request.VisaType != null)
        {
            draft.VisaType = TrimOrNull(request.VisaType, 120);
            if (request.VisaCategory == null && !string.IsNullOrWhiteSpace(draft.VisaType))
                draft.VisaCategory = draft.VisaType;
        }
        if (request.EntryCount != null)
            draft.EntryCount = TrimOrNull(request.EntryCount, 40);
        if (request.VisaValidity != null)
            draft.VisaValidity = TrimOrNull(request.VisaValidity, 60);
        if (request.ApplicationFor != null)
            draft.ApplicationFor = TrimOrNull(request.ApplicationFor, 60);
        if (request.SaudiMission != null)
            draft.SaudiMission = TrimOrNull(request.SaudiMission, 160);
        if (request.PortOfEntry != null)
            draft.PortOfEntry = TrimOrNull(request.PortOfEntry, 120);
        if (request.PurposeOfVisit != null)
            draft.PurposeOfVisit = TrimOrNull(request.PurposeOfVisit, 200);
        if (request.TransportMode != null)
            draft.TransportMode = TrimOrNull(request.TransportMode, 60);
        if (request.InvitationNumber != null)
            draft.InvitationNumber = TrimOrNull(request.InvitationNumber, 80);
        if (request.SponsorIdentificationNumber != null)
            draft.SponsorIdentificationNumber = TrimOrNull(request.SponsorIdentificationNumber, 80);
        if (request.HotelOrHostAddress != null)
            draft.HotelOrHostAddress = TrimOrNull(request.HotelOrHostAddress, 400);
        if (request.ExternalReferenceNo != null)
            draft.ExternalReferenceNo = TrimOrNull(request.ExternalReferenceNo, 120);
        if (request.Notes != null)
            draft.Notes = TrimOrNull(request.Notes, 1000);

        if (request.PreferredDateFrom != null)
            draft.PreferredDateFrom = ParseDateOnly(request.PreferredDateFrom);
        if (request.PreferredDateTo != null)
            draft.PreferredDateTo = ParseDateOnly(request.PreferredDateTo);
        if (request.TravelDate != null)
            draft.TravelDate = ParseDateOnly(request.TravelDate);

        draft.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return MapDetail(draft);
    }

    public async Task<ApplicatorApplicantDto> UploadPassportAndExtractAsync(
        long draftId,
        long userId,
        string role,
        byte[] fileBytes,
        string fileName,
        string? contentType,
        CancellationToken ct = default)
    {
        var draft = await _db.Drafts
            .Include(d => d.Applicants)
            .FirstOrDefaultAsync(d => d.Id == draftId, ct)
            ?? throw new KeyNotFoundException($"Draft #{draftId} not found.");

        EnsureOwnerOrAdmin(draft, userId, role);

        var ocr = await _ocr.ExtractAndRecordAsync(userId, draftId, fileBytes, fileName, contentType, ct);

        var uploadsDir = Path.Combine(AppContext.BaseDirectory, "storage", "passports", draft.ReferenceCode);
        Directory.CreateDirectory(uploadsDir);
        var ext = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(ext)) ext = ".jpg";
        var savedFile = $"{Guid.NewGuid():N}{ext}";
        var fullPath = Path.Combine(uploadsDir, savedFile);
        await File.WriteAllBytesAsync(fullPath, fileBytes, ct);

        var now = DateTime.UtcNow;
        var nextSort = draft.Applicants.Count == 0 ? 1 : draft.Applicants.Max(a => a.SortOrder) + 1;

        var warnings = ocr.Warnings.ToList();
        if (!string.IsNullOrWhiteSpace(ocr.AdditionalGivenNames) &&
            !string.Equals(ocr.AdditionalGivenNames.Trim(), ocr.FirstName.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add($"Additional given names visible on passport: '{ocr.AdditionalGivenNames}'. Assign Second/Other name manually only if applicable.");
        }

        var provenance = ocr.FieldProvenance != null
            ? new Dictionary<string, string>(ocr.FieldProvenance, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var applicant = new ApplicatorApplicant
        {
            DraftId = draftId,
            SortOrder = nextSort,
            Prefix = ocr.Prefix,
            FirstName = ocr.FirstName,
            LastName = ocr.LastName,
            PassportNumber = ocr.PassportNumber,
            DateOfBirth = ParseDateOnly(ocr.DateOfBirth),
            IssueDate = ParseDateOnly(ocr.IssueDate),
            ExpiryDate = ParseDateOnly(ocr.ExpiryDate),
            PlaceOfBirth = TrimOrNull(ocr.PlaceOfBirth, 120),
            PlaceOfIssue = TrimOrNull(ocr.PlaceOfIssue, 120),
            PassportType = TrimOrNull(ocr.PassportType, 60),
            NationalityCode = ocr.NationalityCode,
            Nationality = ocr.Nationality,
            IssuingCountryCode = ocr.IssuingCountryCode,
            Gender = ocr.Gender,
            MrzVerified = ocr.MrzVerified,
            OcrConfidence = ocr.Confidence,
            OcrWarningsJson = JsonSerializer.Serialize(warnings),
            FieldProvenanceJson = JsonSerializer.Serialize(provenance),
            IsHumanVerified = false,
            PassportFileName = Path.GetFileName(fileName),
            PassportFilePath = fullPath,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.Applicants.Add(applicant);
        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draftId,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = $"Extracted passport OCR ({ocr.Confidence} confidence, MRZ verified: {ocr.MrzVerified}) using dedicated API key.",
            CreatedAtUtc = now
        });

        draft.UpdatedAtUtc = now;
        await _db.SaveChangesAsync(ct);

        return MapApplicant(applicant);
    }

    public async Task<ApplicatorApplicantDto?> UploadAdditionalPassportPageAsync(
        long draftId,
        long applicantId,
        long userId,
        string role,
        byte[] fileBytes,
        string fileName,
        string? contentType,
        CancellationToken ct = default)
    {
        var draft = await _db.Drafts
            .Include(d => d.Applicants)
            .FirstOrDefaultAsync(d => d.Id == draftId, ct);

        if (draft == null) return null;
        EnsureOwnerOrAdmin(draft, userId, role);

        var app = draft.Applicants.FirstOrDefault(a => a.Id == applicantId);
        if (app == null) return null;

        var ocr = await _ocr.ExtractAndRecordAsync(userId, draftId, fileBytes, fileName, contentType, ct);

        var provenance = DeserializeProvenance(app.FieldProvenanceJson);
        var warnings = DeserializeWarnings(app.OcrWarningsJson).ToList();

        if (app.IssueDate == null && ParseDateOnly(ocr.IssueDate) is DateOnly parsedIssue)
        {
            app.IssueDate = parsedIssue;
            provenance["issueDate"] = "Visual OCR";
        }
        if (app.ExpiryDate == null && ParseDateOnly(ocr.ExpiryDate) is DateOnly parsedExpiry)
        {
            app.ExpiryDate = parsedExpiry;
            provenance["expiryDate"] = ocr.MrzVerified ? "MRZ" : "Visual OCR";
        }
        if ((string.IsNullOrWhiteSpace(app.Gender) || app.Gender == "Other") &&
            !string.IsNullOrWhiteSpace(ocr.Gender) && ocr.Gender != "Other")
        {
            app.Gender = TrimOrNull(ocr.Gender, 20);
            provenance["gender"] = ocr.MrzVerified ? "MRZ" : "Visual OCR";
        }
        if (string.IsNullOrWhiteSpace(app.PlaceOfBirth) && !string.IsNullOrWhiteSpace(ocr.PlaceOfBirth))
        {
            app.PlaceOfBirth = TrimOrNull(ocr.PlaceOfBirth, 120);
            provenance["placeOfBirth"] = "Visual OCR";
        }
        if (string.IsNullOrWhiteSpace(app.PlaceOfIssue) && !string.IsNullOrWhiteSpace(ocr.PlaceOfIssue))
        {
            app.PlaceOfIssue = TrimOrNull(ocr.PlaceOfIssue, 120);
            provenance["placeOfIssue"] = "Visual OCR";
        }
        if (string.IsNullOrWhiteSpace(app.PassportType) && !string.IsNullOrWhiteSpace(ocr.PassportType))
        {
            app.PassportType = TrimOrNull(ocr.PassportType, 60);
            provenance["passportType"] = "Visual OCR";
        }
        if (!string.IsNullOrWhiteSpace(ocr.AdditionalGivenNames))
        {
            warnings.Add($"Additional given names visible on additional page: '{ocr.AdditionalGivenNames}'. Review manually if applicable.");
        }

        if (!string.IsNullOrWhiteSpace(ocr.PassportNumber) &&
            !string.IsNullOrWhiteSpace(app.PassportNumber) &&
            !string.Equals(ocr.PassportNumber.Trim(), app.PassportNumber.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add($"Additional page passport number '{ocr.PassportNumber}' differs from applicant passport '{app.PassportNumber}' — re-verify carefully.");
            app.IsHumanVerified = false;
        }

        app.OcrWarningsJson = JsonSerializer.Serialize(warnings.Distinct().ToList());
        app.FieldProvenanceJson = JsonSerializer.Serialize(provenance);
        app.UpdatedAtUtc = DateTime.UtcNow;

        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draftId,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = $"Processed additional passport page for applicant #{app.SortOrder}.",
            CreatedAtUtc = DateTime.UtcNow
        });

        draft.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return MapApplicant(app);
    }

    public async Task<ApplicatorApplicantDto?> UpdateApplicantAsync(
        long draftId,
        long applicantId,
        long userId,
        string role,
        UpsertApplicantRequest request,
        CancellationToken ct = default)
    {
        var draft = await _db.Drafts
            .Include(d => d.Applicants)
            .FirstOrDefaultAsync(d => d.Id == draftId, ct);

        if (draft == null) return null;
        EnsureOwnerOrAdmin(draft, userId, role);

        var app = draft.Applicants.FirstOrDefault(a => a.Id == applicantId);
        if (app == null) return null;

        var parsedDob = ParseDateOnly(request.DateOfBirth)
            ?? throw new ArgumentException("Valid DateOfBirth (YYYY-MM-DD) is required.");
        DateOnly? parsedIssue = null;
        if (!string.IsNullOrWhiteSpace(request.IssueDate))
        {
            parsedIssue = ParseDateOnly(request.IssueDate)
                ?? throw new ArgumentException("Valid IssueDate (YYYY-MM-DD) is required.");
        }
        var parsedExp = ParseDateOnly(request.ExpiryDate)
            ?? throw new ArgumentException("Valid ExpiryDate (YYYY-MM-DD) is required.");

        var nextFirst = request.FirstName.Trim();
        var nextSecond = TrimOrNull(request.SecondName, 120);
        var nextOther = TrimOrNull(request.OtherName, 120);
        var nextLast = request.LastName.Trim();
        var nextPassport = request.PassportNumber.Trim().ToUpperInvariant();
        var nextPlaceOfBirth = TrimOrNull(request.PlaceOfBirth, 120);
        var nextPlaceOfIssue = TrimOrNull(request.PlaceOfIssue, 120);
        var nextPassportType = TrimOrNull(request.PassportType, 60);
        var nextNatCode = TrimOrNull(request.NationalityCode, 10)?.ToUpperInvariant();
        var nextNat = request.Nationality.Trim();
        var nextIssCode = TrimOrNull(request.IssuingCountryCode, 10)?.ToUpperInvariant();
        var nextGender = TrimOrNull(request.Gender, 8);

        var identityChanged =
            !string.Equals(app.FirstName, nextFirst, StringComparison.Ordinal) ||
            !string.Equals(app.SecondName, nextSecond, StringComparison.Ordinal) ||
            !string.Equals(app.OtherName, nextOther, StringComparison.Ordinal) ||
            !string.Equals(app.LastName, nextLast, StringComparison.Ordinal) ||
            !string.Equals(app.PassportNumber, nextPassport, StringComparison.OrdinalIgnoreCase) ||
            app.DateOfBirth != parsedDob ||
            app.IssueDate != parsedIssue ||
            app.ExpiryDate != parsedExp ||
            !string.Equals(app.PlaceOfBirth, nextPlaceOfBirth, StringComparison.Ordinal) ||
            !string.Equals(app.PlaceOfIssue, nextPlaceOfIssue, StringComparison.Ordinal) ||
            !string.Equals(app.PassportType, nextPassportType, StringComparison.Ordinal) ||
            app.HasArabicPassport != request.HasArabicPassport ||
            !string.Equals(app.NationalityCode, nextNatCode, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(app.Nationality, nextNat, StringComparison.Ordinal) ||
            !string.Equals(app.IssuingCountryCode, nextIssCode, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(app.Gender, nextGender, StringComparison.Ordinal);

        var provenance = DeserializeProvenance(app.FieldProvenanceJson);
        TrackOperatorProvenance(provenance, "firstName", app.FirstName, nextFirst);
        TrackOperatorProvenance(provenance, "secondName", app.SecondName, nextSecond);
        TrackOperatorProvenance(provenance, "otherName", app.OtherName, nextOther);
        TrackOperatorProvenance(provenance, "lastName", app.LastName, nextLast);
        TrackOperatorProvenance(provenance, "passportNumber", app.PassportNumber, nextPassport);
        TrackOperatorProvenance(provenance, "dateOfBirth", app.DateOfBirth?.ToString("yyyy-MM-dd"), parsedDob.ToString("yyyy-MM-dd"));
        TrackOperatorProvenance(provenance, "issueDate", app.IssueDate?.ToString("yyyy-MM-dd"), parsedIssue?.ToString("yyyy-MM-dd"));
        TrackOperatorProvenance(provenance, "expiryDate", app.ExpiryDate?.ToString("yyyy-MM-dd"), parsedExp.ToString("yyyy-MM-dd"));
        TrackOperatorProvenance(provenance, "placeOfBirth", app.PlaceOfBirth, nextPlaceOfBirth);
        TrackOperatorProvenance(provenance, "placeOfIssue", app.PlaceOfIssue, nextPlaceOfIssue);
        TrackOperatorProvenance(provenance, "passportType", app.PassportType, nextPassportType);
        TrackOperatorProvenance(provenance, "nationalityCode", app.NationalityCode, nextNatCode);
        TrackOperatorProvenance(provenance, "issuingCountryCode", app.IssuingCountryCode, nextIssCode);
        TrackOperatorProvenance(provenance, "gender", app.Gender, nextGender);
        TrackOperatorProvenance(provenance, "maritalStatus", app.MaritalStatus, TrimOrNull(request.MaritalStatus, 40));
        TrackOperatorProvenance(provenance, "religion", app.Religion, TrimOrNull(request.Religion, 60));
        TrackOperatorProvenance(provenance, "occupation", app.Occupation, TrimOrNull(request.Occupation, 120));
        TrackOperatorProvenance(provenance, "qualification", app.Qualification, TrimOrNull(request.Qualification, 120));
        TrackOperatorProvenance(provenance, "sourceOfDegree", app.SourceOfDegree, TrimOrNull(request.SourceOfDegree, 160));
        TrackOperatorProvenance(provenance, "phoneCountryCode", app.PhoneCountryCode, TrimOrNull(request.PhoneCountryCode, 16));
        TrackOperatorProvenance(provenance, "phoneNumber", app.PhoneNumber, TrimOrNull(request.PhoneNumber, 40));
        TrackOperatorProvenance(provenance, "email", app.Email, TrimOrNull(request.Email, 200));
        TrackOperatorProvenance(provenance, "city", app.City, TrimOrNull(request.City, 120));
        TrackOperatorProvenance(provenance, "addressLine1", app.AddressLine1, TrimOrNull(request.AddressLine1, 250));

        var wasVerified = app.IsHumanVerified;

        app.Prefix = TrimOrNull(request.Prefix, 16);
        app.FirstName = nextFirst;
        app.SecondName = nextSecond;
        app.OtherName = nextOther;
        app.LastName = nextLast;
        app.PassportNumber = nextPassport;
        app.DateOfBirth = parsedDob;
        app.IssueDate = parsedIssue;
        app.ExpiryDate = parsedExp;
        app.PlaceOfBirth = nextPlaceOfBirth;
        app.PlaceOfIssue = nextPlaceOfIssue;
        app.PassportType = nextPassportType;
        app.HasArabicPassport = request.HasArabicPassport;
        app.NationalityCode = nextNatCode;
        app.Nationality = nextNat;
        app.IssuingCountryCode = nextIssCode;
        app.Gender = nextGender;
        app.MaritalStatus = TrimOrNull(request.MaritalStatus, 40);
        app.Religion = TrimOrNull(request.Religion, 60);
        app.Occupation = TrimOrNull(request.Occupation, 120);
        app.Qualification = TrimOrNull(request.Qualification, 120);
        app.SourceOfDegree = TrimOrNull(request.SourceOfDegree, 160);
        app.PhoneCountryCode = TrimOrNull(request.PhoneCountryCode, 16);
        app.PhoneNumber = TrimOrNull(request.PhoneNumber, 40);
        app.Email = TrimOrNull(request.Email, 200);
        app.PortOfEntry = TrimOrNull(request.PortOfEntry, 120);
        app.PurposeOfVisit = TrimOrNull(request.PurposeOfVisit, 200);
        app.TransportMode = TrimOrNull(request.TransportMode, 60);
        app.City = TrimOrNull(request.City, 120);
        app.District = TrimOrNull(request.District, 120);
        app.AddressLine1 = TrimOrNull(request.AddressLine1, 250);
        app.AddressLine2 = TrimOrNull(request.AddressLine2, 250);
        app.PostalCode = TrimOrNull(request.PostalCode, 32);
        app.FieldProvenanceJson = JsonSerializer.Serialize(provenance);

        if (wasVerified && identityChanged && !request.ConfirmIdentityReverification)
        {
            app.IsHumanVerified = false;
            if (draft.Stage == ApplicatorStages.OcrVerified)
                draft.Stage = ApplicatorStages.DraftCreated;
        }
        else
        {
            app.IsHumanVerified = request.IsHumanVerified;
        }

        app.UpdatedAtUtc = DateTime.UtcNow;

        if (draft.Applicants.All(a => a.IsHumanVerified) && draft.Stage == ApplicatorStages.DraftCreated)
        {
            draft.Stage = ApplicatorStages.OcrVerified;
        }

        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draftId,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = app.IsHumanVerified
                ? $"Human verified passport details for applicant #{app.SortOrder}."
                : $"Updated details for applicant #{app.SortOrder} (re-verification required).",
            CreatedAtUtc = DateTime.UtcNow
        });

        draft.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return MapApplicant(app);
    }

    public async Task<bool> DeleteApplicantAsync(long draftId, long applicantId, long userId, string role, CancellationToken ct = default)
    {
        var draft = await _db.Drafts
            .Include(d => d.Applicants)
            .FirstOrDefaultAsync(d => d.Id == draftId, ct);

        if (draft == null) return false;
        EnsureOwnerOrAdmin(draft, userId, role);

        var app = draft.Applicants.FirstOrDefault(a => a.Id == applicantId);
        if (app == null) return false;

        if (!string.IsNullOrWhiteSpace(app.PassportFilePath) && File.Exists(app.PassportFilePath))
        {
            try { File.Delete(app.PassportFilePath); } catch { }
        }

        _db.Applicants.Remove(app);
        draft.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<PassportFileDownloadResult?> DownloadPassportAsync(
        long draftId,
        long applicantId,
        long userId,
        string role,
        CancellationToken ct = default)
    {
        var draft = await _db.Drafts
            .Include(d => d.Applicants)
            .FirstOrDefaultAsync(d => d.Id == draftId, ct);

        if (draft == null) return null;
        EnsureOwnerOrAdmin(draft, userId, role);

        var app = draft.Applicants.FirstOrDefault(a => a.Id == applicantId && a.DraftId == draftId);
        if (app == null || string.IsNullOrWhiteSpace(app.PassportFilePath))
            return null;

        var storageRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "storage", "passports"));
        var rootWithSeparator = storageRoot.EndsWith(Path.DirectorySeparatorChar)
            ? storageRoot
            : storageRoot + Path.DirectorySeparatorChar;
        var resolvedPath = Path.GetFullPath(app.PassportFilePath);

        var pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        if (!resolvedPath.StartsWith(rootWithSeparator, pathComparison))
            throw new UnauthorizedAccessException("Stored passport path is outside the allowed storage directory.");

        if (!File.Exists(resolvedPath))
            return null;

        var bytes = await File.ReadAllBytesAsync(resolvedPath, ct);
        var ext = Path.GetExtension(resolvedPath);
        var contentType = ResolvePassportMimeType(bytes, ext);
        var safeFileName = SanitizeDownloadFileName(app.PassportFileName, applicantId, ext);

        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draftId,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = $"Downloaded original passport file for applicant #{app.SortOrder}.",
            CreatedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        return new PassportFileDownloadResult(bytes, contentType, safeFileName);
    }

    public async Task<ApplicatorDraftDetailDto?> ApplyPresetAsync(
        long draftId,
        long presetId,
        long userId,
        string role,
        CancellationToken ct = default)
    {
        var draft = await _db.Drafts
            .Include(d => d.Applicants)
            .Include(d => d.StepLogs)
            .FirstOrDefaultAsync(d => d.Id == draftId, ct);

        if (draft == null) return null;
        EnsureOwnerOrAdmin(draft, userId, role);

        var preset = await _db.Presets.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == presetId && p.IsActive, ct)
            ?? throw new KeyNotFoundException($"Active preset #{presetId} not found.");

        ApplyPresetSnapshotToDraft(draft, preset, overwriteWithNonEmptyDraftValues: false);
        draft.UpdatedAtUtc = DateTime.UtcNow;

        draft.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draftId,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = $"Applied preset '{preset.Name}' snapshot to draft.",
            CreatedAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return MapDetail(draft);
    }

    private static void ApplyPresetSnapshotToDraft(
        ApplicatorDraft draft,
        ApplicatorPreset preset,
        bool overwriteWithNonEmptyDraftValues)
    {
        draft.AppliedPresetId = preset.Id;
        draft.AppliedPresetName = preset.Name;

        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.ApplicationCountryCode))
            draft.ApplicationCountryCode = preset.ApplicationCountryCode;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.VisaType))
            draft.VisaType = preset.VisaType;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.VisaCategory))
            draft.VisaCategory = preset.VisaType ?? draft.VisaCategory;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.EntryCount))
            draft.EntryCount = preset.EntryCount;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.VisaValidity))
            draft.VisaValidity = preset.VisaValidity;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.ApplicationFor))
            draft.ApplicationFor = preset.ApplicationFor;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.VfsCenter))
            draft.VfsCenter = preset.VfsCenter;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.SaudiMission))
            draft.SaudiMission = preset.SaudiMission;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.PortOfEntry))
            draft.PortOfEntry = preset.PortOfEntry;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.PurposeOfVisit))
            draft.PurposeOfVisit = preset.PurposeOfVisit;
        if (!overwriteWithNonEmptyDraftValues || string.IsNullOrWhiteSpace(draft.TransportMode))
            draft.TransportMode = preset.TransportMode;
    }

    private ApplicatorDraftDetailDto MapDetail(ApplicatorDraft d) => new(
        Id: d.Id,
        ReferenceCode: d.ReferenceCode,
        TargetType: d.TargetType,
        Stage: d.Stage,
        CustomerEmail: d.CustomerEmail,
        CustomerPhone: d.CustomerPhone,
        VisaCategory: d.VisaCategory,
        VfsCenter: d.VfsCenter,
        PreferredDateFrom: d.PreferredDateFrom?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        PreferredDateTo: d.PreferredDateTo?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TravelDate: d.TravelDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        HotelOrHostAddress: d.HotelOrHostAddress,
        PauseReason: d.PauseReason,
        ExternalReferenceNo: d.ExternalReferenceNo,
        Notes: d.Notes,
        HasActiveBrowserSession: _sessions?.HasActiveSession(d.Id) ?? false,
        ActiveBrowserUrl: _sessions?.GetActiveUrl(d.Id),
        CreatedAtUtc: DateTime.SpecifyKind(d.CreatedAtUtc, DateTimeKind.Utc),
        UpdatedAtUtc: DateTime.SpecifyKind(d.UpdatedAtUtc, DateTimeKind.Utc),
        CompletedAtUtc: d.CompletedAtUtc.HasValue ? DateTime.SpecifyKind(d.CompletedAtUtc.Value, DateTimeKind.Utc) : null,
        Applicants: d.Applicants.OrderBy(a => a.SortOrder).ThenBy(a => a.Id).Select(MapApplicant).ToList(),
        StepLogs: d.StepLogs.OrderByDescending(l => l.CreatedAtUtc).ThenByDescending(l => l.Id).Select(l => new ApplicatorStepLogDto(
            l.Id, l.Stage, l.Message, l.Details, DateTime.SpecifyKind(l.CreatedAtUtc, DateTimeKind.Utc)
        )).ToList(),
        TargetPortalUrl: BrowserTargetPolicy.ResolveApprovedPortalUrl(_browserOptions, d.TargetType),
        DefaultBrowserMode: BrowserTargetPolicy.ResolveDefaultBrowserMode(_browserOptions, d.TargetType),
        AppliedPresetId: d.AppliedPresetId,
        AppliedPresetName: d.AppliedPresetName,
        ApplicationCountryCode: d.ApplicationCountryCode,
        VisaType: d.VisaType,
        EntryCount: d.EntryCount,
        VisaValidity: d.VisaValidity,
        ApplicationFor: d.ApplicationFor,
        SaudiMission: d.SaudiMission,
        PortOfEntry: d.PortOfEntry,
        PurposeOfVisit: d.PurposeOfVisit,
        TransportMode: d.TransportMode,
        InvitationNumber: d.InvitationNumber,
        SponsorIdentificationNumber: d.SponsorIdentificationNumber,
        SourceSalesVisaId: d.SourceSalesVisaId,
        SourceSalesApplicantId: d.SourceSalesApplicantId
    );

    private static ApplicatorApplicantDto MapApplicant(ApplicatorApplicant a)
    {
        var warnings = DeserializeWarnings(a.OcrWarningsJson);
        var provenance = DeserializeProvenance(a.FieldProvenanceJson);

        return new ApplicatorApplicantDto(
            a.Id,
            a.SortOrder,
            a.Prefix,
            a.FirstName,
            a.LastName,
            a.PassportNumber,
            a.DateOfBirth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            a.IssueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            a.ExpiryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            a.NationalityCode,
            a.Nationality,
            a.IssuingCountryCode,
            a.Gender,
            a.MrzVerified,
            a.OcrConfidence,
            warnings,
            a.IsHumanVerified,
            a.PassportFileName,
            a.SecondName,
            a.OtherName,
            a.PlaceOfBirth,
            a.PlaceOfIssue,
            a.PassportType,
            a.HasArabicPassport,
            a.MaritalStatus,
            a.Religion,
            a.Occupation,
            a.Qualification,
            a.SourceOfDegree,
            a.PhoneCountryCode,
            a.PhoneNumber,
            a.Email,
            a.PortOfEntry,
            a.PurposeOfVisit,
            a.TransportMode,
            a.City,
            a.District,
            a.AddressLine1,
            a.AddressLine2,
            a.PostalCode,
            provenance
        );
    }

    private static IReadOnlyList<string> DeserializeWarnings(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>(); }
        catch { return Array.Empty<string>(); }
    }

    private static Dictionary<string, string> DeserializeProvenance(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                   ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static void TrackOperatorProvenance(
        Dictionary<string, string> provenance,
        string key,
        string? previous,
        string? next)
    {
        if (!string.IsNullOrWhiteSpace(next) &&
            !string.Equals(previous?.Trim(), next.Trim(), StringComparison.Ordinal))
        {
            provenance[key] = "Operator";
        }
    }

    private static void EnsureOwnerOrAdmin(ApplicatorDraft draft, long userId, string role)
    {
        if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) && draft.OperatorUserId != userId)
            throw new UnauthorizedAccessException("You do not have access to this applicator draft.");
    }

    private static string NormalizeTargetType(string? target) =>
        (target ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "saudivfs" or "saudi_vfs" or "vfs" or "tasheer" => ApplicatorTargets.SaudiVfs,
            "bahrainvisapayprint" or "bahrain_visa_pay_print" or "bahrainpayprint" or "payprint" or "bahrainprint" => ApplicatorTargets.BahrainVisaPayPrint,
            "bahrainvisacheck" or "bahrain_visa_check" or "bahraincheck" or "bahrain_check" => ApplicatorTargets.BahrainVisaCheck,
            "bahrainvisa" or "bahrain_visa" or "bahrain" => ApplicatorTargets.BahrainVisa,
            _ => throw new ArgumentException("Valid TargetType (BahrainVisa, BahrainVisaCheck, BahrainVisaPayPrint, or SaudiVfs) is required.")
        };

    private static DateOnly? ParseDateOnly(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    private static string? TrimOrNull(string? val, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(val)) return null;
        var t = val.Trim();
        return t.Length > maxLen ? t[..maxLen] : t;
    }

    private static string ResolvePassportMimeType(byte[] bytes, string ext)
    {
        if (bytes.Length >= 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46)
            return "application/pdf";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "image/jpeg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return "image/png";
        if (bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return "image/webp";

        return ext.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".pdf" => "application/pdf",
            _ => "application/octet-stream"
        };
    }

    private static string SanitizeDownloadFileName(string? originalName, long applicantId, string fallbackExt)
    {
        var ext = string.IsNullOrWhiteSpace(fallbackExt) ? ".bin" : fallbackExt.ToLowerInvariant();
        var baseName = Path.GetFileNameWithoutExtension(originalName ?? string.Empty);
        var cleanChars = baseName
            .Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '_')
            .ToArray();
        var safeBase = new string(cleanChars).Trim('_');
        if (string.IsNullOrWhiteSpace(safeBase))
            safeBase = $"applicant-{applicantId}-passport";
        if (safeBase.Length > 80)
            safeBase = safeBase[..80];

        return $"{safeBase}{ext}";
    }
}
