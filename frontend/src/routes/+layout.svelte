<script lang="ts">
	import '../app.css';
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import { page } from '$app/stores';
	import { getToken } from '$lib/api';
	import Sidebar from '$lib/layout/Sidebar.svelte';
	import Header from '$lib/layout/Header.svelte';
	import MobileBottomNav from '$lib/layout/MobileBottomNav.svelte';

	let { children } = $props();

	const isLoginRoute = $derived($page.url.pathname.startsWith('/login'));

	onMount(() => {
		if (typeof window !== 'undefined') {
			const savedTheme = localStorage.getItem('theme');
			if (
				savedTheme === 'dark' ||
				(!savedTheme && window.matchMedia('(prefers-color-scheme: dark)').matches)
			) {
				document.documentElement.classList.add('dark');
			} else {
				document.documentElement.classList.remove('dark');
			}
		}

		if (!isLoginRoute && !getToken()) {
			goto('/login');
		}
	});
</script>

{#if isLoginRoute}
	<div class="min-h-[100dvh] bg-background text-foreground antialiased">
		{@render children()}
	</div>
{:else}
	<div class="min-h-[100dvh] h-[100dvh] bg-background text-foreground antialiased flex flex-row overflow-hidden">
		<div class="hidden lg:block h-[100dvh] sticky top-0 z-40">
			<Sidebar />
		</div>
		<div class="flex-1 flex flex-col min-w-0 h-[100dvh] overflow-hidden">
			<Header />
			<main class="flex-1 overflow-y-auto px-4 sm:px-6 pt-6 pb-24 lg:pb-8 bg-muted/30">
				{@render children()}
			</main>
		</div>
	</div>
	<MobileBottomNav />
{/if}
