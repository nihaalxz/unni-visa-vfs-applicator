import type { ExtensionSessionState } from '../shared/types.ts';

export class ExtensionApiError extends Error {
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}

export async function extensionFetchJson<T>(
  apiBaseUrl: string,
  path: string,
  options: {
    method?: 'GET' | 'POST';
    sessionToken?: string;
    body?: unknown;
  } = {}
): Promise<T> {
  const headers: Record<string, string> = {
    Accept: 'application/json'
  };

  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  if (options.sessionToken) {
    headers['X-Extension-Session'] = options.sessionToken;
  }

  if (typeof chrome !== 'undefined' && chrome.runtime?.id) {
    headers['X-Extension-Id'] = chrome.runtime.id;
  }

  const response = await fetch(`${apiBaseUrl}${path}`, {
    method: options.method ?? 'GET',
    headers,
    cache: 'no-store',
    body: options.body !== undefined ? JSON.stringify(options.body) : undefined
  });

  if (!response.ok) {
    let errorMessage = `Request failed (${response.status})`;
    try {
      const payload = (await response.json()) as {
        message?: string;
        error?: string;
        title?: string;
        errors?: Record<string, string[]>;
      };
      if (payload.message) errorMessage = payload.message;
      else if (payload.error) errorMessage = payload.error;
      else if (payload.errors && typeof payload.errors === 'object') {
        const firstList = Object.values(payload.errors).find((v) => Array.isArray(v) && v.length > 0);
        if (firstList?.[0]) errorMessage = firstList[0];
      } else if (payload.title) errorMessage = payload.title;
    } catch {
      // keep HTTP status fallback
    }
    throw new ExtensionApiError(response.status, errorMessage);
  }

  if (response.status === 204) {
    return undefined as T;
  }

  return (await response.json()) as T;
}

export function isSessionExpiredLocally(session: ExtensionSessionState | null): boolean {
  if (!session) return true;
  const expiresAt = Date.parse(session.expiresAtUtc);
  return Number.isNaN(expiresAt) || expiresAt <= Date.now();
}
