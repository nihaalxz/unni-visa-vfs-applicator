using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
using Xunit.Abstractions;

namespace TexasApplicatorPortal.UnitTests;

public sealed class SyntheticBrowserBenchmarkTests
{
    private readonly ITestOutputHelper _output;

    public SyntheticBrowserBenchmarkTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    [Trait("Category", "Benchmark")]
    public async Task Benchmark_SyntheticPage_LocalAndSimulated150MsWan_MeasuresRealMetrics()
    {
        var html = @"<!DOCTYPE html>
<html>
<head><title>Synthetic Embedded Browser Benchmark</title></head>
<body style='margin:0; font-family:sans-serif;'>
  <div style='position:fixed; top:10px; left:10px; background:#fff; padding:8px; border:1px solid #ccc; z-index:9;'>
    <input id='inp' type='text' style='width:180px; height:28px;' />
    <select id='sel' style='height:28px;'><option value='A'>Alpha</option><option value='B'>Beta</option></select>
    <button id='btn' type='button' onclick=""document.getElementById('cnt').textContent = String(Number(document.getElementById('cnt').textContent)+1)"">Click</button>
    <button id='pop' type='button' onclick=""window.open('/popup','_blank','width=400,height=300')"">Popup</button>
    <span id='cnt'>0</span>
  </div>
  <div style='padding-top:70px;'>
    " + string.Join("", Enumerable.Range(1, 120).Select(i => $"<div style='height:48px; border-bottom:1px solid #eee; padding:12px;'>Synthetic scrollable row #{i}</div>")) + @"
  </div>
</body>
</html>";

        var pageBuilder = WebApplication.CreateBuilder();
        pageBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var pageApp = pageBuilder.Build();
        pageApp.MapGet("/bench", () => Results.Content(html, "text/html"));
        pageApp.MapGet("/popup", () => Results.Content("<html><body><h1>Popup Page</h1></body></html>", "text/html"));
        await pageApp.StartAsync();
        var benchUrl = $"{pageApp.Urls.First()}/bench";

        var dbName = $"BenchDb_{Guid.NewGuid():N}";
        var services = new ServiceCollection();
        services.AddDbContext<ApplicatorDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<IApplicatorDbContext>(sp => sp.GetRequiredService<ApplicatorDbContext>());
        await using var sp = services.BuildServiceProvider();

        var draftIds = new List<long>();
        using (var scope = sp.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicatorDbContext>();
            db.Users.Add(new ApplicatorUser { Id = 1, Name = "BenchOp", Email = "bench@test.local", PasswordHash = "x", Role = "Operator" });
            for (var i = 1; i <= 3; i++)
            {
                var d = new ApplicatorDraft
                {
                    ReferenceCode = $"BENCH-{i}",
                    TargetType = ApplicatorTargets.BahrainVisa,
                    OperatorUserId = 1,
                    Stage = ApplicatorStages.OcrVerified
                };
                db.Drafts.Add(d);
                await db.SaveChangesAsync();
                draftIds.Add(d.Id);
            }
        }

        var browserOpts = Options.Create(new BrowserSessionOptions
        {
            Headless = true,
            BahrainVisaEntryUrl = benchUrl,
            EnablePerformanceDiagnostics = true,
            EnableClientFrameFeedback = false,
            ViewportWidth = 960,
            ViewportHeight = 640,
            ScreencastQuality = 48,
            MaxStreamingFps = 20,
            ReducedStreamingFps = 12,
            MinStreamingFps = 8
        });

        await using var browserSvc = new ApplicatorBrowserSessionService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            [new BahrainVisaApplicatorAdapter(browserOpts)],
            browserOpts,
            NullLogger<ApplicatorBrowserSessionService>.Instance);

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
        var baseWs = wsApp.Urls.First().Replace("http://", "ws://");

        // 1. Measure Time to First Frame & Interactive
        var swStart = Stopwatch.StartNew();
        await browserSvc.StartSessionAsync(draftIds[0], 1, "Operator");
        var sessionStartMs = swStart.Elapsed.TotalMilliseconds;

        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri($"{baseWs}/ws/{draftIds[0]}"), CancellationToken.None);

        var binarySizes = new List<int>();
        var inputAcks = new List<double>();
        var pingRttsLocal = new List<double>();
        var pendingCmds = new Dictionary<string, long>();
        var pendingPings = new Dictionary<int, long>();
        var cts = new CancellationTokenSource();

        var recvTask = Task.Run(async () =>
        {
            var buf = new byte[256 * 1024];
            try
            {
                while (!cts.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    var r = await ws.ReceiveAsync(buf, cts.Token);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    if (r.MessageType == WebSocketMessageType.Binary)
                    {
                        lock (binarySizes) binarySizes.Add(r.Count);
                    }
                    else if (r.MessageType == WebSocketMessageType.Text)
                    {
                        using var doc = JsonDocument.Parse(Encoding.UTF8.GetString(buf, 0, r.Count));
                        var tp = doc.RootElement.GetProperty("type").GetString();
                        if (tp == "input_ack" && doc.RootElement.TryGetProperty("id", out var idEl))
                        {
                            var id = idEl.GetString()!;
                            if (pendingCmds.Remove(id, out var started))
                                inputAcks.Add((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
                        }
                        else if (tp == "pong" && doc.RootElement.TryGetProperty("id", out var pEl))
                        {
                            var pid = pEl.GetInt32();
                            if (pendingPings.Remove(pid, out var started))
                                pingRttsLocal.Add((Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency);
                        }
                    }
                }
            }
            catch { }
        });

        // Wait briefly for initial frame
        await Task.Delay(300);

        // 2. Measure 10x ping + 10x quick text input + 10x wheel scroll over local WS
        for (var i = 1; i <= 10; i++)
        {
            pendingPings[i] = Stopwatch.GetTimestamp();
            await ws.SendAsync(Encoding.UTF8.GetBytes($"{{\"type\":\"ping\",\"id\":{i}}}"), WebSocketMessageType.Text, true, CancellationToken.None);
            await Task.Delay(20);
        }

        for (var i = 1; i <= 10; i++)
        {
            var cid = $"t-{i}";
            pendingCmds[cid] = Stopwatch.GetTimestamp();
            await ws.SendAsync(Encoding.UTF8.GetBytes($"{{\"type\":\"type\",\"id\":\"{cid}\",\"text\":\"A\"}}"), WebSocketMessageType.Text, true, CancellationToken.None);
            await Task.Delay(30);
        }

        int framesBeforeScroll;
        lock (binarySizes) framesBeforeScroll = binarySizes.Count;

        var scrollSw = Stopwatch.StartNew();
        for (var i = 0; i < 60; i++)
        {
            await ws.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"wheel\",\"x\":400,\"y\":300,\"deltaX\":0,\"deltaY\":90}"), WebSocketMessageType.Text, true, CancellationToken.None);
            await Task.Delay(50); // ~3s active scroll
        }
        scrollSw.Stop();
        await Task.Delay(250);

        int framesAfterScroll;
        double avgKb;
        lock (binarySizes)
        {
            framesAfterScroll = binarySizes.Count - framesBeforeScroll;
            avgKb = binarySizes.Count > 0 ? binarySizes.Average() / 1024.0 : 0;
        }
        var scrollFps = framesAfterScroll / Math.Max(0.5, scrollSw.Elapsed.TotalSeconds);

        // 3. Test 3 concurrent sessions
        await Task.WhenAll(
            browserSvc.StartSessionAsync(draftIds[1], 1, "Operator"),
            browserSvc.StartSessionAsync(draftIds[2], 1, "Operator"));

        var diag = Assert.IsType<BrowserPerformanceSnapshot>(browserSvc.GetDiagnosticsSnapshot());
        Assert.Equal(3, diag.ActiveSessions);
        Assert.True(diag.FramesSent >= 1);
        Assert.True(pingRttsLocal.Count >= 5);
        Assert.True(inputAcks.Count >= 5);

        static double Percentile(List<double> xs, double p)
        {
            if (xs.Count == 0) return 0;
            var sorted = xs.OrderBy(x => x).ToList();
            return sorted[Math.Min(sorted.Count - 1, (int)Math.Ceiling(sorted.Count * p) - 1)];
        }

        _output.WriteLine($"BENCHMARK SessionStartMs={sessionStartMs:F1} TimeToFirstFrameP50={diag.TimeToFirstFrameMs.P50:F1}ms");
        _output.WriteLine($"BENCHMARK LocalWsPingP50={Percentile(pingRttsLocal, 0.5):F2}ms P95={Percentile(pingRttsLocal, 0.95):F2}ms");
        _output.WriteLine($"BENCHMARK InputAckP50={Percentile(inputAcks, 0.5):F2}ms P95={Percentile(inputAcks, 0.95):F2}ms");
        _output.WriteLine($"BENCHMARK ActiveScrollFps={scrollFps:F1} AvgFrameKB={avgKb:F1} TotalCdpFrames={diag.CdpFramesReceived} Sent={diag.FramesSent} DroppedOrReplaced={diag.FramesReplacedOrDropped}");
        _output.WriteLine($"BENCHMARK QueueWaitP50={diag.InputQueueWaitMs.P50:F2}ms CdpAckP50={diag.CdpAckMs.P50:F2}ms Base64DecodeP50={diag.Base64DecodeMs.P50:F2}ms WsSendP50={diag.WebSocketSendMs.P50:F2}ms");

        // 4. Simulated 150ms WAN RTT WebSocket proxy (75ms each way)
        var wanProxyBuilder = WebApplication.CreateBuilder();
        wanProxyBuilder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var wanProxy = wanProxyBuilder.Build();
        wanProxy.UseWebSockets();
        wanProxy.Map("/wan-ws/{id:long}", async (long id, HttpContext ctx) =>
        {
            using var clientSide = await ctx.WebSockets.AcceptWebSocketAsync();
            using var backendSide = new ClientWebSocket();
            await backendSide.ConnectAsync(new Uri($"{baseWs}/ws/{id}"), ctx.RequestAborted);

            async Task RelayAsync(WebSocket src, WebSocket dst, int oneWayDelayMs)
            {
                var rbuf = new byte[256 * 1024];
                while (src.State == WebSocketState.Open && dst.State == WebSocketState.Open && !ctx.RequestAborted.IsCancellationRequested)
                {
                    var res = await src.ReceiveAsync(rbuf, ctx.RequestAborted);
                    if (res.MessageType == WebSocketMessageType.Close)
                    {
                        if (dst.State == WebSocketState.Open)
                            await dst.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "RelayClose", CancellationToken.None);
                        break;
                    }
                    await Task.Delay(oneWayDelayMs, ctx.RequestAborted);
                    if (dst.State == WebSocketState.Open)
                        await dst.SendAsync(rbuf.AsMemory(0, res.Count), res.MessageType, res.EndOfMessage, ctx.RequestAborted);
                }
            }

            await Task.WhenAny(
                RelayAsync(clientSide, backendSide, 75),
                RelayAsync(backendSide, clientSide, 75));
        });
        await wanProxy.StartAsync();
        var wanWsUrl = wanProxy.Urls.First().Replace("http://", "ws://");

        using var wanWs = new ClientWebSocket();
        await wanWs.ConnectAsync(new Uri($"{wanWsUrl}/wan-ws/{draftIds[0]}"), CancellationToken.None);
        var wanPingRtts = new List<double>();
        var wanInputAcks = new List<double>();
        var wanPendingPings = new Dictionary<int, long>();
        var wanPendingCmds = new Dictionary<string, long>();
        var wanFrames = 0;
        var wanCts = new CancellationTokenSource();

        var wanRecv = Task.Run(async () =>
        {
            var rbuf = new byte[256 * 1024];
            try
            {
                while (!wanCts.IsCancellationRequested && wanWs.State == WebSocketState.Open)
                {
                    var r = await wanWs.ReceiveAsync(rbuf, wanCts.Token);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    if (r.MessageType == WebSocketMessageType.Binary) wanFrames++;
                    else if (r.MessageType == WebSocketMessageType.Text)
                    {
                        using var d = JsonDocument.Parse(Encoding.UTF8.GetString(rbuf, 0, r.Count));
                        var tp = d.RootElement.GetProperty("type").GetString();
                        if (tp == "pong" && d.RootElement.TryGetProperty("id", out var pe) && wanPendingPings.Remove(pe.GetInt32(), out var st))
                            wanPingRtts.Add((Stopwatch.GetTimestamp() - st) * 1000.0 / Stopwatch.Frequency);
                        else if (tp == "input_ack" && d.RootElement.TryGetProperty("id", out var ie) && wanPendingCmds.Remove(ie.GetString()!, out var ist))
                            wanInputAcks.Add((Stopwatch.GetTimestamp() - ist) * 1000.0 / Stopwatch.Frequency);
                    }
                }
            }
            catch { }
        });

        await Task.Delay(300);
        for (var i = 1; i <= 5; i++)
        {
            wanPendingPings[i] = Stopwatch.GetTimestamp();
            await wanWs.SendAsync(Encoding.UTF8.GetBytes($"{{\"type\":\"ping\",\"id\":{i}}}"), WebSocketMessageType.Text, true, CancellationToken.None);
            await Task.Delay(40);
        }
        for (var i = 1; i <= 5; i++)
        {
            var id = $"w-{i}";
            wanPendingCmds[id] = Stopwatch.GetTimestamp();
            await wanWs.SendAsync(Encoding.UTF8.GetBytes($"{{\"type\":\"type\",\"id\":\"{id}\",\"text\":\"B\"}}"), WebSocketMessageType.Text, true, CancellationToken.None);
            await Task.Delay(40);
        }
        var wanScrollStartFrames = wanFrames;
        var wanScrollSw = Stopwatch.StartNew();
        for (var i = 0; i < 30; i++)
        {
            await wanWs.SendAsync(Encoding.UTF8.GetBytes("{\"type\":\"wheel\",\"x\":400,\"y\":300,\"deltaX\":0,\"deltaY\":80}"), WebSocketMessageType.Text, true, CancellationToken.None);
            await Task.Delay(50);
        }
        wanScrollSw.Stop();
        await Task.Delay(300);
        var wanScrollFps = (wanFrames - wanScrollStartFrames) / Math.Max(0.5, wanScrollSw.Elapsed.TotalSeconds);

        _output.WriteLine($"BENCHMARK_150MS_WAN WsPingP50={Percentile(wanPingRtts, 0.5):F1}ms InputAckP50={Percentile(wanInputAcks, 0.5):F1}ms ScrollFps={wanScrollFps:F1}");
        Assert.True(wanPingRtts.Count >= 3);

        if (wanWs.State == WebSocketState.Open)
            await wanWs.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Done", CancellationToken.None);
        try { await wanRecv.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
        wanCts.Cancel();

        if (ws.State == WebSocketState.Open)
        {
            await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Done", CancellationToken.None);
        }
        try { await recvTask.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
        cts.Cancel();
        await browserSvc.CloseSessionAsync(draftIds[0], 1, "Operator");
        await browserSvc.CloseSessionAsync(draftIds[1], 1, "Operator");
        await browserSvc.CloseSessionAsync(draftIds[2], 1, "Operator");
    }
}
