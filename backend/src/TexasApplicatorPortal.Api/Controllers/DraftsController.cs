using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;

namespace TexasApplicatorPortal.Api.Controllers;

[ApiController]
[Route("api/drafts")]
[Authorize]
public sealed class DraftsController : ControllerBase
{
    private readonly IDraftService _draftService;
    private readonly IApplicatorBrowserSessionService _browserService;
    private readonly BrowserSessionOptions _browserOptions;

    public DraftsController(
        IDraftService draftService,
        IApplicatorBrowserSessionService browserService,
        IOptions<BrowserSessionOptions>? browserOptions = null)
    {
        _draftService = draftService;
        _browserService = browserService;
        _browserOptions = browserOptions?.Value ?? new BrowserSessionOptions();
    }

    [HttpGet("targets")]
    public ActionResult<IReadOnlyList<ApplicatorTargetConfigDto>> Targets()
    {
        return Ok(BrowserTargetPolicy.GetAllTargetConfigs(_browserOptions));
    }

    [HttpGet("session/diagnostics")]
    public ActionResult<object> BrowserDiagnostics()
    {
        return Ok(_browserService.GetDiagnosticsSnapshot());
    }

    private (long UserId, string Role) CurrentActor()
    {
        long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Operator";
        return (userId, role);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ApplicatorDraftSummaryDto>>> List(CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        return Ok(await _draftService.ListDraftsAsync(userId, role, ct));
    }

    [HttpGet("{draftId:long}")]
    public async Task<ActionResult<ApplicatorDraftDetailDto>> Get(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var draft = await _draftService.GetDraftAsync(draftId, userId, role, ct);
            return draft == null ? NotFound() : Ok(draft);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult<ApplicatorDraftDetailDto>> Create([FromBody] CreateDraftRequest request, CancellationToken ct)
    {
        var (userId, _) = CurrentActor();
        var created = await _draftService.CreateDraftAsync(userId, request, ct);
        return CreatedAtAction(nameof(Get), new { draftId = created.Id }, created);
    }

    [HttpPut("{draftId:long}")]
    public async Task<ActionResult<ApplicatorDraftDetailDto>> Update(long draftId, [FromBody] UpdateDraftRequest request, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var updated = await _draftService.UpdateDraftAsync(draftId, userId, role, request, ct);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost("{draftId:long}/apply-preset")]
    public async Task<ActionResult<ApplicatorDraftDetailDto>> ApplyPreset(
        long draftId,
        [FromBody] ApplyPresetRequest request,
        CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var updated = await _draftService.ApplyPresetAsync(draftId, request.PresetId, userId, role, ct);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    [HttpPost("{draftId:long}/applicants/{applicantId:long}/passport-page")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public async Task<ActionResult<ApplicatorApplicantDto>> UploadAdditionalPassportPage(
        long draftId,
        long applicantId,
        IFormFile file,
        CancellationToken ct)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Passport page file is required." });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);

        var (userId, role) = CurrentActor();
        try
        {
            var updated = await _draftService.UploadAdditionalPassportPageAsync(
                draftId, applicantId, userId, role, ms.ToArray(), file.FileName, file.ContentType, ct);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{draftId:long}/applicants/passport")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public async Task<ActionResult<ApplicatorApplicantDto>> UploadPassport(
        long draftId,
        IFormFile file,
        CancellationToken ct)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Passport file is required." });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);

        var (userId, role) = CurrentActor();
        try
        {
            var applicant = await _draftService.UploadPassportAndExtractAsync(
                draftId, userId, role, ms.ToArray(), file.FileName, file.ContentType, ct);
            return Ok(applicant);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{draftId:long}/applicants/{applicantId:long}/passport")]
    public async Task<IActionResult> DownloadPassport(long draftId, long applicantId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var result = await _draftService.DownloadPassportAsync(draftId, applicantId, userId, role, ct);
            if (result == null)
                return NotFound(new { message = "Passport file not found." });

            Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
            Response.Headers.Pragma = "no-cache";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(result.Content, result.ContentType, result.SafeFileName);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPut("{draftId:long}/applicants/{applicantId:long}")]
    public async Task<ActionResult<ApplicatorApplicantDto>> UpdateApplicant(
        long draftId,
        long applicantId,
        [FromBody] UpsertApplicantRequest request,
        CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var updated = await _draftService.UpdateApplicantAsync(draftId, applicantId, userId, role, request, ct);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("{draftId:long}/applicants/{applicantId:long}")]
    public async Task<IActionResult> DeleteApplicant(long draftId, long applicantId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var deleted = await _draftService.DeleteApplicantAsync(draftId, applicantId, userId, role, ct);
            return deleted ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("{draftId:long}/session/status")]
    public async Task<ActionResult<BrowserSessionStatusDto>> SessionStatus(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            return Ok(await _browserService.GetStatusAsync(draftId, userId, role, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("{draftId:long}/session/start")]
    public async Task<ActionResult<StartSessionResponse>> StartSession(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            return Ok(await _browserService.StartSessionAsync(draftId, userId, role, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("{draftId:long}/session/step")]
    public async Task<ActionResult<StartSessionResponse>> ExecuteStep(
        long draftId,
        [FromBody] BrowserStepActionRequest request,
        CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            return Ok(await _browserService.ExecuteGuidedStepAsync(draftId, userId, role, request, ct));
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{draftId:long}/session/fill-card")]
    public async Task<ActionResult<FillPaymentCardResponse>> FillSessionCard(
        long draftId,
        [FromBody] FillPaymentCardRequest? request,
        CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var result = await _browserService.FillPaymentCardAsync(draftId, userId, role, request?.CardId, ct);
            return Ok(result);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{draftId:long}/session/close")]
    public async Task<IActionResult> CloseSession(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            await _browserService.CloseSessionAsync(draftId, userId, role, ct);
            return NoContent();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpGet("{draftId:long}/session/capture-pdf")]
    public async Task<IActionResult> CaptureSessionPdf(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var pdf = await _browserService.CapturePdfAsync(draftId, userId, role, ct);
            Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
            Response.Headers.Pragma = "no-cache";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(pdf.Content, pdf.ContentType, pdf.FileName);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
