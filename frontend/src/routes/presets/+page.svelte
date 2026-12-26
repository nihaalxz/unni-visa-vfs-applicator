<script lang="ts">
	import { onMount } from 'svelte';
	import { api, targetLabel, TARGET_OPTIONS, type ApplicatorPreset } from '$lib/api';
	import PageHeader from '$lib/components/PageHeader.svelte';
	import { Plus, Copy, Star, Ban, Pencil, CheckCircle2, X } from 'lucide-svelte';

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

<div class="max-w-7xl mx-auto space-y-6">
	<PageHeader title="Application Presets">
		<label class="inline-flex items-center gap-2 text-xs font-medium text-muted-foreground cursor-pointer mr-1">
			<input
				type="checkbox"
				bind:checked={includeInactive}
				onchange={loadPresets}
				class="rounded border-input"
			/>
			Show inactive
		</label>

		<button
			type="button"
			onclick={openCreate}
			class="inline-flex items-center gap-2 rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-primary-foreground hover:bg-primary/90 shadow-xs transition-colors cursor-pointer"
		>
			<Plus class="w-4 h-4" />
			New Preset
		</button>
	</PageHeader>

	{#if errorMsg}
		<div class="rounded-xl border border-destructive/30 bg-destructive/10 px-4 py-3 text-sm text-destructive">
			{errorMsg}
		</div>
	{/if}
	{#if successMsg}
		<div class="rounded-xl border border-emerald-200 dark:border-emerald-800 bg-emerald-50 dark:bg-emerald-950/50 px-4 py-3 text-sm text-emerald-800 dark:text-emerald-300">
			{successMsg}
		</div>
	{/if}

	{#if showForm}
		<form onsubmit={handleSave} class="rounded-xl border border-border bg-card p-6 space-y-4 shadow-xs">
			<div class="flex items-center justify-between border-b border-border pb-3">
				<h2 class="text-base font-semibold text-foreground">
					{editingId ? 'Edit Preset' : 'Create Application Preset'}
				</h2>
				<button
					type="button"
					onclick={() => (showForm = false)}
					class="inline-flex items-center gap-1 text-xs font-medium text-muted-foreground hover:text-foreground cursor-pointer"
				>
					<X class="w-3.5 h-3.5" />
					Cancel
				</button>
			</div>

			<div class="grid grid-cols-1 sm:grid-cols-3 gap-3.5 text-sm">
				<div class="sm:col-span-2">
					<label for="p-name" class="block text-xs font-semibold text-muted-foreground mb-1">Preset Name *</label>
					<input id="p-name" required bind:value={name} class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>
				<div>
					<label for="p-target" class="block text-xs font-semibold text-muted-foreground mb-1">Target Portal *</label>
					<select id="p-target" bind:value={targetType} class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground">
						{#each TARGET_OPTIONS as opt (opt.value)}
							<option value={opt.value}>{opt.label}</option>
						{/each}
					</select>
				</div>

				<div>
					<label for="p-country" class="block text-xs font-semibold text-muted-foreground mb-1">Country</label>
					<input id="p-country" bind:value={applicationCountryCode} placeholder="Bahrain" class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>
				<div>
					<label for="p-visatype" class="block text-xs font-semibold text-muted-foreground mb-1">Visa Type</label>
					<input id="p-visatype" bind:value={visaType} placeholder="Tourism" class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>
				<div>
					<label for="p-entry" class="block text-xs font-semibold text-muted-foreground mb-1">Entry Count</label>
					<input id="p-entry" bind:value={entryCount} placeholder="Single" class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>

				<div>
					<label for="p-val" class="block text-xs font-semibold text-muted-foreground mb-1">Visa Validity</label>
					<input id="p-val" bind:value={visaValidity} placeholder="90 Days" class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>
				<div>
					<label for="p-for" class="block text-xs font-semibold text-muted-foreground mb-1">Application For</label>
					<input id="p-for" bind:value={applicationFor} placeholder="Individual" class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>
				<div>
					<label for="p-center" class="block text-xs font-semibold text-muted-foreground mb-1">VFS Center</label>
					<input id="p-center" bind:value={vfsCenter} placeholder="Manama - Dana Mall" class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>

				<div class="sm:col-span-2">
					<label for="p-mission" class="block text-xs font-semibold text-muted-foreground mb-1">Saudi Mission In</label>
					<input id="p-mission" bind:value={saudiMission} placeholder="Saudi Mission in Manama" class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>
				<div>
					<label for="p-port" class="block text-xs font-semibold text-muted-foreground mb-1">Port of Entry (Optional)</label>
					<input id="p-port" bind:value={portOfEntry} class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>

				<div class="sm:col-span-2">
					<label for="p-purpose" class="block text-xs font-semibold text-muted-foreground mb-1">Purpose of Visit (Optional)</label>
					<input id="p-purpose" bind:value={purposeOfVisit} class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>
				<div>
					<label for="p-trans" class="block text-xs font-semibold text-muted-foreground mb-1">Transport Mode (Optional)</label>
					<input id="p-trans" bind:value={transportMode} class="w-full rounded-lg border border-input bg-background px-3 py-2 text-foreground" />
				</div>
			</div>

			<div class="flex flex-wrap items-center justify-between gap-3 pt-2 border-t border-border">
				<label class="inline-flex items-center gap-2 text-xs text-muted-foreground cursor-pointer">
					<input type="checkbox" bind:checked={isDefault} class="rounded border-input" />
					Set as default preset for {targetLabel(targetType)}
				</label>

				<button
					type="submit"
					disabled={busy}
					class="rounded-lg bg-primary px-4 py-2 text-xs font-semibold text-primary-foreground hover:bg-primary/90 disabled:opacity-60 cursor-pointer"
				>
					{busy ? 'Saving...' : editingId ? 'Update Preset' : 'Create Preset'}
				</button>
			</div>
		</form>
	{/if}

	<div class="rounded-xl border border-border bg-card overflow-hidden shadow-xs">
		{#if loading}
			<div class="p-8 text-center text-sm text-muted-foreground">Loading presets...</div>
		{:else if presets.length === 0}
			<div class="p-8 text-center text-sm text-muted-foreground">No presets found.</div>
		{:else}
			<div class="overflow-x-auto">
				<table class="w-full text-left border-collapse text-sm">
					<thead>
						<tr class="border-b border-border bg-muted/50 text-xs font-semibold text-muted-foreground uppercase tracking-wider">
							<th class="py-3 px-4">Name</th>
							<th class="py-3 px-4">Portal</th>
							<th class="py-3 px-4">Booking Defaults</th>
							<th class="py-3 px-4">Center / Mission</th>
							<th class="py-3 px-4 text-right">Actions</th>
						</tr>
					</thead>
					<tbody class="divide-y divide-border">
						{#each presets as p (p.id)}
							<tr class="hover:bg-muted/30 transition-colors {!p.isActive ? 'opacity-60 bg-muted/20' : ''}">
								<td class="py-3.5 px-4">
									<div class="font-medium text-foreground flex items-center gap-2">
										<span>{p.name}</span>
										{#if p.isDefault}
											<span class="inline-flex items-center gap-1 rounded-full bg-emerald-50 dark:bg-emerald-950/50 border border-emerald-200 dark:border-emerald-800 px-2 py-0.5 text-[11px] font-medium text-emerald-700 dark:text-emerald-300">
												<CheckCircle2 class="w-3 h-3" />
												Default
											</span>
										{/if}
										{#if !p.isActive}
											<span class="rounded-full bg-muted px-2 py-0.5 text-[11px] text-muted-foreground">Inactive</span>
										{/if}
									</div>
								</td>
								<td class="py-3.5 px-4 text-foreground/85 text-xs font-medium">{targetLabel(p.targetType)}</td>
								<td class="py-3.5 px-4 text-xs text-muted-foreground">
									{[p.applicationCountryCode, p.visaType, p.entryCount, p.visaValidity, p.applicationFor]
										.filter(Boolean)
										.join(' · ') || '—'}
								</td>
								<td class="py-3.5 px-4 text-xs text-muted-foreground">
									<div class="text-foreground/85">{p.vfsCenter || '—'}</div>
									{#if p.saudiMission}
										<div>{p.saudiMission}</div>
									{/if}
								</td>
								<td class="py-3.5 px-4 text-right">
									<div class="inline-flex flex-wrap items-center gap-1.5">
										{#if p.isActive && !p.isDefault}
											<button
												type="button"
												disabled={busy}
												onclick={() => handleSetDefault(p.id)}
												class="inline-flex items-center gap-1 rounded-lg border border-border bg-card px-2.5 py-1 text-xs font-medium text-foreground hover:bg-muted cursor-pointer"
											>
												<Star class="w-3 h-3" />
												Default
											</button>
										{/if}
										<button
											type="button"
											disabled={busy}
											onclick={() => openEdit(p)}
											class="inline-flex items-center gap-1 rounded-lg border border-border bg-card px-2.5 py-1 text-xs font-medium text-foreground hover:bg-muted cursor-pointer"
										>
											<Pencil class="w-3 h-3" />
											Edit
										</button>
										<button
											type="button"
											disabled={busy}
											onclick={() => handleDuplicate(p.id)}
											class="inline-flex items-center gap-1 rounded-lg border border-border bg-card px-2.5 py-1 text-xs font-medium text-foreground hover:bg-muted cursor-pointer"
										>
											<Copy class="w-3 h-3" />
											Duplicate
										</button>
										{#if p.isActive}
											<button
												type="button"
												disabled={busy}
												onclick={() => handleDeactivate(p.id)}
												class="inline-flex items-center gap-1 rounded-lg border border-destructive/30 bg-card px-2.5 py-1 text-xs font-medium text-destructive hover:bg-destructive/10 cursor-pointer"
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
