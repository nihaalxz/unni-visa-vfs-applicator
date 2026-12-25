using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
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
/// Streams live JPEG screencast frames over WebSocket to the portal UI and forwards operator mouse/keyboard actions
/// so humans can review forms, pick slots, clear CAPTCHAs/OTPs, and pay safely inside the browser panel.
/// </summary>
public sealed class ApplicatorBrowserSessionService : IApplicatorBrowserSessionService, IAsyncDisposable
{
    private readonly ConcurrentDictionary<long, ActiveBrowserSession> _sessions = new();
    private readonly SemaphoreSlim _browserInitLock = new(1, 1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEnumerable<IGuidedTargetAdapter> _adapters;
    private readonly BrowserSessionOptions _options;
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
        _options = options.Value;
        _logger = logger;
        _idleCleanupTimer = new Timer(_ => _ = CleanupIdleSessionsAsync(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(2));
    }

    public bool HasActiveSession(long draftId) => _sessions.ContainsKey(draftId);

    public string? GetActiveUrl(long draftId)
        => _sessions.TryGetValue(draftId, out var session) ? session.CurrentUrl : null;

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
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicatorDbContext>();

        var draft = await QueryAuthorizedDraft(db, draftId, userId, role, includeChildren: true, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        var adapter = ResolveAdapter(draft.TargetType);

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

        var scaleFactor = Math.Clamp(_options.DeviceScaleFactor, 1.0f, 3.0f);
        var browser = await EnsureBrowserAsync(ct);
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            AcceptDownloads = true,
            ViewportSize = new ViewportSize
            {
                Width = _options.ViewportWidth,
                Height = _options.ViewportHeight
            },
            DeviceScaleFactor = scaleFactor,
            Locale = "en-US",
            TimezoneId = "Asia/Bahrain"
        });

        var page = await context.NewPageAsync();
        var cdp = await context.NewCDPSessionAsync(page);

        var session = new ActiveBrowserSession(draftId, adapter, context, page, cdp, _options, _logger);
        await session.StartScreencastAsync();

        _sessions[draftId] = session;

        var entryUrl = adapter.GetEntryUrl();
        try
        {
            await page.GotoAsync(entryUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 45000
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Navigation to {Url} timed out or partially loaded for draft {DraftId}", entryUrl, draftId);
        }

        var stepLogMessage = $"Started live browser session at {page.Url}";
        if (string.Equals(draft.TargetType, ApplicatorTargets.BahrainVisaPayPrint, StringComparison.OrdinalIgnoreCase) &&
            draft.Applicants.Count > 0)
        {
            try
            {
                var autoOutcome = await adapter.TryFillCurrentStepAsync(page, draft, ct);
                draft.Stage = autoOutcome.NextStage;
                draft.PauseReason = autoOutcome.PauseReason;
                stepLogMessage = autoOutcome.LogMessage;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Initial Pay & Print prefill skipped for draft {DraftId}", draftId);
                var barrier = await adapter.DetectCaptchaOrSecurityBarrierAsync(page, ct);
                draft.Stage = barrier ? ApplicatorStages.WaitingForHumanAction : ApplicatorStages.BrowserRunning;
                draft.PauseReason = barrier
                    ? "Security / CAPTCHA gate appeared on portal entry. Solve it directly in the live window below."
                    : "Live session open. Click Guided Fill to prefill details.";
            }
        }
        else
        {
            var barrier = await adapter.DetectCaptchaOrSecurityBarrierAsync(page, ct);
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
        await session.BroadcastStatusAsync(draft.Stage, draft.PauseReason);

        return new StartSessionResponse(
            DraftId: draft.Id,
            SessionStatus: "Running",
            Stage: draft.Stage,
            CurrentUrl: page.Url,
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

    public async Task CloseSessionAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        var draft = await LoadAuthorizedDraftAsync(draftId, userId, role, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");
        _ = draft;

        if (_sessions.TryRemove(draftId, out var session))
        {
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

            var launchOptions = new BrowserTypeLaunchOptions
            {
                Headless = _options.Headless,
                Args = new[]
                {
                    "--no-sandbox",
                    "--disable-dev-shm-usage",
                    "--disable-gpu",
                    "--disable-smooth-scrolling",
                    "--blink-settings=prefersReducedMotion=1",
                    "--disable-background-timer-throttling",
                    "--disable-backgrounding-occluded-windows",
                    "--disable-renderer-backgrounding",
                    "--high-dpi-support=1",
                    $"--window-size={_options.ViewportWidth},{_options.ViewportHeight}"
                }
            };

            if (!string.IsNullOrWhiteSpace(_options.ExecutablePath))
                launchOptions.ExecutablePath = _options.ExecutablePath;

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
        var cutoff = DateTime.UtcNow.AddMinutes(-Math.Clamp(_options.IdleTimeoutMinutes, 5, 180));
        foreach (var kv in _sessions)
        {
            if (kv.Value.LastActivityUtc < cutoff && _sessions.TryRemove(kv.Key, out var stale))
            {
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
                await s.DisposeAsync();
        }

        if (_browser != null)
            await _browser.CloseAsync();
        _playwright?.Dispose();
        _browserInitLock.Dispose();
    }

    private sealed class ActiveBrowserSession : IAsyncDisposable
    {
        private sealed class ClientConnection : IDisposable
        {
            private readonly WebSocket _socket;
            private readonly SemaphoreSlim _sendLock = new(1, 1);
            private byte[]? _pendingBinary;
            private int _binaryPumpActive;

            public ClientConnection(WebSocket socket) => _socket = socket;

            public bool IsOpen => _socket.State == WebSocketState.Open;

            public async Task SendTextAsync(byte[] bytes, CancellationToken ct)
            {
                if (!IsOpen) return;
                await _sendLock.WaitAsync(ct);
                try
                {
                    if (IsOpen)
                        await _socket.SendAsync(bytes, WebSocketMessageType.Text, true, ct);
                }
                finally
                {
                    _sendLock.Release();
                }
            }

            public void EnqueueBinary(byte[] bytes, Action onDisconnect)
            {
                if (!IsOpen)
                {
                    onDisconnect();
                    return;
                }
                Interlocked.Exchange(ref _pendingBinary, bytes);
                if (Interlocked.CompareExchange(ref _binaryPumpActive, 1, 0) == 0)
                {
                    _ = DrainBinaryAsync(onDisconnect);
                }
            }

            private async Task DrainBinaryAsync(Action onDisconnect)
            {
                try
                {
                    while (true)
                    {
                        var frame = Interlocked.Exchange(ref _pendingBinary, null);
                        if (frame == null)
                            break;

                        if (!IsOpen)
                        {
                            onDisconnect();
                            break;
                        }

                        await _sendLock.WaitAsync();
                        try
                        {
                            if (!IsOpen)
                            {
                                onDisconnect();
                                break;
                            }
                            await _socket.SendAsync(frame, WebSocketMessageType.Binary, true, CancellationToken.None);
                        }
                        finally
                        {
                            _sendLock.Release();
                        }
                    }
                }
                catch
                {
                    onDisconnect();
                }
                finally
                {
                    Interlocked.Exchange(ref _binaryPumpActive, 0);
                    if (_pendingBinary != null && IsOpen &&
                        Interlocked.CompareExchange(ref _binaryPumpActive, 1, 0) == 0)
                    {
                        _ = DrainBinaryAsync(onDisconnect);
                    }
                }
            }

            public async Task CloseSafeAsync(string reason)
            {
                if (!IsOpen) return;
                try { await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, reason, CancellationToken.None); }
                catch { /* ignore */ }
            }

            public void Dispose() => _sendLock.Dispose();
        }

        private readonly ConcurrentDictionary<Guid, ClientConnection> _sockets = new();
        private readonly SemaphoreSlim _inputLock = new(1, 1);
        private readonly BrowserSessionOptions _options;
        private readonly ILogger _logger;
        private byte[]? _lastFrame;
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
            BrowserSessionOptions options,
            ILogger logger)
        {
            DraftId = draftId;
            Adapter = adapter;
            Context = context;
            Page = page;
            Cdp = cdp;
            _options = options;
            _logger = logger;

            AttachPageHooks(page);
            Context.Page += (_, newPage) => _ = HandlePopupPageAsync(newPage);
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
            try
            {
                AttachPageHooks(popupPage);
                await popupPage.WaitForLoadStateAsync(LoadState.DOMContentLoaded, new PageWaitForLoadStateOptions { Timeout = 15000 });
                var newCdp = await Context.NewCDPSessionAsync(popupPage);
                try { await Cdp.SendAsync("Page.stopScreencast"); } catch { }
                try { await Cdp.DisposeAsync(); } catch { }
                Page = popupPage;
                Cdp = newCdp;
                await StartScreencastAsync();
                await BroadcastStatusAsync(ApplicatorStages.WaitingForHumanAction, "Opened printable/popup tab in live browser.");
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Popup page switch skipped for draft {DraftId}", DraftId);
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

            if (!_options.Headless)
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
            Cdp.Event("Page.screencastFrame").OnEvent += async (_, payload) =>
            {
                if (!payload.HasValue) return;
                try
                {
                    var data = payload.Value.GetProperty("data").GetString();
                    var sessionId = payload.Value.GetProperty("sessionId").GetInt32();

                    await Cdp.SendAsync("Page.screencastFrameAck", new Dictionary<string, object>
                    {
                        ["sessionId"] = sessionId
                    });

                    if (!string.IsNullOrEmpty(data))
                    {
                        var bytes = Convert.FromBase64String(data);
                        _lastFrame = bytes;
                        await BroadcastBinaryAsync(bytes);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Screencast frame ack/broadcast warning for draft {DraftId}", DraftId);
                }
            };

            var scaleFactor = Math.Clamp(_options.DeviceScaleFactor, 1.0f, 3.0f);
            await Cdp.SendAsync("Page.enable");
            await Cdp.SendAsync("Page.startScreencast", new Dictionary<string, object>
            {
                ["format"] = "jpeg",
                ["quality"] = Math.Clamp(_options.ScreencastQuality, 35, 95),
                ["maxWidth"] = (int)Math.Round(_options.ViewportWidth * scaleFactor),
                ["maxHeight"] = (int)Math.Round(_options.ViewportHeight * scaleFactor),
                ["everyNthFrame"] = 1
            });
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
                    if (_sockets.TryRemove(id, out var removed)) removed.Dispose();
                    continue;
                }
                try
                {
                    await conn.SendTextAsync(bytes, CancellationToken.None);
                }
                catch
                {
                    if (_sockets.TryRemove(id, out var removed)) removed.Dispose();
                }
            }
        }

        public async Task HandleWebSocketClientAsync(WebSocket socket, CancellationToken ct)
        {
            var clientId = Guid.NewGuid();
            var conn = new ClientConnection(socket);
            _sockets[clientId] = conn;
            Touch();

            try
            {
                var metaMsg = JsonSerializer.Serialize(new
                {
                    type = "meta",
                    width = _options.ViewportWidth,
                    height = _options.ViewportHeight,
                    url = Page.Url
                });
                await conn.SendTextAsync(Encoding.UTF8.GetBytes(metaMsg), ct);

                if (_lastFrame != null)
                    conn.EnqueueBinary(_lastFrame, () =>
                    {
                        if (_sockets.TryRemove(clientId, out var r)) r.Dispose();
                    });

                var buffer = new byte[16 * 1024];
                while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    var result = await socket.ReceiveAsync(buffer, ct);
                    if (result.MessageType == WebSocketMessageType.Close)
                        break;

                    if (result.MessageType == WebSocketMessageType.Text)
                    {
                        var json = Encoding.UTF8.GetString(buffer, 0, result.Count);
                        await DispatchInputCommandAsync(json);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            finally
            {
                if (_sockets.TryRemove(clientId, out var removed))
                {
                    await removed.CloseSafeAsync("Closed");
                    removed.Dispose();
                }
            }
        }

        private Task BroadcastBinaryAsync(byte[] frameBytes)
        {
            foreach (var (id, conn) in _sockets)
            {
                conn.EnqueueBinary(frameBytes, () =>
                {
                    if (_sockets.TryRemove(id, out var r)) r.Dispose();
                });
            }
            return Task.CompletedTask;
        }

        private async Task DispatchInputCommandAsync(string json)
        {
            Touch();
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(json);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Malformed input JSON for draft {DraftId}", DraftId);
                return;
            }

            using (doc)
            {
                var root = doc.RootElement;
                if (!root.TryGetProperty("type", out var typeEl))
                    return;
                var type = typeEl.GetString();

                // Drop high-frequency mousemove updates if an input command is already in flight
                // so mouse hover never queues up behind clicks or keystrokes over WAN latency.
                if (type == "mousemove" && _inputLock.CurrentCount == 0)
                    return;

                await _inputLock.WaitAsync();
                try
                {
                    switch (type)
                    {
                        case "mousemove":
                            await Cdp.SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
                            {
                                ["type"] = "mouseMoved",
                                ["x"] = (double)root.GetProperty("x").GetSingle(),
                                ["y"] = (double)root.GetProperty("y").GetSingle()
                            });
                            break;

                        case "mousedown":
                        {
                            var x = root.GetProperty("x").GetSingle();
                            var y = root.GetProperty("y").GetSingle();
                            var button = ParseCdpMouseButton(root);
                            await Cdp.SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
                            {
                                ["type"] = "mousePressed",
                                ["x"] = (double)x,
                                ["y"] = (double)y,
                                ["button"] = button,
                                ["clickCount"] = 1
                            });
                            break;
                        }

                        case "mouseup":
                        {
                            var x = root.GetProperty("x").GetSingle();
                            var y = root.GetProperty("y").GetSingle();
                            var button = ParseCdpMouseButton(root);
                            await Cdp.SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
                            {
                                ["type"] = "mouseReleased",
                                ["x"] = (double)x,
                                ["y"] = (double)y,
                                ["button"] = button,
                                ["clickCount"] = 1
                            });
                            if (button == "left")
                            {
                                await TryEmitSelectMenuAsync(x, y);
                            }
                            break;
                        }

                        case "select_option":
                        {
                            var index = root.TryGetProperty("index", out var idxEl) ? idxEl.GetInt32() : -1;
                            var value = root.TryGetProperty("value", out var valEl) ? valEl.GetString() : null;
                            await ApplySelectOptionAsync(index, value);
                            break;
                        }

                        case "wheel":
                        {
                            var wx = root.TryGetProperty("x", out var xEl) ? xEl.GetSingle() : _options.ViewportWidth / 2f;
                            var wy = root.TryGetProperty("y", out var yEl) ? yEl.GetSingle() : _options.ViewportHeight / 2f;
                            var dx = root.TryGetProperty("deltaX", out var dxEl) ? dxEl.GetSingle() : 0f;
                            var dy = root.TryGetProperty("deltaY", out var dyEl) ? dyEl.GetSingle() : 0f;
                            await Cdp.SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
                            {
                                ["type"] = "mouseWheel",
                                ["x"] = (double)wx,
                                ["y"] = (double)wy,
                                ["deltaX"] = (double)dx,
                                ["deltaY"] = (double)dy
                            });
                            break;
                        }

                        case "press":
                            if (root.TryGetProperty("key", out var kp) && kp.GetString() is string keyPress && !string.IsNullOrEmpty(keyPress))
                                await Page.Keyboard.PressAsync(keyPress);
                            break;

                        case "keydown":
                            if (root.TryGetProperty("key", out var kd) && kd.GetString() is string keyDown && !string.IsNullOrEmpty(keyDown))
                                await Page.Keyboard.DownAsync(keyDown);
                            break;

                        case "keyup":
                            if (root.TryGetProperty("key", out var ku) && ku.GetString() is string keyUp && !string.IsNullOrEmpty(keyUp))
                                await Page.Keyboard.UpAsync(keyUp);
                            break;

                        case "type":
                            if (root.TryGetProperty("text", out var txt) && txt.GetString() is string text && !string.IsNullOrEmpty(text))
                                await Cdp.SendAsync("Input.insertText", new Dictionary<string, object> { ["text"] = text });
                            break;

                        case "navigate":
                            if (root.TryGetProperty("url", out var urlEl) && urlEl.GetString() is string targetUrl &&
                                Uri.TryCreate(targetUrl, UriKind.Absolute, out var parsed) &&
                                (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
                            {
                                await Page.GotoAsync(parsed.ToString(), new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });
                                await BroadcastStatusAsync(ApplicatorStages.BrowserRunning, null);
                            }
                            break;

                        case "back":
                            await Page.GoBackAsync();
                            break;

                        case "reload":
                            await Page.ReloadAsync();
                            break;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Input forward warning for draft {DraftId}", DraftId);
                }
                finally
                {
                    _inputLock.Release();
                }
            }
        }

        private async Task TryEmitSelectMenuAsync(float x, float y)
        {
            await ClearPendingSelectAsync();

            try
            {
                var mainHit = await Page.MainFrame.EvaluateAsync<string?>(@"([lx, ly]) => {
                    const hit = document.elementFromPoint(lx, ly);
                    if (hit && hit.tagName === 'IFRAME') return 'IFRAME';
                    const active = document.activeElement;
                    if ((hit && hit.tagName === 'SELECT') || (active && active.tagName === 'SELECT')) return 'SELECT';
                    return null;
                }", new object[] { x, y });
                if (mainHit == null)
                    return;
            }
            catch
            {
                // Fall back to frame scan if MainFrame check fails
            }

            foreach (var frame in Page.Frames)
            {
                try
                {
                    var offset = await GetFrameViewportOffsetAsync(frame);
                    if (offset == null) continue;

                    var localX = x - offset.Value.Left;
                    var localY = y - offset.Value.Top;
                    if (localX < 0 || localY < 0) continue;

                    var info = await frame.EvaluateAsync<JsonElement?>(@"([lx, ly]) => {
                        const hit = document.elementFromPoint(lx, ly);
                        const active = document.activeElement;
                        const sel = (hit && hit.tagName === 'SELECT')
                            ? hit
                            : (active && active.tagName === 'SELECT' ? active : null);
                        if (!sel || sel.disabled) return null;
                        if (hit && hit.tagName === 'IFRAME') return null;

                        const r = sel.getBoundingClientRect();
                        if (lx < r.left - 4 || lx > r.right + 4 || ly < r.top - 4 || ly > r.bottom + 4) {
                            return null;
                        }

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
                        const active = document.activeElement;
                        if (hit && hit.tagName === 'SELECT') return hit;
                        if (active && active.tagName === 'SELECT') return active;
                        return null;
                    }", new object[] { localX, localY });

                    _activeSelectHandle = handle.AsElement();
                    _activeSelectFrame = frame;

                    if (_activeSelectHandle == null)
                    {
                        await handle.DisposeAsync();
                        continue;
                    }

                    var el = info.Value;
                    var msg = JsonSerializer.Serialize(new
                    {
                        type = "select_menu",
                        rect = new
                        {
                            left = el.GetProperty("left").GetDouble() + offset.Value.Left,
                            top = el.GetProperty("top").GetDouble() + offset.Value.Top,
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
                            if (_sockets.TryRemove(id, out var removed)) removed.Dispose();
                            continue;
                        }
                        try
                        {
                            await conn.SendTextAsync(bytes, CancellationToken.None);
                        }
                        catch
                        {
                            if (_sockets.TryRemove(id, out var removed)) removed.Dispose();
                        }
                    }
                    return;
                }
                catch
                {
                    // Continue checking other frames if one is detached or cross-origin.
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
            _inputLock.Dispose();
        }
    }
}
