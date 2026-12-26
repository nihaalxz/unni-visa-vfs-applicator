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
[Route("api/payment-cards")]
[Authorize(Roles = "Admin,Operator")]
public sealed class PaymentCardsController : ControllerBase
{
    private readonly IPaymentCardService _cardService;

    public PaymentCardsController(IPaymentCardService cardService)
    {
        _cardService = cardService;
    }

    private (long UserId, string Name) CurrentActor()
    {
        long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
        var name = User.FindFirstValue(ClaimTypes.Name) ?? "Admin";
        return (userId, name);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PaymentCardSummaryDto>>> List(
        [FromQuery] bool includeInactive = false,
        CancellationToken ct = default)
    {
        var allowInactive = includeInactive && User.IsInRole("Admin");
        return Ok(await _cardService.ListCardsAsync(allowInactive, ct));
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<PaymentCardSummaryDto>> Get(long id, CancellationToken ct = default)
    {
        var card = await _cardService.GetCardAsync(id, ct);
        return card == null ? NotFound() : Ok(card);
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<PaymentCardSummaryDto>> Create(
        [FromBody] UpsertPaymentCardRequest request,
        CancellationToken ct = default)
    {
        var (userId, name) = CurrentActor();
        try
        {
            var created = await _cardService.CreateCardAsync(userId, name, request, ct);
            return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{id:long}")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<PaymentCardSummaryDto>> Update(
        long id,
        [FromBody] UpsertPaymentCardRequest request,
        CancellationToken ct = default)
    {
        var (_, name) = CurrentActor();
        try
        {
            var updated = await _cardService.UpdateCardAsync(id, name, request, ct);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:long}/set-default")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<PaymentCardSummaryDto>> SetDefault(long id, CancellationToken ct = default)
    {
        try
        {
            var updated = await _cardService.SetDefaultCardAsync(id, ct);
            return updated == null ? NotFound() : Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{id:long}/deactivate")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Deactivate(long id, CancellationToken ct = default)
    {
        var ok = await _cardService.DeactivateCardAsync(id, ct);
        return ok ? NoContent() : NotFound();
    }
}
