<script lang="ts">
	import type { ApplicatorDraftDetail } from '$lib/api';
	import {
		PauseCircle,
		CheckCircle2,
		CreditCard,
		Eye,
		XCircle
	} from 'lucide-svelte';

	type StepAction = 'PauseForHuman' | 'MarkFinalReview' | 'MarkPayment' | 'Complete' | 'Cancel';

	interface Props {
		draft: ApplicatorDraftDetail;
		busy?: boolean;
		externalReferenceNo: string;
		onExternalReferenceChange: (val: string) => void;
		onStep: (action: StepAction, extra?: { externalReferenceNo?: string }) => void;
	}

	let {
		draft,
		busy = false,
		externalReferenceNo,
		onExternalReferenceChange,
		onStep
	}: Props = $props();

	let showCompleteBox = $state(false);
	let showCancelConfirm = $state(false);

	const isTerminal = $derived(
		draft.stage === 'Completed' || draft.stage === 'Cancelled'
	);
</script>

<div class="rounded-lg border border-slate-200 bg-white p-4 space-y-3">
	<div>
		<h3 class="text-sm font-semibold text-slate-900">Application Workflow Progress</h3>
		<p class="text-xs text-slate-600">
			Update the application stage manually as you progress in your local browser tab.
		</p>
	</div>

	{#if draft.pauseReason}
		<div class="rounded-md border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-900 flex items-center gap-2">
			<PauseCircle class="w-4 h-4 shrink-0 text-amber-700" />
			<span>{draft.pauseReason}</span>
		</div>
	{/if}

	{#if isTerminal}
		<div class="rounded-md border border-slate-200 bg-slate-50 px-3.5 py-2.5 text-xs text-slate-700">
			{#if draft.stage === 'Completed'}
				Application is marked <strong>Submitted</strong>.
				{#if draft.externalReferenceNo}
					Reference: <strong>{draft.externalReferenceNo}</strong>.
				{/if}
			{:else}
				Application is marked <strong>Cancelled</strong>. Further stage changes are locked.
			{/if}
		</div>
	{:else}
		<div class="flex flex-wrap items-center gap-2">
			<button
				type="button"
				disabled={busy}
				onclick={() => onStep('PauseForHuman')}
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-slate-800 hover:bg-slate-50 disabled:opacity-60 cursor-pointer"
			>
				<PauseCircle class="w-3.5 h-3.5 text-amber-700" />
				Mark Waiting for Human Action
			</button>

			<button
				type="button"
				disabled={busy}
				onclick={() => onStep('MarkFinalReview')}
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-slate-800 hover:bg-slate-50 disabled:opacity-60 cursor-pointer"
			>
				<Eye class="w-3.5 h-3.5 text-sky-700" />
				Mark Ready for Final Review
			</button>

			<button
				type="button"
				disabled={busy}
				onclick={() => onStep('MarkPayment')}
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-slate-800 hover:bg-slate-50 disabled:opacity-60 cursor-pointer"
			>
				<CreditCard class="w-3.5 h-3.5 text-slate-700" />
				Mark Waiting for Payment
			</button>

			<button
				type="button"
				disabled={busy}
				onclick={() => {
					showCompleteBox = !showCompleteBox;
					showCancelConfirm = false;
				}}
				class="inline-flex items-center gap-1.5 rounded-md border border-emerald-300 bg-emerald-50 px-3 py-2 text-xs font-semibold text-emerald-800 hover:bg-emerald-100 disabled:opacity-60 cursor-pointer"
			>
				<CheckCircle2 class="w-3.5 h-3.5" />
				Mark Submitted
			</button>

			<button
				type="button"
				disabled={busy}
				onclick={() => {
					showCancelConfirm = !showCancelConfirm;
					showCompleteBox = false;
				}}
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-rose-700 hover:bg-rose-50 disabled:opacity-60 cursor-pointer"
			>
				<XCircle class="w-3.5 h-3.5" />
				Cancel Application
			</button>
		</div>

		{#if showCompleteBox}
			<div class="rounded-md border border-emerald-200 bg-emerald-50 p-3 flex flex-wrap items-center gap-2">
				<input
					type="text"
					placeholder="Optional Gov / VFS Reference Number"
					value={externalReferenceNo}
					oninput={(e) => onExternalReferenceChange((e.currentTarget as HTMLInputElement).value)}
					class="flex-1 min-w-[200px] rounded-md border border-emerald-300 bg-white px-3 py-1.5 text-sm"
				/>
				<button
					type="button"
					disabled={busy}
					onclick={() => {
						showCompleteBox = false;
						onStep('Complete', { externalReferenceNo });
					}}
					class="rounded-md bg-emerald-700 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 disabled:opacity-60 cursor-pointer"
				>
					Confirm Completed
				</button>
			</div>
		{/if}

		{#if showCancelConfirm}
			<div class="rounded-md border border-rose-200 bg-rose-50 p-3 flex flex-wrap items-center justify-between gap-2">
				<span class="text-xs text-rose-800">
					Confirm cancelling this draft? Completed or cancelled applications cannot be reopened.
				</span>
				<div class="flex items-center gap-2">
					<button
						type="button"
						onclick={() => (showCancelConfirm = false)}
						class="rounded-md border border-slate-300 bg-white px-3 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
					>
						Keep Draft
					</button>
					<button
						type="button"
						disabled={busy}
						onclick={() => {
							showCancelConfirm = false;
							onStep('Cancel');
						}}
						class="rounded-md bg-rose-700 px-3 py-1 text-xs font-semibold text-white hover:bg-rose-800 disabled:opacity-60 cursor-pointer"
					>
						Confirm Cancel
					</button>
				</div>
			</div>
		{/if}
	{/if}
</div>
