using System;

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
    public int ScreencastQuality { get; set; } = 48;
    public int ViewportWidth { get; set; } = 960;
    public int ViewportHeight { get; set; } = 640;
    public float DeviceScaleFactor { get; set; } = 1.0f;
    public int IdleTimeoutMinutes { get; set; } = 10;
    public int MaxStreamingFps { get; set; } = 20;
    public int ReducedStreamingFps { get; set; } = 12;
    public int MinStreamingFps { get; set; } = 8;
    public bool AdaptiveStreaming { get; set; } = true;
    public bool EnablePerformanceDiagnostics { get; set; } = false;
    public bool EnableClientFrameFeedback { get; set; } = false;
    public bool DisableGpu { get; set; } = true;
    public bool DisableDevShmUsage { get; set; } = true;
    public int WebSocketSendTimeoutSeconds { get; set; } = 10;
    public int InputQueueCapacity { get; set; } = 64;
    public int MaxIncomingMessageBytes { get; set; } = 65536;
    public int WheelBatchIntervalMs { get; set; } = 16;
    public string BahrainVisaEntryUrl { get; set; } = "https://www.evisa.gov.bh/VISA/visaInput?nav=A0S&A0S=a";
    public string BahrainVisaCheckEntryUrl { get; set; } = "https://www.evisa.gov.bh/VISA/visaInput?nav=E01&E01=e";
    public string BahrainVisaPayPrintEntryUrl { get; set; } = "https://www.evisa.gov.bh/VISA/visaInput?nav=P01&P01=r";
    public string SaudiVfsEntryUrl { get; set; } = "https://connect.tasheer.com/appointment-services/booking-steps";
    public string SaudiVfsDefaultBrowserMode { get; set; } = "LocalBrowser";
    public string BahrainVisaDefaultBrowserMode { get; set; } = "EmbeddedBrowser";
    public string BahrainVisaCheckDefaultBrowserMode { get; set; } = "EmbeddedBrowser";
    public string BahrainVisaPayPrintDefaultBrowserMode { get; set; } = "EmbeddedBrowser";

    public NormalizedBrowserSessionSettings GetNormalized()
    {
        var width = Math.Clamp(ViewportWidth, 640, 2560);
        var height = Math.Clamp(ViewportHeight, 480, 1600);
        var scale = Math.Clamp(DeviceScaleFactor, 1.0f, 3.0f);
        var quality = Math.Clamp(ScreencastQuality, 35, 95);
        var idle = Math.Clamp(IdleTimeoutMinutes, 2, 180);
        var minFps = Math.Clamp(MinStreamingFps, 1, 30);
        var maxFps = Math.Clamp(MaxStreamingFps, minFps, 60);
        var reducedFps = Math.Clamp(ReducedStreamingFps, minFps, maxFps);
        var sendTimeout = Math.Clamp(WebSocketSendTimeoutSeconds, 2, 60);
        var inputCap = Math.Clamp(InputQueueCapacity, 16, 256);
        var maxMsgBytes = Math.Clamp(MaxIncomingMessageBytes, 4096, 262144);
        var wheelMs = Math.Clamp(WheelBatchIntervalMs, 8, 100);

        return new NormalizedBrowserSessionSettings(
            Headless,
            string.IsNullOrWhiteSpace(ExecutablePath) ? null : ExecutablePath.Trim(),
            quality,
            width,
            height,
            scale,
            idle,
            maxFps,
            reducedFps,
            minFps,
            AdaptiveStreaming,
            EnablePerformanceDiagnostics,
            EnableClientFrameFeedback,
            DisableGpu,
            DisableDevShmUsage,
            sendTimeout,
            inputCap,
            maxMsgBytes,
            wheelMs);
    }
}

public sealed record NormalizedBrowserSessionSettings(
    bool Headless,
    string? ExecutablePath,
    int ScreencastQuality,
    int ViewportWidth,
    int ViewportHeight,
    float DeviceScaleFactor,
    int IdleTimeoutMinutes,
    int MaxStreamingFps,
    int ReducedStreamingFps,
    int MinStreamingFps,
    bool AdaptiveStreaming,
    bool EnablePerformanceDiagnostics,
    bool EnableClientFrameFeedback,
    bool DisableGpu,
    bool DisableDevShmUsage,
    int WebSocketSendTimeoutSeconds,
    int InputQueueCapacity,
    int MaxIncomingMessageBytes,
    int WheelBatchIntervalMs
);

public sealed class SalesPortalOptions
{
    public const string SectionName = "SalesPortal";
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public int TimeoutSeconds { get; set; } = 15;
}

public sealed class PaymentCardOptions
{
    public const string SectionName = "PaymentCards";
    public string? EncryptionKey { get; set; }
}
