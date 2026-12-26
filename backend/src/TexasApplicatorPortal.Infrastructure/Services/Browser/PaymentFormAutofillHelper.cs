using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Features.Applicator;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Locates and autofills Cardholder Name, Card Number, and Expiry (MM / YY or combined)
/// across MainFrame and hosted payment iframes (e.g., CrediMax / Mastercard Gateway).
/// Intentionally NEVER touches Security Code (CVV/CVC) or clicks Pay/Submit.
/// </summary>
public static class PaymentFormAutofillHelper
{
    public sealed record PaymentAutofillResult(IReadOnlyList<string> FilledFields);

    private sealed record FieldCandidate(string Token, string TagName, int MaxLength, string Placeholder);

    private static readonly string InspectScript = @"() => {
        const isVisible = (el) => {
            if (!el) return false;
            const style = window.getComputedStyle(el);
            if (!style || style.display === 'none' || style.visibility === 'hidden' || style.opacity === '0') return false;
            const rect = el.getBoundingClientRect();
            return rect.width > 0 && rect.height > 0;
        };
        const getLabelText = (el) => {
            const parts = [];
            if (el.id) {
                try {
                    const esc = CSS.escape(el.id);
                    const lbl = document.querySelector(`label[for=""${esc}""]`);
                    if (lbl) parts.push(lbl.innerText || lbl.textContent || '');
                } catch {}
            }
            const parentLabel = el.closest('label');
            if (parentLabel) parts.push(parentLabel.innerText || parentLabel.textContent || '');
            const labelledBy = el.getAttribute('aria-labelledby');
            if (labelledBy) {
                for (const lid of labelledBy.split(/\s+/)) {
                    const node = document.getElementById(lid);
                    if (node) parts.push(node.innerText || node.textContent || '');
                }
            }
            let group = el.closest('.form-group, .field, .input-group, td, tr, div');
            for (let depth = 0; group && depth < 3; depth++) {
                const text = (group.innerText || '').trim();
                if (text && text.length <= 160) {
                    parts.push(text);
                    break;
                }
                group = group.parentElement;
            }
            return parts.join(' ').replace(/\s+/g, ' ').trim();
        };

        const controls = Array.from(document.querySelectorAll('input, select'));
        const out = { cardholderName: null, cardNumber: null, expiryMonth: null, expiryYear: null, expiryCombined: null };

        for (let i = 0; i < controls.length; i++) {
            const el = controls[i];
            if (!isVisible(el) || el.disabled || el.readOnly) continue;
            const tag = (el.tagName || '').toLowerCase();
            const type = (el.getAttribute('type') || '').toLowerCase();
            if (tag === 'input' && (type === 'hidden' || type === 'submit' || type === 'button' || type === 'checkbox' || type === 'radio')) continue;

            const auto = (el.getAttribute('autocomplete') || '').toLowerCase();
            const name = (el.getAttribute('name') || '').toLowerCase();
            const id = (el.id || '').toLowerCase();
            const ph = (el.getAttribute('placeholder') || '').toLowerCase();
            const aria = (el.getAttribute('aria-label') || '').toLowerCase();
            const label = getLabelText(el).toLowerCase();
            const ownMeta = `${auto} ${name} ${id} ${ph} ${aria}`;
            const fullMeta = `${ownMeta} ${label}`;

            // Strict security exclusion: never touch CVV / CVC / Security Code / OTP / CAPTCHA.
            if (/\b(cvv|cvc|csc|cvn|security\s*code|verification\s*code|cc-csc|captcha|otp)\b/i.test(ownMeta) ||
                (/\b(security\s*code|cvv|cvc|csc)\b/i.test(label) && !/\b(card\s*number|cardholder|expiry)\b/i.test(ownMeta))) {
                continue;
            }

            const assignToken = (slot) => {
                if (out[slot]) return;
                const token = `txcard-${slot}-${i}-${Math.random().toString(36).slice(2, 8)}`;
                el.setAttribute('data-tx-card-field', token);
                out[slot] = {
                    token,
                    tagName: tag,
                    maxLength: Number(el.getAttribute('maxlength') || 0) || 0,
                    placeholder: ph
                };
            };

            if (auto.includes('cc-name') ||
                /\b(cardholder|card\s*holder|holder\s*name|name\s*on\s*card|card_?holder|nameoncard)\b/i.test(ownMeta) ||
                (/\bcardholder\s*name\b/i.test(label) && !/\b(card\s*number|expiry)\b/i.test(ownMeta))) {
                assignToken('cardholderName');
                continue;
            }

            if (auto.includes('cc-number') ||
                /\b(card\s*number|cardnumber|card_?number|card-?number|cardno|cc_?number|pan)\b/i.test(ownMeta) ||
                (/\bcard\s*number\b/i.test(label) && !/\b(cardholder|expiry|month|year)\b/i.test(ownMeta))) {
                assignToken('cardNumber');
                continue;
            }

            if (auto === 'cc-exp' ||
                /^\s*mm\s*\/\s*yy(yy)?\s*$/i.test(ph) ||
                /\b(expiry|expiration|cc-exp)\b/i.test(ownMeta) && !/\b(month|year|mm|yy)\b/i.test(ownMeta)) {
                assignToken('expiryCombined');
                continue;
            }

            if (auto.includes('cc-exp-month') ||
                /^\s*mm\s*\/?\s*$/i.test(ph) ||
                /\b(expir\w*\s*month|expir\w*month|exp_?month|exp-?month|card_?month|cc[-_]?month|month)\b/i.test(ownMeta)) {
                assignToken('expiryMonth');
                continue;
            }

            if (auto.includes('cc-exp-year') ||
                /^\s*yy(yy)?\s*$/i.test(ph) ||
                /\b(expir\w*\s*year|expir\w*year|exp_?year|exp-?year|card_?year|cc[-_]?year|year)\b/i.test(ownMeta)) {
                assignToken('expiryYear');
                continue;
            }
        }
        return out;
    }";

    public static async Task<PaymentAutofillResult> FillAsync(
        IPage page,
        DecryptedPaymentCardForAutofill card,
        CancellationToken ct = default)
    {
        var filled = new List<string>();
        bool filledHolder = false, filledNumber = false, filledMonth = false, filledYear = false, filledCombined = false;

        var frames = new List<IFrame> { page.MainFrame };
        foreach (var f in page.Frames)
        {
            if (!ReferenceEquals(f, page.MainFrame))
                frames.Add(f);
        }

        foreach (var frame in frames)
        {
            ct.ThrowIfCancellationRequested();
            if (filledHolder && filledNumber && (filledCombined || (filledMonth && filledYear)))
                break;

            JsonElement found;
            try
            {
                found = await frame.EvaluateAsync<JsonElement>(InspectScript);
            }
            catch
            {
                // Frame may be detached or navigating; skip safely.
                continue;
            }

            if (found.ValueKind != JsonValueKind.Object)
                continue;

            if (!filledHolder && TryReadCandidate(found, "cardholderName", out var holderCandidate))
            {
                if (await FillControlAsync(frame, holderCandidate, card.CardholderName, clearWithTypingFallback: false, ct))
                {
                    filledHolder = true;
                    filled.Add("CardholderName");
                }
            }

            if (!filledNumber && TryReadCandidate(found, "cardNumber", out var numberCandidate))
            {
                if (await FillControlAsync(frame, numberCandidate, card.CardNumber, clearWithTypingFallback: true, ct))
                {
                    filledNumber = true;
                    filled.Add("CardNumber");
                }
            }

            if (!filledMonth && TryReadCandidate(found, "expiryMonth", out var monthCandidate))
            {
                if (await FillExpiryMonthAsync(frame, monthCandidate, card.ExpiryMonth, ct))
                {
                    filledMonth = true;
                    filled.Add("ExpiryMonth");
                }
            }

            if (!filledYear && TryReadCandidate(found, "expiryYear", out var yearCandidate))
            {
                if (await FillExpiryYearAsync(frame, yearCandidate, card.ExpiryYear, ct))
                {
                    filledYear = true;
                    filled.Add("ExpiryYear");
                }
            }

            if (!filledCombined && !filledMonth && !filledYear && TryReadCandidate(found, "expiryCombined", out var combinedCandidate))
            {
                var expValue = combinedCandidate.MaxLength == 4
                    ? $"{card.ExpiryMonth}{card.ExpiryYear}"
                    : $"{card.ExpiryMonth}/{card.ExpiryYear}";

                if (await FillControlAsync(frame, combinedCandidate, expValue, clearWithTypingFallback: true, ct))
                {
                    filledCombined = true;
                    filled.Add("ExpiryDate");
                }
            }
        }

        // Cleanup temporary attribute markers from frames without throwing on detached frames.
        foreach (var frame in frames)
        {
            try
            {
                await frame.EvaluateAsync("() => document.querySelectorAll('[data-tx-card-field]').forEach(el => el.removeAttribute('data-tx-card-field'))");
            }
            catch
            {
                // Ignore cleanup error if frame navigated/detached.
            }
        }

        return new PaymentAutofillResult(filled);
    }

    private static bool TryReadCandidate(JsonElement root, string key, out FieldCandidate candidate)
    {
        candidate = default!;
        if (!root.TryGetProperty(key, out var prop) || prop.ValueKind != JsonValueKind.Object)
            return false;

        var token = prop.TryGetProperty("token", out var t) ? t.GetString() : null;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var tagName = prop.TryGetProperty("tagName", out var tg) ? tg.GetString() ?? "input" : "input";
        var maxLength = prop.TryGetProperty("maxLength", out var ml) && ml.TryGetInt32(out var mli) ? mli : 0;
        var placeholder = prop.TryGetProperty("placeholder", out var ph) ? ph.GetString() ?? string.Empty : string.Empty;
        candidate = new FieldCandidate(token, tagName, maxLength, placeholder);
        return true;
    }

    private static async Task<bool> FillControlAsync(
        IFrame frame,
        FieldCandidate candidate,
        string value,
        bool clearWithTypingFallback,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var locator = frame.Locator($"[data-tx-card-field='{candidate.Token}']").First;
        if (await locator.CountAsync() == 0)
            return false;

        try
        {
            if (candidate.TagName == "select")
                return await SelectMatchingOptionAsync(locator, value, Array.Empty<string>());

            await locator.ClickAsync(new LocatorClickOptions { Timeout = 3000 });
            await locator.FillAsync(value, new LocatorFillOptions { Timeout = 3000 });

            if (clearWithTypingFallback)
            {
                var actual = await locator.InputValueAsync(new LocatorInputValueOptions { Timeout = 1500 });
                var actualDigits = ExtractDigits(actual);
                var expectedDigits = ExtractDigits(value);
                if (!string.Equals(actualDigits, expectedDigits, StringComparison.Ordinal))
                {
                    await locator.FillAsync(string.Empty, new LocatorFillOptions { Timeout = 2000 });
                    await locator.PressSequentiallyAsync(value, new LocatorPressSequentiallyOptions { Delay = 10, Timeout = 5000 });
                }
            }

            await locator.DispatchEventAsync("change");
            await locator.EvaluateAsync("el => el.blur && el.blur()");
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> FillExpiryMonthAsync(IFrame frame, FieldCandidate candidate, string monthTwoDigit, CancellationToken ct)
    {
        var locator = frame.Locator($"[data-tx-card-field='{candidate.Token}']").First;
        if (await locator.CountAsync() == 0)
            return false;

        if (candidate.TagName == "select")
        {
            var unpadded = int.TryParse(monthTwoDigit, out var m) ? m.ToString() : monthTwoDigit;
            return await SelectMatchingOptionAsync(locator, monthTwoDigit, new[] { unpadded });
        }

        return await FillControlAsync(frame, candidate, monthTwoDigit, clearWithTypingFallback: true, ct);
    }

    private static async Task<bool> FillExpiryYearAsync(IFrame frame, FieldCandidate candidate, string yearTwoDigit, CancellationToken ct)
    {
        var locator = frame.Locator($"[data-tx-card-field='{candidate.Token}']").First;
        if (await locator.CountAsync() == 0)
            return false;

        var fourDigit = $"20{yearTwoDigit}";
        if (candidate.TagName == "select")
            return await SelectMatchingOptionAsync(locator, yearTwoDigit, new[] { fourDigit });

        var value = candidate.MaxLength == 4 || candidate.Placeholder.Contains("yyyy", StringComparison.OrdinalIgnoreCase)
            ? fourDigit
            : yearTwoDigit;

        return await FillControlAsync(frame, candidate, value, clearWithTypingFallback: true, ct);
    }

    private static async Task<bool> SelectMatchingOptionAsync(ILocator selectLocator, string primary, string[] alternates)
    {
        var targets = new List<string> { primary };
        targets.AddRange(alternates);

        var matchedValue = await selectLocator.EvaluateAsync<string?>(@"(sel, candidates) => {
            const opts = Array.from(sel.options || []).filter(o => !o.disabled);
            for (const c of candidates) {
                const hit = opts.find(o =>
                    (o.value || '').trim().toLowerCase() === c.toLowerCase() ||
                    (o.text || '').trim().toLowerCase() === c.toLowerCase());
                if (hit) return hit.value;
            }
            return null;
        }", targets);

        if (string.IsNullOrWhiteSpace(matchedValue))
            return false;

        await selectLocator.SelectOptionAsync(matchedValue);
        await selectLocator.DispatchEventAsync("change");
        return true;
    }

    private static string ExtractDigits(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var chars = new char[text.Length];
        var count = 0;
        foreach (var ch in text)
        {
            if (ch is >= '0' and <= '9')
                chars[count++] = ch;
        }
        return new string(chars, 0, count);
    }
}
