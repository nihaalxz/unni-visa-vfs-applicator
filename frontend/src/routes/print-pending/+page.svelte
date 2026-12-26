<script lang="ts">
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import {
		api,
		stageBadgeClass,
		stageLabel,
		type PrintPendingVisaItem,
		type PrintPendingVisaListResponse
	} from '$lib/api';
	import PageHeader from '$lib/components/PageHeader.svelte';
	import KpiCard from '$lib/components/KpiCard.svelte';
	import {
		AlertTriangle,
		ArrowRight,
		CheckCircle2,
		CreditCard,
		FileText,
		MonitorPlay,
		Printer,
		RefreshCw,
		Search
	} from 'lucide-svelte';

	let loading = $state(true);
	let errorMsg = $state('');
	let searchQuery = $state('');
	let data = $state<PrintPendingVisaListResponse | null>(null);
	let preparingKey = $state<string | null>(null);

	let searchTimeout: ReturnType<typeof setTimeout> | null = null;

	async function loadQueue() {
		loading = true;
		errorMsg = '';
		try {
			data = await api.listPrintPendingVisas(searchQuery.trim() || undefined);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to load Print Pending Visas.';
		} finally {
			loading = false;
		}
	}

	function handleSearchInput(val: string) {
		searchQuery = val;
		if (searchTimeout) clearTimeout(searchTimeout);
		searchTimeout = setTimeout(() => {
			void loadQueue();
		}, 350);
	}

	async function handlePayAndPrint(item: PrintPendingVisaItem) {
		const rowKey = `${item.visaApplicationId}:${item.applicantId}`;
		preparingKey = rowKey;
		errorMsg = '';
		try {
			const draft = await api.preparePrintPendingDraft(item.visaApplicationId, item.applicantId);
			await goto(`/applications/${draft.id}?autostart=1`);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to prepare Pay & Print session.';
		} finally {
			preparingKey = null;
		}
	}

	function isReadyForPayPrint(item: PrintPendingVisaItem): boolean {
		return Boolean(
			item.passportNo?.trim() &&
				item.nationality?.trim() &&
				item.dateOfBirth?.trim() &&
				item.govtFeeReference?.trim()
		);
	}

	function rowKeyOf(item: PrintPendingVisaItem): string {
		return `${item.visaApplicationId}:${item.applicantId}`;
	}

	function formatDate(iso?: string | null): string {
		if (!iso) return '—';
		const d = new Date(iso);
		if (Number.isNaN(d.getTime())) return iso;
		return d.toLocaleDateString(undefined, {
			year: 'numeric',
			month: 'short',
			day: 'numeric'
		});
	}

	onMount(() => {
		void loadQueue();
	});
</script>

<div class="max-w-7xl mx-auto space-y-6">
	<PageHeader title="Print Pending Visas">
		<button
			type="button"
			onclick={() => void loadQueue()}
			disabled={loading}
			class="inline-flex items-center gap-2 rounded-lg border border-border bg-card px-4 py-2.5 text-sm font-medium text-foreground hover:bg-muted transition-colors disabled:opacity-60 cursor-pointer"
		>
			<RefreshCw class="w-4 h-4 {loading ? 'animate-spin' : ''}" />
			Refresh Queue
		</button>
	</PageHeader>

	<!-- Summary KPI Strip -->
	<div class="grid grid-cols-1 sm:grid-cols-3 gap-4">
		<KpiCard
			title="Approved Awaiting Print"
			value={data?.totalCount ?? 0}
			tone="violet"
		>
			{#snippet icon()}<Printer class="w-5 h-5" />{/snippet}
		</KpiCard>

		<KpiCard
			title="Ready to Autofill"
			value={Math.max(0, (data?.totalCount ?? 0) - (data?.missingGovtDataCount ?? 0))}
			tone="emerald"
		>
			{#snippet icon()}<CheckCircle2 class="w-5 h-5" />{/snippet}
		</KpiCard>

		<KpiCard
			title="Missing Govt Ref / Data"
			value={data?.missingGovtDataCount ?? 0}
			tone="amber"
		>
			{#snippet icon()}<AlertTriangle class="w-5 h-5" />{/snippet}
		</KpiCard>
	</div>

	<!-- Search Bar -->
	<div class="bg-card border border-border rounded-xl p-4">
		<div class="relative max-w-lg">
			<Search class="w-4 h-4 text-muted-foreground absolute left-3 top-1/2 -translate-y-1/2" />
			<input
				type="text"
				placeholder="Search Document No., Applicant, Passport No., Govt Ref, or Head..."
				value={searchQuery}
				oninput={(e) => handleSearchInput(e.currentTarget.value)}
				class="w-full rounded-lg border border-input bg-background pl-9 pr-3 py-2 text-sm text-foreground placeholder-muted-foreground focus:outline-none focus:border-primary focus:ring-2 focus:ring-primary/15"
			/>
		</div>
	</div>

	{#if errorMsg}
		<div class="rounded-xl border border-destructive/30 bg-destructive/10 px-4 py-3 text-sm text-destructive">
			{errorMsg}
		</div>
	{/if}

	{#if data && (!data.salesPortalConfigured || !data.salesPortalReachable)}
		<div class="rounded-xl border border-amber-300 dark:border-amber-700/60 bg-amber-50 dark:bg-amber-950/40 px-4 py-3 text-sm text-amber-900 dark:text-amber-200 flex items-center gap-2">
			<AlertTriangle class="w-4 h-4 shrink-0 text-amber-700 dark:text-amber-400" />
			<span>{data.notice || 'Unable to connect to Sales Portal to retrieve Approved Bahrain visas.'}</span>
		</div>
	{/if}

	<div class="bg-card border border-border rounded-xl overflow-hidden shadow-xs">
		{#if loading && !data}
			<div class="p-10 text-center text-sm text-muted-foreground">Loading Approved Bahrain visas...</div>
		{:else if !data || data.items.length === 0}
			<div class="p-12 text-center space-y-2">
				<FileText class="w-8 h-8 text-muted-foreground mx-auto" />
				<div class="text-base font-semibold text-foreground">No Approved Bahrain visas pending print</div>
				<p class="text-sm text-muted-foreground max-w-md mx-auto">
					Once a Bahrain visa reaches <span class="font-medium text-foreground">Approved</span> status, it will appear here for live eVisa payment and printing.
				</p>
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left border-collapse">
					<thead>
						<tr class="border-b border-border bg-muted/50 text-xs font-semibold text-muted-foreground uppercase tracking-wider">
							<th class="py-3 px-4">Booking / Package</th>
							<th class="py-3 px-4">Applicant</th>
							<th class="py-3 px-4">Passport / Nationality / DOB</th>
							<th class="py-3 px-4">Govt Ref No.</th>
							<th class="py-3 px-4">Head / Salesman</th>
							<th class="py-3 px-4">Studio Status</th>
							<th class="py-3 px-4 text-right">Action</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-border text-sm">
						{#each data.items as item (`${item.visaApplicationId}:${item.applicantId}`)}
							<tr class="hover:bg-muted/30 transition-colors">
								<td class="py-3.5 px-4">
									<div class="font-mono text-xs font-semibold text-foreground">{item.documentNumber}</div>
									<div class="text-xs text-muted-foreground mt-0.5">{item.visaPackName || 'Bahrain eVisa'}</div>
									{#if item.createdAtUtc}
										<div class="text-[11px] text-muted-foreground mt-0.5">{formatDate(item.createdAtUtc)}</div>
									{/if}
								</td>

								<td class="py-3.5 px-4 font-medium text-foreground">
									{item.applicantFullName}
								</td>

								<td class="py-3.5 px-4 text-xs text-muted-foreground space-y-0.5">
									<div class="font-mono font-semibold text-foreground">
										{item.passportNo || 'Missing Passport'}
									</div>
									<div>
										{item.nationality || 'Missing Nationality'} · DOB: {item.dateOfBirth || 'Missing'}
									</div>
								</td>

								<td class="py-3.5 px-4">
									{#if item.govtFeeReference}
										<span class="font-mono text-xs font-semibold text-foreground bg-muted border border-border px-2 py-0.5 rounded">
											{item.govtFeeReference}
										</span>
									{:else}
										<span class="inline-flex items-center gap-1 text-xs font-medium text-amber-800 dark:text-amber-300 bg-amber-50 dark:bg-amber-950/50 border border-amber-200 dark:border-amber-800 px-2 py-0.5 rounded">
											<AlertTriangle class="w-3 h-3" />
											Missing Govt Ref
										</span>
									{/if}
								</td>

								<td class="py-3.5 px-4 text-xs">
									<div class="font-medium text-foreground">{item.headName}</div>
									<div class="text-muted-foreground">
										{item.salesmanName} · <span class="capitalize">{item.paymentStatus}</span>
									</div>
								</td>

								<td class="py-3.5 px-4">
									{#if item.existingDraftStage}
										<div class="flex items-center gap-1.5">
											<span class="inline-flex items-center px-2 py-0.5 rounded-full text-[11px] font-medium border {stageBadgeClass(item.existingDraftStage)}">
												{stageLabel(item.existingDraftStage)}
											</span>
											{#if item.hasActiveBrowserSession}
												<span class="inline-flex items-center gap-1 text-[11px] font-medium text-sky-600 dark:text-sky-400">
													<MonitorPlay class="w-3 h-3" />
													Live
												</span>
											{/if}
										</div>
									{:else}
										<span class="text-xs text-muted-foreground">—</span>
									{/if}
								</td>

								<td class="py-3.5 px-4 text-right whitespace-nowrap">
									<button
										type="button"
										disabled={preparingKey !== null}
										onclick={() => void handlePayAndPrint(item)}
										class="inline-flex items-center gap-1.5 rounded-lg px-3.5 py-2 text-xs font-semibold transition-colors cursor-pointer disabled:opacity-60 {isReadyForPayPrint(item)
											? 'bg-primary text-primary-foreground hover:bg-primary/90'
											: 'border border-amber-300 dark:border-amber-700 bg-amber-50 dark:bg-amber-950/50 text-amber-900 dark:text-amber-200 hover:bg-amber-100'}"
									>
										<CreditCard class="w-3.5 h-3.5" />
										<span>
											{preparingKey === rowKeyOf(item)
												? 'Opening Studio...'
												: item.existingDraftId
													? 'Resume Pay & Print'
													: 'Pay & Print Visa'}
										</span>
										<ArrowRight class="w-3.5 h-3.5" />
									</button>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
		{/if}
	</div>
</div>
