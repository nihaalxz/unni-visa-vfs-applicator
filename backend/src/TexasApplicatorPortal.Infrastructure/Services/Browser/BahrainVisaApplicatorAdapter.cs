using System;
using System.Collections.Generic;
using System.Globalization;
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
/// Guided form-assist helpers for Bahrain eVisa (evisa.gov.bh).
/// Never bypasses CAPTCHAs or anti-bot checks, and never clicks final submission or payment buttons.
/// </summary>
public static class GuidedFormDomHelpers
{
    public static async Task<bool> DetectBarrierAsync(IPage page)
    {
        try
        {
            return await page.EvaluateAsync<bool>(@"() => {
                const text = (document.body?.innerText || '').toLowerCase();
                const title = (document.title || '').toLowerCase();
                const iframes = Array.from(document.querySelectorAll('iframe'))
                    .map(f => (f.src || f.title || '').toLowerCase())
                    .join(' ');
                const signals = [
                    'captcha', 'recaptcha', 'hcaptcha', 'turnstile',
                    'verify you are human', 'are you a robot',
                    'just a moment', 'checking your browser',
                    'one-time password', 'enter otp', 'verification code'
                ];
                if (signals.some(s => text.includes(s) || title.includes(s) || iframes.includes(s))) return true;
                // Visual image CAPTCHAs on eVisa eligibility page (captcha image + empty code box)
                const captchaImgs = Array.from(document.querySelectorAll('img')).some(img => {
                    const src = (img.src || '').toLowerCase();
                    const alt = (img.alt || '').toLowerCase();
                    return src.includes('captcha') || alt.includes('captcha');
                });
                return captchaImgs;
            }");
        }
        catch
        {
            return false;
        }
    }

    public static async Task<bool> DetectPaymentAsync(IPage page)
    {
        try
        {
            return await page.EvaluateAsync<bool>(@"() => {
                const url = (window.location.href || '').toLowerCase();
                const text = (document.body?.innerText || '').toLowerCase();
                if (url.includes('payment') || url.includes('checkout') || url.includes('benefit')) return true;
                const paySignals = [
                    'card number', 'cardholder name', 'credit card', 'debit card',
                    'cvv', 'cvc', 'security code',
                    'pay now', 'benefitpay', 'proceed to payment', 'total fee payable'
                ];
                return paySignals.some(s => text.includes(s));
            }");
        }
        catch
        {
            return false;
        }
    }

    public static async Task<bool> DetectFinalReviewButtonAsync(IPage page)
    {
        try
        {
            return await page.EvaluateAsync<bool>(@"() => {
                const btns = Array.from(document.querySelectorAll('button, input[type=""submit""], a.btn'));
                return btns.some(el => {
                    const label = ((el.innerText || el.value || '') + '').trim().toLowerCase();
                    return label.includes('submit application') || label.includes('confirm & pay') || label.includes('final submit');
                });
            }");
        }
        catch
        {
            return false;
        }
    }

    public static async Task<int> FillMatchingInputsAsync(
        IPage page,
        IReadOnlyList<(string[] Keywords, string? Value)> fieldMappings)
    {
        var filledCount = 0;

        foreach (var (keywords, rawValue) in fieldMappings)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                continue;

            var value = rawValue.Trim();
            foreach (var keyword in keywords)
            {
                var selector = $"input:not([type='hidden']):not([type='submit']):not([type='button']):not([type='checkbox']):not([type='radio']):not([disabled]):not([readonly])" +
                               $"[name*='{keyword}' i], " +
                               $"input:not([type='hidden']):not([type='submit']):not([type='button']):not([disabled])[id*='{keyword}' i], " +
                               $"input:not([type='hidden']):not([disabled])[placeholder*='{keyword}' i]";

                try
                {
                    var locator = page.Locator(selector).First;
                    if (await locator.CountAsync() > 0 && await locator.IsVisibleAsync())
                    {
                        var existing = await locator.InputValueAsync();
                        if (string.IsNullOrWhiteSpace(existing))
                        {
                            await locator.FillAsync(value, new LocatorFillOptions { Timeout = 1500 });
                            filledCount++;
                            break;
                        }
                    }
                }
                catch
                {
                    // Skip stubborn or dynamic elements rather than stalling the operator.
                }
            }
        }

        return filledCount;
    }

    public static async Task<int> FillByVisibleLabelsAsync(
        IPage page,
        IReadOnlyList<(string[] Labels, string? Value)> textMappings,
        IReadOnlyList<(string[] Labels, string[] CandidateValues)> selectMappings,
        IReadOnlyList<(string[] Labels, DateOnly? Date)> splitDateMappings)
    {
        var filledCount = 0;

        // 1. Text inputs matched by visible row/label text
        foreach (var (labels, rawValue) in textMappings)
        {
            if (string.IsNullOrWhiteSpace(rawValue))
                continue;

            var ok = await page.EvaluateAsync<bool>(@"([labels, val]) => {
                const isVisible = el => !!(el && (el.offsetWidth || el.offsetHeight || el.getClientRects().length));
                const rows = Array.from(document.querySelectorAll('tr, .form-group, .row, .field-row, div'))
                    .sort((a, b) => (a.innerText || '').length - (b.innerText || '').length);
                for (const label of labels) {
                    const needle = label.toLowerCase();
                    for (const row of rows) {
                        const rowText = (row.innerText || '').trim().toLowerCase();
                        if (!rowText || rowText.length > 160 || !rowText.includes(needle)) continue;
                        const inputs = Array.from(row.querySelectorAll(""input:not([type='hidden']):not([type='submit']):not([type='button']):not([type='checkbox']):not([type='radio']):not([disabled]):not([readonly])""))
                            .filter(isVisible);
                        if (inputs.length === 1) {
                            const inp = inputs[0];
                            if (!inp.value || !inp.value.trim()) {
                                inp.focus();
                                inp.value = val;
                                inp.dispatchEvent(new Event('input', { bubbles: true }));
                                inp.dispatchEvent(new Event('change', { bubbles: true }));
                                inp.blur();
                                return true;
                            }
                        }
                    }
                }
                return false;
            }", new object[] { labels, rawValue.Trim() });

            if (ok) filledCount++;
        }

        // 2. Single dropdowns matched by visible row/label text (e.g. Sex, Nationality)
        foreach (var (labels, candidates) in selectMappings)
        {
            var cleanCandidates = candidates.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).ToArray();
            if (cleanCandidates.Length == 0)
                continue;

            var ok = await page.EvaluateAsync<bool>(@"([labels, candidates]) => {
                const isVisible = el => !!(el && (el.offsetWidth || el.offsetHeight || el.getClientRects().length));
                const rows = Array.from(document.querySelectorAll('tr, .form-group, .row, div'))
                    .sort((a, b) => (a.innerText || '').length - (b.innerText || '').length);
                for (const label of labels) {
                    const needle = label.toLowerCase();
                    for (const row of rows) {
                        const rowText = (row.innerText || '').trim().toLowerCase();
                        if (!rowText || rowText.length > 160 || !rowText.includes(needle)) continue;
                        const selects = Array.from(row.querySelectorAll('select:not([disabled])')).filter(isVisible);
                        if (selects.length === 1) {
                            const sel = selects[0];
                            const curText = (sel.options[sel.selectedIndex]?.text || '').trim().toLowerCase();
                            if (sel.value && curText && !curText.startsWith('select')) continue;
                            for (const cand of candidates) {
                                const cLower = cand.toLowerCase();
                                const match = Array.from(sel.options).find(o => {
                                    const t = (o.text || '').trim().toLowerCase();
                                    const v = (o.value || '').trim().toLowerCase();
                                    return t === cLower || v === cLower || t.startsWith(cLower);
                                });
                                if (match) {
                                    sel.value = match.value;
                                    sel.dispatchEvent(new Event('change', { bubbles: true }));
                                    return true;
                                }
                            }
                        }
                    }
                }
                return false;
            }", new object[] { labels, cleanCandidates });

            if (ok) filledCount++;
        }

        // 3. Split Day / Month / Year dropdown rows (Bahrain eVisa Date of Birth & Passport Expiry Date)
        foreach (var (labels, dateOpt) in splitDateMappings)
        {
            if (dateOpt is null)
                continue;

            var d = dateOpt.Value;
            var dayOpts = new[] { d.Day.ToString(CultureInfo.InvariantCulture), d.Day.ToString("00", CultureInfo.InvariantCulture) };
            var monthFull = d.ToString("MMMM", CultureInfo.InvariantCulture);
            var monthShort = d.ToString("MMM", CultureInfo.InvariantCulture);
            var monthOpts = new[]
            {
                monthFull,
                monthShort,
                d.Month.ToString(CultureInfo.InvariantCulture),
                d.Month.ToString("00", CultureInfo.InvariantCulture)
            };
            var yearOpts = new[] { d.Year.ToString(CultureInfo.InvariantCulture) };

            var count = await page.EvaluateAsync<int>(@"([labels, dayOpts, monthOpts, yearOpts]) => {
                const isVisible = el => !!(el && (el.offsetWidth || el.offsetHeight || el.getClientRects().length));
                const pick = (sel, opts) => {
                    if (!sel) return false;
                    const curText = (sel.options[sel.selectedIndex]?.text || '').trim().toLowerCase();
                    if (sel.value && curText && !['day', 'month', 'year', 'select', 'select..'].includes(curText)) return false;
                    for (const c of opts) {
                        const cl = c.toLowerCase();
                        const m = Array.from(sel.options).find(o => {
                            const t = (o.text || '').trim().toLowerCase();
                            const v = (o.value || '').trim().toLowerCase();
                            return t === cl || v === cl;
                        });
                        if (m) {
                            sel.value = m.value;
                            sel.dispatchEvent(new Event('change', { bubbles: true }));
                            return true;
                        }
                    }
                    return false;
                };

                const rows = Array.from(document.querySelectorAll('tr, .form-group, .row, div'))
                    .sort((a, b) => (a.innerText || '').length - (b.innerText || '').length);
                for (const label of labels) {
                    const needle = label.toLowerCase();
                    for (const row of rows) {
                        const rowText = (row.innerText || '').trim().toLowerCase();
                        if (!rowText || rowText.length > 200 || !rowText.includes(needle)) continue;
                        const selects = Array.from(row.querySelectorAll('select:not([disabled])')).filter(isVisible);
                        if (selects.length === 3) {
                            let changed = 0;
                            if (pick(selects[0], dayOpts)) changed++;
                            if (pick(selects[1], monthOpts)) changed++;
                            if (pick(selects[2], yearOpts)) changed++;
                            if (changed > 0) return changed;
                        }
                    }
                }
                return 0;
            }", new object[] { labels, dayOpts, monthOpts, yearOpts });

            filledCount += count;
        }

        return filledCount;
    }
}

public sealed class BahrainVisaApplicatorAdapter : IGuidedTargetAdapter
{
    private readonly BrowserSessionOptions _options;

    public BahrainVisaApplicatorAdapter(IOptions<BrowserSessionOptions> options)
    {
        _options = options.Value;
    }

    public string TargetType => ApplicatorTargets.BahrainVisa;

    public string GetEntryUrl() => _options.BahrainVisaEntryUrl;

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
                "Security check / CAPTCHA / OTP detected. Please complete it directly in the live browser window below.",
                "Paused automatically on Bahrain eVisa security barrier for human completion."
            );
        }

        if (await DetectPaymentScreenAsync(page, ct))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForPayment,
                page.Url,
                "Payment page detected. Review the fee total and complete card/BENEFIT payment manually.",
                "Paused automatically on Bahrain eVisa payment screen for manual payment."
            );
        }

        var primary = draft.Applicants.OrderBy(a => a.SortOrder).FirstOrDefault();
        if (primary == null)
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForHumanAction,
                page.Url,
                "Add at least one applicant before running Guided Fill.",
                "No applicants found on draft for Guided Fill."
            );
        }

        var attrFilled = await GuidedFormDomHelpers.FillMatchingInputsAsync(page, new List<(string[] Keywords, string? Value)>
        {
            (["passportno", "passport_no", "passportnumber", "passport"], primary.PassportNumber),
            (["familyname", "surname", "lastname", "last_name"], primary.LastName),
            (["givenname", "firstname", "first_name"], primary.FirstName),
            (["issuedate", "issue_date", "dateofissue", "date_of_issue"], primary.IssueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            (["email"], draft.CustomerEmail),
            (["phone", "mobile", "telephone", "contact"], draft.CustomerPhone),
            (["address", "hotel", "host"], draft.HotelOrHostAddress)
        });

        var genderCandidates = string.Equals(primary.Gender, "Male", StringComparison.OrdinalIgnoreCase)
            ? new[] { "Male", "M" }
            : string.Equals(primary.Gender, "Female", StringComparison.OrdinalIgnoreCase)
                ? new[] { "Female", "F" }
                : Array.Empty<string>();

        var countryName = primary.Nationality switch
        {
            "Indian" => "India",
            "Pakistani" => "Pakistan",
            "Bangladeshi" => "Bangladesh",
            "Filipino" => "Philippines",
            "British" => "United Kingdom",
            "American" => "United States",
            "Saudi" => "Saudi Arabia",
            "Emirati" => "United Arab Emirates",
            _ => primary.Nationality ?? string.Empty
        };

        var labelFilled = await GuidedFormDomHelpers.FillByVisibleLabelsAsync(
            page,
            textMappings: new List<(string[] Labels, string? Value)>
            {
                (["passport number"], primary.PassportNumber),
                (["application reference number", "reference number"], draft.ExternalReferenceNo),
                (["family name", "surname", "last name"], primary.LastName),
                (["given names", "given name", "first name"], primary.FirstName),
                (["email address", "e-mail", "email"], draft.CustomerEmail),
                (["telephone", "mobile", "phone", "contact number"], draft.CustomerPhone),
                (["address", "hotel", "host"], draft.HotelOrHostAddress)
            },
            selectMappings: new List<(string[] Labels, string[] CandidateValues)>
            {
                (["sex", "gender"], genderCandidates),
                (["nationality"], new[] { countryName, primary.Nationality ?? string.Empty, primary.NationalityCode ?? string.Empty })
            },
            splitDateMappings: new List<(string[] Labels, DateOnly? Date)>
            {
                (["date of birth"], primary.DateOfBirth),
                (["passport issue date", "date of issue", "issue date"], primary.IssueDate),
                (["passport expiry date", "expiry date"], primary.ExpiryDate)
            });

        var filledCount = attrFilled + labelFilled;

        if (await GuidedFormDomHelpers.DetectFinalReviewButtonAsync(page))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForFinalReview,
                page.Url,
                "Final submission step reached. Carefully review all fields in the live browser before clicking submit manually.",
                $"Filled {filledCount} field(s) and paused for mandatory human final review."
            );
        }

        return new AdapterStepOutcome(
            ApplicatorStages.WaitingForHumanAction,
            page.Url,
            filledCount > 0
                ? $"Filled {filledCount} field(s) automatically. Complete remaining fields (e.g. Occupation, Issuing Place) in the live window and click Continue."
                : "No empty matching inputs found on this screen. Use the live window to complete fields and click Continue.",
            $"Guided Fill completed on Bahrain eVisa step ({filledCount} field(s) populated)."
        );
    }
}
