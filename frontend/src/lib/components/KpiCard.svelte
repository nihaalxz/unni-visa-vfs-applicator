<script lang="ts">
	import type { Snippet } from 'svelte';
	import { ArrowRight } from 'lucide-svelte';

	export type KpiTone = 'violet' | 'amber' | 'sky' | 'emerald';

	interface Props {
		tone?: KpiTone;
		title: string;
		subtitle?: string;
		value: string | number;
		href?: string;
		ctaLabel?: string;
		icon?: Snippet;
		class?: string;
	}

	let {
		tone = 'violet',
		title,
		subtitle,
		value,
		href,
		ctaLabel,
		icon,
		class: className = ''
	}: Props = $props();

	const TONES: Record<KpiTone, { iconWrap: string; glow: string; wave: string }> = {
		violet: {
			iconWrap: 'bg-[#573C96]/12 text-[#573C96] dark:bg-[#8b6ce8]/15 dark:text-[#b8a5ff] border border-[#573C96]/15',
			glow: 'from-[#573C96]/12 via-[#573C96]/5 to-transparent',
			wave: '#573C96'
		},
		amber: {
			iconWrap: 'bg-amber-500/12 text-amber-600 dark:text-amber-400 border border-amber-500/15',
			glow: 'from-amber-500/12 via-orange-400/5 to-transparent',
			wave: '#f59e0b'
		},
		sky: {
			iconWrap: 'bg-sky-500/12 text-sky-600 dark:text-sky-400 border border-sky-500/15',
			glow: 'from-sky-500/12 via-cyan-400/5 to-transparent',
			wave: '#0284c7'
		},
		emerald: {
			iconWrap: 'bg-emerald-500/12 text-emerald-600 dark:text-emerald-400 border border-emerald-500/15',
			glow: 'from-emerald-500/12 via-teal-400/5 to-transparent',
			wave: '#059669'
		}
	};

	const style = $derived(TONES[tone]);
</script>

{#snippet cardBody()}
	<div
		class="pointer-events-none absolute -top-10 -right-10 h-28 w-28 rounded-full bg-gradient-to-br {style.glow} blur-2xl"
		aria-hidden="true"
	></div>
	<svg
		viewBox="0 0 400 72"
		preserveAspectRatio="none"
		class="pointer-events-none select-none absolute inset-x-0 bottom-0 h-14 w-full opacity-[0.06] dark:opacity-[0.1]"
		aria-hidden="true"
	>
		<path
			d="M0,48 C90,26 175,62 270,38 C325,24 365,36 400,26 L400,72 L0,72 Z"
			fill={style.wave}
		/>
	</svg>

	<div class="relative z-10 flex items-start justify-between gap-3">
		<div class="min-w-0">
			<div class="text-[11px] font-semibold uppercase tracking-wider text-muted-foreground">
				{title}
			</div>
			<div class="text-2xl sm:text-3xl font-bold tracking-tight text-foreground mt-1.5 tabular-nums">
				{value}
			</div>
			{#if subtitle}
				<div class="text-xs text-muted-foreground mt-1">{subtitle}</div>
			{/if}
		</div>

		{#if icon}
			<div class="h-10 w-10 rounded-xl flex items-center justify-center shrink-0 {style.iconWrap}">
				{@render icon()}
			</div>
		{/if}
	</div>

	{#if ctaLabel}
		<div class="relative z-10 mt-3 pt-2.5 border-t border-border/60 flex items-center justify-between text-xs font-medium text-primary">
			<span>{ctaLabel}</span>
			<ArrowRight class="w-3.5 h-3.5" />
		</div>
	{/if}
{/snippet}

{#if href}
	<a
		{href}
		class="relative overflow-hidden rounded-xl border border-border bg-card p-4 sm:p-5 shadow-xs hover:border-primary/40 hover:shadow-sm transition-all block {className}"
	>
		{@render cardBody()}
	</a>
{:else}
	<div class="relative overflow-hidden rounded-xl border border-border bg-card p-4 sm:p-5 shadow-xs {className}">
		{@render cardBody()}
	</div>
{/if}
