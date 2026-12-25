using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Application.Features.Applicator;

public interface IExtensionAuthService
{
    Task<CreateExtensionPairingResponse> CreatePairingAsync(
        long draftId,
        long userId,
        string role,
        string? extensionId,
        CancellationToken ct = default);

    Task<ExtensionPairingStatusDto?> ApprovePairingAsync(
        long pairingId,
        long userId,
        string role,
        string? extensionId,
        CancellationToken ct = default);

    Task<ExtensionPairingStatusDto?> GetPairingStatusAsync(
        long pairingId,
        long userId,
        string role,
        CancellationToken ct = default);

    Task<ExchangeExtensionPairingResponse> ExchangePairingAsync(
        ExchangeExtensionPairingRequest request,
        string rateLimitKey,
        CancellationToken ct = default);

    Task<IReadOnlyList<ExtensionSessionDto>> ListDraftSessionsForOperatorAsync(
        long draftId,
        long userId,
        string role,
        CancellationToken ct = default);

    Task<ExtensionSessionDto?> ValidateSessionTokenAsync(
        string? rawToken,
        string? extensionId,
        CancellationToken ct = default);

    Task<bool> RevokeByTokenAsync(string? rawToken, string? extensionId, CancellationToken ct = default);

    Task<int> RevokeByOperatorAsync(
        long userId,
        string role,
        long? sessionId,
        long? draftId,
        CancellationToken ct = default);

    Task<ExtensionDraftDto?> GetExtensionDraftAsync(
        string? rawToken,
        string? extensionId,
        CancellationToken ct = default);

    Task<IReadOnlyList<ExtensionApplicantSummaryDto>> ListVerifiedApplicantsAsync(
        string? rawToken,
        string? extensionId,
        CancellationToken ct = default);

    Task<ExtensionApplicantPayloadDto> GetVerifiedApplicantAsync(
        string? rawToken,
        string? extensionId,
        long applicantId,
        string? section,
        CancellationToken ct = default);

    Task RecordActivityAsync(
        string? rawToken,
        string? extensionId,
        ExtensionActivityRequest request,
        CancellationToken ct = default);
}

public sealed class ExtensionOptions
{
    public const string SectionName = "Extension";
    public int PairingExpiryMinutes { get; set; } = 5;
    public int SessionExpiryHours { get; set; } = 4;
    public int MaxRequestsPerMinute { get; set; } = 12;
    public string[] AllowedExtensionIds { get; set; } = Array.Empty<string>();
}

public sealed class ExtensionAuthService : IExtensionAuthService
{
    private const string PairingAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IApplicatorDbContext _db;
    private readonly BrowserSessionOptions _browserOptions;
    private readonly ExtensionOptions _extOptions;
    private readonly ConcurrentDictionary<string, Queue<DateTime>> _rateWindows = new();

    public ExtensionAuthService(
        IApplicatorDbContext db,
        IOptions<BrowserSessionOptions>? browserOptions = null,
        IOptions<ExtensionOptions>? extOptions = null)
    {
        _db = db;
        _browserOptions = browserOptions?.Value ?? new BrowserSessionOptions();
        _extOptions = extOptions?.Value ?? new ExtensionOptions();
    }

    public async Task<CreateExtensionPairingResponse> CreatePairingAsync(
        long draftId,
        long userId,
        string role,
        string? extensionId,
        CancellationToken ct = default)
    {
        EnforceRateLimit($"create:{userId}");
        ValidateExtensionIdAllowlist(extensionId);

        var draft = await _db.Drafts.FirstOrDefaultAsync(d => d.Id == draftId, ct)
            ?? throw new KeyNotFoundException($"Draft #{draftId} not found.");
        EnsureDraftAccess(draft, userId, role);

        var now = DateTime.UtcNow;
        var activePending = await _db.ExtensionPairings
            .Where(p => p.DraftId == draftId && p.OperatorUserId == userId &&
                        (p.Status == ExtensionPairingStatuses.Pending || p.Status == ExtensionPairingStatuses.Approved))
            .ToListAsync(ct);

        foreach (var stale in activePending)
        {
            stale.Status = ExtensionPairingStatuses.Revoked;
        }

        var rawCode = GeneratePairingCode();
        var ttlMinutes = Math.Clamp(_extOptions.PairingExpiryMinutes, 1, 15);
        var pairing = new ApplicatorExtensionPairing
        {
            PairingCodeHash = ComputeSha256Hex(NormalizePairingCode(rawCode)),
            DraftId = draftId,
            OperatorUserId = userId,
            ExtensionId = CleanOptional(extensionId, 128),
            Status = ExtensionPairingStatuses.Pending,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddMinutes(ttlMinutes)
        };

        _db.ExtensionPairings.Add(pairing);
        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draftId,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = "Created single-use browser extension pairing code (awaiting approval).",
            CreatedAtUtc = now
        });

        await _db.SaveChangesAsync(ct);

        return new CreateExtensionPairingResponse(
            pairing.Id,
            draftId,
            rawCode,
            pairing.Status,
            DateTime.SpecifyKind(pairing.ExpiresAtUtc, DateTimeKind.Utc)
        );
    }

    public async Task<ExtensionPairingStatusDto?> ApprovePairingAsync(
        long pairingId,
        long userId,
        string role,
        string? extensionId,
        CancellationToken ct = default)
    {
        ValidateExtensionIdAllowlist(extensionId);

        var pairing = await _db.ExtensionPairings
            .Include(p => p.Draft)
            .FirstOrDefaultAsync(p => p.Id == pairingId, ct);

        if (pairing == null) return null;
        EnsureDraftAccess(pairing.Draft, userId, role);

        var now = DateTime.UtcNow;
        if (pairing.ExpiresAtUtc <= now)
        {
            pairing.Status = ExtensionPairingStatuses.Expired;
            await _db.SaveChangesAsync(ct);
            throw new InvalidOperationException("Pairing request has expired. Create a new pairing code.");
        }

        if (pairing.Status == ExtensionPairingStatuses.Exchanged || pairing.Status == ExtensionPairingStatuses.Revoked)
            throw new InvalidOperationException($"Pairing request cannot be approved in state '{pairing.Status}'.");

        if (!string.IsNullOrWhiteSpace(extensionId))
            pairing.ExtensionId = CleanOptional(extensionId, 128);

        pairing.Status = ExtensionPairingStatuses.Approved;
        pairing.ApprovedAtUtc = now;

        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = pairing.DraftId,
            ActorUserId = userId,
            Stage = pairing.Draft.Stage,
            Message = "Operator approved browser extension pairing.",
            CreatedAtUtc = now
        });

        await _db.SaveChangesAsync(ct);
        return MapPairingStatus(pairing);
    }

    public async Task<ExtensionPairingStatusDto?> GetPairingStatusAsync(
        long pairingId,
        long userId,
        string role,
        CancellationToken ct = default)
    {
        var pairing = await _db.ExtensionPairings
            .Include(p => p.Draft)
            .FirstOrDefaultAsync(p => p.Id == pairingId, ct);

        if (pairing == null) return null;
        EnsureDraftAccess(pairing.Draft, userId, role);

        if ((pairing.Status == ExtensionPairingStatuses.Pending || pairing.Status == ExtensionPairingStatuses.Approved) &&
            pairing.ExpiresAtUtc <= DateTime.UtcNow)
        {
            pairing.Status = ExtensionPairingStatuses.Expired;
            await _db.SaveChangesAsync(ct);
        }

        return MapPairingStatus(pairing);
    }

    public async Task<ExchangeExtensionPairingResponse> ExchangePairingAsync(
        ExchangeExtensionPairingRequest request,
        string rateLimitKey,
        CancellationToken ct = default)
    {
        EnforceRateLimit($"exchange:{rateLimitKey}");
        ValidateExtensionIdAllowlist(request.ExtensionId);

        var normalizedCode = NormalizePairingCode(request.PairingCode);
        if (normalizedCode.Length < 6)
            throw new UnauthorizedAccessException("Invalid pairing code.");

        var hash = ComputeSha256Hex(normalizedCode);
        var pairing = await _db.ExtensionPairings
            .Include(p => p.Draft)
            .FirstOrDefaultAsync(p => p.PairingCodeHash == hash, ct)
            ?? throw new UnauthorizedAccessException("Invalid or unrecognized pairing code.");

        var now = DateTime.UtcNow;
        if (pairing.ExpiresAtUtc <= now)
        {
            pairing.Status = ExtensionPairingStatuses.Expired;
            await _db.SaveChangesAsync(ct);
            throw new UnauthorizedAccessException("Pairing code has expired.");
        }

        if (pairing.Status == ExtensionPairingStatuses.Pending)
            throw new InvalidOperationException("Pairing code has not been approved in Texas Applicator Portal yet.");

        if (pairing.Status != ExtensionPairingStatuses.Approved)
            throw new UnauthorizedAccessException("Pairing code has already been used or revoked.");

        if (!string.IsNullOrWhiteSpace(pairing.ExtensionId) &&
            !string.Equals(pairing.ExtensionId, CleanOptional(request.ExtensionId, 128), StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("Extension ID does not match the approved pairing.");
        }

        // Single-use transition (replay prevention)
        pairing.Status = ExtensionPairingStatuses.Exchanged;
        pairing.ExchangedAtUtc = now;

        var boundExtensionId = pairing.ExtensionId ?? CleanOptional(request.ExtensionId, 128);
        var rawToken = GenerateExtensionSessionToken();
        var sessionTtlHours = Math.Clamp(_extOptions.SessionExpiryHours, 1, 24);

        var session = new ApplicatorExtensionSession
        {
            SessionTokenHash = ComputeSha256Hex(rawToken),
            DraftId = pairing.DraftId,
            OperatorUserId = pairing.OperatorUserId,
            PairingId = pairing.Id,
            ExtensionId = boundExtensionId,
            DeviceLabel = CleanOptional(request.DeviceLabel, 120),
            IsRevoked = false,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddHours(sessionTtlHours),
            LastUsedAtUtc = now
        };

        _db.ExtensionSessions.Add(session);
        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = pairing.DraftId,
            ActorUserId = pairing.OperatorUserId,
            Stage = pairing.Draft.Stage,
            Message = "Browser extension session paired.",
            CreatedAtUtc = now
        });

        await _db.SaveChangesAsync(ct);

        return new ExchangeExtensionPairingResponse(
            rawToken,
            DateTime.SpecifyKind(session.ExpiresAtUtc, DateTimeKind.Utc),
            pairing.DraftId,
            pairing.Draft.ReferenceCode,
            pairing.Draft.TargetType,
            BrowserTargetPolicy.ResolveApprovedPortalUrl(_browserOptions, pairing.Draft.TargetType),
            pairing.Draft.AppliedPresetName
        );
    }

    public async Task<IReadOnlyList<ExtensionSessionDto>> ListDraftSessionsForOperatorAsync(
        long draftId,
        long userId,
        string role,
        CancellationToken ct = default)
    {
        var draft = await _db.Drafts.AsNoTracking().FirstOrDefaultAsync(d => d.Id == draftId, ct)
            ?? throw new KeyNotFoundException($"Draft #{draftId} not found.");
        EnsureDraftAccess(draft, userId, role);

        var now = DateTime.UtcNow;
        var sessions = await _db.ExtensionSessions
            .AsNoTracking()
            .Where(s => s.DraftId == draftId && !s.IsRevoked && s.ExpiresAtUtc > now)
            .OrderByDescending(s => s.CreatedAtUtc)
            .ToListAsync(ct);

        var portalUrl = BrowserTargetPolicy.ResolveApprovedPortalUrl(_browserOptions, draft.TargetType);
        return sessions.Select(s => new ExtensionSessionDto(
            s.Id,
            s.DraftId,
            draft.ReferenceCode,
            draft.TargetType,
            portalUrl,
            draft.AppliedPresetName,
            s.ExtensionId,
            s.DeviceLabel,
            DateTime.SpecifyKind(s.ExpiresAtUtc, DateTimeKind.Utc),
            s.LastUsedAtUtc.HasValue ? DateTime.SpecifyKind(s.LastUsedAtUtc.Value, DateTimeKind.Utc) : null
        )).ToList();
    }

    public async Task<ExtensionSessionDto?> ValidateSessionTokenAsync(
        string? rawToken,
        string? extensionId,
        CancellationToken ct = default)
    {
        var session = await ResolveActiveSessionEntityAsync(rawToken, extensionId, updateLastUsed: true, ct);
        if (session == null) return null;

        return new ExtensionSessionDto(
            session.Id,
            session.DraftId,
            session.Draft.ReferenceCode,
            session.Draft.TargetType,
            BrowserTargetPolicy.ResolveApprovedPortalUrl(_browserOptions, session.Draft.TargetType),
            session.Draft.AppliedPresetName,
            session.ExtensionId,
            session.DeviceLabel,
            DateTime.SpecifyKind(session.ExpiresAtUtc, DateTimeKind.Utc),
            session.LastUsedAtUtc.HasValue ? DateTime.SpecifyKind(session.LastUsedAtUtc.Value, DateTimeKind.Utc) : null
        );
    }

    public async Task<bool> RevokeByTokenAsync(string? rawToken, string? extensionId, CancellationToken ct = default)
    {
        var session = await ResolveActiveSessionEntityAsync(rawToken, extensionId, updateLastUsed: false, ct);
        if (session == null) return false;

        var now = DateTime.UtcNow;
        session.IsRevoked = true;
        session.RevokedAtUtc = now;

        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = session.DraftId,
            ActorUserId = session.OperatorUserId,
            Stage = session.Draft.Stage,
            Message = "Browser extension session disconnected.",
            CreatedAtUtc = now
        });

        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<int> RevokeByOperatorAsync(
        long userId,
        string role,
        long? sessionId,
        long? draftId,
        CancellationToken ct = default)
    {
        var query = _db.ExtensionSessions
            .Include(s => s.Draft)
            .Where(s => !s.IsRevoked);

        if (sessionId.HasValue)
            query = query.Where(s => s.Id == sessionId.Value);
        if (draftId.HasValue)
            query = query.Where(s => s.DraftId == draftId.Value);

        if (!sessionId.HasValue && !draftId.HasValue)
            query = query.Where(s => s.OperatorUserId == userId);

        var list = await query.ToListAsync(ct);
        if (list.Count == 0) return 0;

        foreach (var s in list)
        {
            EnsureDraftAccess(s.Draft, userId, role);
        }

        var now = DateTime.UtcNow;
        foreach (var s in list)
        {
            s.IsRevoked = true;
            s.RevokedAtUtc = now;
        }

        foreach (var dId in list.Select(s => s.DraftId).Distinct())
        {
            var stage = list.First(s => s.DraftId == dId).Draft.Stage;
            _db.StepLogs.Add(new ApplicatorStepLog
            {
                DraftId = dId,
                ActorUserId = userId,
                Stage = stage,
                Message = "Operator revoked browser extension session.",
                CreatedAtUtc = now
            });
        }

        await _db.SaveChangesAsync(ct);
        return list.Count;
    }

    public async Task<ExtensionDraftDto?> GetExtensionDraftAsync(
        string? rawToken,
        string? extensionId,
        CancellationToken ct = default)
    {
        var session = await ResolveActiveSessionEntityAsync(rawToken, extensionId, updateLastUsed: true, ct);
        if (session == null) return null;

        var draft = await _db.Drafts
            .AsNoTracking()
            .Include(d => d.Applicants)
            .FirstOrDefaultAsync(d => d.Id == session.DraftId, ct);

        if (draft == null) return null;

        var ordered = draft.Applicants.OrderBy(a => a.SortOrder).ThenBy(a => a.Id).ToList();
        var verified = ordered.Where(a => a.IsHumanVerified).ToList();

        var summaries = verified.Select(a => new ExtensionApplicantSummaryDto(
            a.Id,
            a.SortOrder,
            BuildDisplayName(a),
            MaskPassport(a.PassportNumber),
            a.NationalityCode,
            a.Nationality,
            a.IsHumanVerified,
            a.MrzVerified
        )).ToList();

        return new ExtensionDraftDto(
            draft.Id,
            draft.ReferenceCode,
            draft.TargetType,
            BrowserTargetPolicy.ResolveApprovedPortalUrl(_browserOptions, draft.TargetType),
            draft.Stage,
            draft.AppliedPresetName,
            draft.ApplicationCountryCode,
            draft.VisaType ?? draft.VisaCategory,
            draft.EntryCount,
            draft.VisaValidity,
            draft.ApplicationFor,
            draft.VfsCenter,
            draft.SaudiMission,
            draft.PortOfEntry,
            draft.PurposeOfVisit,
            draft.TransportMode,
            draft.InvitationNumber,
            draft.SponsorIdentificationNumber,
            draft.CustomerEmail,
            draft.CustomerPhone,
            ordered.Count,
            verified.Count,
            ordered.Any(a => !a.IsHumanVerified),
            summaries
        );
    }

    public async Task<IReadOnlyList<ExtensionApplicantSummaryDto>> ListVerifiedApplicantsAsync(
        string? rawToken,
        string? extensionId,
        CancellationToken ct = default)
    {
        var draftDto = await GetExtensionDraftAsync(rawToken, extensionId, ct);
        return draftDto?.VerifiedApplicants ?? Array.Empty<ExtensionApplicantSummaryDto>();
    }

    public async Task<ExtensionApplicantPayloadDto> GetVerifiedApplicantAsync(
        string? rawToken,
        string? extensionId,
        long applicantId,
        string? section,
        CancellationToken ct = default)
    {
        var session = await ResolveActiveSessionEntityAsync(rawToken, extensionId, updateLastUsed: true, ct)
            ?? throw new UnauthorizedAccessException("Extension session is invalid, expired, or revoked.");

        var app = await _db.Applicants
            .AsNoTracking()
            .Include(a => a.Draft)
            .FirstOrDefaultAsync(a => a.Id == applicantId, ct)
            ?? throw new KeyNotFoundException("Applicant not found.");

        if (app.DraftId != session.DraftId)
            throw new UnauthorizedAccessException("Applicant does not belong to the paired draft.");

        if (!app.IsHumanVerified)
            throw new InvalidOperationException("Applicant details must be human-verified in Texas Applicator Portal before extension use.");

        var normalizedSection = NormalizeSection(section);
        var includeAll = normalizedSection == "all";
        var includePersonal = includeAll || normalizedSection == "personal" || normalizedSection == "applicant";
        var includePassport = includeAll || normalizedSection == "passport" || normalizedSection == "applicant";
        var includeOccupation = includeAll || normalizedSection == "occupation" || normalizedSection == "applicant";
        var includeContact = includeAll || normalizedSection == "contact" || normalizedSection == "applicant";
        var includeArrival = includeAll || normalizedSection == "arrival" || normalizedSection == "applicant";
        var includeAddress = includeAll || normalizedSection == "address" || normalizedSection == "applicant";

        var draft = app.Draft;
        var resolvedEmail = !string.IsNullOrWhiteSpace(app.Email) ? app.Email : draft.CustomerEmail;
        var resolvedPort = !string.IsNullOrWhiteSpace(app.PortOfEntry) ? app.PortOfEntry : draft.PortOfEntry;
        var resolvedPurpose = !string.IsNullOrWhiteSpace(app.PurposeOfVisit) ? app.PurposeOfVisit : draft.PurposeOfVisit;
        var resolvedTransport = !string.IsNullOrWhiteSpace(app.TransportMode) ? app.TransportMode : draft.TransportMode;

        return new ExtensionApplicantPayloadDto(
            Id: app.Id,
            SortOrder: app.SortOrder,
            IsHumanVerified: app.IsHumanVerified,
            MrzVerified: app.MrzVerified,
            MaskedPassportNumber: MaskPassport(app.PassportNumber),
            RequestedSection: normalizedSection,
            FirstName: includePersonal ? app.FirstName : null,
            SecondName: includePersonal ? app.SecondName : null,
            OtherName: includePersonal ? app.OtherName : null,
            LastName: includePersonal ? app.LastName : null,
            Gender: includePersonal ? app.Gender : null,
            MaritalStatus: includePersonal ? app.MaritalStatus : null,
            Religion: includePersonal ? app.Religion : null,
            NationalityCode: includePersonal || normalizedSection == "booking" ? app.NationalityCode : null,
            Nationality: includePersonal || normalizedSection == "booking" ? app.Nationality : null,
            DateOfBirth: includePersonal ? app.DateOfBirth?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            PlaceOfBirth: includePersonal ? app.PlaceOfBirth : null,
            PassportNumber: includePassport ? app.PassportNumber : null,
            IssueDate: includePassport ? app.IssueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            ExpiryDate: includePassport ? app.ExpiryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
            PlaceOfIssue: includePassport ? app.PlaceOfIssue : null,
            PassportType: includePassport ? app.PassportType : null,
            HasArabicPassport: includePassport ? app.HasArabicPassport : null,
            Occupation: includeOccupation ? app.Occupation : null,
            Qualification: includeOccupation ? app.Qualification : null,
            SourceOfDegree: includeOccupation ? app.SourceOfDegree : null,
            PhoneCountryCode: includeContact ? app.PhoneCountryCode : null,
            PhoneNumber: includeContact ? (app.PhoneNumber ?? draft.CustomerPhone) : null,
            Email: includeContact ? resolvedEmail : null,
            PortOfEntry: includeArrival ? resolvedPort : null,
            PurposeOfVisit: includeArrival ? resolvedPurpose : null,
            TransportMode: includeArrival ? resolvedTransport : null,
            City: includeAddress ? app.City : null,
            District: includeAddress ? app.District : null,
            AddressLine1: includeAddress ? app.AddressLine1 : null,
            AddressLine2: includeAddress ? app.AddressLine2 : null,
            PostalCode: includeAddress ? app.PostalCode : null
        );
    }

    public async Task RecordActivityAsync(
        string? rawToken,
        string? extensionId,
        ExtensionActivityRequest request,
        CancellationToken ct = default)
    {
        var session = await ResolveActiveSessionEntityAsync(rawToken, extensionId, updateLastUsed: true, ct)
            ?? throw new UnauthorizedAccessException("Extension session is invalid, expired, or revoked.");

        var eventType = CleanOptional(request.EventType, 64) ?? "ExtensionEvent";
        var stepName = CleanOptional(request.StepName, 40) ?? "unknown";
        var filled = Math.Max(0, request.FilledCount ?? 0);
        var skipped = Math.Max(0, request.SkippedCount ?? 0);
        var conflicts = Math.Max(0, request.ConflictCount ?? 0);

        // Audit metadata only — never log personal field values
        var msg = $"Extension activity '{eventType}' on step '{stepName}' (filled: {filled}, skipped: {skipped}, conflicts: {conflicts}).";
        _db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = session.DraftId,
            ActorUserId = session.OperatorUserId,
            Stage = session.Draft.Stage,
            Message = msg,
            CreatedAtUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }

    private async Task<ApplicatorExtensionSession?> ResolveActiveSessionEntityAsync(
        string? rawToken,
        string? extensionId,
        bool updateLastUsed,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
            return null;

        ValidateExtensionIdAllowlist(extensionId);

        var hash = ComputeSha256Hex(rawToken.Trim());
        var session = await _db.ExtensionSessions
            .Include(s => s.Draft)
            .FirstOrDefaultAsync(s => s.SessionTokenHash == hash, ct);

        if (session == null || session.IsRevoked || session.ExpiresAtUtc <= DateTime.UtcNow)
            return null;

        if (!string.IsNullOrWhiteSpace(session.ExtensionId) &&
            !string.Equals(session.ExtensionId, CleanOptional(extensionId, 128), StringComparison.Ordinal))
        {
            return null;
        }

        if (updateLastUsed)
        {
            session.LastUsedAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }

        return session;
    }

    private void ValidateExtensionIdAllowlist(string? extensionId)
    {
        if (_extOptions.AllowedExtensionIds == null || _extOptions.AllowedExtensionIds.Length == 0)
            return;

        if (string.IsNullOrWhiteSpace(extensionId) ||
            !_extOptions.AllowedExtensionIds.Contains(extensionId.Trim(), StringComparer.Ordinal))
        {
            throw new UnauthorizedAccessException("Extension ID is not in the approved allowlist.");
        }
    }

    private void EnforceRateLimit(string key)
    {
        var limit = Math.Clamp(_extOptions.MaxRequestsPerMinute, 3, 120);
        var now = DateTime.UtcNow;
        var cutoff = now.AddMinutes(-1);
        var queue = _rateWindows.GetOrAdd(key, _ => new Queue<DateTime>());

        lock (queue)
        {
            while (queue.Count > 0 && queue.Peek() < cutoff)
                queue.Dequeue();

            if (queue.Count >= limit)
                throw new InvalidOperationException("Rate limit exceeded for extension pairing. Please wait a moment.");

            queue.Enqueue(now);
        }
    }

    private static void EnsureDraftAccess(ApplicatorDraft draft, long userId, string role)
    {
        if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) && draft.OperatorUserId != userId)
            throw new UnauthorizedAccessException("You do not have access to this applicator draft.");
    }

    private static ExtensionPairingStatusDto MapPairingStatus(ApplicatorExtensionPairing p) => new(
        p.Id,
        p.DraftId,
        p.Status,
        DateTime.SpecifyKind(p.ExpiresAtUtc, DateTimeKind.Utc),
        p.ApprovedAtUtc.HasValue ? DateTime.SpecifyKind(p.ApprovedAtUtc.Value, DateTimeKind.Utc) : null,
        p.ExchangedAtUtc.HasValue ? DateTime.SpecifyKind(p.ExchangedAtUtc.Value, DateTimeKind.Utc) : null
    );

    private static string GeneratePairingCode()
    {
        var chars = new char[9];
        for (var i = 0; i < 9; i++)
        {
            if (i == 4)
            {
                chars[i] = '-';
                continue;
            }
            chars[i] = PairingAlphabet[RandomNumberGenerator.GetInt32(PairingAlphabet.Length)];
        }
        return new string(chars);
    }

    private static string GenerateExtensionSessionToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return "txext_" + Convert.ToBase64String(bytes)
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private static string NormalizePairingCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw.Trim().ToUpperInvariant())
        {
            if (char.IsLetterOrDigit(ch))
                sb.Append(ch);
        }
        return sb.ToString();
    }

    private static string ComputeSha256Hex(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash);
    }

    private static string BuildDisplayName(ApplicatorApplicant a)
    {
        var full = string.Join(" ", new[] { a.FirstName, a.LastName }.Where(x => !string.IsNullOrWhiteSpace(x)));
        return string.IsNullOrWhiteSpace(full) ? $"Applicant #{a.SortOrder}" : full;
    }

    private static string MaskPassport(string? passportNumber)
    {
        if (string.IsNullOrWhiteSpace(passportNumber)) return "—";
        var s = passportNumber.Trim();
        if (s.Length <= 3) return new string('*', s.Length);
        return $"{s[0]}{new string('*', s.Length - 3)}{s[^2..]}";
    }

    private static string NormalizeSection(string? section) =>
        (section ?? "all").Trim().ToLowerInvariant() switch
        {
            "booking" or "step1" => "booking",
            "sponsor" or "step3" => "sponsor",
            "personal" => "personal",
            "passport" => "passport",
            "occupation" => "occupation",
            "contact" => "contact",
            "arrival" => "arrival",
            "address" => "address",
            "applicant" or "step4" => "applicant",
            _ => "all"
        };

    private static string? CleanOptional(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length > maxLen ? trimmed[..maxLen] : trimmed;
    }
}
