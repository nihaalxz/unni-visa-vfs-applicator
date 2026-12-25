import type {
  BackgroundActionResponse,
  ContentScriptRequest,
  ContentScriptResponse
} from '../shared/messages.ts';
import type { ExtensionScopedFillData, StepInspectionResult } from '../shared/types.ts';
import { isApprovedTasheerUrl } from '../shared/validation.ts';

function extractErrorMessage(err: unknown): string {
  if (err instanceof Error) return err.message;
  if (err && typeof err === 'object' && 'message' in err) {
    return String((err as { message?: unknown }).message ?? '');
  }
  return typeof err === 'string' ? err : '';
}

async function findApprovedTabDirect(): Promise<{ tab?: chrome.tabs.Tab; error?: string }> {
  if (typeof chrome === 'undefined' || !chrome.tabs?.query) {
    return { error: 'Browser tabs API is unavailable in this context.' };
  }

  const [focusedTab] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
  if (focusedTab && isApprovedTasheerUrl(focusedTab.url)) {
    return { tab: focusedTab };
  }

  const allActive = await chrome.tabs.query({ active: true });
  const approvedActive = allActive.find((t) => isApprovedTasheerUrl(t.url));
  if (approvedActive) {
    return { tab: approvedActive };
  }

  return {
    tab: focusedTab,
    error: 'Active tab is not an approved connect.tasheer.com/appointment-services page.'
  };
}

async function sendDirectToTab(
  tabId: number,
  request: ContentScriptRequest
): Promise<ContentScriptResponse> {
  try {
    return await chrome.tabs.sendMessage<ContentScriptRequest, ContentScriptResponse>(tabId, request, {
      frameId: 0
    });
  } catch (err) {
    const firstMsg = extractErrorMessage(err);
    const missingReceiver =
      firstMsg.includes('Receiving end does not exist') ||
      firstMsg.includes('Could not establish connection');

    if (!missingReceiver) {
      throw new Error(`[send] ${firstMsg}`);
    }

    if (!chrome.scripting?.executeScript) {
      throw new Error(
        'Extension scripting permission not active yet. Open brave://extensions, click Reload on Texas Applicator Assistant (v1.0.2), or reload this tab once.'
      );
    }

    try {
      await chrome.scripting.executeScript({
        target: { tabId, allFrames: false },
        files: ['content.js']
      });
    } catch (injErr) {
      throw new Error(`[inject] ${extractErrorMessage(injErr)}`);
    }

    await new Promise((resolve) => setTimeout(resolve, 60));

    try {
      return await chrome.tabs.sendMessage<ContentScriptRequest, ContentScriptResponse>(tabId, request, {
        frameId: 0
      });
    } catch {
      try {
        return await chrome.tabs.sendMessage<ContentScriptRequest, ContentScriptResponse>(tabId, request);
      } catch (retryErr) {
        throw new Error(`[retry] ${extractErrorMessage(retryErr)}`);
      }
    }
  }
}

export async function invokeActiveTabAction(
  action: 'preview' | 'fill',
  _applicantId: number | undefined,
  scopedData: ExtensionScopedFillData,
  overwriteFields?: string[]
): Promise<BackgroundActionResponse<StepInspectionResult>> {
  try {
    const { tab, error } = await findApprovedTabDirect();
    if (!tab || tab.id === undefined || error) {
      return {
        ok: false,
        error: error || 'No active approved Tasheer tab found.',
        tabId: tab?.id,
        tabUrl: tab?.url
      };
    }

    const csReq: ContentScriptRequest =
      action === 'preview'
        ? { type: 'CS_DETECT_AND_PREVIEW', scopedData }
        : { type: 'CS_FILL_FIELDS', scopedData, overwriteFields };

    const csRes = await sendDirectToTab(tab.id, csReq);
    return {
      ok: csRes.ok,
      error: csRes.error,
      data: csRes.result,
      tabId: tab.id,
      tabUrl: tab.url
    };
  } catch (err) {
    return {
      ok: false,
      error:
        extractErrorMessage(err) ||
        'Could not connect to the active Tasheer tab. Reload the extension in brave://extensions and try again.'
    };
  }
}
