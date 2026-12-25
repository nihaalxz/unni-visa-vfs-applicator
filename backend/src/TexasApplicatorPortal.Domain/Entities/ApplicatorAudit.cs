using System;

namespace TexasApplicatorPortal.Domain.Entities;

public sealed class ApplicatorStepLog
{
    public long Id { get; set; }
    public long DraftId { get; set; }
    public long? ActorUserId { get; set; }
    public string Stage { get; set; } = null!;
    public string Message { get; set; } = null!;
    public string? Details { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ApplicatorDraft Draft { get; set; } = null!;
}

public sealed class ApplicatorOcrUsageLog
{
    public long Id { get; set; }
    public long? DraftId { get; set; }
    public long UserId { get; set; }
    public string EngineUsed { get; set; } = null!;
    public bool Success { get; set; }
    public string? ErrorSummary { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
