const locale = 'en-GB';

const parse = (local: string) => new Date(local.length === 7 ? `${local}-01T12:00:00` : local.length === 10 ? `${local}T12:00:00` : local);

// Making a formatter is slow, so each one is made once. Scrolling formats dates all the time.
const dates = (options: Intl.DateTimeFormatOptions) => {
  const format = new Intl.DateTimeFormat(locale, options);
  return (local: string) => format.format(parse(local));
};
const numbers = new Intl.NumberFormat(locale);

export const monthName = dates({ month: 'long', year: 'numeric' });
export const shortMonth = dates({ month: 'short' });
export const longDate = dates({ weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
export const shortDate = dates({ day: 'numeric', month: 'short', year: 'numeric' });
export const time = dates({ hour: 'numeric', minute: '2-digit' });

/** The name of a timeline group: "2026", "2026-03" or "2026-03-14". */
export const groupName = (key: string) => (key.length === 4 ? key : key.length === 7 ? monthName(key) : longDate(key));

/** "17.38500° N, 78.48670° E" */
export function place({ latitude, longitude }: { latitude: number; longitude: number }): string {
  const degrees = (value: number, plus: string, minus: string) => `${Math.abs(value).toFixed(5)}° ${value < 0 ? minus : plus}`;
  return `${degrees(latitude, 'N', 'S')}, ${degrees(longitude, 'E', 'W')}`;
}

export const number = (n: number) => numbers.format(n);
export const count = (n: number, one: string, many = `${one}s`) => `${number(n)} ${n === 1 ? one : many}`;

export function fileSize(bytes: number): string {
  if (bytes < 1000) return `${bytes} bytes`;
  const units = ['KB', 'MB', 'GB', 'TB'];
  let value = bytes / 1000;
  let unit = 0;
  while (value >= 999.5 && unit < units.length - 1) {
    value /= 1000;
    unit++;
  }
  return `${value < 10 ? value.toFixed(1) : Math.round(value)} ${units[unit]}`;
}

export function duration(ms: number): string {
  const s = Math.round(ms / 1000);
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const rest = String(s % 60).padStart(2, '0');
  return h ? `${h}:${String(m).padStart(2, '0')}:${rest}` : `${m}:${rest}`;
}

export function timeLeft(minutes: number): string {
  if (minutes < 60) return `about ${count(minutes, 'minute')} left`;
  return `about ${count(Math.round(minutes / 60), 'hour')} left`;
}
