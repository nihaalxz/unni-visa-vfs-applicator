using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

public interface IGuidedTargetAdapter
{
    string TargetType { get; }
    string GetEntryUrl();

    Task<bool> DetectCaptchaOrSecurityBarrierAsync(IPage page, CancellationToken ct = default);
    Task<bool> DetectPaymentScreenAsync(IPage page, CancellationToken ct = default);

    /// <summary>
    /// Assists the human operator by inspecting visible form fields on the current page
    /// and pre-filling matching applicant/draft fields. Never solves CAPTCHAs and never clicks Final Submit or Pay.
    /// </summary>
    Task<AdapterStepOutcome> TryFillCurrentStepAsync(IPage page, ApplicatorDraft draft, CancellationToken ct = default);
}
