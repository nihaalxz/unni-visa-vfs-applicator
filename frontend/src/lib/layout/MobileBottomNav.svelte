<script lang="ts">
	import { page } from '$app/stores';
	import { FileText, Printer, SlidersHorizontal, CreditCard } from 'lucide-svelte';

	const items = [
		{ href: '/', label: 'Apps', icon: FileText },
		{ href: '/print-pending', label: 'Pay & Print', icon: Printer },
		{ href: '/presets', label: 'Presets', icon: SlidersHorizontal },
		{ href: '/cards', label: 'Cards', icon: CreditCard }
	];

	function isActive(href: string): boolean {
		const path = $page.url.pathname;
		if (href === '/') return path === '/' || path.startsWith('/applications');
		return path === href || path.startsWith(href + '/');
	}
</script>

<nav
	aria-label="Mobile navigation"
	class="fixed bottom-0 inset-x-0 z-40 lg:hidden bg-card border-t border-border grid grid-cols-4 h-16 px-2"
>
	{#each items as item (item.href)}
		<a
			href={item.href}
			class="flex flex-col items-center justify-center gap-1 text-[10px] font-semibold transition-colors {isActive(item.href)
				? 'text-primary'
				: 'text-muted-foreground hover:text-foreground'}"
		>
			<item.icon class="w-4.5 h-4.5" />
			<span>{item.label}</span>
		</a>
	{/each}
</nav>
