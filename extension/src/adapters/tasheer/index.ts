import type { TasheerStep } from '../../shared/types.ts';
import { getBookingDetailsMappings } from './booking-details.ts';
import { getSponsorDetailsMappings } from './sponsor-details.ts';
import { getApplicantDetailsMappings } from './applicant-details.ts';
import type { TasheerFieldDefinition } from './field-mappings.ts';

export interface TasheerStepDescriptor {
  step: TasheerStep;
  title: string;
  isManualOnlyStep: boolean;
  manualNotice?: string;
  fields: TasheerFieldDefinition[];
  manualOnlyLabels: string[];
}

export function normalizeLabelText(raw: string): string {
  return raw
    .replace(/\*/g, ' ')
    .replace(/\s+/g, ' ')
    .trim()
    .toLowerCase();
}

function getReadablePageText(doc: Document): string {
  const body = doc.body;
  if (!body) return '';
  if (typeof (body as HTMLElement).innerText === 'string' && (body as HTMLElement).innerText.trim().length > 0) {
    return normalizeLabelText((body as HTMLElement).innerText);
  }
  // JSDOM fallback: strip script/style text when innerText is unimplemented
  const clone = body.cloneNode(true) as HTMLElement;
  clone.querySelectorAll('script, style, noscript').forEach((el) => el.remove());
  return normalizeLabelText(clone.textContent || '');
}

export function detectTasheerStep(doc: Document): TasheerStepDescriptor {
  const headings = Array.from(doc.querySelectorAll('h1, h2, h3, h4, [data-tasheer-step]')).map(
    (el) => normalizeLabelText(el.getAttribute('data-tasheer-step') || el.textContent || '')
  );
  const fullText = headings.join(' | ');
  const bodyText = getReadablePageText(doc);
  const hasPlaceholder = (prefix: string) =>
    Array.from(doc.querySelectorAll('input[placeholder], textarea[placeholder]')).some((el) =>
      normalizeLabelText(el.getAttribute('placeholder') || '').startsWith(prefix)
    );

  // Check actual active form content FIRST (the Booking Steps sidebar repeats all 5 step names on every page)
  if (
    fullText.includes('applicants details') ||
    fullText.includes('applicant details') ||
    fullText.includes('1. personal information') ||
    fullText.includes('2. passport information') ||
    fullText.includes('applicants-details') ||
    bodyText.includes('1. personal information') ||
    bodyText.includes('2. passport information') ||
    hasPlaceholder('enter first name') ||
    hasPlaceholder('enter passport number')
  ) {
    return {
      step: 'applicants-details',
      title: 'Applicants Details',
      isManualOnlyStep: false,
      fields: getApplicantDetailsMappings(),
      manualOnlyLabels: ['Email Address (Pre-filled comparison only)', 'Next Button']
    };
  }

  if (
    fullText.includes('sponsor details') ||
    fullText.includes('sponsor-details') ||
    bodyText.includes('invitation number / pre-approval') ||
    hasPlaceholder('enter invitation number') ||
    hasPlaceholder('enter sponsor id')
  ) {
    return {
      step: 'sponsor-details',
      title: 'Sponsor Details',
      isManualOnlyStep: false,
      fields: getSponsorDetailsMappings(),
      manualOnlyLabels: ['Next Button']
    };
  }

  if (
    fullText.includes('review & confirm') ||
    fullText.includes('review and confirm') ||
    fullText.includes('review-confirm') ||
    (bodyText.includes('review & confirm') && (bodyText.includes('declare') || bodyText.includes('confirm and pay')))
  ) {
    return {
      step: 'review-confirm',
      title: 'Review & Confirm',
      isManualOnlyStep: true,
      manualNotice:
        'Step 5 is read-only under operator control. Verify all entries manually, accept declarations yourself, and submit/pay in Tasheer.',
      fields: [],
      manualOnlyLabels: ['Declarations', 'Final Submission', 'Payment']
    };
  }

  if (
    fullText.includes('select appointment') ||
    fullText.includes('select-appointment') ||
    Boolean(doc.querySelector('[data-appointment-calendar], .cf-turnstile, iframe[src*="challenges.cloudflare.com"]')) ||
    (bodyText.includes('working day') && bodyText.includes('weekly off'))
  ) {
    return {
      step: 'select-appointment',
      title: 'Select Appointment',
      isManualOnlyStep: true,
      manualNotice:
        'Step 2 requires manual operator interaction (service selection, appointment date/time slot, Cloudflare verification, and Next).',
      fields: [],
      manualOnlyLabels: [
        'Service Selection',
        'Appointment Date',
        'Time Slot',
        'Cloudflare Verification'
      ]
    };
  }

  if (
    fullText.includes('visa appointment booking') ||
    fullText.includes('booking-details') ||
    (bodyText.includes('visa application for') && bodyText.includes('saudi mission in') && bodyText.includes('entry count'))
  ) {
    return {
      step: 'booking-details',
      title: 'Visa Appointment Booking',
      isManualOnlyStep: false,
      fields: getBookingDetailsMappings(),
      manualOnlyLabels: ['Terms and Conditions Checkbox', 'Next Button']
    };
  }

  return {
    step: 'unknown',
    title: 'Unrecognized Page Section',
    isManualOnlyStep: true,
    manualNotice:
      'Navigate to Visa Appointment Booking, Sponsor Details, or Applicants Details on connect.tasheer.com to use assisted entry, or use copy buttons below.',
    fields: [],
    manualOnlyLabels: []
  };
}
