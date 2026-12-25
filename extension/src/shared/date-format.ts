/**
 * Timezone-safe date formatting utilities.
 * Never uses Date(year, month, day) or toISOString() to avoid local UTC offset shifts.
 */

const ISO_DATE_REGEX = /^(\d{4})-(\d{2})-(\d{2})(?:T.*)?$/;
const DMY_SLASH_REGEX = /^(\d{2})\/(\d{2})\/(\d{4})$/;
const DMY_DASH_REGEX = /^(\d{2})-(\d{2})-(\d{4})$/;

export function toIsoDateString(value: string | null | undefined): string | null {
  if (!value) return null;
  const trimmed = value.trim();
  const isoMatch = ISO_DATE_REGEX.exec(trimmed);
  if (isoMatch) {
    const [, y, m, d] = isoMatch;
    if (isValidCalendarDate(Number(y), Number(m), Number(d))) {
      return `${y}-${m}-${d}`;
    }
    return null;
  }

  const slashMatch = DMY_SLASH_REGEX.exec(trimmed);
  if (slashMatch) {
    const [, d, m, y] = slashMatch;
    if (isValidCalendarDate(Number(y), Number(m), Number(d))) {
      return `${y}-${m}-${d}`;
    }
    return null;
  }

  const dashMatch = DMY_DASH_REGEX.exec(trimmed);
  if (dashMatch) {
    const [, d, m, y] = dashMatch;
    if (isValidCalendarDate(Number(y), Number(m), Number(d))) {
      return `${y}-${m}-${d}`;
    }
    return null;
  }

  return null;
}

export function isValidCalendarDate(year: number, month: number, day: number): boolean {
  if (!Number.isInteger(year) || !Number.isInteger(month) || !Number.isInteger(day)) return false;
  if (year < 1900 || year > 2100 || month < 1 || month > 12 || day < 1 || day > 31) return false;
  const daysInMonth = [31, (year % 4 === 0 && year % 100 !== 0) || year % 400 === 0 ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
  return day <= (daysInMonth[month - 1] ?? 31);
}

export function formatIsoToDisplayDmy(iso: string | null | undefined): string | null {
  const normalized = toIsoDateString(iso);
  if (!normalized) return null;
  const [y, m, d] = normalized.split('-');
  return `${d}/${m}/${y}`;
}
