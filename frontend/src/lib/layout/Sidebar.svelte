<script lang="ts">
	import { onMount } from 'svelte';
	import { page } from '$app/stores';
	import { goto } from '$app/navigation';
	import { clearAuth, getStoredUser, type ApplicatorUser } from '$lib/api';
	import TexasLogo from '$lib/components/TexasLogo.svelte';
	import {
		FileText,
		Printer,
		SlidersHorizontal,
		CreditCard,
		ChevronLeft,
		ChevronRight,
		LogOut
	} from 'lucide-svelte';

	let collapsed = $state(false);
	let user = $state<ApplicatorUser | null>(null);

	const SIDEBAR_STORAGE_KEY = 'txapp_sidebar_collapsed';

	const navItems = [
		{ href: '/', label: 'Applications', icon: FileText },
		{ href: '/print-pending', label: 'Print Pending Visas', icon: Printer },
		{ href: '/presets', label: 'Application Presets', icon: SlidersHorizontal },
		{ href: '/cards', label: 'Corporate Cards', icon: CreditCard }
	];

	onMount(() => {
		user = getStoredUser();
		try {
			collapsed = localStorage.getItem(SIDEBAR_STORAGE_KEY) === 'true';
		} catch {
			// ignore storage errors
		}
	});

	$effect(() => {
		const path = $page.url.pathname;
		if (!path.startsWith('/login')) {
			user = getStoredUser();
		}
	});

	function toggleCollapse() {
		collapsed = !collapsed;
		try {
			localStorage.setItem(SIDEBAR_STORAGE_KEY, String(collapsed));
		} catch {
			// ignore storage errors
		}
	}

	function isActive(href: string): boolean {
		const path = $page.url.pathname;
		if (href === '/') {
			return path === '/' || path.startsWith('/applications');
		}
		return path === href || path.startsWith(href + '/');
	}

	function handleLogout() {
		clearAuth();
		user = null;
		goto('/login');
	}

	const userInitials = $derived.by(() => {
		const name = user?.name ?? '';
		return (
			name
				.split(' ')
				.map((w) => w[0])
				.slice(0, 2)
				.join('')
				.toUpperCase() || 'AP'
		);
	});
</script>

<aside
	class="relative flex flex-col h-full bg-card border-r border-border shrink-0 transition-all duration-300 select-none z-40 {collapsed
		? 'w-[74px]'
		: 'w-64'}"
>
	<!-- Collapse / Expand Toggle -->
	<button
		type="button"
		onclick={toggleCollapse}
		title={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
		aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'}
		class="hidden lg:flex items-center justify-center absolute -right-3.5 top-5 z-50 h-7 w-7 rounded-full border border-border bg-card text-muted-foreground hover:text-foreground hover:bg-muted shadow-sm transition-colors cursor-pointer"
	>
		{#if collapsed}
			<ChevronRight class="h-3.5 w-3.5" />
		{:else}
			<ChevronLeft class="h-3.5 w-3.5" />
		{/if}
	</button>

	<!-- Brand Header -->
	<div
		class="flex items-center h-16 border-b border-border overflow-hidden transition-all duration-300 {collapsed
			? 'justify-center px-2'
			: 'gap-2.5 px-4'}"
	>
		{#if collapsed}
			<a href="/" title="Texas Travels Applicator Portal" class="shrink-0">
				<TexasLogo height={24} />
			</a>
		{:else}
			<a href="/" class="flex items-center gap-2.5 outline-none group shrink-0">
				<TexasLogo height={28} />
				<div class="flex flex-col overflow-hidden">
					<span class="font-bold text-xs tracking-tight text-foreground whitespace-nowrap group-hover:text-primary transition-colors">
						Texas Travels
					</span>
					<span class="text-[9px] uppercase tracking-wider font-semibold text-primary leading-none mt-0.5">
						Applicator Portal
					</span>
				</div>
			</a>
		{/if}
	</div>

	<!-- Navigation Links -->
	<nav class="flex-1 overflow-y-auto px-2 py-4 space-y-1" aria-label="Primary navigation">
		{#each navItems as item (item.href)}
			<a
				href={item.href}
				title={collapsed ? item.label : undefined}
				class="flex items-center rounded-xl text-xs font-semibold transition-all duration-150 {collapsed
					? 'justify-center h-10 px-2'
					: 'gap-3 px-3 py-2.5 border-l-2'} {isActive(item.href)
					? collapsed
						? 'bg-[#573C96]/12 text-[#573C96] dark:bg-[#8b6ce8]/15 dark:text-[#b8a5ff]'
						: 'bg-[#573C96]/8 text-[#573C96] border-[#573C96] dark:bg-[#8b6ce8]/12 dark:text-[#b8a5ff] dark:border-[#8b6ce8]'
					: collapsed
						? 'text-muted-foreground hover:bg-[#573C96]/10 hover:text-primary'
						: 'text-muted-foreground border-transparent hover:bg-[#573C96]/8 hover:text-primary'}"
			>
				<item.icon class="h-4.5 w-4.5 shrink-0" />
				{#if !collapsed}
					<span class="truncate">{item.label}</span>
				{/if}
			</a>
		{/each}
	</nav>

	<!-- Sidebar Footer -->
	<div class="border-t border-border p-3 space-y-2">
		{#if !collapsed && user}
			<div class="flex items-center gap-2.5 px-1.5 py-1">
				<div class="h-8 w-8 rounded-full bg-primary/15 text-primary flex items-center justify-center font-bold text-xs shrink-0 border border-primary/15">
					{userInitials}
				</div>
				<div class="min-w-0 flex-1">
					<div class="text-xs font-semibold text-foreground truncate">{user.name}</div>
					<div class="text-[10px] text-muted-foreground truncate">{user.role}</div>
				</div>
			</div>
		{/if}

		<button
			type="button"
			onclick={handleLogout}
			title={collapsed ? 'Sign out' : undefined}
			class="w-full flex items-center rounded-xl text-xs font-semibold text-muted-foreground hover:text-destructive hover:bg-destructive/10 transition-colors cursor-pointer {collapsed
				? 'justify-center h-9'
				: 'gap-2.5 px-3 py-2'}"
		>
			<LogOut class="h-4 w-4 shrink-0" />
			{#if !collapsed}
				<span>Sign out</span>
			{/if}
		</button>
	</div>
</aside>
