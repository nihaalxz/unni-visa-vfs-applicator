import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { JSDOM } from 'jsdom';
import { runTasheerPreviewOrFill, runTasheerPreviewOrFillAsync } from '../src/content/field-filler.ts';
import { toIsoDateString } from '../src/shared/date-format.ts';
import { isApprovedTasheerUrl, maskIdentifier } from '../src/shared/validation.ts';
import { isSessionExpiredLocally } from '../src/services/api.ts';

function loadFixture(name) {
  const html = fs.readFileSync(path.resolve(process.cwd(), 'tests', 'fixtures', name), 'utf8');
  const dom = new JSDOM(html, { url: 'https://connect.tasheer.com/appointment-services/booking-steps' });
  // Bind DOM globals expected by field-reader/field-filler
  globalThis.HTMLInputElement = dom.window.HTMLInputElement;
  globalThis.HTMLSelectElement = dom.window.HTMLSelectElement;
  globalThis.HTMLTextAreaElement = dom.window.HTMLTextAreaElement;
  globalThis.HTMLLabelElement = dom.window.HTMLLabelElement;
  globalThis.HTMLButtonElement = dom.window.HTMLButtonElement;
  globalThis.HTMLElement = dom.window.HTMLElement;
  globalThis.Event = dom.window.Event;
  globalThis.InputEvent = dom.window.InputEvent;
  globalThis.MouseEvent = dom.window.MouseEvent;
  globalThis.KeyboardEvent = dom.window.KeyboardEvent;
  return dom;
}

const sampleData = {
  applicantId: 101,
  draft: {
    applicationCountryCode: 'Bahrain',
    visaType: 'Tourism',
    entryCount: 'Single',
    visaValidity: '90 Days',
    applicationFor: 'Individual',
    vfsCenter: 'Manama - Dana Mall',
    saudiMission: 'Saudi Mission in Manama',
    portOfEntry: 'King Fahd Causeway',
    purposeOfVisit: 'Tourism',
    transportMode: 'Land',
    invitationNumber: '00451290',
    sponsorIdentificationNumber: '00123456',
    customerEmail: 'account@example.com',
    customerPhone: '33001122'
  },
  applicant: {
    id: 101,
    firstName: 'AHMED',
    secondName: 'ALI',
    otherName: null,
    lastName: 'KHAN',
    gender: 'Male',
    maritalStatus: 'Married',
    religion: 'Islam',
    nationalityCode: 'IND',
    nationality: 'India',
    dateOfBirth: '1988-04-07',
    placeOfBirth: 'MUMBAI',
    passportNumber: 'P1234567',
    issueDate: '2021-05-17',
    expiryDate: '2031-05-16',
    placeOfIssue: 'MANAMA',
    passportType: 'Normal',
    hasArabicPassport: false,
    occupation: 'Software Architect',
    qualification: 'Bachelor',
    sourceOfDegree: 'India',
    phoneCountryCode: '+973',
    phoneNumber: '33001122',
    email: 'account@example.com',
    city: 'Manama',
    district: 'Juffair',
    addressLine1: 'Building 12, Road 2404',
    addressLine2: 'Flat 31',
    postalCode: '00317'
  }
};

test('Step 1 Booking Details fills all 8 permitted dropdowns while leaving Terms and Next untouched', () => {
  const dom = loadFixture('step1-booking.html');
  const doc = dom.window.document;

  const result = runTasheerPreviewOrFill(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    sampleData,
    'fill'
  );

  assert.equal(result.step, 'booking-details');
  assert.equal(result.isManualOnlyStep, false);
  assert.equal(doc.getElementById('country').value, 'BH');
  assert.equal(doc.getElementById('nationality').value, 'IN');
  assert.equal(doc.getElementById('visa-type').value, 'Tourism');
  assert.equal(doc.getElementById('entry-count').value, 'Single');
  assert.equal(doc.getElementById('visa-expiry').value, '90 Days');
  assert.equal(doc.getElementById('app-for').value, 'Individual');
  assert.equal(doc.getElementById('center').value, 'Manama - Dana Mall');
  assert.equal(doc.getElementById('mission').value, 'Saudi Mission in Manama');

  // Terms & Conditions checkbox NEVER automated
  assert.equal(doc.getElementById('terms-agree').checked, false);
  assert.ok(result.fields.every((f) => f.key !== 'terms'));
});

test('Step 2 Select Appointment and Step 5 Review & Confirm are strictly manual-only and block autofill', () => {
  const dom2 = loadFixture('step2-select-appointment.html');
  const res2 = runTasheerPreviewOrFill(
    dom2.window.document,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    sampleData,
    'fill'
  );
  assert.equal(res2.step, 'select-appointment');
  assert.equal(res2.isManualOnlyStep, true);
  assert.ok(res2.fields.every((f) => f.status === 'manual-entry-required'));

  const dom5 = loadFixture('step5-review.html');
  const doc5 = dom5.window.document;
  const res5 = runTasheerPreviewOrFill(
    doc5,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    sampleData,
    'fill'
  );
  assert.equal(res5.step, 'review-confirm');
  assert.equal(res5.isManualOnlyStep, true);
  assert.equal(doc5.getElementById('declaration').checked, false);
  assert.equal(doc5.getElementById('card-num').value, '');
});

test('Step 3 Sponsor Details preserves leading zeros and masks sensitive preview values', () => {
  const dom = loadFixture('step3-sponsor.html');
  const doc = dom.window.document;

  const result = runTasheerPreviewOrFill(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    sampleData,
    'fill'
  );

  assert.equal(result.step, 'sponsor-details');
  assert.equal(doc.getElementById('invitation').value, '00451290');
  assert.equal(doc.getElementById('sponsor-id').value, '00123456');
  const invField = result.fields.find((f) => f.key === 'sponsor.invitationNumber');
  assert.equal(invField?.maskedDisplayValue, maskIdentifier('00451290'));
});

test('Step 4 Applicants Details fills text, timezone-safe dates, accessible combobox, phone code, and respects locked/existing values', () => {
  const dom = loadFixture('step4-applicants.html');
  const doc = dom.window.document;

  // Pre-populate City to verify existing values are preserved (not overwritten without explicit opt-in)
  doc.getElementById('city').value = 'Muharraq';

  // Wire click behavior on custom listbox option
  doc.querySelectorAll('[role="option"]').forEach((opt) => {
    opt.addEventListener('click', () => {
      const btn = doc.getElementById('marital');
      btn.textContent = opt.textContent;
      btn.setAttribute('data-value', opt.getAttribute('data-value'));
    });
  });

  const result = runTasheerPreviewOrFill(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    sampleData,
    'fill'
  );

  assert.equal(result.step, 'applicants-details');
  assert.equal(doc.getElementById('first-name').value, 'AHMED');
  assert.equal(doc.getElementById('second-name').value, 'ALI');
  assert.equal(doc.getElementById('other-name').value, '');
  assert.equal(doc.getElementById('last-name').value, 'KHAN');
  assert.equal(doc.getElementById('gender').value, 'Male');
  assert.equal(doc.getElementById('marital').getAttribute('data-value'), 'Married');
  assert.equal(doc.getElementById('religion').value, 'Islam');
  assert.equal(doc.getElementById('dob').value, '1988-04-07');
  assert.equal(doc.getElementById('pp-num').value, 'P1234567');
  // Exact Passport Issue vs Expiry distinction
  assert.equal(doc.getElementById('pp-issue').value, '2021-05-17');
  assert.equal(doc.getElementById('pp-expiry').value, '2031-05-16');
  assert.equal(doc.getElementById('pp-poi').value, 'MANAMA');
  assert.equal(doc.getElementById('pp-type').value, 'Normal');
  // Explicit No already selected -> preserved as already-populated
  const arabicField = result.fields.find((f) => f.key === 'applicant.hasArabicPassport');
  assert.equal(arabicField?.status, 'already-populated');
  // Phone country code + number cleanly split under shared label
  assert.equal(doc.getElementById('phone-code').value, '+973');
  assert.equal(doc.getElementById('phone-num').value, '33001122');
  // Existing City preserved
  assert.equal(doc.getElementById('city').value, 'Muharraq');
  assert.equal(result.fields.find((f) => f.key === 'applicant.city')?.status, 'already-populated');
  // Postal code preserves leading zeros
  assert.equal(doc.getElementById('postal').value, '00317');

  // Compare-only locked fields match verified values
  assert.equal(result.fields.find((f) => f.key === 'applicant.emailCompare')?.status, 'already-populated');
  assert.equal(result.fields.find((f) => f.key === 'applicant.countryCompare')?.status, 'already-populated');

  // Multiple applicants switch overwrites only when cleared/explicit
  doc.getElementById('first-name').value = '';
  const applicant2Data = {
    ...sampleData,
    applicantId: 102,
    applicant: { ...sampleData.applicant, id: 102, firstName: 'FATIMA', gender: 'Female' }
  };
  doc.getElementById('gender').value = '';
  runTasheerPreviewOrFill(doc, 'https://connect.tasheer.com/appointment-services/booking-steps', applicant2Data, 'fill');
  assert.equal(doc.getElementById('first-name').value, 'FATIMA');
  assert.equal(doc.getElementById('gender').value, 'Female');
});

test('Ambiguous duplicate labels, wrong domains, invalid dates, and expired sessions are rejected safely', () => {
  const dom = loadFixture('step3-sponsor.html');
  const doc = dom.window.document;
  // Duplicate label with identical exact label triggers ambiguous-match instead of silent wrong guess
  const dupDiv = doc.createElement('div');
  dupDiv.className = 'field-group';
  dupDiv.innerHTML = '<label for="dup-inv">Invitation number</label><input id="dup-inv" type="text" />';
  doc.getElementById('sponsor-form').appendChild(dupDiv);
  // Make the original match ambiguous too
  const origLabel = doc.querySelector('label[for="invitation"]');
  origLabel.textContent = 'Invitation number';

  const res = runTasheerPreviewOrFill(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    sampleData,
    'fill'
  );
  const invStatus = res.fields.find((f) => f.key === 'sponsor.invitationNumber')?.status;
  assert.equal(invStatus, 'ambiguous-match');
  assert.equal(doc.getElementById('invitation').value, '');
  assert.equal(doc.getElementById('dup-inv').value, '');

  // Date helper zero timezone shift check
  assert.equal(toIsoDateString('17/05/2021'), '2021-05-17');
  assert.equal(toIsoDateString('2021-02-30'), null);

  // Domain validation rejects phishing & non-appointment paths
  assert.equal(isApprovedTasheerUrl('https://connect.tasheer.com/appointment-services/booking-steps'), true);
  assert.equal(isApprovedTasheerUrl('http://connect.tasheer.com/appointment-services/booking-steps'), false);
  assert.equal(isApprovedTasheerUrl('https://connect.tasheer.com.evil.com/appointment-services/booking-steps'), false);
  assert.equal(isApprovedTasheerUrl('https://connect.tasheer.com/login'), false);

  // Session expiration guard
  assert.equal(
    isSessionExpiredLocally({
      sessionToken: 'txext_abc',
      apiBaseUrl: 'http://localhost:5155',
      portalBaseUrl: 'http://localhost:5180',
      expiresAtUtc: new Date(Date.now() - 10_000).toISOString(),
      draftId: 1,
      draftReferenceCode: 'VFSAPP-1',
      targetType: 'SaudiVfs',
      targetPortalUrl: 'https://connect.tasheer.com/appointment-services/booking-steps',
      appliedPresetName: null
    }),
    true
  );
});

test('Read-only calendar datepicker inputs open popover and select Year, Month, Day without marking Locked', async () => {
  const dom = loadFixture('step4-applicants.html');
  const doc = dom.window.document;
  const iss = doc.getElementById('pp-issue');
  iss.readOnly = true;

  // Wire synthetic calendar popover when clicking Passport Issue Date
  iss.addEventListener('click', () => {
    if (doc.getElementById('cal-dialog')) return;
    const dlg = doc.createElement('div');
    dlg.id = 'cal-dialog';
    dlg.setAttribute('role', 'dialog');
    dlg.innerHTML = `
      <div><span>Su</span><span>Mo</span><span>Tu</span><span>We</span><span>Th</span><span>Fr</span><span>Sa</span></div>
      <select id="cal-month"><option value="01">January</option><option value="04">May</option></select>
      <select id="cal-year"><option value="2020">2020</option><option value="2021">2021</option></select>
      <button type="button" id="day-17">17</button>
    `;
    doc.body.appendChild(dlg);
    dlg.querySelector('#day-17').addEventListener('click', () => {
      const m = dlg.querySelector('#cal-month').value === '04' ? '05' : '01';
      const y = dlg.querySelector('#cal-year').value;
      iss.value = `${y}-${m}-17`;
      dlg.remove();
    });
  });

  const res = await runTasheerPreviewOrFillAsync(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    sampleData,
    'fill'
  );
  const issueResult = res.fields.find((f) => f.key === 'applicant.issueDate');
  assert.equal(issueResult?.status, 'filled');
  assert.equal(iss.value, '2021-05-17');
});

test('Custom Tailwind floating calendar without ARIA role navigates via < arrow and ignores adjacent month days', async () => {
  const dom = loadFixture('step4-applicants.html');
  const doc = dom.window.document;
  const iss = doc.getElementById('pp-issue');
  iss.readOnly = true;

  // Test target: 2021-05-17; initial calendar opens on July 2021 (2 clicks left) and includes leading June 27-30 + trailing August 1-2
  let monthIdx0 = 6; // July
  const year = 2021;
  const months = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

  const renderCal = (wrap) => {
    wrap.innerHTML = `
      <div>
        <button type="button" aria-label="Previous month">&lt;</button>
        <span>${months[monthIdx0]} ${year}</span>
        <button type="button" aria-label="Next month">&gt;</button>
      </div>
      <div><span>Su</span><span>Mo</span><span>Tu</span><span>We</span><span>Th</span><span>Fr</span><span>Sa</span></div>
      <div>
        <button type="button">29</button><button type="button">30</button>
        ${Array.from({ length: 31 }, (_, i) => `<button type="button">${i + 1}</button>`).join('')}
        <button type="button">1</button><button type="button">2</button>
      </div>
    `;
    wrap.querySelector('[aria-label="Previous month"]').addEventListener('click', (e) => {
      e.stopPropagation();
      monthIdx0 -= 1;
      renderCal(wrap);
    });
    wrap.querySelectorAll('button').forEach((b) => {
      if (b.textContent === '17') {
        b.addEventListener('click', (e) => {
          e.stopPropagation();
          iss.value = `${year}-${String(monthIdx0 + 1).padStart(2, '0')}-17`;
          wrap.remove();
        });
      }
    });
  };

  iss.addEventListener('click', (e) => {
    e.stopPropagation();
    if (doc.getElementById('tw-cal')) return;
    const pop = doc.createElement('div');
    pop.id = 'tw-cal';
    pop.className = 'absolute shadow-lg rounded-lg bg-white';
    renderCal(pop);
    doc.body.appendChild(pop);
  });

  const res = await runTasheerPreviewOrFillAsync(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    sampleData,
    'fill'
  );
  assert.equal(res.fields.find((f) => f.key === 'applicant.issueDate')?.status, 'filled');
  assert.equal(iss.value, '2021-05-17');
});
