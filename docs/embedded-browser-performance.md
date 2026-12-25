# Embedded Browser Performance & Coolify Deployment Guide

## 1. Architecture Overview

The Texas External Applicator Portal (`https://unni.texastravels.cloud` + `https://api-unni.texastravels.cloud`) streams interactive Playwright Chromium sessions to operators via:

1. **Operator browser (`applications/[id]/+page.svelte` + `src/lib/remoteBrowser.ts`):**
   - Connects over `wss://api-unni.texastravels.cloud/ws/sessions/{draftId}?access_token=...`
   - Decodes binary JPEG frames onto an HTML `<canvas>` using `createImageBitmap` (latest-frame-only, stale sequence filtering, zero `Blob`/`ObjectURL` churn).
   - Batches trackpad/mouse `wheel` deltas (~16 ms / `requestAnimationFrame`), disables `mousemove` hover streaming by default (`Hover: Off`), and forwards keyboard/quick-input commands.
2. **API & Playwright Session Host (`ApplicatorBrowserSessionService.cs` + `BrowserPerformanceSupport.cs`):**
   - Maintains a shared headless Chromium process with isolated `IBrowserContext` per draft.
   - Captures frames via CDP `Page.startScreencast`, acknowledges `Page.screencastFrameAck` immediately before decoding/sending, coalesces bursts via `AdaptiveFramePacer` (with trailing final-frame delivery), and writes serialized latest-frame-only packets per `ClientConnection`.
   - Separates WebSocket frame reception (`EndOfMessage` reassembly up to `MaxIncomingMessageBytes`) from an ordered `InputCommandCoalescer` worker (`ping`/`pong` and `frame_ack` bypass the browser input queue).

---

## 2. Identified Bottlenecks & Implemented Optimizations

- **Unthrottled input/queue starvation & WS close race:** Separated WebSocket receive loop from execution; added bounded `InputCommandCoalescer` (coalescing `mousemove` and adjacent `wheel` only when no click/key intervenes) and fixed `CloseSafeAsync` ordering before `ClientConnection.Dispose()`.
- **Oversized/unpaced screencasts & wasted Base64 decoding:** Set leaner defaults (`960x640`, `DeviceScaleFactor=1.0`, JPEG `ScreencastQuality=48`), deferred Base64 decoding until a frame passes pacing, and added trailing timer flush so the final post-scroll frame is never lost.
- **Dropdown detection `float` serialization & extra roundtrips:** Consolidated `MainFrame` hit-test + metadata extraction into a single JS evaluation passing `(double)x, (double)y` (fixing `TypeError: non-finite double` on `<select>` clicks) and fast-exiting non-select clicks.
- **Sequential session startup HTTP calls:** `handleStartSession()` now opens the WebSocket immediately after `POST /session/start` and fetches draft metadata concurrently without letting stale HTTP responses overwrite newer WebSocket status updates.
- **Direct CDP input & canvas rendering:** Mouse, wheel, and quick-text actions dispatch directly via `Cdp.SendAsync("Input.dispatchMouseEvent" / "Input.insertText")` and render via `<canvas>` + `createImageBitmap`.

---

## 3. Effective Production Configuration & Supported Environment Variables

All options sit under the `ApplicatorBrowser` configuration section (use `__` in Coolify environment variables):

| Environment Variable | Default | Bounds | Purpose |
|---|---:|---|---|
| `ApplicatorBrowser__Headless` | `true` | `true/false` | Run Chromium headless in Linux Docker |
| `ApplicatorBrowser__ViewportWidth` | `960` | `640–2560` | Remote Chromium viewport width (px) |
| `ApplicatorBrowser__ViewportHeight` | `640` | `480–1600` | Remote Chromium viewport height (px) |
| `ApplicatorBrowser__DeviceScaleFactor` | `1.0` | `1.0–3.0` | DPR multiplier (keep `1.0` on CPU-only VPS) |
| `ApplicatorBrowser__ScreencastQuality` | `48` | `35–95` | JPEG compression quality |
| `ApplicatorBrowser__MaxStreamingFps` | `20` | `Min–60` | Target ceiling during bursts/scrolling |
| `ApplicatorBrowser__ReducedStreamingFps` | `12` | `Min–Max` | Stepped-down FPS under congestion |
| `ApplicatorBrowser__MinStreamingFps` | `8` | `1–30` | Floor FPS under severe WAN congestion |
| `ApplicatorBrowser__AdaptiveStreaming` | `true` | `true/false` | Hysteresis FPS stepping (`20 ↔ 12 ↔ 8`) |
| `ApplicatorBrowser__EnablePerformanceDiagnostics` | `false` | `true/false` | Enables backend monotonic p50/p95 samplers |
| `ApplicatorBrowser__EnableClientFrameFeedback` | `false` | `true/false` | Negotiates `'TXF1'` seq header + `frame_ack` |
| `ApplicatorBrowser__DisableGpu` | `true` | `true/false` | Passes `--disable-gpu` to Chromium |
| `ApplicatorBrowser__DisableDevShmUsage` | `true` | `true/false` | Passes `--disable-dev-shm-usage` |
| `ApplicatorBrowser__IdleTimeoutMinutes` | `10` | `2–180` | Idle session cleanup threshold |
| `ApplicatorBrowser__WebSocketSendTimeoutSeconds` | `10` | `2–60` | Per-send timeout to isolate stalled clients |
| `ApplicatorBrowser__InputQueueCapacity` | `64` | `16–256` | Max buffered ordered browser commands |
| `ApplicatorBrowser__MaxIncomingMessageBytes` | `65536` | `4096–262144` | Max WebSocket incoming JSON size |
| `ApplicatorBrowser__WheelBatchIntervalMs` | `16` | `8–100` | Frontend wheel coalescing window |

### Recommended Coolify Environment Variables (`applicator_backend`)

```env
ASPNETCORE_ENVIRONMENT=Production
ApplicatorBrowser__Headless=true
ApplicatorBrowser__ViewportWidth=960
ApplicatorBrowser__ViewportHeight=640
ApplicatorBrowser__DeviceScaleFactor=1.0
ApplicatorBrowser__ScreencastQuality=48
ApplicatorBrowser__MaxStreamingFps=20
ApplicatorBrowser__ReducedStreamingFps=12
ApplicatorBrowser__MinStreamingFps=8
ApplicatorBrowser__AdaptiveStreaming=true
ApplicatorBrowser__EnablePerformanceDiagnostics=false
ApplicatorBrowser__EnableClientFrameFeedback=false
ApplicatorBrowser__DisableGpu=true
ApplicatorBrowser__DisableDevShmUsage=true
ApplicatorBrowser__IdleTimeoutMinutes=10
```

> **Important:** If you previously added `ApplicatorBrowser__ViewportWidth=1600`, `DeviceScaleFactor=2.0`, or `ScreencastQuality=92` in Coolify, delete or update those overrides so the leaner defaults take effect.

---

## 4. Coolify & Docker Shared Memory Recommendations

- Chromium uses `/dev/shm` heavily; Docker defaults to `64m`, which can cause renderer crashes if `--disable-dev-shm-usage` is disabled.
- Keep `ApplicatorBrowser__DisableDevShmUsage=true` unless you explicitly configure `--shm-size=512m` in Docker run options / Custom Docker Options in Coolify (or `shm_size: '512m'` in a Compose definition).
- Do not add additional sandbox-disabling flags beyond the existing `--no-sandbox` required in unprivileged Docker containers unless running a seccomp-enabled Chromium sandbox profile.

---

## 5. Verification & Troubleshooting Commands

### A. Container-Level Commands (Coolify → `applicator_backend` → Terminal)

Verify effective browser environment overrides:
```bash
printenv | grep -E '^ApplicatorBrowser__(ViewportWidth|ViewportHeight|DeviceScaleFactor|ScreencastQuality|MaxStreamingFps|MinStreamingFps|AdaptiveStreaming|EnablePerformanceDiagnostics)='
```

Inspect container cgroup CPU, memory, and `/dev/shm`:
```bash
cat /sys/fs/cgroup/cpu.max
cat /sys/fs/cgroup/cpu.stat
cat /sys/fs/cgroup/memory.max
cat /sys/fs/cgroup/memory.current
df -h /dev/shm
```

### B. Host-Level Commands (Coolify Main Sidebar → Terminal → `localhost`)

Check deployed commit inside running container labels or Coolify Deployment History UI, and inspect per-container CPU/RAM pressure:
```bash
docker stats --no-stream --format "table {{.Name}}\t{{.CPUPerc}}\t{{.MemUsage}}"
```

### C. Verifying Startup Config & Diagnostics

1. **Startup log:** In `applicator_backend` **Runtime Logs**, look for:
   `ApplicatorBrowser initialized (Version=..., Viewport=960x640, Scale=1, JpegQuality=48, ...)`
2. **Enable live UI telemetry:** Click the **Perf** button in the embedded browser toolbar (hidden by default). It updates once per second showing:
   `RTT <ms> | FPS <rendered> (rx <received>) | <KB>/frame | <Mbps> | Dropped <count> | Decode <ms> | Connected`
3. **Backend snapshot:** With `EnablePerformanceDiagnostics=true`, authenticated requests to `GET /api/drafts/session/diagnostics` return rolling p50/p95 timings (`SessionInitMs`, `TimeToFirstFrameMs`, `InputQueueWaitMs`, `CdpAckMs`, `Base64DecodeMs`, `WebSocketSendMs`).
4. **Chrome DevTools check (`F12 → Network → WS`):**
   - Look at `1?access_token=...` → **Messages**: verify binary frames are ~20–60 KB and `ping`/`pong` messages complete near your ISP-to-VPS ping (`~135–196 ms` on Hostinger KVM4 from Bahrain).
5. **Active scrolling FPS & buffering check:** Scroll steadily for 5 seconds with **Perf** open; rendered FPS should hold ~10–20 FPS and `Dropped` should stabilize once scrolling stops (no lingering backlog).

### D. Troubleshooting & Rollback

- **Slow clicks/typing despite low VPS CPU:** Check **Perf → RTT**. If RTT is `130–200 ms`, every server-rendered interaction pays `~2 × RTT` (`260–400 ms` total). Keep **Hover: Off** and use the **Fast Local Input** bar above the canvas for CAPTCHA/text entry.
- **CPU throttling:** Check `cat /sys/fs/cgroup/cpu.stat` (`nr_throttled` / `throttled_usec`) inside the container and `docker stats --no-stream` on the host. Reduce `MaxStreamingFps` to `12` and `ScreencastQuality` to `40`, or enable `EnableClientFrameFeedback=true`.
- **Multi-session benchmarking:** Run the synthetic local benchmark suite:
  ```bash
  dotnet test backend/tests/TexasApplicatorPortal.UnitTests/TexasApplicatorPortal.UnitTests.csproj -c Release --filter Category=Benchmark --logger "console;verbosity=detailed"
  ```
- **Rollback:** In Coolify → **Deployment history**, redeploy the previous known-good commit (`78f89c1` or `c89b853`), or revert with `git revert` if needed.

---

## 6. Remaining WAN Limitations & When WebRTC Is Justified

- Over a **~135–196 ms WAN RTT**, an application streaming independent JPEG screenshots over WebSocket has a physical `~250–450 ms` interaction-to-visual-feedback floor regardless of VPS CPU headroom.
- **WebRTC (H.264/VP8 MediaStream)** would be justified if operators perform heavy video/drag-and-drop workflows continuously in remote sessions and cannot use the built-in `LocalBrowser` Chrome Extension (`extension/`) or relocate the browser container to a closer region (`< 30 ms` RTT). For form-prefilled Pay & Print workflows, `LocalBrowser` + Extension or the Fast Local Input bar already eliminates per-keystroke WAN lag without WebRTC complexity.
