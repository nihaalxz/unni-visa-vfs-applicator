export const API_BASE_URL =
	(import.meta.env.PUBLIC_API_URL as string | undefined)?.replace(/\/+$/, '') ||
	'http://localhost:5155';

export const WS_BASE_URL = API_BASE_URL.replace(/^http/i, 'ws');

export interface ApplicatorUser {
	id: number;
	name: string;
	email: string;
	role: string;
}

export interface PassportOcrStatus {
	isAvailable: boolean;
	engine: string;
	endpoint: string;
	hasSeparateApiKey: boolean;
	callsToday: number;
	dailySoftLimit: number;
	error?: string | null;
}

export interface ApplicatorApplicant {
	id: number;
	sortOrder: number;
	prefix?: string | null;
	firstName?: string | null;
	secondName?: string | null;
	otherName?: string | null;
	lastName?: string | null;
	passportNumber?: string | null;
	dateOfBirth?: string | null;
	issueDate?: string | null;
	expiryDate?: string | null;
	placeOfBirth?: string | null;
	placeOfIssue?: string | null;
	passportType?: string | null;
	hasArabicPassport?: boolean | null;
	nationalityCode?: string | null;
	nationality?: string | null;
	issuingCountryCode?: string | null;
	gender?: string | null;
	maritalStatus?: string | null;
	religion?: string | null;
	occupation?: string | null;
	qualification?: string | null;
	sourceOfDegree?: string | null;
	phoneCountryCode?: string | null;
	phoneNumber?: string | null;
	email?: string | null;
	portOfEntry?: string | null;
	purposeOfVisit?: string | null;
	transportMode?: string | null;
	city?: string | null;
	district?: string | null;
	addressLine1?: string | null;
	addressLine2?: string | null;
	postalCode?: string | null;
	mrzVerified: boolean;
	ocrConfidence?: string | null;
	ocrWarnings: string[];
	fieldProvenance?: Record<string, string> | null;
	isHumanVerified: boolean;
	passportFileName?: string | null;
}

export interface ApplicatorStepLog {
	id: number;
	stage: string;
	message: string;
	details?: string | null;
	createdAtUtc: string;
}

export type ApplicatorTargetType =
	| 'SaudiVfs'
	| 'BahrainVisa'
	| 'BahrainVisaCheck'
	| 'BahrainVisaPayPrint';
export type BrowserMode = 'LocalBrowser' | 'EmbeddedBrowser';

export interface ApplicatorTargetConfig {
	targetType: ApplicatorTargetType | string;
	entryUrl: string;
	defaultBrowserMode: BrowserMode | string;
}

export interface ApplicatorDraftSummary {
	id: number;
	referenceCode: string;
	targetType: ApplicatorTargetType | string;
	stage: string;
	primaryApplicantName?: string | null;
	applicantCount: number;
	visaCategory?: string | null;
	vfsCenter?: string | null;
	pauseReason?: string | null;
	externalReferenceNo?: string | null;
	hasActiveBrowserSession: boolean;
	updatedAtUtc: string;
	sourceSalesVisaId?: number | null;
	sourceSalesApplicantId?: number | null;
}

export interface ApplicatorDraftDetail {
	id: number;
	referenceCode: string;
	targetType: ApplicatorTargetType | string;
	stage: string;
	customerEmail?: string | null;
	customerPhone?: string | null;
	visaCategory?: string | null;
	vfsCenter?: string | null;
	preferredDateFrom?: string | null;
	preferredDateTo?: string | null;
	travelDate?: string | null;
	hotelOrHostAddress?: string | null;
	pauseReason?: string | null;
	externalReferenceNo?: string | null;
	notes?: string | null;
	hasActiveBrowserSession: boolean;
	activeBrowserUrl?: string | null;
	createdAtUtc: string;
	updatedAtUtc: string;
	completedAtUtc?: string | null;
	applicants: ApplicatorApplicant[];
	stepLogs: ApplicatorStepLog[];
	targetPortalUrl?: string | null;
	defaultBrowserMode?: BrowserMode | string | null;
	appliedPresetId?: number | null;
	appliedPresetName?: string | null;
	applicationCountryCode?: string | null;
	visaType?: string | null;
	entryCount?: string | null;
	visaValidity?: string | null;
	applicationFor?: string | null;
	saudiMission?: string | null;
	portOfEntry?: string | null;
	purposeOfVisit?: string | null;
	transportMode?: string | null;
	invitationNumber?: string | null;
	sponsorIdentificationNumber?: string | null;
	sourceSalesVisaId?: number | null;
	sourceSalesApplicantId?: number | null;
}

export interface PrintPendingVisaItem {
	visaApplicationId: number;
	applicantId: number;
	documentNumber: string;
	headName: string;
	clientType: string;
	salesmanName: string;
	visaPackName?: string | null;
	processingStatus: string;
	paymentStatus: string;
	prefix?: string | null;
	firstName?: string | null;
	lastName?: string | null;
	applicantFullName: string;
	gender?: string | null;
	passportNo?: string | null;
	nationality?: string | null;
	dateOfBirth?: string | null;
	govtFeeReference?: string | null;
	createdAtUtc?: string | null;
	existingDraftId?: number | null;
	existingDraftStage?: string | null;
	hasActiveBrowserSession: boolean;
}

export interface PrintPendingVisaListResponse {
	items: PrintPendingVisaItem[];
	totalCount: number;
	missingGovtDataCount: number;
	preparedDraftCount: number;
	salesPortalConfigured: boolean;
	salesPortalReachable: boolean;
	notice?: string | null;
}

export interface ApplicatorPreset {
	id: number;
	name: string;
	targetType: ApplicatorTargetType | string;
	applicationCountryCode?: string | null;
	visaType?: string | null;
	entryCount?: string | null;
	visaValidity?: string | null;
	applicationFor?: string | null;
	vfsCenter?: string | null;
	saudiMission?: string | null;
	portOfEntry?: string | null;
	purposeOfVisit?: string | null;
	transportMode?: string | null;
	isDefault: boolean;
	isActive: boolean;
	createdBy?: string | null;
	createdAtUtc: string;
	updatedAtUtc: string;
}

export interface PaymentCardSummary {
	id: number;
	label: string;
	cardholderName: string;
	maskedCardNumber: string;
	last4: string;
	cardBrand: string;
	expiryMonth: string;
	expiryYear: string;
	isDefault: boolean;
	isActive: boolean;
	createdBy?: string | null;
	createdAtUtc: string;
	updatedAtUtc: string;
}

export interface FillPaymentCardResponse {
	draftId: number;
	cardId: number;
	cardLabel: string;
	maskedCardNumber: string;
	filledFieldCount: number;
	filledFields: string[];
	message: string;
}

export interface CreateExtensionPairingResponse {
	pairingId: number;
	draftId: number;
	pairingCode: string;
	status: string;
	expiresAtUtc: string;
}

export interface ExtensionPairingStatus {
	pairingId: number;
	draftId: number;
	status: string;
	expiresAtUtc: string;
	approvedAtUtc?: string | null;
	exchangedAtUtc?: string | null;
}

export interface ExtensionSessionInfo {
	sessionId: number;
	draftId: number;
	draftReferenceCode: string;
	targetType: string;
	targetPortalUrl: string;
	appliedPresetName?: string | null;
	extensionId?: string | null;
	deviceLabel?: string | null;
	expiresAtUtc: string;
	lastUsedAtUtc?: string | null;
}

export interface StartSessionResponse {
	draftId: number;
	sessionStatus: string;
	stage: string;
	currentUrl?: string | null;
	pauseReason?: string | null;
	message: string;
}

const TOKEN_KEY = 'tx_applicator_token';
const USER_KEY = 'tx_applicator_user';

export function getToken(): string | null {
	if (typeof localStorage === 'undefined') return null;
	return localStorage.getItem(TOKEN_KEY);
}

export function getStoredUser(): ApplicatorUser | null {
	if (typeof localStorage === 'undefined') return null;
	const raw = localStorage.getItem(USER_KEY);
	if (!raw) return null;
	try {
		return JSON.parse(raw) as ApplicatorUser;
	} catch {
		return null;
	}
}

export function saveAuth(token: string, user: ApplicatorUser) {
	localStorage.setItem(TOKEN_KEY, token);
	localStorage.setItem(USER_KEY, JSON.stringify(user));
}

export function clearAuth() {
	localStorage.removeItem(TOKEN_KEY);
	localStorage.removeItem(USER_KEY);
}

async function apiFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
	const token = getToken();
	const headers = new Headers(init.headers);
	if (token) headers.set('Authorization', `Bearer ${token}`);

	if (!(init.body instanceof FormData) && !headers.has('Content-Type') && init.body) {
		headers.set('Content-Type', 'application/json');
	}

	const res = await fetch(`${API_BASE_URL}${path}`, { ...init, headers });
	if (res.status === 401) {
		clearAuth();
		if (typeof window !== 'undefined' && !window.location.pathname.startsWith('/login')) {
			window.location.href = '/login';
		}
		throw new Error('Please sign in again.');
	}

	if (!res.ok) {
		let message = `Request failed (${res.status})`;
		try {
			const data = await res.json();
			if (data?.message) message = data.message;
		} catch {
			// ignore non-json
		}
		throw new Error(message);
	}

	if (res.status === 204) return undefined as T;
	return (await res.json()) as T;
}

export const api = {
	login: (email: string, password: string) =>
		apiFetch<{ accessToken: string; expiresAtUtc: string; user: ApplicatorUser }>('/api/auth/login', {
			method: 'POST',
			body: JSON.stringify({ email, password })
		}),

	getOcrStatus: () => apiFetch<PassportOcrStatus>('/api/ocr/status'),

	getTargets: () => apiFetch<ApplicatorTargetConfig[]>('/api/drafts/targets'),

	listDrafts: () => apiFetch<ApplicatorDraftSummary[]>('/api/drafts'),

	getDraft: (id: number) => apiFetch<ApplicatorDraftDetail>(`/api/drafts/${id}`),

	createDraft: (payload: {
		targetType: string;
		visaCategory?: string;
		vfsCenter?: string;
		customerEmail?: string;
		customerPhone?: string;
		externalReferenceNo?: string;
		notes?: string;
		presetId?: number;
		applicationCountryCode?: string;
		visaType?: string;
		entryCount?: string;
		visaValidity?: string;
		applicationFor?: string;
		saudiMission?: string;
		portOfEntry?: string;
		purposeOfVisit?: string;
		transportMode?: string;
		invitationNumber?: string;
		sponsorIdentificationNumber?: string;
	}) =>
		apiFetch<ApplicatorDraftDetail>('/api/drafts', {
			method: 'POST',
			body: JSON.stringify(payload)
		}),

	updateDraft: (id: number, payload: Record<string, string | null | undefined>) =>
		apiFetch<ApplicatorDraftDetail>(`/api/drafts/${id}`, {
			method: 'PUT',
			body: JSON.stringify(payload)
		}),

	applyPresetToDraft: (draftId: number, presetId: number) =>
		apiFetch<ApplicatorDraftDetail>(`/api/drafts/${draftId}/apply-preset`, {
			method: 'POST',
			body: JSON.stringify({ presetId })
		}),

	uploadPassport: (draftId: number, file: File) => {
		const fd = new FormData();
		fd.append('file', file);
		return apiFetch<ApplicatorApplicant>(`/api/drafts/${draftId}/applicants/passport`, {
			method: 'POST',
			body: fd
		});
	},

	uploadAdditionalPassportPage: (draftId: number, applicantId: number, file: File) => {
		const fd = new FormData();
		fd.append('file', file);
		return apiFetch<ApplicatorApplicant>(
			`/api/drafts/${draftId}/applicants/${applicantId}/passport-page`,
			{
				method: 'POST',
				body: fd
			}
		);
	},

	updateApplicant: (
		draftId: number,
		applicantId: number,
		payload: {
			prefix?: string;
			firstName: string;
			secondName?: string;
			otherName?: string;
			lastName: string;
			passportNumber: string;
			dateOfBirth: string;
			issueDate?: string;
			expiryDate: string;
			placeOfBirth?: string;
			placeOfIssue?: string;
			passportType?: string;
			hasArabicPassport?: boolean | null;
			nationalityCode?: string;
			nationality: string;
			issuingCountryCode?: string;
			gender?: string;
			maritalStatus?: string;
			religion?: string;
			occupation?: string;
			qualification?: string;
			sourceOfDegree?: string;
			phoneCountryCode?: string;
			phoneNumber?: string;
			email?: string;
			portOfEntry?: string;
			purposeOfVisit?: string;
			transportMode?: string;
			city?: string;
			district?: string;
			addressLine1?: string;
			addressLine2?: string;
			postalCode?: string;
			isHumanVerified: boolean;
			confirmIdentityReverification?: boolean;
		}
	) =>
		apiFetch<ApplicatorApplicant>(`/api/drafts/${draftId}/applicants/${applicantId}`, {
			method: 'PUT',
			body: JSON.stringify(payload)
		}),

	listPresets: (targetType?: string, includeInactive = false) => {
		const params = new URLSearchParams();
		if (targetType) params.set('targetType', targetType);
		if (includeInactive) params.set('includeInactive', 'true');
		const qs = params.toString();
		return apiFetch<ApplicatorPreset[]>(`/api/presets${qs ? `?${qs}` : ''}`);
	},

	createPreset: (payload: {
		name: string;
		targetType: string;
		applicationCountryCode?: string | null;
		visaType?: string | null;
		entryCount?: string | null;
		visaValidity?: string | null;
		applicationFor?: string | null;
		vfsCenter?: string | null;
		saudiMission?: string | null;
		portOfEntry?: string | null;
		purposeOfVisit?: string | null;
		transportMode?: string | null;
		isDefault?: boolean;
	}) =>
		apiFetch<ApplicatorPreset>('/api/presets', {
			method: 'POST',
			body: JSON.stringify(payload)
		}),

	updatePreset: (id: number, payload: Record<string, string | boolean | null | undefined>) =>
		apiFetch<ApplicatorPreset>(`/api/presets/${id}`, {
			method: 'PUT',
			body: JSON.stringify(payload)
		}),

	duplicatePreset: (id: number) =>
		apiFetch<ApplicatorPreset>(`/api/presets/${id}/duplicate`, {
			method: 'POST'
		}),

	deactivatePreset: (id: number) =>
		apiFetch<void>(`/api/presets/${id}/deactivate`, {
			method: 'POST'
		}),

	setDefaultPreset: (id: number) =>
		apiFetch<ApplicatorPreset>(`/api/presets/${id}/set-default`, {
			method: 'POST'
		}),

	createExtensionPairing: (draftId: number, extensionId?: string) =>
		apiFetch<CreateExtensionPairingResponse>('/api/extension/pairing/create', {
			method: 'POST',
			body: JSON.stringify({ draftId, extensionId: extensionId || null })
		}),

	approveExtensionPairing: (pairingId: number, extensionId?: string) =>
		apiFetch<ExtensionPairingStatus>('/api/extension/pairing/approve', {
			method: 'POST',
			body: JSON.stringify({ pairingId, extensionId: extensionId || null })
		}),

	getExtensionPairingStatus: (pairingId: number) =>
		apiFetch<ExtensionPairingStatus>(`/api/extension/pairing/${pairingId}`),

	listDraftExtensionSessions: (draftId: number) =>
		apiFetch<ExtensionSessionInfo[]>(`/api/extension/drafts/${draftId}/sessions`),

	revokeExtensionSession: (payload: { sessionId?: number; draftId?: number }) =>
		apiFetch<{ revoked: number }>('/api/extension/session/revoke', {
			method: 'POST',
			body: JSON.stringify(payload)
		}),

	deleteApplicant: (draftId: number, applicantId: number) =>
		apiFetch<void>(`/api/drafts/${draftId}/applicants/${applicantId}`, {
			method: 'DELETE'
		}),

	startSession: (draftId: number) =>
		apiFetch<StartSessionResponse>(`/api/drafts/${draftId}/session/start`, {
			method: 'POST'
		}),

	executeStep: (
		draftId: number,
		action: 'AutoFill' | 'PauseForHuman' | 'MarkFinalReview' | 'MarkPayment' | 'Complete' | 'Cancel',
		extra?: { pauseReason?: string; externalReferenceNo?: string }
	) =>
		apiFetch<StartSessionResponse>(`/api/drafts/${draftId}/session/step`, {
			method: 'POST',
			body: JSON.stringify({ action, ...extra })
		}),

	closeSession: (draftId: number) =>
		apiFetch<void>(`/api/drafts/${draftId}/session/close`, {
			method: 'POST'
		}),

	listPaymentCards: (includeInactive = false) =>
		apiFetch<PaymentCardSummary[]>(`/api/payment-cards${includeInactive ? '?includeInactive=true' : ''}`),

	createPaymentCard: (payload: {
		label: string;
		cardholderName: string;
		cardNumber: string;
		expiryMonth: string;
		expiryYear: string;
		isDefault: boolean;
	}) =>
		apiFetch<PaymentCardSummary>('/api/payment-cards', {
			method: 'POST',
			body: JSON.stringify(payload)
		}),

	updatePaymentCard: (
		id: number,
		payload: {
			label: string;
			cardholderName: string;
			cardNumber?: string | null;
			expiryMonth: string;
			expiryYear: string;
			isDefault: boolean;
		}
	) =>
		apiFetch<PaymentCardSummary>(`/api/payment-cards/${id}`, {
			method: 'PUT',
			body: JSON.stringify(payload)
		}),

	setDefaultPaymentCard: (id: number) =>
		apiFetch<PaymentCardSummary>(`/api/payment-cards/${id}/set-default`, {
			method: 'POST'
		}),

	deactivatePaymentCard: (id: number) =>
		apiFetch<void>(`/api/payment-cards/${id}/deactivate`, {
			method: 'POST'
		}),

	fillSessionCard: (draftId: number, cardId?: number | null) =>
		apiFetch<FillPaymentCardResponse>(`/api/drafts/${draftId}/session/fill-card`, {
			method: 'POST',
			body: JSON.stringify({ cardId: cardId ?? null })
		}),

	listPrintPendingVisas: (search?: string) => {
		const qs = search?.trim() ? `?search=${encodeURIComponent(search.trim())}` : '';
		return apiFetch<PrintPendingVisaListResponse>(`/api/print-pending/visas${qs}`);
	},

	preparePrintPendingDraft: (visaApplicationId: number, applicantId?: number | null) =>
		apiFetch<ApplicatorDraftDetail>(`/api/print-pending/visas/${visaApplicationId}/prepare-draft`, {
			method: 'POST',
			body: JSON.stringify({ applicantId: applicantId ?? null })
		}),

	captureSessionPdf: async (
		draftId: number
	): Promise<{ blob: Blob; fileName: string; contentType: string }> => {
		const token = getToken();
		const headers = new Headers();
		if (token) headers.set('Authorization', `Bearer ${token}`);

		const res = await fetch(`${API_BASE_URL}/api/drafts/${draftId}/session/capture-pdf`, {
			method: 'GET',
			headers
		});

		if (res.status === 401) {
			clearAuth();
			if (typeof window !== 'undefined' && !window.location.pathname.startsWith('/login')) {
				window.location.href = '/login';
			}
			throw new Error('Please sign in again.');
		}

		if (!res.ok) {
			let message = `Unable to capture PDF (${res.status})`;
			try {
				const data = await res.json();
				if (data?.message) message = data.message;
			} catch {
				// ignore non-json
			}
			throw new Error(message);
		}

		const contentDisposition = res.headers.get('content-disposition') || '';
		let fileName = `draft-${draftId}-bahrain-visa.pdf`;
		const utf8Match = /filename\*=UTF-8''([^;]+)/i.exec(contentDisposition);
		const basicMatch = /filename="?([^";]+)"?/i.exec(contentDisposition);
		if (utf8Match?.[1]) {
			try {
				fileName = decodeURIComponent(utf8Match[1]);
			} catch {
				fileName = utf8Match[1];
			}
		} else if (basicMatch?.[1]) {
			fileName = basicMatch[1];
		}
		fileName = fileName.replace(/[\\/]+/g, '_').trim() || `draft-${draftId}-bahrain-visa.pdf`;
		const blob = await res.blob();
		return {
			blob,
			fileName,
			contentType: res.headers.get('content-type') || blob.type || 'application/pdf'
		};
	},

	downloadPassport: async (
		draftId: number,
		applicantId: number
	): Promise<{ blob: Blob; fileName: string; contentType: string }> => {
		const token = getToken();
		const headers = new Headers();
		if (token) headers.set('Authorization', `Bearer ${token}`);

		const res = await fetch(
			`${API_BASE_URL}/api/drafts/${draftId}/applicants/${applicantId}/passport`,
			{ method: 'GET', headers }
		);

		if (res.status === 401) {
			clearAuth();
			if (typeof window !== 'undefined' && !window.location.pathname.startsWith('/login')) {
				window.location.href = '/login';
			}
			throw new Error('Please sign in again.');
		}

		if (!res.ok) {
			let message = `Unable to download passport (${res.status})`;
			try {
				const data = await res.json();
				if (data?.message) message = data.message;
			} catch {
				// ignore non-json
			}
			throw new Error(message);
		}

		const contentDisposition = res.headers.get('content-disposition') || '';
		let fileName = `applicant-${applicantId}-passport`;
		const utf8Match = /filename\*=UTF-8''([^;]+)/i.exec(contentDisposition);
		const basicMatch = /filename="?([^";]+)"?/i.exec(contentDisposition);
		if (utf8Match?.[1]) {
			try {
				fileName = decodeURIComponent(utf8Match[1]);
			} catch {
				fileName = utf8Match[1];
			}
		} else if (basicMatch?.[1]) {
			fileName = basicMatch[1];
		}

		fileName = fileName.replace(/[\\/]+/g, '_').trim() || `applicant-${applicantId}-passport`;
		const blob = await res.blob();
		return {
			blob,
			fileName,
			contentType: res.headers.get('content-type') || blob.type || 'application/octet-stream'
		};
	}
};

export const TARGET_OPTIONS: ReadonlyArray<{
	value: ApplicatorTargetType;
	label: string;
	subtitle: string;
	defaultCategory: string;
}> = [
	{
		value: 'SaudiVfs',
		label: 'Saudi VFS Appointment',
		subtitle: 'connect.tasheer.com',
		defaultCategory: 'Saudi Tourist / Business Visa'
	},
	{
		value: 'BahrainVisa',
		label: 'Bahrain VISA Applicator',
		subtitle: 'evisa.gov.bh · Apply',
		defaultCategory: '14 Days Tourist eVisa'
	},
	{
		value: 'BahrainVisaCheck',
		label: 'Bahrain VISA Check',
		subtitle: 'evisa.gov.bh · Status Check',
		defaultCategory: 'Visa Status Check'
	},
	{
		value: 'BahrainVisaPayPrint',
		label: 'Bahrain VISA Pay & Print',
		subtitle: 'evisa.gov.bh · Pay & Print',
		defaultCategory: 'Pay For Application & Print'
	}
];

export function targetLabel(targetType: string): string {
	const match = TARGET_OPTIONS.find((t) => t.value === targetType);
	if (match) return match.label;
	switch (targetType) {
		case 'SaudiVfs':
			return 'Saudi VFS Appointment';
		case 'BahrainVisaPayPrint':
			return 'Bahrain VISA Pay & Print';
		case 'BahrainVisaCheck':
			return 'Bahrain VISA Check';
		case 'BahrainVisa':
			return 'Bahrain VISA Applicator';
		default:
			return targetType;
	}
}

export function stageLabel(stage: string): string {
	switch (stage) {
		case 'DraftCreated':
			return 'Draft Created';
		case 'OcrVerified':
			return 'Passport Ready';
		case 'BrowserRunning':
			return 'Live Browser Active';
		case 'WaitingForHumanAction':
			return 'Needs Your Input';
		case 'WaitingForFinalReview':
			return 'Final Review';
		case 'WaitingForPayment':
			return 'Ready for Payment';
		case 'Completed':
			return 'Submitted';
		case 'Cancelled':
			return 'Cancelled';
		case 'Failed':
			return 'Needs Attention';
		default:
			return stage;
	}
}

export function stageBadgeClass(stage: string): string {
	switch (stage) {
		case 'Completed':
			return 'bg-emerald-50 text-emerald-700 border-emerald-200';
		case 'WaitingForHumanAction':
		case 'WaitingForFinalReview':
		case 'WaitingForPayment':
			return 'bg-amber-50 text-amber-800 border-amber-200';
		case 'BrowserRunning':
		case 'OcrVerified':
			return 'bg-sky-50 text-sky-700 border-sky-200';
		case 'Cancelled':
		case 'Failed':
			return 'bg-rose-50 text-rose-700 border-rose-200';
		default:
			return 'bg-slate-100 text-slate-700 border-slate-200';
	}
}
