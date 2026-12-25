<script lang="ts">
	import { goto } from '$app/navigation';
	import { api, saveAuth } from '$lib/api';
	import TexasLogo from '$lib/components/TexasLogo.svelte';
	import { Lock } from 'lucide-svelte';

	let email = $state('operator@texasapplicator.local');
	let password = $state('Operator@12345');
	let loading = $state(false);
	let errorMsg = $state('');

	async function handleSubmit(e: SubmitEvent) {
		e.preventDefault();
		errorMsg = '';
		loading = true;
		try {
			const res = await api.login(email, password);
			saveAuth(res.accessToken, res.user);
			goto('/');
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to sign in.';
		} finally {
			loading = false;
		}
	}
</script>

<div class="min-h-screen flex items-center justify-center bg-[#F7F6FA] px-4 py-12">
	<div class="w-full max-w-md bg-white border border-slate-200 border-t-4 border-t-[#573C96] rounded-xl p-8 shadow-sm">
		<div class="flex flex-col items-start gap-3 mb-6">
			<TexasLogo height={36} />
			<div>
				<h1 class="text-xl font-semibold text-[#573C96]">External Applicator Portal</h1>
				<p class="text-sm text-slate-600">Sign in to prepare and monitor applications</p>
			</div>
		</div>

		{#if errorMsg}
			<div class="mb-4 rounded-lg border border-rose-200 bg-rose-50 px-3.5 py-2.5 text-sm text-rose-700">
				{errorMsg}
			</div>
		{/if}

		<form onsubmit={handleSubmit} class="space-y-4">
			<div>
				<label for="email" class="block text-sm font-medium text-slate-700 mb-1">Email address</label>
				<input
					id="email"
					type="email"
					required
					bind:value={email}
					class="w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2.5 text-sm text-slate-900 focus:border-sky-600 focus:outline-none"
				/>
			</div>

			<div>
				<label for="password" class="block text-sm font-medium text-slate-700 mb-1">Password</label>
				<input
					id="password"
					type="password"
					required
					bind:value={password}
					class="w-full rounded-lg border border-slate-300 bg-white px-3.5 py-2.5 text-sm text-slate-900 focus:border-sky-600 focus:outline-none"
				/>
			</div>

			<button
				type="submit"
				disabled={loading}
				class="w-full inline-flex items-center justify-center gap-2 rounded-lg bg-[#573C96] px-4 py-2.5 text-sm font-semibold text-white hover:bg-[#452E7A] disabled:opacity-60 transition-colors cursor-pointer"
			>
				<Lock class="w-4 h-4" />
				{loading ? 'Signing in...' : 'Sign in'}
			</button>
		</form>

		<div class="mt-6 pt-5 border-t border-slate-200 text-xs text-slate-600 space-y-1">
			<div class="font-medium text-slate-700">Default local accounts:</div>
			<div>Operator: <span class="font-mono text-slate-900">operator@texasapplicator.local</span> / <span class="font-mono text-slate-900">Operator@12345</span></div>
			<div>Admin: <span class="font-mono text-slate-900">admin@texasapplicator.local</span> / <span class="font-mono text-slate-900">Admin@12345</span></div>
		</div>
	</div>
</div>
