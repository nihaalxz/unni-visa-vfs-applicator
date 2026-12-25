import { isValidContentRequest, type ContentScriptResponse } from '../shared/messages.ts';
import { isApprovedTasheerUrl } from '../shared/validation.ts';
import { runTasheerPreviewOrFill, runTasheerPreviewOrFillAsync } from './field-filler.ts';

let activeFillController: AbortController | null = null;
const globalRegistry = globalThis as Record<string, unknown>;

/**
 * Passive content script for approved connect.tasheer.com/appointment-services/* top frame ONLY.
 * Never fills on page load; acts only on explicit operator-triggered commands from the trusted background worker.
 */
if (!globalRegistry.__texasApplicatorContentRegistered) {
  globalRegistry.__texasApplicatorContentRegistered = true;
  chrome.runtime.onMessage.addListener((message: unknown, sender, sendResponse) => {
  // Never accept messages from web pages or subframes
  if (sender.id !== chrome.runtime.id || sender.tab) {
    sendResponse({ ok: false, error: 'Unauthorized sender' } satisfies ContentScriptResponse);
    return false;
  }

  // Strictly refuse execution in any subframe (all_frames is false, double-enforced here)
  if (window.top !== window.self) {
    sendResponse({ ok: false, error: 'Subframe execution prohibited' } satisfies ContentScriptResponse);
    return false;
  }

  // Verify approved HTTPS destination & path
  if (!isApprovedTasheerUrl(window.location.href)) {
    sendResponse({ ok: false, error: 'Current URL is outside approved Tasheer scope' } satisfies ContentScriptResponse);
    return false;
  }

  if (!isValidContentRequest(message)) {
    sendResponse({ ok: false, error: 'Malformed content script request' } satisfies ContentScriptResponse);
    return false;
  }

  if (message.type === 'CS_PING') {
    sendResponse({ ok: true } satisfies ContentScriptResponse);
    return false;
  }

  if (message.type === 'CS_DETECT_AND_PREVIEW') {
    const result = runTasheerPreviewOrFill(
      document,
      window.location.href,
      message.scopedData,
      'preview'
    );
    sendResponse({ ok: true, result } satisfies ContentScriptResponse);
    return false;
  }

  if (message.type === 'CS_FILL_FIELDS') {
    if (activeFillController) {
      sendResponse({ ok: false, error: 'Another fill operation is already running' } satisfies ContentScriptResponse);
      return false;
    }

    const controller = new AbortController();
    activeFillController = controller;
    const expectedUrl = window.location.href;
    const expectedApplicantId = message.scopedData.applicantId;

    void (async () => {
      try {
        const result = await runTasheerPreviewOrFillAsync(
          document,
          expectedUrl,
          message.scopedData,
          'fill',
          message.overwriteFields ?? [],
          { signal: controller.signal, timeoutMs: 2500, stepDelayMs: 20 }
        );

        // Verify URL & applicant did not shift mid-operation
        if (window.location.href !== expectedUrl || message.scopedData.applicantId !== expectedApplicantId) {
          controller.abort();
          sendResponse({
            ok: false,
            error: 'Fill aborted because target page or applicant selection changed'
          } satisfies ContentScriptResponse);
          return;
        }

        sendResponse({ ok: true, result } satisfies ContentScriptResponse);
      } catch (err) {
        sendResponse({
          ok: false,
          error: err instanceof Error ? err.message : 'Unable to fill fields on current page.'
        } satisfies ContentScriptResponse);
      } finally {
        if (activeFillController === controller) {
          activeFillController = null;
        }
      }
    })();
    return true;
  }

  return false;
  });
}
