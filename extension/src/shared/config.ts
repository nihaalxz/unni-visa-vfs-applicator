const DEFAULT_API_BASE_URL =
  import.meta.env.VITE_API_BASE_URL || 'http://localhost:5155';
const DEFAULT_PORTAL_BASE_URL =
  import.meta.env.VITE_PORTAL_BASE_URL || 'http://localhost:5180';

export function normalizeBaseUrl(rawUrl: string | null | undefined, fallback: string): string {
  const candidate = (rawUrl || '').trim() || fallback;
  try {
    const parsed = new URL(candidate);
    if (parsed.protocol !== 'https:' && parsed.protocol !== 'http:') {
      return fallback;
    }
    if (parsed.protocol === 'http:' && parsed.hostname !== 'localhost' && parsed.hostname !== '127.0.0.1') {
      return fallback;
    }
    return `${parsed.origin}${parsed.pathname === '/' ? '' : parsed.pathname.replace(/\/+$/, '')}`;
  } catch {
    return fallback;
  }
}

export function getDefaultApiBaseUrl(): string {
  return normalizeBaseUrl(DEFAULT_API_BASE_URL, 'http://localhost:5155');
}

export function getDefaultPortalBaseUrl(): string {
  return normalizeBaseUrl(DEFAULT_PORTAL_BASE_URL, 'http://localhost:5180');
}
