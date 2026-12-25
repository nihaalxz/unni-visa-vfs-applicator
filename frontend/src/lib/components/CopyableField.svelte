<script lang="ts">
	import { onDestroy } from 'svelte';
	import { Check, Copy } from 'lucide-svelte';

	interface ExtraCopyChip {
		label: string;
		value: string;
	}

	interface Props {
		label: string;
		value?: string | null;
		emptyText?: string;
		extraChips?: ExtraCopyChip[];
	}

	let { label, value = '', emptyText = 'Not provided', extraChips = [] }: Props = $props();

	let copiedKey = $state<string | null>(null);
	let copyError = $state('');
	let timer: ReturnType<typeof setTimeout> | null = null;

	const displayValue = $derived((value ?? '').trim());

	async function copyText(text: string, key: string) {
		if (!text) return;
		copyError = '';
		try {
			if (!navigator?.clipboard?.writeText) {
				throw new Error('Clipboard access unavailable in this browser context.');
			}
			await navigator.clipboard.writeText(text);
			copiedKey = key;
			if (timer) clearTimeout(timer);
			timer = setTimeout(() => {
				copiedKey = null;
			}, 1800);
		} catch {
			copyError = 'Copy failed. Select and copy manually.';
		}
	}

	onDestroy(() => {
		if (timer) clearTimeout(timer);
	});
</script>

<div class="rounded-md border border-slate-200 bg-slate-50/70 px-3 py-2 space-y-1.5">
	<div class="flex items-start justify-between gap-2">
		<div class="min-w-0 flex-1">
			<div class="text-xs text-slate-600">{label}</div>
			{#if displayValue}
				<div class="text-sm font-medium text-slate-900 break-words mt-0.5">{displayValue}</div>
			{:else}
				<div class="text-xs text-slate-600 italic mt-0.5">{emptyText}</div>
			{/if}
		</div>

		{#if displayValue}
			<button
				type="button"
				onclick={() => copyText(displayValue, 'main')}
				aria-label={`Copy ${label}`}
				class="shrink-0 inline-flex items-center gap-1 rounded border px-2 py-1 text-xs font-medium transition-colors cursor-pointer {copiedKey === 'main'
					? 'border-emerald-300 bg-emerald-50 text-emerald-800'
					: 'border-slate-300 bg-white text-slate-700 hover:bg-slate-100'}"
			>
				{#if copiedKey === 'main'}
					<Check class="w-3 h-3" />
					Copied
				{:else}
					<Copy class="w-3 h-3" />
					Copy
				{/if}
			</button>
		{/if}
	</div>

	{#if displayValue && extraChips.length > 0}
		<div class="flex flex-wrap items-center gap-1.5 pt-0.5">
			{#each extraChips as chip (chip.label)}
				{#if chip.value}
					<button
						type="button"
						onclick={() => copyText(chip.value, `chip-${chip.label}`)}
						aria-label={`Copy ${label} ${chip.label}: ${chip.value}`}
						class="inline-flex items-center gap-1 rounded border px-1.5 py-0.5 text-[11px] font-medium transition-colors cursor-pointer {copiedKey === `chip-${chip.label}`
							? 'border-emerald-300 bg-emerald-50 text-emerald-800'
							: 'border-slate-200 bg-white text-slate-700 hover:bg-slate-100'}"
					>
						{#if copiedKey === `chip-${chip.label}`}
							<Check class="w-2.5 h-2.5" />
						{:else}
							<Copy class="w-2.5 h-2.5" />
						{/if}
						<span>{chip.label}: {chip.value}</span>
					</button>
				{/if}
			{/each}
		</div>
	{/if}

	{#if copyError}
		<div class="text-[11px] text-rose-700">{copyError}</div>
	{/if}
</div>
