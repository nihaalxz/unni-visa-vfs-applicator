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
	import { Plus, FileText, MonitorPlay, ArrowRight } from 'lucide-svelte';

	let drafts = $state<ApplicatorDraftSummary[]>([]);
	let presets = $state<ApplicatorPreset[]>([]);
	let loading = $state(true);
	let errorMsg = $state('');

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

<div class="max-w-7xl mx-auto px-6 py-8 space-y-6">
	<div class="flex flex-col sm:flex-row sm:items-center sm:justify-between gap-4">
		<div>
			<h1 class="text-2xl font-semibold text-slate-900">Guided Applications</h1>
			<p class="text-sm text-slate-600 mt-1">
				Upload passports with our separate OCR key, verify details, and run live human-monitored submissions.
			</p>
		</div>

		<button
			type="button"
			onclick={() => (showNewModal = true)}
			class="inline-flex items-center gap-2 rounded-lg bg-slate-900 px-4 py-2.5 text-sm font-semibold text-white hover:bg-slate-800 transition-colors cursor-pointer"
		>
			<Plus class="w-4 h-4" />
			New Application
		</button>
	</div>

	{#if errorMsg}
		<div class="rounded-lg border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-700">
			{errorMsg}
		</div>
	{/if}

	<div class="bg-white border border-slate-200 rounded-xl overflow-hidden">
		{#if loading}
			<div class="p-10 text-center text-sm text-slate-500">Loading applications...</div>
		{:else if drafts.length === 0}
			<div class="p-12 text-center space-y-3">
				<FileText class="w-8 h-8 text-slate-400 mx-auto" />
				<div class="text-base font-medium text-slate-900">No application drafts yet</div>
				<p class="text-sm text-slate-600 max-w-md mx-auto">
					Create a Bahrain eVisa or Saudi VFS draft, upload the customer's passport image, and launch the live guided screen.
				</p>
				<button
					type="button"
					onclick={() => (showNewModal = true)}
					class="inline-flex items-center gap-2 rounded-lg bg-slate-900 px-4 py-2 text-sm font-semibold text-white hover:bg-slate-800 transition-colors cursor-pointer"
				>
					<Plus class="w-4 h-4" />
					Create First Application
				</button>
			</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left border-collapse">
					<thead>
						<tr class="border-b border-slate-200 bg-slate-50 text-xs font-medium text-slate-600">
							<th class="py-3 px-4">Reference</th>
							<th class="py-3 px-4">Portal</th>
							<th class="py-3 px-4">Primary Applicant</th>
							<th class="py-3 px-4">Category / Center</th>
							<th class="py-3 px-4">Stage</th>
							<th class="py-3 px-4">Updated</th>
							<th class="py-3 px-4 text-right">Action</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-slate-200 text-sm">
						{#each drafts as item (item.id)}
							<tr class="hover:bg-slate-50 transition-colors">
								<td class="py-3.5 px-4 font-medium text-slate-900">
									<div>{item.referenceCode}</div>
									{#if item.externalReferenceNo}
										<div class="text-xs text-slate-500">Portal Ref: {item.externalReferenceNo}</div>
									{/if}
								</td>
								<td class="py-3.5 px-4 text-slate-700">
									{targetLabel(item.targetType)}
								</td>
								<td class="py-3.5 px-4 text-slate-900">
									<div>{item.primaryApplicantName || 'No passport uploaded yet'}</div>
									{#if item.applicantCount > 1}
										<div class="text-xs text-slate-500">{item.applicantCount} applicants</div>
									{/if}
								</td>
								<td class="py-3.5 px-4 text-slate-600">
									<div>{item.visaCategory || '—'}</div>
									{#if item.vfsCenter}
										<div class="text-xs text-slate-500">{item.vfsCenter}</div>
									{/if}
								</td>
								<td class="py-3.5 px-4">
									<div class="flex items-center gap-2">
										<span class="inline-flex items-center px-2.5 py-0.5 rounded-full text-xs font-medium border {stageBadgeClass(item.stage)}">
											{stageLabel(item.stage)}
										</span>
										{#if item.hasActiveBrowserSession}
											<span class="inline-flex items-center gap-1 text-xs font-medium text-sky-700">
												<MonitorPlay class="w-3.5 h-3.5" />
												Live
											</span>
										{/if}
									</div>
								</td>
								<td class="py-3.5 px-4 text-slate-600 text-xs">
									{formatDate(item.updatedAtUtc)}
								</td>
								<td class="py-3.5 px-4 text-right">
									<a
										href={`/applications/${item.id}`}
										class="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 transition-colors"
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
	<div class="fixed inset-0 z-50 bg-slate-900/40 flex items-center justify-center p-4">
		<div class="bg-white border border-slate-200 rounded-xl w-full max-w-xl p-6 shadow-lg">
			<div class="flex items-center justify-between mb-4">
				<h2 class="text-lg font-semibold text-slate-900">Start Guided Application</h2>
				<button
					type="button"
					onclick={() => (showNewModal = false)}
					class="text-sm text-slate-500 hover:text-slate-800 cursor-pointer"
				>
					Close
				</button>
			</div>

			<form onsubmit={handleCreate} class="space-y-4">
				<div>
					<span class="block text-sm font-medium text-slate-700 mb-1.5">Destination Portal</span>
					<div class="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
						{#each TARGET_OPTIONS as opt (opt.value)}
							<button
								type="button"
								onclick={() => selectTarget(opt.value)}
								class="rounded-lg border px-3 py-2.5 text-left text-sm cursor-pointer transition-colors {targetType === opt.value
									? 'border-slate-900 bg-slate-900 text-white'
									: 'border-slate-300 bg-white text-slate-800 hover:bg-slate-50'}"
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
							<label for="presetSel" class="block text-sm font-medium text-slate-700">Application Preset</label>
							<a href="/presets" class="text-xs text-sky-700 hover:underline">Manage presets</a>
						</div>
						<select
							id="presetSel"
							value={selectedPresetId}
							onchange={(e) => handlePresetSelect((e.currentTarget as HTMLSelectElement).value)}
							class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 bg-white"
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
						<label for="cat" class="block text-sm font-medium text-slate-700 mb-1">Visa Category</label>
						<input
							id="cat"
							type="text"
							bind:value={visaCategory}
							class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900"
						/>
					</div>

					{#if targetType === 'SaudiVfs'}
						<div>
							<label for="vfsCenter" class="block text-sm font-medium text-slate-700 mb-1">VFS Center</label>
							<input
								id="vfsCenter"
								type="text"
								bind:value={vfsCenter}
								class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900"
							/>
						</div>
					{:else if targetType === 'BahrainVisaCheck' || targetType === 'BahrainVisaPayPrint'}
						<div>
							<label for="extRefNo" class="block text-sm font-medium text-slate-700 mb-1">Govt Application Ref No.</label>
							<input
								id="extRefNo"
								type="text"
								placeholder="e.g. 9583466"
								bind:value={externalReferenceNo}
								class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900"
							/>
						</div>
					{/if}
				</div>

				{#if availablePresets.length > 0}
					<div>
						<div class="flex items-center justify-between mb-1">
							<label for="presetSel" class="block text-sm font-medium text-slate-700">Application Preset</label>
							<a href="/presets" class="text-xs text-sky-700 hover:underline">Manage presets</a>
						</div>
						<select
							id="presetSel"
							value={selectedPresetId}
							onchange={(e) => handlePresetSelect((e.currentTarget as HTMLSelectElement).value)}
							class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900 bg-white"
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
						<label for="custEmail" class="block text-sm font-medium text-slate-700 mb-1">Applicant Email</label>
						<input
							id="custEmail"
							type="email"
							placeholder="applicant@email.com"
							bind:value={customerEmail}
							class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900"
						/>
					</div>
					<div>
						<label for="custPhone" class="block text-sm font-medium text-slate-700 mb-1">Contact Phone</label>
						<input
							id="custPhone"
							type="text"
							placeholder="+973 ..."
							bind:value={customerPhone}
							class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900"
						/>
					</div>
				</div>

				<div>
					<label for="notes" class="block text-sm font-medium text-slate-700 mb-1">Notes</label>
					<textarea
						id="notes"
						rows="2"
						bind:value={notes}
						placeholder="Travel plan or special handling notes..."
						class="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm text-slate-900"
					></textarea>
				</div>

				<div class="flex justify-end gap-2 pt-2">
					<button
						type="button"
						onclick={() => (showNewModal = false)}
						class="rounded-lg border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
					>
						Cancel
					</button>
					<button
						type="submit"
						disabled={creating}
						class="rounded-lg bg-slate-900 px-4 py-2 text-sm font-semibold text-white hover:bg-slate-800 disabled:opacity-60 cursor-pointer"
					>
						{creating ? 'Creating...' : 'Open Workspace'}
					</button>
				</div>
			</form>
		</div>
	</div>
{/if}
