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

<div class="max-w-7xl mx-auto px-6 py-8 space-y-6">
	<div class="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
		<div>
			<h1 class="text-2xl font-semibold text-slate-900 flex items-center gap-2.5">
				<Printer class="w-6 h-6 text-[#573C96]" />
				<span>Print Pending Visas</span>
			</h1>
			<p class="text-sm text-slate-600 mt-1">
				Approved Bahrain eVisas awaiting fee payment and printing via <span class="font-medium text-slate-800">evisa.gov.bh</span> (Pay For Application).
			</p>
		</div>

		<button
			type="button"
			onclick={() => void loadQueue()}
			disabled={loading}
			class="inline-flex items-center gap-2 rounded-lg border border-slate-300 bg-white px-4 py-2 text-sm font-medium text-slate-800 hover:bg-slate-50 disabled:opacity-60 cursor-pointer"
		>
			<RefreshCw class="w-4 h-4 {loading ? 'animate-spin' : ''}" />
			Refresh Queue
		</button>
	</div>

	<!-- Summary Strip -->
	<div class="grid grid-cols-1 sm:grid-cols-3 gap-4">
		<div class="bg-white border border-slate-200 rounded-xl p-4 flex items-center justify-between">
			<div>
				<div class="text-xs font-medium text-slate-500 uppercase tracking-wider">Approved Awaiting Print</div>
				<div class="text-2xl font-bold text-slate-900 mt-1">{data?.totalCount ?? 0}</div>
			</div>
			<div class="h-10 w-10 rounded-lg bg-[#573C96]/10 text-[#573C96] flex items-center justify-center">
				<Printer class="w-5 h-5" />
			</div>
		</div>

		<div class="bg-white border border-emerald-200 rounded-xl p-4 flex items-center justify-between">
			<div>
				<div class="text-xs font-medium text-emerald-700 uppercase tracking-wider">Ready to Autofill</div>
				<div class="text-2xl font-bold text-emerald-700 mt-1">
					{Math.max(0, (data?.totalCount ?? 0) - (data?.missingGovtDataCount ?? 0))}
				</div>
			</div>
			<div class="h-10 w-10 rounded-lg bg-emerald-50 text-emerald-700 flex items-center justify-center">
				<CheckCircle2 class="w-5 h-5" />
			</div>
		</div>

		<div class="bg-white border border-amber-200 rounded-xl p-4 flex items-center justify-between">
			<div>
				<div class="text-xs font-medium text-amber-800 uppercase tracking-wider">Missing Govt Ref / Data</div>
				<div class="text-2xl font-bold text-amber-800 mt-1">{data?.missingGovtDataCount ?? 0}</div>
			</div>
			<div class="h-10 w-10 rounded-lg bg-amber-50 text-amber-700 flex items-center justify-center">
				<AlertTriangle class="w-5 h-5" />
			</div>
		</div>
	</div>

	<!-- Search Bar -->
	<div class="bg-white border border-slate-200 rounded-xl p-4">
		<div class="relative max-w-lg">
			<Search class="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
			<input
				type="text"
				placeholder="Search Document No., Applicant, Passport No., Govt Ref, or Head..."
				value={searchQuery}
				oninput={(e) => handleSearchInput(e.currentTarget.value)}
				class="w-full rounded-lg border border-slate-300 bg-white pl-9 pr-3 py-2 text-sm text-slate-900 focus:outline-none focus:border-[#573C96]"
			/>
		</div>
	</div>

	{#if errorMsg}
		<div class="rounded-lg border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-700">
			{errorMsg}
		</div>
	{/if}

	{#if data && (!data.salesPortalConfigured || !data.salesPortalReachable)}
		<div class="rounded-lg border border-amber-200 bg-amber-50 px-4 py-3 text-sm text-amber-900 flex items-center gap-2">
			<AlertTriangle class="w-4 h-4 shrink-0 text-amber-700" />
			<span>{data.notice || 'Unable to connect to Sales Portal to retrieve Approved Bahrain visas.'}</span>
		</div>
	{/if}

	<div class="bg-white border border-slate-200 rounded-xl overflow-hidden">
		{#if loading && !data}
			<div class="p-10 text-center text-sm text-slate-500">Loading Approved Bahrain visas...</div>
		{:else if !data || data.items.length === 0}
			<div class="p-12 text-center space-y-2">
				<FileText class="w-8 h-8 text-slate-400 mx-auto" />
				<div class="text-base font-medium text-slate-900">No Approved Bahrain visas pending print</div>
				<p class="text-sm text-slate-600 max-w-md mx-auto">
					Once a Bahrain visa reaches <span class="font-medium text-slate-800">Approved</span> status, it will appear here for live eVisa payment and printing.
				</p>
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left border-collapse">
					<thead>
						<tr class="border-b border-slate-200 bg-slate-50 text-xs font-medium text-slate-600">
							<th class="py-3 px-4">Booking / Package</th>
							<th class="py-3 px-4">Applicant</th>
							<th class="py-3 px-4">Passport / Nationality / DOB</th>
							<th class="py-3 px-4">Govt Ref No.</th>
							<th class="py-3 px-4">Head / Salesman</th>
							<th class="py-3 px-4">Studio Status</th>
							<th class="py-3 px-4 text-right">Action</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-slate-200 text-sm">
						{#each data.items as item (`${item.visaApplicationId}:${item.applicantId}`)}
							{@const ready = isReadyForPayPrint(item)}
							{@const rowKey = `${item.visaApplicationId}:${item.applicantId}`}
							<tr class="hover:bg-slate-50 transition-colors">
								<td class="py-3.5 px-4">
									<div class="font-mono text-xs font-semibold text-slate-900">{item.documentNumber}</div>
									<div class="text-xs text-slate-600 mt-0.5">{item.visaPackName || 'Bahrain eVisa'}</div>
									{#if item.createdAtUtc}
										<div class="text-[11px] text-slate-500 mt-0.5">{formatDate(item.createdAtUtc)}</div>
									{/if}
								</td>

								<td class="py-3.5 px-4 font-medium text-slate-900">
									{item.applicantFullName}
								</td>

								<td class="py-3.5 px-4 text-xs text-slate-700 space-y-0.5">
									<div class="font-mono font-semibold text-slate-900">
										{item.passportNo || 'Missing Passport'}
									</div>
									<div>
										{item.nationality || 'Missing Nationality'} · DOB: {item.dateOfBirth || 'Missing'}
									</div>
								</td>

								<td class="py-3.5 px-4">
									{#if item.govtFeeReference}
										<span class="font-mono text-xs font-semibold text-slate-900 bg-slate-100 border border-slate-200 px-2 py-0.5 rounded">
											{item.govtFeeReference}
										</span>
									{:else}
										<span class="inline-flex items-center gap-1 text-xs font-medium text-amber-800 bg-amber-50 border border-amber-200 px-2 py-0.5 rounded">
											<AlertTriangle class="w-3 h-3" />
											Missing Govt Ref
										</span>
									{/if}
								</td>

								<td class="py-3.5 px-4 text-xs">
									<div class="font-medium text-slate-900">{item.headName}</div>
									<div class="text-slate-600">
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
												<span class="inline-flex items-center gap-1 text-[11px] font-medium text-sky-700">
													<MonitorPlay class="w-3 h-3" />
													Live
												</span>
											{/if}
										</div>
									{:else}
										<span class="inline-flex items-center px-2 py-0.5 rounded-full text-[11px] font-medium border bg-emerald-50 text-emerald-700 border-emerald-200">
											Approved
										</span>
									{/if}
								</td>

								<td class="py-3.5 px-4 text-right whitespace-nowrap">
									<button
										type="button"
										disabled={preparingKey !== null}
										onclick={() => void handlePayAndPrint(item)}
										class="inline-flex items-center gap-1.5 rounded-lg px-3.5 py-2 text-xs font-semibold transition-colors cursor-pointer disabled:opacity-60 {ready
											? 'bg-[#573C96] text-white hover:bg-[#493082]'
											: 'border border-amber-300 bg-amber-50 text-amber-900 hover:bg-amber-100'}"
									>
										<CreditCard class="w-3.5 h-3.5" />
										<span>
											{preparingKey === rowKey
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
