using System;
using System.Collections.Generic;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Application.Features.Applicator;

/// <summary>
/// Authoritative backend validation and mode resolution for external portal targets.
/// Prevents open redirects, unapproved protocols, and arbitrary URL injection.
/// </summary>
public static class BrowserTargetPolicy
{
    private static readonly IReadOnlyDictionary<string, HashSet<string>> ApprovedHostsByTarget =
        new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
        {
            [ApplicatorTargets.SaudiVfs] = new(StringComparer.OrdinalIgnoreCase)
            {
                "connect.tasheer.com",
                "visa.vfsglobal.com"
            },
            [ApplicatorTargets.BahrainVisa] = new(StringComparer.OrdinalIgnoreCase)
            {
                "www.evisa.gov.bh",
                "evisa.gov.bh"
            },
            [ApplicatorTargets.BahrainVisaCheck] = new(StringComparer.OrdinalIgnoreCase)
            {
                "www.evisa.gov.bh",
                "evisa.gov.bh"
            },
            [ApplicatorTargets.BahrainVisaPayPrint] = new(StringComparer.OrdinalIgnoreCase)
            {
                "www.evisa.gov.bh",
                "evisa.gov.bh"
            }
        };

    public static string NormalizeBrowserMode(string? mode, string fallbackMode)
    {
        var raw = (mode ?? string.Empty).Trim();
        if (string.Equals(raw, ApplicatorBrowserModes.LocalBrowser, StringComparison.OrdinalIgnoreCase))
            return ApplicatorBrowserModes.LocalBrowser;
        if (string.Equals(raw, ApplicatorBrowserModes.EmbeddedBrowser, StringComparison.OrdinalIgnoreCase))
            return ApplicatorBrowserModes.EmbeddedBrowser;
        return fallbackMode;
    }

    public static string ResolveDefaultBrowserMode(BrowserSessionOptions options, string targetType)
    {
        return targetType switch
        {
            ApplicatorTargets.SaudiVfs => NormalizeBrowserMode(
                options.SaudiVfsDefaultBrowserMode,
                ApplicatorBrowserModes.LocalBrowser),
            ApplicatorTargets.BahrainVisaCheck => NormalizeBrowserMode(
                options.BahrainVisaCheckDefaultBrowserMode,
                ApplicatorBrowserModes.EmbeddedBrowser),
            ApplicatorTargets.BahrainVisaPayPrint => NormalizeBrowserMode(
                options.BahrainVisaPayPrintDefaultBrowserMode,
                ApplicatorBrowserModes.EmbeddedBrowser),
            ApplicatorTargets.BahrainVisa => NormalizeBrowserMode(
                options.BahrainVisaDefaultBrowserMode,
                ApplicatorBrowserModes.EmbeddedBrowser),
            _ => ApplicatorBrowserModes.LocalBrowser
        };
    }

    public static string ResolveApprovedPortalUrl(BrowserSessionOptions options, string targetType)
    {
        var configured = targetType switch
        {
            ApplicatorTargets.SaudiVfs => options.SaudiVfsEntryUrl,
            ApplicatorTargets.BahrainVisaCheck => options.BahrainVisaCheckEntryUrl,
            ApplicatorTargets.BahrainVisaPayPrint => options.BahrainVisaPayPrintEntryUrl,
            ApplicatorTargets.BahrainVisa => options.BahrainVisaEntryUrl,
            _ => throw new ArgumentException($"Unsupported target type '{targetType}'.", nameof(targetType))
        };

        return ValidateApprovedPortalUrl(configured, targetType);
    }

    public static string ValidateApprovedPortalUrl(string? url, string targetType)
    {
        if (string.IsNullOrWhiteSpace(url) ||
            !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException($"Configured portal URL for '{targetType}' is invalid.");
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Portal URL for '{targetType}' must use HTTPS.");
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            throw new InvalidOperationException($"Portal URL for '{targetType}' must not contain credentials.");
        }

        if (!ApprovedHostsByTarget.TryGetValue(targetType, out var allowedHosts) ||
            !allowedHosts.Contains(uri.Host))
        {
            throw new InvalidOperationException($"Configured host '{uri.Host}' is not approved for '{targetType}'.");
        }

        return uri.AbsoluteUri;
    }

    public static IReadOnlyList<ApplicatorTargetConfigDto> GetAllTargetConfigs(BrowserSessionOptions options)
    {
        return
        [
            new ApplicatorTargetConfigDto(
                ApplicatorTargets.SaudiVfs,
                ResolveApprovedPortalUrl(options, ApplicatorTargets.SaudiVfs),
                ResolveDefaultBrowserMode(options, ApplicatorTargets.SaudiVfs)
            ),
            new ApplicatorTargetConfigDto(
                ApplicatorTargets.BahrainVisa,
                ResolveApprovedPortalUrl(options, ApplicatorTargets.BahrainVisa),
                ResolveDefaultBrowserMode(options, ApplicatorTargets.BahrainVisa)
            ),
            new ApplicatorTargetConfigDto(
                ApplicatorTargets.BahrainVisaCheck,
                ResolveApprovedPortalUrl(options, ApplicatorTargets.BahrainVisaCheck),
                ResolveDefaultBrowserMode(options, ApplicatorTargets.BahrainVisaCheck)
            ),
            new ApplicatorTargetConfigDto(
                ApplicatorTargets.BahrainVisaPayPrint,
                ResolveApprovedPortalUrl(options, ApplicatorTargets.BahrainVisaPayPrint),
                ResolveDefaultBrowserMode(options, ApplicatorTargets.BahrainVisaPayPrint)
            )
        ];
    }
}
