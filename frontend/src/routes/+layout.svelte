<script lang="ts">
	import '../app.css';
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import { page } from '$app/stores';
	import { clearAuth, getStoredUser, getToken, type ApplicatorUser } from '$lib/api';
	import TexasLogo from '$lib/components/TexasLogo.svelte';
	import { LogOut } from 'lucide-svelte';

	let { children } = $props();
	let user = $state<ApplicatorUser | null>(null);

	const isLoginRoute = $derived($page.url.pathname.startsWith('/login'));

	onMount(() => {
		user = getStoredUser();
		if (!isLoginRoute && !getToken()) {
			goto('/login');
		}
	});

	$effect(() => {
		const path = $page.url.pathname;
		if (!path.startsWith('/login')) {
			user = getStoredUser();
		}
	});

	function handleLogout() {
		clearAuth();
		user = null;
		goto('/login');
	}
</script>

{#if isLoginRoute}
	{@render children()}
{:else}
	<div class="min-h-screen flex flex-col bg-slate-50 text-slate-900">
		<header class="bg-white border-b-2 border-[#573C96] px-6 py-3 flex items-center justify-between">
			<div class="flex items-center gap-6">
				<a href="/" class="flex items-center gap-3 text-slate-900 hover:text-[#573C96] transition-colors">
					<TexasLogo height={30} />
					<div>
						<div class="font-semibold text-base leading-tight text-[#573C96]">External Applicator Portal</div>
						<div class="text-xs text-slate-600">Bahrain eVisa & Saudi VFS workspace</div>
					</div>
				</a>

				<nav class="hidden sm:flex items-center gap-1 text-sm font-medium">
					<a
						href="/"
						class="px-3 py-1.5 rounded-md transition-colors {$page.url.pathname === '/' || $page.url.pathname.startsWith('/applications')
							? 'bg-[#573C96]/10 text-[#573C96]'
							: 'text-slate-600 hover:text-[#573C96] hover:bg-slate-50'}"
					>
						Applications
					</a>
					<a
						href="/print-pending"
						class="px-3 py-1.5 rounded-md transition-colors {$page.url.pathname.startsWith('/print-pending')
							? 'bg-[#573C96]/10 text-[#573C96]'
							: 'text-slate-600 hover:text-[#573C96] hover:bg-slate-50'}"
					>
						Print Pending Visas
					</a>
					<a
						href="/presets"
						class="px-3 py-1.5 rounded-md transition-colors {$page.url.pathname.startsWith('/presets')
							? 'bg-[#573C96]/10 text-[#573C96]'
							: 'text-slate-600 hover:text-[#573C96] hover:bg-slate-50'}"
					>
						Presets
					</a>
					<a
						href="/cards"
						class="px-3 py-1.5 rounded-md transition-colors {$page.url.pathname.startsWith('/cards')
							? 'bg-[#573C96]/10 text-[#573C96]'
							: 'text-slate-600 hover:text-[#573C96] hover:bg-slate-50'}"
					>
						Corporate Cards
					</a>
				</nav>
			</div>

			<div class="flex items-center gap-4">
				{#if user}
					<div class="text-right hidden md:block">
						<div class="text-sm font-medium text-slate-900">{user.name}</div>
						<div class="text-xs text-slate-600">{user.role}</div>
					</div>
				{/if}

				<button
					type="button"
					onclick={handleLogout}
					class="inline-flex items-center gap-1.5 text-sm font-medium text-slate-700 hover:text-slate-900 px-3 py-1.5 rounded-md border border-slate-300 bg-white hover:bg-slate-50 transition-colors cursor-pointer"
				>
					<LogOut class="w-4 h-4" />
					Sign out
				</button>
			</div>
		</header>

		<main class="flex-1">
			{@render children()}
		</main>
	</div>
{/if}
