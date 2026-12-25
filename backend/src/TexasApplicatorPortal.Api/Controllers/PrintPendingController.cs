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
[Route("api/print-pending")]
[Authorize]
public sealed class PrintPendingController : ControllerBase
{
    private readonly IPrintPendingService _printPendingService;

    public PrintPendingController(IPrintPendingService printPendingService)
    {
        _printPendingService = printPendingService;
    }

    private (long UserId, string Role) CurrentActor()
    {
        long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Operator";
        return (userId, role);
    }

    [HttpGet("visas")]
    public async Task<ActionResult<PrintPendingVisaListResponse>> List(
        [FromQuery] string? search = null,
        CancellationToken ct = default)
    {
        var (userId, role) = CurrentActor();
        return Ok(await _printPendingService.ListPrintPendingAsync(userId, role, search, ct));
    }

    [HttpPost("visas/{visaApplicationId:long}/prepare-draft")]
    public async Task<ActionResult<ApplicatorDraftDetailDto>> PrepareDraft(
        long visaApplicationId,
        [FromBody] PreparePrintDraftRequest? request,
        CancellationToken ct = default)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var draft = await _printPendingService.PrepareDraftForPrintAsync(
                visaApplicationId,
                request?.ApplicantId,
                userId,
                role,
                ct);
            return Ok(draft);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
