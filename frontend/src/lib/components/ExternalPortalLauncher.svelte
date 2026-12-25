<script lang="ts">
	import { onDestroy } from 'svelte';
	import { validateApprovedPortalUrl } from '$lib/portalUtils';
	import { ExternalLink, Copy, Check, AlertTriangle, ShieldCheck } from 'lucide-svelte';

	interface Props {
		targetType: string;
		targetLabelText: string;
		portalUrl?: string | null;
	}

	let { targetType, targetLabelText, portalUrl = '' }: Props = $props();

	let popupBlocked = $state(false);
	let copiedUrl = $state(false);
	let copyError = $state('');
	let timer: ReturnType<typeof setTimeout> | null = null;

	const validation = $derived(validateApprovedPortalUrl(portalUrl, targetType));

	function handleOpenPortal() {
		if (!validation.ok) return;
		popupBlocked = false;
		const win = window.open(validation.url, '_blank', 'noopener,noreferrer');
		if (!win) {
			popupBlocked = true;
		}
	}

	async function handleCopyUrl() {
		if (!validation.ok) return;
		copyError = '';
		try {
			if (!navigator?.clipboard?.writeText) {
				throw new Error('Clipboard unavailable');
			}
			await navigator.clipboard.writeText(validation.url);
			copiedUrl = true;
			if (timer) clearTimeout(timer);
			timer = setTimeout(() => {
				copiedUrl = false;
			}, 1800);
		} catch {
			copyError = 'Unable to copy automatically. Right-click the link to copy.';
		}
	}

	onDestroy(() => {
		if (timer) clearTimeout(timer);
	});
</script>

<div class="rounded-lg border border-slate-200 bg-white p-4 space-y-3">
	<div class="flex flex-wrap items-center justify-between gap-3">
		<div class="min-w-0 flex-1 space-y-1">
			<div class="flex items-center gap-2">
				<h3 class="text-sm font-semibold text-slate-900">Official External Portal</h3>
				{#if validation.ok}
					<span class="inline-flex items-center gap-1 rounded-full bg-emerald-50 border border-emerald-200 px-2 py-0.5 text-[11px] font-medium text-emerald-800">
						<ShieldCheck class="w-3 h-3" />
						Verified HTTPS · {validation.host}
					</span>
				{/if}
			</div>
			<p class="text-xs text-slate-600">
				Opens {targetLabelText} in your local Chrome or Edge tab so Cloudflare Turnstile, CAPTCHAs, and payments run natively.
			</p>
			{#if validation.ok}
				<div class="text-xs text-slate-700 break-all bg-slate-50 border border-slate-200 rounded px-2.5 py-1.5">
					{validation.url}
				</div>
			{:else}
				<div class="rounded-md border border-rose-200 bg-rose-50 px-3 py-2 text-xs text-rose-700">
					{validation.error}
				</div>
			{/if}
		</div>

		<div class="flex flex-wrap items-center gap-2 shrink-0">
			<button
				type="button"
				disabled={!validation.ok}
				onclick={handleCopyUrl}
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-semibold text-slate-800 hover:bg-slate-50 disabled:opacity-50 cursor-pointer"
			>
				{#if copiedUrl}
					<Check class="w-3.5 h-3.5 text-emerald-700" />
					Link Copied
				{:else}
					<Copy class="w-3.5 h-3.5" />
					Copy Portal Link
				{/if}
			</button>

			<button
				type="button"
				disabled={!validation.ok}
				onclick={handleOpenPortal}
				class="inline-flex items-center gap-1.5 rounded-md bg-slate-900 px-4 py-2 text-xs font-semibold text-white hover:bg-slate-800 disabled:opacity-50 cursor-pointer"
			>
				<ExternalLink class="w-3.5 h-3.5" />
				Open Official Portal
			</button>
		</div>
	</div>

	{#if popupBlocked && validation.ok}
		<div class="rounded-md border border-amber-200 bg-amber-50 px-3.5 py-2.5 text-xs text-amber-900 flex flex-wrap items-center justify-between gap-2">
			<div class="flex items-center gap-2">
				<AlertTriangle class="w-4 h-4 shrink-0 text-amber-700" />
				<span>Your browser blocked the new tab popup. Use the direct link or copy the URL below.</span>
			</div>
			<a
				href={validation.url}
				target="_blank"
				rel="noopener noreferrer"
				class="inline-flex items-center gap-1 rounded border border-amber-300 bg-white px-2.5 py-1 font-semibold text-amber-900 hover:bg-amber-100"
			>
				<ExternalLink class="w-3 h-3" />
				Open Direct Link
			</a>
		</div>
	{/if}

	{#if copyError}
		<div class="text-xs text-rose-700">{copyError}</div>
	{/if}
</div>
