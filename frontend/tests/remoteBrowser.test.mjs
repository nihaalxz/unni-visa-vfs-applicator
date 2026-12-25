import test from 'node:test';
import assert from 'node:assert/strict';
import {
	LatestFrameCanvasRenderer,
	normalizeWheelDelta,
	parseIncomingBinaryFrame,
	QuickInputTracker,
	RemoteDiagnosticsTracker,
	WheelBatcher
} from '../src/lib/remoteBrowser.ts';

test('parseIncomingBinaryFrame supports both raw JPEG and TXF1 sequence headers', () => {
	const rawJpeg = new Uint8Array([0xff, 0xd8, 0xff, 0xe0, 0x01, 0x02]).buffer;
	const parsedRaw = parseIncomingBinaryFrame(rawJpeg);
	assert.equal(parsedRaw.seq, null);
	assert.equal(parsedRaw.jpegBuffer.byteLength, 6);

	const framed = new ArrayBuffer(12);
	const bytes = new Uint8Array(framed);
	bytes.set([0x54, 0x58, 0x46, 0x31], 0); // 'TXF1'
	new DataView(framed, 4, 4).setUint32(0, 77, false);
	bytes.set([0xff, 0xd8, 0xff, 0xd9], 8);

	const parsedFramed = parseIncomingBinaryFrame(framed);
	assert.equal(parsedFramed.seq, 77);
	assert.equal(parsedFramed.jpegBuffer.byteLength, 4);
});

test('WheelBatcher normalizes deltaMode, skips zero deltas, and flushes cleanly before clicks', async () => {
	assert.equal(normalizeWheelDelta(3, 1, 640), 120); // lines * 40
	assert.equal(normalizeWheelDelta(1, 2, 700), 700); // page
	assert.equal(normalizeWheelDelta(0, 0, 640), 0);

	const flushed = [];
	const batcher = new WheelBatcher((payload) => flushed.push(payload), 25, false);

	batcher.enqueue(100, 200, 0, 0);
	assert.equal(flushed.length, 0);

	batcher.enqueue(100, 200, 5, 60, 0, 640);
	batcher.enqueue(110, 210, 3, 40, 0, 640);
	assert.equal(flushed.length, 0);

	batcher.flushNow();
	assert.equal(flushed.length, 1);
	assert.deepEqual(flushed[0], { x: 110, y: 210, deltaX: 8, deltaY: 100 });

	// Reset prevents deferred flush after disconnect
	batcher.enqueue(10, 10, 0, 50);
	batcher.reset();
	await new Promise((r) => setTimeout(r, 40));
	assert.equal(flushed.length, 1);
});

test('RemoteDiagnosticsTracker measures RTT and 1Hz metrics with monotonic clock', () => {
	let nowMs = 1000;
	const tracker = new RemoteDiagnosticsTracker(() => nowMs);
	tracker.setEnabled(true);
	tracker.setConnected(true);
	tracker.markSessionStartRequested();

	const ping = tracker.createPing();
	assert.ok(ping && ping.type === 'ping');

	nowMs += 142;
	const rtt = tracker.handlePong(ping.id);
	assert.equal(rtt, 142);

	tracker.markUserInputSent();
	nowMs += 80;
	tracker.recordFrameReceived(32 * 1024);
	tracker.recordFrameRendered(3.2, 0.8);

	nowMs += 920;
	const snap = tracker.sampleAndResetWindow();
	assert.equal(snap.rttMs, 142);
	assert.equal(snap.avgFrameKb, 32);
	assert.equal(snap.timeToFirstFrameMs, 222);
	assert.equal(snap.lastInputToFrameMs, 80);
	assert.equal(snap.connected, true);
});

test('QuickInputTracker enforces single in-flight delivery and preserves failed input without replay', () => {
	const qt = new QuickInputTracker();
	const cmd1 = qt.beginSend();
	assert.ok(cmd1);
	assert.equal(qt.beginSend(), null); // prevents duplicate while in-flight

	assert.equal(qt.handleAck(cmd1.id, 'overloaded'), 'failed');
	assert.equal(qt.isSending(), false);

	const cmd2 = qt.beginSend();
	assert.ok(cmd2);
	assert.equal(qt.handleAck(cmd2.id, 'ok'), 'delivered');

	const cmd3 = qt.beginSend();
	assert.ok(cmd3);
	assert.equal(qt.handleDisconnect(), 'failed');
});

test('LatestFrameCanvasRenderer drops intermediate queued frames and always closes bitmaps', async () => {
	let closedCount = 0;
	let renderedSeqs = [];
	let dropped = 0;
	let resolveFirst;

	const firstGate = new Promise((r) => {
		resolveFirst = r;
	});

	const renderer = new LatestFrameCanvasRenderer({
		onFrameDropped: () => {
			dropped++;
		},
		onFrameRendered: (_dec, _draw, seq) => {
			renderedSeqs.push(seq);
		},
		decoder: {
			decode: async (buf) => {
				const tag = new Uint8Array(buf)[0];
				if (tag === 1) await firstGate;
				return {
					width: 100,
					height: 100,
					close: () => {
						closedCount++;
					}
				};
			}
		}
	});

	const frame1 = { seq: 1, jpegBuffer: new Uint8Array([1]).buffer };
	const frame2 = { seq: 2, jpegBuffer: new Uint8Array([2]).buffer };
	const frame3 = { seq: 3, jpegBuffer: new Uint8Array([3]).buffer };
	const stale = { seq: 2, jpegBuffer: new Uint8Array([4]).buffer };

	renderer.enqueue(frame1);
	renderer.enqueue(frame2);
	renderer.enqueue(frame3); // overwrites frame2 while frame1 is decoding

	resolveFirst();
	await new Promise((r) => setTimeout(r, 25));

	// Frame 1 bitmap closed, frame 2 discarded before decode, frame 3 rendered
	// Wait: when frame3 arrived during frame1's decode, frame1 was dropped before draw, then frame3 rendered!
	assert.equal(closedCount, 2);
	assert.ok(dropped >= 1);
	assert.ok(renderedSeqs.includes(3));

	// Stale seq <= 3 rejected immediately
	const beforeDrop = dropped;
	renderer.enqueue(stale);
	assert.equal(dropped, beforeDrop + 1);
	renderer.destroy();
});
