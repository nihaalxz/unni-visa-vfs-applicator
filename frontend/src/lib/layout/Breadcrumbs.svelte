<script lang="ts">
	import { page } from '$app/stores';
	import { ChevronRight } from 'lucide-svelte';

	const segmentLabels: Record<string, string> = {
		applications: 'Applications',
		'print-pending': 'Print Pending Visas',
		presets: 'Application Presets',
		cards: 'Corporate Cards'
	};

	const breadcrumbs = $derived.by(() => {
		const paths = $page.url.pathname.split('/').filter(Boolean);
		if (paths.length === 0) {
			return [{ label: 'Applications', route: '/', isLast: true }];
		}
		let accum = '';
		return paths.map((segment, idx) => {
			accum += `/${segment}`;
			const isId = /^\d+$/.test(segment);
			const label = isId
				? `Draft #${segment}`
				: segmentLabels[segment] || segment.replace(/-/g, ' ');
			return {
				label,
				route: segment === 'applications' ? '/' : accum,
				isLast: idx === paths.length - 1
			};
		});
	});
</script>

<nav aria-label="Breadcrumb" class="flex items-center gap-1.5 text-sm select-none">
	<a href="/" class="text-muted-foreground hover:text-foreground transition-colors">
		Home
	</a>
	{#each breadcrumbs as bc (bc.route + bc.label)}
		<ChevronRight class="w-3.5 h-3.5 text-muted-foreground/60 shrink-0" />
		{#if bc.isLast}
			<span class="font-semibold text-foreground capitalize">{bc.label}</span>
		{:else}
			<a href={bc.route} class="text-muted-foreground hover:text-foreground transition-colors capitalize">
				{bc.label}
			</a>
		{/if}
	{/each}
</nav>
