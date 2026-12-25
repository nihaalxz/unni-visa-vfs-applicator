export const APPROVED_TASHEER_ORIGIN = 'https://connect.tasheer.com';
export const APPROVED_TASHEER_PATH_PREFIX = '/appointment-services/';

/**
 * Validates whether a URL belongs exclusively to an approved HTTPS Tasheer booking path.
 * Also supports local test fixture validation ONLY when explicitly passed allowTestFixture=true
 * inside isolated automated test harnesses.
 */
export function isApprovedTasheerUrl(rawUrl: string | null | undefined, allowTestFixture = false): boolean {
  if (!rawUrl || typeof rawUrl !== 'string') return false;
  try {
    const parsed = new URL(rawUrl);
    if (allowTestFixture && (parsed.protocol === 'http:' || parsed.protocol === 'file:') && (parsed.hostname === '127.0.0.1' || parsed.hostname === 'localhost')) {
      return true;
    }
    if (parsed.protocol !== 'https:') return false;
    if (parsed.hostname.toLowerCase() !== 'connect.tasheer.com') return false;
    if (parsed.port && parsed.port !== '443') return false;
    return parsed.pathname.startsWith(APPROVED_TASHEER_PATH_PREFIX);
  } catch {
    return false;
  }
}

export function maskIdentifier(value: string | null | undefined, visibleTail = 4): string {
  if (!value) return '—';
  const trimmed = value.trim();
  if (trimmed.length <= visibleTail) return '•'.repeat(trimmed.length);
  return `${'•'.repeat(Math.max(4, trimmed.length - visibleTail))}${trimmed.slice(-visibleTail)}`;
}

export function isSensitiveFieldKey(key: string): boolean {
  const lower = key.toLowerCase();
  return (
    lower.includes('passportnumber') ||
    lower.includes('invitation') ||
    lower.includes('sponsor') ||
    lower.includes('address') ||
    lower.includes('phone') ||
    lower.includes('dateofbirth') ||
    lower.includes('religion')
  );
}
