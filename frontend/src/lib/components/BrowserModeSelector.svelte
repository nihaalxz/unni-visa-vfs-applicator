<script lang="ts">
	import type { BrowserMode } from '$lib/portalUtils';
	import { Laptop, Monitor } from 'lucide-svelte';

	interface Props {
		mode: BrowserMode;
		disabled?: boolean;
		hasActiveRemoteSession?: boolean;
		onchange: (nextMode: BrowserMode) => void;
	}

	let { mode, disabled = false, hasActiveRemoteSession = false, onchange }: Props = $props();

	function handleKeyDown(e: KeyboardEvent) {
		if (disabled) return;
		if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') {
			e.preventDefault();
			onchange(mode === 'LocalBrowser' ? 'EmbeddedBrowser' : 'LocalBrowser');
		}
	}
</script>

<div class="flex flex-wrap items-center gap-2.5">
	<div
		role="radiogroup"
		aria-label="Browser execution mode"
		tabindex={0}
		onkeydown={handleKeyDown}
		class="inline-flex rounded-md border border-slate-300 bg-slate-100 p-0.5 focus:outline-none focus:ring-2 focus:ring-sky-600"
	>
		<button
			type="button"
			role="radio"
			aria-checked={mode === 'LocalBrowser'}
			{disabled}
			onclick={() => onchange('LocalBrowser')}
			class="inline-flex items-center gap-1.5 rounded px-3 py-1.5 text-xs font-semibold transition-colors cursor-pointer disabled:opacity-60 {mode === 'LocalBrowser'
				? 'bg-slate-900 text-white shadow-xs'
				: 'text-slate-700 hover:text-slate-900'}"
		>
			<Laptop class="w-3.5 h-3.5" />
			Local Browser
		</button>

		<button
			type="button"
			role="radio"
			aria-checked={mode === 'EmbeddedBrowser'}
			{disabled}
			onclick={() => onchange('EmbeddedBrowser')}
			class="inline-flex items-center gap-1.5 rounded px-3 py-1.5 text-xs font-semibold transition-colors cursor-pointer disabled:opacity-60 {mode === 'EmbeddedBrowser'
				? 'bg-slate-900 text-white shadow-xs'
				: 'text-slate-700 hover:text-slate-900'}"
		>
			<Monitor class="w-3.5 h-3.5" />
			Embedded Browser
			{#if hasActiveRemoteSession}
				<span class="w-1.5 h-1.5 rounded-full bg-emerald-400" title="Remote session active"></span>
			{/if}
		</button>
	</div>
</div>
