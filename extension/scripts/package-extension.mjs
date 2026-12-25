import { execFileSync } from 'node:child_process';
import { existsSync, rmSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = dirname(fileURLToPath(import.meta.url));
const rootDir = resolve(__dirname, '..');
const distDir = resolve(rootDir, 'dist');
const zipPath = resolve(rootDir, 'texas-applicator-assistant.zip');

if (!existsSync(distDir)) {
  throw new Error('dist/ directory not found. Run npm run build first.');
}

if (existsSync(zipPath)) {
  rmSync(zipPath, { force: true });
}

if (process.platform === 'win32') {
  execFileSync(
    'powershell.exe',
    [
      '-NoProfile',
      '-Command',
      `Compress-Archive -Path '${distDir}\\*' -DestinationPath '${zipPath}' -CompressionLevel Optimal -Force`
    ],
    { stdio: 'inherit' }
  );
} else {
  execFileSync('zip', ['-r', '-q', zipPath, '.'], { cwd: distDir, stdio: 'inherit' });
}

console.log(`Packaged extension archive -> ${zipPath}`);
