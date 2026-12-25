using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Guided form-assist adapter for Bahrain eVisa Status Check (evisa.gov.bh nav=E01).
/// Shares Bahrain DOM field-matching logic with BahrainVisaApplicatorAdapter.
/// </summary>
public sealed class BahrainVisaCheckApplicatorAdapter : IGuidedTargetAdapter
{
    private readonly BrowserSessionOptions _options;
    private readonly BahrainVisaApplicatorAdapter _inner;

    public BahrainVisaCheckApplicatorAdapter(IOptions<BrowserSessionOptions> options)
    {
        _options = options.Value;
        _inner = new BahrainVisaApplicatorAdapter(options);
    }

    public string TargetType => ApplicatorTargets.BahrainVisaCheck;

    public string GetEntryUrl() => _options.BahrainVisaCheckEntryUrl;

    public Task<bool> DetectCaptchaOrSecurityBarrierAsync(IPage page, CancellationToken ct = default)
        => _inner.DetectCaptchaOrSecurityBarrierAsync(page, ct);

    public Task<bool> DetectPaymentScreenAsync(IPage page, CancellationToken ct = default)
        => _inner.DetectPaymentScreenAsync(page, ct);

    public Task<AdapterStepOutcome> TryFillCurrentStepAsync(IPage page, ApplicatorDraft draft, CancellationToken ct = default)
        => _inner.TryFillCurrentStepAsync(page, draft, ct);
}
