<script lang="ts">
	import type { ApplicatorApplicant } from '$lib/api';
	import { Upload, Save, CheckCircle2, AlertTriangle, Trash2, ShieldAlert } from 'lucide-svelte';

	export interface ApplicantEditBuffer {
		prefix: string;
		firstName: string;
		secondName: string;
		otherName: string;
		lastName: string;
		passportNumber: string;
		dateOfBirth: string;
		issueDate: string;
		expiryDate: string;
		placeOfBirth: string;
		placeOfIssue: string;
		passportType: string;
		hasArabicPassport: '' | 'true' | 'false';
		nationalityCode: string;
		nationality: string;
		issuingCountryCode: string;
		gender: string;
		maritalStatus: string;
		religion: string;
		occupation: string;
		qualification: string;
		sourceOfDegree: string;
		phoneCountryCode: string;
		phoneNumber: string;
		email: string;
		portOfEntry: string;
		purposeOfVisit: string;
		transportMode: string;
		city: string;
		district: string;
		addressLine1: string;
		addressLine2: string;
		postalCode: string;
		isHumanVerified: boolean;
	}

	interface Props {
		applicant: ApplicatorApplicant;
		edit: ApplicantEditBuffer;
		isSaudiVfs: boolean;
		targetType?: string;
		isDirty: boolean;
		saving?: boolean;
		uploadingExtraPage?: boolean;
		externalRef?: string;
		onExternalRefChange?: (val: string) => void;
		draftDefaults: {
			portOfEntry?: string | null;
			purposeOfVisit?: string | null;
			transportMode?: string | null;
			customerEmail?: string | null;
			customerPhone?: string | null;
		};
		onMarkDirty: () => void;
		onSaveProgress: () => void;
		onConfirmVerify: () => void;
		onDelete: () => void;
		onUploadExtraPage: (file: File) => void;
	}

	let {
		applicant,
		edit,
		isSaudiVfs,
		targetType = '',
		isDirty,
		saving = false,
		uploadingExtraPage = false,
		externalRef = '',
		onExternalRefChange,
		draftDefaults,
		onMarkDirty,
		onSaveProgress,
		onConfirmVerify,
		onDelete,
		onUploadExtraPage
	}: Props = $props();

	const isPrintAndPay = $derived(targetType === 'BahrainVisaPayPrint');

	let validationErrors = $state<string[]>([]);

	function provenanceLabel(fieldKey: string): string | null {
		return applicant.fieldProvenance?.[fieldKey] ?? null;
	}

	function provenanceClass(source: string | null): string {
		if (source === 'MRZ') return 'bg-emerald-50 text-emerald-700 border-emerald-200';
		if (source === 'Visual OCR') return 'bg-sky-50 text-sky-700 border-sky-200';
		if (source === 'Operator') return 'bg-slate-100 text-slate-700 border-slate-200';
		return 'bg-slate-100 text-slate-700 border-slate-200';
	}

	function validateBeforeVerify(): boolean {
		const errs: string[] = [];
		const isoRe = /^\d{4}-\d{2}-\d{2}$/;
		if (!edit.passportNumber.trim()) errs.push('Passport Number is required.');
		if (!isoRe.test(edit.dateOfBirth.trim())) errs.push('Date of Birth (YYYY-MM-DD) is required.');
		if (!isPrintAndPay) {
			if (!edit.nationality.trim()) errs.push('Nationality is required.');
			if (!edit.firstName.trim()) errs.push('First Name is required.');
			if (!edit.lastName.trim()) errs.push('Family / Last Name is required.');
			if (!isoRe.test(edit.expiryDate.trim())) errs.push('Passport Expiry Date (YYYY-MM-DD) is required.');
			if (edit.issueDate.trim() && !isoRe.test(edit.issueDate.trim())) {
				errs.push('Passport Issue Date must be YYYY-MM-DD.');
			}
		}
		validationErrors = errs;
		return errs.length === 0;
	}

	function handleVerifyClick() {
		if (!validateBeforeVerify()) return;
		onConfirmVerify();
	}

	function handleSaveClick() {
		validationErrors = [];
		onSaveProgress();
	}

	function handleExtraPageChange(e: Event) {
		const input = e.currentTarget as HTMLInputElement;
		const file = input.files?.[0];
		if (!file) return;
		onUploadExtraPage(file);
		input.value = '';
	}
</script>

<div class="space-y-3" oninput={onMarkDirty} onchange={onMarkDirty}>
	<div class="flex flex-wrap items-center justify-between gap-2">
		<div class="flex flex-wrap items-center gap-2">
			{#if applicant.mrzVerified}
				<span class="inline-flex items-center gap-1 text-xs font-medium text-emerald-700 bg-emerald-50 border border-emerald-200 px-2 py-0.5 rounded-full">
					<CheckCircle2 class="w-3 h-3" />
					MRZ Verified
				</span>
			{:else}
				<span class="inline-flex items-center gap-1 text-xs font-medium text-amber-800 bg-amber-50 border border-amber-200 px-2 py-0.5 rounded-full">
					<AlertTriangle class="w-3 h-3" />
					Check MRZ Carefully
				</span>
			{/if}

			{#if applicant.isHumanVerified && !isDirty}
				<span class="inline-flex items-center gap-1 text-xs font-medium text-emerald-700 bg-emerald-50 border border-emerald-200 px-2 py-0.5 rounded-full">
					<CheckCircle2 class="w-3 h-3" />
					Verified for Extension
				</span>
			{:else}
				<span class="inline-flex items-center gap-1 text-xs font-medium text-amber-800 bg-amber-50 border border-amber-200 px-2 py-0.5 rounded-full">
					<ShieldAlert class="w-3 h-3" />
					{isDirty ? 'Unsaved / Needs Confirmation' : 'Needs Verification'}
				</span>
			{/if}
		</div>

		<button
			type="button"
			onclick={onDelete}
			class="text-xs text-rose-700 hover:text-rose-900 inline-flex items-center gap-1 cursor-pointer"
		>
			<Trash2 class="w-3.5 h-3.5" />
			Remove
		</button>
	</div>

	{#if applicant.ocrWarnings.length > 0}
		<div class="rounded-md bg-amber-50 border border-amber-200 px-3 py-2 text-xs text-amber-900 space-y-0.5">
			{#each applicant.ocrWarnings as w}
				<div>• {w}</div>
			{/each}
		</div>
	{/if}

	{#if validationErrors.length > 0}
		<div class="rounded-md bg-rose-50 border border-rose-200 px-3 py-2 text-xs text-rose-700 space-y-0.5">
			{#each validationErrors as err}
				<div>• {err}</div>
			{/each}
		</div>
	{/if}

	{#if isPrintAndPay}
		<!-- Print & Pay Visa: Compact 2x2 grid (Govt Ref No., Passport No. | Date of Birth, Save/Verify) -->
		<div class="grid grid-cols-1 sm:grid-cols-2 gap-2.5 items-end text-xs">
			<div>
				<label for="d-extref" class="block text-[11px] font-medium text-slate-600 mb-0.5">Govt Application Ref No.</label>
				<input
					id="d-extref"
					value={externalRef}
					oninput={(e) => onExternalRefChange?.(e.currentTarget.value)}
					placeholder="e.g. 9583466"
					class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-xs font-mono"
				/>
			</div>
			<div>
				<div class="flex items-center justify-between gap-1 mb-0.5">
					<label for={`pp-${applicant.id}`} class="text-[11px] font-medium text-slate-600">Passport No. *</label>
					{#if provenanceLabel('passportNumber')}
						<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('passportNumber'))}">{provenanceLabel('passportNumber')}</span>
					{/if}
				</div>
				<input id={`pp-${applicant.id}`} bind:value={edit.passportNumber} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-xs font-mono" />
			</div>
			<div>
				<div class="flex items-center justify-between gap-1 mb-0.5">
					<label for={`dob-${applicant.id}`} class="text-[11px] font-medium text-slate-600">Date of Birth *</label>
					{#if provenanceLabel('dateOfBirth')}
						<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('dateOfBirth'))}">{provenanceLabel('dateOfBirth')}</span>
					{/if}
				</div>
				<input id={`dob-${applicant.id}`} type="date" bind:value={edit.dateOfBirth} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-xs" />
			</div>
			<div class="flex items-center justify-end gap-2">
				<button
					type="button"
					disabled={saving}
					onclick={handleSaveClick}
					title="Save Progress"
					class="inline-flex items-center gap-1 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 cursor-pointer"
				>
					<Save class="w-3.5 h-3.5" />
					{saving ? 'Saving...' : 'Save'}
				</button>
				<button
					type="button"
					disabled={saving}
					onclick={handleVerifyClick}
					class="inline-flex items-center gap-1 rounded-md bg-emerald-700 px-3 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 cursor-pointer whitespace-nowrap"
				>
					<CheckCircle2 class="w-3.5 h-3.5" />
					{saving ? 'Saving...' : 'Verify'}
				</button>
			</div>
		</div>
	{:else}
		<!-- 3. Personal Information -->
		<details open class="rounded-md border border-slate-200 bg-slate-50/50">
		<summary class="px-3 py-2 text-xs font-semibold text-slate-900 cursor-pointer select-none flex items-center justify-between">
			<span>3. Personal Information</span>
			<span class="text-[11px] font-normal text-slate-600">Required: Name, Gender, DOB, Nationality</span>
		</summary>
		<div class="p-3 pt-2 border-t border-slate-200 bg-white grid grid-cols-2 sm:grid-cols-3 gap-2.5 text-sm">
			<div>
				<label for={`prefix-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Prefix</label>
				<input id={`prefix-${applicant.id}`} bind:value={edit.prefix} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<div class="flex items-center justify-between gap-1 mb-1">
					<label for={`fname-${applicant.id}`} class="text-xs text-slate-600">First Name *</label>
					{#if provenanceLabel('firstName')}
						<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('firstName'))}">{provenanceLabel('firstName')}</span>
					{/if}
				</div>
				<input id={`fname-${applicant.id}`} bind:value={edit.firstName} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`sname-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Father's / Second Name</label>
				<input id={`sname-${applicant.id}`} bind:value={edit.secondName} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`oname-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Grandfather's / Other</label>
				<input id={`oname-${applicant.id}`} bind:value={edit.otherName} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<div class="flex items-center justify-between gap-1 mb-1">
					<label for={`lname-${applicant.id}`} class="text-xs text-slate-600">Family / Last Name *</label>
					{#if provenanceLabel('lastName')}
						<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('lastName'))}">{provenanceLabel('lastName')}</span>
					{/if}
				</div>
				<input id={`lname-${applicant.id}`} bind:value={edit.lastName} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<div class="flex items-center justify-between gap-1 mb-1">
					<label for={`gen-${applicant.id}`} class="text-xs text-slate-600">Gender *</label>
					{#if provenanceLabel('gender')}
						<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('gender'))}">{provenanceLabel('gender')}</span>
					{/if}
				</div>
				<select id={`gen-${applicant.id}`} bind:value={edit.gender} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm bg-white">
					<option value="Male">Male</option>
					<option value="Female">Female</option>
					<option value="Other">Other</option>
				</select>
			</div>
			<div>
				<label for={`marital-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Marital Status {isSaudiVfs ? '*' : ''}</label>
				<select id={`marital-${applicant.id}`} bind:value={edit.maritalStatus} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm bg-white">
					<option value="">Select...</option>
					<option value="Single">Single</option>
					<option value="Married">Married</option>
					<option value="Divorced">Divorced</option>
					<option value="Widowed">Widowed</option>
				</select>
			</div>
			<div>
				<label for={`religion-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Religion {isSaudiVfs ? '*' : ''}</label>
				<input id={`religion-${applicant.id}`} bind:value={edit.religion} placeholder="Enter explicitly" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`natcode-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Nationality Code</label>
				<input id={`natcode-${applicant.id}`} bind:value={edit.nationalityCode} placeholder="IND" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`nat-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Nationality *</label>
				<input id={`nat-${applicant.id}`} bind:value={edit.nationality} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<div class="flex items-center justify-between gap-1 mb-1">
					<label for={`dob-${applicant.id}`} class="text-xs text-slate-600">Date of Birth *</label>
					{#if provenanceLabel('dateOfBirth')}
						<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('dateOfBirth'))}">{provenanceLabel('dateOfBirth')}</span>
					{/if}
				</div>
				<input id={`dob-${applicant.id}`} type="date" bind:value={edit.dateOfBirth} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<div class="flex items-center justify-between gap-1 mb-1">
					<label for={`pob-${applicant.id}`} class="text-xs text-slate-600">Place of Birth {isSaudiVfs ? '*' : ''}</label>
					{#if provenanceLabel('placeOfBirth')}
						<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('placeOfBirth'))}">{provenanceLabel('placeOfBirth')}</span>
					{/if}
				</div>
				<input id={`pob-${applicant.id}`} bind:value={edit.placeOfBirth} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
		</div>
	</details>

	<!-- 4. Passport Information -->
	<details open class="rounded-md border border-slate-200 bg-slate-50/50">
		<summary class="px-3 py-2 text-xs font-semibold text-slate-900 cursor-pointer select-none flex items-center justify-between">
			<span>4. Passport Information</span>
			<span class="text-[11px] font-normal text-slate-600">OCR + Back Page Support</span>
		</summary>
		<div class="p-3 pt-2 border-t border-slate-200 bg-white space-y-3">
			<div class="grid grid-cols-2 sm:grid-cols-3 gap-2.5 text-sm">
				<div>
					<div class="flex items-center justify-between gap-1 mb-1">
						<label for={`pp-${applicant.id}`} class="text-xs text-slate-600">Passport No. *</label>
						{#if provenanceLabel('passportNumber')}
							<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('passportNumber'))}">{provenanceLabel('passportNumber')}</span>
						{/if}
					</div>
					<input id={`pp-${applicant.id}`} bind:value={edit.passportNumber} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
				</div>
				<div>
					<div class="flex items-center justify-between gap-1 mb-1">
						<label for={`iss-${applicant.id}`} class="text-xs text-slate-600">Issue Date {isSaudiVfs ? '*' : ''}</label>
						{#if provenanceLabel('issueDate')}
							<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('issueDate'))}">{provenanceLabel('issueDate')}</span>
						{/if}
					</div>
					<input id={`iss-${applicant.id}`} type="date" bind:value={edit.issueDate} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
				</div>
				<div>
					<div class="flex items-center justify-between gap-1 mb-1">
						<label for={`exp-${applicant.id}`} class="text-xs text-slate-600">Expiry Date *</label>
						{#if provenanceLabel('expiryDate')}
							<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('expiryDate'))}">{provenanceLabel('expiryDate')}</span>
						{/if}
					</div>
					<input id={`exp-${applicant.id}`} type="date" bind:value={edit.expiryDate} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
				</div>
				<div>
					<div class="flex items-center justify-between gap-1 mb-1">
						<label for={`poi-${applicant.id}`} class="text-xs text-slate-600">Place of Issue {isSaudiVfs ? '*' : ''}</label>
						{#if provenanceLabel('placeOfIssue')}
							<span class="rounded-full border px-1.5 text-[10px] {provenanceClass(provenanceLabel('placeOfIssue'))}">{provenanceLabel('placeOfIssue')}</span>
						{/if}
					</div>
					<input id={`poi-${applicant.id}`} bind:value={edit.placeOfIssue} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
				</div>
				<div>
					<label for={`ptype-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Passport Type {isSaudiVfs ? '*' : ''}</label>
					<input id={`ptype-${applicant.id}`} bind:value={edit.passportType} placeholder="Normal / Regular" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
				</div>
				<div>
					<label for={`arabic-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Arabic Passport? {isSaudiVfs ? '*' : ''}</label>
					<select id={`arabic-${applicant.id}`} bind:value={edit.hasArabicPassport} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm bg-white">
						<option value="">Unanswered</option>
						<option value="false">No</option>
						<option value="true">Yes</option>
					</select>
				</div>
			</div>

			<div class="flex items-center justify-between pt-1">
				<span class="text-[11px] text-slate-600">Need back-page fields (Issue Date / Place of Issue)?</span>
				<label class="inline-flex items-center gap-1 rounded-md border border-slate-300 bg-white px-2.5 py-1 text-xs font-medium text-slate-800 hover:bg-slate-50 cursor-pointer">
					<Upload class="w-3 h-3" />
					{uploadingExtraPage ? 'Reading Page...' : 'Upload Additional Page'}
					<input type="file" accept="image/*,application/pdf" class="hidden" disabled={uploadingExtraPage} onchange={handleExtraPageChange} />
				</label>
			</div>
		</div>
	</details>

	<!-- 5. Occupation and Education -->
	<details open={isSaudiVfs} class="rounded-md border border-slate-200 bg-slate-50/50">
		<summary class="px-3 py-2 text-xs font-semibold text-slate-900 cursor-pointer select-none">
			5. Occupation & Education
		</summary>
		<div class="p-3 pt-2 border-t border-slate-200 bg-white grid grid-cols-1 sm:grid-cols-3 gap-2.5 text-sm">
			<div>
				<label for={`occ-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Occupation {isSaudiVfs ? '*' : ''}</label>
				<input id={`occ-${applicant.id}`} bind:value={edit.occupation} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`qual-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Qualification {isSaudiVfs ? '*' : ''}</label>
				<input id={`qual-${applicant.id}`} bind:value={edit.qualification} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`deg-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Source of Degree {isSaudiVfs ? '*' : ''}</label>
				<input id={`deg-${applicant.id}`} bind:value={edit.sourceOfDegree} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
		</div>
	</details>

	<!-- 6. Contact Information -->
	<details open={isSaudiVfs} class="rounded-md border border-slate-200 bg-slate-50/50">
		<summary class="px-3 py-2 text-xs font-semibold text-slate-900 cursor-pointer select-none">
			6. Contact Information
		</summary>
		<div class="p-3 pt-2 border-t border-slate-200 bg-white grid grid-cols-1 sm:grid-cols-3 gap-2.5 text-sm">
			<div>
				<label for={`pcc-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Phone Country Code</label>
				<input id={`pcc-${applicant.id}`} bind:value={edit.phoneCountryCode} placeholder="+973" class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`pnum-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Contact Number {isSaudiVfs ? '*' : ''}</label>
				<input id={`pnum-${applicant.id}`} bind:value={edit.phoneNumber} placeholder={draftDefaults.customerPhone || ''} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`aemail-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Applicant Email</label>
				<input id={`aemail-${applicant.id}`} type="email" bind:value={edit.email} placeholder={draftDefaults.customerEmail || ''} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
		</div>
	</details>

	<!-- 7. Arrival Details -->
	<details class="rounded-md border border-slate-200 bg-slate-50/50">
		<summary class="px-3 py-2 text-xs font-semibold text-slate-900 cursor-pointer select-none">
			7. Arrival Details (Optional Override)
		</summary>
		<div class="p-3 pt-2 border-t border-slate-200 bg-white grid grid-cols-1 sm:grid-cols-3 gap-2.5 text-sm">
			<div>
				<label for={`apo-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Port of Entry</label>
				<input id={`apo-${applicant.id}`} bind:value={edit.portOfEntry} placeholder={draftDefaults.portOfEntry || ''} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`apurp-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Purpose of Visit</label>
				<input id={`apurp-${applicant.id}`} bind:value={edit.purposeOfVisit} placeholder={draftDefaults.purposeOfVisit || ''} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`atrans-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Transport Mode</label>
				<input id={`atrans-${applicant.id}`} bind:value={edit.transportMode} placeholder={draftDefaults.transportMode || ''} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
		</div>
	</details>

	<!-- 8. Address Information -->
	<details open={isSaudiVfs} class="rounded-md border border-slate-200 bg-slate-50/50">
		<summary class="px-3 py-2 text-xs font-semibold text-slate-900 cursor-pointer select-none">
			8. Address Information
		</summary>
		<div class="p-3 pt-2 border-t border-slate-200 bg-white grid grid-cols-1 sm:grid-cols-2 gap-2.5 text-sm">
			<div>
				<label for={`city-${applicant.id}`} class="block text-xs text-slate-600 mb-1">City {isSaudiVfs ? '*' : ''}</label>
				<input id={`city-${applicant.id}`} bind:value={edit.city} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`dist-${applicant.id}`} class="block text-xs text-slate-600 mb-1">District / Area</label>
				<input id={`dist-${applicant.id}`} bind:value={edit.district} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div class="sm:col-span-2">
				<label for={`addr1-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Address 1 {isSaudiVfs ? '*' : ''}</label>
				<input id={`addr1-${applicant.id}`} bind:value={edit.addressLine1} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`addr2-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Address 2</label>
				<input id={`addr2-${applicant.id}`} bind:value={edit.addressLine2} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
			<div>
				<label for={`zip-${applicant.id}`} class="block text-xs text-slate-600 mb-1">Postal Code</label>
				<input id={`zip-${applicant.id}`} bind:value={edit.postalCode} class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm" />
			</div>
		</div>
	</details>
	{/if}

	{#if !isPrintAndPay}
		<div class="flex flex-wrap items-center justify-end gap-2 pt-1">
			<button
				type="button"
				disabled={saving}
				onclick={handleSaveClick}
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 cursor-pointer"
			>
				<Save class="w-3.5 h-3.5" />
				{saving ? 'Saving...' : 'Save Progress'}
			</button>

			<button
				type="button"
				disabled={saving}
				onclick={handleVerifyClick}
				class="inline-flex items-center gap-1.5 rounded-md bg-emerald-700 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 cursor-pointer"
			>
				<CheckCircle2 class="w-3.5 h-3.5" />
				{saving ? 'Saving...' : 'Confirm & Verify'}
			</button>
		</div>
	{/if}
</div>
