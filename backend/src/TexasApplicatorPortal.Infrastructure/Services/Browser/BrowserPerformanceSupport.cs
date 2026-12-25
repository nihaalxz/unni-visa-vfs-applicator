using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TexasApplicatorPortal.Application.Common.Options;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Lightweight bounded rolling latency/size sampler using monotonic timestamps.
/// Allocation-light and disabled cleanly when diagnostics are off.
/// </summary>
public sealed class RollingMetricSamples
{
    private readonly double[] _samples;
    private int _nextIndex;
    private int _count;
    private long _totalCount;
    private double _sum;
    private readonly object _lock = new();

    public RollingMetricSamples(int capacity = 256)
    {
        _samples = new double[Math.Clamp(capacity, 16, 2048)];
    }

    public void Record(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
            return;

        lock (_lock)
        {
            _samples[_nextIndex] = value;
            _nextIndex = (_nextIndex + 1) % _samples.Length;
            if (_count < _samples.Length)
                _count++;
            _totalCount++;
            _sum += value;
        }
    }

    public MetricSummary Snapshot()
    {
        double[] copy;
        long total;
        double avgAll;

        lock (_lock)
        {
            if (_count == 0)
                return new MetricSummary(0, 0, 0, 0);

            copy = new double[_count];
            Array.Copy(_samples, copy, _count);
            total = _totalCount;
            avgAll = _sum / _totalCount;
        }

        Array.Sort(copy);
        var p50 = copy[Math.Min(copy.Length - 1, (int)(copy.Length * 0.50))];
        var p95 = copy[Math.Min(copy.Length - 1, (int)Math.Ceiling(copy.Length * 0.95) - 1)];
        return new MetricSummary(total, Math.Round(avgAll, 2), Math.Round(p50, 2), Math.Round(p95, 2));
    }
}

public sealed record MetricSummary(long Count, double Avg, double P50, double P95);

public sealed record BrowserPerformanceSnapshot(
    bool DiagnosticsEnabled,
    int ActiveSessions,
    int ActiveWebSocketClients,
    long CdpFramesReceived,
    long FramesSent,
    long FramesReplacedOrDropped,
    int CurrentTargetFps,
    int ClientInFlightFrames,
    MetricSummary JpegSizeBytes,
    MetricSummary CdpAckMs,
    MetricSummary Base64DecodeMs,
    MetricSummary WebSocketSendMs,
    MetricSummary InputQueueWaitMs,
    MetricSummary CdpInputDispatchMs,
    MetricSummary DropdownDetectionMs,
    MetricSummary SessionInitMs,
    MetricSummary TimeToFirstFrameMs,
    MetricSummary NavigationMs
);

public sealed class BrowserDiagnosticsTracker
{
    private readonly bool _enabled;
    private int _activeSessions;
    private int _activeWebSocketClients;
    private long _cdpFramesReceived;
    private long _framesSent;
    private long _framesReplacedOrDropped;
    private int _currentTargetFps;
    private int _clientInFlightFrames;

    private readonly RollingMetricSamples _jpegSizeBytes = new();
    private readonly RollingMetricSamples _cdpAckMs = new();
    private readonly RollingMetricSamples _base64DecodeMs = new();
    private readonly RollingMetricSamples _wsSendMs = new();
    private readonly RollingMetricSamples _inputQueueWaitMs = new();
    private readonly RollingMetricSamples _cdpInputDispatchMs = new();
    private readonly RollingMetricSamples _dropdownDetectionMs = new();
    private readonly RollingMetricSamples _sessionInitMs = new(64);
    private readonly RollingMetricSamples _timeToFirstFrameMs = new(64);
    private readonly RollingMetricSamples _navigationMs = new(64);

    public BrowserDiagnosticsTracker(bool enabled, int initialTargetFps)
    {
        _enabled = enabled;
        _currentTargetFps = initialTargetFps;
    }

    public bool IsEnabled => _enabled;

    public static double ElapsedMs(long startTicks, long endTicks)
        => (endTicks - startTicks) * 1000.0 / Stopwatch.Frequency;

    public void IncrementSessions() => Interlocked.Increment(ref _activeSessions);
    public void DecrementSessions() => Interlocked.Decrement(ref _activeSessions);
    public void IncrementWsClients() => Interlocked.Increment(ref _activeWebSocketClients);
    public void DecrementWsClients() => Interlocked.Decrement(ref _activeWebSocketClients);
    public void RecordCdpFrameReceived() => Interlocked.Increment(ref _cdpFramesReceived);
    public void RecordFrameSent(int bytes)
    {
        Interlocked.Increment(ref _framesSent);
        if (_enabled) _jpegSizeBytes.Record(bytes);
    }
    public void RecordFrameReplacedOrDropped(long count = 1) => Interlocked.Add(ref _framesReplacedOrDropped, count);
    public void UpdateTargetFps(int fps) => Volatile.Write(ref _currentTargetFps, fps);
    public void UpdateClientInFlight(int inFlight) => Volatile.Write(ref _clientInFlightFrames, Math.Max(0, inFlight));

    public void RecordCdpAckMs(double ms) { if (_enabled) _cdpAckMs.Record(ms); }
    public void RecordBase64DecodeMs(double ms) { if (_enabled) _base64DecodeMs.Record(ms); }
    public void RecordWsSendMs(double ms) { if (_enabled) _wsSendMs.Record(ms); }
    public void RecordInputQueueWaitMs(double ms) { if (_enabled) _inputQueueWaitMs.Record(ms); }
    public void RecordCdpInputDispatchMs(double ms) { if (_enabled) _cdpInputDispatchMs.Record(ms); }
    public void RecordDropdownDetectionMs(double ms) { if (_enabled) _dropdownDetectionMs.Record(ms); }
    public void RecordSessionInitMs(double ms) { if (_enabled) _sessionInitMs.Record(ms); }
    public void RecordTimeToFirstFrameMs(double ms) { if (_enabled) _timeToFirstFrameMs.Record(ms); }
    public void RecordNavigationMs(double ms) { if (_enabled) _navigationMs.Record(ms); }

    public BrowserPerformanceSnapshot GetSnapshot()
    {
        return new BrowserPerformanceSnapshot(
            _enabled,
            Volatile.Read(ref _activeSessions),
            Volatile.Read(ref _activeWebSocketClients),
            Interlocked.Read(ref _cdpFramesReceived),
            Interlocked.Read(ref _framesSent),
            Interlocked.Read(ref _framesReplacedOrDropped),
            Volatile.Read(ref _currentTargetFps),
            Volatile.Read(ref _clientInFlightFrames),
            _jpegSizeBytes.Snapshot(),
            _cdpAckMs.Snapshot(),
            _base64DecodeMs.Snapshot(),
            _wsSendMs.Snapshot(),
            _inputQueueWaitMs.Snapshot(),
            _cdpInputDispatchMs.Snapshot(),
            _dropdownDetectionMs.Snapshot(),
            _sessionInitMs.Snapshot(),
            _timeToFirstFrameMs.Snapshot(),
            _navigationMs.Snapshot());
    }
}

public enum FramePaceDecisionKind
{
    SendNow,
    Defer
}

public readonly record struct FramePaceDecision(FramePaceDecisionKind Kind, int DeferDelayMs);

/// <summary>
/// Bounded adaptive frame pacer with hysteresis for WAN JPEG streaming.
/// First frame after idle is sent immediately; intermediate bursts coalesce
/// and preserve final-frame delivery via a deferred flush window.
/// </summary>
public sealed class AdaptiveFramePacer
{
    private readonly int _maxFps;
    private readonly int _reducedFps;
    private readonly int _minFps;
    private readonly bool _adaptiveEnabled;
    private readonly bool _clientFeedbackEnabled;
    private readonly Func<long> _clockTicks;
    private readonly object _lock = new();

    private int _currentFps;
    private long _lastSentTicks;
    private long _lastProfileChangeTicks;
    private int _congestionStreak;
    private int _healthyStreak;

    public AdaptiveFramePacer(
        NormalizedBrowserSessionSettings settings,
        Func<long>? clockTicks = null)
    {
        _maxFps = settings.MaxStreamingFps;
        _reducedFps = settings.ReducedStreamingFps;
        _minFps = settings.MinStreamingFps;
        _adaptiveEnabled = settings.AdaptiveStreaming;
        _clientFeedbackEnabled = settings.EnableClientFrameFeedback;
        _clockTicks = clockTicks ?? Stopwatch.GetTimestamp;
        _currentFps = _maxFps;
        _lastProfileChangeTicks = _clockTicks();
    }

    public int CurrentTargetFps
    {
        get { lock (_lock) return _currentFps; }
    }

    public double CurrentFrameBudgetMs
    {
        get { lock (_lock) return 1000.0 / Math.Max(1, _currentFps); }
    }

    public FramePaceDecision EvaluateIncomingFrame()
    {
        lock (_lock)
        {
            var now = _clockTicks();
            if (_lastSentTicks == 0)
            {
                _lastSentTicks = now;
                return new FramePaceDecision(FramePaceDecisionKind.SendNow, 0);
            }

            var elapsedMs = (now - _lastSentTicks) * 1000.0 / Stopwatch.Frequency;
            var intervalMs = 1000.0 / Math.Max(1, _currentFps);

            if (elapsedMs >= intervalMs)
            {
                _lastSentTicks = now;
                return new FramePaceDecision(FramePaceDecisionKind.SendNow, 0);
            }

            var remainingMs = Math.Max(1, (int)Math.Ceiling(intervalMs - elapsedMs));
            return new FramePaceDecision(FramePaceDecisionKind.Defer, remainingMs);
        }
    }

    public void MarkFrameDispatched()
    {
        lock (_lock)
        {
            _lastSentTicks = _clockTicks();
        }
    }

    public int RecordSendObservation(double sendDurationMs, bool queueReplaced, int clientInFlightFrames)
    {
        lock (_lock)
        {
            if (!_adaptiveEnabled)
                return _currentFps;

            var now = _clockTicks();
            var budgetMs = 1000.0 / Math.Max(1, _currentFps);
            var sinceChangeMs = (now - _lastProfileChangeTicks) * 1000.0 / Stopwatch.Frequency;

            var congested = queueReplaced ||
                            sendDurationMs > budgetMs * 0.85 ||
                            (_clientFeedbackEnabled && clientInFlightFrames >= 3);

            if (congested)
            {
                _congestionStreak++;
                _healthyStreak = 0;

                if (_congestionStreak >= 3 && sinceChangeMs >= 1500)
                {
                    var next = _currentFps > _reducedFps ? _reducedFps : _minFps;
                    if (next < _currentFps)
                    {
                        _currentFps = next;
                        _lastProfileChangeTicks = now;
                        _congestionStreak = 0;
                    }
                }
            }
            else if (sendDurationMs < budgetMs * 0.55 &&
                     (!_clientFeedbackEnabled || clientInFlightFrames <= 1))
            {
                _healthyStreak++;
                _congestionStreak = 0;

                if (_healthyStreak >= 12 && sinceChangeMs >= 3000)
                {
                    var next = _currentFps < _reducedFps ? _reducedFps : _maxFps;
                    if (next > _currentFps)
                    {
                        _currentFps = next;
                        _lastProfileChangeTicks = now;
                        _healthyStreak = 0;
                    }
                }
            }

            return _currentFps;
        }
    }
}

public enum BrowserInputKind
{
    MouseMove,
    Wheel,
    OrderedAction,
    Navigation
}

public sealed record QueuedInputCommand(
    string Type,
    BrowserInputKind Kind,
    float X,
    float Y,
    string Button,
    float DeltaX,
    float DeltaY,
    string? Text,
    string? Key,
    string? Url,
    int SelectIndex,
    string? CommandId,
    long EnqueuedAtTicks
);

public enum InputEnqueueResult
{
    Enqueued,
    Coalesced,
    RejectedFull
}

/// <summary>
/// Bounded ordered input queue that coalesces redundant mousemove and adjacent wheel events
/// while preserving strict ordering for clicks, keystrokes, text input, dropdowns, and navigation.
/// </summary>
public sealed class InputCommandCoalescer : IDisposable
{
    private readonly int _capacity;
    private readonly object _lock = new();
    private readonly List<QueuedInputCommand> _items = new();
    private readonly SemaphoreSlim _signal = new(0);
    private bool _disposed;

    public InputCommandCoalescer(int capacity = 64)
    {
        _capacity = Math.Clamp(capacity, 8, 512);
    }

    public int Count
    {
        get { lock (_lock) return _items.Count; }
    }

    public InputEnqueueResult Enqueue(QueuedInputCommand cmd)
    {
        lock (_lock)
        {
            if (_disposed)
                return InputEnqueueResult.RejectedFull;

            if (cmd.Kind == BrowserInputKind.MouseMove)
            {
                if (_items.Count > 0 && _items[^1].Kind == BrowserInputKind.MouseMove)
                {
                    _items[^1] = cmd;
                    return InputEnqueueResult.Coalesced;
                }

                if (_items.Count >= _capacity)
                {
                    // Drop mousemove rather than rejecting when queue is full.
                    return InputEnqueueResult.Coalesced;
                }
            }
            else if (cmd.Kind == BrowserInputKind.Wheel)
            {
                if (_items.Count > 0 && _items[^1].Kind == BrowserInputKind.Wheel)
                {
                    var prev = _items[^1];
                    _items[^1] = prev with
                    {
                        X = cmd.X,
                        Y = cmd.Y,
                        DeltaX = prev.DeltaX + cmd.DeltaX,
                        DeltaY = prev.DeltaY + cmd.DeltaY
                    };
                    return InputEnqueueResult.Coalesced;
                }
            }

            if (_items.Count >= _capacity)
                return InputEnqueueResult.RejectedFull;

            _items.Add(cmd);
            _signal.Release();
            return InputEnqueueResult.Enqueued;
        }
    }

    public async Task<QueuedInputCommand?> DequeueAsync(CancellationToken ct)
    {
        await _signal.WaitAsync(ct);
        lock (_lock)
        {
            if (_disposed || _items.Count == 0)
                return null;

            var first = _items[0];
            _items.RemoveAt(0);
            return first;
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _items.Clear();
            while (_signal.CurrentCount > 0)
                _signal.Wait(0);
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            _items.Clear();
        }
        _signal.Dispose();
    }
}

public static class ClientFrameFeedbackProtocol
{
    // 4-byte ASCII magic 'TXF1' + 4-byte big-endian uint32 sequence id
    public static readonly byte[] Magic = { (byte)'T', (byte)'X', (byte)'F', (byte)'1' };
    public const int HeaderLength = 8;

    public static byte[] WrapWithHeader(uint sequenceId, byte[] jpegBytes)
    {
        var buffer = new byte[HeaderLength + jpegBytes.Length];
        Buffer.BlockCopy(Magic, 0, buffer, 0, 4);
        buffer[4] = (byte)(sequenceId >> 24);
        buffer[5] = (byte)(sequenceId >> 16);
        buffer[6] = (byte)(sequenceId >> 8);
        buffer[7] = (byte)sequenceId;
        Buffer.BlockCopy(jpegBytes, 0, buffer, HeaderLength, jpegBytes.Length);
        return buffer;
    }
}
