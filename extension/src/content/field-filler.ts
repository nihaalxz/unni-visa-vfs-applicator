import { detectTasheerStep } from '../adapters/tasheer/index.ts';
import type { TasheerFieldDefinition } from '../adapters/tasheer/field-mappings.ts';
import { toIsoDateString } from '../shared/date-format.ts';
import type {
  ExtensionScopedFillData,
  PlannedFieldAction,
  StepInspectionResult
} from '../shared/types.ts';
import { maskIdentifier } from '../shared/validation.ts';
import {
  findMatchingSelectOption,
  getVisibleLabels,
  readCurrentControlValue,
  resolveFieldTarget,
  valuesEquivalent,
  type SupportedControlElement
} from './field-reader.ts';
import {
  fillPrimeNgDatePickerAsync,
  isPrimeNgDatePickerControl,
  type PrimeNgFillOptions
} from './primeng-datepicker.ts';

function emitControlEvents(el: SupportedControlElement, insertedText?: string): void {
  const win = el.ownerDocument.defaultView;
  const EventCtor = win?.Event ?? Event;
  const InputEvtCtor = win?.InputEvent ?? (typeof InputEvent === 'function' ? InputEvent : null);
  const inputEvt =
    InputEvtCtor && insertedText !== undefined
      ? new InputEvtCtor('input', { bubbles: true, inputType: 'insertText', data: insertedText })
      : new EventCtor('input', { bubbles: true });
  el.dispatchEvent(inputEvt);
  el.dispatchEvent(new EventCtor('change', { bubbles: true }));
  el.dispatchEvent(new EventCtor('blur', { bubbles: true }));
}

function setNativeInputValue(el: HTMLInputElement | HTMLTextAreaElement, value: string): void {
  if (typeof el.focus === 'function') {
    el.focus();
  }
  const win = el.ownerDocument.defaultView;
  const proto =
    el instanceof HTMLTextAreaElement
      ? win?.HTMLTextAreaElement?.prototype
      : win?.HTMLInputElement?.prototype;
  const descriptor = proto ? Object.getOwnPropertyDescriptor(proto, 'value') : undefined;
  if (descriptor?.set) {
    descriptor.set.call(el, value);
  } else {
    el.value = value;
  }
  emitControlEvents(el, value);
}

function applySelectOption(
  doc: Document,
  control: SupportedControlElement,
  intended: string
): { status: 'filled' | 'ambiguous-match' | 'manual-entry-required' | 'validation-failed'; selectedLabel?: string; reason?: string } {
  if (control instanceof HTMLSelectElement) {
    const options = Array.from(control.options).map((opt) => ({
      value: opt.value,
      label: opt.text,
      disabled: opt.disabled
    }));

    const { match, ambiguous } = findMatchingSelectOption(options, intended);
    if (ambiguous) {
      return { status: 'ambiguous-match', reason: `Multiple options matched "${intended}"` };
    }
    if (!match) {
      return { status: 'manual-entry-required', reason: `No option matched "${intended}"` };
    }

    control.value = match.value;
    emitControlEvents(control);

    const verified = readCurrentControlValue(control);
    if (!valuesEquivalent(verified, match.label) && !valuesEquivalent(verified, match.value) && control.value !== match.value) {
      return { status: 'validation-failed', reason: 'Post-fill validation failed for select control' };
    }

    return { status: 'filled', selectedLabel: match.label };
  }

  // Accessible combobox / custom listbox or Radix button trigger
  const role = control.getAttribute('role');
  const popup = control.getAttribute('aria-haspopup');
  if (
    role === 'combobox' ||
    popup === 'listbox' ||
    popup === 'menu' ||
    (control instanceof HTMLButtonElement && control.hasAttribute('aria-expanded'))
  ) {
    const controlsId = control.getAttribute('aria-controls');
    if (typeof (control as HTMLElement).click === 'function') {
      (control as HTMLElement).click();
    }

    const listbox =
      (controlsId ? doc.getElementById(controlsId) : null) ??
      doc.querySelector('[role="listbox"], [role="menu"]');
    if (!listbox) {
      return {
        status: 'manual-entry-required',
        reason: 'Custom dropdown opened or needs manual selection (use Copy button)'
      };
    }

    const optionEls = Array.from(listbox.querySelectorAll('[role="option"], [role="menuitem"]'));
    const mapped = optionEls.map((opt) => ({
      value: opt.getAttribute('data-value') || opt.textContent?.trim() || '',
      label: opt.textContent?.trim() || '',
      disabled: opt.getAttribute('aria-disabled') === 'true'
    }));

    const { match, ambiguous } = findMatchingSelectOption(mapped, intended);
    if (ambiguous) {
      return { status: 'ambiguous-match', reason: `Multiple dropdown items matched "${intended}"` };
    }
    if (!match) {
      return { status: 'manual-entry-required', reason: `Option "${intended}" not present in dropdown` };
    }

    const targetOpt = optionEls.find(
      (o) =>
        (o.getAttribute('data-value') || o.textContent?.trim() || '') === match.value &&
        (o.textContent?.trim() || '') === match.label
    );
    if (!targetOpt || !(targetOpt instanceof HTMLElement)) {
      return { status: 'manual-entry-required', reason: 'Matched option element not interactive' };
    }

    targetOpt.click();
    if (!control.textContent?.trim()) {
      control.textContent = match.label;
      control.setAttribute('data-value', match.value);
    }

    return { status: 'filled', selectedLabel: match.label };
  }

  return { status: 'manual-entry-required', reason: 'Custom UI control requires manual entry' };
}

function buildPlannedField(
  doc: Document,
  def: TasheerFieldDefinition,
  data: ExtensionScopedFillData,
  mode: 'preview' | 'fill',
  overwriteFields: Set<string>,
  deferAsyncControls = false
): PlannedFieldAction {
  const intendedValue = def.getValue(data);
  const maskedDisplay = def.sensitive ? maskIdentifier(intendedValue) : intendedValue ?? undefined;
  const resolved = resolveFieldTarget(doc, def);

  if (resolved.statusOverride) {
    return {
      key: def.key,
      label: def.label,
      section: def.section,
      kind: def.kind,
      intendedValue,
      existingValue: null,
      status: resolved.statusOverride,
      reason: resolved.reason,
      sensitive: def.sensitive,
      maskedDisplayValue: maskedDisplay
    };
  }

  const control = resolved.control!;
  const existingValue = readCurrentControlValue(control);

  if (def.kind === 'compare-only') {
    if (!intendedValue) {
      return {
        key: def.key,
        label: def.label,
        section: def.section,
        kind: 'compare-only',
        intendedValue: null,
        existingValue,
        status: 'missing-source-data',
        sensitive: def.sensitive,
        maskedDisplayValue: maskedDisplay
      };
    }

    const matches = valuesEquivalent(existingValue, intendedValue);
    return {
      key: def.key,
      label: def.label,
      section: def.section,
      kind: 'compare-only',
      intendedValue,
      existingValue,
      status: matches ? 'already-populated' : 'mismatch',
      reason: matches
        ? 'Portal value matches verified Texas record'
        : `Read-only value ("${existingValue}") differs from Texas record`,
      sensitive: def.sensitive,
      maskedDisplayValue: maskedDisplay
    };
  }

  if (!intendedValue) {
    return {
      key: def.key,
      label: def.label,
      section: def.section,
      kind: def.kind,
      intendedValue: null,
      existingValue,
      status: 'missing-source-data',
      reason: 'No verified source value in draft/applicant record',
      sensitive: def.sensitive,
      maskedDisplayValue: maskedDisplay
    };
  }

  if (existingValue && !overwriteFields.has(def.key)) {
    const alreadyMatches = valuesEquivalent(existingValue, intendedValue);
    return {
      key: def.key,
      label: def.label,
      section: def.section,
      kind: def.kind,
      intendedValue,
      existingValue,
      status: 'already-populated',
      reason: alreadyMatches
        ? 'Already populated with matching value'
        : 'Existing value preserved; explicit overwrite required',
      sensitive: def.sensitive,
      maskedDisplayValue: maskedDisplay
    };
  }

  if (mode === 'preview') {
    if (control instanceof HTMLSelectElement) {
      const options = Array.from(control.options).map((o) => ({
        value: o.value,
        label: o.text,
        disabled: o.disabled
      }));
      const { match, ambiguous } = findMatchingSelectOption(options, intendedValue);
      if (ambiguous) {
        return {
          key: def.key,
          label: def.label,
          section: def.section,
          kind: def.kind,
          intendedValue,
          existingValue,
          status: 'ambiguous-match',
          reason: `Multiple options matched "${intendedValue}"`,
          sensitive: def.sensitive,
          maskedDisplayValue: maskedDisplay
        };
      }
      if (!match) {
        return {
          key: def.key,
          label: def.label,
          section: def.section,
          kind: def.kind,
          intendedValue,
          existingValue,
          status: 'manual-entry-required',
          reason: `Option "${intendedValue}" not found in dropdown`,
          sensitive: def.sensitive,
          maskedDisplayValue: maskedDisplay
        };
      }
    }

    return {
      key: def.key,
      label: def.label,
      section: def.section,
      kind: def.kind,
      intendedValue,
      existingValue,
      status: 'filled',
      reason: 'Ready to fill',
      sensitive: def.sensitive,
      maskedDisplayValue: maskedDisplay
    };
  }

  // Execute actual fill
  if (def.kind === 'date') {
    const iso = toIsoDateString(intendedValue);
    if (!iso) {
      return {
        key: def.key,
        label: def.label,
        section: def.section,
        kind: def.kind,
        intendedValue,
        existingValue,
        status: 'validation-failed',
        reason: 'Invalid YYYY-MM-DD calendar date',
        sensitive: def.sensitive,
        maskedDisplayValue: maskedDisplay
      };
    }

    if (control instanceof HTMLInputElement || control instanceof HTMLTextAreaElement) {
      if (def.kind === 'date' && control instanceof HTMLInputElement && control.readOnly) {
        return {
          key: def.key,
          label: def.label,
          section: def.section,
          kind: def.kind,
          intendedValue: iso,
          existingValue,
          status: 'manual-entry-required',
          reason: 'Read-only calendar date picker — attempting popup selection or use Copy button',
          sensitive: def.sensitive,
          maskedDisplayValue: maskedDisplay
        };
      }
      setNativeInputValue(control, iso);
      const verified = readCurrentControlValue(control);
      if (verified !== iso) {
        return {
          key: def.key,
          label: def.label,
          section: def.section,
          kind: def.kind,
          intendedValue: iso,
          existingValue,
          status: 'validation-failed',
          reason: 'Post-fill date verification failed',
          sensitive: def.sensitive,
          maskedDisplayValue: maskedDisplay
        };
      }
      return {
        key: def.key,
        label: def.label,
        section: def.section,
        kind: def.kind,
        intendedValue: iso,
        existingValue,
        status: 'filled',
        sensitive: def.sensitive,
        maskedDisplayValue: maskedDisplay
      };
    }

    return {
      key: def.key,
      label: def.label,
      section: def.section,
      kind: def.kind,
      intendedValue: iso,
      existingValue,
      status: 'manual-entry-required',
      reason: 'Custom calendar popup requires manual date selection (use Copy button)',
      sensitive: def.sensitive,
      maskedDisplayValue: maskedDisplay
    };
  }

  if (def.kind === 'select' || def.kind === 'phone-country' || def.kind === 'boolean-select') {
    if (deferAsyncControls && !(control instanceof HTMLSelectElement)) {
      return {
        key: def.key,
        label: def.label,
        section: def.section,
        kind: def.kind,
        intendedValue,
        existingValue,
        status: 'manual-entry-required',
        reason: 'Pending sequential dropdown selection',
        sensitive: def.sensitive,
        maskedDisplayValue: maskedDisplay
      };
    }
    const selectRes = applySelectOption(doc, control, intendedValue);
    return {
      key: def.key,
      label: def.label,
      section: def.section,
      kind: def.kind,
      intendedValue,
      existingValue,
      status: selectRes.status,
      reason: selectRes.reason,
      selectedOptionLabel: selectRes.selectedLabel,
      sensitive: def.sensitive,
      maskedDisplayValue: maskedDisplay
    };
  }

  if (control instanceof HTMLInputElement || control instanceof HTMLTextAreaElement) {
    setNativeInputValue(control, intendedValue);
    const verified = readCurrentControlValue(control);
    if (verified !== intendedValue) {
      return {
        key: def.key,
        label: def.label,
        section: def.section,
        kind: def.kind,
        intendedValue,
        existingValue,
        status: 'validation-failed',
        reason: 'Input rejected or modified value after fill',
        sensitive: def.sensitive,
        maskedDisplayValue: maskedDisplay
      };
    }
    return {
      key: def.key,
      label: def.label,
      section: def.section,
      kind: def.kind,
      intendedValue,
      existingValue,
      status: 'filled',
      sensitive: def.sensitive,
      maskedDisplayValue: maskedDisplay
    };
  }

  return {
    key: def.key,
    label: def.label,
    section: def.section,
    kind: def.kind,
    intendedValue,
    existingValue,
    status: 'manual-entry-required',
    reason: 'Control type requires manual input',
    sensitive: def.sensitive,
    maskedDisplayValue: maskedDisplay
  };
}

const MONTH_NAMES = [
  'january', 'february', 'march', 'april', 'may', 'june',
  'july', 'august', 'september', 'october', 'november', 'december'
];
const MONTH_SHORT = [
  'jan', 'feb', 'mar', 'apr', 'may', 'jun',
  'jul', 'aug', 'sep', 'oct', 'nov', 'dec'
];

function waitMs(ms: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

function findOpenCalendarDialog(doc: Document, nearControl?: HTMLElement): HTMLElement | null {
  const analyzeCalendar = (el: HTMLElement): { visible: boolean; hasWeekdays: boolean; dayCount: number } => {
    if (el.hasAttribute('hidden') || el.style.display === 'none' || el.style.visibility === 'hidden') {
      return { visible: false, hasWeekdays: false, dayCount: 0 };
    }
    const win = doc.defaultView;
    if (win && typeof win.getComputedStyle === 'function') {
      const style = win.getComputedStyle(el);
      if (style.display === 'none' || style.visibility === 'hidden') {
        return { visible: false, hasWeekdays: false, dayCount: 0 };
      }
    }
    const cellTexts = Array.from(el.querySelectorAll('button, [role="gridcell"], td, th, div, span'))
      .filter((c) => c.children.length === 0)
      .map((c) => (c.textContent || '').trim())
      .filter((t) => t.length > 0 && t.length <= 12);
    const hasWeekdays = cellTexts.some((t) => /^(su|sun|mo|mon|tu|tue|we|wed|th|thu|fr|fri|sa|sat)$/i.test(t));
    const dayCount = cellTexts.filter((t) => /^(?:[1-9]|[12]\d|3[01])$/.test(t)).length;
    return { visible: true, hasWeekdays, dayCount };
  };

  const explicit = Array.from(
    doc.querySelectorAll(
      '[role="dialog"], [data-radix-popper-content-wrapper], .react-datepicker, .rdp, [data-calendar], .flatpickr-calendar.open'
    )
  ).filter((el): el is HTMLElement => {
    if (!(el instanceof HTMLElement)) return false;
    const info = analyzeCalendar(el);
    return info.visible && (info.hasWeekdays || info.dayCount >= 20);
  });
  if (explicit.length > 0) {
    return explicit[explicit.length - 1] ?? null;
  }

  // Fallback for custom Tailwind floating popover divs near control or portaled to body
  const searchRoots: Element[] = [];
  let ancestor = nearControl?.parentElement ?? null;
  for (let i = 0; i < 4 && ancestor; i += 1) {
    searchRoots.push(ancestor);
    ancestor = ancestor.parentElement;
  }
  if (doc.body) {
    searchRoots.push(doc.body);
  }

  for (const root of searchRoots) {
    const candidates = Array.from(root.querySelectorAll('div'))
      .filter((el): el is HTMLDivElement => {
        if (!(el instanceof HTMLElement)) return false;
        const len = el.textContent?.length ?? 0;
        if (len <= 40 || len >= 1500) return false;
        const info = analyzeCalendar(el);
        return info.visible && info.hasWeekdays && info.dayCount >= 20;
      });
    if (candidates.length > 0) {
      candidates.sort((a, b) => (a.textContent?.length ?? 0) - (b.textContent?.length ?? 0));
      return candidates[0] ?? null;
    }
  }

  return null;
}

function triggerClick(el: HTMLElement): void {
  const win = el.ownerDocument.defaultView;
  const MouseEvt = win?.MouseEvent ?? MouseEvent;
  el.dispatchEvent(new MouseEvt('mousedown', { bubbles: true, cancelable: true }));
  el.dispatchEvent(new MouseEvt('mouseup', { bubbles: true, cancelable: true }));
  el.click();
}

function closeOpenPopovers(doc: Document): void {
  const win = doc.defaultView;
  const KeyEvt = win?.KeyboardEvent ?? KeyboardEvent;
  const MouseEvt = win?.MouseEvent ?? MouseEvent;
  doc.dispatchEvent(new KeyEvt('keydown', { key: 'Escape', bubbles: true }));
  doc.body?.dispatchEvent(new MouseEvt('mousedown', { bubbles: true }));
  doc.body?.click();
}

function parseHeaderMonthYear(dialog: HTMLElement): { monthIdx0: number; year: number } | null {
  // Collect leaf text segments separated by spaces so <span>December</span><span>2026</span> -> "December 2026"
  const doc = dialog.ownerDocument;
  const walker = doc.createTreeWalker(dialog, 4 /* NodeFilter.SHOW_TEXT */);
  const parts: string[] = [];
  let node: Node | null;
  while ((node = walker.nextNode())) {
    const val = (node.nodeValue || '').trim();
    if (val) parts.push(val);
  }
  const normalized = parts.join(' ').replace(/\s+/g, ' ').trim();
  const monthPat = `${MONTH_NAMES.join('|')}|${MONTH_SHORT.join('|')}`;
  const rxMonthFirst = new RegExp(`(?:^|[^a-z])(${monthPat})(?:[^a-z0-9]+|\\s*)(19\\d{2}|20\\d{2}|21\\d{2})(?!\\d)`, 'i');
  const rxYearFirst = new RegExp(`(?<!\\d)(19\\d{2}|20\\d{2}|21\\d{2})(?:[^a-z0-9]+|\\s*)(${monthPat})(?:$|[^a-z])`, 'i');

  const m1 = rxMonthFirst.exec(normalized);
  if (m1) {
    const mName = m1[1]!.toLowerCase();
    let monthIdx0 = MONTH_NAMES.indexOf(mName);
    if (monthIdx0 < 0) monthIdx0 = MONTH_SHORT.indexOf(mName);
    if (monthIdx0 >= 0) return { monthIdx0, year: Number(m1[2]) };
  }

  const m2 = rxYearFirst.exec(normalized);
  if (m2) {
    const mName = m2[2]!.toLowerCase();
    let monthIdx0 = MONTH_NAMES.indexOf(mName);
    if (monthIdx0 < 0) monthIdx0 = MONTH_SHORT.indexOf(mName);
    if (monthIdx0 >= 0) return { monthIdx0, year: Number(m2[1]) };
  }

  return null;
}

function getDaysInCalendarMonth(year: number, monthIdx0: number): number {
  const isLeap = (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0;
  const lengths = [31, isLeap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  return lengths[monthIdx0] ?? 31;
}

function selectCurrentMonthDayButton(dialog: HTMLElement, yearNum: number, monthIdx0: number, dayNum: number): HTMLElement | null {
  const maxDay = getDaysInCalendarMonth(yearNum, monthIdx0);
  const buttonEls = Array.from(
    dialog.querySelectorAll('button, [role="gridcell"] button, [role="gridcell"], td button')
  ).filter((el): el is HTMLElement => {
    if (!(el instanceof HTMLElement)) return false;
    const txt = (el.textContent || '').trim();
    return /^\d{1,2}$/.test(txt);
  });

  const leafDivOrSpanDays = Array.from(dialog.querySelectorAll('td, div, span')).filter((el): el is HTMLElement => {
    if (!(el instanceof HTMLElement)) return false;
    if (el.children.length > 0) return false;
    const txt = (el.textContent || '').trim();
    return /^\d{1,2}$/.test(txt);
  });

  const allDayEls = buttonEls.length >= 20 || buttonEls.length > 0 ? buttonEls : leafDivOrSpanDays;
  const hasFullGridStart = allDayEls.some((el) => Number((el.textContent || '').trim()) === 1);

  // Walk in grid order: if day "1" is present (standard month grid), restrict matches to 1..maxDay
  let startedCurrentMonth = !hasFullGridStart;
  let endedCurrentMonth = false;
  const inMonthMatches: HTMLElement[] = [];

  for (const el of allDayEls) {
    const val = Number((el.textContent || '').trim());
    if (!startedCurrentMonth) {
      if (val === 1) {
        startedCurrentMonth = true;
      } else {
        continue;
      }
    } else if (hasFullGridStart && endedCurrentMonth) {
      continue;
    }

    const cls = (el.className || '').toLowerCase();
    const isDisabled = (el as HTMLButtonElement).disabled || el.getAttribute('aria-disabled') === 'true';
    const isMarkedOutside =
      cls.includes('outside') ||
      cls.includes('text-gray-300') ||
      cls.includes('text-gray-400') ||
      cls.includes('text-slate-300') ||
      cls.includes('text-slate-400') ||
      cls.includes('text-muted') ||
      el.hasAttribute('data-outside');

    if (val === dayNum && !isDisabled && !isMarkedOutside) {
      inMonthMatches.push(el);
    }

    if (hasFullGridStart && startedCurrentMonth && val >= maxDay) {
      endedCurrentMonth = true;
    }
  }

  return inMonthMatches.length === 1 ? inMonthMatches[0]! : null;
}

async function tryFillReadOnlyCalendarAsync(
  doc: Document,
  control: SupportedControlElement,
  iso: string
): Promise<{ status: 'filled' | 'manual-entry-required'; reason?: string }> {
  const [yStr, mStr, dStr] = iso.split('-');
  const yearNum = Number(yStr);
  const monthIdx0 = Number(mStr) - 1;
  const monthNum = Number(mStr);
  const dayNum = Number(dStr);
  const monthFull = MONTH_NAMES[monthIdx0] ?? '';
  const monthAbbr = MONTH_SHORT[monthIdx0] ?? '';

  // 1. Flatpickr instance if attached
  const flatpickrInst = (control as unknown as { _flatpickr?: { setDate?: (d: string, triggerChange?: boolean) => void } })._flatpickr;
  if (flatpickrInst && typeof flatpickrInst.setDate === 'function') {
    flatpickrInst.setDate(iso, true);
    if (toIsoDateString(readCurrentControlValue(control)) === iso) {
      return { status: 'filled' };
    }
  }

  // Ensure no previous calendar popup blocks detection
  closeOpenPopovers(doc);
  await waitMs(40);

  // 2. Open calendar popover
  triggerClick(control as HTMLElement);
  await waitMs(80);

  let dialog = findOpenCalendarDialog(doc, control as HTMLElement);
  if (!dialog) {
    const parent = control.parentElement;
    const btn = parent?.querySelector('button, svg');
    if (btn && btn !== control && btn instanceof HTMLElement) {
      triggerClick(btn);
      await waitMs(80);
      dialog = findOpenCalendarDialog(doc, control as HTMLElement);
    }
  }

  if (!dialog) {
    return { status: 'manual-entry-required', reason: 'Calendar popover did not open automatically (use Copy button)' };
  }

  try {
    // 3a. Set Year & Month via <select> controls if present inside calendar dialog
    const selects = Array.from(dialog.querySelectorAll('select')).filter((s) => !s.disabled);
    for (const sel of selects) {
      const opts = Array.from(sel.options);
      const yOpt = opts.find((o) => o.text.trim() === String(yearNum) || o.value.trim() === String(yearNum));
      if (yOpt) {
        sel.value = yOpt.value;
        emitControlEvents(sel);
        continue;
      }

      const mOpt = opts.find((o) => {
        const t = o.text.trim().toLowerCase();
        const v = o.value.trim().toLowerCase();
        return (
          t === monthFull ||
          t === monthAbbr ||
          t === String(monthNum) ||
          t === mStr ||
          v === String(monthIdx0) ||
          v === String(monthNum) ||
          v === mStr ||
          v === monthFull
        );
      });
      if (mOpt) {
        sel.value = mOpt.value;
        emitControlEvents(sel);
      }
    }

    await waitMs(30);

    // 3b. Try clickable Year / Month buttons if header is text/button-based (not <select> dropdowns)
    const hasBothDropdowns = selects.length >= 2;
    let currentHeader = hasBothDropdowns ? null : parseHeaderMonthYear(dialog);
    if (!hasBothDropdowns && !currentHeader) {
      return { status: 'manual-entry-required', reason: 'Calendar month/year header unreadable (use Copy button)' };
    }

    if (currentHeader && currentHeader.year !== yearNum) {
      const yearBtn = Array.from(dialog.querySelectorAll('button, [role="button"], span, div')).find((b) =>
        b.children.length === 0 && /^(19\d{2}|20\d{2}|21\d{2})$/.test((b.textContent || '').trim())
      ) as HTMLElement | undefined;
      if (yearBtn) {
        triggerClick(yearBtn);
        await waitMs(50);
        const targetYearBtn = Array.from(doc.querySelectorAll('button, [role="option"], [role="button"], div, span')).find(
          (b) => b.children.length === 0 && (b.textContent || '').trim() === String(yearNum)
        ) as HTMLElement | undefined;
        if (targetYearBtn) {
          triggerClick(targetYearBtn);
          await waitMs(50);
        }
      }
    }

    currentHeader = parseHeaderMonthYear(dialog);
    if (currentHeader && currentHeader.monthIdx0 !== monthIdx0) {
      const curMonthName = MONTH_NAMES[currentHeader.monthIdx0] ?? '';
      const monthBtn = Array.from(dialog.querySelectorAll('button, [role="button"], span, div')).find((b) => {
        if (b.children.length > 0) return false;
        const t = (b.textContent || '').trim().toLowerCase();
        return t === curMonthName || t === MONTH_SHORT[currentHeader!.monthIdx0];
      }) as HTMLElement | undefined;
      if (monthBtn) {
        triggerClick(monthBtn);
        await waitMs(50);
        const targetMonthBtn = Array.from(doc.querySelectorAll('button, [role="option"], [role="button"], div, span')).find((b) => {
          if (b.children.length > 0) return false;
          const t = (b.textContent || '').trim().toLowerCase();
          return t === monthFull || t === monthAbbr;
        }) as HTMLElement | undefined;
        if (targetMonthBtn) {
          triggerClick(targetMonthBtn);
          await waitMs(50);
        }
      }
    }

    // 3c. Arrow navigation fallback (< / > prev/next month buttons) up to 144 months (12 years)
    currentHeader = hasBothDropdowns ? null : parseHeaderMonthYear(dialog);
    if (currentHeader && (currentHeader.year !== yearNum || currentHeader.monthIdx0 !== monthIdx0)) {
      const initialDiff = (yearNum - currentHeader.year) * 12 + (monthIdx0 - currentHeader.monthIdx0);
      if (Math.abs(initialDiff) <= 144) {
        const navButtons = Array.from(dialog.querySelectorAll('button')).filter((b) => {
          const txt = (b.textContent || '').trim();
          const aria = (b.getAttribute('aria-label') || '').toLowerCase();
          return (
            txt === '<' || txt === '>' || txt === '‹' || txt === '›' ||
            aria.includes('prev') || aria.includes('next') ||
            (txt === '' && b.querySelector('svg') !== null)
          );
        });
        const prevBtn =
          navButtons.find((b) => (b.getAttribute('aria-label') || '').toLowerCase().includes('prev') || (b.textContent || '').trim() === '<' || (b.textContent || '').trim() === '‹') ??
          (navButtons.length >= 2 ? navButtons[0] : undefined);
        const nextBtn =
          navButtons.find((b) => (b.getAttribute('aria-label') || '').toLowerCase().includes('next') || (b.textContent || '').trim() === '>' || (b.textContent || '').trim() === '›') ??
          (navButtons.length >= 2 ? navButtons[navButtons.length - 1] : undefined);

        for (let step = 0; step < 144; step += 1) {
          const cur = parseHeaderMonthYear(dialog);
          if (!cur || (cur.year === yearNum && cur.monthIdx0 === monthIdx0)) break;
          const stepDiff = (yearNum - cur.year) * 12 + (monthIdx0 - cur.monthIdx0);
          const arrow = stepDiff > 0 ? nextBtn : prevBtn;
          if (!arrow || arrow.disabled) break;
          triggerClick(arrow);
          await waitMs(8);
        }
      }
    }

    // 4. Verify we are on the target month/year before clicking Day
    const finalHeader = hasBothDropdowns ? null : parseHeaderMonthYear(dialog);
    if (finalHeader && (finalHeader.year !== yearNum || finalHeader.monthIdx0 !== monthIdx0)) {
      return {
        status: 'manual-entry-required',
        reason: `Calendar stayed on ${MONTH_NAMES[finalHeader.monthIdx0]} ${finalHeader.year} (target ${iso})`
      };
    }

    await waitMs(30);

    const dayBtn = selectCurrentMonthDayButton(dialog, yearNum, monthIdx0, dayNum);
    if (!dayBtn) {
      return {
        status: 'manual-entry-required',
        reason: `Could not locate clickable day ${dayNum} in calendar grid (use Copy button)`
      };
    }

    triggerClick(dayBtn);
    await waitMs(60);
    if (toIsoDateString(readCurrentControlValue(control)) === iso) {
      return { status: 'filled' };
    }

    return {
      status: 'manual-entry-required',
      reason: `Clicked day ${dayNum}, but date value remained '${readCurrentControlValue(control) || 'empty'}'`
    };
  } finally {
    closeOpenPopovers(doc);
  }
}

export function runTasheerPreviewOrFill(
  doc: Document,
  url: string,
  scopedData: ExtensionScopedFillData | undefined,
  mode: 'preview' | 'fill',
  overwriteFields: string[] = [],
  deferAsyncControls = false
): StepInspectionResult {
  const stepDesc = detectTasheerStep(doc);
  const detectedLabels = getVisibleLabels(doc);

  if (stepDesc.isManualOnlyStep || !scopedData) {
    const manualActions: PlannedFieldAction[] = stepDesc.manualOnlyLabels.map((lbl, idx) => ({
      key: `manual.${idx}`,
      label: lbl,
      section: stepDesc.step,
      kind: 'manual-only',
      intendedValue: null,
      existingValue: null,
      status: 'manual-entry-required',
      reason: stepDesc.manualNotice || 'Manual operator control required'
    }));

    return {
      step: stepDesc.step,
      stepTitle: stepDesc.title,
      url,
      isManualOnlyStep: stepDesc.isManualOnlyStep,
      manualNotice: stepDesc.manualNotice,
      fields: manualActions,
      detectedLabels
    };
  }

  const overwriteSet = new Set(overwriteFields);
  const fieldActions = stepDesc.fields.map((def) =>
    buildPlannedField(doc, def, scopedData, mode, overwriteSet, deferAsyncControls)
  );

  for (let i = 0; i < stepDesc.manualOnlyLabels.length; i += 1) {
    const manualLabel = stepDesc.manualOnlyLabels[i]!;
    fieldActions.push({
      key: `manual.${stepDesc.step}.${i}`,
      label: manualLabel,
      section: stepDesc.step,
      kind: 'manual-only',
      intendedValue: null,
      existingValue: null,
      status: 'manual-entry-required',
      reason: 'Protected action: must be completed manually by operator'
    });
  }

    return {
      step: stepDesc.step,
      stepTitle: stepDesc.title,
      url,
      isManualOnlyStep: false,
      manualNotice: stepDesc.manualNotice,
      fields: fieldActions,
      detectedLabels
    };
  }

async function tryFillAsyncCustomDropdown(
  doc: Document,
  control: SupportedControlElement,
  intended: string,
  stepDelayMs: number,
  signal?: AbortSignal
): Promise<{ status: 'filled' | 'ambiguous-match' | 'manual-entry-required'; selectedLabel?: string; reason?: string }> {
  closeOpenPopovers(doc);
  await waitMs(15);

  const existingListboxes = new Set(
    Array.from(doc.querySelectorAll('[role="listbox"], .p-select-overlay, .p-select-list, .p-dropdown-panel, .p-dropdown-items'))
  );

  const host = control.closest('p-select, p-dropdown, [data-pc-name="select"], [data-pc-name="dropdown"]');
  const fallbackDropdownBtn = host?.querySelector('.p-select-dropdown, .p-dropdown-trigger') as HTMLElement | null;
  const primaryTrigger =
    control.getAttribute('role') === 'combobox' || control instanceof HTMLButtonElement
      ? (control as HTMLElement)
      : (fallbackDropdownBtn ?? (control as HTMLElement));

  const checkOverlayOpened = (): Element | null => {
    const controlsId = control.getAttribute('aria-controls') || primaryTrigger.getAttribute('aria-controls');
    if (controlsId) {
      const byId = doc.getElementById(controlsId);
      if (byId) return byId;
    }
    const candidates = Array.from(
      doc.querySelectorAll('.p-select-overlay, .p-dropdown-panel, [role="listbox"], .p-select-list, .p-dropdown-items')
    );
    return candidates.find((el) => !existingListboxes.has(el)) ?? null;
  };

  triggerClick(primaryTrigger);

  let overlayOrListbox: Element | null = null;
  let triedFallbackTrigger = false;
  for (let i = 0; i < 15; i += 1) {
    if (signal?.aborted) break;
    await waitMs(Math.max(10, stepDelayMs));
    overlayOrListbox = checkOverlayOpened();
    if (overlayOrListbox) break;

    if (!triedFallbackTrigger && i === 3) {
      triedFallbackTrigger = true;
      const altTrigger =
        fallbackDropdownBtn && fallbackDropdownBtn !== primaryTrigger
          ? fallbackDropdownBtn
          : host instanceof HTMLElement && host !== primaryTrigger
            ? host
            : null;
      if (altTrigger) {
        triggerClick(altTrigger);
      }
    }
  }

  if (!overlayOrListbox) {
    return { status: 'manual-entry-required', reason: 'Custom dropdown overlay did not open (use Copy button)' };
  }

  const getOptionElements = (root: Element) => {
    const scope = root.closest('.p-select-overlay, .p-dropdown-panel') ?? root;
    return Array.from(
      scope.querySelectorAll('[role="option"], [role="menuitem"], li.p-select-option, li.p-dropdown-item')
    );
  };

  let optionEls = getOptionElements(overlayOrListbox);
  const toMapped = (els: Element[]) =>
    els.map((opt) => ({
      value: opt.getAttribute('data-value') || opt.getAttribute('aria-label') || opt.textContent?.trim() || '',
      label: opt.getAttribute('aria-label') || opt.textContent?.trim() || '',
      disabled:
        opt.getAttribute('aria-disabled') === 'true' ||
        opt.getAttribute('data-p-disabled') === 'true' ||
        opt.classList.contains('p-disabled')
    }));

  let { match, ambiguous } = findMatchingSelectOption(toMapped(optionEls), intended);

  // If filterable dropdown didn't render option yet (or virtual-scrolled), narrow via search box inside overlay
  if (!match && !ambiguous) {
    const overlayScope = overlayOrListbox.closest('.p-select-overlay, .p-dropdown-panel') ?? overlayOrListbox.parentElement ?? overlayOrListbox;
    const filterInput = overlayScope.querySelector(
      'input.p-select-filter, input.p-dropdown-filter, input[role="searchbox"], input[type="text"]'
    );
    if (filterInput instanceof HTMLInputElement && !filterInput.disabled) {
      setNativeInputValue(filterInput, intended);
      await waitMs(Math.max(25, stepDelayMs));
      optionEls = getOptionElements(overlayOrListbox);
      ({ match, ambiguous } = findMatchingSelectOption(toMapped(optionEls), intended));
    }
  }

  if (ambiguous) {
    closeOpenPopovers(doc);
    return { status: 'ambiguous-match', reason: `Multiple dropdown items matched "${intended}"` };
  }
  if (!match) {
    closeOpenPopovers(doc);
    return { status: 'manual-entry-required', reason: `Option "${intended}" not present in dropdown` };
  }

  const targetOpt = optionEls.find(
    (o) =>
      (o.getAttribute('data-value') || o.getAttribute('aria-label') || o.textContent?.trim() || '') === match.value &&
      (o.getAttribute('aria-label') || o.textContent?.trim() || '') === match.label
  );
  if (!(targetOpt instanceof HTMLElement)) {
    closeOpenPopovers(doc);
    return { status: 'manual-entry-required', reason: 'Matched dropdown item not interactive' };
  }

  triggerClick(targetOpt);
  await waitMs(Math.max(15, stepDelayMs));
  closeOpenPopovers(doc);
  return { status: 'filled', selectedLabel: match.label };
}

export async function runTasheerPreviewOrFillAsync(
  doc: Document,
  url: string,
  scopedData: ExtensionScopedFillData | undefined,
  mode: 'preview' | 'fill',
  overwriteFields: string[] = [],
  calendarOptions: PrimeNgFillOptions = {}
): Promise<StepInspectionResult> {
  const result = runTasheerPreviewOrFill(doc, url, scopedData, mode, overwriteFields, mode === 'fill');
  if (mode !== 'fill' || result.isManualOnlyStep || !scopedData) {
    return result;
  }

  const stepDesc = detectTasheerStep(doc);
  for (let i = 0; i < result.fields.length; i += 1) {
    if (calendarOptions.signal?.aborted) break;

    const field = result.fields[i]!;
    if (!field.intendedValue || field.status !== 'manual-entry-required') {
      continue;
    }

    if (field.kind === 'select' || field.kind === 'boolean-select' || field.kind === 'phone-country') {
      const def = stepDesc.fields.find((d) => d.key === field.key);
      if (!def) continue;
      const resolved = resolveFieldTarget(doc, def);
      if (!resolved.control || resolved.control instanceof HTMLSelectElement) continue;

      const selectRes = await tryFillAsyncCustomDropdown(
        doc,
        resolved.control,
        field.intendedValue,
        calendarOptions.stepDelayMs ?? 20,
        calendarOptions.signal
      );
      if (selectRes.status === 'filled') {
        result.fields[i] = {
          ...field,
          status: 'filled',
          selectedOptionLabel: selectRes.selectedLabel,
          reason: undefined
        };
      } else {
        result.fields[i] = {
          ...field,
          status: selectRes.status,
          reason: selectRes.reason
        };
      }
      continue;
    }

    if (field.kind !== 'date') {
      continue;
    }
    const def = stepDesc.fields.find((d) => d.key === field.key);
    if (!def) continue;
    const resolved = resolveFieldTarget(doc, def);
    if (!resolved.control) continue;

    if (resolved.control instanceof HTMLInputElement && isPrimeNgDatePickerControl(resolved.control)) {
      const primeResult = await fillPrimeNgDatePickerAsync(
        doc,
        resolved.control,
        field.intendedValue,
        calendarOptions
      );
      if (primeResult.status === 'filled') {
        result.fields[i] = {
          ...field,
          status: 'filled',
          reason: undefined
        };
      } else {
        result.fields[i] = {
          ...field,
          status: 'manual-entry-required',
          reason: primeResult.diagnostic ?? 'Calendar overlay not found'
        };
      }
      continue;
    }

    const calResult = await tryFillReadOnlyCalendarAsync(doc, resolved.control, field.intendedValue);
    if (calResult.status === 'filled') {
      result.fields[i] = {
        ...field,
        status: 'filled',
        reason: undefined
      };
    } else if (calResult.reason) {
      result.fields[i] = {
        ...field,
        status: 'manual-entry-required',
        reason: calResult.reason
      };
    }
  }

  return result;
}
