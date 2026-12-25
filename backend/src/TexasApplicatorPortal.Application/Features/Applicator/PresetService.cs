using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Application.Features.Applicator;

public sealed class PresetService : IPresetService
{
    private readonly IApplicatorDbContext _db;

    public PresetService(IApplicatorDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<ApplicatorPresetDto>> ListPresetsAsync(
        string? targetType = null,
        bool includeInactive = false,
        CancellationToken ct = default)
    {
        var query = _db.Presets.AsNoTracking().AsQueryable();

        if (!includeInactive)
            query = query.Where(p => p.IsActive);

        if (!string.IsNullOrWhiteSpace(targetType))
        {
            var canonical = NormalizeTarget(targetType);
            query = query.Where(p => p.TargetType == canonical);
        }

        var items = await query
            .OrderByDescending(p => p.IsDefault)
            .ThenByDescending(p => p.IsActive)
            .ThenBy(p => p.Name)
            .ToListAsync(ct);

        return items.Select(MapDto).ToList();
    }

    public async Task<ApplicatorPresetDto?> GetPresetAsync(long id, CancellationToken ct = default)
    {
        var preset = await _db.Presets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return preset == null ? null : MapDto(preset);
    }

    public async Task<ApplicatorPresetDto> CreatePresetAsync(
        long userId,
        string userName,
        UpsertPresetRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("Preset name is required.");

        var canonicalTarget = NormalizeTarget(request.TargetType);
        var now = DateTime.UtcNow;

        if (request.IsDefault)
            await ClearDefaultsForTargetAsync(canonicalTarget, null, ct);

        var preset = new ApplicatorPreset
        {
            Name = TrimOrNull(request.Name, 120)!,
            TargetType = canonicalTarget,
            ApplicationCountryCode = TrimOrNull(request.ApplicationCountryCode, 80),
            VisaType = TrimOrNull(request.VisaType, 120),
            EntryCount = TrimOrNull(request.EntryCount, 40),
            VisaValidity = TrimOrNull(request.VisaValidity, 60),
            ApplicationFor = TrimOrNull(request.ApplicationFor, 60),
            VfsCenter = TrimOrNull(request.VfsCenter, 120),
            SaudiMission = TrimOrNull(request.SaudiMission, 160),
            PortOfEntry = TrimOrNull(request.PortOfEntry, 120),
            PurposeOfVisit = TrimOrNull(request.PurposeOfVisit, 200),
            TransportMode = TrimOrNull(request.TransportMode, 60),
            IsDefault = request.IsDefault,
            IsActive = true,
            CreatedByUserId = userId,
            CreatedBy = TrimOrNull(userName, 120),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.Presets.Add(preset);
        await _db.SaveChangesAsync(ct);
        return MapDto(preset);
    }

    public async Task<ApplicatorPresetDto?> UpdatePresetAsync(long id, UpsertPresetRequest request, CancellationToken ct = default)
    {
        var preset = await _db.Presets.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (preset == null) return null;

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new ArgumentException("Preset name is required.");

        var canonicalTarget = NormalizeTarget(request.TargetType);
        if (request.IsDefault)
            await ClearDefaultsForTargetAsync(canonicalTarget, id, ct);

        preset.Name = TrimOrNull(request.Name, 120)!;
        preset.TargetType = canonicalTarget;
        preset.ApplicationCountryCode = TrimOrNull(request.ApplicationCountryCode, 80);
        preset.VisaType = TrimOrNull(request.VisaType, 120);
        preset.EntryCount = TrimOrNull(request.EntryCount, 40);
        preset.VisaValidity = TrimOrNull(request.VisaValidity, 60);
        preset.ApplicationFor = TrimOrNull(request.ApplicationFor, 60);
        preset.VfsCenter = TrimOrNull(request.VfsCenter, 120);
        preset.SaudiMission = TrimOrNull(request.SaudiMission, 160);
        preset.PortOfEntry = TrimOrNull(request.PortOfEntry, 120);
        preset.PurposeOfVisit = TrimOrNull(request.PurposeOfVisit, 200);
        preset.TransportMode = TrimOrNull(request.TransportMode, 60);
        preset.IsDefault = request.IsDefault;
        preset.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return MapDto(preset);
    }

    public async Task<ApplicatorPresetDto?> DuplicatePresetAsync(
        long id,
        long userId,
        string userName,
        CancellationToken ct = default)
    {
        var source = await _db.Presets.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (source == null) return null;

        var now = DateTime.UtcNow;
        var copyName = TrimOrNull($"{source.Name} (Copy)", 120)!;

        var copy = new ApplicatorPreset
        {
            Name = copyName,
            TargetType = source.TargetType,
            ApplicationCountryCode = source.ApplicationCountryCode,
            VisaType = source.VisaType,
            EntryCount = source.EntryCount,
            VisaValidity = source.VisaValidity,
            ApplicationFor = source.ApplicationFor,
            VfsCenter = source.VfsCenter,
            SaudiMission = source.SaudiMission,
            PortOfEntry = source.PortOfEntry,
            PurposeOfVisit = source.PurposeOfVisit,
            TransportMode = source.TransportMode,
            IsDefault = false,
            IsActive = true,
            CreatedByUserId = userId,
            CreatedBy = TrimOrNull(userName, 120),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.Presets.Add(copy);
        await _db.SaveChangesAsync(ct);
        return MapDto(copy);
    }

    public async Task<bool> DeactivatePresetAsync(long id, CancellationToken ct = default)
    {
        var preset = await _db.Presets.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (preset == null) return false;

        preset.IsActive = false;
        preset.IsDefault = false;
        preset.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<ApplicatorPresetDto?> SetDefaultPresetAsync(long id, CancellationToken ct = default)
    {
        var preset = await _db.Presets.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (preset == null) return null;

        if (!preset.IsActive)
            throw new InvalidOperationException("Cannot set an inactive preset as default.");

        await ClearDefaultsForTargetAsync(preset.TargetType, id, ct);
        preset.IsDefault = true;
        preset.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return MapDto(preset);
    }

    private async Task ClearDefaultsForTargetAsync(string targetType, long? exceptId, CancellationToken ct)
    {
        var existingDefaults = await _db.Presets
            .Where(p => p.TargetType == targetType && p.IsDefault && (!exceptId.HasValue || p.Id != exceptId.Value))
            .ToListAsync(ct);

        foreach (var item in existingDefaults)
        {
            item.IsDefault = false;
            item.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    private static ApplicatorPresetDto MapDto(ApplicatorPreset p) => new(
        p.Id,
        p.Name,
        p.TargetType,
        p.ApplicationCountryCode,
        p.VisaType,
        p.EntryCount,
        p.VisaValidity,
        p.ApplicationFor,
        p.VfsCenter,
        p.SaudiMission,
        p.PortOfEntry,
        p.PurposeOfVisit,
        p.TransportMode,
        p.IsDefault,
        p.IsActive,
        p.CreatedBy,
        DateTime.SpecifyKind(p.CreatedAtUtc, DateTimeKind.Utc),
        DateTime.SpecifyKind(p.UpdatedAtUtc, DateTimeKind.Utc)
    );

    private static string NormalizeTarget(string? target) =>
        (target ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "saudivfs" or "saudi_vfs" or "vfs" or "tasheer" => ApplicatorTargets.SaudiVfs,
            "bahrainvisacheck" or "bahrain_visa_check" or "bahraincheck" or "bahrain_check" => ApplicatorTargets.BahrainVisaCheck,
            "bahrainvisa" or "bahrain_visa" or "bahrain" => ApplicatorTargets.BahrainVisa,
            _ => throw new ArgumentException("Valid TargetType (SaudiVfs, BahrainVisa, or BahrainVisaCheck) is required.")
        };

    private static string? TrimOrNull(string? val, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(val)) return null;
        var t = val.Trim();
        return t.Length > maxLen ? t[..maxLen] : t;
    }
}
