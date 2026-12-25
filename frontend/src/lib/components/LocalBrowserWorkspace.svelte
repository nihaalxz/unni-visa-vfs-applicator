<script lang="ts">
	import { targetLabel, type ApplicatorDraftDetail } from '$lib/api';
	import ExternalPortalLauncher from './ExternalPortalLauncher.svelte';
	import ExtensionConnectPanel from './ExtensionConnectPanel.svelte';
	import ApplicantDataPanel from './ApplicantDataPanel.svelte';
	import ApplicationProgressPanel from './ApplicationProgressPanel.svelte';

	type LocalStepAction = 'PauseForHuman' | 'MarkFinalReview' | 'MarkPayment' | 'Complete' | 'Cancel';

	interface Props {
		draft: ApplicatorDraftDetail;
		selectedApplicantId: number | null;
		dirtyApplicantIds?: Set<number>;
		busy?: boolean;
		externalReferenceNo: string;
		onSelectApplicant: (applicantId: number) => void;
		onExternalReferenceChange: (val: string) => void;
		onStep: (action: LocalStepAction, extra?: { externalReferenceNo?: string }) => void;
		onRefreshDraft?: () => void;
	}

	let {
		draft,
		selectedApplicantId,
		dirtyApplicantIds = new Set<number>(),
		busy = false,
		externalReferenceNo,
		onSelectApplicant,
		onExternalReferenceChange,
		onStep,
		onRefreshDraft
	}: Props = $props();

	const hasVerifiedApplicant = $derived(
		draft.applicants.some((a) => a.isHumanVerified)
	);
</script>

<div class="space-y-4" data-browser-mode="LocalBrowser" data-target-type={draft.targetType}>
	<ExternalPortalLauncher
		targetType={draft.targetType}
		targetLabelText={targetLabel(draft.targetType)}
		portalUrl={draft.targetPortalUrl}
	/>

	<ExtensionConnectPanel
		draftId={draft.id}
		{hasVerifiedApplicant}
		onRefreshData={onRefreshDraft}
	/>

	<ApplicantDataPanel
		{draft}
		{selectedApplicantId}
		{dirtyApplicantIds}
		{onSelectApplicant}
	/>

	<ApplicationProgressPanel
		{draft}
		{busy}
		{externalReferenceNo}
		{onExternalReferenceChange}
		{onStep}
	/>
</div>
