<script lang="ts">
	import { onMount } from 'svelte';
	import { goto } from '$app/navigation';
	import {
		api,
		stageBadgeClass,
		stageLabel,
		targetLabel,
		TARGET_OPTIONS,
		type ApplicatorDraftSummary,
		type ApplicatorPreset,
		type ApplicatorTargetType
	} from '$lib/api';
	import PageHeader from '$lib/components/PageHeader.svelte';
	import KpiCard from '$lib/components/KpiCard.svelte';
	import {
		Plus,
		FileText,
		MonitorPlay,
		ArrowRight,
		Clock,
		CheckCircle2,
		Search,
		Printer,
		RefreshCw,
		X
	} from 'lucide-svelte';

	let drafts = $state<ApplicatorDraftSummary[]>([]);
	let presets = $state<ApplicatorPreset[]>([]);
	let loading = $state(true);
	let errorMsg = $state('');

	let searchQuery = $state('');
	let targetFilter = $state<string>('ALL');

	let showNewModal = $state(false);
	let creating = $state(false);
	let targetType = $state<ApplicatorTargetType>('BahrainVisa');
	let selectedPresetId = $state<string>('');
	let visaCategory = $state('14 Days Tourist eVisa');
	let vfsCenter = $state('Manama - Bahrain');
	let customerEmail = $state('');
	let customerPhone = $state('');
	let externalReferenceNo = $state('');
	let notes = $state('');

	const availablePresets = $derived(
		presets.filter((p) => p.isActive && p.targetType === targetType)
	);

	const totalCount = $derived(drafts.length);
	const pendingActionCount = $derived(
		drafts.filter((d) =>
			['WaitingForHumanAction', 'PaymentRequired', 'OcrVerified', 'ReadyForFinalReview'].includes(d.stage)
		).length
	);
	const liveSessionCount = $derived(drafts.filter((d) => d.hasActiveBrowserSession).length);
	const completedCount = $derived(drafts.filter((d) => d.stage === 'Completed').length);

	const filteredDrafts = $derived.by(() => {
		const q = searchQuery.trim().toLowerCase();
		return drafts.filter((d) => {
			if (targetFilter !== 'ALL' && d.targetType !== targetFilter) return false;
			if (!q) return true;
			return (
				d.referenceCode.toLowerCase().includes(q) ||
				(d.externalReferenceNo ?? '').toLowerCase().includes(q) ||
				(d.primaryApplicantName ?? '').toLowerCase().includes(q) ||
				(d.visaCategory ?? '').toLowerCase().includes(q) ||
				(d.vfsCenter ?? '').toLowerCase().includes(q) ||
				targetLabel(d.targetType).toLowerCase().includes(q)
			);
		});
	});

	async function loadAll() {
		loading = true;
		errorMsg = '';
		try {
			const [list, presetList] = await Promise.all([
				api.listDrafts(),
				api.listPresets().catch(() => [] as ApplicatorPreset[])
			]);
			drafts = list;
			presets = presetList;
			syncDefaultPresetForTarget(targetType);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to load workspace.';
		} finally {
			loading = false;
		}
	}

	function syncDefaultPresetForTarget(target: ApplicatorTargetType) {
		const def = presets.find((p) => p.isActive && p.targetType === target && p.isDefault);
		if (def) {
			selectedPresetId = String(def.id);
			if (def.visaType) visaCategory = def.visaType;
			if (def.vfsCenter) vfsCenter = def.vfsCenter;
		} else {
			selectedPresetId = '';
		}
	}

	onMount(() => {
		loadAll();
	});

	function selectTarget(next: ApplicatorTargetType) {
		targetType = next;
		const opt = TARGET_OPTIONS.find((t) => t.value === next);
		if (opt) visaCategory = opt.defaultCategory;
		syncDefaultPresetForTarget(next);
	}

	function handlePresetSelect(idStr: string) {
		selectedPresetId = idStr;
		const chosen = presets.find((p) => String(p.id) === idStr);
		if (chosen) {
			if (chosen.visaType) visaCategory = chosen.visaType;
			if (chosen.vfsCenter) vfsCenter = chosen.vfsCenter;
		}
	}

	async function handleCreate(e: SubmitEvent) {
		e.preventDefault();
		creating = true;
		errorMsg = '';
		try {
			const created = await api.createDraft({
				targetType,
				presetId: selectedPresetId ? Number(selectedPresetId) : undefined,
				visaCategory: visaCategory.trim() || undefined,
				vfsCenter: targetType === 'SaudiVfs' ? vfsCenter.trim() || undefined : undefined,
				customerEmail: customerEmail.trim() || undefined,
				customerPhone: customerPhone.trim() || undefined,
				externalReferenceNo: externalReferenceNo.trim() || undefined,
				notes: notes.trim() || undefined
			});
			showNewModal = false;
			goto(`/applications/${created.id}`);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not create draft.';
		} finally {
			creating = false;
		}
	}

	function formatDate(iso: string): string {
		const d = new Date(iso);
		if (Number.isNaN(d.getTime())) return iso;
		return d.toLocaleString(undefined, {
			month: 'short',
			day: 'numeric',
			hour: 'numeric',
			minute: '2-digit'
		});
	}
</script>

<div class="max-w-7xl mx-auto space-y-6">
	<PageHeader title="Guided Applications">
		<a
			href="/print-pending"
			class="inline-flex items-center gap-2 rounded-lg border border-border bg-card px-4 py-2.5 text-sm font-medium text-foreground hover:bg-muted transition-colors"
		>
			<Printer class="w-4 h-4 text-primary" />
			Print Pending
		</a>
		<button
			type="button"
			onclick={() => void loadAll()}
			disabled={loading}
			class="inline-flex items-center gap-2 rounded-lg border border-border bg-card px-3.5 py-2.5 text-sm font-medium text-foreground hover:bg-muted transition-colors disabled:opacity-60 cursor-pointer"
		>
			<RefreshCw class="w-4 h-4 {loading ? 'animate-spin' : ''}" />
			Refresh
		</button>
		<button
			type="button"
			onclick={() => (showNewModal = true)}
			class="inline-flex items-center gap-2 rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground hover:bg-primary/90 shadow-xs transition-colors cursor-pointer"
		>
			<Plus class="w-4 h-4" />
			New Application
		</button>
	</PageHeader>

	<!-- KPI Strip -->
	<div class="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
		<KpiCard title="Total Drafts" value={totalCount} tone="violet">
			{#snippet icon()}<FileText class="w-5 h-5" />{/snippet}
		</KpiCard>

		<KpiCard title="Pending Action" value={pendingActionCount} tone="amber">
			{#snippet icon()}<Clock class="w-5 h-5" />{/snippet}
		</KpiCard>

		<KpiCard title="Live Sessions" value={liveSessionCount} tone="sky">
			{#snippet icon()}<MonitorPlay class="w-5 h-5" />{/snippet}
		</KpiCard>

		<KpiCard title="Completed" value={completedCount} tone="emerald">
			{#snippet icon()}<CheckCircle2 class="w-5 h-5" />{/snippet}
		</KpiCard>
	</div>

	{#if errorMsg}
		<div class="rounded-xl border border-destructive/30 bg-destructive/10 px-4 py-3 text-sm text-destructive">
			{errorMsg}
		</div>
	{/if}

	<!-- Search & Portal Filter Strip -->
	<div class="bg-card border border-border rounded-xl p-3.5 flex flex-col lg:flex-row lg:items-center lg:justify-between gap-3">
		<div class="relative flex-1 max-w-md">
			<Search class="w-4 h-4 text-muted-foreground absolute left-3 top-1/2 -translate-y-1/2" />
			<input
				type="text"
				bind:value={searchQuery}
				placeholder="Search reference, portal ref, applicant, or category..."
				class="w-full rounded-lg border border-input bg-background pl-9 pr-3 py-2 text-sm text-foreground placeholder-muted-foreground focus:outline-none focus:border-primary focus:ring-2 focus:ring-primary/15"
			/>
		</div>

		<div class="flex flex-wrap items-center gap-1.5" role="group" aria-label="Filter by portal">
			<button
				type="button"
				onclick={() => (targetFilter = 'ALL')}
				class="rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors cursor-pointer {targetFilter === 'ALL'
					? 'bg-primary text-primary-foreground'
					: 'bg-muted/60 text-muted-foreground hover:text-foreground hover:bg-muted'}"
			>
				All Portals
			</button>
			{#each TARGET_OPTIONS as opt (opt.value)}
				<button
					type="button"
					onclick={() => (targetFilter = opt.value)}
					class="rounded-lg px-3 py-1.5 text-xs font-semibold transition-colors cursor-pointer {targetFilter === opt.value
						? 'bg-primary text-primary-foreground'
						: 'bg-muted/60 text-muted-foreground hover:text-foreground hover:bg-muted'}"
				>
					{opt.label}
				</button>
			{/each}
		</div>
	</div>

	<!-- Drafts Table -->
	<div class="bg-card border border-border rounded-xl overflow-hidden shadow-xs">
		{#if loading}
			<div class="p-10 text-center text-sm text-muted-foreground">Loading applications...</div>
		{:else if drafts.length === 0}
			<div class="p-12 text-center space-y-3">
				<FileText class="w-8 h-8 text-muted-foreground mx-auto" />
				<div class="text-base font-semibold text-foreground">No application drafts yet</div>
				<p class="text-sm text-muted-foreground max-w-md mx-auto">
					Create a Bahrain eVisa or Saudi VFS draft, upload the customer's passport image, and launch the guided workspace.
				</p>
				<button
					type="button"
					onclick={() => (showNewModal = true)}
					class="inline-flex items-center gap-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 transition-colors cursor-pointer"
				>
					<Plus class="w-4 h-4" />
					Create First Application
				</button>
			</div>
		{:else if filteredDrafts.length === 0}
			<div class="p-10 text-center space-y-2">
				<div class="text-sm font-semibold text-foreground">No matching applications</div>
				<p class="text-xs text-muted-foreground">Try clearing your search query or switching the portal filter.</p>
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left border-collapse">
					<thead>
						<tr class="border-b border-border bg-muted/50 text-xs font-semibold text-muted-foreground uppercase tracking-wider">
							<th class="py-3 px-4">Reference</th>
							<th class="py-3 px-4">Portal</th>
							<th class="py-3 px-4">Primary Applicant</th>
							<th class="py-3 px-4">Category / Center</th>
							<th class="py-3 px-4">Stage</th>
							<th class="py-3 px-4">Updated</th>
							<th class="py-3 px-4 text-right">Action</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-border text-sm">
						{#each filteredDrafts as item (item.id)}
							<tr class="hover:bg-muted/30 transition-colors">
								<td class="py-3.5 px-4 font-medium text-foreground">
									<div class="font-mono text-xs font-semibold">{item.referenceCode}</div>
									{#if item.externalReferenceNo}
										<div class="text-xs text-muted-foreground mt-0.5">Portal Ref: {item.externalReferenceNo}</div>
									{/if}
								</td>
								<td class="py-3.5 px-4 text-foreground/85 text-xs font-medium">
									{targetLabel(item.targetType)}
								</td>
								<td class="py-3.5 px-4 text-foreground">
									<div class="font-medium">{item.primaryApplicantName || 'No passport uploaded yet'}</div>
									{#if item.applicantCount > 1}
										<div class="text-xs text-muted-foreground">{item.applicantCount} applicants</div>
									{/if}
								</td>
								<td class="py-3.5 px-4 text-muted-foreground text-xs">
									<div class="text-foreground/85">{item.visaCategory || '—'}</div>
									{#if item.vfsCenter}
										<div>{item.vfsCenter}</div>
									{/if}
								</td>
								<td class="py-3.5 px-4">
									<div class="flex items-center gap-2">
										<span class="inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-medium border {stageBadgeClass(item.stage)}">
											{stageLabel(item.stage)}
										</span>
										{#if item.hasActiveBrowserSession}
											<span class="inline-flex items-center gap-1 text-xs font-medium text-sky-600 dark:text-sky-400">
												<MonitorPlay class="w-3.5 h-3.5" />
												Live
											</span>
										{/if}
									</div>
								</td>
								<td class="py-3.5 px-4 text-muted-foreground text-xs">
									{formatDate(item.updatedAtUtc)}
								</td>
								<td class="py-3.5 px-4 text-right">
									<a
										href={`/applications/${item.id}`}
										class="inline-flex items-center gap-1.5 rounded-lg border border-border bg-card px-3 py-1.5 text-xs font-semibold text-foreground hover:bg-muted transition-colors"
									>
										Open Studio
										<ArrowRight class="w-3.5 h-3.5" />
									</a>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
		{/if}
	</div>
</div>

{#if showNewModal}
	<div class="fixed inset-0 z-50 bg-slate-950/60 backdrop-blur-[2px] flex items-center justify-center p-4">
		<div class="bg-card border border-border rounded-2xl w-full max-w-xl p-6 shadow-xl">
			<div class="flex items-center justify-between border-b border-border pb-3 mb-4">
				<h2 class="text-lg font-semibold text-foreground">Start Guided Application</h2>
				<button
					type="button"
					onclick={() => (showNewModal = false)}
					aria-label="Close modal"
					class="inline-flex items-center justify-center h-8 w-8 rounded-lg text-muted-foreground hover:text-foreground hover:bg-muted cursor-pointer"
				>
					<X class="w-4 h-4" />
				</button>
			</div>

			<form onsubmit={handleCreate} class="space-y-4">
				<div>
					<span class="block text-xs font-semibold uppercase tracking-wider text-muted-foreground mb-2">Destination Portal</span>
					<div class="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
						{#each TARGET_OPTIONS as opt (opt.value)}
							<button
								type="button"
								onclick={() => selectTarget(opt.value)}
								class="rounded-xl border px-3.5 py-2.5 text-left text-sm cursor-pointer transition-all {targetType === opt.value
									? 'border-primary bg-primary text-primary-foreground shadow-xs'
									: 'border-border bg-background text-foreground hover:bg-muted'}"
							>
								<div class="font-semibold leading-snug">{opt.label}</div>
								<div class="text-xs opacity-80 mt-0.5">{opt.subtitle}</div>
							</button>
						{/each}
					</div>
				</div>

				{#if availablePresets.length > 0}
					<div>
						<div class="flex items-center justify-between mb-1">
							<label for="presetSel" class="block text-xs font-semibold text-muted-foreground">Application Preset</label>
							<a href="/presets" class="text-xs text-primary hover:underline">Manage presets</a>
						</div>
						<select
							id="presetSel"
							value={selectedPresetId}
							onchange={(e) => handlePresetSelect((e.currentTarget as HTMLSelectElement).value)}
							class="w-full rounded-lg border border-input px-3 py-2 text-sm text-foreground bg-background"
						>
							<option value="">None (Enter settings manually)</option>
							{#each availablePresets as p (p.id)}
								<option value={String(p.id)}>
									{p.name}{p.isDefault ? ' (Default)' : ''}
								</option>
							{/each}
						</select>
					</div>
				{/if}

				<div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
					<div>
						<label for="cat" class="block text-xs font-semibold text-muted-foreground mb-1">Visa Category</label>
						<input
							id="cat"
							type="text"
							bind:value={visaCategory}
							class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground"
						/>
					</div>

					{#if targetType === 'SaudiVfs'}
						<div>
							<label for="vfsCenter" class="block text-xs font-semibold text-muted-foreground mb-1">VFS Center</label>
							<input
								id="vfsCenter"
								type="text"
								bind:value={vfsCenter}
								class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground"
							/>
						</div>
					{:else if targetType === 'BahrainVisaCheck' || targetType === 'BahrainVisaPayPrint'}
						<div>
							<label for="extRefNo" class="block text-xs font-semibold text-muted-foreground mb-1">Govt Application Ref No.</label>
							<input
								id="extRefNo"
								type="text"
								placeholder="e.g. 9583466"
								bind:value={externalReferenceNo}
								class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground font-mono"
							/>
						</div>
					{/if}
				</div>

				<div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
					<div>
						<label for="custEmail" class="block text-xs font-semibold text-muted-foreground mb-1">Applicant Email</label>
						<input
							id="custEmail"
							type="email"
							placeholder="applicant@email.com"
							bind:value={customerEmail}
							class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground"
						/>
					</div>
					<div>
						<label for="custPhone" class="block text-xs font-semibold text-muted-foreground mb-1">Contact Phone</label>
						<input
							id="custPhone"
							type="text"
							placeholder="+973 ..."
							bind:value={customerPhone}
							class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground"
						/>
					</div>
				</div>

				<div>
					<label for="notes" class="block text-xs font-semibold text-muted-foreground mb-1">Notes</label>
					<textarea
						id="notes"
						rows="2"
						bind:value={notes}
						placeholder="Travel plan or special handling notes..."
						class="w-full rounded-lg border border-input bg-background px-3 py-2 text-sm text-foreground"
					></textarea>
				</div>

				<div class="flex justify-end gap-2 pt-2 border-t border-border">
					<button
						type="button"
						onclick={() => (showNewModal = false)}
						class="rounded-lg border border-border bg-card px-4 py-2 text-sm font-medium text-foreground hover:bg-muted cursor-pointer"
					>
						Cancel
					</button>
					<button
						type="submit"
						disabled={creating}
						class="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-60 cursor-pointer"
					>
						{creating ? 'Creating...' : 'Open Workspace'}
					</button>
				</div>
			</form>
		</div>
	</div>
{/if}
