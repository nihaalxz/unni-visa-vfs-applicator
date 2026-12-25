using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Guided form-assist adapter for Bahrain eVisa Pay For Application & Print
/// (https://www.evisa.gov.bh/VISA/visaInput?nav=P01&P01=r).
/// Autofills ONLY Passport Number, Nationality, Date of Birth (Day/Month/Year), and
/// Application Reference Number, then pauses for the human operator to enter the CAPTCHA,
/// click Submit, complete payment, and click Print visa.
/// </summary>
public sealed class BahrainVisaPayPrintApplicatorAdapter : IGuidedTargetAdapter
{
    private static readonly IReadOnlyDictionary<string, string> NationalityAliasesToCode =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["INDIAN"] = "IND", ["IN"] = "IND", ["INDIA"] = "IND",
            ["PAKISTANI"] = "PAK", ["PK"] = "PAK", ["PAKISTAN"] = "PAK",
            ["BANGLADESHI"] = "BGD", ["BD"] = "BGD", ["BANGLADESH"] = "BGD",
            ["FILIPINO"] = "PHL", ["PHILIPPINE"] = "PHL", ["PH"] = "PHL", ["PHILIPPINES"] = "PHL",
            ["EGYPTIAN"] = "EGY", ["EG"] = "EGY", ["EGYPT"] = "EGY",
            ["NEPALI"] = "NPL", ["NEPALESE"] = "NPL", ["NP"] = "NPL", ["NEPAL"] = "NPL",
            ["SRI LANKAN"] = "LKA", ["LK"] = "LKA", ["SRI LANKA"] = "LKA",
            ["BRITISH"] = "GBR", ["UK"] = "GBR", ["GB"] = "GBR", ["UNITED KINGDOM"] = "GBR", ["ENGLISH"] = "GBR",
            ["AMERICAN"] = "USA", ["US"] = "USA", ["UNITED STATES"] = "USA", ["UNITED STATES OF AMERICA"] = "USA",
            ["CANADIAN"] = "CAN", ["CA"] = "CAN", ["CANADA"] = "CAN",
            ["AUSTRALIAN"] = "AUS", ["AU"] = "AUS", ["AUSTRALIA"] = "AUS",
            ["GERMAN"] = "DEU", ["DE"] = "DEU", ["GERMANY"] = "DEU",
            ["FRENCH"] = "FRA", ["FR"] = "FRA", ["FRANCE"] = "FRA",
            ["ITALIAN"] = "ITA", ["IT"] = "ITA", ["ITALY"] = "ITA",
            ["SPANISH"] = "ESP", ["ES"] = "ESP", ["SPAIN"] = "ESP",
            ["JORDANIAN"] = "JOR", ["JO"] = "JOR", ["JORDAN"] = "JOR",
            ["LEBANESE"] = "LBN", ["LB"] = "LBN", ["LEBANON"] = "LBN",
            ["SYRIAN"] = "SYR", ["SY"] = "SYR", ["SYRIA"] = "SYR",
            ["YEMENI"] = "YEM", ["YE"] = "YEM", ["YEMEN"] = "YEM",
            ["SUDANESE"] = "SDN", ["SD"] = "SDN", ["SUDAN"] = "SDN",
            ["TUNISIAN"] = "TUN", ["TN"] = "TUN", ["TUNISIA"] = "TUN",
            ["MOROCCAN"] = "MAR", ["MA"] = "MAR", ["MOROCCO"] = "MAR",
            ["ALGERIAN"] = "DZA", ["DZ"] = "DZA", ["ALGERIA"] = "DZA",
            ["TURKISH"] = "TUR", ["TR"] = "TUR", ["TURKEY"] = "TUR",
            ["INDONESIAN"] = "IDN", ["ID"] = "IDN", ["INDONESIA"] = "IDN",
            ["MALAYSIAN"] = "MYS", ["MY"] = "MYS", ["MALAYSIA"] = "MYS",
            ["THAI"] = "THA", ["TH"] = "THA", ["THAILAND"] = "THA",
            ["CHINESE"] = "CHN", ["CN"] = "CHN", ["CHINA"] = "CHN",
            ["JAPANESE"] = "JPN", ["JP"] = "JPN", ["JAPAN"] = "JPN",
            ["KOREAN"] = "KOR", ["SOUTH KOREAN"] = "KOR", ["KR"] = "KOR",
            ["RUSSIAN"] = "RUS", ["RU"] = "RUS", ["RUSSIA"] = "RUS",
            ["NIGERIAN"] = "NGA", ["NG"] = "NGA", ["NIGERIA"] = "NGA",
            ["KENYAN"] = "KEN", ["KE"] = "KEN", ["KENYA"] = "KEN",
            ["ETHIOPIAN"] = "ETH", ["ET"] = "ETH", ["ETHIOPIA"] = "ETH",
            ["SOUTH AFRICAN"] = "ZAF", ["ZA"] = "ZAF", ["SOUTH AFRICA"] = "ZAF",
            ["PALESTINIAN"] = "PSE", ["PS"] = "PSE", ["PALESTINE"] = "PSE",
            ["IRAQI"] = "IRQ", ["IQ"] = "IRQ", ["IRAQ"] = "IRQ",
            ["IRANIAN"] = "IRN", ["IR"] = "IRN", ["IRAN"] = "IRN",
            ["AFGHAN"] = "AFG", ["AF"] = "AFG", ["AFGHANISTAN"] = "AFG",
            ["VIETNAMESE"] = "VNM", ["VN"] = "VNM", ["VIETNAM"] = "VNM"
        };

    private readonly BrowserSessionOptions _options;

    public BahrainVisaPayPrintApplicatorAdapter(IOptions<BrowserSessionOptions> options)
    {
        _options = options.Value;
    }

    public string TargetType => ApplicatorTargets.BahrainVisaPayPrint;

    public string GetEntryUrl() => _options.BahrainVisaPayPrintEntryUrl;

    public Task<bool> DetectCaptchaOrSecurityBarrierAsync(IPage page, CancellationToken ct = default)
        => GuidedFormDomHelpers.DetectBarrierAsync(page);

    public Task<bool> DetectPaymentScreenAsync(IPage page, CancellationToken ct = default)
        => GuidedFormDomHelpers.DetectPaymentAsync(page);

    public async Task<AdapterStepOutcome> TryFillCurrentStepAsync(IPage page, ApplicatorDraft draft, CancellationToken ct = default)
    {
        // If already on card/BENEFIT payment page (post-Submit), never alter inputs; pause for manual payment.
        if (await DetectPaymentScreenAsync(page, ct))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForPayment,
                page.Url,
                "Payment screen detected. Review the fee total and complete payment manually in the live browser, then click Print visa.",
                "Paused on Bahrain eVisa payment screen for manual operator completion."
            );
        }

        var primary = draft.Applicants.OrderBy(a => a.SortOrder).ThenBy(a => a.Id).FirstOrDefault();
        if (primary == null)
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForHumanAction,
                page.Url,
                "Add or load an applicant before running Guided Fill.",
                "No applicants found on draft for Bahrain Pay & Print fill."
            );
        }

        var filledCount = 0;

        // 1. Direct Bahrain visaInput form field selectors (nav=P01&P01=r matches standard eVisa form field names)
        if (!string.IsNullOrWhiteSpace(primary.PassportNumber))
        {
            if (await TryFillInputBySelectorAsync(page, "input[name='passportNumber']", primary.PassportNumber.Trim().ToUpperInvariant()))
                filledCount++;
        }

        var natCandidates = BuildNationalityCandidates(primary.Nationality, primary.NationalityCode);
        if (natCandidates.Length > 0)
        {
            if (await TrySelectOptionBySelectorAsync(page, "select[name='nationality']", natCandidates, overwriteExisting: true))
                filledCount++;
        }

        if (primary.DateOfBirth is { } dob)
        {
            var dayOpts = new[]
            {
                dob.Day.ToString(CultureInfo.InvariantCulture),
                dob.Day.ToString("00", CultureInfo.InvariantCulture)
            };
            var monthOpts = new[]
            {
                dob.ToString("MMM", CultureInfo.InvariantCulture),
                dob.ToString("MMMM", CultureInfo.InvariantCulture),
                dob.Month.ToString("00", CultureInfo.InvariantCulture),
                dob.Month.ToString(CultureInfo.InvariantCulture)
            };
            var yearOpts = new[] { dob.Year.ToString(CultureInfo.InvariantCulture) };

            if (await TrySelectOptionBySelectorAsync(page, "select[name='dayOfBirth']", dayOpts, overwriteExisting: true))
                filledCount++;
            if (await TrySelectOptionBySelectorAsync(page, "select[name='monthOfBirth']", monthOpts, overwriteExisting: true))
                filledCount++;
            if (await TrySelectOptionBySelectorAsync(page, "select[name='yearOfBirth']", yearOpts, overwriteExisting: true))
                filledCount++;
        }

        var appRef = (draft.ExternalReferenceNo ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(appRef))
        {
            if (await TryFillInputBySelectorAsync(page, "input[name='applicationNo'], input[name='applicationRefNo'], input[name='appNo']", appRef))
                filledCount++;
        }

        // 2. Fallback to visible label matching in case Bahrain changes input names cleanly
        if (filledCount == 0)
        {
            var fallbackCount = await GuidedFormDomHelpers.FillByVisibleLabelsAsync(
                page,
                textMappings: new List<(string[] Labels, string? Value)>
                {
                    (["passport number"], primary.PassportNumber?.Trim().ToUpperInvariant()),
                    (["application reference number", "application number", "reference number"], string.IsNullOrWhiteSpace(appRef) ? null : appRef)
                },
                selectMappings: new List<(string[] Labels, string[] CandidateValues)>
                {
                    (["nationality"], natCandidates)
                },
                splitDateMappings: new List<(string[] Labels, DateOnly? Date)>
                {
                    (["date of birth"], primary.DateOfBirth)
                });
            filledCount += fallbackCount;
        }

        // Always detect CAPTCHA AFTER prefilling the non-CAPTCHA fields so operators only type the CAPTCHA & submit!
        var hasBarrier = await DetectCaptchaOrSecurityBarrierAsync(page, ct);
        var missingRefNotice = string.IsNullOrWhiteSpace(appRef)
            ? " Note: Application Reference Number is empty — enter it in the left panel or live window."
            : string.Empty;

        if (hasBarrier)
        {
            try
            {
                var captchaBox = page.Locator("#captchaInput, input[name='captchaInput']").First;
                if (await captchaBox.CountAsync() > 0 && await captchaBox.IsVisibleAsync())
                {
                    await captchaBox.FocusAsync(new LocatorFocusOptions { Timeout = 1000 });
                }
            }
            catch
            {
                // Focusing CAPTCHA is a convenience; operator can still click directly.
            }

            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForHumanAction,
                page.Url,
                $"Prefilled {filledCount} field(s). Enter your Captcha and click Submit manually in the live browser, then complete payment and Print visa.{missingRefNotice}",
                $"Prefilled {filledCount} field(s) on Bahrain Pay & Print page and paused for CAPTCHA/Submit."
            );
        }

        return new AdapterStepOutcome(
            ApplicatorStages.WaitingForHumanAction,
            page.Url,
            filledCount > 0
                ? $"Prefilled {filledCount} field(s). Review the details and click Submit / complete payment manually in the live browser.{missingRefNotice}"
                : $"No empty matching fields found on the current page. Complete any prompts manually in the live browser.{missingRefNotice}",
            $"Guided Fill ran on Bahrain Pay & Print ({filledCount} field(s) populated)."
        );
    }

    public static string[] BuildNationalityCandidates(string? nationality, string? nationalityCode)
    {
        var list = new List<string>();
        void AddUnique(string? s)
        {
            if (!string.IsNullOrWhiteSpace(s) && !list.Contains(s.Trim(), StringComparer.OrdinalIgnoreCase))
                list.Add(s.Trim());
        }

        var rawNat = (nationality ?? string.Empty).Trim();
        var rawCode = (nationalityCode ?? string.Empty).Trim();

        if (!string.IsNullOrWhiteSpace(rawNat) && NationalityAliasesToCode.TryGetValue(rawNat, out var mappedFromNat))
            AddUnique(mappedFromNat);
        if (!string.IsNullOrWhiteSpace(rawCode) && NationalityAliasesToCode.TryGetValue(rawCode, out var mappedFromCode))
            AddUnique(mappedFromCode);

        var countryName = rawNat switch
        {
            "Indian" => "India",
            "Pakistani" => "Pakistan",
            "Bangladeshi" => "Bangladesh",
            "Filipino" => "Philippines",
            "Egyptian" => "Egypt",
            "Nepali" or "Nepalese" => "Nepal",
            "Sri Lankan" => "Sri Lanka",
            "British" => "United Kingdom",
            "American" => "United States of America",
            "Canadian" => "Canada",
            "Australian" => "Australia",
            "Saudi" => "Saudi Arabia",
            "Emirati" => "United Arab Emirates",
            _ => rawNat
        };

        AddUnique(countryName);
        AddUnique(rawNat);
        AddUnique(rawCode);
        return list.ToArray();
    }

    private static async Task<bool> TryFillInputBySelectorAsync(IPage page, string selector, string value)
    {
        try
        {
            var loc = page.Locator(selector).First;
            if (await loc.CountAsync() == 0 || !await loc.IsVisibleAsync())
                return false;

            await loc.FillAsync(value, new LocatorFillOptions { Timeout = 2000 });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> TrySelectOptionBySelectorAsync(
        IPage page,
        string selector,
        string[] candidateValues,
        bool overwriteExisting)
    {
        try
        {
            var loc = page.Locator(selector).First;
            if (await loc.CountAsync() == 0 || !await loc.IsVisibleAsync())
                return false;

            var matched = await loc.EvaluateAsync<string?>(@"(el, arg) => {
                if (!el || el.tagName !== 'SELECT' || !Array.isArray(arg)) return null;
                const [cands, overwrite] = arg;
                const curText = (el.options[el.selectedIndex]?.text || '').trim().toLowerCase();
                if (!overwrite && el.value && curText && !['day','month','year','select','select...','select..'].includes(curText)) {
                    return null;
                }
                const opts = Array.from(el.options);
                for (const raw of cands) {
                    const c = (raw || '').trim().toLowerCase();
                    if (!c) continue;
                    const exact = opts.find(o => {
                        const t = (o.text || '').trim().toLowerCase();
                        const v = (o.value || '').trim().toLowerCase();
                        return t === c || v === c;
                    });
                    if (exact) return exact.value;
                }
                for (const raw of cands) {
                    const c = (raw || '').trim().toLowerCase();
                    if (c.length < 3) continue;
                    const prefix = opts.find(o => {
                        const t = (o.text || '').trim().toLowerCase();
                        return t.startsWith(c);
                    });
                    if (prefix) return prefix.value;
                }
                return null;
            }", new object[] { candidateValues, overwriteExisting });

            if (string.IsNullOrWhiteSpace(matched))
                return false;

            await loc.SelectOptionAsync(new SelectOptionValue { Value = matched });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
