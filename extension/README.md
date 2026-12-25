# Texas Applicator Assistant (Browser Extension)

**Texas Applicator Assistant** is a Manifest V3 browser extension for Google Chrome, Microsoft Edge, and Brave Browser. It provides an operator-controlled side panel (with popup fallback) that pairs securely with **Texas External Applicator Portal** and assists with filling permitted Tasheer form fields from human-verified draft records.

## Security & Operational Boundaries

- **Minimum permissions:** `sidePanel`, `activeTab`, `storage` (`chrome.storage.session` only — no `cookies`, `debugger`, `history`, `webRequest`, or `<all_urls>`).
- **Approved host scope:** Only the configured Texas API endpoint and `https://connect.tasheer.com/appointment-services/*` (top frame only; never runs inside iframes).
- **Strictly manual actions:** Cloudflare Turnstile, CAPTCHA challenges, OTP verification, appointment date/time slot selection, Terms & Conditions checkboxes, legal declarations, final submission, and payments are **never automated**.
- **No persistent passport storage:** Applicant data is never written to `localStorage`, `chrome.storage.sync`, or `IndexedDB`, and sensitive values are masked by default in the panel.

## Build Configurations (Development vs. Production)

1. **Development** (uses `.env.development`):
   - `VITE_API_BASE_URL=http://localhost:5155`
   - `VITE_PORTAL_BASE_URL=http://localhost:5180`
   - `npm run build` produces `extension/dist/`.
2. **Production** (create `.env.production` from `.env.production.example`):
   - Set `VITE_API_BASE_URL` and `VITE_PORTAL_BASE_URL` to your HTTPS Coolify endpoints.
   - Run `npm run package` to generate `extension/dist/` (with your HTTPS API origin injected into `dist/manifest.json` `host_permissions`) and `extension/texas-applicator-assistant.zip`.

## NPM Scripts

- `npm run dev`: Watch-build UI, service worker, and content script to `dist/`.
- `npm run check`: Run `svelte-check` and `tsc --noEmit`.
- `npm run build`: Produce `dist/` (`sidepanel.html`, `popup.html`, `service-worker.js`, `content.js`, `manifest.json`, icons).
- `npm run test`: Run automated extension unit & synthetic Tasheer HTML fixture tests.
- `npm run package`: Build `dist/` and generate `texas-applicator-assistant.zip`.

## Installation Instructions (Developer Mode / Load Unpacked)

### Google Chrome
1. Open `chrome://extensions`.
2. Toggle **Developer mode** ON (top right).
3. Click **Load unpacked**.
4. Select `extension/dist/` (or unzip `texas-applicator-assistant.zip` and select the extracted folder).
5. Pin **Texas Applicator Assistant** to the toolbar and click its icon to open the Side Panel.

### Microsoft Edge
1. Open `edge://extensions`.
2. Toggle **Developer mode** ON (left sidebar or top right).
3. Click **Load unpacked** and select `extension/dist/`.

### Brave Browser
1. Open `brave://extensions`.
2. Toggle **Developer mode** ON.
3. Click **Load unpacked** and select `extension/dist/`.
4. Keep **Brave Shields** on defaults; Cloudflare Turnstile verification must still be completed manually by the operator.

## Recommended Production Distribution

- Publish privately to your organization via **Chrome Web Store Private / Unlisted** or **Microsoft Edge Partner Center Enterprise**, OR deploy the signed CRX / ExtensionInstallForcelist policy via Google Workspace / Microsoft Intune / Group Policy.
- Once you obtain a permanent Extension ID, add it to backend `appsettings.json` (`Extension:AllowedExtensionIds`) or `Extension__AllowedExtensionIds__0` in Coolify to reject unpaired extension IDs.

## Operator Pairing & Workflow

1. Sign in to **Texas External Applicator Portal**.
2. Open a draft, upload/extract passport OCR, fill missing details, select an application preset, and click **Confirm & Verify**.
3. Open **Connect Browser Extension**, review the draft/applicant summary, and click **Generate Single-Use Pairing Code** (valid for 5 minutes).
4. Click **Approve Pairing Request** (or copy the generated pairing code directly), open the Tasheer website via **Open Official Portal**, select your appointment date/time slot manually, and complete Cloudflare verification manually.
5. Open the **Texas Applicator Assistant** Side Panel, paste the single-use pairing code, and click **Pair Extension**.
6. Click **Preview Fields** first, verify the active applicant and section, then click **Fill Visible Fields** on permitted sections (Step 1 Booking Details, Step 3 Sponsor Details, Step 4 Applicants Details).
7. Manually accept Terms & Conditions, review Step 5 (**Review & Confirm**), submit, pay, and record the Tasheer application reference number back in Texas Portal.

## Updates, Revocation, and Removal

- **Updating:** Replace `dist/` by running `npm run build` and clicking the Reload icon on the extension card in `chrome://extensions` / `edge://extensions` / `brave://extensions`.
- **Session Revocation:** Click **Disconnect** inside the extension panel OR click **Revoke Active Extension Sessions** in Texas Portal. Sessions also expire automatically (`Extension:SessionExpiryHours`, default 4 hours).
- **Removal:** Click **Remove** on `chrome://extensions` / `edge://extensions` / `brave://extensions`.

## Troubleshooting

- **"Could not inspect active tab":** Confirm the active browser tab is `https://connect.tasheer.com/appointment-services/...` and reload the Tasheer tab once after installing/reloading the extension.
- **"Extension session expired or revoked":** Sessions are short-lived and single-draft scoped. Generate a fresh pairing code in Texas Portal.
- **CORS or Network error during pairing:** Verify `VITE_API_BASE_URL` matches your running backend URL and the extension ID is not blocked by `Extension:AllowedExtensionIds`.
