namespace TexasApplicatorPortal.Application.Common.Options;

public sealed class DedicatedOcrOptions
{
    public const string SectionName = "DedicatedOcr";
    public GeminiOcrOptions Gemini { get; set; } = new();
    public int DailySoftLimit { get; set; } = 500;
}

public sealed class GeminiOcrOptions
{
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
    public string Model { get; set; } = "gemini-3.5-flash-lite";
    public string ThinkingLevel { get; set; } = "LOW";
    public int TimeoutSeconds { get; set; } = 45;
    public string? ApiKey { get; set; }
}

public sealed class BrowserSessionOptions
{
    public const string SectionName = "ApplicatorBrowser";
    public bool Headless { get; set; } = true;
    public string? ExecutablePath { get; set; }
    public int ScreencastQuality { get; set; } = 92;
    public int ViewportWidth { get; set; } = 1600;
    public int ViewportHeight { get; set; } = 1000;
    public float DeviceScaleFactor { get; set; } = 2.0f;
    public int IdleTimeoutMinutes { get; set; } = 30;
    public string BahrainVisaEntryUrl { get; set; } = "https://www.evisa.gov.bh/VISA/visaInput?nav=A0S&A0S=a";
    public string BahrainVisaCheckEntryUrl { get; set; } = "https://www.evisa.gov.bh/VISA/visaInput?nav=E01&E01=e";
    public string BahrainVisaPayPrintEntryUrl { get; set; } = "https://www.evisa.gov.bh/VISA/visaInput?nav=P01&P01=r";
    public string SaudiVfsEntryUrl { get; set; } = "https://connect.tasheer.com/appointment-services/booking-steps";
    public string SaudiVfsDefaultBrowserMode { get; set; } = "LocalBrowser";
    public string BahrainVisaDefaultBrowserMode { get; set; } = "EmbeddedBrowser";
    public string BahrainVisaCheckDefaultBrowserMode { get; set; } = "EmbeddedBrowser";
    public string BahrainVisaPayPrintDefaultBrowserMode { get; set; } = "EmbeddedBrowser";
}

public sealed class SalesPortalOptions
{
    public const string SectionName = "SalesPortal";
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public int TimeoutSeconds { get; set; } = 15;
}
