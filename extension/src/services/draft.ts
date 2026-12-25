import type { ExtensionDraftPayload, ExtensionSessionState } from '../shared/types.ts';
import { extensionFetchJson } from './api.ts';

export async function fetchExtensionDraft(
  session: ExtensionSessionState
): Promise<ExtensionDraftPayload> {
  return extensionFetchJson<ExtensionDraftPayload>(session.apiBaseUrl, '/api/extension/draft', {
    method: 'GET',
    sessionToken: session.sessionToken
  });
}

export async function reportExtensionActivity(
  session: ExtensionSessionState,
  payload: {
    eventType: string;
    stepName?: string;
    applicantId?: number;
    filledCount?: number;
    skippedCount?: number;
    conflictCount?: number;
  }
): Promise<void> {
  await extensionFetchJson<void>(session.apiBaseUrl, '/api/extension/activity', {
    method: 'POST',
    sessionToken: session.sessionToken,
    body: payload
  });
}
