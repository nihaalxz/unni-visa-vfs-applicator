using System;

namespace TexasApplicatorPortal.Domain.Entities;

public static class ApplicatorTargets
{
    public const string BahrainVisa = "BahrainVisa";
    public const string BahrainVisaCheck = "BahrainVisaCheck";
    public const string BahrainVisaPayPrint = "BahrainVisaPayPrint";
    public const string SaudiVfs = "SaudiVfs";
}

public static class ApplicatorBrowserModes
{
    public const string LocalBrowser = "LocalBrowser";
    public const string EmbeddedBrowser = "EmbeddedBrowser";
}

public static class ApplicatorStages
{
    public const string DraftCreated = "DraftCreated";
    public const string OcrVerified = "OcrVerified";
    public const string BrowserRunning = "BrowserRunning";
    public const string WaitingForHumanAction = "WaitingForHumanAction";
    public const string WaitingForFinalReview = "WaitingForFinalReview";
    public const string WaitingForPayment = "WaitingForPayment";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";
}

public sealed class ApplicatorUser
{
    public long Id { get; set; }
    public string Name { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public string Role { get; set; } = "Operator";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
