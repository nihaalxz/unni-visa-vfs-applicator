using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;

namespace TexasApplicatorPortal.Api.Controllers;

[ApiController]
[Route("api/extension")]
public sealed class ExtensionController : ControllerBase
{
    public const string SessionTokenHeader = "X-Extension-Session";
    public const string ExtensionIdHeader = "X-Extension-Id";

    private readonly IExtensionAuthService _extensionAuth;

    public ExtensionController(IExtensionAuthService extensionAuth)
    {
        _extensionAuth = extensionAuth;
    }

    private (long UserId, string Role) CurrentActor()
    {
        long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Operator";
        return (userId, role);
    }

    private (string? Token, string? ExtensionId) ExtensionHeaders()
    {
        var token = Request.Headers[SessionTokenHeader].ToString();
        if (string.IsNullOrWhiteSpace(token))
        {
            var auth = Request.Headers.Authorization.ToString();
            if (auth.StartsWith("Extension ", StringComparison.OrdinalIgnoreCase))
                token = auth["Extension ".Length..].Trim();
        }
        var extId = Request.Headers[ExtensionIdHeader].ToString();
        return (string.IsNullOrWhiteSpace(token) ? null : token.Trim(), string.IsNullOrWhiteSpace(extId) ? null : extId.Trim());
    }

    private void ApplyNoStoreHeaders()
    {
        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
    }

    [HttpPost("pairing/create")]
    [Authorize]
    public async Task<ActionResult<CreateExtensionPairingResponse>> CreatePairing(
        [FromBody] CreateExtensionPairingRequest request,
        CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (userId, role) = CurrentActor();
        try
        {
            return Ok(await _extensionAuth.CreatePairingAsync(request.DraftId, userId, role, request.ExtensionId, ct));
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

    [HttpPost("pairing/approve")]
    [Authorize]
    public async Task<ActionResult<ExtensionPairingStatusDto>> ApprovePairing(
        [FromBody] ApproveExtensionPairingRequest request,
        CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (userId, role) = CurrentActor();
        try
        {
            var result = await _extensionAuth.ApprovePairingAsync(request.PairingId, userId, role, request.ExtensionId, ct);
            return result == null ? NotFound() : Ok(result);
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

    [HttpGet("pairing/{pairingId:long}")]
    [Authorize]
    public async Task<ActionResult<ExtensionPairingStatusDto>> GetPairingStatus(long pairingId, CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (userId, role) = CurrentActor();
        try
        {
            var result = await _extensionAuth.GetPairingStatusAsync(pairingId, userId, role, ct);
            return result == null ? NotFound() : Ok(result);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpGet("drafts/{draftId:long}/sessions")]
    [Authorize]
    public async Task<ActionResult<IReadOnlyList<ExtensionSessionDto>>> ListDraftSessions(long draftId, CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (userId, role) = CurrentActor();
        try
        {
            return Ok(await _extensionAuth.ListDraftSessionsForOperatorAsync(draftId, userId, role, ct));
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

    [HttpPost("pairing/exchange")]
    [AllowAnonymous]
    public async Task<ActionResult<ExchangeExtensionPairingResponse>> ExchangePairing(
        [FromBody] ExchangeExtensionPairingRequest request,
        CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var rateKey = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "local";
        try
        {
            return Ok(await _extensionAuth.ExchangePairingAsync(request, rateKey, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("session")]
    [AllowAnonymous]
    public async Task<ActionResult<ExtensionSessionDto>> GetSession(CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (token, extId) = ExtensionHeaders();
        try
        {
            var session = await _extensionAuth.ValidateSessionTokenAsync(token, extId, ct);
            return session == null ? Unauthorized(new { message = "Extension session is invalid, expired, or revoked." }) : Ok(session);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }

    [HttpPost("session/revoke")]
    [AllowAnonymous]
    public async Task<IActionResult> RevokeSession([FromBody] RevokeExtensionSessionRequest? request, CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        if (User.Identity?.IsAuthenticated == true)
        {
            var (userId, role) = CurrentActor();
            try
            {
                var count = await _extensionAuth.RevokeByOperatorAsync(userId, role, request?.SessionId, request?.DraftId, ct);
                return Ok(new { revoked = count });
            }
            catch (UnauthorizedAccessException)
            {
                return Forbid();
            }
        }

        var (token, extId) = ExtensionHeaders();
        var ok = await _extensionAuth.RevokeByTokenAsync(token, extId, ct);
        return ok ? NoContent() : Unauthorized(new { message = "Extension session is invalid or already revoked." });
    }

    [HttpGet("draft")]
    [AllowAnonymous]
    public async Task<ActionResult<ExtensionDraftDto>> GetDraft(CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (token, extId) = ExtensionHeaders();
        try
        {
            var dto = await _extensionAuth.GetExtensionDraftAsync(token, extId, ct);
            return dto == null ? Unauthorized(new { message = "Extension session is invalid, expired, or revoked." }) : Ok(dto);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }

    [HttpGet("applicants")]
    [AllowAnonymous]
    public async Task<ActionResult<IReadOnlyList<ExtensionApplicantSummaryDto>>> ListApplicants(CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (token, extId) = ExtensionHeaders();
        try
        {
            var session = await _extensionAuth.ValidateSessionTokenAsync(token, extId, ct);
            if (session == null)
                return Unauthorized(new { message = "Extension session is invalid, expired, or revoked." });

            return Ok(await _extensionAuth.ListVerifiedApplicantsAsync(token, extId, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }

    [HttpGet("applicants/{applicantId:long}")]
    [AllowAnonymous]
    public async Task<ActionResult<ExtensionApplicantPayloadDto>> GetApplicant(
        long applicantId,
        [FromQuery] string? section,
        CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (token, extId) = ExtensionHeaders();
        try
        {
            return Ok(await _extensionAuth.GetVerifiedApplicantAsync(token, extId, applicantId, section, ct));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost("activity")]
    [AllowAnonymous]
    public async Task<IActionResult> RecordActivity([FromBody] ExtensionActivityRequest request, CancellationToken ct)
    {
        ApplyNoStoreHeaders();
        var (token, extId) = ExtensionHeaders();
        try
        {
            await _extensionAuth.RecordActivityAsync(token, extId, request, ct);
            return NoContent();
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { message = ex.Message });
        }
    }
}
