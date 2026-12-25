using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Guided form-assist adapter for Saudi VFS / Tasheer appointments (connect.tasheer.com).
/// Strict human-in-the-loop: never bypasses Cloudflare/Turnstile/CAPTCHA or books/pays unattended.
/// </summary>
public sealed class SaudiVfsApplicatorAdapter : IGuidedTargetAdapter
{
    private readonly BrowserSessionOptions _options;

    public SaudiVfsApplicatorAdapter(IOptions<BrowserSessionOptions> options)
    {
        _options = options.Value;
    }

    public string TargetType => ApplicatorTargets.SaudiVfs;

    public string GetEntryUrl() => _options.SaudiVfsEntryUrl;

    public Task<bool> DetectCaptchaOrSecurityBarrierAsync(IPage page, CancellationToken ct = default)
        => GuidedFormDomHelpers.DetectBarrierAsync(page);

    public Task<bool> DetectPaymentScreenAsync(IPage page, CancellationToken ct = default)
        => GuidedFormDomHelpers.DetectPaymentAsync(page);

    public async Task<AdapterStepOutcome> TryFillCurrentStepAsync(IPage page, ApplicatorDraft draft, CancellationToken ct = default)
    {
        if (await DetectCaptchaOrSecurityBarrierAsync(page, ct))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForHumanAction,
                page.Url,
                "VFS security check / Turnstile / CAPTCHA / OTP detected. Complete it manually in the live browser window below.",
                "Paused automatically on Saudi VFS security check for human interaction."
            );
        }

        if (await DetectPaymentScreenAsync(page, ct))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForPayment,
                page.Url,
                "VFS fee payment page reached. Complete payment manually after checking slot & applicant details.",
                "Paused automatically on Saudi VFS payment page."
            );
        }

        var primary = draft.Applicants.OrderBy(a => a.SortOrder).FirstOrDefault();
        if (primary == null)
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForHumanAction,
                page.Url,
                "Add at least one applicant before running Guided Fill.",
                "No applicants found on draft for Saudi VFS Guided Fill."
            );
        }

        var mappings = new List<(string[] Keywords, string? Value)>
        {
            (["first", "given"], primary.FirstName),
            (["last", "surname"], primary.LastName),
            (["passport", "traveldoc"], primary.PassportNumber),
            (["dob", "birth"], primary.DateOfBirth?.ToString("dd/MM/yyyy")),
            (["issuedate", "issue_date", "dateofissue", "date_of_issue", "issue"], primary.IssueDate?.ToString("dd/MM/yyyy")),
            (["expiry", "validuntil"], primary.ExpiryDate?.ToString("dd/MM/yyyy")),
            (["email", "mail"], draft.CustomerEmail),
            (["phone", "mobile", "contact"], draft.CustomerPhone),
            (["center", "centre"], draft.VfsCenter),
            (["category", "visatype"], draft.VisaCategory)
        };

        var filledCount = await GuidedFormDomHelpers.FillMatchingInputsAsync(page, mappings);

        if (await GuidedFormDomHelpers.DetectFinalReviewButtonAsync(page))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForFinalReview,
                page.Url,
                "Appointment summary / final confirmation step reached. Review slot date, center, and applicant spelling before clicking Confirm manually.",
                $"Filled {filledCount} visible Saudi VFS field(s) and paused for human final review."
            );
        }

        return new AdapterStepOutcome(
            ApplicatorStages.WaitingForHumanAction,
            page.Url,
            filledCount > 0
                ? $"Filled {filledCount} Saudi VFS input(s). Complete center/slot/category dropdowns in the live window and proceed."
                : "No empty matching inputs found on this Saudi VFS view. Use the interactive screen to log in, pick slot/center, or proceed.",
            $"Guided Fill completed on Saudi VFS screen ({filledCount} field(s) populated)."
        );
    }
}
