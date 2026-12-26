<script lang="ts">
	import { onMount } from 'svelte';
	import { api, getStoredUser, type ApplicatorUser, type PaymentCardSummary } from '$lib/api';
	import { Plus, Star, Ban, Pencil, ArrowLeft, CheckCircle2, CreditCard, ShieldCheck } from 'lucide-svelte';

	let currentUser = $state<ApplicatorUser | null>(null);
	const isAdmin = $derived(currentUser?.role === 'Admin');

	let cards = $state<PaymentCardSummary[]>([]);
	let includeInactive = $state(false);
	let loading = $state(true);
	let busy = $state(false);
	let errorMsg = $state('');
	let successMsg = $state('');

	let editingId = $state<number | null>(null);
	let showForm = $state(false);

	let label = $state('');
	let cardholderName = $state('');
	let cardNumber = $state('');
	let expiryMonth = $state('');
	let expiryYear = $state('');
	let isDefault = $state(false);

	async function loadCards() {
		loading = true;
		errorMsg = '';
		try {
			cards = await api.listPaymentCards(isAdmin && includeInactive);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to load corporate cards.';
		} finally {
			loading = false;
		}
	}

	function openCreate() {
		editingId = null;
		label = '';
		cardholderName = '';
		cardNumber = '';
		expiryMonth = '';
		expiryYear = '';
		isDefault = cards.length === 0;
		showForm = true;
	}

	function openEdit(card: PaymentCardSummary) {
		editingId = card.id;
		label = card.label;
		cardholderName = card.cardholderName;
		cardNumber = '';
		expiryMonth = card.expiryMonth;
		expiryYear = card.expiryYear;
		isDefault = card.isDefault;
		showForm = true;
	}

	async function handleSave(e: SubmitEvent) {
		e.preventDefault();
		if (!isAdmin) return;
		busy = true;
		errorMsg = '';
		successMsg = '';
		try {
			if (editingId) {
				await api.updatePaymentCard(editingId, {
					label: label.trim(),
					cardholderName: cardholderName.trim(),
					cardNumber: cardNumber.trim() || null,
					expiryMonth: expiryMonth.trim(),
					expiryYear: expiryYear.trim(),
					isDefault
				});
				successMsg = 'Corporate card profile updated.';
			} else {
				await api.createPaymentCard({
					label: label.trim(),
					cardholderName: cardholderName.trim(),
					cardNumber: cardNumber.trim(),
					expiryMonth: expiryMonth.trim(),
					expiryYear: expiryYear.trim(),
					isDefault
				});
				successMsg = 'Corporate card saved securely (PAN encrypted, CVV not stored).';
			}
			cardNumber = '';
			showForm = false;
			await loadCards();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to save corporate card.';
		} finally {
			busy = false;
		}
	}

	async function handleSetDefault(card: PaymentCardSummary) {
		if (!isAdmin) return;
		busy = true;
		errorMsg = '';
		try {
			await api.setDefaultPaymentCard(card.id);
			successMsg = `'${card.label}' is now the default corporate card.`;
			await loadCards();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to set default card.';
		} finally {
			busy = false;
		}
	}

	async function handleDeactivate(card: PaymentCardSummary) {
		if (!isAdmin) return;
		busy = true;
		errorMsg = '';
		try {
			await api.deactivatePaymentCard(card.id);
			successMsg = `Deactivated '${card.label}'.`;
			await loadCards();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to deactivate card.';
		} finally {
			busy = false;
		}
	}

	onMount(() => {
		currentUser = getStoredUser();
		loadCards();
	});
</script>

<div class="max-w-5xl mx-auto px-4 sm:px-6 py-8">
	<div class="flex flex-wrap items-center justify-between gap-4 mb-6">
		<div>
			<a href="/" class="inline-flex items-center gap-1.5 text-sm text-slate-600 hover:text-[#573C96] mb-1">
				<ArrowLeft class="w-4 h-4" />
				Back to Applications
			</a>
			<h1 class="text-2xl font-bold text-slate-900">Predefined Corporate Cards</h1>
			<p class="text-sm text-slate-600 mt-1">
				Autofill Cardholder Name, Card Number, and Expiry (MM/YY) in the live payment screen. Security code (CVV) and Pay confirmation stay manual.
			</p>
		</div>

		{#if isAdmin}
			<button
				type="button"
				onclick={openCreate}
				class="inline-flex items-center gap-2 rounded-md bg-[#573C96] px-4 py-2 text-sm font-semibold text-white hover:bg-[#493180] cursor-pointer"
			>
				<Plus class="w-4 h-4" />
				Add Corporate Card
			</button>
		{/if}
	</div>

	<div class="mb-5 rounded-md border border-indigo-200 bg-indigo-50 px-4 py-3 text-xs text-indigo-950 flex items-start gap-2.5">
		<ShieldCheck class="w-4 h-4 text-[#573C96] shrink-0 mt-0.5" />
		<div>
			<strong>Security Policy:</strong> Card numbers are encrypted at rest (AES-256-GCM) and always returned masked to the browser. Security Codes (CVV/CVC) are never stored, logged, or auto-submitted.
			{#if !isAdmin && currentUser}
				<span class="block mt-1 text-indigo-900">Only Administrators can add, edit, or deactivate corporate cards. You can apply active cards from any live browser toolbar.</span>
			{/if}
		</div>
	</div>

	{#if errorMsg}
		<div class="mb-4 rounded-md border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-800">{errorMsg}</div>
	{/if}
	{#if successMsg}
		<div class="mb-4 rounded-md border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-800 flex items-center gap-2">
			<CheckCircle2 class="w-4 h-4 shrink-0" />
			{successMsg}
		</div>
	{/if}

	{#if showForm && isAdmin}
		<form onsubmit={handleSave} class="mb-8 rounded-lg border border-slate-200 bg-white p-6 space-y-4">
			<div class="flex items-center justify-between border-b border-slate-100 pb-3">
				<h2 class="text-base font-semibold text-slate-900">
					{editingId ? 'Edit Corporate Card Profile' : 'New Corporate Card Profile'}
				</h2>
				<button
					type="button"
					onclick={() => {
						showForm = false;
						cardNumber = '';
					}}
					class="text-xs font-medium text-slate-600 hover:text-slate-900 cursor-pointer"
				>
					Cancel
				</button>
			</div>

			<div class="grid grid-cols-1 md:grid-cols-2 gap-4">
				<div>
					<label class="block text-xs font-medium text-slate-700 mb-1" for="card-label">Profile Label *</label>
					<input
						id="card-label"
						type="text"
						required
						maxlength="100"
						bind:value={label}
						placeholder="e.g. CrediMax Corporate Visa"
						class="w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-[#573C96] focus:outline-none"
					/>
				</div>

				<div>
					<label class="block text-xs font-medium text-slate-700 mb-1" for="card-holder">Cardholder Name (exact) *</label>
					<input
						id="card-holder"
						type="text"
						required
						maxlength="120"
						bind:value={cardholderName}
						placeholder="e.g. TEXAS TRAVELS WLL"
						class="w-full rounded-md border border-slate-300 px-3 py-2 text-sm focus:border-[#573C96] focus:outline-none"
					/>
				</div>

				<div>
					<label class="block text-xs font-medium text-slate-700 mb-1" for="card-pan">
						Card Number {editingId ? '(leave blank to keep saved number)' : '*'}
					</label>
					<input
						id="card-pan"
						type="password"
						inputmode="numeric"
						autocomplete="off"
						required={!editingId}
						maxlength="24"
						bind:value={cardNumber}
						placeholder={editingId ? 'Leave blank to keep existing card number' : '16-digit card number'}
						class="w-full rounded-md border border-slate-300 px-3 py-2 text-sm font-mono focus:border-[#573C96] focus:outline-none"
					/>
				</div>

				<div class="grid grid-cols-2 gap-3">
					<div>
						<label class="block text-xs font-medium text-slate-700 mb-1" for="card-exp-mm">Expiry Month (MM) *</label>
						<input
							id="card-exp-mm"
							type="text"
							inputmode="numeric"
							autocomplete="off"
							required
							maxlength="2"
							bind:value={expiryMonth}
							placeholder="08"
							class="w-full rounded-md border border-slate-300 px-3 py-2 text-sm font-mono focus:border-[#573C96] focus:outline-none"
						/>
					</div>
					<div>
						<label class="block text-xs font-medium text-slate-700 mb-1" for="card-exp-yy">Expiry Year (YY) *</label>
						<input
							id="card-exp-yy"
							type="text"
							inputmode="numeric"
							autocomplete="off"
							required
							maxlength="4"
							bind:value={expiryYear}
							placeholder="29"
							class="w-full rounded-md border border-slate-300 px-3 py-2 text-sm font-mono focus:border-[#573C96] focus:outline-none"
						/>
					</div>
				</div>
			</div>

			<div class="pt-1">
				<label class="inline-flex items-center gap-2 text-sm text-slate-700 cursor-pointer">
					<input type="checkbox" bind:checked={isDefault} class="rounded border-slate-300 text-[#573C96]" />
					Set as default card for live browser payment autofill
				</label>
			</div>

			<div class="flex justify-end gap-2 pt-2">
				<button
					type="button"
					onclick={() => {
						showForm = false;
						cardNumber = '';
					}}
					class="rounded-md border border-slate-300 bg-white px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
				>
					Cancel
				</button>
				<button
					type="submit"
					disabled={busy}
					class="rounded-md bg-[#573C96] px-5 py-2 text-sm font-semibold text-white hover:bg-[#493180] disabled:opacity-60 cursor-pointer"
				>
					{busy ? 'Saving...' : editingId ? 'Update Card' : 'Save Encrypted Card'}
				</button>
			</div>
		</form>
	{/if}

	<div class="flex flex-wrap items-center justify-between gap-3 mb-4">
		<div class="text-xs text-slate-600">
			Showing {cards.length} {cards.length === 1 ? 'card profile' : 'card profiles'}
		</div>

		{#if isAdmin}
			<label class="inline-flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
				<input type="checkbox" bind:checked={includeInactive} onchange={loadCards} class="rounded border-slate-300" />
				Show inactive cards
			</label>
		{/if}
	</div>

	{#if loading}
		<div class="rounded-lg border border-slate-200 bg-white p-8 text-center text-sm text-slate-500">
			Loading corporate cards...
		</div>
	{:else if cards.length === 0}
		<div class="rounded-lg border border-dashed border-slate-300 bg-white p-10 text-center">
			<CreditCard class="w-8 h-8 text-slate-400 mx-auto mb-2" />
			<p class="text-sm font-medium text-slate-700">No corporate cards saved yet.</p>
			<p class="text-xs text-slate-500 mt-1">
				{isAdmin
					? 'Add a predefined corporate card to autofill Cardholder Name, Card Number, and Expiry MM/YY during payment.'
					: 'Ask an Administrator to add a corporate card profile.'}
			</p>
		</div>
	{:else}
		<div class="space-y-3">
			{#each cards as card (card.id)}
				<div class="rounded-lg border border-slate-200 bg-white p-4 flex flex-wrap items-center justify-between gap-4 {!card.isActive ? 'opacity-60' : ''}">
					<div class="min-w-[240px] flex-1">
						<div class="flex flex-wrap items-center gap-2">
							<span class="font-semibold text-slate-900">{card.label}</span>
							<span class="inline-flex items-center rounded bg-slate-100 px-2 py-0.5 text-[11px] font-medium text-slate-700">
								{card.cardBrand}
							</span>
							{#if card.isDefault}
								<span class="inline-flex items-center gap-1 rounded bg-amber-50 border border-amber-200 px-2 py-0.5 text-[11px] font-medium text-amber-800">
									<Star class="w-3 h-3 fill-amber-500 text-amber-500" /> Default
								</span>
							{/if}
							{#if !card.isActive}
								<span class="inline-flex items-center rounded bg-rose-50 border border-rose-200 px-2 py-0.5 text-[11px] font-medium text-rose-700">
									Inactive
								</span>
							{/if}
						</div>

						<div class="mt-1.5 text-xs text-slate-600 flex flex-wrap gap-x-4 gap-y-1">
							<span class="font-mono text-slate-900 font-medium">{card.maskedCardNumber}</span>
							<span>Holder: <strong class="text-slate-800">{card.cardholderName}</strong></span>
							<span>Expiry: <strong class="text-slate-800">{card.expiryMonth}/{card.expiryYear}</strong></span>
						</div>
					</div>

					{#if isAdmin && card.isActive}
						<div class="flex flex-wrap items-center gap-1.5">
							{#if !card.isDefault}
								<button
									type="button"
									disabled={busy}
									onclick={() => handleSetDefault(card)}
									class="inline-flex items-center gap-1 rounded border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
								>
									<Star class="w-3.5 h-3.5" /> Set Default
								</button>
							{/if}
							<button
								type="button"
								disabled={busy}
								onclick={() => openEdit(card)}
								class="inline-flex items-center gap-1 rounded border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
							>
								<Pencil class="w-3.5 h-3.5" /> Edit
							</button>
							<button
								type="button"
								disabled={busy}
								onclick={() => handleDeactivate(card)}
								class="inline-flex items-center gap-1 rounded border border-rose-200 bg-white px-2.5 py-1.5 text-xs font-medium text-rose-700 hover:bg-rose-50 cursor-pointer"
							>
								<Ban class="w-3.5 h-3.5" /> Deactivate
							</button>
						</div>
					{/if}
				</div>
			{/each}
		</div>
	{/if}
</div>
