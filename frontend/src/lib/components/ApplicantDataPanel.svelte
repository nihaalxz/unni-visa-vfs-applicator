<script lang="ts">
	import { api, type ApplicatorApplicant, type ApplicatorDraftDetail } from '$lib/api';
	import {
		formatPassportDate,
		splitPassportDate,
		type DateFormatStyle
	} from '$lib/portalUtils';
	import CopyableField from './CopyableField.svelte';
	import { CheckCircle2, AlertTriangle, Download, UserCheck, Eye, X } from 'lucide-svelte';

	interface Props {
		draft: ApplicatorDraftDetail;
		selectedApplicantId: number | null;
		dirtyApplicantIds?: Set<number>;
		onSelectApplicant: (applicantId: number) => void;
	}

	let {
		draft,
		selectedApplicantId,
		dirtyApplicantIds = new Set<number>(),
		onSelectApplicant
	}: Props = $props();

	let dateFormat = $state<DateFormatStyle>('DD/MM/YYYY');
	let downloadingPassport = $state(false);
	let viewingPassport = $state(false);
	let downloadError = $state('');
	let downloadSuccess = $state('');
	let passportPreview = $state<{
		url: string;
		fileName: string;
		isPdf: boolean;
	} | null>(null);

	function closePassportPreview() {
		if (passportPreview) {
			URL.revokeObjectURL(passportPreview.url);
			passportPreview = null;
		}
	}

	async function handleViewPassport(app: ApplicatorApplicant) {
		viewingPassport = true;
		downloadError = '';
		try {
			const { blob, fileName, contentType } = await api.downloadPassport(draft.id, app.id);
			closePassportPreview();
			const url = URL.createObjectURL(blob);
			const isPdf =
				contentType.toLowerCase().includes('pdf') ||
				fileName.toLowerCase().endsWith('.pdf');
			passportPreview = { url, fileName, isPdf };
		} catch (err) {
			downloadError = err instanceof Error ? err.message : 'Unable to preview passport file.';
		} finally {
			viewingPassport = false;
		}
	}

	const isPrintAndPay = $derived(draft.targetType === 'BahrainVisaPayPrint');

	const selectedApplicant = $derived.by<ApplicatorApplicant | null>(() => {
		if (draft.applicants.length === 0) return null;
		return (
			draft.applicants.find((a) => a.id === selectedApplicantId) ??
			draft.applicants[0]
		);
	});

	const fullName = $derived.by(() => {
		if (!selectedApplicant) return '';
		return [selectedApplicant.firstName, selectedApplicant.lastName]
			.filter((part) => Boolean(part && part.trim()))
			.join(' ');
	});

	function buildDateFormatChipsOnly(isoDate: string | null | undefined) {
		const split = splitPassportDate(isoDate);
		if (!split) return [];
		const chips: { label: string; value: string }[] = [];
		const formats: DateFormatStyle[] = ['DD/MM/YYYY', 'YYYY-MM-DD', 'DD-MM-YYYY'];
		for (const fmt of formats) {
			if (fmt !== dateFormat) {
				chips.push({ label: fmt, value: formatPassportDate(isoDate, fmt) });
			}
		}
		chips.push(
			{ label: 'Day', value: split.day },
			{ label: 'Month', value: split.month },
			{ label: 'Month Name', value: split.monthName },
			{ label: 'Year', value: split.year }
		);
		return chips;
	}

	async function handleDownloadPassport(app: ApplicatorApplicant) {
		downloadingPassport = true;
		downloadError = '';
		downloadSuccess = '';
		try {
			const { blob, fileName } = await api.downloadPassport(draft.id, app.id);
			const url = URL.createObjectURL(blob);
			const anchor = document.createElement('a');
			anchor.href = url;
			anchor.download = fileName;
			document.body.appendChild(anchor);
			anchor.click();
			anchor.remove();
			URL.revokeObjectURL(url);
			downloadSuccess = `Downloaded ${fileName} for portal upload.`;
		} catch (err) {
			downloadError = err instanceof Error ? err.message : 'Unable to download passport file.';
		} finally {
			downloadingPassport = false;
		}
	}
</script>

<div class="rounded-lg border border-slate-200 bg-white p-4 space-y-4">
	<div class="flex flex-wrap items-center justify-between gap-3">
		<div>
			<h3 class="text-sm font-semibold text-slate-900">Verified Applicant & Portal Data</h3>
			<p class="text-xs text-slate-600">
				Copy individual verified fields into the official portal tab on demand.
			</p>
		</div>

		<div class="flex items-center gap-1.5" role="group" aria-label="Preferred date copy format">
			<span class="text-xs text-slate-600 mr-1">Date format:</span>
			{#each (['DD/MM/YYYY', 'YYYY-MM-DD', 'DD-MM-YYYY'] as DateFormatStyle[]) as fmt (fmt)}
				<button
					type="button"
					onclick={() => (dateFormat = fmt)}
					class="rounded border px-2 py-1 text-xs font-medium cursor-pointer transition-colors {dateFormat === fmt
						? 'border-slate-900 bg-slate-900 text-white'
						: 'border-slate-300 bg-white text-slate-700 hover:bg-slate-50'}"
				>
					{fmt}
				</button>
			{/each}
		</div>
	</div>

	{#if draft.applicants.length === 0}
		<div class="rounded-md border border-dashed border-slate-300 bg-slate-50 p-6 text-center text-sm text-slate-600">
			Upload and confirm a passport on the left panel to populate copyable applicant fields here.
		</div>
	{:else if selectedApplicant}
		{#if draft.applicants.length > 1}
			<div class="flex flex-wrap items-center gap-2 pb-1" role="tablist" aria-label="Select applicant">
				{#each draft.applicants as app, idx (app.id)}
					<button
						type="button"
						role="tab"
						aria-selected={app.id === selectedApplicant.id}
						onclick={() => onSelectApplicant(app.id)}
						class="inline-flex items-center gap-1.5 rounded-md border px-3 py-1.5 text-xs font-semibold cursor-pointer transition-colors {app.id === selectedApplicant.id
							? 'border-sky-700 bg-sky-700 text-white'
							: 'border-slate-300 bg-white text-slate-800 hover:bg-slate-50'}"
					>
						<span>Applicant {idx + 1}: {[app.firstName, app.lastName].filter(Boolean).join(' ') || `Passport #${idx + 1}`}</span>
					</button>
				{/each}
			</div>
		{/if}

		<!-- Selected applicant status bar + Passport download -->
		<div class="flex flex-wrap items-center justify-between gap-2 rounded-md border border-slate-200 bg-slate-50 px-3.5 py-2.5">
			<div class="flex flex-wrap items-center gap-2">
				<span class="text-xs font-semibold text-slate-900">
					Active Applicant: {fullName || `Applicant #${selectedApplicant.sortOrder}`}
				</span>
				{#if selectedApplicant.isHumanVerified}
					<span class="inline-flex items-center gap-1 rounded-full bg-emerald-50 border border-emerald-200 px-2 py-0.5 text-[11px] font-medium text-emerald-800">
						<UserCheck class="w-3 h-3" />
						Human Verified
					</span>
				{:else}
					<span class="inline-flex items-center gap-1 rounded-full bg-amber-50 border border-amber-200 px-2 py-0.5 text-[11px] font-medium text-amber-800">
						<AlertTriangle class="w-3 h-3" />
						Pending Confirmation
					</span>
				{/if}
				{#if selectedApplicant.mrzVerified}
					<span class="inline-flex items-center gap-1 rounded-full bg-emerald-50 border border-emerald-200 px-2 py-0.5 text-[11px] font-medium text-emerald-800">
						<CheckCircle2 class="w-3 h-3" />
						MRZ Valid
					</span>
				{/if}
				{#if dirtyApplicantIds.has(selectedApplicant.id)}
					<span class="text-[11px] font-medium text-amber-800">
						(Unsaved edits on left panel — click Save to update copy values)
					</span>
				{/if}
			</div>

			{#if selectedApplicant.passportFileName}
				<div class="flex flex-wrap items-center gap-2">
					<button
						type="button"
						disabled={viewingPassport}
						onclick={() => handleViewPassport(selectedApplicant)}
						class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-100 disabled:opacity-60 cursor-pointer"
					>
						<Eye class="w-3.5 h-3.5" />
						{viewingPassport ? 'Loading...' : 'View Passport'}
					</button>
					<button
						type="button"
						disabled={downloadingPassport}
						onclick={() => handleDownloadPassport(selectedApplicant)}
						class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-100 disabled:opacity-60 cursor-pointer"
					>
						<Download class="w-3.5 h-3.5" />
						{downloadingPassport ? 'Downloading...' : 'Download Original Passport'}
					</button>
				</div>
			{/if}
		</div>

		{#if downloadError}
			<div class="rounded-md border border-rose-200 bg-rose-50 px-3 py-2 text-xs text-rose-700">
				{downloadError}
			</div>
		{/if}

		{#if downloadSuccess}
			<div class="rounded-md border border-emerald-200 bg-emerald-50 px-3 py-2 text-xs text-emerald-800">
				{downloadSuccess} Remove the temporary local passport file after uploading it to the official portal.
			</div>
		{/if}

		<!-- Copyable Applicant & Draft Fields Grid -->
		<div class="grid grid-cols-1 md:grid-cols-2 gap-2.5" data-extension-ready="applicant-fields">
			{#if isPrintAndPay}
				<CopyableField label="Govt Application Reference No." value={draft.externalReferenceNo} />
				<CopyableField label="Passport Number" value={selectedApplicant.passportNumber} />
				<CopyableField
					label="Date of Birth"
					value={formatPassportDate(selectedApplicant.dateOfBirth, dateFormat)}
					extraChips={buildDateFormatChipsOnly(selectedApplicant.dateOfBirth)}
				/>
			{:else}
				<CopyableField label="First Name" value={selectedApplicant.firstName} />
			<CopyableField label="Father's / Second Name" value={selectedApplicant.secondName} />
			<CopyableField label="Grandfather's / Other Name" value={selectedApplicant.otherName} />
			<CopyableField label="Last Name" value={selectedApplicant.lastName} />
			<CopyableField label="Full Name" value={fullName} />
			<CopyableField label="Passport Number" value={selectedApplicant.passportNumber} />

			<CopyableField
				label="Date of Birth"
				value={formatPassportDate(selectedApplicant.dateOfBirth, dateFormat)}
				extraChips={buildDateFormatChipsOnly(selectedApplicant.dateOfBirth)}
			/>
			<CopyableField label="Place of Birth" value={selectedApplicant.placeOfBirth} />
			<CopyableField
				label="Passport Issue Date"
				value={formatPassportDate(selectedApplicant.issueDate, dateFormat)}
				extraChips={buildDateFormatChipsOnly(selectedApplicant.issueDate)}
			/>
			<CopyableField label="Place of Issue" value={selectedApplicant.placeOfIssue} />
			<CopyableField
				label="Passport Expiry Date"
				value={formatPassportDate(selectedApplicant.expiryDate, dateFormat)}
				extraChips={buildDateFormatChipsOnly(selectedApplicant.expiryDate)}
			/>
			<CopyableField label="Passport Type" value={selectedApplicant.passportType} />

			<CopyableField label="Nationality" value={selectedApplicant.nationality} />
			<CopyableField label="Issuing Country" value={selectedApplicant.issuingCountryCode} />
			<CopyableField label="Gender" value={selectedApplicant.gender} />
			<CopyableField label="Marital Status" value={selectedApplicant.maritalStatus} />
			<CopyableField label="Religion" value={selectedApplicant.religion} />
			<CopyableField
				label="Arabic Passport"
				value={selectedApplicant.hasArabicPassport === true ? 'Yes' : selectedApplicant.hasArabicPassport === false ? 'No' : ''}
			/>

			<CopyableField label="Occupation" value={selectedApplicant.occupation} />
			<CopyableField label="Qualification" value={selectedApplicant.qualification} />
			<CopyableField label="Source of Degree" value={selectedApplicant.sourceOfDegree} />

			<CopyableField label="Customer Email" value={selectedApplicant.email || draft.customerEmail} />
			<CopyableField
				label="Customer Phone"
				value={[selectedApplicant.phoneCountryCode, selectedApplicant.phoneNumber || draft.customerPhone].filter(Boolean).join(' ')}
			/>
			<CopyableField label="Visa Category" value={draft.visaType || draft.visaCategory} />
			<CopyableField label="VFS Center" value={draft.vfsCenter} />
			<CopyableField label="Application Country" value={draft.applicationCountryCode} />
			<CopyableField label="Saudi Mission" value={draft.saudiMission} />
			<CopyableField label="Entry Count" value={draft.entryCount} />
			<CopyableField label="Visa Validity" value={draft.visaValidity} />
			<CopyableField label="Application For" value={draft.applicationFor} />
			<CopyableField label="Invitation / Pre-approval No." value={draft.invitationNumber} />
			<CopyableField label="Sponsor ID / CR No." value={draft.sponsorIdentificationNumber} />
			<CopyableField label="Port of Entry" value={selectedApplicant.portOfEntry || draft.portOfEntry} />
			<CopyableField label="Purpose of Visit" value={selectedApplicant.purposeOfVisit || draft.purposeOfVisit} />
			<CopyableField label="Transport Mode" value={selectedApplicant.transportMode || draft.transportMode} />
			<CopyableField label="City" value={selectedApplicant.city} />
			<CopyableField label="District / Area" value={selectedApplicant.district} />
			<CopyableField label="Address Line 1" value={selectedApplicant.addressLine1} />
			<CopyableField label="Address Line 2" value={selectedApplicant.addressLine2} />
			<CopyableField label="Postal Code" value={selectedApplicant.postalCode} />
			{/if}
		</div>
	{/if}
</div>

{#if passportPreview}
	<div
		role="dialog"
		aria-modal="true"
		aria-label="Passport Preview"
		class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/70 p-4"
	>
		<div class="w-full max-w-4xl max-h-[90vh] bg-white rounded-lg border border-slate-200 shadow-xl flex flex-col overflow-hidden">
			<div class="flex items-center justify-between gap-3 px-4 py-3 border-b border-slate-200">
				<div class="min-w-0">
					<h3 class="text-sm font-semibold text-slate-900 truncate">Passport Document Preview</h3>
					<p class="text-xs text-slate-600 truncate">{passportPreview.fileName}</p>
				</div>
				<button
					type="button"
					onclick={closePassportPreview}
					class="inline-flex items-center gap-1 rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-semibold text-slate-700 hover:bg-slate-50 cursor-pointer shrink-0"
				>
					<X class="w-3.5 h-3.5" />
					Close
				</button>
			</div>
			<div class="flex-1 overflow-auto bg-slate-100 p-4 flex items-center justify-center min-h-[400px]">
				{#if passportPreview.isPdf}
					<iframe
						src={passportPreview.url}
						title="Uploaded Passport PDF"
						class="w-full h-[72vh] rounded border border-slate-200 bg-white"
					></iframe>
				{:else}
					<img
						src={passportPreview.url}
						alt="Uploaded Passport Preview"
						class="max-w-full max-h-[75vh] object-contain rounded border border-slate-200 bg-white shadow-xs"
					/>
				{/if}
			</div>
		</div>
	</div>
{/if}
