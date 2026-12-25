export type BrowserMode = 'LocalBrowser' | 'EmbeddedBrowser';
export type DateFormatStyle = 'DD/MM/YYYY' | 'YYYY-MM-DD' | 'DD-MM-YYYY';

export const BROWSER_MODE_STORAGE_KEY = 'tx_applicator_browser_mode_v1';

const APPROVED_HOSTS_BY_TARGET: Record<string, readonly string[]> = {
	SaudiVfs: ['connect.tasheer.com', 'visa.vfsglobal.com'],
	BahrainVisa: ['www.evisa.gov.bh', 'evisa.gov.bh'],
	BahrainVisaCheck: ['www.evisa.gov.bh', 'evisa.gov.bh'],
	BahrainVisaPayPrint: ['www.evisa.gov.bh', 'evisa.gov.bh']
};

const ALL_APPROVED_HOSTS = new Set<string>([
	'connect.tasheer.com',
	'visa.vfsglobal.com',
	'www.evisa.gov.bh',
	'evisa.gov.bh'
]);

const MONTH_NAMES = [
	'January',
	'February',
	'March',
	'April',
	'May',
	'June',
	'July',
	'August',
	'September',
	'October',
	'November',
	'December'
] as const;

const MONTH_SHORT = [
	'Jan',
	'Feb',
	'Mar',
	'Apr',
	'May',
	'Jun',
	'Jul',
	'Aug',
	'Sep',
	'Oct',
	'Nov',
	'Dec'
] as const;

export function isValidBrowserMode(value: unknown): value is BrowserMode {
	return value === 'LocalBrowser' || value === 'EmbeddedBrowser';
}

export function resolveDefaultBrowserMode(
	targetType: string,
	backendDefaultMode?: string | null
): BrowserMode {
	if (isValidBrowserMode(backendDefaultMode)) {
		return backendDefaultMode;
	}
	return targetType === 'SaudiVfs' ? 'LocalBrowser' : 'EmbeddedBrowser';
}

export function validateApprovedPortalUrl(
	rawUrl: string | null | undefined,
	targetType?: string
): { ok: true; url: string; host: string } | { ok: false; error: string } {
	if (!rawUrl || !rawUrl.trim()) {
		return { ok: false, error: 'Portal URL is not configured.' };
	}

	let parsed: URL;
	try {
		parsed = new URL(rawUrl.trim());
	} catch {
		return { ok: false, error: 'Portal URL is malformed.' };
	}

	if (parsed.protocol !== 'https:') {
		return { ok: false, error: 'Only HTTPS portal destinations are permitted.' };
	}

	if (parsed.username || parsed.password) {
		return { ok: false, error: 'Portal URL must not include embedded credentials.' };
	}

	const host = parsed.hostname.toLowerCase();
	const allowedForTarget = targetType ? APPROVED_HOSTS_BY_TARGET[targetType] : undefined;
	const isApproved = allowedForTarget
		? allowedForTarget.includes(host)
		: ALL_APPROVED_HOSTS.has(host);

	if (!isApproved) {
		return { ok: false, error: `Host "${host}" is not an approved destination.` };
	}

	return { ok: true, url: parsed.toString(), host };
}

interface StoredModePreferences {
	byDraft?: Record<string, BrowserMode>;
	byTarget?: Record<string, BrowserMode>;
}

export function loadBrowserModePreference(
	draftId: number,
	targetType: string,
	backendDefaultMode?: string | null,
	hasActiveBrowserSession?: boolean,
	storage?: Pick<Storage, 'getItem'> | null
): BrowserMode {
	if (hasActiveBrowserSession) {
		return 'EmbeddedBrowser';
	}

	const store =
		storage ?? (typeof localStorage !== 'undefined' ? localStorage : null);

	if (store) {
		try {
			const raw = store.getItem(BROWSER_MODE_STORAGE_KEY);
			if (raw) {
				const parsed = JSON.parse(raw) as StoredModePreferences;
				const draftPref = parsed?.byDraft?.[String(draftId)];
				if (isValidBrowserMode(draftPref)) {
					return draftPref;
				}
				const targetPref = parsed?.byTarget?.[targetType];
				if (isValidBrowserMode(targetPref)) {
					return targetPref;
				}
			}
		} catch {
			// Ignore malformed UI preference state
		}
	}

	return resolveDefaultBrowserMode(targetType, backendDefaultMode);
}

export function saveBrowserModePreference(
	draftId: number,
	targetType: string,
	mode: BrowserMode,
	storage?: Pick<Storage, 'getItem' | 'setItem'> | null
): void {
	const store =
		storage ?? (typeof localStorage !== 'undefined' ? localStorage : null);
	if (!store) return;

	let current: StoredModePreferences = {};
	try {
		const raw = store.getItem(BROWSER_MODE_STORAGE_KEY);
		if (raw) {
			current = JSON.parse(raw) as StoredModePreferences;
		}
	} catch {
		current = {};
	}

	const next: StoredModePreferences = {
		byDraft: {
			...(current.byDraft ?? {}),
			[String(draftId)]: mode
		},
		byTarget: {
			...(current.byTarget ?? {}),
			[targetType]: mode
		}
	};

	try {
		store.setItem(BROWSER_MODE_STORAGE_KEY, JSON.stringify(next));
	} catch {
		// Ignore quota errors on non-critical UI preferences
	}
}

export interface SplitPassportDate {
	day: string;
	dayNumeric: string;
	month: string;
	monthNumeric: string;
	monthName: string;
	monthShort: string;
	year: string;
}

export function splitPassportDate(isoDate: string | null | undefined): SplitPassportDate | null {
	if (!isoDate) return null;
	const trimmed = isoDate.trim();
	const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(trimmed);
	if (!match) return null;

	const yearNum = Number(match[1]);
	const monthNum = Number(match[2]);
	const dayNum = Number(match[3]);
	if (monthNum < 1 || monthNum > 12 || dayNum < 1 || dayNum > 31) return null;

	// Validate calendar date (e.g. reject 2024-02-31)
	const utc = new Date(Date.UTC(yearNum, monthNum - 1, dayNum));
	if (
		utc.getUTCFullYear() !== yearNum ||
		utc.getUTCMonth() !== monthNum - 1 ||
		utc.getUTCDate() !== dayNum
	) {
		return null;
	}

	return {
		day: match[3],
		dayNumeric: String(dayNum),
		month: match[2],
		monthNumeric: String(monthNum),
		monthName: MONTH_NAMES[monthNum - 1],
		monthShort: MONTH_SHORT[monthNum - 1],
		year: match[1]
	};
}

export function formatPassportDate(
	isoDate: string | null | undefined,
	style: DateFormatStyle
): string {
	const parts = splitPassportDate(isoDate);
	if (!parts) return '';

	switch (style) {
		case 'DD/MM/YYYY':
			return `${parts.day}/${parts.month}/${parts.year}`;
		case 'DD-MM-YYYY':
			return `${parts.day}-${parts.month}-${parts.year}`;
		case 'YYYY-MM-DD':
		default:
			return `${parts.year}-${parts.month}-${parts.day}`;
	}
}

export interface ReadinessCheckResult {
	missingFields: string[];
	missingCount: number;
	isReadyForBooking: boolean;
}

export function computeTasheerReadiness(
	draft: {
		targetType: string;
		applicationCountryCode?: string | null;
		visaType?: string | null;
		visaCategory?: string | null;
		entryCount?: string | null;
		visaValidity?: string | null;
		applicationFor?: string | null;
		vfsCenter?: string | null;
		saudiMission?: string | null;
		portOfEntry?: string | null;
		purposeOfVisit?: string | null;
		transportMode?: string | null;
		customerPhone?: string | null;
	},
	applicant?: {
		firstName?: string | null;
		lastName?: string | null;
		gender?: string | null;
		maritalStatus?: string | null;
		religion?: string | null;
		nationality?: string | null;
		dateOfBirth?: string | null;
		placeOfBirth?: string | null;
		passportNumber?: string | null;
		issueDate?: string | null;
		expiryDate?: string | null;
		placeOfIssue?: string | null;
		passportType?: string | null;
		hasArabicPassport?: boolean | null;
		occupation?: string | null;
		qualification?: string | null;
		sourceOfDegree?: string | null;
		phoneNumber?: string | null;
		portOfEntry?: string | null;
		purposeOfVisit?: string | null;
		transportMode?: string | null;
		city?: string | null;
		addressLine1?: string | null;
		isHumanVerified?: boolean;
	} | null
): ReadinessCheckResult {
	const missing: string[] = [];
	const hasVal = (v?: string | null) => Boolean(v && v.trim().length > 0);

	if (draft.targetType === 'SaudiVfs') {
		if (!hasVal(draft.applicationCountryCode)) missing.push('Application Country');
		if (!hasVal(draft.visaType || draft.visaCategory)) missing.push('Visa Type');
		if (!hasVal(draft.entryCount)) missing.push('Entry Count');
		if (!hasVal(draft.visaValidity)) missing.push('Visa Validity');
		if (!hasVal(draft.applicationFor)) missing.push('Application For');
		if (!hasVal(draft.vfsCenter)) missing.push('VFS Center');
		if (!hasVal(draft.saudiMission)) missing.push('Saudi Mission');
	}

	if (!applicant) {
		missing.push('At least 1 applicant');
		return { missingFields: missing, missingCount: missing.length, isReadyForBooking: false };
	}

	if (!applicant.isHumanVerified) missing.push('Applicant Human Verification');
	if (!hasVal(applicant.firstName)) missing.push('First Name');
	if (!hasVal(applicant.lastName)) missing.push('Last Name');
	if (!hasVal(applicant.passportNumber)) missing.push('Passport Number');
	if (!hasVal(applicant.dateOfBirth)) missing.push('Date of Birth');
	if (!hasVal(applicant.expiryDate)) missing.push('Passport Expiry Date');
	if (!hasVal(applicant.nationality)) missing.push('Nationality');

	if (draft.targetType === 'SaudiVfs') {
		if (!hasVal(applicant.gender)) missing.push('Gender');
		if (!hasVal(applicant.maritalStatus)) missing.push('Marital Status');
		if (!hasVal(applicant.religion)) missing.push('Religion');
		if (!hasVal(applicant.placeOfBirth)) missing.push('Place of Birth');
		if (!hasVal(applicant.issueDate)) missing.push('Passport Issue Date');
		if (!hasVal(applicant.placeOfIssue)) missing.push('Place of Issue');
		if (!hasVal(applicant.passportType)) missing.push('Passport Type');
		if (applicant.hasArabicPassport === null || applicant.hasArabicPassport === undefined) {
			missing.push('Arabic Passport Answer');
		}
		if (!hasVal(applicant.occupation)) missing.push('Occupation');
		if (!hasVal(applicant.qualification)) missing.push('Qualification');
		if (!hasVal(applicant.sourceOfDegree)) missing.push('Source of Degree');
		if (!hasVal(applicant.phoneNumber || draft.customerPhone)) missing.push('Contact Number');
		if (!hasVal(applicant.portOfEntry || draft.portOfEntry)) missing.push('Port of Entry');
		if (!hasVal(applicant.purposeOfVisit || draft.purposeOfVisit)) missing.push('Purpose of Visit');
		if (!hasVal(applicant.transportMode || draft.transportMode)) missing.push('Transport Mode');
		if (!hasVal(applicant.city)) missing.push('City');
		if (!hasVal(applicant.addressLine1)) missing.push('Address Line 1');
	}

	return {
		missingFields: missing,
		missingCount: missing.length,
		isReadyForBooking: missing.length === 0
	};
}
