using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Payments;

public sealed class PaymentCardService : IPaymentCardService
{
    private readonly IApplicatorDbContext _db;
    private readonly byte[] _encryptionKey;

    public PaymentCardService(
        IApplicatorDbContext db,
        IOptions<PaymentCardOptions> cardOptions,
        IConfiguration configuration)
    {
        _db = db;
        _encryptionKey = PaymentCardCrypto.ResolveKey(
            cardOptions.Value.EncryptionKey,
            configuration["Jwt:Key"]);
    }

    public async Task<IReadOnlyList<PaymentCardSummaryDto>> ListCardsAsync(bool includeInactive = false, CancellationToken ct = default)
    {
        var query = _db.PaymentCards.AsNoTracking().AsQueryable();
        if (!includeInactive)
            query = query.Where(x => x.IsActive);

        var items = await query
            .OrderByDescending(x => x.IsActive)
            .ThenByDescending(x => x.IsDefault)
            .ThenBy(x => x.Label)
            .ToListAsync(ct);

        return items.Select(ToDto).ToList();
    }

    public async Task<PaymentCardSummaryDto?> GetCardAsync(long id, CancellationToken ct = default)
    {
        var entity = await _db.PaymentCards.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return entity == null ? null : ToDto(entity);
    }

    public async Task<PaymentCardSummaryDto> CreateCardAsync(
        long actorUserId,
        string actorName,
        UpsertPaymentCardRequest request,
        CancellationToken ct = default)
    {
        var label = NormalizeLabel(request.Label);
        var holder = NormalizeCardholderName(request.CardholderName);
        var digits = PaymentCardCrypto.NormalizeCardNumber(request.CardNumber);
        var (month, year) = PaymentCardCrypto.NormalizeExpiry(request.ExpiryMonth, request.ExpiryYear);

        if (request.IsDefault)
            await ClearDefaultsAsync(ct);

        var (ciphertext, nonce, tag) = PaymentCardCrypto.EncryptPan(digits, _encryptionKey);
        var now = DateTime.UtcNow;
        var entity = new ApplicatorPaymentCard
        {
            Label = label,
            CardholderName = holder,
            EncryptedCardNumber = ciphertext,
            CardNonce = nonce,
            CardTag = tag,
            Last4 = digits[^4..],
            CardBrand = PaymentCardCrypto.DetectCardBrand(digits),
            ExpiryMonth = month,
            ExpiryYear = year,
            IsDefault = request.IsDefault,
            IsActive = true,
            CreatedByUserId = actorUserId > 0 ? actorUserId : null,
            CreatedBy = string.IsNullOrWhiteSpace(actorName) ? "Admin" : actorName.Trim(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.PaymentCards.Add(entity);
        await _db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<PaymentCardSummaryDto?> UpdateCardAsync(
        long id,
        string actorName,
        UpsertPaymentCardRequest request,
        CancellationToken ct = default)
    {
        var entity = await _db.PaymentCards.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null)
            return null;

        entity.Label = NormalizeLabel(request.Label);
        entity.CardholderName = NormalizeCardholderName(request.CardholderName);
        var (month, year) = PaymentCardCrypto.NormalizeExpiry(request.ExpiryMonth, request.ExpiryYear);
        entity.ExpiryMonth = month;
        entity.ExpiryYear = year;

        if (!string.IsNullOrWhiteSpace(request.CardNumber))
        {
            var digits = PaymentCardCrypto.NormalizeCardNumber(request.CardNumber);
            var (ciphertext, nonce, tag) = PaymentCardCrypto.EncryptPan(digits, _encryptionKey);
            entity.EncryptedCardNumber = ciphertext;
            entity.CardNonce = nonce;
            entity.CardTag = tag;
            entity.Last4 = digits[^4..];
            entity.CardBrand = PaymentCardCrypto.DetectCardBrand(digits);
        }

        if (request.IsDefault && !entity.IsDefault)
            await ClearDefaultsAsync(ct, excludeId: entity.Id);

        entity.IsDefault = request.IsDefault;
        entity.IsActive = true;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(actorName))
            entity.CreatedBy ??= actorName.Trim();

        await _db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<PaymentCardSummaryDto?> SetDefaultCardAsync(long id, CancellationToken ct = default)
    {
        var entity = await _db.PaymentCards.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null)
            return null;

        if (!entity.IsActive)
            throw new InvalidOperationException("Cannot set an inactive card as default.");

        await ClearDefaultsAsync(ct, excludeId: id);
        entity.IsDefault = true;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<bool> DeactivateCardAsync(long id, CancellationToken ct = default)
    {
        var entity = await _db.PaymentCards.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null)
            return false;

        entity.IsActive = false;
        entity.IsDefault = false;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<DecryptedPaymentCardForAutofill?> GetCardForAutofillAsync(long? cardId = null, CancellationToken ct = default)
    {
        var query = _db.PaymentCards.AsNoTracking().Where(x => x.IsActive);
        ApplicatorPaymentCard? entity = cardId.HasValue
            ? await query.FirstOrDefaultAsync(x => x.Id == cardId.Value, ct)
            : await query.OrderByDescending(x => x.IsDefault).ThenBy(x => x.Id).FirstOrDefaultAsync(ct);

        if (entity == null)
            return null;

        var pan = PaymentCardCrypto.DecryptPan(entity.EncryptedCardNumber, entity.CardNonce, entity.CardTag, _encryptionKey);
        return new DecryptedPaymentCardForAutofill(
            entity.Id,
            entity.Label,
            entity.CardholderName,
            pan,
            entity.ExpiryMonth,
            entity.ExpiryYear,
            PaymentCardCrypto.FormatMaskedNumber(entity.Last4, entity.CardBrand));
    }

    private async Task ClearDefaultsAsync(CancellationToken ct, long? excludeId = null)
    {
        var currentDefaults = await _db.PaymentCards
            .Where(x => x.IsDefault && (!excludeId.HasValue || x.Id != excludeId.Value))
            .ToListAsync(ct);

        foreach (var item in currentDefaults)
        {
            item.IsDefault = false;
            item.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    private static string NormalizeLabel(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0)
            throw new ArgumentException("Card label is required.");
        return text.Length > 100 ? text[..100] : text;
    }

    private static string NormalizeCardholderName(string? raw)
    {
        var text = (raw ?? string.Empty).Trim();
        if (text.Length == 0)
            throw new ArgumentException("Cardholder name is required.");
        return text.Length > 120 ? text[..120] : text;
    }

    private static PaymentCardSummaryDto ToDto(ApplicatorPaymentCard entity) => new(
        entity.Id,
        entity.Label,
        entity.CardholderName,
        PaymentCardCrypto.FormatMaskedNumber(entity.Last4, entity.CardBrand),
        entity.Last4,
        entity.CardBrand,
        entity.ExpiryMonth,
        entity.ExpiryYear,
        entity.IsDefault,
        entity.IsActive,
        entity.CreatedBy,
        entity.CreatedAtUtc,
        entity.UpdatedAtUtc
    );
}
