import type {
  ExtensionApplicantPayload,
  ExtensionApplicantSummary,
  ExtensionSectionName,
  ExtensionSessionState
} from '../shared/types.ts';
import { extensionFetchJson } from './api.ts';

export async function fetchExtensionApplicants(
  session: ExtensionSessionState
): Promise<ExtensionApplicantSummary[]> {
  return extensionFetchJson<ExtensionApplicantSummary[]>(
    session.apiBaseUrl,
    '/api/extension/applicants',
    {
      method: 'GET',
      sessionToken: session.sessionToken
    }
  );
}

export async function fetchApplicantForSection(
  session: ExtensionSessionState,
  applicantId: number,
  section: ExtensionSectionName = 'all'
): Promise<ExtensionApplicantPayload> {
  const query = new URLSearchParams({ section });
  return extensionFetchJson<ExtensionApplicantPayload>(
    session.apiBaseUrl,
    `/api/extension/applicants/${applicantId}?${query.toString()}`,
    {
      method: 'GET',
      sessionToken: session.sessionToken
    }
  );
}
