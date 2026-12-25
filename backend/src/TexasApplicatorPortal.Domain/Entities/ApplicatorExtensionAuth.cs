using System;

namespace TexasApplicatorPortal.Domain.Entities;

public static class ExtensionPairingStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Exchanged = "Exchanged";
    public const string Expired = "Expired";
    public const string Revoked = "Revoked";
}

public sealed class ApplicatorExtensionPairing
{
    public long Id { get; set; }
    public string PairingCodeHash { get; set; } = null!;
    public long DraftId { get; set; }
    public long OperatorUserId { get; set; }
    public string? ExtensionId { get; set; }
    public string Status { get; set; } = ExtensionPairingStatuses.Pending;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public DateTime? ExchangedAtUtc { get; set; }

    public ApplicatorDraft Draft { get; set; } = null!;
    public ApplicatorUser OperatorUser { get; set; } = null!;
}

public sealed class ApplicatorExtensionSession
{
    public long Id { get; set; }
    public string SessionTokenHash { get; set; } = null!;
    public long DraftId { get; set; }
    public long OperatorUserId { get; set; }
    public long? PairingId { get; set; }
    public string? ExtensionId { get; set; }
    public string? DeviceLabel { get; set; }
    public bool IsRevoked { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? LastUsedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }

    public ApplicatorDraft Draft { get; set; } = null!;
    public ApplicatorUser OperatorUser { get; set; } = null!;
}
