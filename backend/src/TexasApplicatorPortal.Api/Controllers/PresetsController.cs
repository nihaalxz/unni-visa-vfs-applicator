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
[Route("api/presets")]
[Authorize(Roles = "Admin,Operator")]
public sealed class PresetsController : ControllerBase
{
    private readonly IPresetService _presetService;

    public PresetsController(IPresetService presetService)
    {
        _presetService = presetService;
    }

    private (long UserId, string Name) CurrentActor()
    {
        long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
        var name = User.FindFirstValue(ClaimTypes.Name) ?? "Operator";
        return (userId, name);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ApplicatorPresetDto>>> List(
        [FromQuery] string? targetType,
        [FromQuery] bool includeInactive = false,
        CancellationToken ct = default)
    {
        try
        {
            return Ok(await _presetService.ListPresetsAsync(targetType, includeInactive, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<ApplicatorPresetDto>> Get(long id, CancellationToken ct)
    {
        var item = await _presetService.GetPresetAsync(id, ct);
        return item == null ? NotFound() : Ok(item);
    }

    [HttpPost]
    public async Task<ActionResult<ApplicatorPresetDto>> Create([FromBody] UpsertPresetRequest request, CancellationToken ct)
    {
        var (userId, name) = CurrentActor();
        try
        {
            var created = await _presetService.CreatePresetAsync(userId, name, request, ct);
            return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<ApplicatorPresetDto>> Update(long id, [FromBody] UpsertPresetRequest request, CancellationToken ct)
    {
        try
        {
            var updated = await _presetService.UpdatePresetAsync(id, request, ct);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:long}/duplicate")]
    public async Task<ActionResult<ApplicatorPresetDto>> Duplicate(long id, CancellationToken ct)
    {
        var (userId, name) = CurrentActor();
        var copy = await _presetService.DuplicatePresetAsync(id, userId, name, ct);
        return copy == null ? NotFound() : Ok(copy);
    }

    [HttpPost("{id:long}/deactivate")]
    public async Task<IActionResult> Deactivate(long id, CancellationToken ct)
    {
        var ok = await _presetService.DeactivatePresetAsync(id, ct);
        return ok ? NoContent() : NotFound();
    }

    [HttpPost("{id:long}/set-default")]
    public async Task<ActionResult<ApplicatorPresetDto>> SetDefault(long id, CancellationToken ct)
    {
        try
        {
            var updated = await _presetService.SetDefaultPresetAsync(id, ct);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }
}
