using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;
using TexasApplicatorPortal.Infrastructure.Persistence;
using TexasApplicatorPortal.Infrastructure.Services.Browser;
using Xunit;

namespace TexasApplicatorPortal.UnitTests;

public sealed class BrowserStreamingTests
{
    [Fact]
    public void BrowserSessionOptions_GetNormalized_AppliesSafeBoundsAndDefaults()
    {
        var defaults = new BrowserSessionOptions().GetNormalized();
        Assert.Equal(960, defaults.ViewportWidth);
        Assert.Equal(640, defaults.ViewportHeight);
        Assert.Equal(1.0f, defaults.DeviceScaleFactor);
        Assert.Equal(48, defaults.ScreencastQuality);
        Assert.Equal(20, defaults.MaxStreamingFps);
        Assert.Equal(12, defaults.ReducedStreamingFps);
        Assert.Equal(8, defaults.MinStreamingFps);
        Assert.True(defaults.AdaptiveStreaming);
        Assert.False(defaults.EnablePerformanceDiagnostics);
        Assert.True(defaults.DisableGpu);
        Assert.True(defaults.DisableDevShmUsage);

        var clamped = new BrowserSessionOptions
        {
            ViewportWidth = 99999,
            ViewportHeight = 10,
            ScreencastQuality = 1,
            DeviceScaleFactor = 10f,
            MinStreamingFps = 0,
            MaxStreamingFps = 500,
            WebSocketSendTimeoutSeconds = 0
        }.GetNormalized();

        Assert.Equal(2560, clamped.ViewportWidth);
        Assert.Equal(480, clamped.ViewportHeight);
        Assert.Equal(35, clamped.ScreencastQuality);
        Assert.Equal(3.0f, clamped.DeviceScaleFactor);
        Assert.Equal(1, clamped.MinStreamingFps);
        Assert.Equal(60, clamped.MaxStreamingFps);
        Assert.Equal(2, clamped.WebSocketSendTimeoutSeconds);
    }

    [Fact]
    public void AdaptiveFramePacer_SendsImmediatelyAfterIdle_CoalescesBursts_AndUsesHysteresis()
    {
        long fakeTicks = 1_000_000;
        long MsToTicks(double ms) => (long)(ms * Stopwatch.Frequency / 1000.0);

        var settings = new BrowserSessionOptions
        {
            MaxStreamingFps = 20, // 50ms budget
            ReducedStreamingFps = 12,
            MinStreamingFps = 8,
            AdaptiveStreaming = true,
            EnableClientFrameFeedback = true
        }.GetNormalized();

        var pacer = new AdaptiveFramePacer(settings, () => fakeTicks);

        // First frame sends immediately
        var first = pacer.EvaluateIncomingFrame();
        Assert.Equal(FramePaceDecisionKind.SendNow, first.Kind);

        // Frame 10ms later must defer ~40ms
        fakeTicks += MsToTicks(10);
        var burst = pacer.EvaluateIncomingFrame();
        Assert.Equal(FramePaceDecisionKind.Defer, burst.Kind);
        Assert.InRange(burst.DeferDelayMs, 35, 45);

        // Frame after 50ms sends immediately
        fakeTicks += MsToTicks(45);
        Assert.Equal(FramePaceDecisionKind.SendNow, pacer.EvaluateIncomingFrame().Kind);

        // Hysteresis prevents immediate drop on a single congested send
        fakeTicks += MsToTicks(2000);
        Assert.Equal(20, pacer.RecordSendObservation(sendDurationMs: 60, queueReplaced: false, clientInFlightFrames: 3));
        Assert.Equal(20, pacer.RecordSendObservation(sendDurationMs: 60, queueReplaced: false, clientInFlightFrames: 3));
        // 3rd consecutive congestion drops 20 -> 12
        Assert.Equal(12, pacer.RecordSendObservation(sendDurationMs: 60, queueReplaced: false, clientInFlightFrames: 3));

        // Healthy frames must wait cooldown + streak before stepping up 12 -> 20
        fakeTicks += MsToTicks(3500);
        for (var i = 0; i < 11; i++)
        {
            Assert.Equal(12, pacer.RecordSendObservation(sendDurationMs: 5, queueReplaced: false, clientInFlightFrames: 0));
        }
        Assert.Equal(20, pacer.RecordSendObservation(sendDurationMs: 5, queueReplaced: false, clientInFlightFrames: 0));
    }

    [Fact]
    public async Task InputCommandCoalescer_CoalescesMoveAndAdjacentWheel_PreservesClickAndKeyOrder()
    {
        using var queue = new InputCommandCoalescer(capacity: 8);

        QueuedInputCommand Make(string type, BrowserInputKind kind, float x = 0, float y = 0, float dy = 0, string? text = null) =>
            new(type, kind, x, y, "left", 0, dy, text, null, null, -1, null, Stopwatch.GetTimestamp());

        Assert.Equal(InputEnqueueResult.Enqueued, queue.Enqueue(Make("mousemove", BrowserInputKind.MouseMove, 10, 10)));
        Assert.Equal(InputEnqueueResult.Coalesced, queue.Enqueue(Make("mousemove", BrowserInputKind.MouseMove, 50, 60)));

        Assert.Equal(InputEnqueueResult.Enqueued, queue.Enqueue(Make("wheel", BrowserInputKind.Wheel, 100, 100, dy: 120)));
        Assert.Equal(InputEnqueueResult.Coalesced, queue.Enqueue(Make("wheel", BrowserInputKind.Wheel, 105, 105, dy: 120)));

        Assert.Equal(InputEnqueueResult.Enqueued, queue.Enqueue(Make("mousedown", BrowserInputKind.OrderedAction, 200, 200)));
        // Wheel AFTER click must NOT merge with wheel BEFORE click
        Assert.Equal(InputEnqueueResult.Enqueued, queue.Enqueue(Make("wheel", BrowserInputKind.Wheel, 200, 200, dy: 60)));
        Assert.Equal(InputEnqueueResult.Enqueued, queue.Enqueue(Make("type", BrowserInputKind.OrderedAction, text: "abc")));

        Assert.Equal(5, queue.Count);

        var c1 = await queue.DequeueAsync(CancellationToken.None);
        var c2 = await queue.DequeueAsync(CancellationToken.None);
        var c3 = await queue.DequeueAsync(CancellationToken.None);
        var c4 = await queue.DequeueAsync(CancellationToken.None);
        var c5 = await queue.DequeueAsync(CancellationToken.None);

        Assert.Equal("mousemove", c1!.Type);
        Assert.Equal(50f, c1.X);
        Assert.Equal("wheel", c2!.Type);
        Assert.Equal(240f, c2.DeltaY);
        Assert.Equal("mousedown", c3!.Type);
        Assert.Equal("wheel", c4!.Type);
        Assert.Equal(60f, c4.DeltaY);
        Assert.Equal("type", c5!.Type);
        Assert.Equal("abc", c5.Text);
    }

    [Fact]
    public void InputCommandCoalescer_RejectsOverflowExplicitly_WhenCapacityReached()
    {
        using var queue = new InputCommandCoalescer(capacity: 8);
        QueuedInputCommand KeyCmd(string ch) =>
            new("type", BrowserInputKind.OrderedAction, 0, 0, "left", 0, 0, ch, null, null, -1, ch, 1);

        for (var i = 0; i < 8; i++)
            Assert.Equal(InputEnqueueResult.Enqueued, queue.Enqueue(KeyCmd(i.ToString())));

        Assert.Equal(InputEnqueueResult.RejectedFull, queue.Enqueue(KeyCmd("overflow")));
    }

    [Fact]
    public void ClientFrameFeedbackProtocol_WrapsMagicAndSequenceHeader()
    {
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x11, 0x22 };
        var packet = ClientFrameFeedbackProtocol.WrapWithHeader(42u, jpeg);

        Assert.Equal(8 + jpeg.Length, packet.Length);
        Assert.Equal((byte)'T', packet[0]);
        Assert.Equal((byte)'X', packet[1]);
        Assert.Equal((byte)'F', packet[2]);
        Assert.Equal((byte)'1', packet[3]);
        Assert.Equal(42u, BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(4, 4)));
        Assert.Equal(jpeg, packet[8..]);
    }

    [Fact]
    public async Task EmbeddedSession_SyntheticPage_StreamsFrames_HandlesPingPong_FragmentedInput_AndDropdown()
    {
        // Local synthetic test page exercising inputs, dropdown, scroll, iframe, popup, and visual feedback
        var syntheticHtml = @"<!DOCTYPE html>
<html>
<head><title>Synthetic Benchmark Page</title></head>
<body style='margin:0; font-family:sans-serif; height:2200px;'>
  <div style='padding:16px'>
    <input id='txt' type='text' style='position:fixed; left:20px; top:20px; width:220px; height:32px;' />
    <select id='nat' style='position:fixed; left:20px; top:70px; width:220px; height:32px;'>
      <option value=''>Select...</option>
      <option value='IND'>India</option>
      <option value='BHR'>Bahrain</option>
    </select>
    <button id='btn' type='button' style='position:fixed; left:20px; top:120px; width:140px; height:32px;'
      onclick=""document.getElementById('marker').textContent = 'clicked:' + document.getElementById('txt').value + ':' + document.getElementById('nat').value"">Apply</button>
    <div id='marker' style='position:fixed; left:20px; top:170px; font-size:20px; font-weight:bold;'>idle</div>
  </div>
</body>
</html>";

        var httpBuilder = WebApplication.CreateBuilder();
        httpBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var pageHost = httpBuilder.Build();
        pageHost.MapGet("/synthetic", () => Results.Content(syntheticHtml, "text/html"));
        await pageHost.StartAsync();
        var pageUrl = $"{pageHost.Urls.First()}/synthetic";

        var dbName = $"BrowserWsTest_{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddDbContext<ApplicatorDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IApplicatorDbContext>(sp => sp.GetRequiredService<ApplicatorDbContext>());
        await using var sp = services.BuildServiceProvider();

        long draftId;
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicatorDbContext>();
            db.Users.AddRange(
                new ApplicatorUser { Id = 1, Name = "Op1", Email = "op1@test.local", PasswordHash = "x", Role = "Operator" },
                new ApplicatorUser { Id = 2, Name = "Op2", Email = "op2@test.local", PasswordHash = "x", Role = "Operator" }
            );
            var draft = new ApplicatorDraft
            {
                ReferenceCode = "SYNTH-001",
                TargetType = ApplicatorTargets.BahrainVisa,
                OperatorUserId = 1,
                Stage = ApplicatorStages.OcrVerified
            };
            db.Drafts.Add(draft);
            await db.SaveChangesAsync();
            draftId = draft.Id;
        }

        var browserOpts = Options.Create(new BrowserSessionOptions
        {
            Headless = true,
            BahrainVisaEntryUrl = pageUrl,
            EnablePerformanceDiagnostics = true,
            EnableClientFrameFeedback = true,
            ViewportWidth = 800,
            ViewportHeight = 600
        });

        var logs = new List<string>();
        var logger = new ListLogger<ApplicatorBrowserSessionService>(logs);

        await using var browserSvc = new ApplicatorBrowserSessionService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            [new BahrainVisaApplicatorAdapter(browserOpts)],
            browserOpts,
            logger);

        // Unauthorized cross-user session start must throw
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            browserSvc.StartSessionAsync(draftId, userId: 2, role: "Operator"));

        // Concurrent StartSession calls for same draft attach cleanly to 1 session
        var t1 = browserSvc.StartSessionAsync(draftId, userId: 1, role: "Operator");
        var t2 = browserSvc.StartSessionAsync(draftId, userId: 1, role: "Operator");
        var res = await Task.WhenAll(t1, t2);
        Assert.Equal("Running", res[0].SessionStatus);
        Assert.Equal("Running", res[1].SessionStatus);

        // Host a tiny WebSocket server endpoint forwarding to AttachWebSocketAsync
        var wsBuilder = WebApplication.CreateBuilder();
        wsBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var wsApp = wsBuilder.Build();
        wsApp.UseWebSockets();
        wsApp.Map("/ws/{id:long}", async (long id, HttpContext ctx) =>
        {
            using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
            await browserSvc.AttachWebSocketAsync(id, 1, "Operator", socket, ctx.RequestAborted);
        });
        await wsApp.StartAsync();
        var wsUri = new Uri(wsApp.Urls.First().Replace("http://", "ws://") + $"/ws/{draftId}");

        using var client = new ClientWebSocket();
        await client.ConnectAsync(wsUri, CancellationToken.None);

        // Negotiate frame header feedback
        var hello = Encoding.UTF8.GetBytes("{\"type\":\"hello\",\"supportsFrameHeader\":true}");
        await client.SendAsync(hello, WebSocketMessageType.Text, true, CancellationToken.None);

        // Send ping and verify immediate pong
        await client.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"ping\",\"id\":99}"), WebSocketMessageType.Text, true, CancellationToken.None);

        var receivedMeta = false;
        var receivedPong = false;
        var receivedBinaryWithHeader = false;
        var receivedSelectMenu = false;
        uint firstSeq = 0;

        var seenTextTypes = new List<string>();
        async Task PumpUntilAsync(Func<bool> predicate, int timeoutMs = 8000)
        {
            var buf = new byte[256 * 1024];
            using var cts = new CancellationTokenSource(timeoutMs);
            try
            {
                while (!predicate() && !cts.IsCancellationRequested)
                {
                    var r = await client.ReceiveAsync(buf, cts.Token);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    if (r.MessageType == WebSocketMessageType.Text)
                    {
                        var txt = Encoding.UTF8.GetString(buf, 0, r.Count);
                        using var doc = JsonDocument.Parse(txt);
                        var tp = doc.RootElement.GetProperty("type").GetString() ?? "";
                        seenTextTypes.Add(tp);
                        if (tp == "meta") receivedMeta = true;
                        if (tp == "pong" && doc.RootElement.GetProperty("id").GetInt32() == 99) receivedPong = true;
                        if (tp == "select_menu") receivedSelectMenu = true;
                    }
                    else if (r.MessageType == WebSocketMessageType.Binary && r.Count > 8)
                    {
                        if (buf[0] == (byte)'T' && buf[1] == (byte)'X' && buf[2] == (byte)'F' && buf[3] == (byte)'1')
                        {
                            receivedBinaryWithHeader = true;
                            firstSeq = BinaryPrimitives.ReadUInt32BigEndian(buf.AsSpan(4, 4));
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"Timed out waiting for predicate. Seen text types: [{string.Join(", ", seenTextTypes)}], meta={receivedMeta}, pong={receivedPong}, bin={receivedBinaryWithHeader}, select={receivedSelectMenu}. Logs: [{string.Join(" | ", logs)}]");
            }
        }

        await PumpUntilAsync(() => receivedMeta && receivedPong && receivedBinaryWithHeader);
        Assert.True(receivedMeta);
        Assert.True(receivedPong);
        Assert.True(receivedBinaryWithHeader);
        Assert.True(firstSeq >= 1);

        // Acknowledge received frame
        await client.SendAsync(Encoding.UTF8.GetBytes($"{{\"type\":\"frame_ack\",\"seq\":{firstSeq}}}"), WebSocketMessageType.Text, true, CancellationToken.None);

        // Send fragmented text message to click <select> at (60, 85)
        var clickSelectDown = "{\"type\":\"mousedown\",\"id\":\"d1\",\"x\":60,\"y\":85,\"button\":0}";
        var clickSelectUp = "{\"type\":\"mouseup\",\"id\":\"u1\",\"x\":60,\"y\":85,\"button\":0}";
        var downBytes = Encoding.UTF8.GetBytes(clickSelectDown);
        await client.SendAsync(downBytes.AsMemory(0, 12), WebSocketMessageType.Text, false, CancellationToken.None);
        await client.SendAsync(downBytes.AsMemory(12), WebSocketMessageType.Text, true, CancellationToken.None);
        await client.SendAsync(Encoding.UTF8.GetBytes(clickSelectUp), WebSocketMessageType.Text, true, CancellationToken.None);

        await PumpUntilAsync(() => receivedSelectMenu);
        Assert.True(receivedSelectMenu);

        // Verify diagnostics snapshot recorded metrics
        var diag = Assert.IsType<BrowserPerformanceSnapshot>(browserSvc.GetDiagnosticsSnapshot());
        Assert.True(diag.DiagnosticsEnabled);
        Assert.Equal(1, diag.ActiveSessions);
        Assert.True(diag.FramesSent >= 1);
        Assert.True(diag.TimeToFirstFrameMs.Count >= 1);

        await client.CloseAsync(WebSocketCloseStatus.NormalClosure, "Done", CancellationToken.None);
        await browserSvc.CloseSessionAsync(draftId, userId: 1, role: "Operator");
        Assert.False(browserSvc.HasActiveSession(draftId));
    }

    private sealed class ListLogger<T>(List<string> sink) : Microsoft.Extensions.Logging.ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (sink) sink.Add($"{logLevel}: {formatter(state, exception)} {exception?.Message}".Trim());
        }
    }
}
