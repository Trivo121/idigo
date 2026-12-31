import type { SearchChip } from '../types';

/**
 * Reads filters out of typed words with plain rules. No AI is involved.
 * The engine has its own copy in C#. Both must pass contracts/query-cases.json.
 */
export interface ParsedQuery {
  words: string[];
  phrases: string[];
  chips: SearchChip[];
  /** Whether an item's local date passes every date chip. */
  matchesDate: (date: string) => boolean;
  kinds: ('photo' | 'screenshot' | 'video')[];
  favourite: boolean;
}

const MONTHS = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const KINDS: Record<string, 'photo' | 'screenshot' | 'video'> = {
  photo: 'photo', photos: 'photo', screenshot: 'screenshot', screenshots: 'screenshot', video: 'video', videos: 'video',
};
const KIND_LABEL = { photo: 'Photos', screenshot: 'Screenshots', video: 'Videos' };

const pad = (n: number) => String(n).padStart(2, '0');
const day = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
const shift = (d: Date, days: number) => new Date(d.getFullYear(), d.getMonth(), d.getDate() + days);

const monthIndex = (word: string) =>
  word.length < 3 ? -1 : MONTHS.findIndex((m) => m.toLowerCase() === word || (word.length === 3 && m.toLowerCase().startsWith(word)) || (word === 'sept' && m === 'September'));

export function parseQuery(text: string, today: string, ignored: string[] = []): ParsedQuery {
  const phrases: string[] = [];
  const rest = text.toLowerCase().replace(/"([^"]+)"/g, (_, phrase: string) => {
    phrases.push(phrase.trim());
    return ' ';
  });
  const tokens = rest.split(/[\s,]+/).map((t) => t.replace(/^[^\p{L}\p{N}]+|[^\p{L}\p{N}]+$/gu, '')).filter(Boolean);
  const now = new Date(`${today.slice(0, 10)}T12:00:00`);
  const thisYear = now.getFullYear();

  const words: string[] = [];
  const chips: SearchChip[] = [];
  const dateTests: ((date: string) => boolean)[] = [];
  const kinds: ParsedQuery['kinds'] = [];
  let favourite = false;

  const range = (from: Date, to: Date) => (date: string) => date.slice(0, 10) >= day(from) && date.slice(0, 10) <= day(to);
  /** Adds a chip unless the user removed it. Returns how many tokens it used. */
  const add = (chip: SearchChip, used: number, apply: () => void) => {
    if (ignored.includes(chip.id)) {
      words.push(...chip.source.split(' '));
    } else {
      chips.push(chip);
      apply();
    }
    return used;
  };
  const date = (id: string, label: string, source: string, test: (date: string) => boolean) =>
    add({ id: `date:${id}`, kind: 'date', label, source }, source.split(' ').length, () => dateTests.push(test));

  const isYear = (t: string | undefined) => t !== undefined && /^(19|20)\d\d$/.test(t) && Number(t) <= thisYear;

  for (let i = 0; i < tokens.length; ) {
    const t = tokens[i]!;
    const next = tokens[i + 1];
    const pair = `${t} ${next}`;
    const month = monthIndex(t);
    const kind = KINDS[t];

    if (month >= 0 && isYear(next)) {
      const key = `${next}-${pad(month + 1)}`;
      i += date(key, `${MONTHS[month]} ${next}`, pair, (d) => d.startsWith(key));
    } else if (month >= 0 && t !== 'may') {
      // "may" alone is usually a verb, so it needs a year beside it.
      i += date(`month-${month + 1}`, `${MONTHS[month]}, any year`, t, (d) => d.slice(5, 7) === pad(month + 1));
    } else if (isYear(t)) {
      i += date(t, t, t, (d) => d.startsWith(t));
    } else if (t === 'today') {
      i += date('today', 'Today', t, range(now, now));
    } else if (t === 'yesterday') {
      i += date('yesterday', 'Yesterday', t, range(shift(now, -1), shift(now, -1)));
    } else if (pair === 'last week') {
      i += date('last-week', 'Last week', pair, range(shift(now, -7), now));
    } else if (pair === 'last month') {
      const from = new Date(thisYear, now.getMonth() - 1, 1);
      i += date('last-month', 'Last month', pair, range(from, new Date(thisYear, now.getMonth(), 0)));
    } else if (pair === 'this year') {
      i += date('this-year', 'This year', pair, (d) => d.startsWith(String(thisYear)));
    } else if (pair === 'last year') {
      i += date('last-year', 'Last year', pair, (d) => d.startsWith(String(thisYear - 1)));
    } else if (kind) {
      i += add({ id: `type:${kind}`, kind: 'type', label: KIND_LABEL[kind], source: t }, 1, () => kinds.push(kind));
    } else if (t === 'favourite' || t === 'favourites' || t === 'favorite' || t === 'favorites') {
      i += add({ id: 'favourite', kind: 'favourite', label: 'Favourites', source: t }, 1, () => (favourite = true));
    } else {
      words.push(t);
      i += 1;
    }
  }

  return { words, phrases, chips, kinds, favourite, matchesDate: (d) => dateTests.every((test) => test(d)) };
}
