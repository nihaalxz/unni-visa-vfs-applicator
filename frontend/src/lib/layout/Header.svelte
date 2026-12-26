<script lang="ts">
	import { onMount } from 'svelte';
	import { page } from '$app/stores';
	import { goto } from '$app/navigation';
	import { clearAuth, getStoredUser, type ApplicatorUser } from '$lib/api';
	import Breadcrumbs from './Breadcrumbs.svelte';
	import TexasLogo from '$lib/components/TexasLogo.svelte';
	import { Sun, Moon, LogOut } from 'lucide-svelte';

	let isDark = $state(false);
	let user = $state<ApplicatorUser | null>(null);

	onMount(() => {
		isDark = document.documentElement.classList.contains('dark');
		user = getStoredUser();
	});

	$effect(() => {
		const path = $page.url.pathname;
		if (!path.startsWith('/login')) {
			user = getStoredUser();
		}
	});

	function toggleTheme() {
		isDark = !isDark;
		if (isDark) {
			document.documentElement.classList.add('dark');
			localStorage.setItem('theme', 'dark');
		} else {
			document.documentElement.classList.remove('dark');
			localStorage.setItem('theme', 'light');
		}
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

<header class="flex items-center justify-between px-4 sm:px-6 h-16 border-b border-border bg-card sticky top-0 z-30 shrink-0 select-none">
	<div class="flex items-center gap-4 min-w-0">
		<!-- Mobile branding -->
		<a href="/" class="flex items-center gap-2 lg:hidden shrink-0">
			<TexasLogo height={24} />
			<div class="flex flex-col">
				<span class="font-bold text-xs leading-none text-foreground">Texas Travels</span>
				<span class="text-[9px] uppercase tracking-wider font-semibold text-primary leading-none mt-0.5">
					Applicator Portal
				</span>
			</div>
		</a>

		<!-- Desktop Breadcrumbs -->
		<div class="hidden lg:block min-w-0">
			<Breadcrumbs />
		</div>
	</div>

	<div class="flex items-center gap-2.5 sm:gap-3">
		<button
			type="button"
			onclick={toggleTheme}
			aria-label="Toggle theme mode"
			title={isDark ? 'Switch to light mode' : 'Switch to dark mode'}
			class="inline-flex items-center justify-center h-9 w-9 rounded-lg text-muted-foreground hover:text-foreground hover:bg-muted transition-colors cursor-pointer"
		>
			{#if isDark}
				<Sun class="h-4.5 w-4.5" />
			{:else}
				<Moon class="h-4.5 w-4.5" />
			{/if}
		</button>

		<div class="h-6 w-[1px] bg-border"></div>

		{#if user}
			<div class="flex items-center gap-2">
				<div class="hidden sm:flex flex-col text-right">
					<span class="text-xs font-semibold leading-none text-foreground">{user.name}</span>
					<span class="text-[10px] text-muted-foreground mt-0.5">{user.role}</span>
				</div>
				<div class="h-8 w-8 rounded-full bg-primary/15 text-primary flex items-center justify-center font-bold text-xs shrink-0 border border-primary/15">
					{userInitials}
				</div>
			</div>
		{/if}

		<button
			type="button"
			onclick={handleLogout}
			aria-label="Sign out"
			title="Sign out"
			class="inline-flex lg:hidden items-center justify-center h-9 w-9 rounded-lg text-muted-foreground hover:text-destructive hover:bg-destructive/10 transition-colors cursor-pointer"
		>
			<LogOut class="h-4.5 w-4.5" />
		</button>
	</div>
</header>
