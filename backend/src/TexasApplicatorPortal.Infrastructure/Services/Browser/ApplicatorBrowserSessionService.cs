using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Manages per-draft interactive Chromium browser sessions via Playwright + Chrome DevTools Protocol (CDP).
/// Streams live JPEG screencast frames over WebSocket with adaptive WAN pacing, serialized latest-frame delivery,
/// coalesced input scheduling, and optional monotonic performance diagnostics.
/// </summary>
public sealed class ApplicatorBrowserSessionService : IApplicatorBrowserSessionService, IAsyncDisposable
{
    private readonly ConcurrentDictionary<long, ActiveBrowserSession> _sessions = new();
    private readonly ConcurrentDictionary<long, SemaphoreSlim> _draftStartLocks = new();
    private readonly SemaphoreSlim _browserInitLock = new(1, 1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEnumerable<IGuidedTargetAdapter> _adapters;
    private readonly BrowserSessionOptions _rawOptions;
    private readonly NormalizedBrowserSessionSettings _settings;
    private readonly BrowserDiagnosticsTracker _diagnostics;
    private readonly ILogger<ApplicatorBrowserSessionService> _logger;
    private readonly Timer _idleCleanupTimer;

    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public ApplicatorBrowserSessionService(
        IServiceScopeFactory scopeFactory,
        IEnumerable<IGuidedTargetAdapter> adapters,
        IOptions<BrowserSessionOptions> options,
        ILogger<ApplicatorBrowserSessionService> logger)
    {
        _scopeFactory = scopeFactory;
        _adapters = adapters;
        _rawOptions = options.Value;
        _settings = _rawOptions.GetNormalized();
        _diagnostics = new BrowserDiagnosticsTracker(_settings.EnablePerformanceDiagnostics, _settings.MaxStreamingFps);
        _logger = logger;
        _idleCleanupTimer = new Timer(_ => _ = CleanupIdleSessionsAsync(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

        var appVersion = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
            ?? "unknown";

        _logger.LogInformation(
            "ApplicatorBrowser initialized (Version={Version}, Viewport={Width}x{Height}, Scale={Scale}, JpegQuality={Quality}, FpsRange={MinFps}-{ReducedFps}-{MaxFps}, Adaptive={Adaptive}, Diagnostics={Diagnostics}, ClientFeedback={Feedback}, DisableGpu={DisableGpu}, DisableDevShm={DisableDevShm}, IdleMin={IdleMin}, WsSendTimeoutSec={WsTimeout}, InputCap={InputCap}, WheelBatchMs={WheelMs})",
            appVersion,
            _settings.ViewportWidth,
            _settings.ViewportHeight,
            _settings.DeviceScaleFactor,
            _settings.ScreencastQuality,
            _settings.MinStreamingFps,
            _settings.ReducedStreamingFps,
            _settings.MaxStreamingFps,
            _settings.AdaptiveStreaming,
            _settings.EnablePerformanceDiagnostics,
            _settings.EnableClientFrameFeedback,
            _settings.DisableGpu,
            _settings.DisableDevShmUsage,
            _settings.IdleTimeoutMinutes,
            _settings.WebSocketSendTimeoutSeconds,
            _settings.InputQueueCapacity,
            _settings.WheelBatchIntervalMs);
    }

    public bool HasActiveSession(long draftId) => _sessions.ContainsKey(draftId);

    public string? GetActiveUrl(long draftId)
        => _sessions.TryGetValue(draftId, out var session) ? session.CurrentUrl : null;

    public object GetDiagnosticsSnapshot() => _diagnostics.GetSnapshot();

    public async Task<BrowserSessionStatusDto> GetStatusAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        var draft = await LoadAuthorizedDraftAsync(draftId, userId, role, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        if (_sessions.TryGetValue(draftId, out var session))
        {
            var title = await session.SafeGetTitleAsync();
            var barrier = await session.Adapter.DetectCaptchaOrSecurityBarrierAsync(session.Page, ct);
            return new BrowserSessionStatusDto(
                DraftId: draftId,
                IsActive: true,
                Stage: draft.Stage,
                CurrentUrl: session.Page.Url,
                PageTitle: title,
                PauseReason: draft.PauseReason,
                CaptchaOrSecurityDetected: barrier,
                StartedAtUtc: session.StartedAtUtc
            );
        }

        return new BrowserSessionStatusDto(
            DraftId: draftId,
            IsActive: false,
            Stage: draft.Stage,
            CurrentUrl: null,
            PageTitle: null,
            PauseReason: draft.PauseReason,
            CaptchaOrSecurityDetected: false,
            StartedAtUtc: null
        );
    }

    public async Task<StartSessionResponse> StartSessionAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        var initStartTicks = Stopwatch.GetTimestamp();

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicatorDbContext>();

        var draft = await QueryAuthorizedDraft(db, draftId, userId, role, includeChildren: true, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        var adapter = ResolveAdapter(draft.TargetType);

        var startLock = _draftStartLocks.GetOrAdd(draftId, _ => new SemaphoreSlim(1, 1));
        await startLock.WaitAsync(ct);
        ActiveBrowserSession session;
        bool createdNew;

        try
        {
            if (_sessions.TryGetValue(draftId, out var existing))
            {
                existing.Touch();
                return new StartSessionResponse(
                    DraftId: draftId,
                    SessionStatus: "Running",
                    Stage: draft.Stage,
                    CurrentUrl: existing.Page.Url,
                    PauseReason: draft.PauseReason,
                    Message: "Attached to active live browser session."
                );
            }

            var browser = await EnsureBrowserAsync(ct);
            var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                AcceptDownloads = true,
                ViewportSize = new ViewportSize
                {
                    Width = _settings.ViewportWidth,
                    Height = _settings.ViewportHeight
                },
                DeviceScaleFactor = _settings.DeviceScaleFactor,
                Locale = "en-US",
                TimezoneId = "Asia/Bahrain"
            });

            var page = await context.NewPageAsync();
            var cdp = await context.NewCDPSessionAsync(page);

            session = new ActiveBrowserSession(
                draftId,
                adapter,
                context,
                page,
                cdp,
                _settings,
                _diagnostics,
                _logger,
                initStartTicks);

            await session.StartScreencastAsync();
            _sessions[draftId] = session;
            _diagnostics.IncrementSessions();
            createdNew = true;
        }
        finally
        {
            startLock.Release();
        }

        if (createdNew)
        {
            var entryUrl = adapter.GetEntryUrl();
            var navStartTicks = Stopwatch.GetTimestamp();
            try
            {
                await session.Page.GotoAsync(entryUrl, new PageGotoOptions
                {
                    WaitUntil = WaitUntilState.DOMContentLoaded,
                    Timeout = 45000
                });
                _diagnostics.RecordNavigationMs(BrowserDiagnosticsTracker.ElapsedMs(navStartTicks, Stopwatch.GetTimestamp()));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Navigation to {Url} timed out or partially loaded for draft {DraftId}", entryUrl, draftId);
            }
        }

        var stepLogMessage = $"Started live browser session at {session.Page.Url}";
        if (string.Equals(draft.TargetType, ApplicatorTargets.BahrainVisaPayPrint, StringComparison.OrdinalIgnoreCase) &&
            draft.Applicants.Count > 0)
        {
            try
            {
                var autoOutcome = await adapter.TryFillCurrentStepAsync(session.Page, draft, ct);
                draft.Stage = autoOutcome.NextStage;
                draft.PauseReason = autoOutcome.PauseReason;
                stepLogMessage = autoOutcome.LogMessage;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Initial Pay & Print prefill skipped for draft {DraftId}", draftId);
                var barrier = await adapter.DetectCaptchaOrSecurityBarrierAsync(session.Page, ct);
                draft.Stage = barrier ? ApplicatorStages.WaitingForHumanAction : ApplicatorStages.BrowserRunning;
                draft.PauseReason = barrier
                    ? "Security / CAPTCHA gate appeared on portal entry. Solve it directly in the live window below."
                    : "Live session open. Click Guided Fill to prefill details.";
            }
        }
        else
        {
            var barrier = await adapter.DetectCaptchaOrSecurityBarrierAsync(session.Page, ct);
            draft.Stage = barrier ? ApplicatorStages.WaitingForHumanAction : ApplicatorStages.BrowserRunning;
            draft.PauseReason = barrier
                ? "Security / CAPTCHA gate appeared on portal entry. Solve it directly in the live window below."
                : "Live session open. Navigate to the form step and click Guided Fill, or interact directly.";
        }
        draft.UpdatedAtUtc = DateTime.UtcNow;

        db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draft.Id,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = stepLogMessage,
            CreatedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
        _diagnostics.RecordSessionInitMs(BrowserDiagnosticsTracker.ElapsedMs(initStartTicks, Stopwatch.GetTimestamp()));
        await session.BroadcastStatusAsync(draft.Stage, draft.PauseReason);

        return new StartSessionResponse(
            DraftId: draft.Id,
            SessionStatus: "Running",
            Stage: draft.Stage,
            CurrentUrl: session.Page.Url,
            PauseReason: draft.PauseReason,
            Message: "Live browser session started."
        );
    }

    public async Task<StartSessionResponse> ExecuteGuidedStepAsync(
        long draftId,
        long userId,
        string role,
        BrowserStepActionRequest request,
        CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicatorDbContext>();

        var draft = await QueryAuthorizedDraft(db, draftId, userId, role, includeChildren: true, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        if (draft.Stage == ApplicatorStages.Completed)
            throw new InvalidOperationException("Application is already marked Completed.");
        if (draft.Stage == ApplicatorStages.Cancelled)
            throw new InvalidOperationException("Cannot modify a Cancelled application.");

        var action = (request.Action ?? string.Empty).Trim();
        _sessions.TryGetValue(draftId, out var session);
        session?.Touch();

        var currentUrl = session?.Page.Url;
        var nextStage = draft.Stage;
        var pauseReason = draft.PauseReason;
        var logMessage = $"Operator action: {action}";

        switch (action)
        {
            case "AutoFill":
                if (session == null)
                    throw new InvalidOperationException("No active browser session. Start the live browser first.");

                var outcome = await session.Adapter.TryFillCurrentStepAsync(session.Page, draft, ct);
                nextStage = outcome.NextStage;
                currentUrl = outcome.CurrentUrl ?? session.Page.Url;
                pauseReason = outcome.PauseReason;
                logMessage = outcome.LogMessage;
                break;

            case "PauseForHuman":
                nextStage = ApplicatorStages.WaitingForHumanAction;
                pauseReason = string.IsNullOrWhiteSpace(request.PauseReason)
                    ? "Paused by operator for manual CAPTCHA / OTP / detail entry."
                    : request.PauseReason.Trim();
                logMessage = pauseReason;
                break;

            case "MarkFinalReview":
                nextStage = ApplicatorStages.WaitingForFinalReview;
                pauseReason = string.IsNullOrWhiteSpace(request.PauseReason)
                    ? "Ready for final human review before submitting."
                    : request.PauseReason.Trim();
                logMessage = "Marked for final human review.";
                break;

            case "MarkPayment":
                nextStage = ApplicatorStages.WaitingForPayment;
                pauseReason = string.IsNullOrWhiteSpace(request.PauseReason)
                    ? "Waiting for manual fee payment (operator-reported; not independently verified)."
                    : request.PauseReason.Trim();
                logMessage = "Marked as Waiting For Payment (operator-reported).";
                break;

            case "Complete":
                nextStage = ApplicatorStages.Completed;
                pauseReason = null;
                draft.CompletedAtUtc = DateTime.UtcNow;
                if (!string.IsNullOrWhiteSpace(request.ExternalReferenceNo))
                {
                    var trimmedRef = request.ExternalReferenceNo.Trim();
                    draft.ExternalReferenceNo = trimmedRef.Length > 120 ? trimmedRef[..120] : trimmedRef;
                }
                logMessage = string.IsNullOrWhiteSpace(draft.ExternalReferenceNo)
                    ? "Application marked Completed by operator."
                    : $"Application marked Completed (Ref: {draft.ExternalReferenceNo}).";
                break;

            case "Cancel":
                nextStage = ApplicatorStages.Cancelled;
                pauseReason = "Application cancelled by operator.";
                logMessage = "Application cancelled by operator.";
                break;

            default:
                throw new ArgumentException($"Unsupported step action: '{action}'.");
        }

        draft.Stage = nextStage;
        draft.PauseReason = pauseReason;
        draft.UpdatedAtUtc = DateTime.UtcNow;

        db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draft.Id,
            ActorUserId = userId,
            Stage = nextStage,
            Message = logMessage,
            Details = currentUrl,
            CreatedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);

        if (session != null)
            await session.BroadcastStatusAsync(nextStage, pauseReason);

        return new StartSessionResponse(
            DraftId: draft.Id,
            SessionStatus: session != null ? "Running" : "Stopped",
            Stage: nextStage,
            CurrentUrl: currentUrl,
            PauseReason: pauseReason,
            Message: logMessage
        );
    }

    public async Task<FillPaymentCardResponse> FillPaymentCardAsync(
        long draftId,
        long userId,
        string role,
        long? cardId = null,
        CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicatorDbContext>();
        var cardService = scope.ServiceProvider.GetRequiredService<IPaymentCardService>();

        var draft = await QueryAuthorizedDraft(db, draftId, userId, role, includeChildren: false, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        if (!_sessions.TryGetValue(draftId, out var session))
            throw new InvalidOperationException("No active live browser session. Open the live browser first.");

        session.Touch();

        var card = await cardService.GetCardForAutofillAsync(cardId, ct)
                   ?? throw new KeyNotFoundException("No active predefined corporate card found. Ask an Admin to add a card profile first.");

        var result = await PaymentFormAutofillHelper.FillAsync(session.Page, card, ct);
        if (result.FilledFields.Count == 0)
            throw new InvalidOperationException("No payment card inputs detected on the active page. Navigate to the card payment screen and try again.");

        var message = $"Filled '{card.Label}' ({card.MaskedCardNumber}) into {string.Join(", ", result.FilledFields)}. Enter Security Code (CVV) and click Pay manually.";
        draft.Stage = ApplicatorStages.WaitingForPayment;
        draft.PauseReason = message;
        draft.UpdatedAtUtc = DateTime.UtcNow;

        db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draft.Id,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = $"Autofilled corporate card '{card.Label}' ({card.MaskedCardNumber}) fields: {string.Join(", ", result.FilledFields)}.",
            Details = session.Page.Url,
            CreatedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
        await session.BroadcastStatusAsync(draft.Stage, draft.PauseReason);

        return new FillPaymentCardResponse(
            DraftId: draft.Id,
            CardId: card.Id,
            CardLabel: card.Label,
            MaskedCardNumber: card.MaskedCardNumber,
            FilledFieldCount: result.FilledFields.Count,
            FilledFields: result.FilledFields,
            Message: message
        );
    }

    public async Task CloseSessionAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        var draft = await LoadAuthorizedDraftAsync(draftId, userId, role, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");
        _ = draft;

        if (_sessions.TryRemove(draftId, out var session))
        {
            _diagnostics.DecrementSessions();
            await session.DisposeAsync();
        }
    }

    public async Task<BrowserSessionPdfResult> CapturePdfAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        var draft = await LoadAuthorizedDraftAsync(draftId, userId, role, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        if (!_sessions.TryGetValue(draftId, out var session))
            throw new InvalidOperationException("No active live browser session. Open the live browser first.");

        session.Touch();
        return await session.CapturePdfAsync(draft.ReferenceCode, ct);
    }

    public async Task AttachWebSocketAsync(long draftId, long userId, string role, WebSocket socket, CancellationToken ct)
    {
        ApplicatorDraft? draft;
        try
        {
            draft = await LoadAuthorizedDraftAsync(draftId, userId, role, ct);
        }
        catch (UnauthorizedAccessException)
        {
            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Unauthorized draft", ct);
            return;
        }

        if (draft == null)
        {
            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Draft not found", ct);
            return;
        }

        if (!_sessions.TryGetValue(draftId, out var session))
        {
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Session not running", ct);
            return;
        }

        await session.HandleWebSocketClientAsync(socket, ct);
    }

    private IGuidedTargetAdapter ResolveAdapter(string targetType)
    {
        return _adapters.FirstOrDefault(a => string.Equals(a.TargetType, targetType, StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException($"No guided adapter configured for '{targetType}'.");
    }

    private async Task<IBrowser> EnsureBrowserAsync(CancellationToken ct)
    {
        if (_browser != null && _browser.IsConnected)
            return _browser;

        await _browserInitLock.WaitAsync(ct);
        try
        {
            if (_browser != null && _browser.IsConnected)
                return _browser;

            _playwright ??= await Playwright.CreateAsync();

            var args = new List<string>
            {
                "--no-sandbox",
                "--disable-smooth-scrolling",
                "--blink-settings=prefersReducedMotion=1",
                "--disable-background-timer-throttling",
                "--disable-backgrounding-occluded-windows",
                "--disable-renderer-backgrounding",
                "--high-dpi-support=1",
                $"--window-size={_settings.ViewportWidth},{_settings.ViewportHeight}"
            };

            if (_settings.DisableDevShmUsage)
                args.Add("--disable-dev-shm-usage");
            if (_settings.DisableGpu)
                args.Add("--disable-gpu");

            var launchOptions = new BrowserTypeLaunchOptions
            {
                Headless = _settings.Headless,
                Args = args
            };

            if (!string.IsNullOrWhiteSpace(_settings.ExecutablePath))
                launchOptions.ExecutablePath = _settings.ExecutablePath;

            _browser = await _playwright.Chromium.LaunchAsync(launchOptions);
            return _browser;
        }
        finally
        {
            _browserInitLock.Release();
        }
    }

    private async Task<ApplicatorDraft?> LoadAuthorizedDraftAsync(long draftId, long userId, string role, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicatorDbContext>();
        return await QueryAuthorizedDraft(db, draftId, userId, role, includeChildren: false, ct);
    }

    private static async Task<ApplicatorDraft?> QueryAuthorizedDraft(
        IApplicatorDbContext db,
        long draftId,
        long userId,
        string role,
        bool includeChildren,
        CancellationToken ct)
    {
        IQueryable<ApplicatorDraft> query = db.Drafts;
        if (includeChildren)
        {
            query = query
                .Include(d => d.Applicants.OrderBy(a => a.SortOrder))
                .Include(d => d.StepLogs);
        }

        var draft = await query.FirstOrDefaultAsync(d => d.Id == draftId, ct);
        if (draft == null)
            return null;

        if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) && draft.OperatorUserId != userId)
            throw new UnauthorizedAccessException("You do not have access to this applicator draft.");

        return draft;
    }

    private async Task CleanupIdleSessionsAsync()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-_settings.IdleTimeoutMinutes);
        foreach (var kv in _sessions)
        {
            if (kv.Value.LastActivityUtc < cutoff && _sessions.TryRemove(kv.Key, out var stale))
            {
                _diagnostics.DecrementSessions();
                _logger.LogInformation("Closing idle applicator browser session for draft {DraftId}", kv.Key);
                await stale.DisposeAsync();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _idleCleanupTimer.DisposeAsync();

        foreach (var key in _sessions.Keys.ToList())
        {
            if (_sessions.TryRemove(key, out var s))
            {
                _diagnostics.DecrementSessions();
                await s.DisposeAsync();
            }
        }

        foreach (var k in _draftStartLocks.Keys.ToList())
        {
            if (_draftStartLocks.TryRemove(k, out var l))
                l.Dispose();
        }

        if (_browser != null)
            await _browser.CloseAsync();
        _playwright?.Dispose();
        _browserInitLock.Dispose();
    }

    private sealed class ClientConnection : IDisposable
    {
        private readonly WebSocket _socket;
        private readonly SemaphoreSlim _sendLock = new(1, 1);
        private readonly int _sendTimeoutSeconds;
        private readonly AdaptiveFramePacer _framePacer;
        private readonly BrowserDiagnosticsTracker _diagnostics;
        private readonly bool _feedbackCapable;

        private (uint Seq, byte[] Bytes)? _pendingBinary;
        private int _binaryPumpActive;
        private long _lastAckedSeq;
        private long _lastSentSeq;
        private bool _useFrameHeader;
        private int _disposed;

        public ClientConnection(
            WebSocket socket,
            int sendTimeoutSeconds,
            AdaptiveFramePacer framePacer,
            BrowserDiagnosticsTracker diagnostics,
            bool feedbackCapable)
        {
            _socket = socket;
            _sendTimeoutSeconds = sendTimeoutSeconds;
            _framePacer = framePacer;
            _diagnostics = diagnostics;
            _feedbackCapable = feedbackCapable;
        }

        public bool IsOpen => Volatile.Read(ref _disposed) == 0 && _socket.State == WebSocketState.Open;

        public bool NegotiateFrameHeader(bool clientSupportsHeader)
        {
            var prev = _useFrameHeader;
            _useFrameHeader = _feedbackCapable && clientSupportsHeader;
            return _useFrameHeader && !prev;
        }

        public void RecordClientAck(uint seq)
        {
            var current = Interlocked.Read(ref _lastAckedSeq);
            if (seq > current)
            {
                Interlocked.Exchange(ref _lastAckedSeq, seq);
                var sent = Interlocked.Read(ref _lastSentSeq);
                _diagnostics.UpdateClientInFlight((int)Math.Max(0, sent - seq));
            }
        }

        public async Task SendTextAsync(byte[] bytes, CancellationToken ct)
        {
            if (!IsOpen) return;
            await _sendLock.WaitAsync(ct);
            try
            {
                if (!IsOpen) return;
                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(_sendTimeoutSeconds));
                await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, timeoutCts.Token);
            }
            finally
            {
                _sendLock.Release();
            }
        }

        public bool EnqueueBinary(uint seq, byte[] jpegBytes, Action onDisconnect)
        {
            if (!IsOpen)
            {
                onDisconnect();
                return false;
            }

            lock (_sendLock)
            {
                var replaced = _pendingBinary.HasValue;
                _pendingBinary = (seq, jpegBytes);
                if (replaced)
                    _diagnostics.RecordFrameReplacedOrDropped();

                if (Interlocked.CompareExchange(ref _binaryPumpActive, 1, 0) == 0)
                {
                    _ = DrainBinaryAsync(onDisconnect);
                }

                return replaced;
            }
        }

        private async Task DrainBinaryAsync(Action onDisconnect)
        {
            try
            {
                while (true)
                {
                    (uint Seq, byte[] Bytes)? next;
                    var hadReplacement = false;

                    lock (_sendLock)
                    {
                        next = _pendingBinary;
                        _pendingBinary = null;
                    }

                    if (!next.HasValue)
                        break;

                    if (!IsOpen)
                    {
                        onDisconnect();
                        break;
                    }

                    var payload = _useFrameHeader
                        ? ClientFrameFeedbackProtocol.WrapWithHeader(next.Value.Seq, next.Value.Bytes)
                        : next.Value.Bytes;

                    var sendStartTicks = Stopwatch.GetTimestamp();
                    await _sendLock.WaitAsync();
                    try
                    {
                        if (!IsOpen)
                        {
                            onDisconnect();
                            break;
                        }

                        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(_sendTimeoutSeconds));
                        await _socket.SendAsync(payload, WebSocketMessageType.Binary, true, timeoutCts.Token);
                    }
                    finally
                    {
                        _sendLock.Release();
                    }

                    var sendDurationMs = BrowserDiagnosticsTracker.ElapsedMs(sendStartTicks, Stopwatch.GetTimestamp());
                    _diagnostics.RecordWsSendMs(sendDurationMs);

                    Interlocked.Exchange(ref _lastSentSeq, next.Value.Seq);
                    var acked = Interlocked.Read(ref _lastAckedSeq);
                    var inFlight = (int)Math.Max(0, next.Value.Seq - acked);
                    _diagnostics.UpdateClientInFlight(inFlight);

                    lock (_sendLock)
                    {
                        hadReplacement = _pendingBinary.HasValue;
                    }

                    var nextFps = _framePacer.RecordSendObservation(sendDurationMs, hadReplacement, inFlight);
                    _diagnostics.UpdateTargetFps(nextFps);
                }
            }
            catch
            {
                onDisconnect();
            }
            finally
            {
                Interlocked.Exchange(ref _binaryPumpActive, 0);
                var hasMore = false;
                lock (_sendLock)
                {
                    hasMore = _pendingBinary.HasValue;
                }
                if (hasMore && IsOpen &&
                    Interlocked.CompareExchange(ref _binaryPumpActive, 1, 0) == 0)
                {
                    _ = DrainBinaryAsync(onDisconnect);
                }
            }
        }

        public async Task CloseSafeAsync(string reason)
        {
            if (Volatile.Read(ref _disposed) == 1) return;
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                if (_socket.State == WebSocketState.CloseReceived)
                {
                    await _socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, reason, cts.Token);
                }
                else if (_socket.State == WebSocketState.Open)
                {
                    await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, reason, cts.Token);
                }
            }
            catch
            {
                /* ignore close race */
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;
            _sendLock.Dispose();
        }
    }

    private sealed class ActiveBrowserSession : IAsyncDisposable
    {
        private readonly ConcurrentDictionary<Guid, ClientConnection> _sockets = new();
        private readonly NormalizedBrowserSessionSettings _settings;
        private readonly BrowserDiagnosticsTracker _diagnostics;
        private readonly AdaptiveFramePacer _framePacer;
        private readonly InputCommandCoalescer _inputQueue;
        private readonly CancellationTokenSource _sessionCts = new();
        private readonly ILogger _logger;
        private readonly Task _inputWorkerTask;
        private readonly object _frameStateLock = new();

        private byte[]? _lastFrame;
        private string? _deferredBase64;
        private int _deferredGeneration;
        private Timer? _deferredFlushTimer;
        private int _frameGeneration;
        private int _frameSeqStorage;
        private long _firstFrameStartTicks;
        private int _firstFrameRecorded;
        private int _disposed;

        private IElementHandle? _activeSelectHandle;
        private IFrame? _activeSelectFrame;
        private byte[]? _latestDownloadBytes;
        private string? _latestDownloadFileName;
        private DateTime? _latestDownloadCapturedAtUtc;

        public long DraftId { get; }
        public IGuidedTargetAdapter Adapter { get; }
        public IBrowserContext Context { get; }
        public IPage Page { get; private set; }
        public ICDPSession Cdp { get; private set; }
        public DateTime StartedAtUtc { get; } = DateTime.UtcNow;
        public DateTime LastActivityUtc { get; private set; } = DateTime.UtcNow;
        public string CurrentUrl => Page.Url;

        public ActiveBrowserSession(
            long draftId,
            IGuidedTargetAdapter adapter,
            IBrowserContext context,
            IPage page,
            ICDPSession cdp,
            NormalizedBrowserSessionSettings settings,
            BrowserDiagnosticsTracker diagnostics,
            ILogger logger,
            long initStartTicks)
        {
            DraftId = draftId;
            Adapter = adapter;
            Context = context;
            Page = page;
            Cdp = cdp;
            _settings = settings;
            _diagnostics = diagnostics;
            _framePacer = new AdaptiveFramePacer(settings);
            _inputQueue = new InputCommandCoalescer(settings.InputQueueCapacity);
            _logger = logger;
            _firstFrameStartTicks = initStartTicks;

            AttachPageHooks(page);
            Context.Page += (_, newPage) => _ = HandlePopupPageAsync(newPage);
            _inputWorkerTask = Task.Run(() => RunInputWorkerAsync(_sessionCts.Token));
        }

        private void AttachPageHooks(IPage targetPage)
        {
            targetPage.Download += async (_, download) =>
            {
                try
                {
                    await using var stream = await download.CreateReadStreamAsync();
                    if (stream == null) return;
                    using var ms = new MemoryStream();
                    await stream.CopyToAsync(ms);
                    var bytes = ms.ToArray();
                    if (bytes.Length > 0 && bytes.Length <= 25 * 1024 * 1024)
                    {
                        _latestDownloadBytes = bytes;
                        _latestDownloadFileName = download.SuggestedFilename;
                        _latestDownloadCapturedAtUtc = DateTime.UtcNow;
                        _logger.LogInformation("Captured browser download '{FileName}' ({Size} bytes) for draft {DraftId}",
                            download.SuggestedFilename, bytes.Length, DraftId);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Download capture warning for draft {DraftId}", DraftId);
                }
            };
        }

        private async Task HandlePopupPageAsync(IPage popupPage)
        {
            if (Volatile.Read(ref _disposed) == 1) return;
            try
            {
                AttachPageHooks(popupPage);
                await popupPage.WaitForLoadStateAsync(LoadState.DOMContentLoaded, new PageWaitForLoadStateOptions { Timeout = 15000 });
                var oldCdp = Cdp;
                var newCdp = await Context.NewCDPSessionAsync(popupPage);
                try { await oldCdp.SendAsync("Page.stopScreencast"); } catch { }
                try { await oldCdp.DisposeAsync(); } catch { }

                Page = popupPage;
                Cdp = newCdp;
                InvalidateStaleFrames();
                await StartScreencastAsync();
                await BroadcastStatusAsync(ApplicatorStages.WaitingForHumanAction, "Opened printable/popup tab in live browser.");
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Popup page switch skipped for draft {DraftId}", DraftId);
            }
        }

        private void InvalidateStaleFrames()
        {
            lock (_frameStateLock)
            {
                _frameGeneration++;
                _lastFrame = null;
                _deferredBase64 = null;
                _deferredFlushTimer?.Dispose();
                _deferredFlushTimer = null;
            }
        }

        public async Task<BrowserSessionPdfResult> CapturePdfAsync(string referenceCode, CancellationToken ct)
        {
            if (_latestDownloadBytes is { Length: > 0 } &&
                _latestDownloadCapturedAtUtc.HasValue &&
                DateTime.UtcNow - _latestDownloadCapturedAtUtc.Value <= TimeSpan.FromMinutes(10))
            {
                var safeName = Path.GetFileName(_latestDownloadFileName ?? $"{referenceCode}-visa.pdf");
                var isPdf = safeName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
                return new BrowserSessionPdfResult(
                    _latestDownloadBytes,
                    isPdf ? "application/pdf" : "application/octet-stream",
                    safeName,
                    "Download");
            }

            if (!_settings.Headless)
                throw new InvalidOperationException("PDF page printing is supported in headless embedded browser mode. Use browser print directly in headed mode.");

            var pdfBytes = await Page.PdfAsync(new PagePdfOptions
            {
                Format = "A4",
                PrintBackground = true,
                PreferCSSPageSize = true
            });
            return new BrowserSessionPdfResult(pdfBytes, "application/pdf", $"{referenceCode}-bahrain-visa.pdf", "PagePrintPdf");
        }

        public void Touch() => LastActivityUtc = DateTime.UtcNow;

        public async Task StartScreencastAsync()
        {
            var targetCdp = Cdp;
            var expectedGeneration = Volatile.Read(ref _frameGeneration);

            targetCdp.Event("Page.screencastFrame").OnEvent += async (_, payload) =>
            {
                if (Volatile.Read(ref _disposed) == 1 || !payload.HasValue)
                    return;

                try
                {
                    var sessionId = payload.Value.GetProperty("sessionId").GetInt32();
                    var ackStart = Stopwatch.GetTimestamp();
                    await targetCdp.SendAsync("Page.screencastFrameAck", new Dictionary<string, object>
                    {
                        ["sessionId"] = sessionId
                    });
                    _diagnostics.RecordCdpAckMs(BrowserDiagnosticsTracker.ElapsedMs(ackStart, Stopwatch.GetTimestamp()));

                    if (Volatile.Read(ref _disposed) == 1 ||
                        Volatile.Read(ref _frameGeneration) != expectedGeneration ||
                        !ReferenceEquals(targetCdp, Cdp))
                    {
                        return;
                    }

                    var data = payload.Value.GetProperty("data").GetString();
                    if (string.IsNullOrEmpty(data))
                        return;

                    _diagnostics.RecordCdpFrameReceived();

                    if (Interlocked.CompareExchange(ref _firstFrameRecorded, 1, 0) == 0)
                    {
                        _diagnostics.RecordTimeToFirstFrameMs(
                            BrowserDiagnosticsTracker.ElapsedMs(_firstFrameStartTicks, Stopwatch.GetTimestamp()));
                    }

                    HandleScreencastFrameData(data, expectedGeneration);
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Screencast frame ack/broadcast warning for draft {DraftId}", DraftId);
                }
            };

            await targetCdp.SendAsync("Page.enable");
            await targetCdp.SendAsync("Page.startScreencast", new Dictionary<string, object>
            {
                ["format"] = "jpeg",
                ["quality"] = _settings.ScreencastQuality,
                ["maxWidth"] = (int)Math.Round(_settings.ViewportWidth * _settings.DeviceScaleFactor),
                ["maxHeight"] = (int)Math.Round(_settings.ViewportHeight * _settings.DeviceScaleFactor),
                ["everyNthFrame"] = 1
            });
        }

        private void HandleScreencastFrameData(string base64Data, int generation)
        {
            var decision = _framePacer.EvaluateIncomingFrame();
            if (decision.Kind == FramePaceDecisionKind.SendNow)
            {
                lock (_frameStateLock)
                {
                    if (Volatile.Read(ref _frameGeneration) != generation)
                        return;
                    _deferredBase64 = null;
                    _deferredFlushTimer?.Dispose();
                    _deferredFlushTimer = null;
                }

                DecodeAndBroadcast(base64Data, generation);
                return;
            }

            lock (_frameStateLock)
            {
                if (Volatile.Read(ref _disposed) == 1 || Volatile.Read(ref _frameGeneration) != generation)
                    return;

                if (_deferredBase64 != null)
                {
                    // Skip Base64 decoding on superseded intermediate frames.
                    _diagnostics.RecordFrameReplacedOrDropped();
                }

                _deferredBase64 = base64Data;
                _deferredGeneration = generation;

                _deferredFlushTimer ??= new Timer(_ => FlushDeferredFrame(), null, decision.DeferDelayMs, Timeout.Infinite);
            }
        }

        private void FlushDeferredFrame()
        {
            string? pending;
            int generation;

            lock (_frameStateLock)
            {
                _deferredFlushTimer?.Dispose();
                _deferredFlushTimer = null;
                pending = _deferredBase64;
                generation = _deferredGeneration;
                _deferredBase64 = null;
            }

            if (string.IsNullOrEmpty(pending) ||
                Volatile.Read(ref _disposed) == 1 ||
                Volatile.Read(ref _frameGeneration) != generation)
            {
                return;
            }

            _framePacer.MarkFrameDispatched();
            DecodeAndBroadcast(pending, generation);
        }

        private void DecodeAndBroadcast(string base64Data, int generation)
        {
            var decodeStart = Stopwatch.GetTimestamp();
            var bytes = Convert.FromBase64String(base64Data);
            _diagnostics.RecordBase64DecodeMs(BrowserDiagnosticsTracker.ElapsedMs(decodeStart, Stopwatch.GetTimestamp()));

            lock (_frameStateLock)
            {
                if (Volatile.Read(ref _frameGeneration) != generation)
                    return;
                _lastFrame = bytes;
            }

            var seq = (uint)Interlocked.Increment(ref _frameSeqStorage);
            _diagnostics.RecordFrameSent(bytes.Length);

            foreach (var (id, conn) in _sockets)
            {
                conn.EnqueueBinary(seq, bytes, () => RemoveClient(id));
            }
        }

        private void RemoveClient(Guid clientId)
        {
            if (_sockets.TryRemove(clientId, out var removed))
            {
                _diagnostics.DecrementWsClients();
                removed.Dispose();
            }
        }

        public async Task<string?> SafeGetTitleAsync()
        {
            try { return await Page.TitleAsync(); }
            catch { return null; }
        }

        public async Task BroadcastStatusAsync(string stage, string? pauseReason)
        {
            var msg = JsonSerializer.Serialize(new
            {
                type = "status",
                stage,
                url = Page.Url,
                pauseReason
            });
            var bytes = Encoding.UTF8.GetBytes(msg);
            foreach (var (id, conn) in _sockets)
            {
                if (!conn.IsOpen)
                {
                    RemoveClient(id);
                    continue;
                }
                try
                {
                    await conn.SendTextAsync(bytes, CancellationToken.None);
                }
                catch
                {
                    RemoveClient(id);
                }
            }
        }

        public async Task HandleWebSocketClientAsync(WebSocket socket, CancellationToken ct)
        {
            var clientId = Guid.NewGuid();
            var conn = new ClientConnection(
                socket,
                _settings.WebSocketSendTimeoutSeconds,
                _framePacer,
                _diagnostics,
                _settings.EnableClientFrameFeedback);

            _sockets[clientId] = conn;
            _diagnostics.IncrementWsClients();

            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, _sessionCts.Token);

            try
            {
                var metaMsg = JsonSerializer.Serialize(new
                {
                    type = "meta",
                    width = _settings.ViewportWidth,
                    height = _settings.ViewportHeight,
                    url = Page.Url,
                    clientFrameFeedback = _settings.EnableClientFrameFeedback,
                    diagnosticsEnabled = _settings.EnablePerformanceDiagnostics,
                    wheelBatchMs = _settings.WheelBatchIntervalMs
                });
                await conn.SendTextAsync(Encoding.UTF8.GetBytes(metaMsg), linkedCts.Token);

                byte[]? initialFrame;
                lock (_frameStateLock)
                {
                    initialFrame = _lastFrame;
                }

                if (initialFrame != null)
                {
                    var seq = (uint)Interlocked.Increment(ref _frameSeqStorage);
                    conn.EnqueueBinary(seq, initialFrame, () => RemoveClient(clientId));
                }

                var receiveBuffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
                try
                {
                    using var messageStream = new MemoryStream();
                    while (socket.State == WebSocketState.Open && !linkedCts.Token.IsCancellationRequested)
                    {
                        messageStream.SetLength(0);
                        WebSocketReceiveResult result;
                        do
                        {
                            result = await socket.ReceiveAsync(receiveBuffer, linkedCts.Token);
                            if (result.MessageType == WebSocketMessageType.Close)
                                return;

                            if (messageStream.Length + result.Count > _settings.MaxIncomingMessageBytes)
                            {
                                _logger.LogWarning("Rejected oversized WebSocket message for draft {DraftId}", DraftId);
                                await conn.CloseSafeAsync("Message too large");
                                return;
                            }

                            if (result.Count > 0)
                                messageStream.Write(receiveBuffer, 0, result.Count);
                        }
                        while (!result.EndOfMessage);

                        if (result.MessageType == WebSocketMessageType.Text && messageStream.Length > 0)
                        {
                            var json = Encoding.UTF8.GetString(messageStream.GetBuffer(), 0, (int)messageStream.Length);
                            await HandleIncomingControlOrInputAsync(clientId, conn, json, linkedCts.Token);
                        }
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(receiveBuffer);
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            finally
            {
                try { await conn.CloseSafeAsync("Closed"); } catch { /* ignore */ }
                RemoveClient(clientId);
            }
        }

        private async Task HandleIncomingControlOrInputAsync(
            Guid clientId,
            ClientConnection conn,
            string json,
            CancellationToken ct)
        {
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(json);
            }
            catch
            {
                return;
            }

            using (doc)
            {
                var root = doc.RootElement;
                if (!root.TryGetProperty("type", out var typeEl))
                    return;

                var type = typeEl.GetString();
                if (string.IsNullOrWhiteSpace(type))
                    return;

                // Control/telemetry messages bypass input worker and never reset idle activity.
                if (type == "ping")
                {
                    var idVal = root.TryGetProperty("id", out var idEl) ? idEl.Clone() : default;
                    var pongPayload = idVal.ValueKind != JsonValueKind.Undefined
                        ? JsonSerializer.SerializeToUtf8Bytes(new { type = "pong", id = idVal })
                        : Encoding.UTF8.GetBytes("{\"type\":\"pong\"}");
                    await conn.SendTextAsync(pongPayload, ct);
                    return;
                }

                if (type == "hello")
                {
                    var supportsHeader = root.TryGetProperty("supportsFrameHeader", out var sh) && sh.ValueKind == JsonValueKind.True;
                    if (conn.NegotiateFrameHeader(supportsHeader))
                    {
                        byte[]? frameSnapshot;
                        lock (_frameStateLock)
                        {
                            frameSnapshot = _lastFrame;
                        }
                        if (frameSnapshot != null)
                        {
                            var seq = (uint)Interlocked.Increment(ref _frameSeqStorage);
                            conn.EnqueueBinary(seq, frameSnapshot, () => RemoveClient(clientId));
                        }
                    }
                    return;
                }

                if (type == "frame_ack")
                {
                    if (root.TryGetProperty("seq", out var seqEl) && seqEl.TryGetUInt32(out var ackSeq))
                        conn.RecordClientAck(ackSeq);
                    return;
                }

                Touch();

                var cmdId = root.TryGetProperty("id", out var cmdIdEl) && cmdIdEl.ValueKind == JsonValueKind.String
                    ? cmdIdEl.GetString()
                    : null;

                var kind = type switch
                {
                    "mousemove" => BrowserInputKind.MouseMove,
                    "wheel" => BrowserInputKind.Wheel,
                    "navigate" or "back" or "reload" => BrowserInputKind.Navigation,
                    _ => BrowserInputKind.OrderedAction
                };

                var cmd = new QueuedInputCommand(
                    Type: type,
                    Kind: kind,
                    X: root.TryGetProperty("x", out var xEl) ? xEl.GetSingle() : 0f,
                    Y: root.TryGetProperty("y", out var yEl) ? yEl.GetSingle() : 0f,
                    Button: ParseCdpMouseButton(root),
                    DeltaX: root.TryGetProperty("deltaX", out var dxEl) ? dxEl.GetSingle() : 0f,
                    DeltaY: root.TryGetProperty("deltaY", out var dyEl) ? dyEl.GetSingle() : 0f,
                    Text: root.TryGetProperty("text", out var txtEl) ? txtEl.GetString() : null,
                    Key: root.TryGetProperty("key", out var keyEl) ? keyEl.GetString() : null,
                    Url: root.TryGetProperty("url", out var urlEl) ? urlEl.GetString() : null,
                    SelectIndex: root.TryGetProperty("index", out var idxEl) ? idxEl.GetInt32() : -1,
                    CommandId: cmdId,
                    EnqueuedAtTicks: Stopwatch.GetTimestamp());

                var enqueueResult = _inputQueue.Enqueue(cmd);
                if (enqueueResult == InputEnqueueResult.RejectedFull && !string.IsNullOrEmpty(cmdId))
                {
                    var ack = JsonSerializer.SerializeToUtf8Bytes(new { type = "input_ack", id = cmdId, status = "overloaded" });
                    await conn.SendTextAsync(ack, ct);
                }
            }
        }

        private async Task RunInputWorkerAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                QueuedInputCommand? cmd;
                try
                {
                    cmd = await _inputQueue.DequeueAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                if (cmd == null)
                    continue;

                var startTicks = Stopwatch.GetTimestamp();
                _diagnostics.RecordInputQueueWaitMs(
                    BrowserDiagnosticsTracker.ElapsedMs(cmd.EnqueuedAtTicks, startTicks));

                var status = "ok";
                try
                {
                    await ExecuteInputCommandAsync(cmd);
                }
                catch (Exception ex)
                {
                    status = "error";
                    _logger.LogDebug(ex, "Input execution warning ({Type}) for draft {DraftId}", cmd.Type, DraftId);
                }

                _diagnostics.RecordCdpInputDispatchMs(
                    BrowserDiagnosticsTracker.ElapsedMs(startTicks, Stopwatch.GetTimestamp()));

                if (!string.IsNullOrEmpty(cmd.CommandId))
                {
                    await BroadcastInputAckAsync(cmd.CommandId, status);
                }
            }
        }

        private async Task BroadcastInputAckAsync(string cmdId, string status)
        {
            var payload = JsonSerializer.SerializeToUtf8Bytes(new { type = "input_ack", id = cmdId, status });
            foreach (var (id, conn) in _sockets)
            {
                if (!conn.IsOpen)
                {
                    RemoveClient(id);
                    continue;
                }
                try
                {
                    await conn.SendTextAsync(payload, CancellationToken.None);
                }
                catch
                {
                    RemoveClient(id);
                }
            }
        }

        private async Task ExecuteInputCommandAsync(QueuedInputCommand cmd)
        {
            switch (cmd.Type)
            {
                case "mousemove":
                    await Cdp.SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
                    {
                        ["type"] = "mouseMoved",
                        ["x"] = (double)cmd.X,
                        ["y"] = (double)cmd.Y
                    });
                    break;

                case "mousedown":
                    await Cdp.SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
                    {
                        ["type"] = "mousePressed",
                        ["x"] = (double)cmd.X,
                        ["y"] = (double)cmd.Y,
                        ["button"] = cmd.Button,
                        ["clickCount"] = 1
                    });
                    break;

                case "mouseup":
                    await Cdp.SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
                    {
                        ["type"] = "mouseReleased",
                        ["x"] = (double)cmd.X,
                        ["y"] = (double)cmd.Y,
                        ["button"] = cmd.Button,
                        ["clickCount"] = 1
                    });
                    if (cmd.Button == "left")
                    {
                        var ddStart = Stopwatch.GetTimestamp();
                        await TryEmitSelectMenuAsync(cmd.X, cmd.Y);
                        _diagnostics.RecordDropdownDetectionMs(
                            BrowserDiagnosticsTracker.ElapsedMs(ddStart, Stopwatch.GetTimestamp()));
                    }
                    break;

                case "select_option":
                    await ApplySelectOptionAsync(cmd.SelectIndex, cmd.Text ?? cmd.Url);
                    break;

                case "wheel":
                {
                    var wx = cmd.X > 0 ? cmd.X : _settings.ViewportWidth / 2f;
                    var wy = cmd.Y > 0 ? cmd.Y : _settings.ViewportHeight / 2f;
                    await Cdp.SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
                    {
                        ["type"] = "mouseWheel",
                        ["x"] = (double)wx,
                        ["y"] = (double)wy,
                        ["deltaX"] = (double)cmd.DeltaX,
                        ["deltaY"] = (double)cmd.DeltaY
                    });
                    break;
                }

                case "press":
                    if (!string.IsNullOrEmpty(cmd.Key))
                        await Page.Keyboard.PressAsync(cmd.Key);
                    break;

                case "keydown":
                    if (!string.IsNullOrEmpty(cmd.Key))
                        await Page.Keyboard.DownAsync(cmd.Key);
                    break;

                case "keyup":
                    if (!string.IsNullOrEmpty(cmd.Key))
                        await Page.Keyboard.UpAsync(cmd.Key);
                    break;

                case "type":
                    if (!string.IsNullOrEmpty(cmd.Text))
                        await Cdp.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = cmd.Text });
                    break;

                case "navigate":
                    if (!string.IsNullOrEmpty(cmd.Url) &&
                        Uri.TryCreate(cmd.Url, UriKind.Absolute, out var parsed) &&
                        (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
                    {
                        InvalidateStaleFrames();
                        var navStart = Stopwatch.GetTimestamp();
                        await Page.GotoAsync(parsed.ToString(), new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });
                        _diagnostics.RecordNavigationMs(BrowserDiagnosticsTracker.ElapsedMs(navStart, Stopwatch.GetTimestamp()));
                        await BroadcastStatusAsync(ApplicatorStages.BrowserRunning, null);
                    }
                    break;

                case "back":
                    InvalidateStaleFrames();
                    await Page.GoBackAsync();
                    await BroadcastStatusAsync(ApplicatorStages.BrowserRunning, null);
                    break;

                case "reload":
                    InvalidateStaleFrames();
                    await Page.ReloadAsync();
                    await BroadcastStatusAsync(ApplicatorStages.BrowserRunning, null);
                    break;
            }
        }

        private async Task TryEmitSelectMenuAsync(float x, float y)
        {
            await ClearPendingSelectAsync();

            try
            {
                // Single MainFrame evaluation: fast-exits for regular inputs/buttons/whitespace
                // and returns full select metadata when clicking a MainFrame <select>.
                var mainInspect = await Page.MainFrame.EvaluateAsync<JsonElement?>(@"({ lx, ly }) => {
                    const hit = document.elementFromPoint(lx, ly);
                    if (hit && hit.tagName === 'IFRAME') return { kind: 'iframe' };

                    let sel = (hit && hit.tagName === 'SELECT') ? hit : null;
                    if (!sel) {
                        const active = document.activeElement;
                        if (active && active.tagName === 'SELECT') {
                            const ar = active.getBoundingClientRect();
                            if (lx >= ar.left - 4 && lx <= ar.right + 4 && ly >= ar.top - 4 && ly <= ar.bottom + 4) {
                                sel = active;
                            }
                        }
                    }

                    if (!sel || sel.disabled) return { kind: 'none' };
                    const r = sel.getBoundingClientRect();
                    return {
                        kind: 'select',
                        left: r.left,
                        top: r.top,
                        width: r.width,
                        height: r.height,
                        selectedIndex: sel.selectedIndex,
                        options: Array.from(sel.options).map((o, idx) => ({
                            index: idx,
                            value: o.value,
                            text: (o.text || '').trim(),
                            disabled: !!o.disabled
                        }))
                    };
                }", new { lx = (double)x, ly = (double)y });

                if (mainInspect is { ValueKind: JsonValueKind.Object } mainVal &&
                    mainVal.TryGetProperty("kind", out var kindEl))
                {
                    var kind = kindEl.GetString();
                    if (kind == "none")
                        return;

                    if (kind == "select")
                    {
                        var handle = await Page.MainFrame.EvaluateHandleAsync(@"({ lx, ly }) => {
                            const hit = document.elementFromPoint(lx, ly);
                            if (hit && hit.tagName === 'SELECT') return hit;
                            const active = document.activeElement;
                            return (active && active.tagName === 'SELECT') ? active : null;
                        }", new { lx = (double)x, ly = (double)y });

                        _activeSelectHandle = handle.AsElement();
                        _activeSelectFrame = Page.MainFrame;

                        if (_activeSelectHandle == null)
                        {
                            await handle.DisposeAsync();
                            return;
                        }

                        await BroadcastSelectMenuAsync(mainVal, 0, 0);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "MainFrame select inspection skipped for draft {DraftId}", DraftId);
            }

            foreach (var frame in Page.Frames)
            {
                if (frame == Page.MainFrame) continue;
                try
                {
                    var offset = await GetFrameViewportOffsetAsync(frame);
                    if (offset == null) continue;

                    var localX = x - offset.Value.Left;
                    var localY = y - offset.Value.Top;
                    if (localX < 0 || localY < 0) continue;

                    var info = await frame.EvaluateAsync<JsonElement?>(@"([lx, ly]) => {
                        const hit = document.elementFromPoint(lx, ly);
                        let sel = (hit && hit.tagName === 'SELECT') ? hit : null;
                        if (!sel) {
                            const active = document.activeElement;
                            if (active && active.tagName === 'SELECT') {
                                const ar = active.getBoundingClientRect();
                                if (lx >= ar.left - 4 && lx <= ar.right + 4 && ly >= ar.top - 4 && ly <= ar.bottom + 4) {
                                    sel = active;
                                }
                            }
                        }
                        if (!sel || sel.disabled || (hit && hit.tagName === 'IFRAME')) return null;

                        const r = sel.getBoundingClientRect();
                        return {
                            left: r.left,
                            top: r.top,
                            width: r.width,
                            height: r.height,
                            selectedIndex: sel.selectedIndex,
                            options: Array.from(sel.options).map((o, idx) => ({
                                index: idx,
                                value: o.value,
                                text: (o.text || '').trim(),
                                disabled: !!o.disabled
                            }))
                        };
                    }", new object[] { localX, localY });

                    if (info is null || info.Value.ValueKind == JsonValueKind.Null)
                        continue;

                    var handle = await frame.EvaluateHandleAsync(@"([lx, ly]) => {
                        const hit = document.elementFromPoint(lx, ly);
                        if (hit && hit.tagName === 'SELECT') return hit;
                        const active = document.activeElement;
                        return (active && active.tagName === 'SELECT') ? active : null;
                    }", new object[] { localX, localY });

                    _activeSelectHandle = handle.AsElement();
                    _activeSelectFrame = frame;

                    if (_activeSelectHandle == null)
                    {
                        await handle.DisposeAsync();
                        continue;
                    }

                    await BroadcastSelectMenuAsync(info.Value, offset.Value.Left, offset.Value.Top);
                    return;
                }
                catch
                {
                    // Continue checking other frames if one is detached or cross-origin.
                }
            }
        }

        private async Task BroadcastSelectMenuAsync(JsonElement el, double offsetLeft, double offsetTop)
        {
            var msg = JsonSerializer.Serialize(new
            {
                type = "select_menu",
                rect = new
                {
                    left = el.GetProperty("left").GetDouble() + offsetLeft,
                    top = el.GetProperty("top").GetDouble() + offsetTop,
                    width = el.GetProperty("width").GetDouble(),
                    height = el.GetProperty("height").GetDouble()
                },
                selectedIndex = el.GetProperty("selectedIndex").GetInt32(),
                options = el.GetProperty("options")
            });
            var bytes = Encoding.UTF8.GetBytes(msg);

            foreach (var (id, conn) in _sockets)
            {
                if (!conn.IsOpen)
                {
                    RemoveClient(id);
                    continue;
                }
                try
                {
                    await conn.SendTextAsync(bytes, CancellationToken.None);
                }
                catch
                {
                    RemoveClient(id);
                }
            }
        }

        private async Task<(double Left, double Top)?> GetFrameViewportOffsetAsync(IFrame frame)
        {
            if (frame == Page.MainFrame)
                return (0, 0);

            try
            {
                var frameEl = await frame.FrameElementAsync();
                var box = await frameEl.BoundingBoxAsync();
                if (box == null) return null;
                return (box.X, box.Y);
            }
            catch
            {
                return null;
            }
        }

        private async Task ApplySelectOptionAsync(int index, string? value)
        {
            try
            {
                if (_activeSelectHandle != null)
                {
                    if (index >= 0)
                    {
                        await _activeSelectHandle.SelectOptionAsync(new SelectOptionValue { Index = index });
                    }
                    else if (value != null)
                    {
                        await _activeSelectHandle.SelectOptionAsync(new SelectOptionValue { Value = value });
                    }
                    return;
                }

                var frame = _activeSelectFrame ?? Page.MainFrame;
                await frame.EvaluateAsync(@"([idx, val]) => {
                    const el = document.activeElement;
                    if (!el || el.tagName !== 'SELECT') return;
                    if (idx >= 0 && idx < el.options.length) {
                        el.selectedIndex = idx;
                    } else if (val !== null) {
                        el.value = val;
                    }
                    el.dispatchEvent(new Event('input', { bubbles: true }));
                    el.dispatchEvent(new Event('change', { bubbles: true }));
                }", new object?[] { index, value });
            }
            finally
            {
                await ClearPendingSelectAsync();
            }
        }

        private async Task ClearPendingSelectAsync()
        {
            _activeSelectFrame = null;
            if (_activeSelectHandle != null)
            {
                try { await _activeSelectHandle.DisposeAsync(); } catch { }
                _activeSelectHandle = null;
            }
        }

        private static string ParseCdpMouseButton(JsonElement root)
        {
            if (!root.TryGetProperty("button", out var btn))
                return "left";
            return btn.GetInt32() switch
            {
                1 => "middle",
                2 => "right",
                _ => "left"
            };
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 1)
                return;

            _sessionCts.Cancel();
            lock (_frameStateLock)
            {
                _deferredFlushTimer?.Dispose();
                _deferredFlushTimer = null;
                _deferredBase64 = null;
                _lastFrame = null;
            }

            _inputQueue.Dispose();
            try { await _inputWorkerTask.WaitAsync(TimeSpan.FromSeconds(2)); } catch { /* ignore */ }

            await ClearPendingSelectAsync();
            foreach (var (_, conn) in _sockets)
            {
                await conn.CloseSafeAsync("Session stopped");
                conn.Dispose();
            }
            _sockets.Clear();

            try { await Cdp.SendAsync("Page.stopScreencast"); } catch { /* ignore */ }
            try { await Cdp.DisposeAsync(); } catch { /* ignore */ }
            try { await Context.CloseAsync(); } catch { /* ignore */ }
            _sessionCts.Dispose();
        }
    }
}
