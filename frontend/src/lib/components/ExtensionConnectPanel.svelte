<script lang="ts">
	import { onDestroy, onMount } from 'svelte';
	import {
		api,
		type CreateExtensionPairingResponse,
		type ExtensionPairingStatus,
		type ExtensionSessionInfo
	} from '$lib/api';
	import { Puzzle, Check, Copy, RefreshCw, Unplug, ShieldCheck } from 'lucide-svelte';

	interface Props {
		draftId: number;
		hasVerifiedApplicant: boolean;
		onRefreshData?: () => void;
	}

	let { draftId, hasVerifiedApplicant, onRefreshData }: Props = $props();

	let sessions = $state<ExtensionSessionInfo[]>([]);
	let pairing = $state<CreateExtensionPairingResponse | null>(null);
	let pairingStatus = $state<ExtensionPairingStatus | null>(null);
	let busy = $state(false);
	let errorMsg = $state('');
	let copiedCode = $state(false);
	let copyTimer: ReturnType<typeof setTimeout> | null = null;

	async function refreshSessions() {
		try {
			sessions = await api.listDraftExtensionSessions(draftId);
		} catch {
			// Ignore transient poll errors
		}
	}

	async function handleCreatePairing() {
		busy = true;
		errorMsg = '';
		try {
			pairing = await api.createExtensionPairing(draftId);
			pairingStatus = {
				pairingId: pairing.pairingId,
				draftId: pairing.draftId,
				status: pairing.status,
				expiresAtUtc: pairing.expiresAtUtc
			};
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not create pairing code.';
		} finally {
			busy = false;
		}
	}

	async function handleApprovePairing() {
		if (!pairing) return;
		busy = true;
		errorMsg = '';
		try {
			pairingStatus = await api.approveExtensionPairing(pairing.pairingId);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not approve pairing.';
		} finally {
			busy = false;
		}
	}

	async function handleCheckStatus() {
		if (!pairing) return;
		busy = true;
		errorMsg = '';
		try {
			pairingStatus = await api.getExtensionPairingStatus(pairing.pairingId);
			await refreshSessions();
			if (onRefreshData) onRefreshData();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to refresh extension state.';
		} finally {
			busy = false;
		}
	}

	async function handleRevokeAll() {
		busy = true;
		errorMsg = '';
		try {
			await api.revokeExtensionSession({ draftId });
			pairing = null;
			pairingStatus = null;
			await refreshSessions();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not disconnect extension.';
		} finally {
			busy = false;
		}
	}

	async function handleCopyCode() {
		if (!pairing?.pairingCode || !navigator?.clipboard?.writeText) return;
		await navigator.clipboard.writeText(pairing.pairingCode);
		copiedCode = true;
		if (copyTimer) clearTimeout(copyTimer);
		copyTimer = setTimeout(() => (copiedCode = false), 1800);
	}

	onMount(() => {
		refreshSessions();
	});

	onDestroy(() => {
		if (copyTimer) clearTimeout(copyTimer);
	});
</script>

<div class="rounded-lg border border-slate-200 bg-white p-4 space-y-3">
	<div class="flex flex-wrap items-center justify-between gap-3">
		<div>
			<div class="flex items-center gap-2">
				<h3 class="text-sm font-semibold text-slate-900">Texas Applicator Assistant (Extension)</h3>
				{#if sessions.length > 0}
					<span class="inline-flex items-center gap-1 rounded-full bg-emerald-50 border border-emerald-200 px-2 py-0.5 text-[11px] font-medium text-emerald-800">
						<ShieldCheck class="w-3 h-3" />
						Connected ({sessions.length})
					</span>
				{:else}
					<span class="inline-flex items-center rounded-full bg-slate-100 border border-slate-200 px-2 py-0.5 text-[11px] font-medium text-slate-700">
						Not Connected
					</span>
				{/if}
			</div>
			<p class="text-xs text-slate-600 mt-0.5">
				Pair the Chromium Manifest V3 side panel using a single-use, operator-approved pairing code.
			</p>
		</div>

		<div class="flex flex-wrap items-center gap-2">
			<button
				type="button"
				disabled={busy}
				onclick={handleCheckStatus}
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
			>
				<RefreshCw class="w-3.5 h-3.5" />
				Refresh Extension Data
			</button>

			{#if sessions.length > 0}
				<button
					type="button"
					disabled={busy}
					onclick={handleRevokeAll}
					class="inline-flex items-center gap-1.5 rounded-md border border-rose-300 bg-white px-2.5 py-1.5 text-xs font-medium text-rose-700 hover:bg-rose-50 cursor-pointer"
				>
					<Unplug class="w-3.5 h-3.5" />
					Disconnect
				</button>
			{/if}

			<button
				type="button"
				disabled={busy || !hasVerifiedApplicant}
				onclick={handleCreatePairing}
				title={!hasVerifiedApplicant ? 'Verify at least one applicant before pairing extension' : 'Generate pairing code'}
				class="inline-flex items-center gap-1.5 rounded-md bg-slate-900 px-3 py-1.5 text-xs font-semibold text-white hover:bg-slate-800 disabled:opacity-50 cursor-pointer"
			>
				<Puzzle class="w-3.5 h-3.5" />
				Connect Browser Extension
			</button>
		</div>
	</div>

	{#if !hasVerifiedApplicant}
		<div class="rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-900">
			Verify at least one applicant on the left panel before pairing the extension. Unverified applicant records are blocked by the extension API.
		</div>
	{/if}

	{#if errorMsg}
		<div class="rounded-md border border-rose-200 bg-rose-50 px-3 py-2 text-xs text-rose-700">
			{errorMsg}
		</div>
	{/if}

	{#if pairing}
		{@const currentStatus = pairingStatus?.status ?? pairing.status}
		<div class="rounded-md border p-3 space-y-2 {currentStatus === 'Approved' ? 'border-emerald-200 bg-emerald-50/60' : 'border-amber-200 bg-amber-50/70'}">
			<div class="flex flex-wrap items-center justify-between gap-2">
				<div class="text-xs text-slate-800">
					{#if currentStatus === 'Pending'}
						<span class="font-semibold text-amber-900">Approval Required:</span>
						<span class="ml-1 text-slate-700">
							Confirm you want to link this draft to the browser extension before using the pairing code.
						</span>
					{:else}
						<span class="font-semibold">Single-Use Pairing Code:</span>
						<span class="ml-1.5 rounded bg-white border border-slate-300 px-2 py-0.5 font-semibold tracking-wider text-slate-900">
							{pairing.pairingCode}
						</span>
					{/if}
					<span class="ml-2 text-slate-600">
						Status: <strong>{currentStatus}</strong> · Expires {new Date(pairing.expiresAtUtc).toLocaleTimeString()}
					</span>
				</div>

				<div class="flex items-center gap-2">
					{#if currentStatus === 'Pending'}
						<button
							type="button"
							disabled={busy}
							onclick={handleApprovePairing}
							class="inline-flex items-center gap-1 rounded bg-emerald-700 px-3 py-1 text-xs font-semibold text-white hover:bg-emerald-800 disabled:opacity-50 cursor-pointer"
						>
							<Check class="w-3 h-3" />
							Approve Pairing
						</button>
					{:else}
						<button
							type="button"
							onclick={handleCopyCode}
							class="inline-flex items-center gap-1 rounded border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-800 hover:bg-slate-50 cursor-pointer"
						>
							{#if copiedCode}
								<Check class="w-3 h-3 text-emerald-700" />
								Copied
							{:else}
								<Copy class="w-3 h-3" />
								Copy Code
							{/if}
						</button>
					{/if}
				</div>
			</div>
			<p class="text-[11px] text-slate-600">
				{#if currentStatus === 'Pending'}
					Click <strong>Approve Pairing</strong> first to unlock your single-use code.
				{:else}
					Code approved. Click <strong>Copy Code</strong> and paste it into the <strong>Texas Applicator Assistant</strong> side panel in Chrome, Edge, or Brave.
				{/if}
			</p>
		</div>
	{/if}

	{#if sessions.length > 0}
		<div class="text-xs text-slate-600 space-y-1">
			{#each sessions as sess (sess.sessionId)}
				<div class="flex flex-wrap items-center justify-between gap-2 rounded border border-slate-200 bg-slate-50 px-2.5 py-1.5">
					<span>
						Session #{sess.sessionId} · {sess.deviceLabel || 'Chromium Extension'} · Expires {new Date(sess.expiresAtUtc).toLocaleTimeString()}
					</span>
					<span class="text-slate-600">
						{sess.lastUsedAtUtc ? `Last active ${new Date(sess.lastUsedAtUtc).toLocaleTimeString()}` : 'Ready'}
					</span>
				</div>
			{/each}
		</div>
	{/if}
</div>
