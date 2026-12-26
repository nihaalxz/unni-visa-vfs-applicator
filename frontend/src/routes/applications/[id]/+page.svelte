<script lang="ts">
	import { onDestroy, onMount } from 'svelte';
	import { page } from '$app/stores';
	import {
		api,
		getStoredUser,
		getToken,
		stageBadgeClass,
		stageLabel,
		targetLabel,
		WS_BASE_URL,
		type ApplicatorApplicant,
		type ApplicatorDraftDetail,
		type ApplicatorPreset,
		type BrowserMode,
		type PaymentCardSummary
	} from '$lib/api';
	import {
		computeTasheerReadiness,
		loadBrowserModePreference,
		saveBrowserModePreference
	} from '$lib/portalUtils';
	import {
		LatestFrameCanvasRenderer,
		parseIncomingBinaryFrame,
		QuickInputTracker,
		RemoteDiagnosticsTracker,
		WheelBatcher,
		type DiagnosticsSnapshot,
		type QuickInputDeliveryState
	} from '$lib/remoteBrowser';
	import BrowserModeSelector from '$lib/components/BrowserModeSelector.svelte';
	import LocalBrowserWorkspace from '$lib/components/LocalBrowserWorkspace.svelte';
	import ApplicantEditorPanel, { type ApplicantEditBuffer } from '$lib/components/ApplicantEditorPanel.svelte';
	import {
		ArrowLeft,
		Upload,
		CheckCircle2,
		AlertTriangle,
		Play,
		Square,
		Wand2,
		PauseCircle,
		CreditCard,
		Save,
		Trash2,
		RefreshCw,
		Send,
		Maximize2,
		Minimize2,
		Printer,
		Eye,
		Download,
		X
	} from 'lucide-svelte';

	const draftId = $derived(Number($page.params.id));

	let draft = $state<ApplicatorDraftDetail | null>(null);
	let loading = $state(true);
	let errorMsg = $state('');
	let successBanner = $state('');

	let uploadingPassport = $state(false);
	let uploadingExtraPageFor = $state<number | null>(null);
	let savingDraft = $state(false);
	let savingApplicantId = $state<number | null>(null);
	let sessionBusy = $state(false);
	let applyingPreset = $state(false);
	let presets = $state<ApplicatorPreset[]>([]);
	let selectedPresetId = $state('');
	let paymentCards = $state<PaymentCardSummary[]>([]);
	let selectedCardId = $state<number | null>(null);
	let fillingCard = $state(false);
	const isAdmin = $derived(getStoredUser()?.role === 'Admin');

	// Editable draft fields
	let customerEmail = $state('');
	let customerPhone = $state('');
	let visaCategory = $state('');
	let vfsCenter = $state('');
	let travelDate = $state('');
	let hotelOrHostAddress = $state('');
	let notes = $state('');
	let applicationCountryCode = $state('');
	let visaType = $state('');
	let entryCount = $state('');
	let visaValidity = $state('');
	let applicationFor = $state('');
	let saudiMission = $state('');
	let portOfEntry = $state('');
	let purposeOfVisit = $state('');
	let transportMode = $state('');
	let invitationNumber = $state('');
	let sponsorIdentificationNumber = $state('');

	// Editable applicant buffers keyed by applicant id
	let edits = $state<Record<number, ApplicantEditBuffer>>({});

	// Live remote browser state (Option A)
	let ws: WebSocket | null = null;
	let hasFrame = $state(false);
	let lastMouseMoveAt = 0;
	let lastMouseX = -1;
	let lastMouseY = -1;
	let liveUrl = $state('');
	let quickTypeText = $state('');
	let quickInputState = $state<QuickInputDeliveryState>('idle');
	let quickInputEl = $state<HTMLInputElement | null>(null);
	let externalRefInput = $state('');
	let showCompleteBox = $state(false);
	let viewportEl = $state<HTMLDivElement | null>(null);
	let frameCanvasEl = $state<HTMLCanvasElement | null>(null);
	let wsConnected = $state(false);
	let hoverTracking = $state(false);
	let showDiagnostics = $state(false);
	let diagSnapshot = $state<DiagnosticsSnapshot | null>(null);
	let clientFrameFeedback = false;
	let lastWsStatusAt = 0;
	let intentionalDisconnect = false;
	let reconnectAttempt = 0;
	let reconnectTimer: ReturnType<typeof setTimeout> | null = null;
	let pingTimer: ReturnType<typeof setInterval> | null = null;
	let diagRefreshTimer: ReturnType<typeof setInterval> | null = null;
	let lastFeedbackAckAt = 0;
	let lastFeedbackSeq = 0;
	let wideBrowser = $state(true);
	let remoteWidth = $state(960);
	let remoteHeight = $state(640);
	let viewingPassport = $state(false);
	let passportPreview = $state<{
		url: string;
		fileName: string;
		contentType: string;
		isPdf: boolean;
	} | null>(null);
	let inlinePassportLoading = $state(false);
	let inlinePassportError = $state('');
	let inlinePassportPreview = $state<{
		url: string;
		fileName: string;
		contentType: string;
		isPdf: boolean;
	} | null>(null);
	let inlinePassportKey = '';

	const diagnostics = new RemoteDiagnosticsTracker();
	const quickTracker = new QuickInputTracker();
	const wheelBatcher = new WheelBatcher((payload) => {
		diagnostics.markUserInputSent();
		sendWs({ type: 'wheel', x: payload.x, y: payload.y, deltaX: payload.deltaX, deltaY: payload.deltaY });
	}, 16, true);
	const canvasRenderer = new LatestFrameCanvasRenderer({
		onFirstFrame: () => {
			if (!hasFrame) hasFrame = true;
		},
		onFrameDropped: () => {
			diagnostics.recordFrameDropped();
		},
		onFrameRendered: (decodeMs, drawMs, seq) => {
			if (!hasFrame) hasFrame = true;
			diagnostics.recordFrameRendered(decodeMs, drawMs);
			if (clientFrameFeedback && seq !== null && seq > lastFeedbackSeq) {
				lastFeedbackSeq = seq;
				const now = performance.now();
				if (now - lastFeedbackAckAt >= 80) {
					lastFeedbackAckAt = now;
					sendWs({ type: 'frame_ack', seq });
				}
			}
		}
	});

	$effect(() => {
		canvasRenderer.attachCanvas(frameCanvasEl);
	});

	$effect(() => {
		diagnostics.setEnabled(showDiagnostics);
		if (pingTimer) {
			clearInterval(pingTimer);
			pingTimer = null;
		}
		if (diagRefreshTimer) {
			clearInterval(diagRefreshTimer);
			diagRefreshTimer = null;
		}
		if (showDiagnostics && wsConnected) {
			const ping = diagnostics.createPing();
			if (ping) sendWs(ping);
			diagSnapshot = diagnostics.sampleAndResetWindow();
			pingTimer = setInterval(() => {
				const nextPing = diagnostics.createPing();
				if (nextPing) sendWs(nextPing);
			}, 2000);
			diagRefreshTimer = setInterval(() => {
				diagSnapshot = diagnostics.sampleAndResetWindow();
			}, 1000);
		} else if (!showDiagnostics) {
			diagSnapshot = null;
		}
	});
	let browserMode = $state<BrowserMode>('EmbeddedBrowser');
	let pendingModeSwitch = $state<BrowserMode | null>(null);
	let selectedApplicantId = $state<number | null>(null);
	let dirtyApplicantIds = $state<Set<number>>(new Set());
	let dirtyDraftDetails = $state(false);
	let capturingPdf = $state(false);
	let externalReferenceNoField = $state('');

	interface RemoteSelectOption {
		index: number;
		value: string;
		text: string;
		disabled: boolean;
	}

	interface OpenRemoteSelect {
		rect: { left: number; top: number; width: number; height: number };
		selectedIndex: number;
		options: RemoteSelectOption[];
	}

	let openSelect = $state<OpenRemoteSelect | null>(null);
	let selectFilter = $state('');
	let filteredSelectOptions = $derived.by(() => {
		if (!openSelect) return [];
		const q = selectFilter.trim().toLowerCase();
		if (!q) return openSelect.options;
		return openSelect.options.filter((o) => o.text.toLowerCase().includes(q));
	});
	let selectMenuStyle = $derived.by(() => {
		if (!openSelect) return '';
		const { left, top, width, height } = openSelect.rect;
		const openUpward = (top + height) / remoteHeight > 0.65;
		const leftPct = Math.max(0, Math.min(72, (left / remoteWidth) * 100));
		const minWidthPct = Math.max(14, Math.min(45, (width / remoteWidth) * 100));
		const verticalPos = openUpward
			? `bottom: ${((remoteHeight - top) / remoteHeight) * 100}%;`
			: `top: ${((top + height) / remoteHeight) * 100}%;`;
		return `left: ${leftPct}%; min-width: ${minWidthPct}%; ${verticalPos}`;
	});

	function markApplicantDirty(applicantId: number) {
		if (!dirtyApplicantIds.has(applicantId)) {
			const next = new Set(dirtyApplicantIds);
			next.add(applicantId);
			dirtyApplicantIds = next;
		}
	}

	function clearApplicantDirty(applicantId: number) {
		if (dirtyApplicantIds.has(applicantId)) {
			const next = new Set(dirtyApplicantIds);
			next.delete(applicantId);
			dirtyApplicantIds = next;
		}
	}

	function syncFormState(
		data: ApplicatorDraftDetail,
		opts?: { forceApplicants?: number[]; forceDraft?: boolean; syncMode?: boolean }
	) {
		draft = data;
		if (opts?.forceDraft || !dirtyDraftDetails) {
			customerEmail = data.customerEmail || '';
			customerPhone = data.customerPhone || '';
			visaCategory = data.visaCategory || '';
			vfsCenter = data.vfsCenter || '';
			travelDate = data.travelDate || '';
			hotelOrHostAddress = data.hotelOrHostAddress || '';
			notes = data.notes || '';
			applicationCountryCode = data.applicationCountryCode || '';
			visaType = data.visaType || data.visaCategory || '';
			entryCount = data.entryCount || '';
			visaValidity = data.visaValidity || '';
			applicationFor = data.applicationFor || '';
			saudiMission = data.saudiMission || '';
			portOfEntry = data.portOfEntry || '';
			purposeOfVisit = data.purposeOfVisit || '';
			transportMode = data.transportMode || '';
			invitationNumber = data.invitationNumber || '';
			sponsorIdentificationNumber = data.sponsorIdentificationNumber || '';
			externalReferenceNoField = data.externalReferenceNo || '';
			selectedPresetId = data.appliedPresetId ? String(data.appliedPresetId) : '';
			if (opts?.forceDraft) {
				dirtyDraftDetails = false;
			}
		}
		liveUrl = data.activeBrowserUrl || data.targetPortalUrl || '';
		externalRefInput = data.externalReferenceNo || '';

		const forceSet = new Set(opts?.forceApplicants ?? []);
		const nextEdits: typeof edits = {};
		for (const app of data.applicants) {
			if (!forceSet.has(app.id) && dirtyApplicantIds.has(app.id) && edits[app.id]) {
				nextEdits[app.id] = edits[app.id];
			} else {
				nextEdits[app.id] = {
					prefix: app.prefix || '',
					firstName: app.firstName || '',
					secondName: app.secondName || '',
					otherName: app.otherName || '',
					lastName: app.lastName || '',
					passportNumber: app.passportNumber || '',
					dateOfBirth: app.dateOfBirth || '',
					issueDate: app.issueDate || '',
					expiryDate: app.expiryDate || '',
					placeOfBirth: app.placeOfBirth || '',
					placeOfIssue: app.placeOfIssue || '',
					passportType: app.passportType || '',
					hasArabicPassport:
						app.hasArabicPassport === true
							? 'true'
							: app.hasArabicPassport === false
								? 'false'
								: '',
					nationalityCode: app.nationalityCode || '',
					nationality: app.nationality || '',
					issuingCountryCode: app.issuingCountryCode || '',
					gender: app.gender || 'Male',
					maritalStatus: app.maritalStatus || '',
					religion: app.religion || '',
					occupation: app.occupation || '',
					qualification: app.qualification || '',
					sourceOfDegree: app.sourceOfDegree || '',
					phoneCountryCode: app.phoneCountryCode || '',
					phoneNumber: app.phoneNumber || '',
					email: app.email || '',
					portOfEntry: app.portOfEntry || '',
					purposeOfVisit: app.purposeOfVisit || '',
					transportMode: app.transportMode || '',
					city: app.city || '',
					district: app.district || '',
					addressLine1: app.addressLine1 || '',
					addressLine2: app.addressLine2 || '',
					postalCode: app.postalCode || '',
					isHumanVerified: app.isHumanVerified
				};
				if (forceSet.has(app.id)) {
					clearApplicantDirty(app.id);
				}
			}
		}
		edits = nextEdits;

		if (
			selectedApplicantId === null ||
			!data.applicants.some((a) => a.id === selectedApplicantId)
		) {
			selectedApplicantId = data.applicants[0]?.id ?? null;
		}

		if (opts?.syncMode) {
			browserMode = loadBrowserModePreference(
				data.id,
				data.targetType,
				data.defaultBrowserMode,
				data.hasActiveBrowserSession
			);
		}
	}

	const activeApplicant = $derived.by(() => {
		if (!draft || draft.applicants.length === 0) return null;
		return draft.applicants.find((a) => a.id === selectedApplicantId) ?? draft.applicants[0];
	});

	const activeReadiness = $derived.by(() => {
		if (!draft) return null;
		return computeTasheerReadiness(draft, activeApplicant);
	});

	async function loadDraft() {
		loading = true;
		errorMsg = '';
		try {
			const [data, presetList, cardList] = await Promise.all([
				api.getDraft(draftId),
				api.listPresets().catch(() => [] as ApplicatorPreset[]),
				api.listPaymentCards().catch(() => [] as PaymentCardSummary[])
			]);
			presets = presetList;
			paymentCards = cardList;
			if (cardList.length > 0 && (!selectedCardId || !cardList.some((c) => c.id === selectedCardId))) {
				selectedCardId = (cardList.find((c) => c.isDefault) ?? cardList[0]).id;
			}
			syncFormState(data, { forceDraft: true, syncMode: true });
			const autoStartRequested = $page.url.searchParams.get('autostart') === '1';
			if (browserMode === 'EmbeddedBrowser' && data.hasActiveBrowserSession) {
				connectWebSocket();
			} else if (
				autoStartRequested &&
				browserMode === 'EmbeddedBrowser' &&
				!data.hasActiveBrowserSession &&
				data.stage !== 'Completed' &&
				data.stage !== 'Cancelled'
			) {
				void handleStartSession();
			}
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to load draft.';
		} finally {
			loading = false;
		}
	}

	async function refreshDraftOnly() {
		try {
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
		} catch {
			// Ignore silent refresh error
		}
	}

	async function handleApplyPreset() {
		if (!selectedPresetId || !draft) return;
		applyingPreset = true;
		errorMsg = '';
		successBanner = '';
		try {
			const updated = await api.applyPresetToDraft(draftId, Number(selectedPresetId));
			syncFormState(updated, { forceDraft: true });
			successBanner = `Applied preset '${updated.appliedPresetName ?? ''}' to this application.`;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not apply preset.';
		} finally {
			applyingPreset = false;
		}
	}

	function handleBrowserModeSelect(nextMode: BrowserMode) {
		if (!draft || nextMode === browserMode) return;

		if (
			nextMode === 'LocalBrowser' &&
			(draft.hasActiveBrowserSession || wsConnected)
		) {
			pendingModeSwitch = nextMode;
			return;
		}

		pendingModeSwitch = null;
		browserMode = nextMode;
		saveBrowserModePreference(draft.id, draft.targetType, nextMode);

		if (nextMode === 'EmbeddedBrowser' && draft.hasActiveBrowserSession && !wsConnected) {
			connectWebSocket();
		}
	}

	async function confirmCloseAndSwitchToLocal() {
		if (!draft) return;
		sessionBusy = true;
		errorMsg = '';
		try {
			if (draft.hasActiveBrowserSession) {
				await api.closeSession(draftId);
			}
			disconnectWebSocket();
			clearRemoteCanvas();
			pendingModeSwitch = null;
			browserMode = 'LocalBrowser';
			saveBrowserModePreference(draft.id, draft.targetType, 'LocalBrowser');
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
			successBanner = 'Closed remote browser session and switched to Local Browser mode.';
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not close remote browser session.';
		} finally {
			sessionBusy = false;
		}
	}

	function clearRemoteCanvas() {
		hasFrame = false;
		canvasRenderer.reset();
	}

	function maybeAutoFocusQuickInput(pauseReason?: string | null) {
		if (!pauseReason || !pauseReason.toLowerCase().includes('captcha')) return;
		if (typeof document === 'undefined' || !quickInputEl) return;
		const active = document.activeElement as HTMLElement | null;
		if (
			active &&
			active !== document.body &&
			(active === viewportEl ||
				active.tagName === 'INPUT' ||
				active.tagName === 'TEXTAREA' ||
				active.tagName === 'SELECT')
		) {
			return;
		}
		quickInputEl.focus();
	}

	function disconnectWebSocket(intentional = true) {
		intentionalDisconnect = intentional;
		if (reconnectTimer) {
			clearTimeout(reconnectTimer);
			reconnectTimer = null;
		}
		if (pingTimer) {
			clearInterval(pingTimer);
			pingTimer = null;
		}
		if (diagRefreshTimer) {
			clearInterval(diagRefreshTimer);
			diagRefreshTimer = null;
		}
		wheelBatcher.reset();
		if (ws) {
			const old = ws;
			ws = null;
			old.onclose = null;
			old.close();
		}
		wsConnected = false;
		diagnostics.setConnected(false);
		quickInputState = quickTracker.handleDisconnect();
		openSelect = null;
	}

	function connectWebSocket() {
		disconnectWebSocket(true);
		intentionalDisconnect = false;
		const token = getToken();
		if (!token) return;

		const url = `${WS_BASE_URL}/ws/sessions/${draftId}?access_token=${encodeURIComponent(token)}`;
		const socket = new WebSocket(url);
		socket.binaryType = 'arraybuffer';

		socket.onopen = () => {
			reconnectAttempt = 0;
			wsConnected = true;
			diagnostics.setConnected(true);
			sendWs({ type: 'hello', supportsFrameHeader: true });
			if (showDiagnostics) {
				const ping = diagnostics.createPing();
				if (ping) sendWs(ping);
			}
			setTimeout(() => maybeAutoFocusQuickInput(draft?.pauseReason), 0);
		};

		socket.onmessage = (event) => {
			if (event.data instanceof ArrayBuffer) {
				diagnostics.recordFrameReceived(event.data.byteLength);
				const parsed = parseIncomingBinaryFrame(event.data);
				canvasRenderer.enqueue(parsed);
			} else if (typeof event.data === 'string') {
				try {
					const payload = JSON.parse(event.data);
					if (payload.type === 'pong') {
						if (typeof payload.id === 'number') {
							diagnostics.handlePong(payload.id);
						}
					} else if (payload.type === 'input_ack') {
						const nextState = quickTracker.handleAck(String(payload.id ?? ''), String(payload.status ?? 'error'));
						quickInputState = nextState;
						if (nextState === 'delivered') {
							quickTypeText = '';
						} else if (nextState === 'failed') {
							errorMsg = payload.status === 'overloaded'
								? 'Browser input queue busy — your text was preserved; click Send Text to retry.'
								: 'Could not deliver text to remote browser — retry when ready.';
						}
					} else if (payload.type === 'meta') {
						if (payload.width) remoteWidth = Number(payload.width);
						if (payload.height) remoteHeight = Number(payload.height);
						if (payload.url) liveUrl = payload.url;
						clientFrameFeedback = Boolean(payload.clientFrameFeedback);
						if (typeof payload.wheelBatchMs === 'number') {
							wheelBatcher.setIntervalMs(payload.wheelBatchMs);
						}
					} else if (payload.type === 'status' && draft) {
						lastWsStatusAt = performance.now();
						draft.stage = payload.stage || draft.stage;
						draft.pauseReason = payload.pauseReason ?? draft.pauseReason;
						if (payload.url) liveUrl = payload.url;
						openSelect = null;
						maybeAutoFocusQuickInput(draft.pauseReason);
					} else if (payload.type === 'select_menu') {
						openSelect = {
							rect: payload.rect,
							selectedIndex: payload.selectedIndex ?? -1,
							options: Array.isArray(payload.options) ? payload.options : []
						};
						selectFilter = '';
					}
				} catch {
					// ignore malformed message
				}
			}
		};

		socket.onclose = (ev) => {
			if (ws === socket) ws = null;
			wsConnected = false;
			diagnostics.setConnected(false);
			quickInputState = quickTracker.handleDisconnect();

			const policyOrNormal = ev.code === 1000 || ev.code === 1008;
			if (
				!intentionalDisconnect &&
				!policyOrNormal &&
				browserMode === 'EmbeddedBrowser' &&
				draft?.hasActiveBrowserSession &&
				reconnectAttempt < 5
			) {
				const delay = Math.min(15000, 1000 * 2 ** reconnectAttempt);
				reconnectAttempt++;
				reconnectTimer = setTimeout(() => {
					reconnectTimer = null;
					if (!intentionalDisconnect && !ws && browserMode === 'EmbeddedBrowser') {
						connectWebSocket();
					}
				}, delay);
			}
		};

		ws = socket;
	}

	function sendWs(payload: Record<string, unknown>) {
		if (ws && ws.readyState === WebSocket.OPEN) {
			ws.send(JSON.stringify(payload));
		}
	}

	function mapCoords(clientX: number, clientY: number) {
		const target = (hasFrame ? frameCanvasEl : null) ?? viewportEl;
		if (!target) return { x: 0, y: 0 };
		const rect = target.getBoundingClientRect();
		if (rect.width <= 0 || rect.height <= 0) return { x: 0, y: 0 };
		const targetWidth = remoteWidth;
		const targetHeight = remoteHeight;
		const x = Math.max(0, Math.min(targetWidth, ((clientX - rect.left) / rect.width) * targetWidth));
		const y = Math.max(0, Math.min(targetHeight, ((clientY - rect.top) / rect.height) * targetHeight));
		return { x: Math.round(x), y: Math.round(y) };
	}

	function handleMouseMove(e: MouseEvent) {
		if (!hoverTracking) return;
		const now = performance.now();
		if (now - lastMouseMoveAt < 65) return;
		const { x, y } = mapCoords(e.clientX, e.clientY);
		if (Math.abs(x - lastMouseX) <= 2 && Math.abs(y - lastMouseY) <= 2) return;
		lastMouseMoveAt = now;
		lastMouseX = x;
		lastMouseY = y;
		sendWs({ type: 'mousemove', x, y });
	}

	function handleMouseDown(e: MouseEvent) {
		wheelBatcher.flushNow();
		openSelect = null;
		viewportEl?.focus();
		const { x, y } = mapCoords(e.clientX, e.clientY);
		diagnostics.markUserInputSent();
		sendWs({ type: 'mousedown', x, y, button: e.button });
	}

	function handleMouseUp(e: MouseEvent) {
		const { x, y } = mapCoords(e.clientX, e.clientY);
		diagnostics.markUserInputSent();
		sendWs({ type: 'mouseup', x, y, button: e.button });
	}

	function handleWheel(e: WheelEvent) {
		e.preventDefault();
		const { x, y } = mapCoords(e.clientX, e.clientY);
		wheelBatcher.enqueue(x, y, e.deltaX, e.deltaY, e.deltaMode, remoteHeight);
	}

	function handleKeyDown(e: KeyboardEvent) {
		if (e.key === 'Escape' && openSelect) {
			e.preventDefault();
			openSelect = null;
			return;
		}
		if (['Shift', 'Control', 'Alt', 'Meta', 'CapsLock'].includes(e.key)) {
			return;
		}
		e.preventDefault();
		wheelBatcher.flushNow();
		diagnostics.markUserInputSent();
		if (e.key.length === 1 && !e.ctrlKey && !e.metaKey && !e.altKey) {
			sendWs({ type: 'type', text: e.key });
			return;
		}
		sendWs({ type: 'press', key: e.key });
	}

	function pickRemoteSelectOption(opt: RemoteSelectOption) {
		if (opt.disabled) return;
		sendWs({ type: 'select_option', index: opt.index, value: opt.value });
		openSelect = null;
		selectFilter = '';
		viewportEl?.focus();
	}

	async function handlePassportUpload(e: Event) {
		const input = e.currentTarget as HTMLInputElement;
		const file = input.files?.[0];
		if (!file) return;

		uploadingPassport = true;
		errorMsg = '';
		successBanner = '';
		try {
			const uploaded = await api.uploadPassport(draftId, file);
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed, { forceApplicants: [uploaded.id] });
			selectedApplicantId = uploaded.id;
			successBanner = `Passport read and added from ${file.name}. Review the fields below.`;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Passport OCR failed.';
		} finally {
			uploadingPassport = false;
			input.value = '';
		}
	}

	async function handleUploadExtraPage(app: ApplicatorApplicant, file: File) {
		uploadingExtraPageFor = app.id;
		errorMsg = '';
		successBanner = '';
		try {
			await api.uploadAdditionalPassportPage(draftId, app.id, file);
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed, { forceApplicants: [app.id] });
			successBanner = `Merged additional passport page from ${file.name}. Review updated fields.`;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not read additional passport page.';
		} finally {
			uploadingExtraPageFor = null;
		}
	}

	async function handleSaveApplicant(app: ApplicatorApplicant, verify: boolean) {
		const edit = edits[app.id];
		if (!edit) return;
		savingApplicantId = app.id;
		errorMsg = '';
		successBanner = '';
		try {
			const updated = await api.updateApplicant(draftId, app.id, {
				prefix: edit.prefix,
				firstName: edit.firstName,
				secondName: edit.secondName || undefined,
				otherName: edit.otherName || undefined,
				lastName: edit.lastName,
				passportNumber: edit.passportNumber,
				dateOfBirth: edit.dateOfBirth,
				issueDate: edit.issueDate || undefined,
				expiryDate: edit.expiryDate,
				placeOfBirth: edit.placeOfBirth || undefined,
				placeOfIssue: edit.placeOfIssue || undefined,
				passportType: edit.passportType || undefined,
				hasArabicPassport:
					edit.hasArabicPassport === 'true'
						? true
						: edit.hasArabicPassport === 'false'
							? false
							: null,
				nationality: edit.nationality,
				nationalityCode: (edit.nationalityCode || app.nationalityCode || undefined),
				issuingCountryCode: (edit.issuingCountryCode || app.issuingCountryCode || undefined),
				gender: edit.gender,
				maritalStatus: edit.maritalStatus || undefined,
				religion: edit.religion || undefined,
				occupation: edit.occupation || undefined,
				qualification: edit.qualification || undefined,
				sourceOfDegree: edit.sourceOfDegree || undefined,
				phoneCountryCode: edit.phoneCountryCode || undefined,
				phoneNumber: edit.phoneNumber || undefined,
				email: edit.email || undefined,
				portOfEntry: edit.portOfEntry || undefined,
				purposeOfVisit: edit.purposeOfVisit || undefined,
				transportMode: edit.transportMode || undefined,
				city: edit.city || undefined,
				district: edit.district || undefined,
				addressLine1: edit.addressLine1 || undefined,
				addressLine2: edit.addressLine2 || undefined,
				postalCode: edit.postalCode || undefined,
				isHumanVerified: verify,
				confirmIdentityReverification: verify
			});
			const nextRef = externalReferenceNoField.trim() || null;
			if (draft?.targetType === 'BahrainVisaPayPrint' && nextRef !== (draft.externalReferenceNo ?? null)) {
				await api.updateDraft(draftId, {
					customerEmail,
					customerPhone,
					visaCategory,
					vfsCenter,
					travelDate: travelDate || null,
					hotelOrHostAddress,
					externalReferenceNo: nextRef,
					notes,
					applicationCountryCode,
					visaType,
					entryCount,
					visaValidity,
					applicationFor,
					saudiMission,
					portOfEntry,
					purposeOfVisit,
					transportMode,
					invitationNumber,
					sponsorIdentificationNumber
				});
				dirtyDraftDetails = false;
			}
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed, { forceApplicants: [app.id] });
			successBanner = updated.isHumanVerified
				? `Confirmed & verified details for ${edit.firstName || updated.passportNumber || 'applicant'} ${edit.lastName || ''}.`.trim()
				: `Saved progress for ${edit.firstName || updated.passportNumber || 'applicant'}.`;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to update applicant.';
		} finally {
			savingApplicantId = null;
		}
	}

	async function handleDeleteApplicant(applicantId: number) {
		errorMsg = '';
		try {
			await api.deleteApplicant(draftId, applicantId);
			clearApplicantDirty(applicantId);
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to remove applicant.';
		}
	}

	async function handleSaveDraftDetails(e: SubmitEvent) {
		e.preventDefault();
		savingDraft = true;
		errorMsg = '';
		successBanner = '';
		try {
			const updated = await api.updateDraft(draftId, {
				customerEmail,
				customerPhone,
				visaCategory,
				vfsCenter,
				travelDate: travelDate || null,
				hotelOrHostAddress,
				externalReferenceNo: externalReferenceNoField.trim() || null,
				notes,
				applicationCountryCode,
				visaType,
				entryCount,
				visaValidity,
				applicationFor,
				saudiMission,
				portOfEntry,
				purposeOfVisit,
				transportMode,
				invitationNumber,
				sponsorIdentificationNumber
			});
			syncFormState(updated, { forceDraft: true });
			successBanner = 'Application settings and sponsor details saved.';
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to save draft.';
		} finally {
			savingDraft = false;
		}
	}

	async function handleStartSession() {
		sessionBusy = true;
		errorMsg = '';
		successBanner = '';
		clearRemoteCanvas();
		diagnostics.markSessionStartRequested();
		try {
			const requestedAt = performance.now();
			const res = await api.startSession(draftId);
			liveUrl = res.currentUrl || liveUrl;
			if (draft) {
				draft.hasActiveBrowserSession = true;
				draft.stage = res.stage || draft.stage;
				draft.pauseReason = res.pauseReason ?? draft.pauseReason;
			}
			// Connect WebSocket immediately without waiting for secondary HTTP draft refresh.
			connectWebSocket();
			maybeAutoFocusQuickInput(res.pauseReason);

			void api.getDraft(draftId).then((refreshed) => {
				if (lastWsStatusAt > requestedAt) {
					// Preserve newer WebSocket status/URL if it arrived before HTTP refresh completed.
					const latestStage = draft?.stage;
					const latestPause = draft?.pauseReason;
					const latestUrl = liveUrl;
					syncFormState(refreshed);
					if (draft && latestStage) draft.stage = latestStage;
					if (draft && latestPause !== undefined) draft.pauseReason = latestPause;
					if (latestUrl) liveUrl = latestUrl;
				} else {
					syncFormState(refreshed);
				}
			}).catch(() => {
				// Non-fatal; WebSocket carries live state.
			});
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not launch live browser.';
		} finally {
			sessionBusy = false;
		}
	}

	async function handleStopSession() {
		sessionBusy = true;
		errorMsg = '';
		try {
			disconnectWebSocket(true);
			await api.closeSession(draftId);
			clearRemoteCanvas();
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not close session.';
		} finally {
			sessionBusy = false;
		}
	}

	async function runStep(
		action: 'AutoFill' | 'PauseForHuman' | 'MarkFinalReview' | 'MarkPayment' | 'Complete' | 'Cancel',
		extra?: { pauseReason?: string; externalReferenceNo?: string }
	) {
		sessionBusy = true;
		errorMsg = '';
		successBanner = '';
		try {
			const res = await api.executeStep(draftId, action, extra);
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
			if (res.currentUrl) liveUrl = res.currentUrl;
			successBanner = res.message;
			showCompleteBox = false;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Step action failed.';
		} finally {
			sessionBusy = false;
		}
	}

	function handleNavigateUrl(e: SubmitEvent) {
		e.preventDefault();
		if (liveUrl.trim()) {
			sendWs({ type: 'navigate', url: liveUrl.trim() });
		}
	}

	function handleSendQuickText(e: SubmitEvent) {
		e.preventDefault();
		if (!quickTypeText || !wsConnected) return;
		const cmd = quickTracker.beginSend();
		if (!cmd) return;
		quickInputState = 'sending';
		diagnostics.markUserInputSent();
		sendWs({ type: 'type', id: cmd.id, text: quickTypeText });
	}

	async function handleCapturePdf() {
		capturingPdf = true;
		errorMsg = '';
		try {
			const file = await api.captureSessionPdf(draftId);
			const url = URL.createObjectURL(file.blob);
			const a = document.createElement('a');
			a.href = url;
			a.download = file.fileName;
			document.body.appendChild(a);
			a.click();
			document.body.removeChild(a);
			setTimeout(() => URL.revokeObjectURL(url), 10000);
			successBanner = `Saved '${file.fileName}' for printing.`;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to save PDF from browser session.';
		} finally {
			capturingPdf = false;
		}
	}

	async function handleFillCard() {
		if (paymentCards.length === 0) return;
		fillingCard = true;
		errorMsg = '';
		successBanner = '';
		try {
			const targetCardId = selectedCardId ?? (paymentCards.find((c) => c.isDefault) ?? paymentCards[0]).id;
			const res = await api.fillSessionCard(draftId, targetCardId);
			await refreshDraftOnly();
			successBanner = res.message;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to autofill payment card details.';
		} finally {
			fillingCard = false;
		}
	}

	function closePassportPreview() {
		if (passportPreview) {
			URL.revokeObjectURL(passportPreview.url);
			passportPreview = null;
		}
	}

	async function handleViewPassport(app: ApplicatorApplicant) {
		if (!app.passportFileName) return;
		viewingPassport = true;
		errorMsg = '';
		try {
			const { blob, fileName, contentType } = await api.downloadPassport(draftId, app.id);
			closePassportPreview();
			const url = URL.createObjectURL(blob);
			const isPdf =
				contentType.toLowerCase().includes('pdf') ||
				fileName.toLowerCase().endsWith('.pdf');
			passportPreview = { url, fileName, contentType, isPdf };
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to load passport preview.';
		} finally {
			viewingPassport = false;
		}
	}

	function clearInlinePassportPreview() {
		if (inlinePassportPreview) {
			URL.revokeObjectURL(inlinePassportPreview.url);
			inlinePassportPreview = null;
		}
		inlinePassportError = '';
	}

	async function loadInlinePassport(dId: number, appId: number, expectedKey: string) {
		inlinePassportLoading = true;
		inlinePassportError = '';
		try {
			const { blob, fileName, contentType } = await api.downloadPassport(dId, appId);
			const url = URL.createObjectURL(blob);
			if (inlinePassportKey !== expectedKey) {
				URL.revokeObjectURL(url);
				return;
			}
			clearInlinePassportPreview();
			const isPdf =
				contentType.toLowerCase().includes('pdf') ||
				fileName.toLowerCase().endsWith('.pdf');
			inlinePassportPreview = { url, fileName, contentType, isPdf };
		} catch (err) {
			if (inlinePassportKey === expectedKey) {
				inlinePassportError = err instanceof Error ? err.message : 'Unable to load passport preview.';
			}
		} finally {
			if (inlinePassportKey === expectedKey) {
				inlinePassportLoading = false;
			}
		}
	}

	$effect(() => {
		if (draft?.targetType !== 'BahrainVisaPayPrint' || !activeApplicant?.passportFileName) {
			if (inlinePassportKey !== '') {
				inlinePassportKey = '';
				clearInlinePassportPreview();
			}
			return;
		}
		const nextKey = `${draft.id}:${activeApplicant.id}:${activeApplicant.passportFileName}`;
		if (nextKey !== inlinePassportKey) {
			inlinePassportKey = nextKey;
			void loadInlinePassport(draft.id, activeApplicant.id, nextKey);
		}
	});

	onMount(() => {
		loadDraft();
	});

	onDestroy(() => {
		clearInlinePassportPreview();
		closePassportPreview();
		disconnectWebSocket(true);
		canvasRenderer.destroy();
	});
</script>

<div class="max-w-[1600px] mx-auto px-5 py-6 space-y-5">
	<div class="flex flex-wrap items-center justify-between gap-3">
		<div class="flex items-center gap-3">
			<a
				href="/"
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50"
			>
				<ArrowLeft class="w-4 h-4" />
				Back
			</a>

			{#if draft}
				<div>
					<div class="flex items-center gap-2.5">
						<h1 class="text-xl font-semibold text-slate-900">{draft.referenceCode}</h1>
						<span class="px-2.5 py-0.5 rounded-full text-xs font-medium border {stageBadgeClass(draft.stage)}">
							{stageLabel(draft.stage)}
						</span>
						<span class="text-xs font-medium text-slate-600">
							{targetLabel(draft.targetType)}
						</span>
					</div>
					{#if draft.externalReferenceNo}
						<div class="text-xs text-slate-600 mt-0.5">Submitted Portal Reference: {draft.externalReferenceNo}</div>
					{/if}
				</div>
			{/if}
		</div>

		{#if draft}
			<BrowserModeSelector
				mode={browserMode}
				disabled={sessionBusy}
				hasActiveRemoteSession={draft.hasActiveBrowserSession || wsConnected}
				onchange={handleBrowserModeSelect}
			/>
		{/if}
	</div>

	{#if pendingModeSwitch === 'LocalBrowser'}
		<div
			role="alertdialog"
			aria-labelledby="mode-switch-title"
			class="rounded-md border border-amber-300 bg-amber-50 px-4 py-3 text-xs text-amber-900 flex flex-wrap items-center justify-between gap-3"
		>
			<div>
				<div id="mode-switch-title" class="font-semibold text-sm text-amber-950">
					Close active remote browser session?
				</div>
				<p class="mt-0.5">
					An embedded remote browser session is currently running. Switching to Local Browser will close the remote session and discard any unsubmitted cookies or portal progress inside it.
				</p>
			</div>
			<div class="flex items-center gap-2 shrink-0">
				<button
					type="button"
					disabled={sessionBusy}
					onclick={() => (pendingModeSwitch = null)}
					class="rounded-md border border-slate-300 bg-white px-3 py-1.5 font-medium text-slate-800 hover:bg-slate-50 cursor-pointer"
				>
					Keep Remote Session
				</button>
				<button
					type="button"
					disabled={sessionBusy}
					onclick={confirmCloseAndSwitchToLocal}
					class="rounded-md bg-slate-900 px-3 py-1.5 font-semibold text-white hover:bg-slate-800 disabled:opacity-60 cursor-pointer"
				>
					{sessionBusy ? 'Closing...' : 'Close & Switch to Local'}
				</button>
			</div>
		</div>
	{/if}

	{#if errorMsg}
		<div class="rounded-md border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-700">
			{errorMsg}
		</div>
	{/if}

	{#if successBanner}
		<div class="rounded-md border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-800">
			{successBanner}
		</div>
	{/if}

	{#if draft && (dirtyDraftDetails || dirtyApplicantIds.size > 0)}
		<div class="rounded-md border border-amber-200 bg-amber-50 px-4 py-2.5 text-xs text-amber-900 flex items-center justify-between gap-2">
			<span>You have unsaved changes in the left panel. Save progress or confirm verification before booking.</span>
		</div>
	{/if}

	{#if loading || !draft}
		<div class="bg-white border border-slate-200 rounded-lg p-10 text-center text-sm text-slate-600">
			Loading application studio...
		</div>
	{:else}
		<!-- 1. Application Settings: Horizontal Wide Card Above (moved inside Print & Pay bar when BahrainVisaPayPrint) -->
		{#if draft.targetType !== 'BahrainVisaPayPrint'}
		<section class="bg-white border border-slate-200 rounded-lg p-4 space-y-3" data-section="application-settings">
			{#if activeReadiness && draft.targetType === 'SaudiVfs'}
				<div class="rounded-md border border-slate-200 bg-slate-50/80 px-3 py-2 flex flex-wrap items-center justify-between gap-2">
					<div class="flex flex-wrap items-center gap-2">
						<span class="text-xs font-semibold text-slate-900">Pre-Booking Readiness (20-min Hold Prep)</span>
						{#if activeReadiness.isReadyForBooking}
							<span class="inline-flex items-center gap-1 rounded-full bg-emerald-50 border border-emerald-200 px-2 py-0.5 text-[11px] font-medium text-emerald-800">
								<CheckCircle2 class="w-3 h-3" />
								Ready for Booking
							</span>
						{:else}
							<span class="inline-flex items-center gap-1 rounded-full bg-amber-50 border border-amber-200 px-2 py-0.5 text-[11px] font-medium text-amber-800">
								<AlertTriangle class="w-3 h-3" />
								{activeReadiness.missingCount} Missing Field{activeReadiness.missingCount === 1 ? '' : 's'}
							</span>
						{/if}
					</div>
					{#if !activeReadiness.isReadyForBooking}
						<p class="text-[11px] text-slate-600">
							Missing: {activeReadiness.missingFields.slice(0, 8).join(', ')}{activeReadiness.missingFields.length > 8 ? ` (+${activeReadiness.missingFields.length - 8} more)` : ''}.
						</p>
					{/if}
				</div>
			{/if}

			<details open class="space-y-3">
				<summary class="text-sm font-semibold text-slate-900 cursor-pointer select-none flex flex-wrap items-center justify-between gap-2">
					<span>1. Application Settings</span>
					<div class="flex flex-wrap items-center gap-2">
						{#if draft.appliedPresetName}
							<span class="rounded-full bg-slate-100 border border-slate-200 px-2 py-0.5 text-[11px] font-normal text-slate-700">
								Preset: {draft.appliedPresetName}
							</span>
						{/if}
					</div>
				</summary>

				{#if presets.filter((p) => p.isActive && p.targetType === draft?.targetType).length > 0}
					<div class="flex flex-wrap items-center gap-2 pt-1">
						<select
							bind:value={selectedPresetId}
							aria-label="Select application preset"
							class="w-full sm:w-auto sm:min-w-[260px] rounded-md border border-slate-300 px-2.5 py-1.5 text-xs bg-white"
						>
							<option value="">Choose preset to apply...</option>
							{#each presets.filter((p) => p.isActive && p.targetType === draft?.targetType) as p (p.id)}
								<option value={String(p.id)}>{p.name}{p.isDefault ? ' (Default)' : ''}</option>
							{/each}
						</select>
						<button
							type="button"
							disabled={!selectedPresetId || applyingPreset}
							onclick={handleApplyPreset}
							class="rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 disabled:opacity-50 cursor-pointer"
						>
							{applyingPreset ? 'Applying...' : 'Apply Preset'}
						</button>
					</div>
				{/if}

				<form
					onsubmit={handleSaveDraftDetails}
					oninput={() => (dirtyDraftDetails = true)}
					onchange={() => (dirtyDraftDetails = true)}
					class="text-sm pt-1"
				>
					{#if draft.targetType === 'BahrainVisaPayPrint'}
						<div class="flex flex-wrap items-end gap-3">
							<div class="flex-1 min-w-[240px] max-w-md">
								<label for="d-extref" class="block text-xs text-slate-600 mb-1">Govt Application Reference Number</label>
								<input id="d-extref" bind:value={externalReferenceNoField} placeholder="e.g. 9583466" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 font-mono" />
							</div>
							<button
								type="submit"
								disabled={savingDraft}
								class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3.5 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 cursor-pointer shrink-0"
							>
								<Save class="w-3.5 h-3.5" />
								{savingDraft ? 'Saving...' : 'Save Application Settings'}
							</button>
						</div>
					{:else}
						<div class="space-y-3">
							{#if draft.targetType === 'SaudiVfs'}
								<div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
									<div>
										<label for="d-country" class="block text-xs text-slate-600 mb-1">Country *</label>
										<input id="d-country" bind:value={applicationCountryCode} placeholder="Bahrain" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-vtype" class="block text-xs text-slate-600 mb-1">Visa Type *</label>
										<input id="d-vtype" bind:value={visaType} placeholder="Tourism" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-entry" class="block text-xs text-slate-600 mb-1">Entry Count *</label>
										<input id="d-entry" bind:value={entryCount} placeholder="Single" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-valid" class="block text-xs text-slate-600 mb-1">Visa Expiry / Validity *</label>
										<input id="d-valid" bind:value={visaValidity} placeholder="90 Days" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-for" class="block text-xs text-slate-600 mb-1">Visa Application For *</label>
										<input id="d-for" bind:value={applicationFor} placeholder="Individual" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-center" class="block text-xs text-slate-600 mb-1">Center *</label>
										<input id="d-center" bind:value={vfsCenter} placeholder="Manama - Dana Mall" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div class="sm:col-span-2">
										<label for="d-mission" class="block text-xs text-slate-600 mb-1">Saudi Mission In *</label>
										<input id="d-mission" bind:value={saudiMission} placeholder="Saudi Mission in Manama" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-port" class="block text-xs text-slate-600 mb-1">Default Port of Entry *</label>
										<input id="d-port" bind:value={portOfEntry} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-trans" class="block text-xs text-slate-600 mb-1">Default Transport Mode *</label>
										<input id="d-trans" bind:value={transportMode} placeholder="Air / Land" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div class="sm:col-span-2">
										<label for="d-purp" class="block text-xs text-slate-600 mb-1">Default Purpose of Visit *</label>
										<input id="d-purp" bind:value={purposeOfVisit} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-email" class="block text-xs text-slate-600 mb-1">Fallback Contact Email</label>
										<input id="d-email" type="email" bind:value={customerEmail} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-phone" class="block text-xs text-slate-600 mb-1">Fallback Contact Phone</label>
										<input id="d-phone" bind:value={customerPhone} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
								</div>
							{:else}
								<div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
									<div>
										<label for="d-cat" class="block text-xs text-slate-600 mb-1">Visa Category</label>
										<input id="d-cat" bind:value={visaCategory} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-tdate" class="block text-xs text-slate-600 mb-1">Travel Date</label>
										<input id="d-tdate" type="date" bind:value={travelDate} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									{#if draft.targetType === 'BahrainVisaCheck'}
										<div>
											<label for="d-extref" class="block text-xs text-slate-600 mb-1">Govt Application Reference Number</label>
											<input id="d-extref" bind:value={externalReferenceNoField} placeholder="e.g. 9583466" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 font-mono" />
										</div>
									{/if}
									<div>
										<label for="d-host" class="block text-xs text-slate-600 mb-1">Bahrain Hotel / Host Address</label>
										<input id="d-host" bind:value={hotelOrHostAddress} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-email" class="block text-xs text-slate-600 mb-1">Fallback Contact Email</label>
										<input id="d-email" type="email" bind:value={customerEmail} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
									<div>
										<label for="d-phone" class="block text-xs text-slate-600 mb-1">Fallback Contact Phone</label>
										<input id="d-phone" bind:value={customerPhone} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
									</div>
								</div>
							{/if}

							<div class="flex justify-end">
								<button
									type="submit"
									disabled={savingDraft}
									class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3.5 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 cursor-pointer"
								>
									<Save class="w-3.5 h-3.5" />
									{savingDraft ? 'Saving...' : 'Save Application Settings'}
								</button>
							</div>
						</div>
					{/if}
				</form>
			</details>
		</section>
		{/if}

		<!-- Main Workspace Grid: Centered Live Browser (or Local Workspace) + Compact Applicants/Sponsor -->
		<div class="grid grid-cols-1 xl:grid-cols-12 gap-5 items-start">
			<!-- Applicants & Sponsor Details Panel -->
			{#if draft.targetType === 'BahrainVisaPayPrint'}
				<section
					data-section="applicants-panel"
					class="{browserMode === 'EmbeddedBrowser' && wideBrowser
						? 'xl:col-span-12 order-1 w-full'
						: 'xl:col-span-5 order-1'} bg-white border border-slate-200 rounded-lg px-4 py-3"
				>
					<div class="grid grid-cols-1 lg:grid-cols-12 gap-4 items-stretch">
						<!-- Left: Compact 2x2 prefilled info (Govt Ref No., Passport No., DOB, Save/Verify) -->
						<div class="lg:col-span-7 min-w-0 space-y-2 flex flex-col justify-center">
							<div class="flex flex-wrap items-center gap-2">
								<h2 class="text-xs font-semibold text-slate-900 uppercase tracking-wide">Applicant & Reference Info</h2>
								{#if draft.applicants.length > 1}
									<div class="flex flex-wrap items-center gap-1" role="tablist" aria-label="Edit applicant">
										{#each draft.applicants as app, idx (app.id)}
											<button
												type="button"
												role="tab"
												aria-selected={app.id === activeApplicant?.id}
												onclick={() => (selectedApplicantId = app.id)}
												class="rounded border px-2 py-0.5 text-[11px] font-semibold cursor-pointer {app.id === activeApplicant?.id
													? 'border-sky-700 bg-sky-700 text-white'
													: 'border-slate-300 bg-white text-slate-800 hover:bg-slate-50'}"
											>
												#{idx + 1}
											</button>
										{/each}
									</div>
								{/if}
							</div>

							{#if draft.applicants.length === 0}
								<form
									onsubmit={handleSaveDraftDetails}
									oninput={() => (dirtyDraftDetails = true)}
									class="grid grid-cols-1 sm:grid-cols-2 gap-2.5 items-end"
								>
									<div>
										<label for="d-extref" class="block text-[11px] font-medium text-slate-600 mb-0.5">Govt Application Ref No.</label>
										<input id="d-extref" bind:value={externalReferenceNoField} placeholder="e.g. 9583466" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-xs font-mono" />
									</div>
									<div>
										<button
											type="submit"
											disabled={savingDraft}
											class="inline-flex items-center gap-1 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 cursor-pointer"
										>
											<Save class="w-3.5 h-3.5" />
											{savingDraft ? 'Saving...' : 'Save'}
										</button>
									</div>
								</form>
							{:else if activeApplicant && edits[activeApplicant.id]}
								<ApplicantEditorPanel
									applicant={activeApplicant}
									edit={edits[activeApplicant.id]}
									isSaudiVfs={false}
									targetType={draft.targetType}
									isDirty={dirtyApplicantIds.has(activeApplicant.id)}
									saving={savingApplicantId === activeApplicant.id || savingDraft}
									uploadingExtraPage={uploadingExtraPageFor === activeApplicant.id}
									externalRef={externalReferenceNoField}
									onExternalRefChange={(val) => {
										externalReferenceNoField = val;
										dirtyDraftDetails = true;
									}}
									draftDefaults={{
										portOfEntry,
										purposeOfVisit,
										transportMode,
										customerEmail,
										customerPhone
									}}
									onMarkDirty={() => markApplicantDirty(activeApplicant.id)}
									onSaveProgress={() => handleSaveApplicant(activeApplicant, false)}
									onConfirmVerify={() => handleSaveApplicant(activeApplicant, true)}
									onDelete={() => handleDeleteApplicant(activeApplicant.id)}
									onUploadExtraPage={(file) => handleUploadExtraPage(activeApplicant, file)}
								/>
							{/if}
						</div>

						<!-- Right: Pre-opened Inline Passport Document Panel -->
						<div
							data-section="inline-passport-preview"
							class="lg:col-span-5 lg:border-l lg:border-slate-200 lg:pl-4 flex flex-col gap-2 justify-between"
						>
							<div class="flex flex-wrap items-center justify-between gap-2">
								<div class="min-w-0">
									<span class="text-xs font-semibold text-slate-900 uppercase tracking-wide">Passport Scan</span>
									{#if activeApplicant?.passportFileName}
										<span class="ml-1.5 text-[11px] text-slate-500 truncate">{activeApplicant.passportFileName}</span>
									{/if}
								</div>

								<div class="flex items-center gap-1.5 shrink-0">
									{#if activeApplicant?.passportFileName}
										<button
											type="button"
											disabled={viewingPassport}
											onclick={() => handleViewPassport(activeApplicant)}
											title="Expand passport preview"
											class="inline-flex items-center gap-1 rounded-md border border-slate-300 bg-white px-2 py-1 text-[11px] font-semibold text-slate-700 hover:bg-slate-50 cursor-pointer"
										>
											<Maximize2 class="w-3 h-3" />
											Expand
										</button>
									{/if}

									<label
										class="inline-flex items-center gap-1 rounded-md px-2.5 py-1 text-[11px] font-semibold cursor-pointer {!activeApplicant?.passportFileName
											? 'bg-slate-900 text-white hover:bg-slate-800'
											: 'border border-slate-300 bg-white text-slate-800 hover:bg-slate-50'}"
									>
										<Upload class="w-3 h-3" />
										{uploadingPassport ? 'Reading...' : activeApplicant?.passportFileName ? 'Replace' : 'Upload Passport'}
										<input
											type="file"
											accept="image/*,application/pdf"
											class="hidden"
											disabled={uploadingPassport}
											onchange={handlePassportUpload}
										/>
									</label>
								</div>
							</div>

							{#if !activeApplicant?.passportFileName}
								<div class="rounded-md border border-dashed border-slate-300 bg-slate-50 px-3 py-4 text-center text-xs text-slate-600 flex items-center justify-center min-h-[108px]">
									No passport scan attached yet. Upload one to auto-open and double-check details side-by-side.
								</div>
							{:else if inlinePassportLoading}
								<div class="rounded-md border border-slate-200 bg-slate-50 px-3 py-6 text-center text-xs text-slate-600 flex items-center justify-center min-h-[136px]">
									Loading passport preview...
								</div>
							{:else if inlinePassportError}
								<div class="rounded-md border border-rose-200 bg-rose-50 px-3 py-3 text-xs text-rose-700 flex items-center justify-between gap-2 min-h-[108px]">
									<span>{inlinePassportError}</span>
									<button
										type="button"
										onclick={() => activeApplicant && loadInlinePassport(draftId, activeApplicant.id, inlinePassportKey)}
										class="rounded border border-rose-300 bg-white px-2 py-1 text-[11px] font-semibold text-rose-800 hover:bg-rose-50 cursor-pointer shrink-0"
									>
										Retry
									</button>
								</div>
							{:else if inlinePassportPreview}
								<div class="rounded-md border border-slate-200 bg-slate-50 overflow-hidden">
									{#if inlinePassportPreview.isPdf}
										<iframe
											src={inlinePassportPreview.url}
											title="Pre-opened Passport PDF"
											class="w-full h-40 bg-white block"
										></iframe>
									{:else}
										<img
											src={inlinePassportPreview.url}
											alt="Pre-opened Passport Preview"
											class="w-full h-40 object-contain bg-white block"
										/>
									{/if}
								</div>
							{/if}
						</div>
					</div>
				</section>
			{:else}
			<div
				data-section="applicants-panel"
				class="{browserMode === 'EmbeddedBrowser' && wideBrowser
					? 'xl:col-span-12 order-1 w-full grid grid-cols-1 lg:grid-cols-12 gap-5'
					: 'xl:col-span-5 order-1 divide-y divide-slate-200 bg-white border border-slate-200 rounded-lg'}"
			>
				<!-- Passport Upload & Applicants -->
				<section
					class="{browserMode === 'EmbeddedBrowser' && wideBrowser
						? 'lg:col-span-8 bg-white border border-slate-200 rounded-lg p-4 space-y-4'
						: 'p-4 space-y-4'}"
				>
					<div class="flex flex-wrap items-center justify-between gap-2">
						<h2 class="text-sm font-semibold text-slate-900">Applicants & Passport OCR</h2>

						<div class="flex flex-wrap items-center gap-2">
							{#if activeApplicant}
								<button
									type="button"
									disabled={!activeApplicant.passportFileName || viewingPassport}
									onclick={() => handleViewPassport(activeApplicant)}
									title={activeApplicant.passportFileName ? 'Preview uploaded passport' : 'No passport file uploaded yet'}
									class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer"
								>
									<Eye class="w-3.5 h-3.5" />
									{viewingPassport ? 'Loading Passport...' : 'View Passport'}
								</button>
							{/if}

							<label
								class="inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-xs font-semibold cursor-pointer {draft.applicants.length === 0
									? 'bg-slate-900 text-white hover:bg-slate-800'
									: 'border border-slate-300 bg-white text-slate-800 hover:bg-slate-50'}"
							>
								<Upload class="w-3.5 h-3.5" />
								{uploadingPassport ? 'Reading Passport...' : 'Upload Passport'}
								<input
									type="file"
									accept="image/*,application/pdf"
									class="hidden"
									disabled={uploadingPassport}
									onchange={handlePassportUpload}
								/>
							</label>
						</div>
					</div>

					{#if draft.applicants.length === 0}
						<div class="rounded-md border border-dashed border-slate-300 bg-slate-50 p-5 text-center text-sm text-slate-600">
							Upload a passport photo or PDF to extract biographical details and check MRZ digits.
						</div>
					{:else}
						{#if draft.applicants.length > 1}
							<div class="flex flex-wrap items-center gap-1.5" role="tablist" aria-label="Edit applicant">
								{#each draft.applicants as app, idx (app.id)}
									<button
										type="button"
										role="tab"
										aria-selected={app.id === activeApplicant?.id}
										onclick={() => (selectedApplicantId = app.id)}
										class="rounded-md border px-2.5 py-1 text-xs font-semibold cursor-pointer {app.id === activeApplicant?.id
											? 'border-sky-700 bg-sky-700 text-white'
											: 'border-slate-300 bg-white text-slate-800 hover:bg-slate-50'}"
									>
										Applicant {idx + 1}
									</button>
								{/each}
							</div>
						{/if}

						{#if activeApplicant && edits[activeApplicant.id]}
							<ApplicantEditorPanel
								applicant={activeApplicant}
								edit={edits[activeApplicant.id]}
								isSaudiVfs={draft.targetType === 'SaudiVfs'}
								targetType={draft.targetType}
								isDirty={dirtyApplicantIds.has(activeApplicant.id)}
								saving={savingApplicantId === activeApplicant.id}
								uploadingExtraPage={uploadingExtraPageFor === activeApplicant.id}
								draftDefaults={{
									portOfEntry,
									purposeOfVisit,
									transportMode,
									customerEmail,
									customerPhone
								}}
								onMarkDirty={() => markApplicantDirty(activeApplicant.id)}
								onSaveProgress={() => handleSaveApplicant(activeApplicant, false)}
								onConfirmVerify={() => handleSaveApplicant(activeApplicant, true)}
								onDelete={() => handleDeleteApplicant(activeApplicant.id)}
								onUploadExtraPage={(file) => handleUploadExtraPage(activeApplicant, file)}
							/>
						{/if}
					{/if}
				</section>

				<!-- 2. Sponsor Information -->
				<section
					class="{browserMode === 'EmbeddedBrowser' && wideBrowser
						? 'lg:col-span-4 bg-white border border-slate-200 rounded-lg p-4'
						: 'p-4'}"
				>
					<details open={draft.targetType === 'SaudiVfs'} class="space-y-3">
						<summary class="text-sm font-semibold text-slate-900 cursor-pointer select-none">
							2. Sponsor Information
						</summary>
						<form
							onsubmit={handleSaveDraftDetails}
							oninput={() => (dirtyDraftDetails = true)}
							onchange={() => (dirtyDraftDetails = true)}
							class="space-y-2.5 text-sm pt-2"
						>
							<div>
								<label for="d-inv" class="block text-xs text-slate-600 mb-1">Invitation / Pre-approval / Issued Visa Number</label>
								<input id="d-inv" bind:value={invitationNumber} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
							</div>
							<div>
								<label for="d-sponsor" class="block text-xs text-slate-600 mb-1">Sponsor ID \ Commercial Registration Number</label>
								<input id="d-sponsor" bind:value={sponsorIdentificationNumber} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5" />
							</div>
							<div class="flex justify-end pt-1">
								<button
									type="submit"
									disabled={savingDraft}
									class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3.5 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 cursor-pointer"
								>
									<Save class="w-3.5 h-3.5" />
									{savingDraft ? 'Saving...' : 'Save Sponsor Info'}
								</button>
							</div>
						</form>
					</details>
				</section>
			</div>
			{/if}

			<!-- Live Portal Browser / Local Workspace -->
			{#if browserMode === 'LocalBrowser'}
				<div class="xl:col-span-7 order-2">
					<LocalBrowserWorkspace
						{draft}
						{selectedApplicantId}
						{dirtyApplicantIds}
						busy={sessionBusy}
						externalReferenceNo={externalRefInput}
						onSelectApplicant={(id) => (selectedApplicantId = id)}
						onExternalReferenceChange={(val) => (externalRefInput = val)}
						onStep={runStep}
						onRefreshDraft={refreshDraftOnly}
					/>
				</div>
			{:else}
			<div
				data-section="live-portal-browser"
				class="{wideBrowser ? 'xl:col-span-12 order-2 max-w-[1160px] mx-auto w-full' : 'xl:col-span-7 order-2'} bg-white border border-slate-200 rounded-lg overflow-hidden"
			>
				<div class="p-4 border-b border-slate-200 space-y-3">
					<div class="flex flex-wrap items-center justify-between gap-2">
						<div>
							<h2 class="text-base font-semibold text-slate-900">Live portal browser</h2>
							<p class="text-xs text-slate-600">
								Interact directly below for CAPTCHAs, slot picks, OTPs, and payment.
							</p>
						</div>

						<div class="flex flex-wrap items-center gap-2">
							<button
								type="button"
								onclick={() => (wideBrowser = !wideBrowser)}
								class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
								title={wideBrowser ? 'Switch to side-by-side split layout' : 'Center browser as main view'}
							>
								{#if wideBrowser}
									<Minimize2 class="w-3.5 h-3.5" />
									Split View
								{:else}
									<Maximize2 class="w-3.5 h-3.5" />
									Center View
								{/if}
							</button>
							{#if !draft.hasActiveBrowserSession && !wsConnected}
								<button
									type="button"
									disabled={sessionBusy}
									onclick={handleStartSession}
									class="inline-flex items-center gap-1.5 rounded-md bg-slate-900 px-3.5 py-2 text-xs font-semibold text-white hover:bg-slate-800 disabled:opacity-60 cursor-pointer"
								>
									<Play class="w-3.5 h-3.5" />
									{sessionBusy ? 'Launching...' : 'Start Live Browser'}
								</button>
							{:else}
								<button
									type="button"
									disabled={sessionBusy || draft.stage === 'Completed' || draft.stage === 'Cancelled'}
									onclick={() => runStep('AutoFill')}
									class="inline-flex items-center gap-1.5 rounded-md bg-sky-700 px-3.5 py-2 text-xs font-semibold text-white hover:bg-sky-800 disabled:opacity-60 cursor-pointer"
								>
									<Wand2 class="w-3.5 h-3.5" />
									Fill Visible Fields
								</button>
								<button
									type="button"
									disabled={capturingPdf || sessionBusy}
									onclick={handleCapturePdf}
									class="inline-flex items-center gap-1.5 rounded-md border border-[#573C96]/40 bg-[#573C96]/10 px-3 py-2 text-xs font-semibold text-[#573C96] hover:bg-[#573C96]/20 disabled:opacity-60 cursor-pointer"
									title="Download captured eVisa file or save current page as PDF for printing"
								>
									<Printer class="w-3.5 h-3.5" />
									{capturingPdf ? 'Saving PDF...' : 'Save / Print PDF'}
								</button>
								<button
									type="button"
									disabled={sessionBusy || draft.stage === 'Completed' || draft.stage === 'Cancelled'}
									onclick={() => runStep('MarkPayment')}
									class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-slate-800 hover:bg-slate-50 disabled:opacity-60 cursor-pointer"
								>
									<CreditCard class="w-3.5 h-3.5" />
									Payment Step
								</button>
								{#if paymentCards.length > 0}
									<div class="inline-flex items-center rounded-md border border-amber-300 bg-amber-50 overflow-hidden">
										{#if paymentCards.length > 1}
											<select
												aria-label="Select corporate card"
												bind:value={selectedCardId}
												disabled={fillingCard || sessionBusy || draft.stage === 'Completed' || draft.stage === 'Cancelled'}
												class="bg-transparent pl-2.5 pr-1 py-2 text-xs font-medium text-amber-950 focus:outline-none border-r border-amber-200 cursor-pointer"
											>
												{#each paymentCards as c (c.id)}
													<option value={c.id}>{c.label} (••{c.last4})</option>
												{/each}
											</select>
										{/if}
										<button
											type="button"
											disabled={fillingCard || sessionBusy || draft.stage === 'Completed' || draft.stage === 'Cancelled'}
											onclick={handleFillCard}
											title="Autofill Cardholder Name, Card Number, and Expiry (CVV and Pay stay manual)"
											class="inline-flex items-center gap-1.5 px-3 py-2 text-xs font-semibold text-amber-950 hover:bg-amber-100 disabled:opacity-60 cursor-pointer"
										>
											<CreditCard class="w-3.5 h-3.5" />
											{#if fillingCard}
												Filling Card...
											{:else if paymentCards.length === 1}
												Fill Card (••{paymentCards[0].last4})
											{:else}
												Fill Card
											{/if}
										</button>
									</div>
								{:else if isAdmin}
									<a
										href="/cards"
										class="inline-flex items-center gap-1.5 rounded-md border border-dashed border-amber-300 bg-amber-50/70 px-3 py-2 text-xs font-medium text-amber-900 hover:bg-amber-100"
									>
										<CreditCard class="w-3.5 h-3.5" />
										Add Corporate Card
									</a>
								{/if}
								<button
									type="button"
									disabled={sessionBusy || draft.stage === 'Completed' || draft.stage === 'Cancelled'}
									onclick={() => (showCompleteBox = !showCompleteBox)}
									class="inline-flex items-center gap-1.5 rounded-md border border-emerald-300 bg-emerald-50 px-3 py-2 text-xs font-semibold text-emerald-800 hover:bg-emerald-100 disabled:opacity-60 cursor-pointer"
								>
									<CheckCircle2 class="w-3.5 h-3.5" />
									Mark Submitted
								</button>
								<button
									type="button"
									disabled={sessionBusy}
									onclick={handleStopSession}
									class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-rose-700 hover:bg-rose-50 cursor-pointer"
								>
									<Square class="w-3.5 h-3.5" />
									Stop
								</button>
							{/if}
						</div>
					</div>

					{#if showCompleteBox}
						<div class="rounded-md border border-emerald-200 bg-emerald-50 p-3 flex flex-wrap items-center gap-2">
							<input
								type="text"
								placeholder="Optional Gov / VFS Reference Number"
								bind:value={externalRefInput}
								class="flex-1 min-w-[200px] rounded-md border border-emerald-300 bg-white px-3 py-1.5 text-sm"
							/>
							<button
								type="button"
								onclick={() => runStep('Complete', { externalReferenceNo: externalRefInput })}
								class="rounded-md bg-emerald-700 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 cursor-pointer"
							>
								Confirm Completed
							</button>
						</div>
					{/if}

					{#if draft.pauseReason}
						<div class="rounded-md border border-amber-200 bg-amber-50 px-3.5 py-2.5 text-xs text-amber-900 flex items-center gap-2">
							<PauseCircle class="w-4 h-4 shrink-0 text-amber-700" />
							<span>{draft.pauseReason}</span>
						</div>
					{/if}

					{#if wsConnected}
						<form onsubmit={handleNavigateUrl} class="flex items-center gap-2">
							<button
								type="button"
								onclick={() => sendWs({ type: 'back' })}
								class="rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
							>
								Back
							</button>
							<button
								type="button"
								onclick={() => sendWs({ type: 'reload' })}
								class="rounded-md border border-slate-300 bg-white p-1.5 text-slate-700 hover:bg-slate-50 cursor-pointer"
								title="Reload page"
							>
								<RefreshCw class="w-3.5 h-3.5" />
							</button>
							<input
								type="url"
								bind:value={liveUrl}
								class="flex-1 rounded-md border border-slate-300 px-3 py-1.5 text-xs text-slate-800"
							/>
							<button
								type="submit"
								class="rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-800 hover:bg-slate-50 cursor-pointer"
							>
								Go
							</button>
							<button
								type="button"
								onclick={() => (hoverTracking = !hoverTracking)}
								class="rounded-md border px-2.5 py-1.5 text-xs font-medium cursor-pointer {hoverTracking ? 'border-sky-300 bg-sky-50 text-sky-800' : 'border-slate-300 bg-white text-slate-600 hover:bg-slate-50'}"
								title="Keep hover off on VPS to avoid cursor repaint lag; turn on only for hover menus"
							>
								Hover: {hoverTracking ? 'On' : 'Off'}
							</button>
							<button
								type="button"
								onclick={() => (showDiagnostics = !showDiagnostics)}
								class="rounded-md border px-2.5 py-1.5 text-xs font-medium cursor-pointer {showDiagnostics ? 'border-emerald-300 bg-emerald-50 text-emerald-800' : 'border-slate-300 bg-white text-slate-600 hover:bg-slate-50'}"
								title="Toggle live WebSocket and canvas streaming telemetry"
							>
								Perf
							</button>
						</form>

						{#if showDiagnostics && diagSnapshot}
							<div class="rounded-md border border-slate-200 bg-slate-900 text-slate-200 px-3 py-1.5 text-[11px] font-mono flex flex-wrap items-center gap-x-3 gap-y-1">
								<span>RTT {diagSnapshot.rttMs !== null ? `${diagSnapshot.rttMs}ms` : '--'}</span>
								<span>FPS {diagSnapshot.renderedFps} (rx {diagSnapshot.receivedFps})</span>
								<span>{diagSnapshot.avgFrameKb}KB/frame</span>
								<span>{diagSnapshot.bandwidthMbps}Mbps</span>
								<span>Dropped {diagSnapshot.droppedFrames}</span>
								<span>Decode {diagSnapshot.avgDecodeMs}ms</span>
								{#if diagSnapshot.lastInputToFrameMs !== null}
									<span>Input→Frame {diagSnapshot.lastInputToFrameMs}ms</span>
								{/if}
								<span class={diagSnapshot.connected ? 'text-emerald-400' : 'text-rose-400'}>
									{diagSnapshot.connected ? 'Connected' : 'Disconnected'}
								</span>
							</div>
						{/if}

						<form onsubmit={handleSendQuickText} class="flex items-center gap-2 rounded-md border border-slate-200 bg-slate-50 px-2.5 py-2">
							<input
								bind:this={quickInputEl}
								type="text"
								bind:value={quickTypeText}
								placeholder="Fast local input (type CAPTCHA or text here and press Enter to paste into focused remote field)..."
								class="flex-1 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs text-slate-900 placeholder-slate-400 focus:outline-none focus:border-sky-500"
							/>
							{#if quickInputState === 'sending'}
								<span class="text-[11px] font-medium text-sky-700">Sending...</span>
							{:else if quickInputState === 'delivered'}
								<span class="text-[11px] font-medium text-emerald-700">Delivered</span>
							{:else if quickInputState === 'failed'}
								<span class="text-[11px] font-medium text-rose-700">Retry</span>
							{/if}
							<button
								type="submit"
								disabled={quickInputState === 'sending' || !quickTypeText}
								class="inline-flex items-center gap-1 rounded-md bg-slate-800 px-3 py-1.5 text-xs font-medium text-white hover:bg-slate-700 disabled:opacity-50 cursor-pointer"
							>
								<Send class="w-3.5 h-3.5" />
								Send Text
							</button>
						</form>
					{/if}
				</div>

				<!-- Remote Screencast Frame Canvas -->
				<div class="bg-slate-950">
					<!-- svelte-ignore a11y_no_noninteractive_tabindex -->
					<div
						bind:this={viewportEl}
						tabindex="0"
						role="application"
						aria-label="Live interactive remote browser screen"
						onmousemove={handleMouseMove}
						onmousedown={handleMouseDown}
						onmouseup={handleMouseUp}
						onwheel={handleWheel}
						onkeydown={handleKeyDown}
						style={hasFrame || wsConnected ? `aspect-ratio: ${remoteWidth} / ${remoteHeight};` : 'min-height: 360px;'}
						class="relative w-full mx-auto bg-slate-950 overflow-hidden focus:outline-none focus:ring-2 focus:ring-inset focus:ring-sky-500 select-none flex items-center justify-center"
					>
						<canvas
							bind:this={frameCanvasEl}
							aria-label="Live remote browser screen"
							class="{hasFrame ? 'block' : 'hidden'} w-full h-full object-contain pointer-events-none"
						></canvas>
						{#if hasFrame}
							{#if openSelect}
								<!-- svelte-ignore a11y_no_static_element_interactions -->
								<div
									onmousedown={(e) => e.stopPropagation()}
									onmouseup={(e) => e.stopPropagation()}
									onwheel={(e) => e.stopPropagation()}
									onkeydown={(e) => {
										e.stopPropagation();
										if (e.key === 'Escape') {
											openSelect = null;
											viewportEl?.focus();
										} else if (e.key === 'Enter' && filteredSelectOptions.length === 1) {
											e.preventDefault();
											pickRemoteSelectOption(filteredSelectOptions[0]);
										}
									}}
									onkeyup={(e) => e.stopPropagation()}
									style={selectMenuStyle}
									class="absolute z-20 max-w-[320px] rounded-md border border-slate-300 bg-white text-slate-900 shadow-lg overflow-hidden"
								>
									{#if openSelect.options.length > 8}
										<div class="p-1.5 border-b border-slate-200 bg-slate-50">
											<input
												type="text"
												bind:value={selectFilter}
												placeholder="Filter options..."
												class="w-full rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900 focus:border-sky-600 focus:outline-none"
											/>
										</div>
									{/if}
									<div class="max-h-60 overflow-y-auto py-1">
										{#if filteredSelectOptions.length === 0}
											<div class="px-3 py-1.5 text-xs text-slate-600">No matching options</div>
										{:else}
											{#each filteredSelectOptions as opt (opt.index)}
												<button
													type="button"
													disabled={opt.disabled}
													onclick={() => pickRemoteSelectOption(opt)}
													class="w-full text-left px-3 py-1.5 text-xs transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed {opt.index === openSelect.selectedIndex
														? 'bg-sky-700 text-white font-medium'
														: 'text-slate-800 hover:bg-slate-100'}"
												>
													{opt.text || opt.value || '(blank)'}
												</button>
											{/each}
										{/if}
									</div>
								</div>
							{/if}
						{:else}
							<div class="flex flex-col items-center justify-center text-slate-200 p-6 text-center space-y-2">
								<div class="text-sm font-medium">
									{wsConnected ? 'Waiting for live screen frame...' : 'Live browser is stopped'}
								</div>
								<p class="text-xs text-slate-300 max-w-sm">
									Click "Start Live Browser" to open {targetLabel(draft.targetType)} inside this pane.
								</p>
							</div>
						{/if}
					</div>

				</div>
			</div>
			{/if}
		</div>
	{/if}
</div>

{#if passportPreview}
	<div
		role="dialog"
		aria-modal="true"
		aria-label="Passport Preview"
		class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/70 p-4"
	>
		<div class="w-full max-w-4xl max-h-[90vh] bg-white rounded-lg border border-slate-200 shadow-xl flex flex-col overflow-hidden">
			<div class="flex items-center justify-between gap-3 px-4 py-3 border-b border-slate-200">
				<div class="min-w-0">
					<h3 class="text-sm font-semibold text-slate-900 truncate">Passport Document Preview</h3>
					<p class="text-xs text-slate-600 truncate">{passportPreview.fileName}</p>
				</div>
				<div class="flex items-center gap-2 shrink-0">
					<a
						href={passportPreview.url}
						download={passportPreview.fileName}
						class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50"
					>
						<Download class="w-3.5 h-3.5" />
						Download
					</a>
					<button
						type="button"
						onclick={closePassportPreview}
						class="inline-flex items-center gap-1 rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-semibold text-slate-700 hover:bg-slate-50 cursor-pointer"
					>
						<X class="w-3.5 h-3.5" />
						Close
					</button>
				</div>
			</div>
			<div class="flex-1 overflow-auto bg-slate-100 p-4 flex items-center justify-center min-h-[400px]">
				{#if passportPreview.isPdf}
					<iframe
						src={passportPreview.url}
						title="Uploaded Passport PDF"
						class="w-full h-[72vh] rounded border border-slate-200 bg-white"
					></iframe>
				{:else}
					<img
						src={passportPreview.url}
						alt="Uploaded Passport Preview"
						class="max-w-full max-h-[75vh] object-contain rounded border border-slate-200 bg-white shadow-xs"
					/>
				{/if}
			</div>
		</div>
	</div>
{/if}
