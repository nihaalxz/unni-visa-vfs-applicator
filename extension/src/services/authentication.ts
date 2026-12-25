import type { BackgroundRequest } from '../shared/messages.ts';
import type { ExtensionSessionState } from '../shared/types.ts';
import { getDefaultApiBaseUrl, getDefaultPortalBaseUrl, normalizeBaseUrl } from '../shared/config.ts';
import { extensionFetchJson, isSessionExpiredLocally } from './api.ts';

const SESSION_STORAGE_KEY = 'texas_ext_session_v1';

export interface ExchangePairingApiResponse {
  extensionSessionToken: string;
  expiresAtUtc: string;
  draftId: number;
  draftReferenceCode: string;
  targetType: string;
  targetPortalUrl: string;
  appliedPresetName: string | null;
}

export interface ExtensionSessionApiInfo {
  sessionId: number;
  draftId: number;
  draftReferenceCode: string;
  targetType: string;
  targetPortalUrl: string;
  appliedPresetName: string | null;
  extensionId: string | null;
  deviceLabel: string | null;
  expiresAtUtc: string;
  lastUsedAtUtc: string | null;
}

function getSessionArea(): chrome.storage.SessionStorageArea | null {
  if (typeof chrome !== 'undefined' && chrome.storage?.session) {
    return chrome.storage.session;
  }
  return null;
}

export async function readSessionState(): Promise<ExtensionSessionState | null> {
  const area = getSessionArea();
  if (!area) return null;
  const stored = await area.get(SESSION_STORAGE_KEY);
  const candidate = stored[SESSION_STORAGE_KEY] as ExtensionSessionState | undefined;
  if (!candidate || isSessionExpiredLocally(candidate)) {
    if (candidate) {
      await clearSessionState();
    }
    return null;
  }
  return candidate;
}

export async function saveSessionState(state: ExtensionSessionState): Promise<void> {
  const area = getSessionArea();
  if (!area) return;
  await area.set({ [SESSION_STORAGE_KEY]: state });
}

export async function clearSessionState(): Promise<void> {
  const area = getSessionArea();
  if (!area) return;
  await area.remove(SESSION_STORAGE_KEY);
}

export async function exchangePairingCode(params: {
  pairingCode: string;
  apiBaseUrl?: string;
  portalBaseUrl?: string;
  deviceLabel?: string;
}): Promise<ExtensionSessionState> {
  const apiBaseUrl = normalizeBaseUrl(params.apiBaseUrl, getDefaultApiBaseUrl());
  const portalBaseUrl = normalizeBaseUrl(params.portalBaseUrl, getDefaultPortalBaseUrl());

  const response = await extensionFetchJson<ExchangePairingApiResponse>(
    apiBaseUrl,
    '/api/extension/pairing/exchange',
    {
      method: 'POST',
      body: {
        pairingCode: params.pairingCode.trim(),
        extensionId: typeof chrome !== 'undefined' ? chrome.runtime?.id : undefined,
        deviceLabel: params.deviceLabel || 'Chromium Extension Panel'
      }
    }
  );

  const session: ExtensionSessionState = {
    sessionToken: response.extensionSessionToken,
    apiBaseUrl,
    portalBaseUrl,
    expiresAtUtc: response.expiresAtUtc,
    draftId: response.draftId,
    draftReferenceCode: response.draftReferenceCode,
    targetType: response.targetType,
    targetPortalUrl: response.targetPortalUrl,
    appliedPresetName: response.appliedPresetName
  };

  await saveSessionState(session);
  if (typeof chrome !== 'undefined' && chrome.runtime?.sendMessage) {
    try {
      await chrome.runtime.sendMessage({
        type: 'EXT_SET_SESSION',
        payload: session
      } satisfies BackgroundRequest);
    } catch {
      // background worker already shares chrome.storage.session
    }
  }

  return session;
}

export async function checkRemoteSession(session: ExtensionSessionState): Promise<ExtensionSessionApiInfo> {
  return extensionFetchJson<ExtensionSessionApiInfo>(session.apiBaseUrl, '/api/extension/session', {
    method: 'GET',
    sessionToken: session.sessionToken
  });
}

export async function revokeAndDisconnect(session: ExtensionSessionState | null): Promise<void> {
  try {
    if (session && !isSessionExpiredLocally(session)) {
      await extensionFetchJson<void>(session.apiBaseUrl, '/api/extension/session/revoke', {
        method: 'POST',
        sessionToken: session.sessionToken
      });
    }
  } catch {
    // always clear transient local state even if backend session already expired
  } finally {
    await clearSessionState();
  }
}
