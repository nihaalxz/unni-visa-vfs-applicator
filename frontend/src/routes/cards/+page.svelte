<script lang="ts">
	import { onMount } from 'svelte';
	import { api, getStoredUser, type ApplicatorUser, type PaymentCardSummary } from '$lib/api';
	import PageHeader from '$lib/components/PageHeader.svelte';
	import { Plus, Star, Ban, Pencil, CheckCircle2, CreditCard, ShieldCheck, X } from 'lucide-svelte';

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

<div class="max-w-5xl mx-auto space-y-6">
	<PageHeader title="Corporate Cards">
		{#if isAdmin}
			<button
				type="button"
				onclick={openCreate}
				class="inline-flex items-center gap-2 rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground hover:bg-primary/90 shadow-xs transition-colors cursor-pointer"
			>
				<Plus class="w-4 h-4" />
				Add Corporate Card
			</button>
		{/if}
	</PageHeader>

	{#if !isAdmin && currentUser}
		<div class="rounded-xl border border-border bg-card px-4 py-2.5 text-xs text-muted-foreground flex items-center gap-2">
			<ShieldCheck class="w-4 h-4 text-primary shrink-0" />
			<span>Read-only access. Only Administrators can add or edit corporate cards.</span>
		</div>
	{/if}

	{#if errorMsg}
		<div class="rounded-xl border border-destructive/30 bg-destructive/10 px-4 py-3 text-sm text-destructive">{errorMsg}</div>
	{/if}
	{#if successMsg}
		<div class="rounded-xl border border-emerald-200 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/50 px-4 py-3 text-sm text-emerald-800 dark:text-emerald-300 flex items-center gap-2">
			<CheckCircle2 class="w-4 h-4 shrink-0" />
			{successMsg}
		</div>
	{/if}

	{#if showForm && isAdmin}
		<form onsubmit={handleSave} class="rounded-xl border border-border bg-card p-6 space-y-4 shadow-xs">
			<div class="flex items-center justify-between border-b border-border pb-3">
				<h2 class="text-base font-semibold text-foreground">
					{editingId ? 'Edit Corporate Card Profile' : 'New Corporate Card Profile'}
				</h2>
				<button
					type="button"
					onclick={() => {
						showForm = false;
						cardNumber = '';
					}}
					class="inline-flex items-center gap-1 text-xs font-medium text-muted-foreground hover:text-foreground cursor-pointer"
				>
					<X class="w-3.5 h-3.5" />
					Cancel
				</button>
			</div>

			<div class="grid grid-cols-1 md:grid-cols-2 gap-4">
				<div>
					<label class="block text-xs font-semibold text-muted-foreground mb-1" for="card-label">Profile Label *</label>
					<input
						id="card-label"
						type="text"
						required
						maxlength="100"
						bind:value={label}
						placeholder="e.g. CrediMax Corporate Visa"
						class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground focus:border-primary focus:outline-none"
					/>
				</div>

				<div>
					<label class="block text-xs font-semibold text-muted-foreground mb-1" for="card-holder">Cardholder Name (exact) *</label>
					<input
						id="card-holder"
						type="text"
						required
						maxlength="120"
						bind:value={cardholderName}
						placeholder="e.g. TEXAS TRAVELS WLL"
						class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground focus:border-primary focus:outline-none"
					/>
				</div>

				<div>
					<label class="block text-xs font-semibold text-muted-foreground mb-1" for="card-pan">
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
						class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground font-mono focus:border-primary focus:outline-none"
					/>
				</div>

				<div class="grid grid-cols-2 gap-3">
					<div>
						<label class="block text-xs font-semibold text-muted-foreground mb-1" for="card-exp-mm">Expiry Month (MM) *</label>
						<input
							id="card-exp-mm"
							type="text"
							inputmode="numeric"
							autocomplete="off"
							required
							maxlength="2"
							bind:value={expiryMonth}
							placeholder="08"
							class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground font-mono focus:border-primary focus:outline-none"
						/>
					</div>
					<div>
						<label class="block text-xs font-semibold text-muted-foreground mb-1" for="card-exp-yy">Expiry Year (YY) *</label>
						<input
							id="card-exp-yy"
							type="text"
							inputmode="numeric"
							autocomplete="off"
							required
							maxlength="4"
							bind:value={expiryYear}
							placeholder="29"
							class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground font-mono focus:border-primary focus:outline-none"
						/>
					</div>
				</div>
			</div>

			<div class="pt-1">
				<label class="inline-flex items-center gap-2 text-sm text-muted-foreground cursor-pointer">
					<input type="checkbox" bind:checked={isDefault} class="rounded border-input text-primary" />
					Set as default card for live browser payment autofill
				</label>
			</div>

			<div class="flex justify-end gap-2 pt-2 border-t border-border">
				<button
					type="button"
					onclick={() => {
						showForm = false;
						cardNumber = '';
					}}
					class="rounded-lg border border-border bg-card px-4 py-2 text-sm font-medium text-foreground hover:bg-muted cursor-pointer"
				>
					Cancel
				</button>
				<button
					type="submit"
					disabled={busy}
					class="rounded-lg bg-primary px-5 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-60 cursor-pointer"
				>
					{busy ? 'Saving...' : editingId ? 'Update Card' : 'Save Encrypted Card'}
				</button>
			</div>
		</form>
	{/if}

	<div class="flex flex-wrap items-center justify-between gap-3">
		<div class="text-xs text-muted-foreground">
			Showing {cards.length} {cards.length === 1 ? 'card profile' : 'card profiles'}
		</div>

		{#if isAdmin}
			<label class="inline-flex items-center gap-2 text-xs text-muted-foreground cursor-pointer">
				<input type="checkbox" bind:checked={includeInactive} onchange={loadCards} class="rounded border-input" />
				Show inactive cards
			</label>
		{/if}
	</div>

	{#if loading}
		<div class="rounded-xl border border-border bg-card p-8 text-center text-sm text-muted-foreground">
			Loading corporate cards...
		</div>
	{:else if cards.length === 0}
		<div class="rounded-xl border border-dashed border-border bg-card p-10 text-center">
			<CreditCard class="w-8 h-8 text-muted-foreground mx-auto mb-2" />
			<p class="text-sm font-medium text-foreground">No corporate cards saved yet.</p>
			<p class="text-xs text-muted-foreground mt-1">
				{isAdmin
					? 'Add a predefined corporate card to autofill Cardholder Name, Card Number, and Expiry MM/YY during payment.'
					: 'Ask an Administrator to add a corporate card profile.'}
			</p>
		</div>
	{:else}
		<div class="space-y-3">
			{#each cards as card (card.id)}
				<div class="rounded-xl border border-border bg-card p-4 flex flex-wrap items-center justify-between gap-4 shadow-xs {!card.isActive ? 'opacity-60' : ''}">
					<div class="min-w-[240px] flex-1">
						<div class="flex flex-wrap items-center gap-2">
							<span class="font-semibold text-foreground">{card.label}</span>
							{#if card.isDefault}
								<span class="inline-flex items-center gap-1 rounded bg-amber-50 dark:bg-amber-950/50 border border-amber-200 dark:border-amber-800 px-2 py-0.5 text-[11px] font-medium text-amber-800 dark:text-amber-300">
									<Star class="w-3 h-3 fill-amber-500 text-amber-500" /> Default
								</span>
							{/if}
							{#if !card.isActive}
								<span class="inline-flex items-center rounded bg-destructive/10 border border-destructive/20 px-2 py-0.5 text-[11px] font-medium text-destructive">
									Inactive
								</span>
							{/if}
						</div>

						<div class="mt-1.5 text-xs text-muted-foreground flex flex-wrap gap-x-4 gap-y-1">
							<span class="font-mono text-foreground font-medium">{card.maskedCardNumber}</span>
							<span>Holder: <strong class="text-foreground">{card.cardholderName}</strong></span>
							<span>Expiry: <strong class="text-foreground">{card.expiryMonth}/{card.expiryYear}</strong></span>
						</div>
					</div>

					{#if isAdmin && card.isActive}
						<div class="flex flex-wrap items-center gap-1.5">
							{#if !card.isDefault}
								<button
									type="button"
									disabled={busy}
									onclick={() => handleSetDefault(card)}
									class="inline-flex items-center gap-1 rounded-lg border border-border bg-card px-2.5 py-1.5 text-xs font-medium text-foreground hover:bg-muted cursor-pointer"
								>
									<Star class="w-3.5 h-3.5" /> Set Default
								</button>
							{/if}
							<button
								type="button"
								disabled={busy}
								onclick={() => openEdit(card)}
								class="inline-flex items-center gap-1 rounded-lg border border-border bg-card px-2.5 py-1.5 text-xs font-medium text-foreground hover:bg-muted cursor-pointer"
							>
								<Pencil class="w-3.5 h-3.5" /> Edit
							</button>
							<button
								type="button"
								disabled={busy}
								onclick={() => handleDeactivate(card)}
								class="inline-flex items-center gap-1 rounded-lg border border-destructive/30 bg-card px-2.5 py-1.5 text-xs font-medium text-destructive hover:bg-destructive/10 cursor-pointer"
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
