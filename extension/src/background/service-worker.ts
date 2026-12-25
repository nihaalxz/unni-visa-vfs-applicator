import {
  clearSessionState,
  readSessionState,
  saveSessionState
} from '../services/authentication.ts';
import type {
  BackgroundActionResponse,
  BackgroundRequest,
  ContentScriptRequest,
  ContentScriptResponse
} from '../shared/messages.ts';
import { isApprovedTasheerUrl } from '../shared/validation.ts';

async function configureSidePanelBehavior(): Promise<void> {
  if (chrome.sidePanel?.setPanelBehavior) {
    try {
      await chrome.sidePanel.setPanelBehavior({ openPanelOnActionClick: true });
    } catch {
      // browsers without setPanelBehavior fallback to action.onClicked below
    }
  }
}

chrome.runtime.onInstalled.addListener(() => {
  void configureSidePanelBehavior();
});

chrome.runtime.onStartup.addListener(() => {
  void configureSidePanelBehavior();
});

// Fallback if sidePanel API is unavailable
chrome.action.onClicked.addListener(async (tab) => {
  if (chrome.sidePanel?.open && tab.id !== undefined) {
    try {
      await chrome.sidePanel.open({ tabId: tab.id });
      return;
    } catch {
      // fallback to popup window
    }
  }

  await chrome.windows.create({
    url: chrome.runtime.getURL('popup.html'),
    type: 'popup',
    width: 440,
    height: 680
  });
});

// Clear transient state if all approved Tasheer tabs are closed while session is active?
// Keep manual disconnect & session expiry primary; clear applicant cache if a Tasheer tab closes.
chrome.tabs.onRemoved.addListener(async (_tabId, _removeInfo) => {
  const session = await readSessionState();
  if (!session) return;
  const tabs = await chrome.tabs.query({});
  const hasPortalOrTasheerTab = tabs.some(
    (t) =>
      isApprovedTasheerUrl(t.url) ||
      (t.url && t.url.startsWith(session.portalBaseUrl))
  );
  if (!hasPortalOrTasheerTab) {
    // Do not revoke remote session silently on transient navigation, just let operator reconnect or auto-expire
  }
});

async function getApprovedActiveTab(): Promise<{ tab?: chrome.tabs.Tab; error?: string }> {
  const [focusedTab] = await chrome.tabs.query({ active: true, lastFocusedWindow: true });
  if (focusedTab && focusedTab.id !== undefined && isApprovedTasheerUrl(focusedTab.url)) {
    return { tab: focusedTab };
  }

  const allActive = await chrome.tabs.query({ active: true });
  const approvedActive = allActive.find((t) => t.id !== undefined && isApprovedTasheerUrl(t.url));
  if (approvedActive) {
    return { tab: approvedActive };
  }

  if (!focusedTab || focusedTab.id === undefined) {
    return { error: 'No active browser tab found.' };
  }

  return {
    tab: focusedTab,
    error: 'Active tab is not an approved connect.tasheer.com/appointment-services page.'
  };
}

async function sendToTopFrameContentScript(
  tabId: number,
  request: ContentScriptRequest
): Promise<ContentScriptResponse> {
  try {
    return await chrome.tabs.sendMessage<ContentScriptRequest, ContentScriptResponse>(tabId, request, {
      frameId: 0
    });
  } catch (err) {
    const msg =
      err instanceof Error
        ? err.message
        : err && typeof err === 'object' && 'message' in err
          ? String((err as { message?: unknown }).message ?? '')
          : String(err ?? '');

    if (
      (msg.includes('Receiving end does not exist') || msg.includes('Could not establish connection'))
    ) {
      if (!chrome.scripting?.executeScript) {
        throw new Error(
          'Click Reload on Texas Applicator Assistant in brave://extensions so script attachment is enabled for already-open tabs.'
        );
      }
      await chrome.scripting.executeScript({
        target: { tabId, frameIds: [0] },
        files: ['content.js']
      });
      await new Promise((resolve) => setTimeout(resolve, 40));
      return await chrome.tabs.sendMessage<ContentScriptRequest, ContentScriptResponse>(tabId, request, {
        frameId: 0
      });
    }
    throw err;
  }
}

chrome.runtime.onMessage.addListener((message: BackgroundRequest, sender, sendResponse) => {
  const expectedPrefix = `chrome-extension://${chrome.runtime.id}/`;
  const isTrustedExtensionOrigin =
    sender.id === chrome.runtime.id &&
    (!sender.url || sender.url.startsWith(expectedPrefix));

  // Only accept messages from our own extension views (sidepanel / popup)
  if (!isTrustedExtensionOrigin) {
    sendResponse({ ok: false, error: 'Unauthorized message origin' } satisfies BackgroundActionResponse);
    return false;
  }

  void (async () => {
    try {
      if (message.type === 'EXT_GET_SESSION') {
        const session = await readSessionState();
        sendResponse({ ok: true, data: session } satisfies BackgroundActionResponse);
        return;
      }

      if (message.type === 'EXT_SET_SESSION') {
        await saveSessionState(message.payload);
        sendResponse({ ok: true } satisfies BackgroundActionResponse);
        return;
      }

      if (message.type === 'EXT_CLEAR_SESSION') {
        await clearSessionState();
        sendResponse({ ok: true } satisfies BackgroundActionResponse);
        return;
      }

      const session = await readSessionState();
      if (!session) {
        sendResponse({
          ok: false,
          error: 'Extension is disconnected or session expired. Pair again from Texas Portal.'
        } satisfies BackgroundActionResponse);
        return;
      }

      const { tab, error } = await getApprovedActiveTab();
      if (!tab || tab.id === undefined || error) {
        sendResponse({
          ok: false,
          error: error || 'Unsupported active tab',
          tabId: tab?.id,
          tabUrl: tab?.url
        } satisfies BackgroundActionResponse);
        return;
      }

      if (message.type === 'EXT_INSPECT_ACTIVE_TAB' || message.type === 'EXT_PREVIEW_ACTIVE_TAB') {
        const res = await sendToTopFrameContentScript(tab.id, {
          type: 'CS_DETECT_AND_PREVIEW',
          scopedData: message.scopedData
        });
        sendResponse({
          ok: res.ok,
          error: res.error,
          data: res.result,
          tabId: tab.id,
          tabUrl: tab.url
        } satisfies BackgroundActionResponse);
        return;
      }

      if (message.type === 'EXT_FILL_ACTIVE_TAB') {
        const res = await sendToTopFrameContentScript(tab.id, {
          type: 'CS_FILL_FIELDS',
          scopedData: message.scopedData,
          overwriteFields: message.overwriteFields
        });
        sendResponse({
          ok: res.ok,
          error: res.error,
          data: res.result,
          tabId: tab.id,
          tabUrl: tab.url
        } satisfies BackgroundActionResponse);
        return;
      }

      sendResponse({ ok: false, error: 'Unsupported action' } satisfies BackgroundActionResponse);
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Unable to reach approved Tasheer page content script. Reload the Tasheer tab and try again.';
      sendResponse({ ok: false, error: msg } satisfies BackgroundActionResponse);
    }
  })();

  return true;
});
