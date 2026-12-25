<script lang="ts">
	import { onMount } from 'svelte';
	import { api, targetLabel, TARGET_OPTIONS, type ApplicatorPreset } from '$lib/api';
	import { Plus, Copy, Star, Ban, Pencil, ArrowLeft, CheckCircle2 } from 'lucide-svelte';

	let presets = $state<ApplicatorPreset[]>([]);
	let includeInactive = $state(false);
	let loading = $state(true);
	let busy = $state(false);
	let errorMsg = $state('');
	let successMsg = $state('');

	let editingId = $state<number | null>(null);
	let showForm = $state(false);

	let name = $state('');
	let targetType = $state('SaudiVfs');
	let applicationCountryCode = $state('');
	let visaType = $state('');
	let entryCount = $state('');
	let visaValidity = $state('');
	let applicationFor = $state('');
	let vfsCenter = $state('');
	let saudiMission = $state('');
	let portOfEntry = $state('');
	let purposeOfVisit = $state('');
	let transportMode = $state('');
	let isDefault = $state(false);

	async function loadPresets() {
		loading = true;
		errorMsg = '';
		try {
			presets = await api.listPresets(undefined, includeInactive);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to load presets.';
		} finally {
			loading = false;
		}
	}

	function openCreate() {
		editingId = null;
		name = '';
		targetType = 'SaudiVfs';
		applicationCountryCode = 'Bahrain';
		visaType = 'Tourism';
		entryCount = 'Single';
		visaValidity = '90 Days';
		applicationFor = 'Individual';
		vfsCenter = 'Manama - Dana Mall';
		saudiMission = 'Saudi Mission in Manama';
		portOfEntry = '';
		purposeOfVisit = '';
		transportMode = '';
		isDefault = false;
		showForm = true;
	}

	function openEdit(p: ApplicatorPreset) {
		editingId = p.id;
		name = p.name;
		targetType = p.targetType;
		applicationCountryCode = p.applicationCountryCode || '';
		visaType = p.visaType || '';
		entryCount = p.entryCount || '';
		visaValidity = p.visaValidity || '';
		applicationFor = p.applicationFor || '';
		vfsCenter = p.vfsCenter || '';
		saudiMission = p.saudiMission || '';
		portOfEntry = p.portOfEntry || '';
		purposeOfVisit = p.purposeOfVisit || '';
		transportMode = p.transportMode || '';
		isDefault = p.isDefault;
		showForm = true;
	}

	async function handleSave(e: SubmitEvent) {
		e.preventDefault();
		busy = true;
		errorMsg = '';
		successMsg = '';
		try {
			const payload = {
				name: name.trim(),
				targetType,
				applicationCountryCode: applicationCountryCode.trim() || null,
				visaType: visaType.trim() || null,
				entryCount: entryCount.trim() || null,
				visaValidity: visaValidity.trim() || null,
				applicationFor: applicationFor.trim() || null,
				vfsCenter: vfsCenter.trim() || null,
				saudiMission: saudiMission.trim() || null,
				portOfEntry: portOfEntry.trim() || null,
				purposeOfVisit: purposeOfVisit.trim() || null,
				transportMode: transportMode.trim() || null,
				isDefault
			};
			if (editingId) {
				await api.updatePreset(editingId, payload);
				successMsg = `Updated preset '${payload.name}'.`;
			} else {
				await api.createPreset(payload);
				successMsg = `Created preset '${payload.name}'.`;
			}
			showForm = false;
			await loadPresets();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to save preset.';
		} finally {
			busy = false;
		}
	}

	async function handleDuplicate(id: number) {
		busy = true;
		errorMsg = '';
		try {
			await api.duplicatePreset(id);
			successMsg = 'Preset duplicated.';
			await loadPresets();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to duplicate preset.';
		} finally {
			busy = false;
		}
	}

	async function handleDeactivate(id: number) {
		busy = true;
		errorMsg = '';
		try {
			await api.deactivatePreset(id);
			successMsg = 'Preset deactivated.';
			await loadPresets();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to deactivate preset.';
		} finally {
			busy = false;
		}
	}

	async function handleSetDefault(id: number) {
		busy = true;
		errorMsg = '';
		try {
			await api.setDefaultPreset(id);
			successMsg = 'Default preset updated.';
			await loadPresets();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to set default preset.';
		} finally {
			busy = false;
		}
	}

	onMount(() => {
		loadPresets();
	});
</script>

<div class="max-w-7xl mx-auto px-6 py-8 space-y-6">
	<div class="flex flex-wrap items-center justify-between gap-4">
		<div class="flex items-center gap-3">
			<a
				href="/"
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50"
			>
				<ArrowLeft class="w-4 h-4" />
				Back
			</a>
			<div>
				<h1 class="text-2xl font-semibold text-slate-900">Application Presets</h1>
				<p class="text-sm text-slate-600">
					Reusable Saudi VFS & portal settings (snapshot-copied onto drafts; excludes personal/passport data).
				</p>
			</div>
		</div>

		<div class="flex items-center gap-3">
			<label class="inline-flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
				<input
					type="checkbox"
					bind:checked={includeInactive}
					onchange={loadPresets}
					class="rounded border-slate-300"
				/>
				Show inactive
			</label>

			<button
				type="button"
				onclick={openCreate}
				class="inline-flex items-center gap-1.5 rounded-md bg-slate-900 px-4 py-2 text-sm font-semibold text-white hover:bg-slate-800 cursor-pointer"
			>
				<Plus class="w-4 h-4" />
				New Preset
			</button>
		</div>
	</div>

	{#if errorMsg}
		<div class="rounded-md border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-700">
			{errorMsg}
		</div>
	{/if}
	{#if successMsg}
		<div class="rounded-md border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-800">
			{successMsg}
		</div>
	{/if}

	{#if showForm}
		<form onsubmit={handleSave} class="rounded-lg border border-slate-200 bg-white p-5 space-y-4">
			<div class="flex items-center justify-between">
				<h2 class="text-base font-semibold text-slate-900">
					{editingId ? 'Edit Preset' : 'Create Application Preset'}
				</h2>
				<button
					type="button"
					onclick={() => (showForm = false)}
					class="text-xs text-slate-600 hover:text-slate-900 cursor-pointer"
				>
					Cancel
				</button>
			</div>

			<div class="grid grid-cols-1 sm:grid-cols-3 gap-3 text-sm">
				<div class="sm:col-span-2">
					<label for="p-name" class="block text-xs text-slate-600 mb-1">Preset Name *</label>
					<input id="p-name" required bind:value={name} class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>
				<div>
					<label for="p-target" class="block text-xs text-slate-600 mb-1">Target Portal *</label>
					<select id="p-target" bind:value={targetType} class="w-full rounded-md border border-slate-300 px-3 py-1.5 bg-white">
						{#each TARGET_OPTIONS as opt (opt.value)}
							<option value={opt.value}>{opt.label}</option>
						{/each}
					</select>
				</div>

				<div>
					<label for="p-country" class="block text-xs text-slate-600 mb-1">Country</label>
					<input id="p-country" bind:value={applicationCountryCode} placeholder="Bahrain" class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>
				<div>
					<label for="p-visatype" class="block text-xs text-slate-600 mb-1">Visa Type</label>
					<input id="p-visatype" bind:value={visaType} placeholder="Tourism" class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>
				<div>
					<label for="p-entry" class="block text-xs text-slate-600 mb-1">Entry Count</label>
					<input id="p-entry" bind:value={entryCount} placeholder="Single" class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>

				<div>
					<label for="p-val" class="block text-xs text-slate-600 mb-1">Visa Validity</label>
					<input id="p-val" bind:value={visaValidity} placeholder="90 Days" class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>
				<div>
					<label for="p-for" class="block text-xs text-slate-600 mb-1">Application For</label>
					<input id="p-for" bind:value={applicationFor} placeholder="Individual" class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>
				<div>
					<label for="p-center" class="block text-xs text-slate-600 mb-1">VFS Center</label>
					<input id="p-center" bind:value={vfsCenter} placeholder="Manama - Dana Mall" class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>

				<div class="sm:col-span-2">
					<label for="p-mission" class="block text-xs text-slate-600 mb-1">Saudi Mission In</label>
					<input id="p-mission" bind:value={saudiMission} placeholder="Saudi Mission in Manama" class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>
				<div>
					<label for="p-port" class="block text-xs text-slate-600 mb-1">Port of Entry (Optional)</label>
					<input id="p-port" bind:value={portOfEntry} class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>

				<div class="sm:col-span-2">
					<label for="p-purpose" class="block text-xs text-slate-600 mb-1">Purpose of Visit (Optional)</label>
					<input id="p-purpose" bind:value={purposeOfVisit} class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>
				<div>
					<label for="p-trans" class="block text-xs text-slate-600 mb-1">Transport Mode (Optional)</label>
					<input id="p-trans" bind:value={transportMode} class="w-full rounded-md border border-slate-300 px-3 py-1.5" />
				</div>
			</div>

			<div class="flex flex-wrap items-center justify-between gap-3 pt-2">
				<label class="inline-flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
					<input type="checkbox" bind:checked={isDefault} class="rounded border-slate-300" />
					Set as default preset for {targetLabel(targetType)}
				</label>

				<button
					type="submit"
					disabled={busy}
					class="rounded-md bg-slate-900 px-4 py-2 text-xs font-semibold text-white hover:bg-slate-800 disabled:opacity-60 cursor-pointer"
				>
					{busy ? 'Saving...' : editingId ? 'Update Preset' : 'Create Preset'}
				</button>
			</div>
		</form>
	{/if}

	<div class="rounded-lg border border-slate-200 bg-white overflow-hidden">
		{#if loading}
			<div class="p-8 text-center text-sm text-slate-600">Loading presets...</div>
		{:else if presets.length === 0}
			<div class="p-8 text-center text-sm text-slate-600">No presets found.</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left border-collapse text-sm">
					<thead>
						<tr class="border-b border-slate-200 bg-slate-50 text-xs font-medium text-slate-600">
							<th class="py-3 px-4">Name</th>
							<th class="py-3 px-4">Portal</th>
							<th class="py-3 px-4">Booking Defaults</th>
							<th class="py-3 px-4">Center / Mission</th>
							<th class="py-3 px-4 text-right">Actions</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-slate-200">
						{#each presets as p (p.id)}
							<tr class={!p.isActive ? 'opacity-60 bg-slate-50' : ''}>
								<td class="py-3 px-4">
									<div class="font-medium text-slate-900 flex items-center gap-2">
										<span>{p.name}</span>
										{#if p.isDefault}
											<span class="inline-flex items-center gap-1 rounded-full bg-emerald-50 border border-emerald-200 px-2 py-0.5 text-[11px] font-medium text-emerald-800">
												<CheckCircle2 class="w-3 h-3" />
												Default
											</span>
										{/if}
										{#if !p.isActive}
											<span class="rounded-full bg-slate-200 px-2 py-0.5 text-[11px] text-slate-700">Inactive</span>
										{/if}
									</div>
								</td>
								<td class="py-3 px-4 text-slate-700">{targetLabel(p.targetType)}</td>
								<td class="py-3 px-4 text-xs text-slate-700">
									{[p.applicationCountryCode, p.visaType, p.entryCount, p.visaValidity, p.applicationFor]
										.filter(Boolean)
										.join(' · ') || '—'}
								</td>
								<td class="py-3 px-4 text-xs text-slate-700">
									<div>{p.vfsCenter || '—'}</div>
									{#if p.saudiMission}
										<div class="text-slate-600">{p.saudiMission}</div>
									{/if}
								</td>
								<td class="py-3 px-4 text-right">
									<div class="inline-flex flex-wrap items-center gap-1.5">
										{#if p.isActive && !p.isDefault}
											<button
												type="button"
												disabled={busy}
												onclick={() => handleSetDefault(p.id)}
												class="inline-flex items-center gap-1 rounded border border-slate-300 bg-white px-2 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
											>
												<Star class="w-3 h-3" />
												Default
											</button>
										{/if}
										<button
											type="button"
											disabled={busy}
											onclick={() => openEdit(p)}
											class="inline-flex items-center gap-1 rounded border border-slate-300 bg-white px-2 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
										>
											<Pencil class="w-3 h-3" />
											Edit
										</button>
										<button
											type="button"
											disabled={busy}
											onclick={() => handleDuplicate(p.id)}
											class="inline-flex items-center gap-1 rounded border border-slate-300 bg-white px-2 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
										>
											<Copy class="w-3 h-3" />
											Duplicate
										</button>
										{#if p.isActive}
											<button
												type="button"
												disabled={busy}
												onclick={() => handleDeactivate(p.id)}
												class="inline-flex items-center gap-1 rounded border border-rose-200 bg-white px-2 py-1 text-xs font-medium text-rose-700 hover:bg-rose-50 cursor-pointer"
											>
												<Ban class="w-3 h-3" />
												Deactivate
											</button>
										{/if}
									</div>
								</td>
							</tr>
						{/each}
					</tbody>
				</table>
			</div>
		{/if}
	</div>
</div>
