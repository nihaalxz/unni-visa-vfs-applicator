import { isValidCalendarDate, toIsoDateString } from '../shared/date-format.ts';

export type PrimeNgCalendarDiagnostic =
  | 'Calendar trigger not found'
  | 'Calendar overlay not found'
  | 'Year selector unavailable'
  | 'Target year unavailable'
  | 'Month selector unavailable'
  | 'Target date disabled'
  | 'Date selection rejected'
  | 'Value verification failed'
  | 'Calendar operation timed out';

export interface PrimeNgDateFillResult {
  status: 'filled' | 'manual-entry-required';
  diagnostic?: PrimeNgCalendarDiagnostic;
  value?: string;
}

export interface PrimeNgFillOptions {
  timeoutMs?: number;
  stepDelayMs?: number;
  signal?: AbortSignal;
}

const MONTH_NAMES = [
  'january', 'february', 'march', 'april', 'may', 'june',
  'july', 'august', 'september', 'october', 'november', 'december'
] as const;

const MONTH_SHORT = [
  'jan', 'feb', 'mar', 'apr', 'may', 'jun',
  'jul', 'aug', 'sep', 'oct', 'nov', 'dec'
] as const;

export interface ParsedCalendarDate {
  iso: string;
  year: number;
  month: number; // 1-12
  monthIdx0: number; // 0-11
  day: number; // 1-31
  monthFull: string;
  monthAbbr: string;
}

export function parseStrictIsoDate(raw: string): ParsedCalendarDate | null {
  const iso = toIsoDateString(raw);
  if (!iso) return null;
  const parts = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso);
  if (!parts) return null;
  const year = Number(parts[1]);
  const month = Number(parts[2]);
  const day = Number(parts[3]);
  if (!isValidCalendarDate(year, month, day)) return null;
  const monthIdx0 = month - 1;
  return {
    iso,
    year,
    month,
    monthIdx0,
    day,
    monthFull: MONTH_NAMES[monthIdx0] ?? '',
    monthAbbr: MONTH_SHORT[monthIdx0] ?? ''
  };
}

export function isPrimeNgDatePickerControl(el: Element): boolean {
  if (!(el instanceof HTMLElement)) return false;
  return (
    el.classList.contains('p-datepicker-input') ||
    Boolean(el.closest('p-datepicker, [data-pc-name="datepicker"], tc-control-date'))
  );
}

function isVisibleElement(doc: Document, el: Element | null): boolean {
  if (!(el instanceof HTMLElement)) return false;
  if (el.hasAttribute('hidden') || el.getAttribute('aria-hidden') === 'true') return false;
  if (el.style.display === 'none' || el.style.visibility === 'hidden') return false;
  const win = doc.defaultView;
  if (win && typeof win.getComputedStyle === 'function') {
    const style = win.getComputedStyle(el);
    if (style.display === 'none' || style.visibility === 'hidden') return false;
  }
  return true;
}

function isDisabledElement(el: Element): boolean {
  if (el instanceof HTMLButtonElement || el instanceof HTMLInputElement || el instanceof HTMLSelectElement) {
    if (el.disabled) return true;
  }
  if (
    el.getAttribute('aria-disabled') === 'true' ||
    el.getAttribute('data-p-disabled') === 'true' ||
    el.classList.contains('p-disabled')
  ) {
    return true;
  }
  const parentCell = el.closest('td, [role="gridcell"]');
  if (
    parentCell &&
    (parentCell.getAttribute('aria-disabled') === 'true' ||
      parentCell.getAttribute('data-p-disabled') === 'true' ||
      parentCell.classList.contains('p-disabled'))
  ) {
    return true;
  }
  return false;
}

function dispatchPointerClick(el: HTMLElement): void {
  const win = el.ownerDocument.defaultView;
  const MouseEvt = win?.MouseEvent ?? MouseEvent;
  el.dispatchEvent(new MouseEvt('mousedown', { bubbles: true, cancelable: true }));
  el.dispatchEvent(new MouseEvt('mouseup', { bubbles: true, cancelable: true }));
  el.click();
}

function dispatchInputChangeEvents(el: Element): void {
  const win = el.ownerDocument.defaultView;
  const EventCtor = win?.Event ?? Event;
  el.dispatchEvent(new EventCtor('input', { bubbles: true }));
  el.dispatchEvent(new EventCtor('change', { bubbles: true }));
}

function waitTick(ms: number, signal?: AbortSignal): Promise<void> {
  if (signal?.aborted) {
    return Promise.reject(new DOMException('Aborted', 'AbortError'));
  }
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => {
      signal?.removeEventListener('abort', onAbort);
      resolve();
    }, ms);
    const onAbort = () => {
      clearTimeout(timer);
      reject(new DOMException('Aborted', 'AbortError'));
    };
    signal?.addEventListener('abort', onAbort, { once: true });
  });
}

function collectCandidateOverlays(doc: Document): HTMLElement[] {
  return Array.from(
    doc.querySelectorAll(
      '[role="dialog"], .p-datepicker-panel, .p-datepicker.p-component:not(p-datepicker), [data-pc-section="panel"]'
    )
  ).filter((el): el is HTMLElement => el instanceof HTMLElement && isVisibleElement(doc, el));
}

function hasDeadlinePassed(deadlineMs: number, signal?: AbortSignal): boolean {
  return Boolean(signal?.aborted) || Date.now() >= deadlineMs;
}

async function waitForOverlay(
  doc: Document,
  input: HTMLInputElement,
  existingOverlays: Set<HTMLElement>,
  deadlineMs: number,
  stepDelayMs: number,
  signal?: AbortSignal
): Promise<{ overlay?: HTMLElement; diagnostic?: PrimeNgCalendarDiagnostic }> {
  const resolveOverlayNow = (): { overlay?: HTMLElement; fatal?: PrimeNgCalendarDiagnostic } => {
    const ariaControls = input.getAttribute('aria-controls');
    if (ariaControls) {
      const target = doc.getElementById(ariaControls);
      if (target && isVisibleElement(doc, target)) {
        return { overlay: target };
      }
      // If aria-controls is present while expanded, wait specifically for that ID — never steal an unrelated dialog
      return {};
    }

    // Without aria-controls, ONLY pick a newly appeared overlay (never pre-existing unrelated calendars)
    const fresh = collectCandidateOverlays(doc).filter((el) => !existingOverlays.has(el));
    if (fresh.length === 1) {
      return { overlay: fresh[0]! };
    }
    if (fresh.length > 1) {
      return { overlay: fresh[fresh.length - 1]! };
    }
    return {};
  };

  const immediate = resolveOverlayNow();
  if (immediate.overlay && input.getAttribute('aria-expanded') === 'true') {
    return { overlay: immediate.overlay };
  }

  return await new Promise((resolve) => {
    let settled = false;
    let observer: MutationObserver | null = null;
    let pollTimer: ReturnType<typeof setInterval> | null = null;

    const cleanup = () => {
      observer?.disconnect();
      if (pollTimer !== null) clearInterval(pollTimer);
      signal?.removeEventListener('abort', onAbort);
    };

    const finish = (res: { overlay?: HTMLElement; diagnostic?: PrimeNgCalendarDiagnostic }) => {
      if (settled) return;
      settled = true;
      cleanup();
      resolve(res);
    };

    const check = () => {
      if (signal?.aborted) {
        finish({ diagnostic: 'Calendar operation timed out' });
        return;
      }
      const { overlay } = resolveOverlayNow();
      const expanded = input.getAttribute('aria-expanded');
      // Wait for aria-expanded="true" when attribute exists, or when aria-controls target becomes visible
      if (overlay && (expanded === 'true' || expanded === null)) {
        finish({ overlay });
        return;
      }
      if (Date.now() >= deadlineMs) {
        finish({
          diagnostic:
            input.getAttribute('aria-expanded') === 'true'
              ? 'Calendar overlay not found'
              : 'Calendar operation timed out'
        });
      }
    };

    const onAbort = () => finish({ diagnostic: 'Calendar operation timed out' });
    signal?.addEventListener('abort', onAbort, { once: true });

    const MutObs = doc.defaultView?.MutationObserver ?? (typeof MutationObserver !== 'undefined' ? MutationObserver : null);
    if (MutObs && doc.body) {
      observer = new MutObs(() => check());
      observer.observe(doc.body, {
        childList: true,
        subtree: true,
        attributes: true,
        attributeFilter: ['aria-expanded', 'aria-controls', 'style', 'hidden', 'class']
      });
    }

    pollTimer = setInterval(check, Math.max(15, Math.min(40, stepDelayMs || 20)));
  });
}

function findCalendarTrigger(doc: Document, input: HTMLInputElement): HTMLElement | null {
  if (isDisabledElement(input)) return null;
  if (isVisibleElement(doc, input)) return input;

  const host = input.closest('p-datepicker, tc-control-date, [data-pc-name="datepicker"]');
  const triggerBtn = host?.querySelector(
    'button.p-datepicker-dropdown, button[aria-haspopup="dialog"], button'
  );
  if (triggerBtn instanceof HTMLElement && isVisibleElement(doc, triggerBtn) && !isDisabledElement(triggerBtn)) {
    return triggerBtn;
  }
  return null;
}

function extractLeafTexts(root: HTMLElement): string {
  const doc = root.ownerDocument;
  const walker = doc.createTreeWalker(root, 4 /* NodeFilter.SHOW_TEXT */);
  const parts: string[] = [];
  let node: Node | null;
  while ((node = walker.nextNode())) {
    const val = (node.nodeValue || '').trim();
    if (val) parts.push(val);
  }
  return parts.join(' ').replace(/\s+/g, ' ').trim();
}

function readTitleRegion(overlay: HTMLElement): HTMLElement {
  return (
    (overlay.querySelector('.p-datepicker-title, [data-pc-section="title"], .p-datepicker-header') as HTMLElement | null) ??
    overlay
  );
}

function parseHeaderMonthYear(overlay: HTMLElement): { monthIdx0?: number; year?: number } {
  const titleEl = readTitleRegion(overlay);
  const selectYear = overlay.querySelector('.p-datepicker-select-year, [data-pc-section="selectyear"]');
  const selectMonth = overlay.querySelector('.p-datepicker-select-month, [data-pc-section="selectmonth"]');

  let monthIdx0: number | undefined;
  let year: number | undefined;

  if (selectYear && selectYear.textContent) {
    const ym = /\b(19\d{2}|20\d{2}|21\d{2})\b/.exec(selectYear.textContent);
    if (ym) year = Number(ym[1]);
  }
  if (selectMonth && selectMonth.textContent) {
    const mNorm = selectMonth.textContent.trim().toLowerCase();
    const full = MONTH_NAMES.indexOf(mNorm as (typeof MONTH_NAMES)[number]);
    const abbr = MONTH_SHORT.indexOf(mNorm as (typeof MONTH_SHORT)[number]);
    if (full >= 0) monthIdx0 = full;
    else if (abbr >= 0) monthIdx0 = abbr;
  }

  if (year === undefined || monthIdx0 === undefined) {
    const text = extractLeafTexts(titleEl);
    if (year === undefined) {
      const ym = /\b(19\d{2}|20\d{2}|21\d{2})\b/.exec(text);
      if (ym) year = Number(ym[1]);
    }
    if (monthIdx0 === undefined) {
      const mPat = `${MONTH_NAMES.join('|')}|${MONTH_SHORT.join('|')}`;
      const mm = new RegExp(`(?:^|[^a-z])(${mPat})(?:$|[^a-z])`, 'i').exec(text);
      if (mm) {
        const mNorm = mm[1]!.toLowerCase();
        const full = MONTH_NAMES.indexOf(mNorm as (typeof MONTH_NAMES)[number]);
        const abbr = MONTH_SHORT.indexOf(mNorm as (typeof MONTH_SHORT)[number]);
        if (full >= 0) monthIdx0 = full;
        else if (abbr >= 0) monthIdx0 = abbr;
      }
    }
  }

  return { monthIdx0, year };
}

function findPrevNextButtons(overlay: HTMLElement): { prevBtn?: HTMLElement; nextBtn?: HTMLElement } {
  const prevBtn =
    (overlay.querySelector(
      '.p-datepicker-prev-button, button[data-pc-section="prevbutton"], button.p-datepicker-prev, button[aria-label*="Previous" i]'
    ) as HTMLElement | null) ?? undefined;
  const nextBtn =
    (overlay.querySelector(
      '.p-datepicker-next-button, button[data-pc-section="nextbutton"], button.p-datepicker-next, button[aria-label*="Next" i]'
    ) as HTMLElement | null) ?? undefined;

  if (prevBtn || nextBtn) {
    return { prevBtn, nextBtn };
  }

  const header = overlay.querySelector('.p-datepicker-header, [data-pc-section="header"]') ?? overlay;
  const arrows = Array.from(header.querySelectorAll('button')).filter((b) => {
    const t = (b.textContent || '').trim();
    const aria = (b.getAttribute('aria-label') || '').toLowerCase();
    return (
      t === '<' || t === '>' || t === '‹' || t === '›' ||
      aria.includes('prev') || aria.includes('next') ||
      (t === '' && b.querySelector('svg') !== null)
    );
  });

  return {
    prevBtn: arrows.length >= 2 ? arrows[0] : undefined,
    nextBtn: arrows.length >= 2 ? arrows[arrows.length - 1] : undefined
  };
}

function getYearCells(overlay: HTMLElement): HTMLElement[] {
  const selector = [
    '.p-datepicker-year-view .p-datepicker-year',
    '[data-pc-section="yearview"] [data-pc-section="year"]',
    '.p-yearpicker .p-yearpicker-year',
    '[data-pc-section="year"]'
  ].join(', ');
  const direct = Array.from(overlay.querySelectorAll(selector)).filter(
    (el): el is HTMLElement => el instanceof HTMLElement && isVisibleElement(overlay.ownerDocument, el)
  );
  if (direct.length > 0) return direct;

  // Fallback inside explicit year view containers only
  const viewContainer = overlay.querySelector('.p-datepicker-year-view, [data-pc-section="yearview"], .p-yearpicker');
  if (!viewContainer) return [];
  return Array.from(viewContainer.querySelectorAll('button, span, div')).filter(
    (el): el is HTMLElement =>
      el instanceof HTMLElement &&
      isVisibleElement(overlay.ownerDocument, el) &&
      el.children.length === 0 &&
      /^(19\d{2}|20\d{2}|21\d{2})$/.test((el.textContent || '').trim())
  );
}

function getMonthCells(overlay: HTMLElement): HTMLElement[] {
  const selector = [
    '.p-datepicker-month-view .p-datepicker-month',
    '[data-pc-section="monthview"] [data-pc-section="month"]',
    '.p-monthpicker .p-monthpicker-month',
    '[data-pc-section="month"]'
  ].join(', ');
  const direct = Array.from(overlay.querySelectorAll(selector)).filter(
    (el): el is HTMLElement => el instanceof HTMLElement && isVisibleElement(overlay.ownerDocument, el)
  );
  if (direct.length > 0) return direct;

  const viewContainer = overlay.querySelector('.p-datepicker-month-view, [data-pc-section="monthview"], .p-monthpicker');
  if (!viewContainer) return [];
  const allMonthTokens = new Set<string>([...MONTH_NAMES, ...MONTH_SHORT]);
  return Array.from(viewContainer.querySelectorAll('button, span, div')).filter(
    (el): el is HTMLElement =>
      el instanceof HTMLElement &&
      isVisibleElement(overlay.ownerDocument, el) &&
      el.children.length === 0 &&
      allMonthTokens.has((el.textContent || '').trim().toLowerCase())
  );
}

async function navigateYearAsync(
  overlay: HTMLElement,
  target: ParsedCalendarDate,
  deadlineMs: number,
  stepDelayMs: number,
  signal?: AbortSignal
): Promise<PrimeNgCalendarDiagnostic | null> {
  // 1. Check native <select> year dropdown if present inside overlay
  const selectYearDropdown = Array.from(overlay.querySelectorAll('select')).find((sel) =>
    Array.from(sel.options).some((o) => /^(19|20|21)\d{2}$/.test(o.text.trim()))
  );
  if (selectYearDropdown) {
    if (isDisabledElement(selectYearDropdown)) return 'Year selector unavailable';
    const opt = Array.from(selectYearDropdown.options).find(
      (o) => !o.disabled && (o.text.trim() === String(target.year) || o.value.trim() === String(target.year))
    );
    if (!opt) return 'Target year unavailable';
    selectYearDropdown.value = opt.value;
    dispatchInputChangeEvents(selectYearDropdown);
    await waitTick(stepDelayMs, signal);
    return null;
  }

  // Check if current header already shows target year and we are already in day view (no year picker needed)
  const initialHeader = parseHeaderMonthYear(overlay);
  if (initialHeader.year === target.year) {
    return null;
  }

  // 2. Locate PrimeNG year selector trigger in header
  const yearSelectorBtn =
    (overlay.querySelector(
      '.p-datepicker-select-year, button[data-pc-section="selectyear"], [data-pc-section="selectyear"]'
    ) as HTMLElement | null) ??
    (Array.from(readTitleRegion(overlay).querySelectorAll('button, [role="button"]')).find((b) =>
      /^(19\d{2}|20\d{2}|21\d{2})$/.test((b.textContent || '').trim())
    ) as HTMLElement | undefined) ??
    null;

  if (!yearSelectorBtn || !isVisibleElement(overlay.ownerDocument, yearSelectorBtn) || isDisabledElement(yearSelectorBtn)) {
    return 'Year selector unavailable';
  }

  dispatchPointerClick(yearSelectorBtn);
  await waitTick(stepDelayMs, signal);

  let yearCells = getYearCells(overlay);
  if (yearCells.length === 0) {
    return 'Year selector unavailable';
  }

  // 3. Decade navigation until target year appears in grid (bounded)
  for (let step = 0; step < 25; step += 1) {
    if (hasDeadlinePassed(deadlineMs, signal)) return 'Calendar operation timed out';

    yearCells = getYearCells(overlay);
    const matchedCell = yearCells.find((cell) => Number((cell.textContent || '').trim()) === target.year);
    if (matchedCell) {
      if (isDisabledElement(matchedCell)) {
        return 'Target year unavailable';
      }
      dispatchPointerClick(matchedCell);
      await waitTick(stepDelayMs, signal);
      return null;
    }

    const visibleYears = yearCells
      .map((c) => Number((c.textContent || '').trim()))
      .filter((n) => !Number.isNaN(n));
    if (visibleYears.length === 0) return 'Target year unavailable';

    const minVisible = Math.min(...visibleYears);
    const maxVisible = Math.max(...visibleYears);
    const { prevBtn, nextBtn } = findPrevNextButtons(overlay);
    const navBtn = target.year < minVisible ? prevBtn : target.year > maxVisible ? nextBtn : undefined;

    if (!navBtn || !isVisibleElement(overlay.ownerDocument, navBtn) || isDisabledElement(navBtn)) {
      return 'Target year unavailable';
    }

    dispatchPointerClick(navBtn);
    await waitTick(stepDelayMs, signal);
  }

  return 'Target year unavailable';
}

async function navigateMonthAsync(
  overlay: HTMLElement,
  target: ParsedCalendarDate,
  deadlineMs: number,
  stepDelayMs: number,
  signal?: AbortSignal
): Promise<PrimeNgCalendarDiagnostic | null> {
  if (hasDeadlinePassed(deadlineMs, signal)) return 'Calendar operation timed out';

  // If clicking a year inside PrimeNG transitioned directly into month picker view, pick month without clicking title again
  let monthCells = getMonthCells(overlay);
  if (monthCells.length === 0) {
    const selectMonthDropdown = Array.from(overlay.querySelectorAll('select')).find((sel) =>
      Array.from(sel.options).some((o) => {
        const t = o.text.trim().toLowerCase();
        return t === 'january' || t === 'jan' || t === 'february' || t === 'feb';
      })
    );
    if (selectMonthDropdown) {
      if (isDisabledElement(selectMonthDropdown)) return 'Month selector unavailable';
      const opt = Array.from(selectMonthDropdown.options).find((o) => {
        const t = o.text.trim().toLowerCase();
        const v = o.value.trim().toLowerCase();
        return (
          !o.disabled &&
          (t === target.monthFull || t === target.monthAbbr || v === String(target.monthIdx0) || v === String(target.month))
        );
      });
      if (!opt) return 'Month selector unavailable';
      selectMonthDropdown.value = opt.value;
      dispatchInputChangeEvents(selectMonthDropdown);
      await waitTick(stepDelayMs, signal);
      return null;
    }

    const header = parseHeaderMonthYear(overlay);
    if (header.monthIdx0 === target.monthIdx0 && header.year === target.year) {
      return null;
    }

    const monthSelectorBtn =
      (overlay.querySelector(
        '.p-datepicker-select-month, button[data-pc-section="selectmonth"], [data-pc-section="selectmonth"]'
      ) as HTMLElement | null) ??
      (Array.from(readTitleRegion(overlay).querySelectorAll('button, [role="button"]')).find((b) => {
        const t = (b.textContent || '').trim().toLowerCase();
        return MONTH_NAMES.includes(t as (typeof MONTH_NAMES)[number]) || MONTH_SHORT.includes(t as (typeof MONTH_SHORT)[number]);
      }) as HTMLElement | undefined) ??
      null;

    if (!monthSelectorBtn || !isVisibleElement(overlay.ownerDocument, monthSelectorBtn) || isDisabledElement(monthSelectorBtn)) {
      return 'Month selector unavailable';
    }

    dispatchPointerClick(monthSelectorBtn);
    await waitTick(stepDelayMs, signal);
    monthCells = getMonthCells(overlay);
  }

  if (monthCells.length === 0) {
    return 'Month selector unavailable';
  }

  const matchedMonth = monthCells.find((cell) => {
    const t = (cell.textContent || '').trim().toLowerCase();
    return t === target.monthFull || t === target.monthAbbr;
  });

  if (!matchedMonth || isDisabledElement(matchedMonth)) {
    return 'Month selector unavailable';
  }

  dispatchPointerClick(matchedMonth);
  await waitTick(stepDelayMs, signal);
  return null;
}

function selectPrimeNgDayCell(
  overlay: HTMLElement,
  target: ParsedCalendarDate
): { cell?: HTMLElement; diagnostic?: PrimeNgCalendarDiagnostic } {
  const calendarDaySelector = [
    '.p-datepicker-calendar td span.p-datepicker-day',
    '.p-datepicker-calendar td button.p-datepicker-day',
    '[data-pc-section="day"]',
    '.p-datepicker-day',
    '[role="gridcell"] button',
    '[role="gridcell"] span',
    '.p-datepicker-calendar td span',
    '.p-datepicker-calendar td button'
  ].join(', ');

  const rawCandidates = Array.from(overlay.querySelectorAll(calendarDaySelector)).filter(
    (el): el is HTMLElement => {
      if (!(el instanceof HTMLElement) || !isVisibleElement(overlay.ownerDocument, el)) return false;
      const txt = (el.textContent || '').trim();
      return txt === String(target.day);
    }
  );

  // Deduplicate nested elements (e.g. td button > span) and exclude adjacent/other-month cells
  const inMonthCandidates: HTMLElement[] = [];
  for (const el of rawCandidates) {
    if (el.children.length > 0 && rawCandidates.some((other) => other !== el && el.contains(other))) {
      continue;
    }
    const td = el.closest('td, [role="gridcell"]');
    const isOtherMonth =
      el.classList.contains('p-datepicker-other-month') ||
      el.getAttribute('data-p-other-month') === 'true' ||
      Boolean(td?.classList.contains('p-datepicker-other-month')) ||
      td?.getAttribute('data-p-other-month') === 'true';

    if (isOtherMonth) continue;
    inMonthCandidates.push(el);
  }

  if (inMonthCandidates.length === 0) {
    return { diagnostic: 'Date selection rejected' };
  }

  const enabledMatches = inMonthCandidates.filter((el) => !isDisabledElement(el));
  if (enabledMatches.length === 0) {
    return { diagnostic: 'Target date disabled' };
  }

  if (enabledMatches.length > 1) {
    return { diagnostic: 'Date selection rejected' };
  }

  return { cell: enabledMatches[0]! };
}

function hasVisibleFieldValidationError(input: HTMLInputElement): boolean {
  if (input.getAttribute('aria-invalid') === 'true' || input.classList.contains('ng-invalid') && input.classList.contains('p-invalid')) {
    return true;
  }
  const host = input.closest('tc-control-date, .field-group, .form-group');
  if (!host) return false;
  const errEl = host.querySelector('.p-error, [role="alert"], .text-red-500, .text-red-600, .text-danger, small.p-invalid');
  return Boolean(errEl && isVisibleElement(input.ownerDocument, errEl) && (errEl.textContent || '').trim().length > 0);
}

function closeOverlayCleanly(doc: Document, input: HTMLInputElement): void {
  const win = doc.defaultView;
  const KeyEvt = win?.KeyboardEvent ?? KeyboardEvent;
  doc.dispatchEvent(new KeyEvt('keydown', { key: 'Escape', bubbles: true }));
  input.dispatchEvent(new KeyEvt('keydown', { key: 'Escape', bubbles: true }));
}

export async function fillPrimeNgDatePickerAsync(
  doc: Document,
  input: HTMLInputElement,
  isoValue: string,
  options: PrimeNgFillOptions = {}
): Promise<PrimeNgDateFillResult> {
  const parsed = parseStrictIsoDate(isoValue);
  if (!parsed) {
    return { status: 'manual-entry-required', diagnostic: 'Value verification failed' };
  }

  const timeoutMs = options.timeoutMs ?? 2500;
  const stepDelayMs = options.stepDelayMs ?? 20;
  const deadlineMs = Date.now() + timeoutMs;

  const trigger = findCalendarTrigger(doc, input);
  if (!trigger) {
    return { status: 'manual-entry-required', diagnostic: 'Calendar trigger not found' };
  }

  const preExistingOverlays = new Set(collectCandidateOverlays(doc));
  let openedOverlay: HTMLElement | undefined;

  try {
    dispatchPointerClick(trigger);
    const openResult = await waitForOverlay(doc, input, preExistingOverlays, deadlineMs, stepDelayMs, options.signal);
    if (!openResult.overlay) {
      return {
        status: 'manual-entry-required',
        diagnostic: openResult.diagnostic ?? 'Calendar overlay not found'
      };
    }
    openedOverlay = openResult.overlay;

    // 1. Year & decade navigation
    const yearErr = await navigateYearAsync(openedOverlay, parsed, deadlineMs, stepDelayMs, options.signal);
    if (yearErr) {
      return { status: 'manual-entry-required', diagnostic: yearErr };
    }

    // 2. Month selection
    const monthErr = await navigateMonthAsync(openedOverlay, parsed, deadlineMs, stepDelayMs, options.signal);
    if (monthErr) {
      return { status: 'manual-entry-required', diagnostic: monthErr };
    }

    // Verify header reflects target Year and Month if header labels exist
    const afterHeader = parseHeaderMonthYear(openedOverlay);
    if (
      (afterHeader.year !== undefined && afterHeader.year !== parsed.year) ||
      (afterHeader.monthIdx0 !== undefined && afterHeader.monthIdx0 !== parsed.monthIdx0)
    ) {
      return { status: 'manual-entry-required', diagnostic: 'Date selection rejected' };
    }

    // 3. Day selection (excluding disabled and other-month dates)
    const { cell: dayCell, diagnostic: dayDiag } = selectPrimeNgDayCell(openedOverlay, parsed);
    if (!dayCell) {
      return { status: 'manual-entry-required', diagnostic: dayDiag ?? 'Date selection rejected' };
    }

    dispatchPointerClick(dayCell);
    await waitTick(stepDelayMs, options.signal);

    // 4. Value verification & post-blur persistence check (without removing readonly)
    const win = doc.defaultView;
    const EventCtor = win?.Event ?? Event;
    input.dispatchEvent(new EventCtor('blur', { bubbles: true }));
    await waitTick(stepDelayMs, options.signal);

    const actual = toIsoDateString(input.value);
    if (actual !== parsed.iso) {
      const stillOpen = isVisibleElement(doc, openedOverlay);
      return {
        status: 'manual-entry-required',
        diagnostic: !input.value.trim() && stillOpen ? 'Date selection rejected' : 'Value verification failed'
      };
    }

    if (hasVisibleFieldValidationError(input)) {
      return { status: 'manual-entry-required', diagnostic: 'Value verification failed' };
    }

    return { status: 'filled', value: actual };
  } catch (err) {
    if (err instanceof DOMException && err.name === 'AbortError') {
      return { status: 'manual-entry-required', diagnostic: 'Calendar operation timed out' };
    }
    return { status: 'manual-entry-required', diagnostic: 'Calendar operation timed out' };
  } finally {
    if (openedOverlay && isVisibleElement(doc, openedOverlay)) {
      closeOverlayCleanly(doc, input);
    }
  }
}
