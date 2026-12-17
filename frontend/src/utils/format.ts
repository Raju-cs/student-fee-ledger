// All business dates/times are shown in Bangladesh time regardless of the browser's timezone.
export const BD_TIMEZONE = 'Asia/Dhaka';

const takaFormatter = new Intl.NumberFormat('en-IN', { maximumFractionDigits: 0 });

/** 25500 -> "৳25,500" (Indian/Bangladeshi digit grouping). */
export function taka(value: number): string {
  const sign = value < 0 ? '−' : '';
  return `${sign}৳${takaFormatter.format(Math.abs(value))}`;
}

const dateTimeFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: BD_TIMEZONE,
  day: '2-digit',
  month: 'short',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  hour12: true,
});

const dateFormatter = new Intl.DateTimeFormat('en-GB', {
  timeZone: BD_TIMEZONE,
  day: '2-digit',
  month: 'short',
  year: 'numeric',
});

export const formatDateTime = (iso: string) => dateTimeFormatter.format(new Date(iso));
export const formatDate = (iso: string) => dateFormatter.format(new Date(iso));

/** "2026-12-17" -> "17 Dec 2026" without timezone shifts. */
export function formatBusinessDate(ymd: string): string {
  const [y, m, d] = ymd.split('-').map(Number);
  return dateFormatter.format(new Date(Date.UTC(y, m - 1, d, 6)));
}

/** Today's date in Asia/Dhaka as YYYY-MM-DD. */
export function todayInDhaka(): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: BD_TIMEZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
  }).formatToParts(new Date());
  const get = (t: string) => parts.find((p) => p.type === t)?.value;
  return `${get('year')}-${get('month')}-${get('day')}`;
}

/** Current Dhaka wall-clock time formatted for <input type="datetime-local"> (YYYY-MM-DDTHH:mm). */
export function nowInDhakaLocalInput(): string {
  const parts = new Intl.DateTimeFormat('en-CA', {
    timeZone: BD_TIMEZONE,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    hourCycle: 'h23',
  }).formatToParts(new Date());
  const get = (t: string) => parts.find((p) => p.type === t)?.value;
  return `${get('year')}-${get('month')}-${get('day')}T${get('hour')}:${get('minute')}`;
}

/** Interprets a datetime-local value as Dhaka time (UTC+06:00, no DST) and returns ISO 8601 with offset. */
export function dhakaLocalInputToIso(value: string): string {
  return `${value}:00+06:00`;
}
