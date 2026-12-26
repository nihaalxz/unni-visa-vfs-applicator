<script lang="ts">
	import { goto } from '$app/navigation';
	import { api, saveAuth } from '$lib/api';
	import TexasLogo from '$lib/components/TexasLogo.svelte';
	import { Eye, EyeOff, Loader2, Lock } from 'lucide-svelte';

	let email = $state('');
	let password = $state('');
	let showPassword = $state(false);
	let loading = $state(false);
	let errorMsg = $state('');

	async function handleSubmit(e: SubmitEvent) {
		e.preventDefault();
		if (!email || !password) return;
		errorMsg = '';
		loading = true;
		try {
			const res = await api.login(email.trim(), password);
			saveAuth(res.accessToken, res.user);
			goto('/');
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to sign in.';
		} finally {
			loading = false;
		}
	}
</script>

<svelte:head>
	<title>Applicator Portal — Sign In</title>
</svelte:head>

<div class="min-h-[100dvh] w-full flex flex-col items-center justify-center bg-muted/30 overflow-y-auto px-4 py-8">
	<div class="w-full max-w-[440px] bg-card border border-border rounded-3xl p-8 md:p-10 shadow-lg flex flex-col">
		<!-- Logo & Lock Accent -->
		<div class="flex flex-col items-center gap-3">
			<TexasLogo height={34} />
			<div class="w-12 h-12 bg-primary/10 rounded-full flex items-center justify-center mt-1">
				<Lock class="w-5 h-5 text-primary" />
			</div>
		</div>

		<!-- Title and Brand -->
		<h1 class="text-2xl font-bold text-foreground text-center mt-4 leading-tight">
			Texas Applicator Portal
		</h1>

		{#if errorMsg}
			<div
				class="mt-5 p-3 rounded-xl bg-destructive/10 border border-destructive/20 text-destructive text-xs font-semibold leading-relaxed"
				role="alert"
			>
				{errorMsg}
			</div>
		{/if}

		<form onsubmit={handleSubmit} class="mt-6 space-y-5">
			<div class="space-y-1.5">
				<label for="email" class="block text-xs font-bold text-muted-foreground">
					Email Address
				</label>
				<input
					id="email"
					type="email"
					autocomplete="email"
					placeholder="name@company.com"
					required
					bind:value={email}
					class="w-full border border-input rounded-xl px-4 py-3 text-sm text-foreground placeholder-muted-foreground focus:outline-none focus:border-primary focus:ring-2 focus:ring-primary/20 bg-background transition-all font-medium"
				/>
			</div>

			<div class="space-y-1.5">
				<label for="password" class="block text-xs font-bold text-muted-foreground">
					Password
				</label>
				<div class="relative">
					<input
						id="password"
						type={showPassword ? 'text' : 'password'}
						autocomplete="current-password"
						placeholder="Enter password"
						required
						bind:value={password}
						class="w-full border border-input rounded-xl px-4 py-3 pr-12 text-sm text-foreground placeholder-muted-foreground focus:outline-none focus:border-primary focus:ring-2 focus:ring-primary/20 bg-background transition-all font-medium"
					/>
					<button
						type="button"
						onclick={() => (showPassword = !showPassword)}
						aria-label={showPassword ? 'Hide password' : 'Show password'}
						class="absolute right-4 top-1/2 -translate-y-1/2 text-muted-foreground hover:text-foreground transition-colors cursor-pointer"
					>
						{#if showPassword}
							<EyeOff class="h-4.5 w-4.5" />
						{:else}
							<Eye class="h-4.5 w-4.5" />
						{/if}
					</button>
				</div>
			</div>

			<button
				type="submit"
				disabled={loading}
				class="w-full flex items-center justify-center gap-2 bg-primary hover:bg-primary/90 text-primary-foreground font-semibold py-3.5 px-6 rounded-xl text-sm transition-all duration-200 shadow-md disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer"
			>
				{#if loading}
					<Loader2 class="h-4 w-4 animate-spin" />
					<span>Signing in...</span>
				{:else}
					<Lock class="h-4 w-4" />
					<span>Sign in</span>
				{/if}
			</button>
		</form>
	</div>
</div>
