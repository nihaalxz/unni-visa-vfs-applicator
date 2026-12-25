import {
  EXCLUDED_CONTROL_PATTERNS,
  RESTRICTED_BUTTON_PATTERNS,
  type TasheerFieldDefinition
} from '../adapters/tasheer/field-mappings.ts';
import { normalizeLabelText } from '../adapters/tasheer/index.ts';

export type SupportedControlElement = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement | HTMLElement;

export interface ResolvedFieldTarget {
  control: SupportedControlElement | null;
  statusOverride?: 'field-unavailable' | 'ambiguous-match' | 'locked' | 'manual-entry-required';
  reason?: string;
}

const VALUE_ALIASES: Record<string, string[]> = {
  in: ['india', 'in', 'ind'],
  bh: ['bahrain', 'bh', 'bhr', 'kingdom of bahrain'],
  sa: ['saudi arabia', 'sa', 'sau', 'ksa'],
  ae: ['united arab emirates', 'uae', 'ae', 'are'],
  pk: ['pakistan', 'pk', 'pak'],
  ph: ['philippines', 'ph', 'phl'],
  eg: ['egypt', 'eg', 'egy'],
  gb: ['united kingdom', 'uk', 'gb', 'gbr'],
  us: ['united states', 'usa', 'us'],
  single: ['single', 'single entry'],
  multiple: ['multiple', 'multiple entry'],
  '90 days': ['90 days', '90', '90 day'],
  '30 days': ['30 days', '30', '30 day'],
  '180 days': ['180 days', '180'],
  '1 year': ['1 year', '365 days', '365'],
  normal: ['normal', 'regular', 'ordinary', 'p'],
  regular: ['normal', 'regular', 'ordinary', 'p'],
  ordinary: ['normal', 'regular', 'ordinary', 'p'],
  p: ['normal', 'regular', 'ordinary', 'p'],
  diplomatic: ['diplomatic', 'd'],
  special: ['special', 'official', 'service', 's']
};

export function isElementVisible(el: Element): boolean {
  if (el.hasAttribute('hidden')) return false;
  if (el instanceof HTMLInputElement && el.type.toLowerCase() === 'hidden') return false;
  const hiddenAncestor = el.closest('[hidden], [aria-hidden="true"]');
  if (hiddenAncestor) return false;

  if (el instanceof HTMLElement) {
    if (el.style.display === 'none' || el.style.visibility === 'hidden') return false;
    const win = el.ownerDocument.defaultView;
    if (win && typeof win.getComputedStyle === 'function') {
      const computed = win.getComputedStyle(el);
      if (computed.display === 'none' || computed.visibility === 'hidden') return false;
    }
  }
  return true;
}

export function isControlLocked(el: SupportedControlElement): boolean {
  if (el instanceof HTMLInputElement || el instanceof HTMLSelectElement || el instanceof HTMLTextAreaElement) {
    if (el.disabled) return true;
  }
  if (el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement) {
    if (el.readOnly) return true;
  }
  if (el.getAttribute('aria-disabled') === 'true' || el.getAttribute('aria-readonly') === 'true') {
    return true;
  }
  return false;
}

export function isExcludedControl(el: Element, labelText = ''): boolean {
  if (el instanceof HTMLInputElement) {
    const t = el.type.toLowerCase();
    if (t === 'hidden' || t === 'file' || t === 'password' || t === 'checkbox' || t === 'radio' || t === 'submit') {
      return true;
    }
  }
  if (el.closest('.cf-turnstile, [data-turnstile], [data-payment], form[data-payment], iframe')) {
    return true;
  }

  const descriptor = [
    labelText,
    el.getAttribute('aria-label') || '',
    el.getAttribute('placeholder') || '',
    el.getAttribute('name') || '',
    el.getAttribute('id') || ''
  ]
    .join(' ')
    .trim();

  if (EXCLUDED_CONTROL_PATTERNS.some((rx) => rx.test(descriptor))) {
    return true;
  }

  if (el instanceof HTMLButtonElement || el.getAttribute('role') === 'button') {
    const btnText = normalizeLabelText(el.textContent || el.getAttribute('aria-label') || '');
    if (RESTRICTED_BUTTON_PATTERNS.some((rx) => rx.test(btnText))) {
      return true;
    }
  }

  return false;
}

function isInteractiveFieldElement(el: Element): el is SupportedControlElement {
  if (el instanceof HTMLInputElement) {
    const t = el.type.toLowerCase();
    return !['hidden', 'checkbox', 'radio', 'file', 'password', 'submit', 'button'].includes(t);
  }
  if (el instanceof HTMLSelectElement || el instanceof HTMLTextAreaElement) {
    return true;
  }
  const role = el.getAttribute('role');
  if (role === 'combobox' || el.getAttribute('aria-haspopup') === 'listbox') {
    return true;
  }
  if (el.classList.contains('p-select-dropdown') || el.classList.contains('p-dropdown-trigger')) {
    return true;
  }
  if (el instanceof HTMLButtonElement) {
    const hasPopup = el.getAttribute('aria-haspopup');
    const txt = (el.textContent || '').trim();
    if (
      hasPopup === 'dialog' ||
      hasPopup === 'menu' ||
      el.hasAttribute('aria-expanded') ||
      /^(select\b|yyyy-mm-dd$|yes$|no$)/i.test(txt)
    ) {
      return true;
    }
  }
  return false;
}

function deduplicateSingleComponentControls(
  list: SupportedControlElement[],
  kind: TasheerFieldDefinition['kind']
): SupportedControlElement[] {
  if (list.length <= 1) return list;

  // Exclude visually hidden accessibility inputs (.p-hidden-accessible / .sr-only) when a visible trigger exists
  const nonHidden = list.filter(
    (el) => !el.closest('.p-hidden-accessible, .sr-only, .visually-hidden')
  );
  if (nonHidden.length > 0 && nonHidden.length < list.length) {
    list = nonHidden;
  }
  if (list.length <= 1) return list;

  // Collapse sub-elements belonging to the SAME single PrimeNG / custom select component
  if (kind !== 'phone-country' && kind !== 'text') {
    const firstPrimeHost = list[0]?.closest('p-select, p-dropdown, [data-pc-name="select"], [data-pc-name="dropdown"]');
    if (
      firstPrimeHost &&
      list.every(
        (el) => el.closest('p-select, p-dropdown, [data-pc-name="select"], [data-pc-name="dropdown"]') === firstPrimeHost
      )
    ) {
      const preferred =
        list.find((el) => el.getAttribute('role') === 'combobox') ??
        list.find((el) => el.getAttribute('aria-haspopup') === 'listbox') ??
        list[0]!;
      return [preferred];
    }

    // Also collapse a native input + dropdown trigger button inside one select container (when neither is data-phone-country)
    const comboboxOrSelect = list.filter(
      (el) =>
        el instanceof HTMLSelectElement ||
        el.getAttribute('role') === 'combobox' ||
        el.getAttribute('aria-haspopup') === 'listbox'
    );
    if (comboboxOrSelect.length === 1) {
      return comboboxOrSelect;
    }
  }

  return list;
}

function findControlsFromLabelElement(
  labelEl: Element,
  kind: TasheerFieldDefinition['kind']
): SupportedControlElement[] {
  const doc = labelEl.ownerDocument;
  const results: SupportedControlElement[] = [];

  if (labelEl instanceof HTMLLabelElement && labelEl.htmlFor) {
    const target = doc.getElementById(labelEl.htmlFor);
    if (target && isInteractiveFieldElement(target) && isElementVisible(target)) {
      results.push(target);
    }
  }

  if (results.length === 0) {
    const nested = Array.from(
      labelEl.querySelectorAll('input, select, textarea, [role="combobox"], [aria-haspopup], .p-select-dropdown, .p-dropdown-trigger, button')
    ).filter((c): c is SupportedControlElement => isInteractiveFieldElement(c) && isElementVisible(c) && !isExcludedControl(c));
    results.push(...nested);
  }

  if (results.length === 0) {
    const explicitWrapper = labelEl.closest('.field-group, .form-group, .form-field, [data-field], td, li, tc-control-select, tc-control-dropdown');
    if (explicitWrapper) {
      const candidates = deduplicateSingleComponentControls(
        Array.from(
          explicitWrapper.querySelectorAll('input, select, textarea, [role="combobox"], [aria-haspopup], .p-select-dropdown, .p-dropdown-trigger, button')
        ).filter((c): c is SupportedControlElement => isInteractiveFieldElement(c) && isElementVisible(c) && !isExcludedControl(c)),
        kind
      );
      results.push(...candidates);
    } else {
      // Walk up at most 4 immediate Tailwind/SPA wrapper elements while staying inside a single-field container
      let ancestor = labelEl.parentElement;
      for (let depth = 0; depth < 4 && ancestor && ancestor.tagName !== 'FORM' && ancestor.tagName !== 'MAIN'; depth += 1) {
        const allInputs = deduplicateSingleComponentControls(
          Array.from(
            ancestor.querySelectorAll('input, select, textarea, [role="combobox"], [aria-haspopup], .p-select-dropdown, .p-dropdown-trigger, button')
          ).filter((c): c is SupportedControlElement => isInteractiveFieldElement(c) && isElementVisible(c) && !isExcludedControl(c)),
          kind
        );

        // Prefer non-button controls when a container has both an <input> and a decorative icon <button>
        const nativeOrCombo = allInputs.filter((c) => !(c instanceof HTMLButtonElement) || c.getAttribute('role') === 'combobox' || c.hasAttribute('aria-haspopup'));
        const candidates = nativeOrCombo.length > 0 ? nativeOrCombo : allInputs;

        if (candidates.length > 0 && candidates.length <= 2) {
          results.push(...candidates);
          break;
        }
        if (candidates.length > 2) {
          break;
        }
        ancestor = ancestor.parentElement;
      }
    }
  }

  const normalizedResults = deduplicateSingleComponentControls(results, kind);

  if (kind === 'phone-country') {
    return normalizedResults.filter(
      (c) =>
        c instanceof HTMLSelectElement ||
        c.getAttribute('role') === 'combobox' ||
        c.getAttribute('aria-haspopup') === 'listbox' ||
        c.getAttribute('data-phone-country') === 'true'
    );
  }

  if (normalizedResults.length > 1 && kind === 'text') {
    const nonCountry = normalizedResults.filter(
      (c) =>
        c instanceof HTMLInputElement &&
        c.getAttribute('data-phone-country') !== 'true' &&
        c.getAttribute('role') !== 'combobox'
    );
    if (nonCountry.length > 0) return nonCountry;
  }

  return normalizedResults;
}

export function resolveFieldTarget(
  doc: Document,
  def: TasheerFieldDefinition
): ResolvedFieldTarget {
  const exactSet = new Set(def.exactLabels.map((l) => normalizeLabelText(l)));
  const matchedControls = new Set<SupportedControlElement>();

  // 0. Confirmed structural selector hints (e.g. Angular tc-control-date[label$=".PASSPORT_EXPIRY_DATE"] p-datepicker input.p-datepicker-input)
  if (def.selectorHints && def.selectorHints.length > 0) {
    for (const hint of def.selectorHints) {
      const candidates = Array.from(doc.querySelectorAll(hint));
      for (const el of candidates) {
        if (isInteractiveFieldElement(el) && isElementVisible(el) && !isExcludedControl(el, def.label)) {
          matchedControls.add(el);
        }
      }
      if (matchedControls.size > 0) break;
    }
  }

  // 1. Check explicit label elements
  if (matchedControls.size === 0) {
    const labels = Array.from(doc.querySelectorAll('label, [data-field-label]'));
    for (const labelEl of labels) {
      if (!isElementVisible(labelEl)) continue;
      const text = normalizeLabelText(labelEl.textContent || '');
      if (!exactSet.has(text)) continue;
      for (const ctrl of findControlsFromLabelElement(labelEl, def.kind)) {
        if (!isExcludedControl(ctrl, text)) {
          matchedControls.add(ctrl);
        }
      }
    }
  }

  // 1b. Fallback to compact SPA label spans/divs/paragraphs when framework omits semantic <label>
  if (matchedControls.size === 0) {
    const spanLabels = Array.from(doc.querySelectorAll('span, p, div')).filter(
      (el) => el.children.length <= 2 && (el.textContent?.length ?? 0) <= 120
    );
    for (const labelEl of spanLabels) {
      if (!isElementVisible(labelEl)) continue;
      const text = normalizeLabelText(labelEl.textContent || '');
      if (!exactSet.has(text)) continue;
      for (const ctrl of findControlsFromLabelElement(labelEl, def.kind)) {
        if (!isExcludedControl(ctrl, text)) {
          matchedControls.add(ctrl);
        }
      }
    }
  }

  // 2. Fallback to aria-label or unambiguous placeholder on visible controls directly
  if (matchedControls.size === 0) {
    const directCandidates = Array.from(
      doc.querySelectorAll('input, select, textarea, [role="combobox"], [aria-haspopup="listbox"]')
    );
    for (const el of directCandidates) {
      if (!isInteractiveFieldElement(el) || !isElementVisible(el)) continue;
      const ariaText = normalizeLabelText(el.getAttribute('aria-label') || '');
      const phText = normalizeLabelText(el.getAttribute('placeholder') || '');
      const placeholderMatches =
        phText.length > 0 &&
        def.exactLabels.some((lbl) => {
          const normLbl = normalizeLabelText(lbl);
          return (
            normLbl.length >= 4 &&
            (phText === `enter ${normLbl}` || phText === `select ${normLbl}`)
          );
        });
      if (!exactSet.has(ariaText) && !placeholderMatches) continue;
      const descriptor = ariaText || phText;
      if (isExcludedControl(el, descriptor)) continue;
      if (
        def.kind === 'phone-country' &&
        !(el instanceof HTMLSelectElement || el.getAttribute('role') === 'combobox' || el.getAttribute('data-phone-country') === 'true')
      ) {
        continue;
      }
      matchedControls.add(el);
    }
  }

  if (matchedControls.size === 0) {
    return { control: null, statusOverride: 'field-unavailable', reason: 'Field not present on current page' };
  }

  if (matchedControls.size > 1) {
    return {
      control: null,
      statusOverride: 'ambiguous-match',
      reason: `Matched ${matchedControls.size} visible controls for "${def.label}"`
    };
  }

  const [control] = Array.from(matchedControls);
  if (!control) {
    return { control: null, statusOverride: 'field-unavailable' };
  }

  if (control instanceof HTMLInputElement || control instanceof HTMLTextAreaElement || control instanceof HTMLSelectElement) {
    // Wait: date inputs in React/Tailwind datepickers are sometimes readonly text inputs paired with a calendar icon.
    // Still treat readOnly inputs as locked for safety; custom calendar triggers are handled via button trigger fallback.
  }
  if (isControlLocked(control) && def.kind !== 'compare-only') {
    const isReadOnlyDateInput =
      def.kind === 'date' &&
      control instanceof HTMLInputElement &&
      !control.disabled &&
      control.getAttribute('aria-disabled') !== 'true' &&
      control.readOnly;
    if (!isReadOnlyDateInput) {
      return { control, statusOverride: 'locked', reason: 'Control is read-only or disabled on page' };
    }
  }

  return { control };
}

export function readCurrentControlValue(el: SupportedControlElement): string {
  if (el instanceof HTMLSelectElement) {
    const selected = el.options[el.selectedIndex];
    if (!selected) return el.value.trim();
    const val = selected.value.trim();
    if (!val) {
      return '';
    }
    return (selected.text || val).trim();
  }
  if (el instanceof HTMLInputElement || el instanceof HTMLTextAreaElement) {
    return el.value.trim();
  }
  const attrVal = el.getAttribute('data-value') || el.textContent || '';
  const trimmed = attrVal.trim();
  if (/^(select\b|yyyy-mm-dd$)/i.test(trimmed)) return '';
  return trimmed;
}

export function valuesEquivalent(a: string | null | undefined, b: string | null | undefined): boolean {
  const na = normalizeComparableValue(a);
  const nb = normalizeComparableValue(b);
  if (!na || !nb) return false;
  if (na === nb) return true;

  const aliasesA = VALUE_ALIASES[na] ?? [na];
  const aliasesB = VALUE_ALIASES[nb] ?? [nb];
  return aliasesA.some((x) => aliasesB.includes(x));
}

export function normalizeComparableValue(val: string | null | undefined): string {
  return (val || '')
    .trim()
    .toLowerCase()
    .replace(/\s+/g, ' ');
}

export function findMatchingSelectOption(
  options: Array<{ value: string; label: string; disabled?: boolean }>,
  intended: string
): { match?: { value: string; label: string }; ambiguous: boolean } {
  const targetNorm = normalizeComparableValue(intended);
  if (!targetNorm) return { ambiguous: false };

  const targetCandidates = VALUE_ALIASES[targetNorm] ?? [targetNorm];
  const enabled = options.filter((o) => !o.disabled && (o.value.trim() !== '' || !/^select\b/i.test(o.label.trim())));

  // 1. Exact label or value equality against intended or its alias
  const exactMatches = enabled.filter((o) => {
    const l = normalizeComparableValue(o.label);
    const v = normalizeComparableValue(o.value);
    return targetCandidates.includes(l) || targetCandidates.includes(v);
  });

  if (exactMatches.length === 1) {
    return { match: exactMatches[0], ambiguous: false };
  }
  if (exactMatches.length > 1) {
    return { ambiguous: true };
  }

  // 2. Dial code or prefix match for composites like "Saudi Arabia (+966)" or "+966 Saudi Arabia"
  const dialMatches = enabled.filter((o) => {
    const l = normalizeComparableValue(o.label);
    const v = normalizeComparableValue(o.value);
    if (targetNorm.startsWith('+')) {
      const escaped = targetNorm.replace('+', '\\+');
      const rx = new RegExp(`(^|\\D|\\()${escaped}(\\D|\\)|$)`);
      return rx.test(l) || v === targetNorm;
    }
    return false;
  });

  if (dialMatches.length === 1) {
    return { match: dialMatches[0], ambiguous: false };
  }
  if (dialMatches.length > 1) {
    return { ambiguous: true };
  }

  return { ambiguous: false };
}

export function getVisibleLabels(doc: Document): string[] {
  return Array.from(doc.querySelectorAll('label, [data-field-label]'))
    .filter((el) => isElementVisible(el))
    .map((el) => (el.textContent || '').replace(/\s+/g, ' ').trim())
    .filter(Boolean);
}
