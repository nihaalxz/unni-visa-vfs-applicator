import { toIsoDateString } from '../../shared/date-format.ts';
import type { ExtensionScopedFillData, TasheerStep } from '../../shared/types.ts';

export interface TasheerFieldDefinition {
  key: string;
  step: Exclude<TasheerStep, 'select-appointment' | 'review-confirm' | 'unknown'>;
  section: string;
  label: string;
  kind: 'text' | 'date' | 'select' | 'phone-country' | 'boolean-select' | 'compare-only';
  exactLabels: string[];
  aliases?: string[];
  sensitive?: boolean;
  selectorHints?: string[];
  getValue: (data: ExtensionScopedFillData) => string | null;
}

export const EXCLUDED_CONTROL_PATTERNS: RegExp[] = [
  /terms?\s*(and|&)?\s*conditions?/i,
  /declarat/i,
  /consent/i,
  /\bi\s+agree\b/i,
  /cloudflare/i,
  /turnstile/i,
  /captcha/i,
  /\botp\b/i,
  /verification\s+code/i,
  /payment/i,
  /credit\s*card|debit\s*card|card\s*number|\bcvv\b|\bcvc\b/i,
  /appointment\s*(date|time|slot)/i,
  /time\s*slot/i
];

export const RESTRICTED_BUTTON_PATTERNS: RegExp[] = [
  /^next$/i,
  /^submit$/i,
  /^confirm\s*(and|&)?\s*pay$/i,
  /^pay\s*now$/i,
  /^book\s*appointment$/i
];

function clean(value: string | null | undefined): string | null {
  if (value === null || value === undefined) return null;
  const trimmed = value.trim();
  return trimmed.length > 0 ? trimmed : null;
}

function booleanAnswer(value: boolean | null | undefined): string | null {
  if (value === true) return 'Yes';
  if (value === false) return 'No';
  return null;
}

export const BOOKING_STEP_FIELDS: TasheerFieldDefinition[] = [
  {
    key: 'booking.country',
    step: 'booking-details',
    section: 'booking',
    label: 'Country',
    kind: 'select',
    exactLabels: ['country'],
    getValue: (d) => clean(d.draft.applicationCountryCode)
  },
  {
    key: 'booking.nationality',
    step: 'booking-details',
    section: 'booking',
    label: 'Nationality',
    kind: 'select',
    exactLabels: ['nationality'],
    getValue: (d) => clean(d.applicant?.nationality ?? d.applicant?.nationalityCode)
  },
  {
    key: 'booking.visaType',
    step: 'booking-details',
    section: 'booking',
    label: 'Visa Type',
    kind: 'select',
    exactLabels: ['visa type'],
    getValue: (d) => clean(d.draft.visaType)
  },
  {
    key: 'booking.entryCount',
    step: 'booking-details',
    section: 'booking',
    label: 'Entry Count',
    kind: 'select',
    exactLabels: ['entry count'],
    getValue: (d) => clean(d.draft.entryCount)
  },
  {
    key: 'booking.visaValidity',
    step: 'booking-details',
    section: 'booking',
    label: 'Visa Expiry',
    kind: 'select',
    exactLabels: ['visa expiry', 'visa validity'],
    getValue: (d) => clean(d.draft.visaValidity)
  },
  {
    key: 'booking.applicationFor',
    step: 'booking-details',
    section: 'booking',
    label: 'Visa Application For',
    kind: 'select',
    exactLabels: ['visa application for'],
    getValue: (d) => clean(d.draft.applicationFor)
  },
  {
    key: 'booking.center',
    step: 'booking-details',
    section: 'booking',
    label: 'Center',
    kind: 'select',
    exactLabels: ['center', 'vfs center'],
    getValue: (d) => clean(d.draft.vfsCenter)
  },
  {
    key: 'booking.saudiMission',
    step: 'booking-details',
    section: 'booking',
    label: 'Saudi Mission In',
    kind: 'select',
    exactLabels: ['saudi mission in', 'saudi mission'],
    getValue: (d) => clean(d.draft.saudiMission)
  }
];

export const SPONSOR_STEP_FIELDS: TasheerFieldDefinition[] = [
  {
    key: 'sponsor.invitationNumber',
    step: 'sponsor-details',
    section: 'sponsor',
    label: 'Invitation number / Pre-approval number / Issued visa number',
    kind: 'text',
    exactLabels: [
      'invitation number / pre-approval number / issued visa number',
      'invitation number'
    ],
    sensitive: true,
    getValue: (d) => clean(d.draft.invitationNumber)
  },
  {
    key: 'sponsor.sponsorId',
    step: 'sponsor-details',
    section: 'sponsor',
    label: 'Sponsor ID / Commercial Registration number',
    kind: 'text',
    exactLabels: [
      'sponsor id \\ commercial registration number',
      'sponsor id / commercial registration number',
      'sponsor id'
    ],
    sensitive: true,
    getValue: (d) => clean(d.draft.sponsorIdentificationNumber)
  }
];

export const APPLICANTS_STEP_FIELDS: TasheerFieldDefinition[] = [
  // 1. Personal Information
  {
    key: 'applicant.firstName',
    step: 'applicants-details',
    section: 'personal',
    label: 'First Name',
    kind: 'text',
    exactLabels: ['first name'],
    getValue: (d) => clean(d.applicant?.firstName)
  },
  {
    key: 'applicant.secondName',
    step: 'applicants-details',
    section: 'personal',
    label: "Father's Name / Second Name",
    kind: 'text',
    exactLabels: ["father's name / second name", 'second name'],
    getValue: (d) => clean(d.applicant?.secondName)
  },
  {
    key: 'applicant.otherName',
    step: 'applicants-details',
    section: 'personal',
    label: "Grandfather's Name / Other Name",
    kind: 'text',
    exactLabels: ["grandfather's name / other name", 'other name'],
    getValue: (d) => clean(d.applicant?.otherName)
  },
  {
    key: 'applicant.lastName',
    step: 'applicants-details',
    section: 'personal',
    label: 'Family Name / Last Name',
    kind: 'text',
    exactLabels: ['family name / last name', 'last name', 'family name'],
    getValue: (d) => clean(d.applicant?.lastName)
  },
  {
    key: 'applicant.gender',
    step: 'applicants-details',
    section: 'personal',
    label: 'Gender',
    kind: 'select',
    exactLabels: ['gender'],
    getValue: (d) => clean(d.applicant?.gender)
  },
  {
    key: 'applicant.maritalStatus',
    step: 'applicants-details',
    section: 'personal',
    label: 'Marital Status',
    kind: 'select',
    exactLabels: ['marital status'],
    getValue: (d) => clean(d.applicant?.maritalStatus)
  },
  {
    key: 'applicant.religion',
    step: 'applicants-details',
    section: 'personal',
    label: 'Religion',
    kind: 'select',
    exactLabels: ['religion'],
    sensitive: true,
    getValue: (d) => clean(d.applicant?.religion)
  },
  {
    key: 'applicant.countryCompare',
    step: 'applicants-details',
    section: 'personal',
    label: 'Country',
    kind: 'compare-only',
    exactLabels: ['country'],
    getValue: (d) => clean(d.draft.applicationCountryCode)
  },
  {
    key: 'applicant.saudiMissionCompare',
    step: 'applicants-details',
    section: 'personal',
    label: 'Saudi Mission In',
    kind: 'compare-only',
    exactLabels: ['saudi mission in'],
    getValue: (d) => clean(d.draft.saudiMission)
  },
  {
    key: 'applicant.nationalityCompare',
    step: 'applicants-details',
    section: 'personal',
    label: 'Nationality',
    kind: 'compare-only',
    exactLabels: ['nationality'],
    getValue: (d) => clean(d.applicant?.nationality ?? d.applicant?.nationalityCode)
  },
  {
    key: 'applicant.dateOfBirth',
    step: 'applicants-details',
    section: 'personal',
    label: 'Date of Birth',
    kind: 'date',
    exactLabels: ['date of birth'],
    selectorHints: [
      'tc-control-date[label$=".DATE_OF_BIRTH"] p-datepicker input.p-datepicker-input',
      'tc-control-date[label$=".BIRTH_DATE"] p-datepicker input.p-datepicker-input'
    ],
    sensitive: true,
    getValue: (d) => toIsoDateString(d.applicant?.dateOfBirth)
  },
  {
    key: 'applicant.placeOfBirth',
    step: 'applicants-details',
    section: 'personal',
    label: 'Place of Birth',
    kind: 'text',
    exactLabels: ['place of birth'],
    getValue: (d) => clean(d.applicant?.placeOfBirth)
  },

  // 2. Passport Information
  {
    key: 'applicant.passportNumber',
    step: 'applicants-details',
    section: 'passport',
    label: 'Passport Number',
    kind: 'text',
    exactLabels: ['passport number'],
    sensitive: true,
    getValue: (d) => clean(d.applicant?.passportNumber)
  },
  {
    key: 'applicant.issueDate',
    step: 'applicants-details',
    section: 'passport',
    label: 'Passport Issue Date',
    kind: 'date',
    exactLabels: ['passport issue date'],
    selectorHints: [
      'tc-control-date[label$=".PASSPORT_ISSUE_DATE"] p-datepicker input.p-datepicker-input',
      'tc-control-date[label$=".ISSUE_DATE"] p-datepicker input.p-datepicker-input'
    ],
    getValue: (d) => toIsoDateString(d.applicant?.issueDate)
  },
  {
    key: 'applicant.expiryDate',
    step: 'applicants-details',
    section: 'passport',
    label: 'Passport Expiry Date',
    kind: 'date',
    exactLabels: ['passport expiry date'],
    selectorHints: [
      'tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] p-datepicker input.p-datepicker-input',
      'tc-control-date[label$=".EXPIRY_DATE"] p-datepicker input.p-datepicker-input'
    ],
    getValue: (d) => toIsoDateString(d.applicant?.expiryDate)
  },
  {
    key: 'applicant.placeOfIssue',
    step: 'applicants-details',
    section: 'passport',
    label: 'Place of Issue',
    kind: 'text',
    exactLabels: ['place of issue'],
    getValue: (d) => clean(d.applicant?.placeOfIssue)
  },
  {
    key: 'applicant.passportType',
    step: 'applicants-details',
    section: 'passport',
    label: 'Passport Type',
    kind: 'select',
    exactLabels: ['passport type'],
    getValue: (d) => clean(d.applicant?.passportType)
  },
  {
    key: 'applicant.hasArabicPassport',
    step: 'applicants-details',
    section: 'passport',
    label: 'Do you have an Arabic passport?',
    kind: 'boolean-select',
    exactLabels: ['do you have an arabic passport?'],
    getValue: (d) => booleanAnswer(d.applicant?.hasArabicPassport)
  },

  // 3. Occupation & Education Information
  {
    key: 'applicant.occupation',
    step: 'applicants-details',
    section: 'occupation',
    label: 'Occupation',
    kind: 'text',
    exactLabels: ['occupation'],
    getValue: (d) => clean(d.applicant?.occupation)
  },
  {
    key: 'applicant.qualification',
    step: 'applicants-details',
    section: 'occupation',
    label: 'Qualification',
    kind: 'text',
    exactLabels: ['qualification'],
    getValue: (d) => clean(d.applicant?.qualification)
  },
  {
    key: 'applicant.sourceOfDegree',
    step: 'applicants-details',
    section: 'occupation',
    label: 'Source of Degree',
    kind: 'text',
    exactLabels: ['source of degree'],
    getValue: (d) => clean(d.applicant?.sourceOfDegree)
  },

  // 4. Contact Information
  {
    key: 'applicant.phoneCountryCode',
    step: 'applicants-details',
    section: 'contact',
    label: 'Contact Number (Country Code)',
    kind: 'phone-country',
    exactLabels: ['contact number'],
    sensitive: true,
    getValue: (d) => clean(d.applicant?.phoneCountryCode)
  },
  {
    key: 'applicant.phoneNumber',
    step: 'applicants-details',
    section: 'contact',
    label: 'Contact Number',
    kind: 'text',
    exactLabels: ['contact number'],
    sensitive: true,
    getValue: (d) => clean(d.applicant?.phoneNumber ?? d.draft.customerPhone)
  },
  {
    key: 'applicant.emailCompare',
    step: 'applicants-details',
    section: 'contact',
    label: 'Email Address',
    kind: 'compare-only',
    exactLabels: ['email address'],
    getValue: (d) => clean(d.applicant?.email ?? d.draft.customerEmail)
  },

  // 5. Arrival Details
  {
    key: 'applicant.portOfEntry',
    step: 'applicants-details',
    section: 'arrival',
    label: 'Port of Entry',
    kind: 'select',
    exactLabels: ['port of entry'],
    getValue: (d) => clean(d.applicant?.portOfEntry ?? d.draft.portOfEntry)
  },
  {
    key: 'applicant.purposeOfVisit',
    step: 'applicants-details',
    section: 'arrival',
    label: 'Purpose of Visit',
    kind: 'text',
    exactLabels: ['purpose of visit'],
    getValue: (d) => clean(d.applicant?.purposeOfVisit ?? d.draft.purposeOfVisit)
  },
  {
    key: 'applicant.transportMode',
    step: 'applicants-details',
    section: 'arrival',
    label: 'Transport Mode',
    kind: 'select',
    exactLabels: ['transport mode'],
    getValue: (d) => clean(d.applicant?.transportMode ?? d.draft.transportMode)
  },

  // 6. Address Information
  {
    key: 'applicant.city',
    step: 'applicants-details',
    section: 'address',
    label: 'City',
    kind: 'text',
    exactLabels: ['city'],
    getValue: (d) => clean(d.applicant?.city)
  },
  {
    key: 'applicant.district',
    step: 'applicants-details',
    section: 'address',
    label: 'District / Area',
    kind: 'text',
    exactLabels: ['district / area', 'district'],
    getValue: (d) => clean(d.applicant?.district)
  },
  {
    key: 'applicant.addressLine1',
    step: 'applicants-details',
    section: 'address',
    label: 'Address 1',
    kind: 'text',
    exactLabels: ['address 1', 'address line 1'],
    sensitive: true,
    getValue: (d) => clean(d.applicant?.addressLine1)
  },
  {
    key: 'applicant.addressLine2',
    step: 'applicants-details',
    section: 'address',
    label: 'Address 2',
    kind: 'text',
    exactLabels: ['address 2', 'address line 2'],
    sensitive: true,
    getValue: (d) => clean(d.applicant?.addressLine2)
  },
  {
    key: 'applicant.postalCode',
    step: 'applicants-details',
    section: 'address',
    label: 'Postal Code',
    kind: 'text',
    exactLabels: ['postal code', 'zip code'],
    sensitive: true,
    getValue: (d) => clean(d.applicant?.postalCode)
  }
];
