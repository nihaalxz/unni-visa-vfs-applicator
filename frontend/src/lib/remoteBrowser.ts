export interface ParsedBinaryFrame {
	seq: number | null;
	jpegBuffer: ArrayBuffer;
}

/**
 * Parses either raw JPEG binary payloads or optional 'TXF1' + uint32 sequence framed payloads.
 */
export function parseIncomingBinaryFrame(data: ArrayBuffer): ParsedBinaryFrame {
	if (data.byteLength >= 8) {
		const bytes = new Uint8Array(data, 0, 4);
		if (bytes[0] === 0x54 && bytes[1] === 0x58 && bytes[2] === 0x46 && bytes[3] === 0x31) {
			const view = new DataView(data, 4, 4);
			const seq = view.getUint32(0, false);
			return { seq, jpegBuffer: data.slice(8) };
		}
	}
	return { seq: null, jpegBuffer: data };
}

export function normalizeWheelDelta(
	delta: number,
	deltaMode: number,
	viewportHeight = 640
): number {
	if (!Number.isFinite(delta) || delta === 0) return 0;
	if (deltaMode === 1) return delta * 40; // DOM_DELTA_LINE
	if (deltaMode === 2) return delta * Math.max(240, viewportHeight); // DOM_DELTA_PAGE
	return delta;
}

export interface WheelFlushPayload {
	x: number;
	y: number;
	deltaX: number;
	deltaY: number;
}

/**
 * Coalesces rapid trackpad/mouse wheel ticks over ~16ms (or rAF) while preserving ordering
 * by allowing callers to flush pending scroll deltas immediately before clicks or key presses.
 */
export class WheelBatcher {
	private pendingDx = 0;
	private pendingDy = 0;
	private lastX = 0;
	private lastY = 0;
	private timerId: ReturnType<typeof setTimeout> | null = null;
	private rafId: number | null = null;
	private intervalMs: number;
	private readonly onFlush: (payload: WheelFlushPayload) => void;
	private readonly useRaf: boolean;

	constructor(onFlush: (payload: WheelFlushPayload) => void, intervalMs = 16, useRaf = true) {
		this.onFlush = onFlush;
		this.intervalMs = Math.max(8, Math.min(100, intervalMs));
		this.useRaf = useRaf && typeof requestAnimationFrame === 'function';
	}

	setIntervalMs(ms: number): void {
		if (Number.isFinite(ms)) {
			this.intervalMs = Math.max(8, Math.min(100, ms));
		}
	}

	enqueue(x: number, y: number, deltaX: number, deltaY: number, deltaMode = 0, viewportHeight = 640): void {
		const dx = normalizeWheelDelta(deltaX, deltaMode, viewportHeight);
		const dy = normalizeWheelDelta(deltaY, deltaMode, viewportHeight);
		if (dx === 0 && dy === 0) return;

		this.lastX = x;
		this.lastY = y;
		this.pendingDx += dx;
		this.pendingDy += dy;

		if (this.timerId !== null || this.rafId !== null) return;

		if (this.useRaf && this.intervalMs <= 20) {
			this.rafId = requestAnimationFrame(() => {
				this.rafId = null;
				this.flushNow();
			});
		} else {
			this.timerId = setTimeout(() => {
				this.timerId = null;
				this.flushNow();
			}, this.intervalMs);
		}
	}

	flushNow(): void {
		if (this.timerId !== null) {
			clearTimeout(this.timerId);
			this.timerId = null;
		}
		if (this.rafId !== null && typeof cancelAnimationFrame === 'function') {
			cancelAnimationFrame(this.rafId);
			this.rafId = null;
		}

		const dx = Math.round(this.pendingDx);
		const dy = Math.round(this.pendingDy);
		this.pendingDx = 0;
		this.pendingDy = 0;

		if (dx !== 0 || dy !== 0) {
			this.onFlush({ x: this.lastX, y: this.lastY, deltaX: dx, deltaY: dy });
		}
	}

	reset(): void {
		if (this.timerId !== null) {
			clearTimeout(this.timerId);
			this.timerId = null;
		}
		if (this.rafId !== null && typeof cancelAnimationFrame === 'function') {
			cancelAnimationFrame(this.rafId);
			this.rafId = null;
		}
		this.pendingDx = 0;
		this.pendingDy = 0;
	}
}

export interface DiagnosticsSnapshot {
	rttMs: number | null;
	renderedFps: number;
	receivedFps: number;
	avgFrameKb: number;
	bandwidthMbps: number;
	droppedFrames: number;
	avgDecodeMs: number;
	avgDrawMs: number;
	timeToFirstFrameMs: number | null;
	lastInputToFrameMs: number | null;
	connected: boolean;
}

/**
 * Lightweight 1Hz rolling telemetry collector using monotonic performance.now() exclusively.
 * Never subtracts clocks across client and server.
 */
export class RemoteDiagnosticsTracker {
	private enabled = false;
	private connected = false;
	private nextPingId = 1;
	private pendingPings = new Map<number, number>();
	private lastRttMs: number | null = null;

	private sessionStartAt: number | null = null;
	private timeToFirstFrameMs: number | null = null;
	private lastInputAt: number | null = null;
	private lastInputToFrameMs: number | null = null;

	private winStartAt = 0;
	private winFramesReceived = 0;
	private winFramesRendered = 0;
	private winBytesReceived = 0;
	private winDecodeMs = 0;
	private winDrawMs = 0;
	private totalDropped = 0;

	private readonly clock: () => number;

	constructor(clock: () => number = () => performance.now()) {
		this.clock = clock;
		this.winStartAt = this.clock();
	}

	setEnabled(enabled: boolean): void {
		this.enabled = enabled;
		if (!enabled) {
			this.pendingPings.clear();
		}
	}

	isEnabled(): boolean {
		return this.enabled;
	}

	markSessionStartRequested(): void {
		this.sessionStartAt = this.clock();
		this.timeToFirstFrameMs = null;
		this.lastInputToFrameMs = null;
	}

	setConnected(connected: boolean): void {
		this.connected = connected;
		if (!connected) {
			this.pendingPings.clear();
		}
	}

	createPing(): { type: 'ping'; id: number } | null {
		if (!this.enabled || !this.connected) return null;
		const now = this.clock();

		for (const [id, sentAt] of this.pendingPings) {
			if (now - sentAt > 10_000) {
				this.pendingPings.delete(id);
			}
		}

		if (this.pendingPings.size >= 8) {
			const oldestKey = this.pendingPings.keys().next().value;
			if (oldestKey !== undefined) this.pendingPings.delete(oldestKey);
		}

		const id = this.nextPingId++;
		this.pendingPings.set(id, now);
		return { type: 'ping', id };
	}

	handlePong(id: number): number | null {
		const sentAt = this.pendingPings.get(id);
		if (sentAt === undefined) return null;
		this.pendingPings.delete(id);
		const rtt = Math.max(0, Math.round(this.clock() - sentAt));
		this.lastRttMs = rtt;
		return rtt;
	}

	markUserInputSent(): void {
		if (!this.enabled) return;
		this.lastInputAt = this.clock();
	}

	recordFrameReceived(byteLength: number): void {
		if (!this.enabled) return;
		this.winFramesReceived++;
		this.winBytesReceived += byteLength;
	}

	recordFrameDropped(count = 1): void {
		if (!this.enabled) return;
		this.totalDropped += count;
	}

	recordFrameRendered(decodeMs: number, drawMs: number): void {
		const now = this.clock();
		if (this.sessionStartAt !== null && this.timeToFirstFrameMs === null) {
			this.timeToFirstFrameMs = Math.round(now - this.sessionStartAt);
		}
		if (!this.enabled) return;

		this.winFramesRendered++;
		this.winDecodeMs += decodeMs;
		this.winDrawMs += drawMs;

		if (this.lastInputAt !== null) {
			const delta = now - this.lastInputAt;
			if (delta >= 0 && delta < 5000) {
				this.lastInputToFrameMs = Math.round(delta);
			}
			this.lastInputAt = null;
		}
	}

	sampleAndResetWindow(): DiagnosticsSnapshot {
		const now = this.clock();
		const elapsedSec = Math.max(0.25, (now - this.winStartAt) / 1000);
		const renderedFps = Math.round(this.winFramesRendered / elapsedSec);
		const receivedFps = Math.round(this.winFramesReceived / elapsedSec);
		const avgFrameKb =
			this.winFramesReceived > 0
				? Math.round((this.winBytesReceived / this.winFramesReceived / 1024) * 10) / 10
				: 0;
		const bandwidthMbps =
			Math.round(((this.winBytesReceived * 8) / elapsedSec / 1_000_000) * 100) / 100;
		const avgDecodeMs =
			this.winFramesRendered > 0
				? Math.round((this.winDecodeMs / this.winFramesRendered) * 10) / 10
				: 0;
		const avgDrawMs =
			this.winFramesRendered > 0
				? Math.round((this.winDrawMs / this.winFramesRendered) * 10) / 10
				: 0;

		this.winStartAt = now;
		this.winFramesReceived = 0;
		this.winFramesRendered = 0;
		this.winBytesReceived = 0;
		this.winDecodeMs = 0;
		this.winDrawMs = 0;

		return {
			rttMs: this.lastRttMs,
			renderedFps,
			receivedFps,
			avgFrameKb,
			bandwidthMbps,
			droppedFrames: this.totalDropped,
			avgDecodeMs,
			avgDrawMs,
			timeToFirstFrameMs: this.timeToFirstFrameMs,
			lastInputToFrameMs: this.lastInputToFrameMs,
			connected: this.connected
		};
	}

	reset(): void {
		this.pendingPings.clear();
		this.lastRttMs = null;
		this.timeToFirstFrameMs = null;
		this.lastInputToFrameMs = null;
		this.winStartAt = this.clock();
		this.winFramesReceived = 0;
		this.winFramesRendered = 0;
		this.winBytesReceived = 0;
		this.winDecodeMs = 0;
		this.winDrawMs = 0;
		this.totalDropped = 0;
	}
}

export type QuickInputDeliveryState = 'idle' | 'sending' | 'delivered' | 'failed';

/**
 * Tracks explicit quick-input commands with delivery acknowledgement and failure retention.
 * Never replays unsent commands automatically after reconnect.
 */
export class QuickInputTracker {
	private nextId = 1;
	private pendingId: string | null = null;
	private state: QuickInputDeliveryState = 'idle';

	beginSend(): { id: string } | null {
		if (this.pendingId !== null) return null; // Prevent duplicate in-flight delivery
		const id = `qi-${this.nextId++}`;
		this.pendingId = id;
		this.state = 'sending';
		return { id };
	}

	handleAck(id: string, status: string): QuickInputDeliveryState {
		if (this.pendingId !== id) return this.state;
		this.pendingId = null;
		this.state = status === 'ok' ? 'delivered' : 'failed';
		return this.state;
	}

	handleDisconnect(): QuickInputDeliveryState {
		if (this.pendingId !== null) {
			this.pendingId = null;
			this.state = 'failed';
		}
		return this.state;
	}

	getState(): QuickInputDeliveryState {
		return this.state;
	}

	isSending(): boolean {
		return this.pendingId !== null;
	}
}

export interface CanvasDecoderAdapter {
	decode(jpegBuffer: ArrayBuffer): Promise<{ width: number; height: number; close(): void }>;
}

/**
 * Latest-frame-only canvas renderer with cached 2D context, stale sequence rejection,
 * single in-flight decode guard, and reliable ImageBitmap disposal.
 */
export class LatestFrameCanvasRenderer {
	private canvas: HTMLCanvasElement | null = null;
	private ctx: CanvasRenderingContext2D | null = null;
	private pendingFrame: ParsedBinaryFrame | null = null;
	private decoding = false;
	private lastRenderedSeq = -1;
	private destroyed = false;

	private readonly callbacks: {
		onFirstFrame?: () => void;
		onFrameDropped?: () => void;
		onFrameRendered?: (decodeMs: number, drawMs: number, seq: number | null) => void;
		decoder?: CanvasDecoderAdapter;
	};

	constructor(
		callbacks: {
			onFirstFrame?: () => void;
			onFrameDropped?: () => void;
			onFrameRendered?: (decodeMs: number, drawMs: number, seq: number | null) => void;
			decoder?: CanvasDecoderAdapter;
		} = {}
	) {
		this.callbacks = callbacks;
	}

	attachCanvas(el: HTMLCanvasElement | null): void {
		if (this.canvas !== el) {
			this.canvas = el;
			this.ctx = null;
		}
	}

	enqueue(frame: ParsedBinaryFrame): void {
		if (this.destroyed) return;
		if (frame.seq !== null && frame.seq <= this.lastRenderedSeq) {
			this.callbacks.onFrameDropped?.();
			return;
		}
		if (this.pendingFrame !== null) {
			this.callbacks.onFrameDropped?.();
		}
		this.pendingFrame = frame;
		if (!this.decoding) {
			void this.drainLoop();
		}
	}

	private async drainLoop(): Promise<void> {
		if (this.decoding || this.destroyed) return;
		this.decoding = true;
		try {
			while (this.pendingFrame !== null && !this.destroyed) {
				const current = this.pendingFrame;
				this.pendingFrame = null;

				if (current.seq !== null && current.seq <= this.lastRenderedSeq) {
					this.callbacks.onFrameDropped?.();
					continue;
				}

				const decodeStart = performance.now();
				const bitmap = this.callbacks.decoder
					? await this.callbacks.decoder.decode(current.jpegBuffer)
					: await createImageBitmap(new Blob([current.jpegBuffer], { type: 'image/jpeg' }));
				const decodeMs = performance.now() - decodeStart;

				try {
					if (this.destroyed) continue;

					// If a newer frame arrived while decoding, drop this stale bitmap before painting.
					if (this.pendingFrame !== null) {
						this.callbacks.onFrameDropped?.();
						continue;
					}

					const drawStart = performance.now();
					const canvas = this.canvas;
					if (canvas) {
						if (canvas.width !== bitmap.width || canvas.height !== bitmap.height) {
							canvas.width = bitmap.width;
							canvas.height = bitmap.height;
						}
						const ctx = this.ctx ?? (this.ctx = canvas.getContext('2d', { alpha: false }));
						if (ctx) {
							ctx.drawImage(bitmap as unknown as CanvasImageSource, 0, 0);
						}
					}
					const drawMs = performance.now() - drawStart;

					if (current.seq !== null) {
						this.lastRenderedSeq = current.seq;
					}
					if (this.lastRenderedSeq <= 1) {
						this.callbacks.onFirstFrame?.();
					}
					this.callbacks.onFrameRendered?.(decodeMs, drawMs, current.seq);
				} finally {
					bitmap.close();
				}
			}
		} catch {
			// Ignore transient decode failure on partial/interrupted frame
		} finally {
			this.decoding = false;
			if (this.pendingFrame !== null && !this.destroyed) {
				void this.drainLoop();
			}
		}
	}

	reset(): void {
		this.pendingFrame = null;
		this.lastRenderedSeq = -1;
		if (this.canvas) {
			const ctx = this.ctx ?? this.canvas.getContext('2d', { alpha: false });
			if (ctx) ctx.clearRect(0, 0, this.canvas.width, this.canvas.height);
		}
	}

	destroy(): void {
		this.destroyed = true;
		this.reset();
		this.canvas = null;
		this.ctx = null;
	}
}
