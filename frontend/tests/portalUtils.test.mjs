import test from 'node:test';
import assert from 'node:assert/strict';
import {
	BROWSER_MODE_STORAGE_KEY,
	computeTasheerReadiness,
	formatPassportDate,
	loadBrowserModePreference,
	resolveDefaultBrowserMode,
	saveBrowserModePreference,
	splitPassportDate,
	validateApprovedPortalUrl
} from '../src/lib/portalUtils.ts';

function createMemoryStorage() {
	const map = new Map();
	return {
		getItem: (k) => (map.has(k) ? map.get(k) : null),
		setItem: (k, v) => map.set(k, String(v))
	};
}

test('resolveDefaultBrowserMode defaults SaudiVfs to LocalBrowser and Bahrain targets to EmbeddedBrowser', () => {
	assert.equal(resolveDefaultBrowserMode('SaudiVfs'), 'LocalBrowser');
	assert.equal(resolveDefaultBrowserMode('BahrainVisa'), 'EmbeddedBrowser');
	assert.equal(resolveDefaultBrowserMode('BahrainVisaCheck'), 'EmbeddedBrowser');
	assert.equal(resolveDefaultBrowserMode('BahrainVisaPayPrint'), 'EmbeddedBrowser');
	assert.equal(resolveDefaultBrowserMode('SaudiVfs', 'EmbeddedBrowser'), 'EmbeddedBrowser');
	assert.equal(resolveDefaultBrowserMode('BahrainVisa', 'LocalBrowser'), 'LocalBrowser');
});

test('browser mode preference persists non-sensitive UI preference only', () => {
	const storage = createMemoryStorage();

	assert.equal(
		loadBrowserModePreference(1, 'SaudiVfs', 'LocalBrowser', false, storage),
		'LocalBrowser'
	);

	saveBrowserModePreference(1, 'SaudiVfs', 'EmbeddedBrowser', storage);
	assert.equal(
		loadBrowserModePreference(1, 'SaudiVfs', 'LocalBrowser', false, storage),
		'EmbeddedBrowser'
	);

	// Active remote session always opens in EmbeddedBrowser view so operator sees live session
	saveBrowserModePreference(2, 'BahrainVisa', 'LocalBrowser', storage);
	assert.equal(
		loadBrowserModePreference(2, 'BahrainVisa', 'EmbeddedBrowser', true, storage),
		'EmbeddedBrowser'
	);

	const raw = storage.getItem(BROWSER_MODE_STORAGE_KEY);
	assert.ok(raw && !raw.includes('passport') && !raw.includes('token'));
});

test('validateApprovedPortalUrl accepts approved HTTPS targets and blocks injection/redirects', () => {
	const tasheer = validateApprovedPortalUrl(
		'https://connect.tasheer.com/appointment-services/booking-steps',
		'SaudiVfs'
	);
	assert.equal(tasheer.ok, true);

	const bahrainApply = validateApprovedPortalUrl(
		'https://www.evisa.gov.bh/VISA/visaInput?nav=A0S&A0S=a',
		'BahrainVisa'
	);
	assert.equal(bahrainApply.ok, true);

	const httpOnly = validateApprovedPortalUrl('http://connect.tasheer.com/appointment-services/booking-steps', 'SaudiVfs');
	assert.equal(httpOnly.ok, false);

	const wrongHost = validateApprovedPortalUrl('https://attacker.example.com/login', 'SaudiVfs');
	assert.equal(wrongHost.ok, false);

	const credsInUrl = validateApprovedPortalUrl('https://user:pass@connect.tasheer.com/', 'SaudiVfs');
	assert.equal(credsInUrl.ok, false);
});

test('date formatting and splitting support DD/MM/YYYY, YYYY-MM-DD, DD-MM-YYYY and separate parts', () => {
	assert.equal(formatPassportDate('1970-04-07', 'DD/MM/YYYY'), '07/04/1970');
	assert.equal(formatPassportDate('1970-04-07', 'YYYY-MM-DD'), '1970-04-07');
	assert.equal(formatPassportDate('1970-04-07', 'DD-MM-YYYY'), '07-04-1970');
	assert.equal(formatPassportDate('invalid', 'DD/MM/YYYY'), '');
	assert.equal(formatPassportDate('2024-02-31', 'DD/MM/YYYY'), '');

	const parts = splitPassportDate('2018-05-17');
	assert.deepEqual(parts, {
		day: '17',
		dayNumeric: '17',
		month: '05',
		monthNumeric: '5',
		monthName: 'May',
		monthShort: 'May',
		year: '2018'
	});
});

test('computeTasheerReadiness reports missing required settings and applicant attributes accurately', () => {
	const incomplete = computeTasheerReadiness(
		{
			targetType: 'SaudiVfs',
			applicationCountryCode: 'Bahrain',
			visaType: 'Tourism'
		},
		{
			firstName: 'AHMED',
			lastName: 'KHAN',
			passportNumber: 'P1234567',
			isHumanVerified: false
		}
	);
	assert.equal(incomplete.isReadyForBooking, false);
	assert.ok(incomplete.missingCount > 5);
	assert.ok(incomplete.missingFields.includes('Saudi Mission'));

	const complete = computeTasheerReadiness(
		{
			targetType: 'SaudiVfs',
			applicationCountryCode: 'Bahrain',
			visaType: 'Tourism',
			entryCount: 'Single',
			visaValidity: '90 Days',
			applicationFor: 'Individual',
			vfsCenter: 'Manama - Dana Mall',
			saudiMission: 'Saudi Mission in Manama',
			portOfEntry: 'King Fahd Causeway',
			purposeOfVisit: 'Tourism',
			transportMode: 'Land',
			customerPhone: '33001122'
		},
		{
			firstName: 'AHMED',
			lastName: 'KHAN',
			gender: 'Male',
			maritalStatus: 'Single',
			religion: 'Islam',
			nationality: 'Indian',
			dateOfBirth: '1988-04-07',
			placeOfBirth: 'Mumbai',
			passportNumber: 'P1234567',
			issueDate: '2021-05-17',
			expiryDate: '2031-05-16',
			placeOfIssue: 'Manama',
			passportType: 'Normal',
			hasArabicPassport: false,
			occupation: 'Engineer',
			qualification: 'Bachelor',
			sourceOfDegree: 'India',
			phoneNumber: '33001122',
			city: 'Manama',
			addressLine1: 'Road 123',
			isHumanVerified: true
		}
	);
	assert.equal(complete.isReadyForBooking, true);
	assert.equal(complete.missingCount, 0);
});
