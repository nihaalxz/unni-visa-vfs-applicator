import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import { JSDOM } from 'jsdom';
import { runTasheerPreviewOrFillAsync } from '../src/content/field-filler.ts';
import { fillPrimeNgDatePickerAsync, parseStrictIsoDate } from '../src/content/primeng-datepicker.ts';

const MONTHS = [
  'January', 'February', 'March', 'April', 'May', 'June',
  'July', 'August', 'September', 'October', 'November', 'December'
];
const MONTHS_SHORT = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

function setupPrimeDom(html) {
  const dom = new JSDOM(html, { url: 'https://connect.tasheer.com/appointment-services/booking-steps' });
  globalThis.HTMLInputElement = dom.window.HTMLInputElement;
  globalThis.HTMLSelectElement = dom.window.HTMLSelectElement;
  globalThis.HTMLTextAreaElement = dom.window.HTMLTextAreaElement;
  globalThis.HTMLLabelElement = dom.window.HTMLLabelElement;
  globalThis.HTMLButtonElement = dom.window.HTMLButtonElement;
  globalThis.HTMLElement = dom.window.HTMLElement;
  globalThis.HTMLDivElement = dom.window.HTMLDivElement;
  globalThis.Event = dom.window.Event;
  globalThis.InputEvent = dom.window.InputEvent;
  globalThis.MouseEvent = dom.window.MouseEvent;
  globalThis.KeyboardEvent = dom.window.KeyboardEvent;
  globalThis.MutationObserver = dom.window.MutationObserver;
  return dom;
}

/**
 * Mounts realistic Angular PrimeNG p-datepicker behavior with appendto="body",
 * dynamic pc* IDs, decade/year/month/day views, disabled date ranges, and concurrency tracking.
 */
function attachPrimeNgOverlayController(doc, input, config = {}) {
  const tracker = config.tracker ?? { activeCount: 0, maxConcurrent: 0 };
  const panelId = config.panelId ?? `pc_dyn_${Math.floor(Math.random() * 10000)}`;
  const initialYear = config.initialYear ?? 2026;
  const initialMonth = config.initialMonth ?? 11; // December (0-indexed)
  const disabledDates = new Set(config.disabledDates ?? []);
  const disabledYears = new Set(config.disabledYears ?? []);
  const omitYearBtn = Boolean(config.omitYearBtn);
  const omitMonthBtn = Boolean(config.omitMonthBtn);
  const rejectDayClick = Boolean(config.rejectDayClick);
  const revertOnBlurValue = config.revertOnBlurValue ?? null;
  const setValidationErrorOnUpdate = Boolean(config.setValidationErrorOnUpdate);
  const openDelayMs = config.openDelayMs ?? 12;

  let curYear = initialYear;
  let curMonth = initialMonth;
  let decadeStart = Math.floor(curYear / 10) * 10;
  let view = 'day'; // 'day' | 'month' | 'year'
  let panel = null;

  const closePanel = () => {
    if (panel) {
      panel.remove();
      panel = null;
      tracker.activeCount = Math.max(0, tracker.activeCount - 1);
    }
    input.setAttribute('aria-expanded', 'false');
    input.removeAttribute('aria-controls');
  };

  if (revertOnBlurValue !== null) {
    input.addEventListener('blur', () => {
      if (input.value) {
        input.value = revertOnBlurValue;
      }
    });
  }

  const renderPanel = () => {
    if (!panel) return;
    if (view === 'year') {
      const years = Array.from({ length: 10 }, (_, i) => decadeStart + i);
      panel.innerHTML = `
        <div class="p-datepicker-header" data-pc-section="header">
          <button type="button" class="p-datepicker-prev-button" data-pc-section="prevbutton" aria-label="Previous Decade">&lt;</button>
          <div class="p-datepicker-title" data-pc-section="title">${decadeStart} - ${decadeStart + 9}</div>
          <button type="button" class="p-datepicker-next-button" data-pc-section="nextbutton" aria-label="Next Decade">&gt;</button>
        </div>
        <div class="p-datepicker-year-view" data-pc-section="yearview">
          ${years
            .map((y) => {
              const dis = disabledYears.has(y);
              return `<span class="p-datepicker-year ${dis ? 'p-disabled' : ''}" data-pc-section="year" data-p-disabled="${dis}">${y}</span>`;
            })
            .join('')}
        </div>
      `;
      panel.querySelector('[data-pc-section="prevbutton"]').addEventListener('click', () => {
        decadeStart -= 10;
        renderPanel();
      });
      panel.querySelector('[data-pc-section="nextbutton"]').addEventListener('click', () => {
        decadeStart += 10;
        renderPanel();
      });
      panel.querySelectorAll('[data-pc-section="year"]').forEach((el) => {
        el.addEventListener('click', () => {
          if (el.getAttribute('data-p-disabled') === 'true') return;
          curYear = Number(el.textContent.trim());
          view = 'month';
          renderPanel();
        });
      });
      return;
    }

    if (view === 'month') {
      panel.innerHTML = `
        <div class="p-datepicker-header" data-pc-section="header">
          <button type="button" class="p-datepicker-prev-button" data-pc-section="prevbutton" aria-label="Previous Year">&lt;</button>
          <div class="p-datepicker-title" data-pc-section="title">
            <button type="button" class="p-datepicker-select-year" data-pc-section="selectyear">${curYear}</button>
          </div>
          <button type="button" class="p-datepicker-next-button" data-pc-section="nextbutton" aria-label="Next Year">&gt;</button>
        </div>
        <div class="p-datepicker-month-view" data-pc-section="monthview">
          ${MONTHS_SHORT.map((m) => `<span class="p-datepicker-month" data-pc-section="month">${m}</span>`).join('')}
        </div>
      `;
      panel.querySelectorAll('[data-pc-section="month"]').forEach((el, idx) => {
        el.addEventListener('click', () => {
          curMonth = idx;
          view = 'day';
          renderPanel();
        });
      });
      return;
    }

    // Day view
    const daysInMonth = new Date(Date.UTC(curYear, curMonth + 1, 0)).getUTCDate();
    const daysHtml = Array.from({ length: daysInMonth }, (_, i) => {
      const d = i + 1;
      const iso = `${curYear}-${String(curMonth + 1).padStart(2, '0')}-${String(d).padStart(2, '0')}`;
      const isDis = disabledDates.has(iso);
      return `<td data-p-other-month="false"><span class="p-datepicker-day ${isDis ? 'p-disabled' : ''}" data-pc-section="day" data-p-disabled="${isDis}">${d}</span></td>`;
    }).join('');

    panel.innerHTML = `
      <div class="p-datepicker-header" data-pc-section="header">
        <button type="button" class="p-datepicker-prev-button" data-pc-section="prevbutton" aria-label="Previous Month">&lt;</button>
        <div class="p-datepicker-title" data-pc-section="title">
          ${omitMonthBtn ? `<span>${MONTHS[curMonth]}</span>` : `<button type="button" class="p-datepicker-select-month" data-pc-section="selectmonth">${MONTHS[curMonth]}</button>`}
          ${omitYearBtn ? `<span>${curYear}</span>` : `<button type="button" class="p-datepicker-select-year" data-pc-section="selectyear">${curYear}</button>`}
        </div>
        <button type="button" class="p-datepicker-next-button" data-pc-section="nextbutton" aria-label="Next Month">&gt;</button>
      </div>
      <div class="p-datepicker-calendar-container">
        <table class="p-datepicker-calendar">
          <tbody>
            <tr>
              <td class="p-datepicker-other-month" data-p-other-month="true"><span class="p-datepicker-day p-datepicker-other-month" data-p-other-month="true">18</span></td>
              ${daysHtml}
              <td class="p-datepicker-other-month" data-p-other-month="true"><span class="p-datepicker-day p-datepicker-other-month" data-p-other-month="true">19</span></td>
            </tr>
          </tbody>
        </table>
      </div>
    `;

    panel.querySelector('[data-pc-section="selectyear"]')?.addEventListener('click', () => {
      decadeStart = Math.floor(curYear / 10) * 10;
      view = 'year';
      renderPanel();
    });
    panel.querySelector('[data-pc-section="selectmonth"]')?.addEventListener('click', () => {
      view = 'month';
      renderPanel();
    });
    panel.querySelectorAll('td:not(.p-datepicker-other-month) [data-pc-section="day"]').forEach((dayEl) => {
      dayEl.addEventListener('click', () => {
        if (rejectDayClick || dayEl.getAttribute('data-p-disabled') === 'true') return;
        const d = Number(dayEl.textContent.trim());
        const iso = `${curYear}-${String(curMonth + 1).padStart(2, '0')}-${String(d).padStart(2, '0')}`;
        input.value = iso;
        if (setValidationErrorOnUpdate) {
          input.setAttribute('aria-invalid', 'true');
        }
        closePanel();
      });
    });
  };

  input.addEventListener('click', () => {
    setTimeout(() => {
      if (panel) return;
      view = 'day';
      panel = doc.createElement('div');
      panel.id = panelId;
      panel.setAttribute('role', 'dialog');
      panel.className = 'p-datepicker-panel p-component p-datepicker';
      doc.body.appendChild(panel);
      input.setAttribute('aria-controls', panelId);
      input.setAttribute('aria-expanded', 'true');
      tracker.activeCount += 1;
      tracker.maxConcurrent = Math.max(tracker.maxConcurrent, tracker.activeCount);
      renderPanel();
    }, openDelayMs);
  });

  doc.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') closePanel();
  });

  return { closePanel };
}

test('PrimeNG DatePicker sequentially fills DOB (1998-07-14), Issue Date (2025-02-19), Expiry Date (2035-02-18) via appendto=body overlays', async () => {
  const html = fs.readFileSync(path.resolve(process.cwd(), 'tests', 'fixtures', 'primeng-step4.html'), 'utf8');
  const dom = setupPrimeDom(html);
  const doc = dom.window.document;

  const tracker = { activeCount: 0, maxConcurrent: 0 };
  const dobInput = doc.querySelector('tc-control-date[label$=".DATE_OF_BIRTH"] input.p-datepicker-input');
  const issueInput = doc.querySelector('tc-control-date[label$=".PASSPORT_ISSUE_DATE"] input.p-datepicker-input');
  const expiryInput = doc.querySelector('tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] input.p-datepicker-input');

  // Notice unrelated dynamic IDs like pc639, pc775 are NOT used by selector matching
  attachPrimeNgOverlayController(doc, dobInput, { panelId: 'pc639', initialYear: 2026, initialMonth: 11, tracker });
  attachPrimeNgOverlayController(doc, issueInput, { panelId: 'pc775', initialYear: 2026, initialMonth: 11, tracker });
  attachPrimeNgOverlayController(doc, expiryInput, { panelId: 'pc901', initialYear: 2026, initialMonth: 11, tracker });

  const result = await runTasheerPreviewOrFillAsync(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    {
      applicantId: 42,
      draft: {},
      applicant: {
        id: 42,
        firstName: 'REHAB',
        passportNumber: 'C7036809',
        dateOfBirth: '1998-07-14',
        issueDate: '2025-02-19',
        expiryDate: '2035-02-18'
      }
    },
    'fill',
    [],
    { timeoutMs: 2500, stepDelayMs: 5 }
  );

  assert.equal(result.fields.find((f) => f.key === 'applicant.dateOfBirth')?.status, 'filled');
  assert.equal(result.fields.find((f) => f.key === 'applicant.issueDate')?.status, 'filled');
  assert.equal(result.fields.find((f) => f.key === 'applicant.expiryDate')?.status, 'filled');

  assert.equal(dobInput.value, '1998-07-14');
  assert.equal(issueInput.value, '2025-02-19');
  assert.equal(expiryInput.value, '2035-02-18');
  assert.equal(dobInput.readOnly, true);
  assert.equal(issueInput.readOnly, true);
  assert.equal(expiryInput.readOnly, true);

  // Strict sequential execution: never >1 calendar overlay open at once
  assert.equal(tracker.maxConcurrent, 1);
  assert.equal(tracker.activeCount, 0);
});

test('PrimeNG DatePicker handles leap year 2024-02-29, preserves conflicting values, and rejects invalid leap day', async () => {
  const html = fs.readFileSync(path.resolve(process.cwd(), 'tests', 'fixtures', 'primeng-step4.html'), 'utf8');
  const dom = setupPrimeDom(html);
  const doc = dom.window.document;

  const dobInput = doc.querySelector('tc-control-date[label$=".DATE_OF_BIRTH"] input.p-datepicker-input');
  const issueInput = doc.querySelector('tc-control-date[label$=".PASSPORT_ISSUE_DATE"] input.p-datepicker-input');
  const expiryInput = doc.querySelector('tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] input.p-datepicker-input');

  attachPrimeNgOverlayController(doc, issueInput, { initialYear: 2026, initialMonth: 11 });
  // Pre-existing conflicting value on expiry must NOT be overwritten
  expiryInput.value = '2034-01-01';
  attachPrimeNgOverlayController(doc, expiryInput, { initialYear: 2026, initialMonth: 11 });

  assert.equal(parseStrictIsoDate('2024-02-29')?.day, 29);
  assert.equal(parseStrictIsoDate('2025-02-29'), null);

  const res = await runTasheerPreviewOrFillAsync(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    {
      applicantId: 43,
      draft: {},
      applicant: {
        id: 43,
        dateOfBirth: '1990-01-01',
        issueDate: '2024-02-29',
        expiryDate: '2035-02-18'
      }
    },
    'fill',
    [],
    { timeoutMs: 2000, stepDelayMs: 5 }
  );

  assert.equal(res.fields.find((f) => f.key === 'applicant.issueDate')?.status, 'filled');
  assert.equal(issueInput.value, '2024-02-29');
  assert.equal(res.fields.find((f) => f.key === 'applicant.expiryDate')?.status, 'already-populated');
  assert.equal(expiryInput.value, '2034-01-01');
  assert.equal(dobInput.value, '');
});

test('PrimeNG DatePicker reports accurate non-PII diagnostics for disabled dates, missing selectors, timeouts, verification errors, and wrong dialogs', async () => {
  const html = fs.readFileSync(path.resolve(process.cwd(), 'tests', 'fixtures', 'primeng-step4.html'), 'utf8');

  // 1. Disabled target date
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] input.p-datepicker-input');
    attachPrimeNgOverlayController(doc, input, { disabledDates: ['2035-02-18'] });
    const res = await fillPrimeNgDatePickerAsync(doc, input, '2035-02-18', { timeoutMs: 1200, stepDelayMs: 5 });
    assert.equal(res.status, 'manual-entry-required');
    assert.equal(res.diagnostic, 'Target date disabled');
  }

  // 2. Year selector unavailable & Target year disabled
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] input.p-datepicker-input');
    attachPrimeNgOverlayController(doc, input, { omitYearBtn: true });
    const res = await fillPrimeNgDatePickerAsync(doc, input, '2035-02-18', { timeoutMs: 1200, stepDelayMs: 5 });
    assert.equal(res.diagnostic, 'Year selector unavailable');
  }
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] input.p-datepicker-input');
    attachPrimeNgOverlayController(doc, input, { disabledYears: [2035] });
    const res = await fillPrimeNgDatePickerAsync(doc, input, '2035-02-18', { timeoutMs: 1200, stepDelayMs: 5 });
    assert.equal(res.diagnostic, 'Target year unavailable');
  }

  // 3. Month selector unavailable (when year already matches header)
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_ISSUE_DATE"] input.p-datepicker-input');
    attachPrimeNgOverlayController(doc, input, { initialYear: 2025, initialMonth: 11, omitMonthBtn: true });
    const res = await fillPrimeNgDatePickerAsync(doc, input, '2025-02-19', { timeoutMs: 1200, stepDelayMs: 5 });
    assert.equal(res.diagnostic, 'Month selector unavailable');
  }

  // 4. Date selection rejected (day click does not populate value)
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_ISSUE_DATE"] input.p-datepicker-input');
    attachPrimeNgOverlayController(doc, input, { rejectDayClick: true });
    const res = await fillPrimeNgDatePickerAsync(doc, input, '2025-02-19', { timeoutMs: 1200, stepDelayMs: 5 });
    assert.equal(res.diagnostic, 'Date selection rejected');
  }

  // 5. Value verification failed (reverted after blur + aria-invalid validation error)
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] input.p-datepicker-input');
    attachPrimeNgOverlayController(doc, input, { revertOnBlurValue: '2026-12-24' });
    const resBlur = await fillPrimeNgDatePickerAsync(doc, input, '2035-02-18', { timeoutMs: 1200, stepDelayMs: 5 });
    assert.equal(resBlur.diagnostic, 'Value verification failed');

    const domErr = setupPrimeDom(html);
    const docErr = domErr.window.document;
    const inputErr = docErr.querySelector('tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] input.p-datepicker-input');
    attachPrimeNgOverlayController(docErr, inputErr, { setValidationErrorOnUpdate: true });
    const resErr = await fillPrimeNgDatePickerAsync(docErr, inputErr, '2035-02-18', { timeoutMs: 1200, stepDelayMs: 5 });
    assert.equal(resErr.diagnostic, 'Value verification failed');
  }

  // 6. Popup timeout
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_ISSUE_DATE"] input.p-datepicker-input');
    // Click never opens overlay -> timed out
    const res = await fillPrimeNgDatePickerAsync(doc, input, '2025-02-19', { timeoutMs: 120, stepDelayMs: 10 });
    assert.equal(res.diagnostic, 'Calendar operation timed out');
  }

  // 7. Incorrect calendar association guard: unrelated open dialog exists while input uses aria-controls
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const unrelatedDialog = doc.createElement('div');
    unrelatedDialog.id = 'unrelated_other_cal';
    unrelatedDialog.setAttribute('role', 'dialog');
    unrelatedDialog.className = 'p-datepicker-panel p-component';
    unrelatedDialog.innerHTML = '<div>February 2025</div><span class="p-datepicker-day">19</span>';
    doc.body.appendChild(unrelatedDialog);

    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_ISSUE_DATE"] input.p-datepicker-input');
    input.setAttribute('aria-controls', 'missing_cal_panel_id');
    const res = await fillPrimeNgDatePickerAsync(doc, input, '2025-02-19', { timeoutMs: 120, stepDelayMs: 10 });
    assert.equal(res.status, 'manual-entry-required');
    assert.equal(input.value, '');
  }

  // 8. Disabled trigger
  {
    const dom = setupPrimeDom(html);
    const doc = dom.window.document;
    const input = doc.querySelector('tc-control-date[label$=".PASSPORT_ISSUE_DATE"] input.p-datepicker-input');
    input.disabled = true;
    const res = await fillPrimeNgDatePickerAsync(doc, input, '2025-02-19', { timeoutMs: 200, stepDelayMs: 10 });
    assert.equal(res.diagnostic, 'Calendar trigger not found');
  }
});

test('PrimeNG p-select with hidden accessible input + visible combobox trigger avoids Ambiguous match and selects option asynchronously', async () => {
  const dom = setupPrimeDom(`
    <!doctype html>
    <html><body><main>
      <h1>Applicants Details</h1>
      <form>
        <div class="flex flex-col">
          <span>Gender *</span>
          <p-select data-pc-name="select">
            <div class="p-hidden-accessible"><input type="text" readonly role="combobox" /></div>
            <span role="combobox" aria-haspopup="listbox" aria-expanded="false" class="p-select-label">Select Gender</span>
            <div class="p-select-dropdown"></div>
          </p-select>
        </div>
      </form>
    </main></body></html>
  `);
  const doc = dom.window.document;
  const triggerSpan = doc.querySelector('span[role="combobox"]');
  const pSelect = doc.querySelector('p-select');

  pSelect.addEventListener('click', () => {
    setTimeout(() => {
      if (doc.getElementById('gender_list')) return;
      const ul = doc.createElement('ul');
      ul.id = 'gender_list';
      ul.setAttribute('role', 'listbox');
      ul.innerHTML = '<li role="option" aria-label="Male">Male</li><li role="option" aria-label="Female">Female</li>';
      doc.body.appendChild(ul);
      triggerSpan.setAttribute('aria-controls', 'gender_list');
      ul.querySelectorAll('[role="option"]').forEach((opt) => {
        opt.addEventListener('click', () => {
          triggerSpan.textContent = opt.textContent;
          ul.remove();
        });
      });
    }, 15);
  });

  const result = await runTasheerPreviewOrFillAsync(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    {
      applicantId: 50,
      draft: {},
      applicant: { id: 50, gender: 'Female' }
    },
    'fill',
    [],
    { stepDelayMs: 10 }
  );

  const genderField = result.fields.find((f) => f.key === 'applicant.gender');
  assert.equal(genderField?.status, 'filled');
  assert.equal(triggerSpan.textContent, 'Female');
});

test('Sequential filterable PrimeNG Passport Type dropdown narrows options and maps Regular -> Normal', async () => {
  const dom = setupPrimeDom(`
    <!doctype html>
    <html><body><main>
      <h1>Applicants Details</h1>
      <form>
        <div class="flex flex-col">
          <span>Gender *</span>
          <p-select data-pc-name="select">
            <span role="combobox" aria-haspopup="listbox" class="p-select-label">Select Gender</span>
            <div class="p-select-dropdown"></div>
          </p-select>
        </div>
        <div class="flex flex-col">
          <span>Passport Type *</span>
          <p-select data-pc-name="select">
            <span role="combobox" aria-haspopup="listbox" class="p-select-label">Select Passport Type</span>
            <div class="p-select-dropdown"></div>
          </p-select>
        </div>
      </form>
    </main></body></html>
  `);
  const doc = dom.window.document;
  const spans = doc.querySelectorAll('span[role="combobox"]');
  const triggers = doc.querySelectorAll('.p-select-dropdown');

  const mountSelect = (labelSpan, triggerDiv, allOptions) => {
    let overlay = null;
    triggerDiv.addEventListener('click', () => {
      if (overlay) {
        overlay.remove();
        overlay = null;
        return;
      }
      setTimeout(() => {
        overlay = doc.createElement('div');
        overlay.className = 'p-select-overlay';
        overlay.innerHTML = `<input class="p-select-filter" type="text" /><ul role="listbox" class="p-select-list"></ul>`;
        const ul = overlay.querySelector('ul');
        const renderList = (items) => {
          ul.innerHTML = items.map((x) => `<li role="option" aria-label="${x}">${x}</li>`).join('');
          ul.querySelectorAll('[role="option"]').forEach((opt) => {
            opt.addEventListener('click', () => {
              labelSpan.textContent = opt.textContent;
              overlay?.remove();
              overlay = null;
            });
          });
        };
        renderList(allOptions);
        overlay.querySelector('input').addEventListener('input', (e) => {
          const q = e.target.value.trim().toLowerCase();
          renderList(allOptions.filter((o) => o.toLowerCase().includes(q)));
        });
        doc.body.appendChild(overlay);
      }, 10);
    });
  };

  mountSelect(spans[0], triggers[0], ['Male', 'Female']);
  mountSelect(spans[1], triggers[1], ['Normal', 'Diplomatic', 'Special', 'Hajj Certificate']);

  const res = await runTasheerPreviewOrFillAsync(
    doc,
    'https://connect.tasheer.com/appointment-services/booking-steps',
    {
      applicantId: 51,
      draft: {},
      applicant: { id: 51, gender: 'Female', passportType: 'Regular' }
    },
    'fill',
    [],
    { stepDelayMs: 10 }
  );

  assert.equal(res.fields.find((f) => f.key === 'applicant.gender')?.status, 'filled');
  assert.equal(res.fields.find((f) => f.key === 'applicant.passportType')?.status, 'filled');
  assert.equal(spans[0].textContent, 'Female');
  assert.equal(spans[1].textContent, 'Normal');
});
