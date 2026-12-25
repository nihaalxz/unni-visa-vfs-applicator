import type { ExtensionScopedFillData, StepInspectionResult } from './types.ts';

export type BackgroundRequest =
  | { type: 'EXT_GET_SESSION' }
  | {
      type: 'EXT_SET_SESSION';
      payload: {
        sessionToken: string;
        apiBaseUrl: string;
        portalBaseUrl: string;
        expiresAtUtc: string;
        draftId: number;
        draftReferenceCode: string;
        targetType: string;
        targetPortalUrl: string;
        appliedPresetName: string | null;
      };
    }
  | { type: 'EXT_CLEAR_SESSION' }
  | { type: 'EXT_INSPECT_ACTIVE_TAB'; applicantId?: number; scopedData?: ExtensionScopedFillData }
  | {
      type: 'EXT_PREVIEW_ACTIVE_TAB';
      applicantId?: number;
      scopedData: ExtensionScopedFillData;
    }
  | {
      type: 'EXT_FILL_ACTIVE_TAB';
      applicantId?: number;
      scopedData: ExtensionScopedFillData;
      overwriteFields?: string[];
    };

export type ContentScriptRequest =
  | { type: 'CS_PING' }
  | { type: 'CS_DETECT_AND_PREVIEW'; scopedData?: ExtensionScopedFillData }
  | { type: 'CS_FILL_FIELDS'; scopedData: ExtensionScopedFillData; overwriteFields?: string[] };

export interface BackgroundActionResponse<T = unknown> {
  ok: boolean;
  error?: string;
  data?: T;
  tabId?: number;
  tabUrl?: string;
}

export interface ContentScriptResponse {
  ok: boolean;
  error?: string;
  result?: StepInspectionResult;
}

export function isValidContentRequest(msg: unknown): msg is ContentScriptRequest {
  if (!msg || typeof msg !== 'object') return false;
  const record = msg as Record<string, unknown>;
  return (
    record.type === 'CS_PING' ||
    record.type === 'CS_DETECT_AND_PREVIEW' ||
    record.type === 'CS_FILL_FIELDS'
  );
}
