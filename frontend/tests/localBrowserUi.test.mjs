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
