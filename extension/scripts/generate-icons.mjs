import { mkdirSync, writeFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { deflateSync } from 'node:zlib';

function crc32(buf) {
  let c = 0xffffffff;
  for (let i = 0; i < buf.length; i += 1) {
    c ^= buf[i];
    for (let k = 0; k < 8; k += 1) {
      c = (c >>> 1) ^ (c & 1 ? 0xedb88320 : 0);
    }
  }
  return (c ^ 0xffffffff) >>> 0;
}

function chunk(type, data) {
  const len = Buffer.alloc(4);
  len.writeUInt32BE(data.length, 0);
  const typeBuf = Buffer.from(type, 'ascii');
  const crcBuf = Buffer.alloc(4);
  crcBuf.writeUInt32BE(crc32(Buffer.concat([typeBuf, data])), 0);
  return Buffer.concat([len, typeBuf, data, crcBuf]);
}

function pointInPolygon(px, py, poly) {
  let inside = false;
  for (let i = 0, j = poly.length - 1; i < poly.length; j = i++) {
    const [xi, yi] = poly[i];
    const [xj, yj] = poly[j];
    const intersect = yi > py !== yj > py && px < ((xj - xi) * (py - yi)) / (yj - yi + 1e-12) + xi;
    if (intersect) inside = !inside;
  }
  return inside;
}

function buildStarPolygon(cx, cy, outerR, innerR) {
  const pts = [];
  for (let i = 0; i < 10; i += 1) {
    const angle = -Math.PI / 2 + (i * Math.PI) / 5;
    const r = i % 2 === 0 ? outerR : innerR;
    pts.push([cx + Math.cos(angle) * r, cy + Math.sin(angle) * r]);
  }
  return pts;
}

function renderIconPng(size) {
  const raw = Buffer.alloc(size * (1 + size * 4));
  const radius = size * 0.22;
  // Left Navy band covers 48% width, Star centered at nx=0.25, ny=0.50 (or full Lone Star emblem centered cleanly)
  const star = buildStarPolygon(0.27, 0.50, 0.16, 0.065);

  for (let y = 0; y < size; y += 1) {
    const rowStart = y * (1 + size * 4);
    raw[rowStart] = 0;
    for (let x = 0; x < size; x += 1) {
      const idx = rowStart + 1 + x * 4;
      const dx = Math.max(radius - x - 0.5, 0, x + 0.5 - (size - radius));
      const dy = Math.max(radius - y - 0.5, 0, y + 0.5 - (size - radius));
      const inside = dx * dx + dy * dy <= radius * radius;
      if (!inside) {
        raw[idx] = 0;
        raw[idx + 1] = 0;
        raw[idx + 2] = 0;
        raw[idx + 3] = 0;
        continue;
      }

      const nx = (x + 0.5) / size;
      const ny = (y + 0.5) / size;

      // Crisp 1px-equivalent outer border ring in dark navy
      const onBorder = nx < 0.05 || nx > 0.95 || ny < 0.05 || ny > 0.95;
      if (onBorder) {
        raw[idx] = 0;
        raw[idx + 1] = 40;
        raw[idx + 2] = 104;
        raw[idx + 3] = 255;
        continue;
      }

      if (nx <= 0.52) {
        // Left field: Texas Navy (#002868) with white Lone Star
        if (pointInPolygon(nx, ny, star)) {
          raw[idx] = 255;
          raw[idx + 1] = 255;
          raw[idx + 2] = 255;
          raw[idx + 3] = 255;
        } else {
          raw[idx] = 0;
          raw[idx + 1] = 40;
          raw[idx + 2] = 104;
          raw[idx + 3] = 255;
        }
      } else if (ny <= 0.5) {
        // Top right field: crisp White
        raw[idx] = 248;
        raw[idx + 1] = 250;
        raw[idx + 2] = 252;
        raw[idx + 3] = 255;
      } else {
        // Bottom right field: Texas Crimson (#BF0A30)
        raw[idx] = 191;
        raw[idx + 1] = 10;
        raw[idx + 2] = 48;
        raw[idx + 3] = 255;
      }
    }
  }

  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(size, 0);
  ihdr.writeUInt32BE(size, 4);
  ihdr[8] = 8;
  ihdr[9] = 6;
  ihdr[10] = 0;
  ihdr[11] = 0;
  ihdr[12] = 0;

  return Buffer.concat([
    Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]),
    chunk('IHDR', ihdr),
    chunk('IDAT', deflateSync(raw)),
    chunk('IEND', Buffer.alloc(0))
  ]);
}

const outDir = resolve('public/icons');
mkdirSync(outDir, { recursive: true });
for (const size of [16, 48, 128]) {
  writeFileSync(resolve(outDir, `icon${size}.png`), renderIconPng(size));
}
console.log('Generated Texas Lone Star PNG icons (16, 48, 128).');
