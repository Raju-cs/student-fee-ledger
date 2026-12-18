// Dates are always shown in Bangladesh time, whatever the browser timezone is.
const TZ = 'Asia/Dhaka';

export function taka(n: number) {
  return '৳' + n.toLocaleString('en-IN');
}

export function formatDateTime(iso: string) {
  return new Date(iso).toLocaleString('en-GB', {
    timeZone: TZ,
    day: '2-digit',
    month: 'short',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}

// YYYY-MM-DD for today in Dhaka ('en-CA' gives that format)
export function todayInDhaka() {
  return new Date().toLocaleDateString('en-CA', { timeZone: TZ });
}
