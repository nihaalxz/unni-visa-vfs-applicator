using System;

namespace TexasApplicatorPortal.Domain.Entities;

/// <summary>
/// Admin-managed predefined corporate card profile with AES-GCM encrypted PAN.
/// Security code (CVV/CVC) is never stored or logged.
/// </summary>
public sealed class ApplicatorPaymentCard
{
    public long Id { get; set; }
    public string Label { get; set; } = null!;
    public string CardholderName { get; set; } = null!;

    public byte[] EncryptedCardNumber { get; set; } = null!;
    public byte[] CardNonce { get; set; } = null!;
    public byte[] CardTag { get; set; } = null!;

    public string Last4 { get; set; } = null!;
    public string CardBrand { get; set; } = "Card";
    public string ExpiryMonth { get; set; } = null!;
    public string ExpiryYear { get; set; } = null!;

    public bool IsDefault { get; set; }
    public bool IsActive { get; set; } = true;
    public long? CreatedByUserId { get; set; }
    public string? CreatedBy { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}
