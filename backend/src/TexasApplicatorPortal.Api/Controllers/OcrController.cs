using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;

namespace TexasApplicatorPortal.Api.Controllers;

[ApiController]
[Route("api/ocr")]
[Authorize]
public sealed class OcrController : ControllerBase
{
    private readonly IDedicatedPassportOcrService _ocrService;

    public OcrController(IDedicatedPassportOcrService ocrService)
    {
        _ocrService = ocrService;
    }

    [HttpGet("status")]
    public async Task<ActionResult<PassportOcrStatusDto>> GetStatus(CancellationToken ct)
    {
        return Ok(await _ocrService.GetStatusAsync(ct));
    }

    [HttpPost("extract")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public async Task<ActionResult<PassportOcrResultDto>> Extract(
        IFormFile file,
        [FromQuery] long? draftId,
        CancellationToken ct)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Please attach a passport image or PDF." });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);

        long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
        var result = await _ocrService.ExtractAndRecordAsync(
            userId,
            draftId,
            ms.ToArray(),
            file.FileName,
            file.ContentType,
            ct);

        return Ok(result);
    }
}
