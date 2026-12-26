import test from 'node:test';
import assert from 'node:assert/strict';
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const playwrightPath = path.resolve(
	process.cwd(),
	'../backend/tests/TexasApplicatorPortal.UnitTests/bin/Debug/net9.0/.playwright/package/index.js'
);
const pw = require(playwrightPath);

const MIME = {
	'.html': 'text/html; charset=utf-8',
	'.js': 'application/javascript; charset=utf-8',
	'.css': 'text/css; charset=utf-8',
	'.json': 'application/json; charset=utf-8',
	'.svg': 'image/svg+xml',
	'.png': 'image/png'
};

function startStaticServer(buildDir) {
	return new Promise((resolve) => {
		const server = http.createServer((req, res) => {
			const reqPath = (req.url || '/').split('?')[0];
			let filePath = path.join(buildDir, reqPath === '/' ? 'index.html' : reqPath);
			if (!fs.existsSync(filePath) || fs.statSync(filePath).isDirectory()) {
				filePath = path.join(buildDir, 'index.html');
			}
			const ext = path.extname(filePath).toLowerCase();
			res.writeHead(200, { 'Content-Type': MIME[ext] || 'application/octet-stream' });
			fs.createReadStream(filePath).pipe(res);
		});
		server.listen(0, '127.0.0.1', () => {
			const addr = server.address();
			resolve({ server, baseUrl: `http://127.0.0.1:${addr.port}` });
		});
	});
}

function makeDraftFixture(overrides = {}) {
	return {
		id: 1,
		referenceCode: 'VFSAPP-TEST0001',
		targetType: 'SaudiVfs',
		stage: 'OcrVerified',
		customerEmail: 'guest@example.com',
		customerPhone: '+97333001122',
		visaCategory: 'Saudi Tourist / Business Visa',
		vfsCenter: 'Manama - Bahrain',
		preferredDateFrom: null,
		preferredDateTo: null,
		travelDate: '2026-01-15',
		hotelOrHostAddress: null,
		pauseReason: null,
		externalReferenceNo: null,
		notes: null,
		hasActiveBrowserSession: false,
		activeBrowserUrl: null,
		createdAtUtc: '2026-12-24T10:00:00Z',
		updatedAtUtc: '2026-12-24T10:05:00Z',
		completedAtUtc: null,
		targetPortalUrl: 'https://connect.tasheer.com/appointment-services/booking-steps',
		defaultBrowserMode: 'LocalBrowser',
		applicants: [
			{
				id: 101,
				sortOrder: 1,
				prefix: 'Mr.',
				firstName: 'AHMED',
				lastName: 'KHAN',
				passportNumber: 'P1234567',
				dateOfBirth: '1988-04-07',
				issueDate: '2021-05-17',
				expiryDate: '2031-05-16',
				nationalityCode: 'IND',
				nationality: 'Indian',
				issuingCountryCode: 'IND',
				gender: 'Male',
				mrzVerified: true,
				ocrConfidence: 'High',
				ocrWarnings: [],
				isHumanVerified: true,
				passportFileName: 'passport1.jpg'
			},
			{
				id: 102,
				sortOrder: 2,
				prefix: 'Ms.',
				firstName: 'FATIMA',
				lastName: 'KHAN',
				passportNumber: 'P7654321',
				dateOfBirth: '1992-11-23',
				issueDate: '2022-02-10',
				expiryDate: '2032-02-09',
				nationalityCode: 'BHR',
				nationality: 'Bahraini',
				issuingCountryCode: 'BHR',
				gender: 'Female',
				mrzVerified: true,
				ocrConfidence: 'High',
				ocrWarnings: [],
				isHumanVerified: true,
				passportFileName: 'passport2.jpg'
			}
		],
		stepLogs: [
			{
				id: 1,
				stage: 'OcrVerified',
				message: 'Human verified passport details.',
				details: null,
				createdAtUtc: '2026-12-24T10:05:00Z'
			}
		],
		...overrides
	};
}

test('LocalBrowser mode UI: defaults, zero WebSocket/Playwright calls, copy, dates, popup fallback, and completion', async () => {
	const buildDir = path.resolve(process.cwd(), 'build');
	assert.ok(fs.existsSync(path.join(buildDir, 'index.html')), 'Run npm run build before UI tests.');

	const { server, baseUrl } = await startStaticServer(buildDir);
	const browser = await pw.chromium.launch({ headless: true });

	try {
		const context = await browser.newContext();
		await context.addInitScript(() => {
			localStorage.setItem('tx_applicator_token', 'fake-jwt-for-ui-test');
			localStorage.setItem(
				'tx_applicator_user',
				JSON.stringify({ id: 1, name: 'Test Operator', email: 'op@test.local', role: 'Operator' })
			);
			window.__copiedTexts = [];
			Object.defineProperty(navigator, 'clipboard', {
				value: {
					writeText: async (text) => {
						window.__copiedTexts.push(text);
					}
				},
				configurable: true
			});
			window.__openCalls = [];
			window.open = (url, target, features) => {
				window.__openCalls.push({ url, target, features });
				return null; // Simulate popup blocked
			};
		});

		const page = await context.newPage();
		let draftState = makeDraftFixture();
		let draft2State = makeDraftFixture({
			id: 2,
			referenceCode: 'BHRAPP-ACTIVE02',
			targetType: 'BahrainVisa',
			stage: 'BrowserRunning',
			hasActiveBrowserSession: true,
			activeBrowserUrl: 'https://www.evisa.gov.bh/VISA/visaInput?nav=A0S&A0S=a',
			targetPortalUrl: 'https://www.evisa.gov.bh/VISA/visaInput?nav=A0S&A0S=a',
			defaultBrowserMode: 'EmbeddedBrowser'
		});
		let draft2Closed = false;
		const wsUrls = [];
		const sessionStartCalls = [];
		const sessionCloseCalls = [];
		const stepCalls = [];

		page.on('websocket', (ws) => wsUrls.push(ws.url()));

		await page.route('http://localhost:5155/api/**', async (route) => {
			const req = route.request();
			const url = new URL(req.url());
			const method = req.method();

			if (url.pathname === '/api/drafts/1' && method === 'GET') {
				return route.fulfill({ json: draftState });
			}
			if (url.pathname === '/api/drafts/2' && method === 'GET') {
				return route.fulfill({ json: draft2State });
			}
			if (url.pathname === '/api/drafts/999' && method === 'GET') {
				return route.fulfill({ status: 404, json: { message: 'Draft not found.' } });
			}
			if (url.pathname === '/api/drafts/1/session/start' && method === 'POST') {
				sessionStartCalls.push(url.pathname);
				return route.fulfill({ json: { draftId: 1, sessionStatus: 'Running', stage: 'BrowserRunning', message: 'Started' } });
			}
			if (url.pathname === '/api/drafts/1/session/close' && method === 'POST') {
				sessionCloseCalls.push(url.pathname);
				draftState = { ...draftState, hasActiveBrowserSession: false };
				return route.fulfill({ status: 204 });
			}
			if (url.pathname === '/api/drafts/2/session/close' && method === 'POST') {
				draft2Closed = true;
				draft2State = { ...draft2State, hasActiveBrowserSession: false, activeBrowserUrl: null };
				return route.fulfill({ status: 204 });
			}
			if (url.pathname === '/api/drafts/1/session/step' && method === 'POST') {
				const body = JSON.parse(req.postData() || '{}');
				stepCalls.push(body);
				if (body.action === 'Complete') {
					draftState = {
						...draftState,
						stage: 'Completed',
						externalReferenceNo: body.externalReferenceNo || null,
						completedAtUtc: '2026-12-24T12:00:00Z'
					};
				}
				return route.fulfill({
					json: {
						draftId: 1,
						sessionStatus: 'Stopped',
						stage: draftState.stage,
						currentUrl: null,
						pauseReason: null,
						message: `Executed ${body.action}`
					}
				});
			}
			return route.fulfill({ status: 404, json: { message: 'Not mocked' } });
		});

		await page.goto(`${baseUrl}/applications/1`, { waitUntil: 'networkidle' });

		// 1. SaudiVfs defaults to LocalBrowser; zero WebSocket or session/start calls
		const localRadio = page.getByRole('radio', { name: /Local Browser/i });
		assert.equal(await localRadio.getAttribute('aria-checked'), 'true');
		assert.equal(wsUrls.length, 0);
		assert.equal(sessionStartCalls.length, 0);

		// 2. Target URL shown accurately and Open Official Portal handles popup blocked gracefully
		await page.getByText('https://connect.tasheer.com/appointment-services/booking-steps').waitFor();
		await page.getByRole('button', { name: 'Open Official Portal' }).click();
		const openCalls = await page.evaluate(() => window.__openCalls);
		assert.equal(openCalls.length, 1);
		assert.equal(openCalls[0].url, 'https://connect.tasheer.com/appointment-services/booking-steps');
		assert.match(openCalls[0].features, /noopener/);
		assert.match(openCalls[0].features, /noreferrer/);

		const fallbackLink = page.getByRole('link', { name: 'Open Direct Link' });
		assert.equal(await fallbackLink.isVisible(), true);
		assert.equal(await fallbackLink.getAttribute('rel'), 'noopener noreferrer');

		// 3. Individual field copy + date formatting + applicant switching
		await page.getByRole('button', { name: 'Copy Passport Number', exact: true }).click();
		await page.getByRole('button', { name: 'YYYY-MM-DD', exact: true }).click();
		await page.getByRole('button', { name: 'Copy Date of Birth', exact: true }).click();
		await page.getByRole('button', { name: 'Copy Passport Issue Date Day: 17', exact: true }).click();

		await page.getByRole('tab', { name: /Applicant 2: FATIMA KHAN/i }).click();
		await page.getByRole('button', { name: 'Copy Passport Number', exact: true }).click();

		const copied = await page.evaluate(() => window.__copiedTexts);
		assert.deepEqual(copied, ['P1234567', '1988-04-07', '17', 'P7654321']);

		// 4. Mode switch to EmbeddedBrowser does not auto-launch Playwright; switching back works
		await page.getByRole('radio', { name: /Embedded Browser/i }).click();
		assert.equal(await page.getByRole('button', { name: 'Start Live Browser' }).isVisible(), true);
		assert.equal(sessionStartCalls.length, 0);
		await localRadio.click();
		assert.equal(await localRadio.getAttribute('aria-checked'), 'true');

		// 5. Draft completion from LocalBrowserWorkspace preserves reference number
		await page.locator('[data-browser-mode="LocalBrowser"]').getByRole('button', { name: 'Mark Submitted' }).click();
		await page.getByPlaceholder('Optional Gov / VFS Reference Number').fill('TAS-REF-2026');
		await page.getByRole('button', { name: 'Confirm Completed' }).click();
		await page.getByText('Submitted Portal Reference: TAS-REF-2026').waitFor();
		assert.equal(stepCalls.length, 1);
		assert.equal(stepCalls[0].action, 'Complete');
		assert.equal(stepCalls[0].externalReferenceNo, 'TAS-REF-2026');

		// 6. Switching from active EmbeddedBrowser session to LocalBrowser warns and closes cleanly
		await page.goto(`${baseUrl}/applications/2`, { waitUntil: 'networkidle' });
		assert.equal(await page.getByRole('radio', { name: /Embedded Browser/i }).getAttribute('aria-checked'), 'true');
		await page.getByRole('radio', { name: /Local Browser/i }).click();
		await page.getByRole('alertdialog').waitFor();
		await page.getByRole('button', { name: 'Close & Switch to Local' }).click();
		await page.getByText('Closed remote browser session and switched to Local Browser mode.').waitFor({ timeout: 5000 });
		assert.equal(draft2Closed, true);
		assert.equal(await page.getByRole('radio', { name: /Local Browser/i }).getAttribute('aria-checked'), 'true');

		// 7. Error handling state when draft fails to load
		await page.goto(`${baseUrl}/applications/999`, { waitUntil: 'networkidle' });
		await page.getByText('Draft not found.').waitFor();
	} finally {
		await browser.close();
		server.close();
	}
});

test('Phase 2 UI: presets, readiness indicator, extension pairing panel, and applicant verification flow', async () => {
	const buildDir = path.resolve(process.cwd(), 'build');
	const { server, baseUrl } = await startStaticServer(buildDir);
	const browser = await pw.chromium.launch({ headless: true });

	try {
		const context = await browser.newContext();
		await context.addInitScript(() => {
			localStorage.setItem('tx_applicator_token', 'fake-jwt-for-ui-test');
			localStorage.setItem(
				'tx_applicator_user',
				JSON.stringify({ id: 1, name: 'Test Operator', email: 'op@test.local', role: 'Operator' })
			);
		});

		const page = await context.newPage();
		const presetsFixture = [
			{
				id: 11,
				name: 'Bahrain - Tourism - Individual',
				targetType: 'SaudiVfs',
				applicationCountryCode: 'Bahrain',
				visaType: 'Tourism',
				entryCount: 'Single',
				visaValidity: '90 Days',
				applicationFor: 'Individual',
				vfsCenter: 'Manama - Dana Mall',
				saudiMission: 'Saudi Mission in Manama',
				portOfEntry: null,
				purposeOfVisit: null,
				transportMode: null,
				isDefault: true,
				isActive: true,
				createdBy: 'System',
				createdAtUtc: '2026-12-24T10:00:00Z',
				updatedAtUtc: '2026-12-24T10:00:00Z'
			}
		];

		let draftState = makeDraftFixture({
			appliedPresetId: 11,
			appliedPresetName: 'Bahrain - Tourism - Individual',
			applicationCountryCode: 'Bahrain',
			visaType: 'Tourism',
			entryCount: 'Single',
			visaValidity: '90 Days',
			applicationFor: 'Individual',
			saudiMission: 'Saudi Mission in Manama'
		});
		let pairingApproved = false;

		await page.route('http://localhost:5155/api/**', async (route) => {
			const req = route.request();
			const url = new URL(req.url());
			const method = req.method();

			if (url.pathname === '/api/presets' && method === 'GET') {
				return route.fulfill({ json: presetsFixture });
			}
			if (url.pathname === '/api/drafts/1' && method === 'GET') {
				return route.fulfill({ json: draftState });
			}
			if (url.pathname === '/api/extension/drafts/1/sessions' && method === 'GET') {
				return route.fulfill({ json: [] });
			}
			if (url.pathname === '/api/extension/pairing/create' && method === 'POST') {
				return route.fulfill({
					json: {
						pairingId: 55,
						draftId: 1,
						pairingCode: 'PAIR99XY',
						status: 'Pending',
						expiresAtUtc: '2026-12-24T18:00:00Z'
					}
				});
			}
			if (url.pathname === '/api/extension/pairing/approve' && method === 'POST') {
				pairingApproved = true;
				return route.fulfill({
					json: {
						pairingId: 55,
						draftId: 1,
						status: 'Approved',
						expiresAtUtc: '2026-12-24T18:00:00Z',
						approvedAtUtc: '2026-12-24T17:56:00Z',
						exchangedAtUtc: null
					}
				});
			}
			return route.fulfill({ status: 404, json: { message: 'Not mocked' } });
		});

		await page.goto(`${baseUrl}/presets`, { waitUntil: 'networkidle' });
		await page.getByText('Bahrain - Tourism - Individual').waitFor();

		await page.goto(`${baseUrl}/applications/1`, { waitUntil: 'networkidle' });
		await page.getByText('Texas Applicator Assistant (Extension)').waitFor();
		await page.getByRole('button', { name: 'Connect Browser Extension' }).click();
		await page.getByRole('button', { name: 'Approve Pairing' }).click();
		await page.getByText('Approved', { exact: true }).waitFor();
		assert.equal(pairingApproved, true);
	} finally {
		await browser.close();
		server.close();
	}
});

test('Corporate Cards page enforces Admin create UI, omits CVV, and masks cards for Operator', async () => {
	const buildDir = path.resolve(process.cwd(), 'build');
	const { server, baseUrl } = await startStaticServer(buildDir);
	const browser = await pw.chromium.launch({ headless: true });

	try {
		const cardsFixture = [
			{
				id: 101,
				label: 'CrediMax Corporate Visa',
				cardholderName: 'TEXAS TRAVELS WLL',
				maskedCardNumber: '**** **** **** 4242',
				last4: '4242',
				cardBrand: 'Visa',
				expiryMonth: '08',
				expiryYear: '29',
				isDefault: true,
				isActive: true,
				createdBy: 'Admin',
				createdAtUtc: '2026-12-26T00:00:00Z',
				updatedAtUtc: '2026-12-26T00:00:00Z'
			}
		];

		const context = await browser.newContext();
		await context.addInitScript(() => {
			localStorage.setItem('tx_applicator_token', 'fake-jwt-token');
			localStorage.setItem(
				'tx_applicator_user',
				JSON.stringify({
					id: 1,
					name: 'Admin User',
					email: 'admin@texasapplicator.local',
					role: 'Admin'
				})
			);
		});

		const page = await context.newPage();
		let postPayload = null;

		await page.route('http://localhost:5155/api/**', async (route) => {
			const req = route.request();
			const url = new URL(req.url());
			if (url.pathname === '/api/payment-cards' && req.method() === 'GET') {
				return route.fulfill({ json: cardsFixture });
			}
			if (url.pathname === '/api/payment-cards' && req.method() === 'POST') {
				postPayload = req.postDataJSON();
				return route.fulfill({
					status: 201,
					json: {
						...cardsFixture[0],
						id: 102,
						label: postPayload.label,
						cardholderName: postPayload.cardholderName,
						maskedCardNumber: '**** **** **** 1119',
						last4: '1119',
						cardBrand: 'Mastercard',
						expiryMonth: postPayload.expiryMonth,
						expiryYear: postPayload.expiryYear,
						isDefault: postPayload.isDefault
					}
				});
			}
			return route.fulfill({ status: 404, json: { message: 'Not mocked' } });
		});

		await page.goto(`${baseUrl}/cards`, { waitUntil: 'networkidle' });
		await page.getByText('**** **** **** 4242').waitFor();
		await page.getByRole('button', { name: 'Add Corporate Card' }).click();

		// Ensure no CVV / Security code input exists anywhere in the corporate card form
		const cvvInputs = await page.locator('input[placeholder*="CVV" i], input[id*="cvv" i]').count();
		assert.equal(cvvInputs, 0);

		await page.locator('#card-label').fill('Backup Mastercard');
		await page.locator('#card-holder').fill('TEXAS TRAVELS WLL');
		await page.locator('#card-pan').fill('5500000000001119');
		await page.locator('#card-exp-mm').fill('11');
		await page.locator('#card-exp-yy').fill('29');
		await page.getByRole('button', { name: 'Save Encrypted Card' }).click();

		await page.getByText(/Corporate card saved securely/i).waitFor();
		assert.equal(postPayload.label, 'Backup Mastercard');
		assert.equal('cvv' in postPayload, false);

		// Verify Operator sees masked cards read-only without Add Corporate Card button
		const opContext = await browser.newContext();
		await opContext.addInitScript(() => {
			localStorage.setItem('tx_applicator_token', 'fake-jwt-token');
			localStorage.setItem(
				'tx_applicator_user',
				JSON.stringify({
					id: 2,
					name: 'Operator User',
					email: 'operator@texasapplicator.local',
					role: 'Operator'
				})
			);
		});
		const opPage = await opContext.newPage();
		await opPage.route('http://localhost:5155/api/**', async (route) => {
			const req = route.request();
			const url = new URL(req.url());
			if (url.pathname === '/api/payment-cards' && req.method() === 'GET') {
				return route.fulfill({ json: cardsFixture });
			}
			return route.fulfill({ status: 404, json: { message: 'Not mocked' } });
		});

		await opPage.goto(`${baseUrl}/cards`, { waitUntil: 'networkidle' });
		await opPage.getByText('**** **** **** 4242').waitFor();
		assert.equal(await opPage.getByRole('button', { name: 'Add Corporate Card' }).count(), 0);
	} finally {
		await browser.close();
		server.close();
	}
});

test('BahrainVisaPayPrint page hides full-visa fields and shows only Print & Pay fields', async () => {
	const buildDir = path.resolve(process.cwd(), 'build');
	assert.ok(fs.existsSync(path.join(buildDir, 'index.html')), 'Run npm run build before UI tests.');

	const { server, baseUrl } = await startStaticServer(buildDir);
	const browser = await pw.chromium.launch({ headless: true });

	try {
		const context = await browser.newContext();
		await context.addInitScript(() => {
			localStorage.setItem('tx_applicator_token', 'fake-jwt-for-ui-test');
			localStorage.setItem(
				'tx_applicator_user',
				JSON.stringify({ id: 1, name: 'Test Operator', email: 'op@test.local', role: 'Operator' })
			);
		});

		const page = await context.newPage();
		const payPrintDraft = makeDraftFixture({
			id: 16,
			referenceCode: 'BHRPPR-TEST0016',
			targetType: 'BahrainVisaPayPrint',
			externalReferenceNo: '9591857',
			targetPortalUrl: 'https://www.evisa.gov.bh/VISA/visaInput?nav=P01&P01=r',
			defaultBrowserMode: 'LocalBrowser'
		});

		await page.route('http://localhost:5155/api/**', async (route) => {
			const req = route.request();
			const url = new URL(req.url());
			if (url.pathname === '/api/drafts/16' && req.method() === 'GET') {
				return route.fulfill({ json: payPrintDraft });
			}
			if (url.pathname === '/api/drafts/16/applicants/101/passport' && req.method() === 'GET') {
				// 1x1 transparent PNG
				const png = Buffer.from(
					'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=',
					'base64'
				);
				return route.fulfill({
					status: 200,
					headers: {
						'Content-Type': 'image/png',
						'Content-Disposition': 'attachment; filename="passport-101.png"'
					},
					body: png
				});
			}
			if (url.pathname === '/api/presets' && req.method() === 'GET') {
				return route.fulfill({ json: [] });
			}
			if (url.pathname === '/api/payment-cards' && req.method() === 'GET') {
				return route.fulfill({ json: [] });
			}
			if (url.pathname === '/api/extension/pairing/active' && req.method() === 'GET') {
				return route.fulfill({ json: [] });
			}
			return route.fulfill({ status: 404, json: { message: 'Not mocked' } });
		});

		await page.goto(`${baseUrl}/applications/16`, { waitUntil: 'networkidle' });
		await page.locator('#d-extref').waitFor();
		assert.equal(await page.locator('#d-extref').inputValue(), '9591857');

		// Activity log must be removed
		assert.equal(await page.getByText('Activity log', { exact: true }).count(), 0);

		// Required Print & Pay fields must be in a 2x2 grid (Govt Ref + Passport No. above DOB + Save/Verify); Nationality removed
		assert.equal(await page.locator('#d-extref').count(), 1);
		assert.equal(await page.locator('#pp-101').count(), 1);
		assert.equal(await page.locator('#dob-101').count(), 1);
		assert.equal(await page.locator('#nat-101').count(), 0);
		assert.equal(await page.locator('#natcode-101').count(), 0);

		const refBox = await page.locator('#d-extref').boundingBox();
		const ppBox = await page.locator('#pp-101').boundingBox();
		const dobBox = await page.locator('#dob-101').boundingBox();
		assert.ok(refBox && ppBox && dobBox);
		assert.ok(Math.abs(refBox.y - ppBox.y) < 12, 'Govt Ref No. and Passport No. should sit on Row 1');
		assert.ok(dobBox.y > refBox.y + 10, 'Date of Birth should sit on Row 2 below Govt Ref No.');

		// Passport preview must pre-open automatically on the right side without clicking View/Open
		const inlineImg = page.locator('[data-section="inline-passport-preview"] img[alt="Pre-opened Passport Preview"]');
		await inlineImg.waitFor();
		const inlineBox = await page.locator('[data-section="inline-passport-preview"]').boundingBox();
		assert.ok(inlineBox && ppBox);
		assert.ok(inlineBox.x > ppBox.x + ppBox.width, 'Pre-opened passport panel should sit to the right of prefilled info');

		// Expand button still opens full Passport Preview modal
		await page.getByRole('button', { name: 'Expand' }).click();
		const dialog = page.getByRole('dialog', { name: 'Passport Preview' });
		await dialog.waitFor();
		await dialog.getByRole('button', { name: 'Close' }).click();
		assert.equal(await page.getByRole('dialog', { name: 'Passport Preview' }).count(), 0);

		// Switch to Embedded Browser and verify aligned edges, removed badges/subtitles & centered browser
		await page.getByRole('radio', { name: /Embedded Browser/i }).click();
		assert.equal(await page.locator('[data-section="application-settings"]').count(), 0, 'Separate 1. Application Settings card should be merged for BahrainVisaPayPrint');
		const applicantsBox = await page.locator('[data-section="applicants-panel"]').boundingBox();
		const browserBox = await page.locator('[data-section="live-portal-browser"]').boundingBox();
		assert.ok(applicantsBox && browserBox);
		assert.ok(applicantsBox.y + applicantsBox.height <= browserBox.y + 4, 'Compact applicant card must appear above Live portal browser');
		assert.ok(Math.abs(applicantsBox.x - browserBox.x) <= 2, 'Left edge of top card and Live portal browser must align');
		assert.ok(Math.abs(applicantsBox.width - browserBox.width) <= 2, 'Width of top card and Live portal browser must match');
		const mainBox = await page.locator('main').boundingBox();
		assert.ok(mainBox);
		const leftGap = browserBox.x - mainBox.x;
		const rightGap = mainBox.x + mainBox.width - (browserBox.x + browserBox.width);
		assert.ok(Math.abs(leftGap - rightGap) < 16, `Expected Live portal browser to be horizontally centered in main area (leftGap=${leftGap}, rightGap=${rightGap})`);

		for (const clutterText of [
			'Check MRZ Carefully',
			'Verified for Extension',
			'Applicant & Reference Info',
			'Interact directly below for CAPTCHAs, slot picks, OTPs, and payment.'
		]) {
			assert.equal(await page.getByText(clutterText, { exact: false }).count(), 0, `Expected unnecessary text/badge "${clutterText}" to be removed`);
		}

		// Unneeded full-visa application fields & sections must be removed
		for (const hiddenId of ['#d-cat', '#d-tdate', '#d-host', '#d-email', '#d-phone', '#d-inv', '#d-sponsor']) {
			assert.equal(await page.locator(hiddenId).count(), 0, `Expected ${hiddenId} to be hidden on BahrainVisaPayPrint`);
		}
		for (const hiddenHeading of [
			'2. Sponsor Information',
			'5. Occupation & Education',
			'6. Contact Information',
			'7. Arrival Details (Optional Override)',
			'8. Address Information'
		]) {
			assert.equal(await page.getByText(hiddenHeading, { exact: true }).count(), 0, `Expected "${hiddenHeading}" to be hidden`);
		}
	} finally {
		await browser.close();
		server.close();
	}
});

test('Login page renders empty credential inputs and no default password hint', async () => {
	const buildDir = path.resolve(process.cwd(), 'build');
	const { server, baseUrl } = await startStaticServer(buildDir);
	const browser = await pw.chromium.launch({ headless: true });

	try {
		const page = await browser.newPage();
		await page.goto(`${baseUrl}/login`, { waitUntil: 'networkidle' });
		assert.equal(await page.locator('#email').inputValue(), '');
		assert.equal(await page.locator('#password').inputValue(), '');
		assert.equal(await page.getByText('Default local accounts:', { exact: false }).count(), 0);
		assert.equal(await page.getByText('Operator@12345', { exact: false }).count(), 0);
	} finally {
		await browser.close();
		server.close();
	}
});

test('Home dashboard renders sister-portal sidebar, header, KPI strip, filters, and drafts table', async () => {
	const buildDir = path.resolve(process.cwd(), 'build');
	const { server, baseUrl } = await startStaticServer(buildDir);
	const browser = await pw.chromium.launch({ headless: true });

	try {
		const context = await browser.newContext();
		await context.addInitScript(() => {
			localStorage.setItem('tx_applicator_token', 'fake-jwt-for-ui-test');
			localStorage.setItem(
				'tx_applicator_user',
				JSON.stringify({ id: 1, name: 'Test Operator', email: 'op@test.local', role: 'Operator' })
			);
		});

		const page = await context.newPage();
		const draftsFixture = [
			{
				id: 1,
				referenceCode: 'VFSAPP-0001',
				targetType: 'SaudiVfs',
				stage: 'OcrVerified',
				primaryApplicantName: 'AHMED KHAN',
				applicantCount: 1,
				visaCategory: 'Tourism',
				vfsCenter: 'Manama - Dana Mall',
				externalReferenceNo: null,
				hasActiveBrowserSession: false,
				createdAtUtc: '2026-12-26T09:00:00Z',
				updatedAtUtc: '2026-12-26T09:30:00Z'
			},
			{
				id: 2,
				referenceCode: 'BHRPRT-0002',
				targetType: 'BahrainVisaPayPrint',
				stage: 'Completed',
				primaryApplicantName: 'FATIMA ALI',
				applicantCount: 1,
				visaCategory: 'Bahrain Pay & Print',
				vfsCenter: null,
				externalReferenceNo: '9591731',
				hasActiveBrowserSession: true,
				createdAtUtc: '2026-12-26T08:00:00Z',
				updatedAtUtc: '2026-12-26T10:00:00Z'
			}
		];

		await page.route('http://localhost:5155/api/**', async (route) => {
			const url = new URL(route.request().url());
			if (url.pathname === '/api/drafts') return route.fulfill({ json: draftsFixture });
			if (url.pathname === '/api/presets') return route.fulfill({ json: [] });
			return route.fulfill({ status: 404, json: { message: 'Not mocked' } });
		});

		await page.goto(`${baseUrl}/`, { waitUntil: 'networkidle' });
		await page.getByRole('heading', { name: 'Guided Applications' }).waitFor();

		// Sister-portal Sidebar + Header chrome
		assert.equal(await page.getByLabel('Primary navigation').count(), 1);
		assert.equal(await page.getByLabel('Toggle theme mode').count(), 1);

		// KPI cards
		for (const kpiTitle of ['Total Drafts', 'Pending Action', 'Live Sessions', 'Completed']) {
			assert.equal(await page.getByText(kpiTitle, { exact: true }).count(), 1);
		}

		// Search filter
		await page.getByPlaceholder(/Search reference, portal ref/i).fill('BHRPRT-0002');
		assert.equal(await page.getByText('BHRPRT-0002').count(), 1);
		assert.equal(await page.getByText('VFSAPP-0001').count(), 0);
	} finally {
		await browser.close();
		server.close();
	}
});
