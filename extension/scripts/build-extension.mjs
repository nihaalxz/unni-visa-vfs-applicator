import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = dirname(fileURLToPath(import.meta.url));
const rootDir = resolve(__dirname, '..');
const distDir = resolve(rootDir, 'dist');
const npmCmd = process.platform === 'win32' ? 'npx.cmd' : 'npx';

function runVite(args) {
  execFileSync(npmCmd, ['vite', ...args], {
    cwd: rootDir,
    stdio: 'inherit',
    shell: process.platform === 'win32'
  });
}

// 1. Build sidepanel, popup, and service-worker ES modules
runVite(['build']);

// 2. Build MV3 content script as self-contained IIFE (dist/content.js)
runVite(['build', '--config', 'vite.content.config.ts']);

// 3. Copy & parameterize manifest.json (append optional VITE_API_ORIGIN host permission)
const manifestPath = resolve(rootDir, 'manifest.json');
const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
const extraApiOrigin = process.env.VITE_API_BASE_URL?.trim();
if (extraApiOrigin) {
  try {
    const parsed = new URL(extraApiOrigin);
    const pattern = `${parsed.origin}/*`;
    if (!manifest.host_permissions.includes(pattern)) {
      manifest.host_permissions.unshift(pattern);
    }
  } catch {
    // ignore malformed env override during build
  }
}

mkdirSync(distDir, { recursive: true });
writeFileSync(resolve(distDir, 'manifest.json'), `${JSON.stringify(manifest, null, 2)}\n`, 'utf8');

// 4. Copy icons and company logo into dist/
const logoSrc = resolve(rootDir, 'public', 'texas-logo.png');
if (existsSync(logoSrc)) {
  copyFileSync(logoSrc, resolve(distDir, 'texas-logo.png'));
}
const iconsDest = resolve(distDir, 'icons');
mkdirSync(iconsDest, { recursive: true });
for (const size of [16, 48, 128]) {
  const src = resolve(rootDir, 'public', 'icons', `icon${size}.png`);
  if (existsSync(src)) {
    copyFileSync(src, resolve(iconsDest, `icon${size}.png`));
  }
}

console.log('Extension build complete -> dist/');
