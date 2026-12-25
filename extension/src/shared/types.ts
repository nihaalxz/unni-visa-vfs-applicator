export type TasheerStep =
  | 'booking-details'
  | 'select-appointment'
  | 'sponsor-details'
  | 'applicants-details'
  | 'review-confirm'
  | 'unknown';

export type ExtensionSectionName =
  | 'booking'
  | 'sponsor'
  | 'personal'
  | 'passport'
  | 'occupation'
  | 'contact'
  | 'arrival'
  | 'address'
  | 'applicant'
  | 'all';

export type FieldFillStatus =
  | 'filled'
  | 'already-populated'
  | 'missing-source-data'
  | 'field-unavailable'
  | 'locked'
  | 'ambiguous-match'
  | 'manual-entry-required'
  | 'validation-failed'
  | 'mismatch';

export interface ExtensionSessionState {
  sessionToken: string;
  apiBaseUrl: string;
  portalBaseUrl: string;
  expiresAtUtc: string;
  draftId: number;
  draftReferenceCode: string;
  targetType: string;
  targetPortalUrl: string;
  appliedPresetName: string | null;
}

export interface ExtensionApplicantSummary {
  id: number;
  sortOrder: number;
  displayName: string;
  maskedPassportNumber: string;
  nationalityCode: string | null;
  nationality: string | null;
  isHumanVerified: boolean;
  mrzVerified: boolean;
}

export interface ExtensionDraftPayload {
  draftId: number;
  referenceCode: string;
  targetType: string;
  targetPortalUrl: string;
  stage: string;
  appliedPresetName: string | null;
  applicationCountryCode: string | null;
  visaType: string | null;
  entryCount: string | null;
  visaValidity: string | null;
  applicationFor: string | null;
  vfsCenter: string | null;
  saudiMission: string | null;
  portOfEntry: string | null;
  purposeOfVisit: string | null;
  transportMode: string | null;
  invitationNumber: string | null;
  sponsorIdentificationNumber: string | null;
  customerEmail: string | null;
  customerPhone: string | null;
  applicantCount: number;
  verifiedApplicantCount: number;
  hasUnverifiedApplicants: boolean;
  verifiedApplicants: ExtensionApplicantSummary[];
}

export interface ExtensionApplicantPayload {
  id: number;
  sortOrder: number;
  isHumanVerified: boolean;
  mrzVerified: boolean;
  maskedPassportNumber: string;
  requestedSection: string;
  firstName: string | null;
  secondName: string | null;
  otherName: string | null;
  lastName: string | null;
  gender: string | null;
  maritalStatus: string | null;
  religion: string | null;
  nationalityCode: string | null;
  nationality: string | null;
  dateOfBirth: string | null;
  placeOfBirth: string | null;
  passportNumber: string | null;
  issueDate: string | null;
  expiryDate: string | null;
  placeOfIssue: string | null;
  passportType: string | null;
  hasArabicPassport: boolean | null;
  occupation: string | null;
  qualification: string | null;
  sourceOfDegree: string | null;
  phoneCountryCode: string | null;
  phoneNumber: string | null;
  email: string | null;
  portOfEntry: string | null;
  purposeOfVisit: string | null;
  transportMode: string | null;
  city: string | null;
  district: string | null;
  addressLine1: string | null;
  addressLine2: string | null;
  postalCode: string | null;
}

export interface PlannedFieldAction {
  key: string;
  label: string;
  section: string;
  kind: 'text' | 'date' | 'select' | 'phone-country' | 'boolean-select' | 'compare-only' | 'manual-only';
  intendedValue: string | null;
  existingValue: string | null;
  status: FieldFillStatus;
  reason?: string;
  maskedDisplayValue?: string;
  sensitive?: boolean;
  selectedOptionLabel?: string;
}

export interface StepInspectionResult {
  step: TasheerStep;
  stepTitle: string;
  url: string;
  isManualOnlyStep: boolean;
  manualNotice?: string;
  fields: PlannedFieldAction[];
  detectedLabels: string[];
}

export interface ExtensionScopedFillData {
  applicantId?: number;
  draft: Partial<ExtensionDraftPayload>;
  applicant?: Partial<ExtensionApplicantPayload>;
}
