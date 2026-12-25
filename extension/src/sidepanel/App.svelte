<script lang="ts">
  import { onMount } from 'svelte';
  import { ExtensionApiError } from '../services/api.ts';
  import {
    checkRemoteSession,
    exchangePairingCode,
    readSessionState,
    revokeAndDisconnect
  } from '../services/authentication.ts';
  import { fetchApplicantForSection } from '../services/applicant.ts';
  import { fetchExtensionDraft, reportExtensionActivity } from '../services/draft.ts';
  import { invokeActiveTabAction } from '../services/tabMessaging.ts';
  import { getDefaultApiBaseUrl, getDefaultPortalBaseUrl } from '../shared/config.ts';
  import type {
    ExtensionApplicantPayload,
    ExtensionDraftPayload,
    ExtensionSectionName,
    ExtensionSessionState,
    FieldFillStatus,
    PlannedFieldAction,
    StepInspectionResult
  } from '../shared/types.ts';
  import { maskIdentifier } from '../shared/validation.ts';
  import TexasLogo from './TexasLogo.svelte';

  let session = $state<ExtensionSessionState | null>(null);
  let draft = $state<ExtensionDraftPayload | null>(null);
  let selectedApplicantId = $state<number | null>(null);
  let applicantPayload = $state<ExtensionApplicantPayload | null>(null);
  let inspection = $state<StepInspectionResult | null>(null);

  let pairingCode = $state('');
  let showPairingCode = $state(false);
  let apiBaseUrl = $state(getDefaultApiBaseUrl());
  let portalBaseUrl = $state(getDefaultPortalBaseUrl());
  let showConnectionSettings = $state(false);
  let fieldFilter = $state<'all' | 'attention' | 'filled'>('all');
  let quickCopyExpanded = $state(true);

  let busy = $state(false);
  let filling = $state(false);
  let errorMessage = $state('');
  let statusBanner = $state('');
  let copiedKey = $state<string | null>(null);
  let revealedKeys = $state<Record<string, boolean>>({});
  let overwriteSelection = $state<Record<string, boolean>>({});

  const selectedApplicantSummary = $derived(
    draft?.verifiedApplicants.find((a) => a.id === selectedApplicantId) ?? null
  );

  const filledCount = $derived(
    inspection ? inspection.fields.filter((f) => f.status === 'filled' || f.status === 'already-populated').length : 0
  );
  const attentionCount = $derived(
    inspection
      ? inspection.fields.filter(
          (f) =>
            f.status !== 'filled' &&
            f.status !== 'already-populated' &&
            f.status !== 'field-unavailable'
        ).length
      : 0
  );

  const visibleInspectionFields = $derived.by(() => {
    if (!inspection) return [];
    if (fieldFilter === 'filled') {
      return inspection.fields.filter((f) => f.status === 'filled' || f.status === 'already-populated');
    }
    if (fieldFilter === 'attention') {
      return inspection.fields.filter(
        (f) => f.status !== 'filled' && f.status !== 'already-populated' && f.status !== 'field-unavailable'
      );
    }
    // Sort attention items before field-unavailable so operators see actionable fields first
    return [...inspection.fields].sort((a, b) => {
      const rank = (s: FieldFillStatus) => {
        if (s === 'ambiguous-match' || s === 'mismatch' || s === 'validation-failed') return 0;
        if (s === 'manual-entry-required') return 1;
        if (s === 'missing-source-data') return 2;
        if (s === 'filled') return 3;
        if (s === 'already-populated' || s === 'locked') return 4;
        return 5;
      };
      return rank(a.status) - rank(b.status);
    });
  });

  onMount(() => {
    void initializeSession();
  });

  async function initializeSession(): Promise<void> {
    busy = true;
    errorMessage = '';
    try {
      const existing = await readSessionState();
      if (!existing) {
        session = null;
        return;
      }
      session = existing;
      apiBaseUrl = existing.apiBaseUrl;
      portalBaseUrl = existing.portalBaseUrl;
      await checkRemoteSession(existing);
      await loadDraftAndApplicant(existing);
      await inspectCurrentTab(false);
    } catch (err) {
      await handleAuthOrApiError(err);
    } finally {
      busy = false;
    }
  }

  async function handleAuthOrApiError(err: unknown): Promise<void> {
    if (err instanceof ExtensionApiError && (err.status === 401 || err.status === 403 || err.status === 410)) {
      await revokeAndDisconnect(session);
      resetTransientState();
      session = null;
      errorMessage = 'Extension session expired or revoked. Generate a new pairing code in Texas Portal.';
      return;
    }
    errorMessage = err instanceof Error ? err.message : 'Unexpected extension error.';
  }

  function resetTransientState(): void {
    applicantPayload = null;
    inspection = null;
    revealedKeys = {};
    overwriteSelection = {};
    statusBanner = '';
    fieldFilter = 'all';
  }

  async function loadDraftAndApplicant(activeSession: ExtensionSessionState): Promise<void> {
    const loadedDraft = await fetchExtensionDraft(activeSession);
    draft = loadedDraft;

    const currentStillValid = loadedDraft.verifiedApplicants.some((a) => a.id === selectedApplicantId);
    if (!currentStillValid) {
      selectedApplicantId = loadedDraft.verifiedApplicants[0]?.id ?? null;
    }

    if (selectedApplicantId !== null) {
      await loadApplicantSection(activeSession, selectedApplicantId, 'all');
    } else {
      applicantPayload = null;
    }
  }

  async function loadApplicantSection(
    activeSession: ExtensionSessionState,
    applicantId: number,
    section: ExtensionSectionName
  ): Promise<ExtensionApplicantPayload | null> {
    const payload = await fetchApplicantForSection(activeSession, applicantId, section);
    applicantPayload = payload;
    return payload;
  }

  async function handlePairSubmit(event: SubmitEvent): Promise<void> {
    event.preventDefault();
    if (!pairingCode.trim()) {
      errorMessage = 'Enter the pairing code generated from Texas Portal.';
      return;
    }
    busy = true;
    errorMessage = '';
    statusBanner = '';
    try {
      const nextSession = await exchangePairingCode({
        pairingCode: pairingCode.trim(),
        apiBaseUrl,
        portalBaseUrl
      });
      pairingCode = '';
      session = nextSession;
      await loadDraftAndApplicant(nextSession);
      await inspectCurrentTab(false);
      statusBanner = `Connected to draft ${nextSession.draftReferenceCode}.`;
    } catch (err) {
      errorMessage = err instanceof Error ? err.message : 'Pairing failed.';
    } finally {
      busy = false;
    }
  }

  async function handleDisconnect(): Promise<void> {
    busy = true;
    errorMessage = '';
    try {
      await revokeAndDisconnect(session);
      session = null;
      draft = null;
      selectedApplicantId = null;
      resetTransientState();
    } finally {
      busy = false;
    }
  }

  async function handleRefresh(): Promise<void> {
    if (!session) return;
    busy = true;
    errorMessage = '';
    statusBanner = '';
    try {
      await loadDraftAndApplicant(session);
      await inspectCurrentTab(false);
      statusBanner = 'Refreshed verified draft data and page status.';
    } catch (err) {
      await handleAuthOrApiError(err);
    } finally {
      busy = false;
    }
  }

  async function handleApplicantChange(newApplicantId: number): Promise<void> {
    if (!session) return;
    selectedApplicantId = newApplicantId;
    resetTransientState();
    busy = true;
    errorMessage = '';
    try {
      await loadApplicantSection(session, newApplicantId, 'all');
      await inspectCurrentTab(false);
      statusBanner = 'Switched active applicant. Review preview before filling.';
    } catch (err) {
      await handleAuthOrApiError(err);
    } finally {
      busy = false;
    }
  }

  function clearSelection(): void {
    inspection = null;
    overwriteSelection = {};
    revealedKeys = {};
    fieldFilter = 'all';
    statusBanner = 'Cleared preview and transient selection.';
  }

  function buildScopedPayload(): {
    applicantId?: number;
    draft: Partial<ExtensionDraftPayload>;
    applicant?: Partial<ExtensionApplicantPayload>;
  } {
    return {
      applicantId: selectedApplicantId ?? undefined,
      draft: draft ?? {},
      applicant: applicantPayload ?? undefined
    };
  }

  async function inspectCurrentTab(showErrors = true): Promise<void> {
    if (!session) return;
    try {
      const response = await invokeActiveTabAction(
        'preview',
        selectedApplicantId ?? undefined,
        buildScopedPayload()
      );

      if (!response.ok || !response.data) {
        inspection = null;
        if (showErrors) {
          errorMessage = response.error || 'Could not inspect active tab.';
        }
        return;
      }

      inspection = response.data;
      if (showErrors) {
        errorMessage = '';
      }
    } catch (err) {
      inspection = null;
      if (showErrors) {
        errorMessage = err instanceof Error ? err.message : 'Active tab inspection failed.';
      }
    }
  }

  async function handlePreviewFields(): Promise<void> {
    if (!session) return;
    busy = true;
    errorMessage = '';
    statusBanner = '';
    try {
      await loadDraftAndApplicant(session);
      await inspectCurrentTab(true);
      if (inspection) {
        statusBanner = `Preview ready for ${inspection.stepTitle}.`;
      }
    } catch (err) {
      await handleAuthOrApiError(err);
    } finally {
      busy = false;
    }
  }

  async function handleFillVisibleFields(): Promise<void> {
    if (!session) return;
    filling = true;
    errorMessage = '';
    statusBanner = '';
    try {
      await loadDraftAndApplicant(session);
      const overwriteFields = Object.entries(overwriteSelection)
        .filter(([, enabled]) => enabled)
        .map(([k]) => k);

      const response = await invokeActiveTabAction(
        'fill',
        selectedApplicantId ?? undefined,
        buildScopedPayload(),
        overwriteFields
      );

      if (!response.ok || !response.data) {
        errorMessage = response.error || 'Fill did not complete on the active tab.';
        return;
      }

      inspection = response.data;
      const numFilled = response.data.fields.filter((f) => f.status === 'filled').length;
      const numSkipped = response.data.fields.filter(
        (f) => f.status === 'missing-source-data' || f.status === 'field-unavailable' || f.status === 'manual-entry-required'
      ).length;
      const numConflicts = response.data.fields.filter(
        (f) => f.status === 'already-populated' || f.status === 'ambiguous-match' || f.status === 'mismatch' || f.status === 'validation-failed'
      ).length;

      statusBanner = `Done: ${numFilled} filled cleanly${numConflicts > 0 ? `, ${numConflicts} to review` : ''}.`;

      await reportExtensionActivity(session, {
        eventType: 'FieldFill',
        stepName: response.data.stepTitle,
        applicantId: selectedApplicantId ?? undefined,
        filledCount: numFilled,
        skippedCount: numSkipped,
        conflictCount: numConflicts
      }).catch(() => undefined);
    } catch (err) {
      await handleAuthOrApiError(err);
    } finally {
      filling = false;
    }
  }

  async function copyFieldValue(key: string, value: string | null): Promise<void> {
    if (!value) return;
    try {
      await navigator.clipboard.writeText(value);
      copiedKey = key;
      setTimeout(() => {
        if (copiedKey === key) copiedKey = null;
      }, 1600);
    } catch {
      errorMessage = 'Clipboard write was blocked by browser permissions.';
    }
  }

  function openTexasPortal(): void {
    const base = session?.portalBaseUrl || portalBaseUrl || getDefaultPortalBaseUrl();
    const targetUrl = session?.draftId ? `${base}/applications/${session.draftId}` : base;
    if (typeof chrome !== 'undefined' && chrome.tabs?.create) {
      void chrome.tabs.create({ url: targetUrl });
    } else {
      window.open(targetUrl, '_blank', 'noopener,noreferrer');
    }
  }

  function statusBadgeClass(status: FieldFillStatus): string {
    switch (status) {
      case 'filled':
        return 'bg-emerald-50 text-emerald-800 border-emerald-200';
      case 'already-populated':
        return 'bg-purple-50 text-[#573C96] border-purple-200';
      case 'missing-source-data':
        return 'bg-amber-50 text-amber-800 border-amber-200';
      case 'field-unavailable':
      case 'locked':
        return 'bg-slate-100 text-slate-600 border-slate-200';
      case 'ambiguous-match':
      case 'mismatch':
      case 'validation-failed':
        return 'bg-rose-50 text-rose-800 border-rose-200';
      case 'manual-entry-required':
        return 'bg-cyan-50 text-cyan-900 border-cyan-200';
    }
  }

  function statusLabel(status: FieldFillStatus): string {
    switch (status) {
      case 'filled':
        return 'Filled';
      case 'already-populated':
        return 'Already Set';
      case 'missing-source-data':
        return 'Not in Draft';
      case 'field-unavailable':
        return 'Not on Page';
      case 'locked':
        return 'Locked';
      case 'ambiguous-match':
        return 'Needs Review';
      case 'manual-entry-required':
        return 'Manual Step';
      case 'validation-failed':
        return 'Check Value';
      case 'mismatch':
        return 'Mismatch';
    }
  }

  function toggleReveal(key: string): void {
    revealedKeys = { ...revealedKeys, [key]: !revealedKeys[key] };
  }

  function formatDisplayValue(field: PlannedFieldAction): string {
    if (!field.intendedValue) return '—';
    if (field.sensitive && !revealedKeys[field.key]) {
      return field.maskedDisplayValue || maskIdentifier(field.intendedValue);
    }
    return field.selectedOptionLabel || field.intendedValue;
  }

  const quickCopyFields = $derived.by(() => {
    if (!applicantPayload && !draft) return [];
    const items: Array<{ key: string; label: string; value: string | null; sensitive?: boolean }> = [
      { key: 'copy.invitation', label: 'Invitation No', value: draft?.invitationNumber ?? null, sensitive: true },
      { key: 'copy.sponsor', label: 'Sponsor ID', value: draft?.sponsorIdentificationNumber ?? null, sensitive: true },
      { key: 'copy.firstName', label: 'First Name', value: applicantPayload?.firstName ?? null },
      { key: 'copy.lastName', label: 'Last Name', value: applicantPayload?.lastName ?? null },
      { key: 'copy.gender', label: 'Gender', value: applicantPayload?.gender ?? null },
      { key: 'copy.passport', label: 'Passport No', value: applicantPayload?.passportNumber ?? null, sensitive: true },
      { key: 'copy.dob', label: 'Date of Birth', value: applicantPayload?.dateOfBirth ?? null, sensitive: true },
      { key: 'copy.issueDate', label: 'Issue Date', value: applicantPayload?.issueDate ?? null },
      { key: 'copy.expiryDate', label: 'Expiry Date', value: applicantPayload?.expiryDate ?? null },
      { key: 'copy.phone', label: 'Phone Number', value: applicantPayload?.phoneNumber ?? draft?.customerPhone ?? null, sensitive: true },
      { key: 'copy.occupation', label: 'Occupation', value: applicantPayload?.occupation ?? null }
    ];
    return items.filter((item) => Boolean(item.value));
  });
</script>

<div class="min-h-screen bg-[#F7F6FA] text-slate-900 flex flex-col">
  <!-- Texas Travel & Tourism Brand Header -->
  <header class="bg-[#573C96] text-white px-3.5 py-2.5 border-b-[3px] border-[#13B5D3] flex items-center justify-between gap-2 shadow-xs">
    <div class="min-w-0 flex items-center gap-2.5">
      <TexasLogo height={24} />
      <div class="min-w-0">
        <h1 class="text-[13px] font-semibold tracking-tight leading-tight truncate">
          Applicator Assistant
        </h1>
        <div class="mt-0.5 flex items-center gap-1.5 text-[11px] text-purple-100">
          <span
            class={`inline-block h-1.5 w-1.5 rounded-full ${
              session ? 'bg-emerald-300' : 'bg-purple-300/70'
            }`}
          ></span>
          <span class="truncate">
            {session ? `Paired · ${session.draftReferenceCode}` : 'Ready to pair'}
          </span>
        </div>
      </div>
    </div>

    <div class="flex items-center gap-1.5 shrink-0">
      {#if session}
        <button
          type="button"
          onclick={handleRefresh}
          disabled={busy || filling}
          class="rounded-md border border-white/25 bg-white/10 px-2.5 py-1 text-[11px] font-medium text-white hover:bg-white/20 disabled:opacity-50 transition-colors cursor-pointer"
          title="Refresh data and page inspection"
        >
          Refresh
        </button>
        <button
          type="button"
          onclick={handleDisconnect}
          disabled={busy}
          class="rounded-md border border-rose-300/40 bg-rose-600/85 px-2.5 py-1 text-[11px] font-medium text-white hover:bg-rose-700 disabled:opacity-50 transition-colors cursor-pointer"
        >
          Disconnect
        </button>
      {/if}
    </div>
  </header>

  <main class="flex-1 p-3 space-y-2.5 overflow-y-auto">
    {#if errorMessage}
      <div
        class="rounded-lg border border-rose-200 border-l-4 border-l-rose-600 bg-rose-50 px-3 py-2 text-xs text-rose-900"
        role="alert"
      >
        {errorMessage}
      </div>
    {/if}

    {#if statusBanner}
      <div
        class="rounded-lg border border-emerald-200 border-l-4 border-l-emerald-600 bg-emerald-50 px-3 py-2 text-xs font-medium text-emerald-900"
      >
        {statusBanner}
      </div>
    {/if}

    {#if !session}
      <!-- Unpaired Onboarding View -->
      <section class="rounded-xl border border-slate-200 bg-white p-4 shadow-xs space-y-3.5">
        <div>
          <h2 class="text-sm font-semibold text-[#573C96]">Connect to Texas Portal</h2>
          <p class="mt-1 text-xs text-slate-600 leading-relaxed">
            Link this side panel to a verified draft so you can fill Tasheer forms accurately in one click.
          </p>
        </div>

        <ol class="rounded-lg bg-slate-50 border border-slate-200/80 p-2.5 space-y-1.5 text-[11px] text-slate-700">
          <li class="flex items-start gap-2">
            <span class="inline-flex h-4 w-4 shrink-0 items-center justify-center rounded-full bg-[#573C96] text-[10px] font-semibold text-white">1</span>
            <span>Open a verified draft in <strong>Texas Portal</strong> and click <strong>Connect Browser Extension</strong>.</span>
          </li>
          <li class="flex items-start gap-2">
            <span class="inline-flex h-4 w-4 shrink-0 items-center justify-center rounded-full bg-[#573C96] text-[10px] font-semibold text-white">2</span>
            <span>Click <strong>Approve Pairing</strong> and copy the single-use code.</span>
          </li>
          <li class="flex items-start gap-2">
            <span class="inline-flex h-4 w-4 shrink-0 items-center justify-center rounded-full bg-[#13B5D3] text-[10px] font-semibold text-white">3</span>
            <span>Paste the code below to connect securely.</span>
          </li>
        </ol>

        <form onsubmit={handlePairSubmit} class="space-y-3">
          <div>
            <div class="flex items-center justify-between">
              <label for="pairing-code" class="block text-xs font-medium text-slate-700">
                Single-Use Pairing Code
              </label>
              <button
                type="button"
                onclick={() => (showPairingCode = !showPairingCode)}
                class="text-[11px] font-medium text-[#573C96] hover:underline cursor-pointer"
              >
                {showPairingCode ? 'Hide code' : 'Show code'}
              </button>
            </div>
            <input
              id="pairing-code"
              type={showPairingCode ? 'text' : 'password'}
              autocomplete="off"
              bind:value={pairingCode}
              placeholder="e.g. A62W-HXHF"
              class="mt-1 w-full rounded-lg border border-slate-300 px-3 py-2 text-sm font-mono tracking-wider focus:border-[#573C96] focus:ring-1 focus:ring-[#573C96] focus:outline-none"
            />
          </div>

          <div>
            <button
              type="button"
              onclick={() => (showConnectionSettings = !showConnectionSettings)}
              class="text-[11px] font-medium text-slate-600 hover:text-[#573C96] underline cursor-pointer"
            >
              {showConnectionSettings ? 'Hide server settings' : 'Configure Portal / API endpoints'}
            </button>
          </div>

          {#if showConnectionSettings}
            <div class="space-y-2 rounded-lg border border-slate-200 bg-slate-50 p-2.5">
              <div>
                <label for="api-url" class="block text-[11px] font-medium text-slate-700">API Base URL</label>
                <input
                  id="api-url"
                  type="url"
                  bind:value={apiBaseUrl}
                  class="mt-0.5 w-full rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-xs focus:border-[#573C96] focus:outline-none"
                />
              </div>
              <div>
                <label for="portal-url" class="block text-[11px] font-medium text-slate-700">Portal URL</label>
                <input
                  id="portal-url"
                  type="url"
                  bind:value={portalBaseUrl}
                  class="mt-0.5 w-full rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-xs focus:border-[#573C96] focus:outline-none"
                />
              </div>
            </div>
          {/if}

          <button
            type="submit"
            disabled={busy}
            class="w-full rounded-lg bg-[#573C96] px-3 py-2.5 text-xs font-semibold text-white hover:bg-[#452E7A] disabled:opacity-50 transition-colors cursor-pointer"
          >
            {busy ? 'Connecting...' : 'Pair Extension'}
          </button>
        </form>

        <div class="border-t border-slate-200 pt-2.5 flex items-center justify-between text-xs">
          <span class="text-slate-500">Need a code?</span>
          <button type="button" onclick={openTexasPortal} class="font-semibold text-[#573C96] hover:text-[#452E7A] hover:underline cursor-pointer">
            Open Texas Portal →
          </button>
        </div>
      </section>
    {:else}
      <!-- Application Summary Card -->
      <section class="rounded-xl border border-slate-200 bg-white p-3 shadow-xs space-y-2.5">
        <div class="flex items-start justify-between gap-2">
          <div class="min-w-0">
            <div class="flex items-center gap-1.5">
              <span class="text-xs font-bold text-[#573C96]">
                {draft?.referenceCode || session.draftReferenceCode}
              </span>
              {#if draft?.appliedPresetName || session.appliedPresetName}
                <span class="rounded bg-purple-50 border border-purple-200 px-1.5 py-0.5 text-[10px] font-medium text-[#573C96] truncate max-w-[165px]">
                  {draft?.appliedPresetName || session.appliedPresetName}
                </span>
              {/if}
            </div>
            <div class="text-[11px] text-slate-500 mt-0.5">
              {draft?.targetType === 'SaudiVfs' ? 'Saudi VFS (Tasheer)' : draft?.targetType || session.targetType}
            </div>
          </div>
          <button
            type="button"
            onclick={openTexasPortal}
            class="shrink-0 rounded-md border border-slate-300 bg-white px-2.5 py-1 text-[11px] font-medium text-[#573C96] hover:bg-purple-50/50 hover:border-[#573C96] transition-colors cursor-pointer"
          >
            Open Portal
          </button>
        </div>

        {#if draft?.hasUnverifiedApplicants}
          <div class="rounded-md border border-amber-200 bg-amber-50 px-2.5 py-1.5 text-[11px] text-amber-900">
            Only human-verified applicants appear here ({draft.verifiedApplicantCount} of {draft.applicantCount} verified).
          </div>
        {/if}

        <div>
          <label for="applicant-select" class="block text-[11px] font-medium text-slate-600 mb-1">
            Active Applicant ({draft?.verifiedApplicantCount ?? 0} verified)
          </label>
          {#if draft && draft.verifiedApplicants.length > 0}
            <select
              id="applicant-select"
              value={selectedApplicantId ?? ''}
              onchange={(e) => handleApplicantChange(Number((e.currentTarget as HTMLSelectElement).value))}
              class="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-900 focus:border-[#573C96] focus:outline-none"
            >
              {#each draft.verifiedApplicants as applicant (applicant.id)}
                <option value={applicant.id}>
                  #{applicant.sortOrder + 1} · {applicant.displayName} ({applicant.maskedPassportNumber})
                </option>
              {/each}
            </select>
            {#if selectedApplicantSummary}
              <div class="mt-1.5 flex flex-wrap items-center gap-1.5 text-[11px]">
                <span class="rounded-md bg-emerald-50 border border-emerald-200 px-1.5 py-0.5 font-medium text-emerald-800">
                  Verified
                </span>
                {#if selectedApplicantSummary.mrzVerified}
                  <span class="rounded-md bg-cyan-50 border border-cyan-200 px-1.5 py-0.5 font-medium text-cyan-900">
                    MRZ Valid
                  </span>
                {/if}
                <span class="text-slate-600">
                  {selectedApplicantSummary.nationality || selectedApplicantSummary.nationalityCode || 'Nationality unset'}
                </span>
              </div>
            {/if}
          {:else}
            <div class="rounded-md border border-amber-200 bg-amber-50 px-2.5 py-2 text-xs text-amber-800">
              No human-verified applicants in this draft yet. Verify inside Texas Portal first.
            </div>
          {/if}
        </div>
      </section>

      <!-- Active Tasheer Page & Assisted Fill Controls -->
      <section class="rounded-xl border border-slate-200 bg-white p-3 shadow-xs space-y-2.5">
        <div class="flex items-center justify-between gap-2">
          <div>
            <div class="text-[10px] uppercase tracking-wider font-semibold text-slate-500">Current Tasheer Page</div>
            <div class="text-xs font-semibold text-[#573C96]">
              {inspection ? inspection.stepTitle : 'Click Detect Section or Fill'}
            </div>
          </div>
          <button
            type="button"
            onclick={clearSelection}
            class="text-[11px] font-medium text-slate-500 hover:text-[#573C96] underline cursor-pointer"
          >
            Clear
          </button>
        </div>

        {#if inspection?.manualNotice}
          <div class="rounded-md border border-cyan-200 bg-cyan-50/70 px-2.5 py-2 text-[11px] text-cyan-950">
            {inspection.manualNotice}
          </div>
        {/if}

        <div class="grid grid-cols-2 gap-2">
          <button
            type="button"
            onclick={handleFillVisibleFields}
            disabled={filling || busy || !applicantPayload || Boolean(inspection?.isManualOnlyStep)}
            class="col-span-2 rounded-lg bg-[#573C96] px-3 py-2.5 text-xs font-semibold text-white shadow-xs hover:bg-[#452E7A] focus:ring-2 focus:ring-[#13B5D3] disabled:opacity-45 disabled:cursor-not-allowed transition-colors cursor-pointer"
          >
            {filling ? 'Filling Form Fields...' : 'Fill Visible Fields'}
          </button>
          <button
            type="button"
            onclick={handlePreviewFields}
            disabled={busy || filling}
            class="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-purple-50/50 hover:border-[#573C96] disabled:opacity-50 transition-colors cursor-pointer"
          >
            Preview Fields
          </button>
          <button
            type="button"
            onclick={() => inspectCurrentTab(true)}
            disabled={busy || filling}
            class="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-purple-50/50 hover:border-[#573C96] disabled:opacity-50 transition-colors cursor-pointer"
          >
            Detect Section
          </button>
        </div>

        {#if inspection && inspection.fields.length > 0}
          <!-- Operator Filter Tabs -->
          <div class="flex items-center gap-1 pt-1 border-t border-slate-200">
            <button
              type="button"
              onclick={() => (fieldFilter = 'all')}
              class={`rounded-md px-2 py-1 text-[11px] font-medium transition-colors cursor-pointer ${
                fieldFilter === 'all'
                  ? 'bg-[#573C96] text-white'
                  : 'bg-slate-100 text-slate-700 hover:bg-slate-200'
              }`}
            >
              All ({inspection.fields.length})
            </button>
            <button
              type="button"
              onclick={() => (fieldFilter = 'attention')}
              class={`rounded-md px-2 py-1 text-[11px] font-medium transition-colors cursor-pointer ${
                fieldFilter === 'attention'
                  ? 'bg-amber-600 text-white'
                  : 'bg-slate-100 text-slate-700 hover:bg-slate-200'
              }`}
            >
              Needs Action ({attentionCount})
            </button>
            <button
              type="button"
              onclick={() => (fieldFilter = 'filled')}
              class={`rounded-md px-2 py-1 text-[11px] font-medium transition-colors cursor-pointer ${
                fieldFilter === 'filled'
                  ? 'bg-emerald-700 text-white'
                  : 'bg-slate-100 text-slate-700 hover:bg-slate-200'
              }`}
            >
              Done ({filledCount})
            </button>
          </div>

          <div class="space-y-1.5 max-h-72 overflow-y-auto pr-0.5">
            {#each visibleInspectionFields as field (field.key)}
              <div class="rounded-lg border border-slate-200 bg-slate-50/70 px-2.5 py-2 space-y-1">
                <div class="flex items-start justify-between gap-2">
                  <span class="text-xs font-medium text-slate-800">{field.label}</span>
                  <span class={`shrink-0 rounded-md border px-1.5 py-0.5 text-[10px] font-semibold ${statusBadgeClass(field.status)}`}>
                    {statusLabel(field.status)}
                  </span>
                </div>

                {#if field.kind !== 'manual-only'}
                  <div class="flex items-center justify-between gap-2 text-[11px] text-slate-600">
                    <span class="font-mono truncate">{formatDisplayValue(field)}</span>
                    <div class="flex items-center gap-1 shrink-0">
                      {#if field.sensitive && field.intendedValue}
                        <button
                          type="button"
                          onclick={() => toggleReveal(field.key)}
                          class="rounded border border-slate-200 bg-white px-1.5 py-0.5 text-[10px] text-slate-700 hover:bg-slate-100 cursor-pointer"
                        >
                          {revealedKeys[field.key] ? 'Hide' : 'Show'}
                        </button>
                      {/if}
                      {#if field.intendedValue}
                        <button
                          type="button"
                          onclick={() => copyFieldValue(field.key, field.intendedValue)}
                          class="rounded border border-slate-200 bg-white px-1.5 py-0.5 text-[10px] font-medium text-[#573C96] hover:bg-purple-50 cursor-pointer"
                        >
                          {copiedKey === field.key ? 'Copied ✓' : 'Copy'}
                        </button>
                      {/if}
                    </div>
                  </div>
                {/if}

                {#if field.reason}
                  <div class="text-[10px] text-slate-500">{field.reason}</div>
                {/if}

                {#if field.status === 'already-populated' && field.kind !== 'compare-only' && field.existingValue !== field.intendedValue}
                  <label class="flex items-center gap-1.5 text-[10px] text-slate-700 pt-0.5 cursor-pointer">
                    <input
                      type="checkbox"
                      checked={Boolean(overwriteSelection[field.key])}
                      onchange={(e) => {
                        overwriteSelection = {
                          ...overwriteSelection,
                          [field.key]: (e.currentTarget as HTMLInputElement).checked
                        };
                      }}
                    />
                    Overwrite existing field on next fill
                  </label>
                {/if}
              </div>
            {/each}
          </div>
        {/if}
      </section>

      <!-- Manual Copy Fallback Panel -->
      {#if quickCopyFields.length > 0}
        <section class="rounded-xl border border-slate-200 bg-white p-3 shadow-xs space-y-2">
          <button
            type="button"
            onclick={() => (quickCopyExpanded = !quickCopyExpanded)}
            class="w-full flex items-center justify-between text-xs font-semibold text-[#573C96] cursor-pointer"
          >
            <span>Quick Copy Verified Details ({quickCopyFields.length})</span>
            <span class="text-[11px] font-medium text-slate-500">{quickCopyExpanded ? 'Hide' : 'Show'}</span>
          </button>

          {#if quickCopyExpanded}
            <div class="space-y-1.5 pt-1">
              {#each quickCopyFields as item (item.key)}
                <div class="flex items-center justify-between gap-2 rounded-lg border border-slate-100 bg-slate-50 px-2.5 py-1.5">
                  <div class="min-w-0">
                    <div class="text-[10px] font-medium text-slate-500">{item.label}</div>
                    <div class="text-xs font-mono text-slate-800 truncate">
                      {item.sensitive && !revealedKeys[item.key] ? maskIdentifier(item.value) : item.value}
                    </div>
                  </div>
                  <div class="flex items-center gap-1 shrink-0">
                    {#if item.sensitive}
                      <button
                        type="button"
                        onclick={() => toggleReveal(item.key)}
                        class="rounded border border-slate-200 bg-white px-1.5 py-0.5 text-[10px] text-slate-600 hover:bg-slate-100 cursor-pointer"
                      >
                        {revealedKeys[item.key] ? 'Hide' : 'Show'}
                      </button>
                    {/if}
                    <button
                      type="button"
                      onclick={() => copyFieldValue(item.key, item.value)}
                      class="rounded border border-slate-300 bg-white px-2 py-0.5 text-[10px] font-medium text-[#573C96] hover:border-[#573C96] hover:bg-purple-50/40 cursor-pointer"
                    >
                      {copiedKey === item.key ? 'Copied ✓' : 'Copy'}
                    </button>
                  </div>
                </div>
              {/each}
            </div>
          {/if}
        </section>
      {/if}
    {/if}
  </main>

  <footer class="border-t border-slate-200 bg-white px-3.5 py-2 text-[10px] text-slate-500 flex items-center justify-between gap-2">
    <span>Texas Travel & Tourism · Turnstile & payment stay manual.</span>
    <span class="font-mono text-slate-400">v1.0.4</span>
  </footer>
</div>
