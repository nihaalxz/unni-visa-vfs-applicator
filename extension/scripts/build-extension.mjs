import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = dirname(fileURLToPath(import.meta.url));
const rootDir = resolve(__dirname, '..');
const distDir = resolve(rootDir, 'dist');
const npmCmd = process.platform === 'win32' ? 'npx.cmd' : 'npx';

const modeArgIdx = process.argv.indexOf('--mode');
const mode = modeArgIdx >= 0 && process.argv[modeArgIdx + 1] ? process.argv[modeArgIdx + 1] : 'production';

function loadEnvFile(filePath) {
  if (!existsSync(filePath)) return {};
  const parsed = {};
  const lines = readFileSync(filePath, 'utf8').split(/\r?\n/);
  for (const raw of lines) {
    const line = raw.trim();
    if (!line || line.startsWith('#')) continue;
    const eq = line.indexOf('=');
    if (eq <= 0) continue;
    const key = line.slice(0, eq).trim();
    let val = line.slice(eq + 1).trim();
    if ((val.startsWith('"') && val.endsWith('"')) || (val.startsWith("'") && val.endsWith("'"))) {
      val = val.slice(1, -1);
    }
    parsed[key] = val;
  }
  return parsed;
}

const fileEnv = loadEnvFile(resolve(rootDir, `.env.${mode}`));
const buildEnv = { ...process.env };
for (const [k, v] of Object.entries(fileEnv)) {
  if (!buildEnv[k]) {
    buildEnv[k] = v;
  }
}

function runVite(args) {
  execFileSync(npmCmd, ['vite', ...args], {
    cwd: rootDir,
    stdio: 'inherit',
    env: buildEnv,
    shell: process.platform === 'win32'
  });
}

// 1. Build sidepanel, popup, and service-worker ES modules
runVite(['build', '--mode', mode]);

// 2. Build MV3 content script as self-contained IIFE (dist/content.js)
runVite(['build', '--config', 'vite.content.config.ts', '--mode', mode]);

// 3. Copy & parameterize manifest.json
const manifestPath = resolve(rootDir, 'manifest.json');
const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
const configuredApiUrl = buildEnv.VITE_API_BASE_URL?.trim();

if (configuredApiUrl) {
  try {
    const parsed = new URL(configuredApiUrl);
    const pattern = `${parsed.origin}/*`;
    const isLocalOrigin = parsed.hostname === 'localhost' || parsed.hostname === '127.0.0.1';
    if (mode === 'production' && !isLocalOrigin) {
      manifest.host_permissions = manifest.host_permissions.filter(
        (entry) => !entry.startsWith('http://localhost:') && !entry.startsWith('http://127.0.0.1:')
      );
    }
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

console.log(`Extension build complete (${mode}) -> dist/ [API=${configuredApiUrl || 'default'}]`);
